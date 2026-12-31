namespace UsageKun.Core;

// Presence only. No PATH search, command lines, file contents, login status,
// argument probing, launch, download or privilege changes. A name is not trust.
public static class AntigravityLocations
{
    public static string Check()
    {
        if (!OperatingSystem.IsWindows()) return "B9";
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Path.IsPathFullyQualified(local) || !Path.IsPathFullyQualified(profile) ||
                local.StartsWith(@"\\") || profile.StartsWith(@"\\")) return "B9";
            return Code(File.Exists(Path.Combine(local, "agy", "bin", "agy.exe")),
                File.Exists(Path.Combine(profile, ".local", "bin", "agy.exe")),
                File.Exists(Path.Combine(profile, ".gemini", "bin", "agy.exe")));
        }
        catch { return "B9"; }
    }

    // Hypotheses only, independent of the documented standalone install.
    // No broad PATH lookup or directory enumeration. A file match is not
    // authority to start a program or evidence that it implements usage.
    public static string Extra()
    {
        if (!OperatingSystem.IsWindows()) return "E9";
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!Path.IsPathFullyQualified(local) || local.StartsWith(@"\\", StringComparison.Ordinal)) return "E9";
            var desktop = Path.Combine(local, "Programs", "antigravity");
            return ExtraCode(File.Exists(Path.Combine(desktop, "resources", "bin", "agy.exe")),
                File.Exists(Path.Combine(desktop, "bin", "agy.exe")),
                File.Exists(Path.Combine(desktop, "agy.exe")));
        }
        catch { return "E9"; }
    }

    internal static string ExtraCode(bool resources, bool bin, bool root) =>
        (resources && (bin || root)) || (bin && root) ? "E4" :
        resources ? "E1" : bin ? "E2" : root ? "E3" : "E0";

    internal static string Code(bool standard, bool alternate, bool backend) =>
        standard ? "B1" : alternate ? "B2" : backend ? "B3" : "B0";
}
