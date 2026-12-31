using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsageKun.Core;

// Windows x64 agy.exe 1.6.7. This local check never starts a process or
// contacts a certificate service. PATH and other installations are ignored.
public static class PinnedAntigravity
{
    internal const string Sha512Hex =
        "59bcd55817b88e2a499e709ee45aafe8fcd79e29f5f81c160ccf292e1229e027" +
        "e25923e715b7b53ac0453b1b8580a5e7ea7312ba5c6455a3018cd072d7e9f11a";

    public static string Check()
    {
        var (code, stream) = Open();
        stream?.Dispose();
        return code;
    }

    // On success the caller owns the handle. Keep it open through any
    // separately approved operation to deny writes and deletion of this file.
    internal static (string Code, FileStream? Stream) Open()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return ("V01", null);
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            return Verify(local, AntigravityPathCheck.IsEligibleFolder,
                path => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read),
                SamePath, Convert.FromHexString(Sha512Hex));
        }
        catch { return ("V03", null); }
    }

    internal static (string Code, T? Stream) Verify<T>(string local, Func<string, bool> eligible,
        Func<string, T> open, Func<T, string, bool> samePath, byte[] digest) where T : Stream
    {
        T? file = null;
        try
        {
            if (string.IsNullOrWhiteSpace(local)) return ("V02", null);
            var folder = local.TrimEnd('\\') + @"\agy\bin";
            if (!eligible(folder)) return ("V02", null);
            var path = folder + @"\agy.exe";
            file = open(path);
            if (!samePath(file, path)) return ("V05", null);
            file.Position = 0;
            long length = file.Length;
            var actual = SHA512.HashData(file);
            if (file.Position != length || file.Length != length || !eligible(folder) || !samePath(file, path))
                return ("V05", null);
            if (!CryptographicOperations.FixedTimeEquals(actual, digest)) return ("V04", null);
            file.Position = 0;
            var verified = file;
            file = null;
            return ("V00", verified);
        }
        catch { return ("V03", null); }
        finally { file?.Dispose(); }
    }

    private static bool SamePath(FileStream file, string path)
    {
        var expected = @"\\?\" + path;
        var actual = new StringBuilder(expected.Length + 1);
        return GetFinalPathNameByHandleW(file.SafeFileHandle, actual, actual.Capacity, 0) == expected.Length &&
            string.Equals(expected, actual.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, int capacity, uint flags);
}
