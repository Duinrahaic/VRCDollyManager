using System.Text.Json;
using System.Text.Json.Serialization;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.NuGet;
using Velopack.Sources;
using VRCDollyManager.Extensions;
using VRCDollyManager.Models;

namespace VRCDollyManager.Services;

public enum UpdateStatus
{
    UpToDate,
    Checking,
    Available,
    Downloading,
    Ready,
    Failed
}

/// <summary>
/// Checks GitHub releases on the chosen channel. With automatic updates on, new versions download in the
/// background and install on the next start; the app never restarts itself, because the user may be in VR.
/// </summary>
public sealed class UpdateService : IHostedService, IDisposable
{
    private const string RepoUrl = "https://github.com/Duinrahaic/VRCDollyManager";

    // Velopack channel names, shared with the release workflows.
    private const string StableChannel = "win";
    private const string DevChannel = "dev";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ILogger<UpdateService> _logger;
    private readonly UpdateSettings _settings;
    private readonly SemaphoreSlim _busy = new(1, 1);
    private UpdateManager? _manager;
    private UpdateInfo? _update;
    private Timer? _timer;

    public event Action? Changed;

    /// <summary>False when running a build that wasn't installed, such as one started from the IDE.</summary>
    public static bool IsInstalled => VelopackLocator.Current.CurrentlyInstalledVersion is not null;

    public bool AutoUpdate => _settings.AutoUpdate;
    public UpdateChannel Channel => ChosenChannel(_settings);
    public UpdateStatus Status { get; private set; } = UpdateStatus.UpToDate;
    public int DownloadProgress { get; private set; }
    public string? NewVersion => _update?.TargetFullRelease.Version.ToString();

    /// <summary>True when the update moves to a lower version, such as switching from Dev back to Stable.</summary>
    public bool IsChannelSwitch => _update?.IsDowngrade == true;

    /// <summary>The channel the running build was packed for.</summary>
    private static UpdateChannel InstalledChannel =>
        VelopackLocator.Current.Channel == DevChannel ? UpdateChannel.Dev : UpdateChannel.Stable;

    public UpdateService(ILogger<UpdateService> logger)
    {
        _logger = logger;
        _settings = LoadSettings();
    }

