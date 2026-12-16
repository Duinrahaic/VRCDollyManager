namespace VRCDollyManager.Models;

public static class AppFlags
{
    /// <summary>Whether SteamVR started the app. Set by the arguments in manifest.vrmanifest.</summary>
    public static bool IsVRMode { get; private set; }

    public static void CheckArgs(string[] args)
    {
        var mode = Array.IndexOf(args, "--mode");
        IsVRMode = mode >= 0 && args.ElementAtOrDefault(mode + 1) == "vr";
    }
}
