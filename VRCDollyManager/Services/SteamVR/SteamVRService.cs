using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Valve.VR;
using VRCDollyManager.Models;

namespace VRCDollyManager.Services.SteamVR;

/// <summary>
/// Connects to SteamVR whenever it is running. SteamVR is optional, and this never starts it.
/// </summary>
public class SteamVrService(ILogger<SteamVrService> logger) : BackgroundService, ISteamVrService
{
    private const string ServerProcess = "vrserver";
    private const string ManifestFile = "manifest.vrmanifest";
    private static readonly TimeSpan ConnectInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly uint EventSize = (uint)Marshal.SizeOf<VREvent_t>();

    // Disconnecting unloads OpenVR, so it must not happen during a call from another thread.
    private readonly object _openVr = new();

    // The SteamVR last connected to. Its process stays for a while after it tells apps to quit.
    private int? _serverId;

    public event Action? Changed;

    public bool IsConnected { get; private set; }

    public bool AutoLaunch { get; private set; }

    public bool TrySetAutoLaunch(bool enabled)
    {
        lock (_openVr)
        {
            if (!IsConnected || (enabled && !TryRegister()))
                return false;

            if (!Succeeded(OpenVR.Applications.SetApplicationAutoLaunch(AppConstants.VrApplicationName, enabled),
                    enabled ? "turn on auto-launch" : "turn off auto-launch"))
                return false;

            AutoLaunch = enabled;
        }

        logger.LogInformation("SteamVR auto-launch turned {State}.", enabled ? "on" : "off");
        Changed?.Invoke();
        return true;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => MonitorAsync(stoppingToken), stoppingToken);

    private async Task MonitorAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (IsConnected)
                    Poll();
                else
                    TryConnect();

                await Task.Delay(IsConnected ? PollInterval : ConnectInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            Disconnect();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SteamVR support stopped working.");
            Disconnect();
        }
    }

    private void TryConnect()
    {
        var servers = GetServerIds();
        if (servers.Length == 0 || (_serverId is { } previous && servers.Contains(previous)))
            return;

        lock (_openVr)
        {
            // Background only attaches to a running SteamVR. Other application types would start it.
            var error = EVRInitError.None;
            OpenVR.Init(ref error, EVRApplicationType.VRApplication_Background);
            if (error != EVRInitError.None)
            {
                logger.LogDebug("SteamVR isn't ready: {Error}", error);
                return;
            }

            _serverId = servers[0];
            IsConnected = true;
            AutoLaunch = ReadAutoLaunch();
        }

        logger.LogInformation("Connected to SteamVR. VR mode: {IsVRMode}", AppFlags.IsVRMode);
        Changed?.Invoke();
    }

    private void Poll()
    {
        if (HasQuit())
        {
            logger.LogInformation("SteamVR is closing.");
            Disconnect();
            if (AppFlags.IsVRMode)
                Environment.Exit(0);
            return;
        }

        // It can also be changed in SteamVR's own settings.
        bool changed;
        lock (_openVr)
        {
            var autoLaunch = ReadAutoLaunch();
            changed = autoLaunch != AutoLaunch;
            AutoLaunch = autoLaunch;
        }

        if (changed)
            Changed?.Invoke();
    }

    private bool HasQuit()
    {
        lock (_openVr)
        {
            var vrEvent = new VREvent_t();
            while (OpenVR.System.PollNextEvent(ref vrEvent, EventSize))
            {
                if (vrEvent.eventType == (uint)EVREventType.VREvent_Quit)
                    return true;
            }

            return false;
        }
    }

    /// <remarks>
    /// Must follow a quit event within five seconds. Otherwise OpenVR aborts this process, and SteamVR may kill it.
    /// </remarks>
    private void Disconnect()
    {
        lock (_openVr)
        {
            if (!IsConnected)
                return;

            OpenVR.Shutdown();
            IsConnected = false;
            AutoLaunch = false;
        }

        Changed?.Invoke();
    }

    private static bool ReadAutoLaunch() =>
        OpenVR.Applications.IsApplicationInstalled(AppConstants.VrApplicationName)
        && OpenVR.Applications.GetApplicationAutoLaunch(AppConstants.VrApplicationName);

    /// <summary>Registers this copy of the app with SteamVR, without auto-launch.</summary>
    private bool TryRegister()
    {
        var applications = OpenVR.Applications;
        var manifest = Path.Join(AppContext.BaseDirectory, ManifestFile);
        var isInstalled = applications.IsApplicationInstalled(AppConstants.VrApplicationName);
        if (isInstalled)
        {
            var registered = GetRegisteredManifest();
            if (string.Equals(registered, manifest, StringComparison.OrdinalIgnoreCase))
                return true;

            // The app has moved, and SteamVR would keep opening the old copy.
            Succeeded(applications.RemoveApplicationManifest(registered), "unregister the old copy");
        }

        if (!Succeeded(applications.AddApplicationManifest(manifest, false), "register"))
            return false;

        // SteamVR remembers auto-launch for apps that were unregistered, so a new registration could start with it on.
        return isInstalled
               || Succeeded(applications.SetApplicationAutoLaunch(AppConstants.VrApplicationName, false), "register without auto-launch");
    }

    private static string GetRegisteredManifest()
    {
        var folder = new StringBuilder(1024);
        var error = EVRApplicationError.None;
        OpenVR.Applications.GetApplicationPropertyString(AppConstants.VrApplicationName,
            EVRApplicationProperty.WorkingDirectory_String, folder, (uint)folder.Capacity, ref error);
        return Path.GetFullPath(Path.Join(folder.ToString(), ManifestFile));
    }

    private bool Succeeded(EVRApplicationError error, string action)
    {
        if (error == EVRApplicationError.None)
            return true;

        logger.LogError("SteamVR couldn't {Action}: {Error}", action, error);
        return false;
    }

    private static int[] GetServerIds()
    {
        var processes = Process.GetProcessesByName(ServerProcess);
        var ids = Array.ConvertAll(processes, process => process.Id);
        Array.ForEach(processes, process => process.Dispose());
        return ids;
    }
}
