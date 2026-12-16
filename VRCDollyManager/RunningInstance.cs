using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VRCDollyManager;

/// <summary>The copy of the app that is already open when a second one is started.</summary>
internal static class RunningInstance
{
    private const int SW_RESTORE = 9;

    public static void BringToFront()
    {
        using var current = Process.GetCurrentProcess();
        var window = Process.GetProcessesByName(current.ProcessName)
            .Where(p => p.Id != current.Id && p.SessionId == current.SessionId)
            .Select(p => p.MainWindowHandle)
            .FirstOrDefault(handle => handle != IntPtr.Zero);
        if (window == IntPtr.Zero) return;

        if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
        SetForegroundWindow(window);
    }

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
}
