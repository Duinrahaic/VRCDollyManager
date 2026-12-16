using System.Text.RegularExpressions;
using VRCDollyManager.Extensions;

namespace VRCDollyManager.Services.Diagnostics;

/// <summary>
/// Removes personal details from the files in a diagnostics bundle: the Windows account and PC names, where the
/// Documents folder is (its path can name a company), and the network half of LAN addresses.
/// </summary>
public static partial class DiagnosticsScrubber
{
    private static readonly string DocumentsFolder = Path.GetDirectoryName(DollyManagerFilePaths.GetVRChatFolder())!;

    private static readonly Regex ProfilePath = CreateProfilePath();

    private static readonly Regex MachineName = new($@"(?i)\b{Regex.Escape(Environment.MachineName)}\b");

    public static string Scrub(string text)
    {
        text = text.Replace(DocumentsFolder, "<documents>", StringComparison.OrdinalIgnoreCase);
        text = ProfilePath.Replace(text, "$1<user>");
        text = MachineName.Replace(text, "<pc>");
        return LanAddress().Replace(text, "XXX.XXX.$1");
    }

    // The profile folder keeps its first name when the account is renamed, so the two can differ.
    private static Regex CreateProfilePath()
    {
        var names = new[]
            {
                Environment.UserName,
                Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
            }
            .Where(name => name.Length > 0)
            .OrderByDescending(name => name.Length)
            .Select(Regex.Escape);
        return new Regex($@"(?i)([\\/]Users[\\/]{{1,2}})(?:{string.Join('|', names)})(?=\W|$)");
    }

    // Private, link-local and carrier-grade NAT ranges. The last two numbers stay, to tell devices apart.
    [GeneratedRegex(@"(?<![\d.])(?:10\.\d{1,3}|192\.168|169\.254|172\.(?:1[6-9]|2\d|3[01])|100\.(?:6[4-9]|[7-9]\d|1[01]\d|12[0-7]))\.(\d{1,3}\.\d{1,3})(?![\d.]*\d)")]
    private static partial Regex LanAddress();
}
