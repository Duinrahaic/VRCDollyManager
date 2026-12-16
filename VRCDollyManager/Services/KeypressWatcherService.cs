using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using VRCDollyManager.Extensions;
using VRCDollyManager.Models;

namespace VRCDollyManager.Services;

public interface IKeypressWatcherService
{
    /// <summary>Raised off the UI thread when a hotkey is pressed, whichever window has focus.</summary>
    event EventHandler<HotkeyTarget>? Pressed;

    /// <summary>Raised when <see cref="Enabled"/> or a hotkey changes.</summary>
    event EventHandler? Changed;

    bool Enabled { get; set; }

    /// <summary>Ignores hotkeys for now, so that the user can press one to set it.</summary>
    bool Paused { get; set; }

    /// <summary>File names of the dollies that have a hotkey, oldest first.</summary>
    IEnumerable<string> Dollies { get; }

    /// <summary>The names of the hotkey's keys, or null when there is none.</summary>
    IReadOnlyList<string>? GetHotkey(HotkeyTarget target);

    /// <summary>Sets a hotkey, taking the keys from whatever used them before.</summary>
    void SetHotkey(HotkeyTarget target, Keys key, uint modifiers);

    void ClearHotkey(HotkeyTarget target);
}

public class KeypressWatcherService : IKeypressWatcherService, IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    private readonly LowLevelKeyboardProc _proc; // Kept so that it isn't collected while Windows holds it
    private IntPtr _hook;

    private readonly ILogger<KeypressWatcherService> _logger;
    private readonly string _configPath = DollyManagerFilePaths.GetVDMConfigPath();
    private readonly HotkeyConfig _config = new();

    public event EventHandler<HotkeyTarget>? Pressed;
    public event EventHandler? Changed;

    public KeypressWatcherService(ILogger<KeypressWatcherService> logger)
    {
        _logger = logger;
        if (File.Exists(_configPath))
            _config = JsonSerializer.Deserialize<HotkeyConfig>(File.ReadAllText(_configPath), JsonOptions) ?? _config;

        _proc = HookCallback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
            throw new InvalidOperationException("Failed to set keyboard hook: " + Marshal.GetLastWin32Error());

        _logger.LogInformation("Keyboard hook active with {Count} hotkeys, Enabled={Enabled}", _config.Bindings.Count, Enabled);
    }

    public bool Enabled
    {
        get => _config.Enabled;
        set
        {
            _config.Enabled = value;
            Save();
        }
    }

    public bool Paused { get; set; }

    public IEnumerable<string> Dollies => _config.Bindings.Select(b => b.Target.Dolly).OfType<string>();

    public IReadOnlyList<string>? GetHotkey(HotkeyTarget target) =>
        _config.Bindings.Find(b => b.Target == target) is { } binding ? GetKeyNames(binding.Key, binding.Modifiers) : null;

    public void SetHotkey(HotkeyTarget target, Keys key, uint modifiers)
    {
        _config.Bindings.RemoveAll(b => b.Target != target && b.Key == key && b.Modifiers == modifiers);

        // Replaced in place, so that the list keeps its order
        var binding = new HotkeyBinding(target, key, modifiers);
        var index = _config.Bindings.FindIndex(b => b.Target == target);
        if (index < 0) _config.Bindings.Add(binding);
        else _config.Bindings[index] = binding;
        Save();
    }

    public void ClearHotkey(HotkeyTarget target)
    {
        if (_config.Bindings.RemoveAll(b => b.Target == target) > 0) Save();
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, JsonSerializer.Serialize(_config, JsonOptions));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && Enabled && !Paused && (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN))
        {
            var key = (Keys)Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam).vkCode;
            var binding = _config.Bindings.Find(b => b.Key == key);

            // Windows updates a key's state after this call, so a key that is already down is repeating.
            if (binding != null && !IsDown(key))
            {
                var modifiers = GetModifiers();
                binding = _config.Bindings.Find(b => b.Key == key && b.Modifiers == modifiers);
                if (binding != null)
                {
                    _logger.LogInformation("Hotkey pressed: {Target}", binding.Target);
                    // Windows drops a hook that takes too long to return.
                    Task.Run(() => Pressed?.Invoke(this, binding.Target));
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    // Control.ModifierKeys falls behind while another window has focus.
    private static uint GetModifiers()
    {
        var modifiers = MOD_NONE;
        if (IsDown(Keys.ControlKey)) modifiers |= MOD_CONTROL;
        if (IsDown(Keys.Menu)) modifiers |= MOD_ALT;
        if (IsDown(Keys.ShiftKey)) modifiers |= MOD_SHIFT;
        if (IsDown(Keys.LWin) || IsDown(Keys.RWin)) modifiers |= MOD_WIN;
        return modifiers;
    }

    private static bool IsDown(Keys key) => GetAsyncKeyState((int)key) < 0;

    public const uint MOD_NONE    = 0x0000;
    public const uint MOD_ALT     = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT   = 0x0004;
    public const uint MOD_WIN     = 0x0008;
    
    public static IReadOnlyList<string> GetKeyNames(Keys key, uint modifiers)
    {
        var parts = new List<string>();

        if ((modifiers & MOD_CONTROL) != 0)
            parts.Add("Ctrl");
        if ((modifiers & MOD_ALT) != 0)
            parts.Add("Alt");
        if ((modifiers & MOD_SHIFT) != 0)
            parts.Add("Shift");
        if ((modifiers & MOD_WIN) != 0)
            parts.Add("Win");
        if (key != Keys.None)
            parts.Add(GetKeyName(key));

        return parts;
    }

    private static string GetKeyName(Keys key)
    {
        // Keys calls these "Next" and "Capital".
        if (key == Keys.PageDown) return nameof(Keys.PageDown);
        if (key == Keys.CapsLock) return nameof(Keys.CapsLock);

        // Digits and punctuation show what the key types; Keys calls them "D1" and "OemMinus".
        var isCharacter = key is >= Keys.D0 and <= Keys.D9 or >= Keys.OemSemicolon and <= Keys.OemBackslash;
        var character = isCharacter ? (char)MapVirtualKey((uint)key, MAPVK_VK_TO_CHAR) : '\0';
        return character != '\0' ? character.ToString() : key.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public int vkCode;
        public int scanCode;
        public int flags;
        public int time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const uint MAPVK_VK_TO_CHAR = 2;

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