    /// <summary>
    /// Installs an update that was downloaded earlier, then starts the new version. Returns when there is none.
    /// This replaces Velopack's own install on startup, which skips lower versions, ignores the chosen channel and
    /// would close a copy of the app that is already running. Call it only while holding the single-instance mutex.
    /// </summary>
    public static void InstallPending(string[] args)
    {
        if (!IsInstalled)
            return;

        try
        {
            var settings = LoadSettings();
            if (settings.AutoUpdate && FindPending(ChosenChannel(settings)) is { } package)
                CreateManager(ChosenChannel(settings)).ApplyUpdatesAndRestart(package, args);
        }
        catch (Exception ex)
        {
            // A failed install must not stop the app from starting.
            VelopackLocator.Current.Log.Error(ex, "Could not install the downloaded update");
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!IsInstalled)
        {
            _logger.LogInformation("Not an installed build; update checks are off");
            return Task.CompletedTask;
        }

        _manager = CreateManager(Channel);
        _timer = new Timer(_ => _ = CheckAsync(), null, TimeSpan.Zero, CheckInterval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    /// <summary>Checks for an update and, with automatic updates on, downloads it. Skipped while another check or download runs.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || !await _busy.WaitAsync(0))
            return;

        // Keep showing a known update while re-checking, and when the check fails.
        var known = Status is UpdateStatus.Available or UpdateStatus.Ready;
        try
        {
            if (!known)
            {
                _update = null;
                SetStatus(UpdateStatus.Checking);
            }

            _update = await _manager.CheckForUpdatesAsync();
            if (_update is null)
            {
                SetStatus(UpdateStatus.UpToDate);
                return;
            }

            // A failure from here on is about this download, not the check.
            known = false;
            _logger.LogInformation("Update available: {Version} on {Channel}", NewVersion, Channel);
            if (FindPending(Channel)?.Version == _update.TargetFullRelease.Version)
                SetStatus(UpdateStatus.Ready);
            else if (AutoUpdate)
                await DownloadAsync(_manager, _update);
            else
                SetStatus(UpdateStatus.Available);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update check failed");
            if (!known)
                SetStatus(UpdateStatus.Failed);
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>Downloads the update if needed, then closes the app, installs it and starts the new version.</summary>
    public async Task InstallAsync()
    {
        await _busy.WaitAsync();
        try
        {
            if (_manager is null || _update is null)
                return;
            if (Status != UpdateStatus.Ready)
                await DownloadAsync(_manager, _update);

            _logger.LogInformation("Restarting to install {Version}", NewVersion);
            // Keeps launch arguments, such as the ones SteamVR passes.
            _manager.ApplyUpdatesAndRestart(_update.TargetFullRelease, Environment.GetCommandLineArgs()[1..]);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update install failed");
            SetStatus(UpdateStatus.Failed);
        }
        finally
        {
            _busy.Release();
        }
    }

    public Task SetAutoUpdateAsync(bool autoUpdate)
    {
        _settings.AutoUpdate = autoUpdate;
        return ApplySettingsAsync();
    }

    public Task SetChannelAsync(UpdateChannel channel)
    {
        _settings.Channel = channel;
        return ApplySettingsAsync();
    }

    /// <summary>Saves the settings, then checks again on the chosen channel.</summary>
    private async Task ApplySettingsAsync()
    {
        SaveSettings(_settings);

        // Waits for a running check or download to finish first.
        await _busy.WaitAsync();
        try
        {
            _manager = CreateManager(Channel);
            _update = null;
            SetStatus(UpdateStatus.UpToDate);
        }
        finally
        {
            _busy.Release();
        }

        await CheckAsync();
    }

    private async Task DownloadAsync(UpdateManager manager, UpdateInfo update)
    {
        DownloadProgress = 0;
        SetStatus(UpdateStatus.Downloading);
        await manager.DownloadUpdatesAsync(update, progress =>
        {
            DownloadProgress = progress;
            Changed?.Invoke();
        });
        SetStatus(UpdateStatus.Ready);
    }

    private void SetStatus(UpdateStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private static UpdateManager CreateManager(UpdateChannel channel)
    {
        var options = new UpdateOptions
        {
            ExplicitChannel = ChannelName(channel),
            // Leaving the channel this build came from can mean a lower version, e.g. Dev back to Stable.
            AllowVersionDowngrade = channel != InstalledChannel
        };
        return new UpdateManager(new GithubSource(RepoUrl, null, channel == UpdateChannel.Dev), options);
    }

    /// <summary>Finds a downloaded package that isn't installed yet, ignoring one left over from another channel.</summary>
    private static VelopackAsset? FindPending(UpdateChannel channel)
    {
        var locator = VelopackLocator.Current;
        var package = locator.GetLatestLocalFullPackage();
        if (package is null)
            return null;

        var packageChannel = new ZipPackage(Path.Combine(locator.PackagesDir!, package.FileName)).Channel;
        if (packageChannel != ChannelName(channel))
            return null;

        return channel != InstalledChannel || package.Version > locator.CurrentlyInstalledVersion! ? package : null;
    }

    private static UpdateChannel ChosenChannel(UpdateSettings settings) => settings.Channel ?? InstalledChannel;

    private static string ChannelName(UpdateChannel channel) =>
        channel == UpdateChannel.Dev ? DevChannel : StableChannel;

    private static UpdateSettings LoadSettings()
    {
        var path = DollyManagerFilePaths.GetUpdateSettingsPath();
        if (!File.Exists(path))
            return new UpdateSettings();

        try
        {
            return JsonSerializer.Deserialize<UpdateSettings>(File.ReadAllText(path), JsonOptions) ?? new UpdateSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Unreadable settings must not stop the app from starting.
            VelopackLocator.Current.Log.Error(ex, "Could not read the update settings; using the defaults");
            return new UpdateSettings();
        }
    }

    private static void SaveSettings(UpdateSettings settings)
    {
        DollyManagerFilePaths.CreateFolder(DollyManagerFilePaths.GetDollyManagerFolder());
        File.WriteAllText(DollyManagerFilePaths.GetUpdateSettingsPath(), JsonSerializer.Serialize(settings, JsonOptions));
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _busy.Dispose();
    }
}
