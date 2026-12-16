using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using VRCDollyManager.Extensions;
using VRCDollyManager.Models;
using VRCDollyManager.Services.Logger;
using VRCDollyManager.Services.OSC;
using VRCDollyManager.Services.SteamVR;

namespace VRCDollyManager.Services.Diagnostics;

/// <summary>A sent bundle: the code the user gives the developer, and when the server deletes the bundle.</summary>
public sealed record DiagnosticsReceipt(string Code, DateTimeOffset ExpiresAt);

/// <summary>
/// Zips the latest log, the settings and system details with personal details removed, and sends the zip to the
/// developer's diagnostics endpoint, which returns a short code and deletes the bundle after 48 hours.
/// </summary>
public sealed class DiagnosticsService(
    ILogger<DiagnosticsService> logger,
    DollyFileWatcherService dollyService,
    IOscService osc,
    ISteamVrService vr)
{
    private const string Endpoint = "https://api.duinrahaic.app/api/diagnostics";

    /// <summary>The endpoint's upload limit, 10 MiB.</summary>
    private const int MaxBundleBytes = 10 * 1024 * 1024;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private Timer? _expiry;

    /// <summary>Raised when a send starts or ends and when the receipt expires.</summary>
    public event Action? Changed;

    public bool IsSending { get; private set; }

    /// <summary>What to tell the user when the last send failed.</summary>
    public string? Error { get; private set; }

    /// <summary>
    /// The last bundle sent since the app started, until the server deletes it, so its code stays on screen after
    /// Settings is closed.
    /// </summary>
    public DiagnosticsReceipt? Receipt { get; private set; }

    /// <summary>Sends a bundle. The outcome is in <see cref="Receipt"/> or <see cref="Error"/>.</summary>
    public async Task SendAsync()
    {
        if (IsSending)
            return;

        IsSending = true;
        Error = null;
        Changed?.Invoke();
        try
        {
            using var content = new ByteArrayContent(await Task.Run(CreateBundle));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            using var response = await Http.PostAsync(Endpoint, content);
            response.EnsureSuccessStatusCode();

            var receipt = await response.Content.ReadFromJsonAsync<DiagnosticsReceipt>();
            if (receipt is not { Code.Length: > 0 })
                throw new JsonException("The diagnostics endpoint returned no code.");

            SetReceipt(receipt);
            logger.LogInformation("Sent diagnostics as {Code}, kept until {ExpiresAt:u}", receipt.Code, receipt.ExpiresAt);
        }
        // A file that can't be read, an endpoint that can't be reached or refuses, or a malformed reply.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException
                                       or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Could not send diagnostics");
            Error = ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }
                ? "Try again in a minute"
                : "Couldn't send. Try again later";
        }
        finally
        {
            IsSending = false;
            Changed?.Invoke();
        }
    }

    private void SetReceipt(DiagnosticsReceipt receipt)
    {
        Receipt = receipt;
        _expiry?.Dispose();
        var remaining = receipt.ExpiresAt - DateTimeOffset.Now;
        _expiry = new Timer(_ =>
        {
            Receipt = null;
            Changed?.Invoke();
        }, null, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// The log's latest lines matter most, so its older half is cut until the bundle fits the upload limit.
    /// </summary>
    private byte[] CreateBundle()
    {
        var files = new List<(string Name, string Text)> { ("system.txt", GetSystemReport()) };
        foreach (var path in new[] { DollyManagerFilePaths.GetVDMConfigPath(), DollyManagerFilePaths.GetUpdateSettingsPath() })
        {
            if (File.Exists(path))
                files.Add((Path.GetFileName(path), ReadScrubbed(path)));
        }

        if (AppLog.FindLatest() is not { } logPath)
            return Zip(files);

        var log = ReadScrubbed(logPath);
        while (true)
        {
            var zip = Zip(files.Append((Path.GetFileName(logPath), log)));
            if (zip.Length <= MaxBundleBytes || log.Length == 0)
                return zip;
            log = log[((log.Length + 1) / 2)..];
        }
    }

    private string GetSystemReport() => $"""
        Dolly Manager {dollyService.GetVersion()} ({(UpdateService.IsInstalled ? $"{UpdateService.InstalledChannel} channel" : "not installed")})
        OS {RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}
        Runtime {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture}
        VRChat {(osc.IsConnected ? "connected" : "disconnected")}
        SteamVR {(vr.IsConnected ? "connected" : "disconnected")}, {(AppFlags.IsVRMode ? "started the app" : "didn't start the app")}
        Created {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
        """;

    // The log is still open for writing.
    private static string ReadScrubbed(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return DiagnosticsScrubber.Scrub(reader.ReadToEnd());
    }

    private static byte[] Zip(IEnumerable<(string Name, string Text)> files)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        return buffer.ToArray();
    }
}
