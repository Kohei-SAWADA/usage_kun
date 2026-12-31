using System.Security.Cryptography;
using UsageKun.Core;

// No installed files, profile data, processes or network are used.
internal static class PinnedAntigravityChecks
{
    internal static void Run()
    {
        const string local = @"C:\Fixture Profile\Local";
        const string folder = local + @"\agy\bin";
        const string path = folder + @"\agy.exe";
        byte[] data = [1, 3, 5, 7];
        byte[] digest = SHA512.HashData(data);
        Check(Convert.FromHexString(PinnedAntigravity.Sha512Hex).Length == 64);
        MemoryStream? opened = null;
        (string Code, MemoryStream? Stream) Probe(Func<string, bool> eligible,
            Func<MemoryStream, string, bool> samePath, byte[]? contents = null)
        {
            opened = null;
            return PinnedAntigravity.Verify<MemoryStream>(local + @"\", eligible, name =>
            {
                if (name != path) throw new IOException();
                opened = new MemoryStream(contents ?? data, writable: false) { Position = 1 };
                return opened;
            }, samePath, digest);
        }
        bool Eligible(string name) => name == folder;
        bool Same(MemoryStream stream, string name) => ReferenceEquals(opened, stream) && name == path;
        var ok = Probe(Eligible, Same);
        using (ok.Stream)
        {
            Check(ok.Code == "V00" && ok.Stream is { CanRead: true, CanWrite: false, Position: 0 } &&
                ReferenceEquals(ok.Stream, opened));
        }
        Check(opened is { CanRead: false });
        Check(Probe(_ => false, Same) == ("V02", null) && opened == null);
        Check(Probe(Eligible, Same, [1, 3, 5, 8]) == ("V04", null) && opened is { CanRead: false });
        Check(Probe(Eligible, (_, _) => false) == ("V05", null) && opened is { CanRead: false });
        int checks = 0;
        Check(Probe(_ => ++checks == 1, Same) == ("V05", null) && opened is { CanRead: false });
        checks = 0;
        Check(Probe(Eligible, (_, _) => ++checks == 1) == ("V05", null) && opened is { CanRead: false });
        Check(Probe(Eligible, (_, _) => throw new IOException("synthetic")) == ("V03", null) &&
            opened is { CanRead: false });
    }

    private static void Check(bool passed)
    {
        if (!passed) throw new InvalidOperationException("Synthetic binary integrity check failed.");
    }
}
