using System.Diagnostics;
using Velopack;
using VRCDollyManager.Extensions;
using VRCDollyManager.Models;
using VRCDollyManager.Services;

namespace VRCDollyManager;

internal class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Must run first: handles Setup's hooks, which exit before the app starts.
        var restarted = false;
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false) // UpdateService.InstallPending does this once no other copy is running.
            .OnRestarted(_ => restarted = true)
            .Run();

        var globalMutex = new Mutex(true, @"Local\VDM.exe", out var mutexSuccess);
        if (!mutexSuccess)
        {
            Debug.Print("App is already running. Quitting...");
            globalMutex.Close();
            return;
        }

        // After an install attempt, start the app even if the update failed.
        if (!restarted)
            UpdateService.InstallPending(args);

        AppFlags.CheckArgs(args);
        SetupClient.Start(args);
        globalMutex.Close();
    }
}