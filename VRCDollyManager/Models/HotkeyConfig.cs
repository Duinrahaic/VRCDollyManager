using System.Windows.Forms;

namespace VRCDollyManager.Models;

public enum HotkeyAction
{
    Play,
    Stop,
    Load,
    Relative,
    MoreDelay,
    LessDelay,
    PlayChain,
    Previous,
    Next,
    Shuffle,
    Loop,
    LookAtMe,
    PlayDolly
}

/// <summary>What a hotkey does. <paramref name="Dolly"/> is the file name for <see cref="HotkeyAction.PlayDolly"/>.</summary>
public record HotkeyTarget(HotkeyAction Action, string? Dolly = null);

public record HotkeyBinding(HotkeyTarget Target, Keys Key, uint Modifiers);

public class HotkeyConfig
{
    public bool Enabled { get; set; }
    public List<HotkeyBinding> Bindings { get; set; } = new();
}
