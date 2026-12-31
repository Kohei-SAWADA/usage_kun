using UsageKun.Core;
using static UsageKun.Core.AntigravityPathCheck;

// Every input and metadata response is synthetic. Never invoke Check() here.
internal static class AntigravityPathChecks
{
    internal static void Run()
    {
        const string bin = @"C:\Fixture Tools\bin";
        var queries = new List<string>();
        var roots = new List<string>();
        bool Fixed(string root)
        {
            roots.Add(root);
            return root.Equals(@"C:\", StringComparison.OrdinalIgnoreCase);
        }
        string Probe(string? path, Func<string, FileAttributes?>? attributes = null)
        {
            queries.Clear();
            roots.Clear();
            return Inspect(path, Fixed, name =>
            {
                queries.Add(name);
                if (attributes != null) return attributes(name);
                return name.EndsWith(@"\agy.exe", StringComparison.OrdinalIgnoreCase)
                    ? FileAttributes.Normal : FileAttributes.Directory;
            });
        }

        Expect(Probe(null) == "P9" && Probe("") == "P9" && Probe(new string('x', 32768)) == "P9");
        Expect(Probe(bin) == "P1" && queries.SequenceEqual(
            [@"C:\", @"C:\Fixture Tools", bin, bin + @"\agy.exe"]));
        Expect(Probe('"' + bin + "\";" + bin.ToLowerInvariant() + @"\") == "P1" && roots.Count == 1);
        Expect(Probe(@"C:\;C:\Other;" + bin) == "P2" && roots.Count == 2 &&
            queries.SequenceEqual([@"C:\", @"C:\agy.exe", @"C:\", @"C:\Other", @"C:\Other\agy.exe"]));
        Expect(Probe(bin, name => name.EndsWith("agy.exe") ? null : FileAttributes.Directory) == "P0");
        Expect(Probe(bin, _ => FileAttributes.Directory) == "P0");
        Expect(Probe(bin, _ => null) == "P0" && queries.Count == 1);
        Expect(Probe(bin, _ => throw new UnauthorizedAccessException()) == "P3" && queries.Count == 1);
        Expect(Probe(bin, _ => throw new IOException()) == "P3" && queries.Count == 1);
        Expect(Probe(@"Z:\Mapped;E:\External") == "P3" && queries.Count == 0);
        Expect(Probe(@"Z:\Mapped;" + bin) == "P1" && queries.Count == 4);
        Expect(LocalVolume(@"\Device\HarddiskVolume123") && !LocalVolume(@"\Device\HarddiskVolume") &&
            !LocalVolume(@"\Device\HarddiskVolume1\dir") && !LocalVolume(@"\Device\Mup\share") &&
            !LocalVolume(@"\??\C:\subst") && !LocalVolume(@"\Device\LanmanRedirector"));

        foreach (var unsafePath in new[]
        {
            ".", "..", ";;", @"C:bin", @"\bin", @"\\fixture\share", @"\\?\C:\bin",
            @"\\.\C:\bin", @"C:\bin\..\other", @"C:\bin\.\other", @"C:\temp:\alias",
            @"C:\bin.\local", @"C:\foo \local", @"C:\bin\\other", @"C:\%variable%\dir",
            @"C:\AUX\bin", @"C:\cOm1.txt", @"C:\LPT²", @"C:\nul .x", @"C:\fi*",
            "\"C:\\bad;C:\\other;C:\\more\"", "\"C:\\unclosed;C:\\other", @"C:/bin"
        })
            Expect(Probe(unsafePath) == "P3" && roots.Count == 0 && queries.Count == 0);

        foreach (var flag in new[] { FileAttributes.ReparsePoint, FileAttributes.Offline,
            FileAttributes.Device, (FileAttributes)0x40000, (FileAttributes)0x400000 })
        {
            Expect(Probe(bin, _ => FileAttributes.Directory | flag) == "P3" && queries.Count == 1);
            Expect(Probe(bin, name => name == @"C:\" ? FileAttributes.Directory :
                FileAttributes.Directory | flag) == "P3" && queries.Count == 2);
            Expect(Probe(bin, name => name.EndsWith("agy.exe") ? flag : FileAttributes.Directory) == "P3" &&
                queries.Count == 4);
        }
        Expect(Probe(string.Join(";", Enumerable.Repeat(bin, 129)), _ => null) == "P3" && queries.Count == 1);
    }

    private static void Expect(bool success)
    {
        if (!success) throw new InvalidOperationException("Synthetic PATH presence check failed.");
    }
}
