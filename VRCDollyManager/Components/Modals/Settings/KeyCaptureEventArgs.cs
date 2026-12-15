using Microsoft.AspNetCore.Components;

namespace VRCDollyManager.Components.Modals.Settings;

/// <summary>
/// A key press with its Windows virtual-key code, which Blazor's own keyboard event leaves out.
/// The global hotkey hook sees the same codes. Registered in wwwroot/js/keyCapture.js.
/// </summary>
public class KeyCaptureEventArgs : EventArgs
{
    public int KeyCode { get; set; }
    public bool CtrlKey { get; set; }
    public bool AltKey { get; set; }
    public bool ShiftKey { get; set; }
}

[EventHandler("onkeycapture", typeof(KeyCaptureEventArgs), enableStopPropagation: true, enablePreventDefault: true)]
public static class EventHandlers
{
}
