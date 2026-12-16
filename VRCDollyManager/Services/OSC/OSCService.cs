using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using LucHeart.CoreOSC;
using OscQueryLibrary;
using VRCDollyManager.Models;

namespace VRCDollyManager.Services.OSC;

/// <summary>
/// Finds VRChat over OSCQuery and exchanges OSC messages with it.
/// UDP can't report a closed connection, and OscQueryLibrary reports each VRChat instance only once, when it
/// first appears. So VRChat counts as connected while its OSC port is open on this PC.
/// </summary>
public class OscService : IDisposable, IOscService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MinSearchRetry = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxSearchRetry = TimeSpan.FromMinutes(1);

    public event EventHandler<OscSubscriptionEvent>? OnOscMessageReceived;
    public event EventHandler<OSCServiceConnectionEvent>? OnConnectionStateChanged;

    private readonly ILogger<OscService> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _lock = new();
    private OscQueryServer? _server;
    private volatile OscDuplex? _connection;
    private int _vrChatPort;

    public int? ListeningPort { get; private set; }
    public bool IsConnected { get; private set; }

    public OscService(ILogger<OscService> logger)
    {
        _logger = logger;
        _logger.LogInformation("Initialized OSCService");

        Start();
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        _ = Task.Run(MonitorConnectionAsync);
    }

    public void RestartService()
    {
        lock (_lock)
        {
            Stop();
            Start();
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            Close();
            UpdateConnectionState();
        }
    }

    public void Start()
    {
        if (OperatingSystem.IsBrowser()) return;

        lock (_lock)
        {
            if (_server != null)
            {
                _logger.LogWarning("OSC Service already started");
                return;
            }

            try
            {
                _server = new OscQueryServer("VDM", IPAddress.Loopback);
                _server.FoundVrcClient += FoundVrcClient;
                _server.Start();
                _logger.LogInformation("OSC Query Server Started");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OSC Failed");
            }
        }
    }

    private Task FoundVrcClient(OscQueryServer oscQueryServer, IPEndPoint ipEndPoint)
    {
        lock (_lock)
        {
            if (oscQueryServer != _server) return Task.CompletedTask;

            _logger.LogInformation("Found VRC client at {EndPoint}", ipEndPoint);
            CloseConnection();

            try
            {
                _logger.LogInformation("Starting listening for VRC client at {Port}", oscQueryServer.OscReceivePort);
                var connection = new OscDuplex(new IPEndPoint(ipEndPoint.Address, oscQueryServer.OscReceivePort), ipEndPoint);
                _connection = connection;
                _vrChatPort = ipEndPoint.Port;
                ListeningPort = oscQueryServer.OscReceivePort;
                _ = Task.Run(() => ReceiverLoopAsync(connection));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not connect to VRC client at {EndPoint}", ipEndPoint);
            }

            UpdateConnectionState();
        }

        return Task.CompletedTask;
    }

    private void UpdateConnectionState()
    {
        // Raised inside the lock so that subscribers see the changes in order.
        lock (_lock)
        {
            var connected = _connection != null && IsUdpPortOpen(_vrChatPort);
            if (connected == IsConnected) return;

            IsConnected = connected;
            _logger.LogInformation("OSC Connection state changed: {State}", connected ? "Connected" : "Disconnected");
            OnConnectionStateChanged?.Invoke(this, new OSCServiceConnectionEvent(connected, ListeningPort));
        }
    }

    private static bool IsUdpPortOpen(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(endPoint => endPoint.Port == port);

    /// <summary>
    /// Keeps <see cref="IsConnected"/> current. While VRChat is running but not connected, also restarts the search,
    /// because an instance that was found but didn't answer is never reported again.
    /// </summary>
    private async Task MonitorConnectionAsync()
    {
        var retry = MinSearchRetry;
        var searching = Stopwatch.StartNew();
        using var timer = new PeriodicTimer(CheckInterval);

        while (!_cts.IsCancellationRequested)
            try
            {
                await timer.WaitForNextTickAsync(_cts.Token);
                UpdateConnectionState();

                if (!IsConnected && searching.Elapsed < retry) continue;
                if (IsConnected || _server == null || !IsVrChatRunning())
                {
                    retry = MinSearchRetry;
                    searching.Restart();
                    continue;
                }

                _logger.LogInformation("VRChat is running but not connected; searching again");
                RestartService();

                // OscQueryServer leaves its HTTP listener open when disposed, so don't keep restarting at a fast rate.
                retry = retry * 2 < MaxSearchRetry ? retry * 2 : MaxSearchRetry;
                searching.Restart();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not check the OSC connection");
            }
    }

    private static bool IsVrChatRunning()
    {
        var processes = Process.GetProcessesByName("VRChat");
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    private async Task ReceiverLoopAsync(OscDuplex connection)
    {
        while (connection == _connection)
            try
            {
                var message = await connection.ReceiveMessageAsync();
                OnOscMessageReceived?.Invoke(this, new OscSubscriptionEvent(message));
            }
            catch (Exception) when (connection != _connection)
            {
                return; // Closed or replaced
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
            {
                // One message wasn't delivered. Keep listening, since VRChat may still be there.
                _logger.LogWarning("VRChat did not receive an OSC message");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in receiver loop");
            }
    }

    public void SendMessage(string address, params object?[]? args)
    {
        if (OperatingSystem.IsBrowser()) return;
        if (string.IsNullOrEmpty(address)) throw new NullReferenceException("address cannot be null or empty");
        if (args == null) return;

        var connection = _connection;
        if (connection == null)
        {
            _logger.LogWarning("Could not send {Address}: VRChat is not connected", address);
            return;
        }

        _ = SendAsync(connection, new OscMessage(address, args));
    }

    private async Task SendAsync(OscDuplex connection, OscMessage message)
    {
        try
        {
            await connection.SendAsync(message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred while sending OSC message {Address}", message.Address);
        }
    }

    private void Close()
    {
        if (_server != null) _server.FoundVrcClient -= FoundVrcClient;
        _server?.Dispose();
        _server = null;
        CloseConnection();
    }

    private void CloseConnection()
    {
        // Cleared first, so that the receiver loop sees that it was closed on purpose.
        var connection = _connection;
        _connection = null;
        connection?.Dispose();
    }

    private void OnProcessExit(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _cts.Cancel();
        lock (_lock)
        {
            Close();
        }
    }
}
