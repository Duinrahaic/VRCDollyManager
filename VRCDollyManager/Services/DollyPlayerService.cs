using VRCDollyManager.Extensions;
using VRCDollyManager.Models;
using VRCDollyManager.Services.OSC;

namespace VRCDollyManager.Services;

/// <summary>
/// Drives VRChat's camera dolly over OSC: importing paths, starting and stopping playback,
/// and tracking the playback and Look-At-Me state VRChat reports back.
/// </summary>
public class DollyPlayerService : IDisposable
{
    public const int MaxDelay = 5;

    /// <summary>VRChat needs a moment to apply an import before playing.</summary>
    public static readonly TimeSpan ImportSettle = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    private readonly IOscService _osc;
    private bool _relative;
    private int _delay;

    /// <summary>Raised when <see cref="IsPlaying"/>, <see cref="LoadedName"/>, <see cref="Relative"/> or <see cref="Delay"/> changes.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Raised with VRChat's reported playback state every time it sends <c>/dolly/Play</c>.</summary>
    public event EventHandler<bool>? PlaybackChanged;

    public DollyPlayerService(IOscService osc)
    {
        _osc = osc;
        _osc.OnOscMessageReceived += OnOscMessageReceived;
        _osc.OnConnectionStateChanged += OnConnectionStateChanged;
    }

    public bool IsPlaying { get; private set; }

    /// <summary>File name of the dolly last sent to VRChat, which is the one that plays. Null after VRChat closes.</summary>
    public string? LoadedName { get; private set; }

    /// <summary>The camera's Look-At-Me state as last reported by VRChat, or null if it hasn't reported one yet.</summary>
    public bool? LookAtMe { get; private set; }

    /// <summary>Load dollies relative to the player instead of at their recorded world position.</summary>
    public bool Relative
    {
        get => _relative;
        set
        {
            _relative = value;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Seconds VRChat waits before starting playback.</summary>
    public int Delay
    {
        get => _delay;
        set
        {
            _delay = Math.Clamp(value, 0, MaxDelay);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task ImportAsync(Dolly dolly)
    {
        if (!Relative)
        {
            _osc.SendMessage("/dolly/Import", dolly.GetDollyFilePath());
            SetLoaded(dolly.Name);
            return;
        }

        var path = dolly.GetRelativeDollyKeyframes();
        if (path == null) return;
        _osc.SendMessage("/dolly/Import", path);
        SetLoaded(dolly.Name);
        await Task.Delay(100);
        File.Delete(path);
    }

    /// <summary>Loads a dolly and starts it after <see cref="Delay"/>, in place of any that is playing.</summary>
    public async Task LoadAndPlayAsync(Dolly dolly)
    {
        // VRChat ignores an import while it plays.
        if (IsPlaying) await StopAsync(CancellationToken.None);
        await ImportAsync(dolly);
        await Task.Delay(ImportSettle);
        Play();
    }

    /// <summary>Starts playback after <see cref="Delay"/>.</summary>
    public void Play() => _osc.SendMessage("/dolly/PlayDelayed", (float)Delay);

    /// <summary>Starts playback immediately, skipping <see cref="Delay"/>.</summary>
    public void PlayNow() => _osc.SendMessage("/dolly/Play", true);

    /// <summary>Stops playback. Doesn't wait for VRChat to confirm, so the player can't get stuck as playing.</summary>
    public void Stop()
    {
        _osc.SendMessage("/dolly/Play", false);
        SetPlaying(false);
    }

    /// <summary>Stops playback and gives VRChat time to confirm.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var stopped = WaitForPlaybackAsync(false, StopTimeout, cancellationToken);
        Stop();
        await stopped;
    }

    public void SetLookAtMe(bool enabled) => _osc.SendMessage("/usercamera/LookAtMe", enabled);

    /// <summary>
    /// Waits until VRChat reports the given playback state. Returns false if it doesn't within <paramref name="timeout"/>.
    /// Call before sending the command that should cause the change so the report can't be missed.
    /// </summary>
    public async Task<bool> WaitForPlaybackAsync(bool playing, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, bool state)
        {
            if (state == playing) reached.TrySetResult();
        }

        PlaybackChanged += OnChanged;
        try
        {
            var finished = await Task.WhenAny(reached.Task, Task.Delay(timeout, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            return finished == reached.Task;
        }
        finally
        {
            PlaybackChanged -= OnChanged;
        }
    }

    private void OnOscMessageReceived(object? sender, OscSubscriptionEvent e)
    {
        if (e.Message.Arguments.FirstOrDefault() is not bool value) return;

        switch (e.Message.Address)
        {
            case "/dolly/Play":
                SetPlaying(value);
                PlaybackChanged?.Invoke(this, value);
                break;
            case "/usercamera/LookAtMe":
                LookAtMe = value;
                break;
        }
    }

    private void OnConnectionStateChanged(object? sender, OSCServiceConnectionEvent e)
    {
        if (e.Connected) return;
        SetPlaying(false);
        SetLoaded(null);
    }

    private void SetLoaded(string? name)
    {
        LoadedName = name;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetPlaying(bool playing)
    {
        IsPlaying = playing;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _osc.OnOscMessageReceived -= OnOscMessageReceived;
        _osc.OnConnectionStateChanged -= OnConnectionStateChanged;
    }
}
