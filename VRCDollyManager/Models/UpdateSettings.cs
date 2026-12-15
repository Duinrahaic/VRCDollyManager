namespace VRCDollyManager.Models;

public class UpdateSettings
{
    /// <summary>
    /// Download updates in the background and install them on the next start.
    /// </summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>
    /// Release channel to follow. Null follows the channel the installed build came from.
    /// </summary>
    public UpdateChannel? Channel { get; set; }
}
