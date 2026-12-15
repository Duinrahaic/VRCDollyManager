namespace VRCDollyManager.Services.SteamVR;

public interface ISteamVrService
{
    /// <summary>Raised when <see cref="IsConnected"/> or <see cref="AutoLaunch"/> changes.</summary>
    event Action? Changed;

    bool IsConnected { get; }

    /// <summary>Whether SteamVR opens this app when it starts. Known only while connected.</summary>
    bool AutoLaunch { get; }

    /// <returns><c>false</c> if SteamVR refused the change or isn't connected.</returns>
    bool TrySetAutoLaunch(bool enabled);
}
