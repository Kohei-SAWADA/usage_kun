using System.Runtime.InteropServices;
using System.Text;

namespace UsageKun.Core;

// Explicit diagnostic only. A matching name on the current process PATH
// establishes neither a trusted executable nor support for usage reporting.
public static class AntigravityPathCheck
{
    public static string Check()
    {
        if (!OperatingSystem.IsWindows()) return "P9";
        try { return Inspect(Environment.GetEnvironmentVariable("PATH"), LocalFixedDrive, Attributes); }
        catch { return "P9"; }
    }

    internal static bool IsEligibleFolder(string folder) =>
        OperatingSystem.IsWindows() && !folder.Contains(';') && DirectoryName(folder) == folder &&
        Inspect(folder, LocalFixedDrive, Attributes) == "P1";

    // Inject the two metadata operations so checks never touch the user's PATH.
    internal static string Inspect(string? path, Func<string, bool> fixedDrive,
        Func<string, FileAttributes?> attributes)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 32767) return "P9";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int hits = 0, budget = 512, entries = 0;
        bool incomplete = false;
        foreach (var entry in Entries(path))
        {
            if (++entries > 128 || budget <= 0) { incomplete = true; break; }
            var directory = DirectoryName(entry);
            if (directory == null) { incomplete = true; continue; }
            if (!seen.Add(directory)) continue;

            try
            {
                var root = directory[..3];
                if (!fixedDrive(root)) { incomplete = true; continue; }
                // Inspect every ancestor first, including the root. Never look
                // below a link, mount point, cloud placeholder or unreadable path.
                var candidate = directory + (directory.Length == 3 ? "" : @"\") + "agy.exe";
                for (int n = 3; ; )
                {
                    if (--budget < 0) { incomplete = true; break; }
                    var metadata = attributes(candidate[..n]);
                    if (metadata == null) break; // A known missing component.
                    const FileAttributes skip = FileAttributes.ReparsePoint | FileAttributes.Device |
                        FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;
                    if ((metadata.Value & skip) != 0) { incomplete = true; break; }
                    bool folder = (metadata.Value & FileAttributes.Directory) != 0;
                    if (n == candidate.Length)
                    {
                        if (!folder && ++hits == 2) return "P2";
                        break;
                    }
                    if (!folder) break;
                    int slash = candidate.IndexOf('\\', n + 1);
                    n = slash < 0 ? candidate.Length : slash;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                incomplete = true;
            }
        }
        return hits == 1 ? "P1" : incomplete ? "P3" : "P0";
    }

    private static IEnumerable<string> Entries(string path)
    {
        // A semicolon inside quotes must never introduce an extra search root.
        bool quoted = false;
        int start = 0;
        for (int i = 0; i < path.Length; i++)
        {
            if (path[i] == '"') quoted = !quoted;
            if (path[i] != ';' || quoted) continue;
            yield return path[start..i];
            start = i + 1;
        }
        yield return path[start..];
    }

    private static string? DirectoryName(string entry)
    {
        if (entry.Length >= 2 && entry[0] == '"' && entry[^1] == '"') entry = entry[1..^1];
        if (entry.Length is < 3 or > 1024 || !char.IsAsciiLetter(entry[0]) ||
            entry[1] != ':' || entry[2] != '\\') return null;
        if (entry.Length > 3 && entry.EndsWith('\\')) entry = entry[..^1];
        if (entry.Length == 3) return entry;
        foreach (var part in entry[3..].Split('\\'))
        {
            if (part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
                part.Any(c => char.IsControl(c) || "<>:\"/|?*%;".Contains(c))) return null;
            // Win32 device names can also include extensions and spaces before a dot.
            var name = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$" ||
                name.Length == 4 && (name[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(name[3]))
                return null;
        }
        return entry;
    }

    // Reject mapped, redirected and substituted letters before asking for
    // drive type or any file attributes. Do not enumerate devices or drives.
    private static bool LocalFixedDrive(string root)
    {
        var target = new StringBuilder(1024);
        if (QueryDosDeviceW(root[..2], target, target.Capacity) == 0) return false;
        return LocalVolume(target.ToString()) && GetDriveTypeW(root) == 3; // DRIVE_FIXED
    }

    internal static bool LocalVolume(string target)
    {
        const string prefix = @"\Device\HarddiskVolume";
        return target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            target.Length > prefix.Length && target[prefix.Length..].All(char.IsAsciiDigit);
    }

    private static FileAttributes? Attributes(string path)
    {
        uint value = GetFileAttributesW(path);
        if (value != uint.MaxValue) return (FileAttributes)value;
        if (Marshal.GetLastPInvokeError() is 2 or 3) return null;
        throw new IOException();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint QueryDosDeviceW(string name, StringBuilder target, int capacity);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetDriveTypeW(string root);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetFileAttributesW(string path);
}
