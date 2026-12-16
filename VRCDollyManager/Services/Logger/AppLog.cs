using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using Serilog;
using Serilog.Events;

namespace VRCDollyManager.Services.Logger;

/// <summary>
/// The log file a user can send when reporting a problem. Start, close and crash lines mark where each run begins and
/// how it ended; a log that stops without one was ended from outside, such as by End task or a power loss.
/// </summary>
public static class AppLog
{
    // Roaming AppData, because Documents is often synced and Velopack replaces its folder in Local AppData.
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VRCDollyManager", "logs");

    private static Serilog.ILogger Lifetime => Log.ForContext(typeof(App));

    public static void Start(string[] args)
    {
        // Written straight to disk rather than through a queue, so a killed process loses nothing.
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning) // Entity Framework logs every query at Information.
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(Folder, "dollymanager-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "{Timestamp:HH:mm:ss.fff} {Level:u3} [{SourceContext}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Lifetime.Information("Dolly Manager {Version} starting as process {ProcessId} with arguments {Arguments}",
            version, Environment.ProcessId, args);

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Lifetime.Error(e.Exception, "A background task failed unobserved");

        // Errors in the window reach Windows Forms, which shows them and carries on. Show the same dialog after logging.
        Application.ThreadException += (_, e) =>
        {
            Lifetime.Error(e.Exception, "The window hit an error");
            using var dialog = new ThreadExceptionDialog(e.Exception);
            dialog.ShowDialog();
        };

        // Every Environment.Exit call and a return from Main end up here.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            Lifetime.Information("Dolly Manager closed");
            Log.CloseAndFlush();
        };
    }

    /// <summary>
    /// Writes the last line of a run that failed. Closing the log keeps the normal closing line from following it.
    /// </summary>
    public static void Crash(Exception? exception)
    {
        Lifetime.Fatal(exception, "Dolly Manager crashed");
        Log.CloseAndFlush();
    }

    /// <summary>Finds the newest log, or null when there is none. The date in the names sorts them.</summary>
    public static string? FindLatest() =>
        Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.log").Max(StringComparer.Ordinal) : null;

    public static void OpenFolder()
    {
        Directory.CreateDirectory(Folder);
        Process.Start(new ProcessStartInfo
        {
            FileName = Folder,
            UseShellExecute = true
        });
    }
}
