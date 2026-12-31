using System.Diagnostics;
using System.Text;

namespace UsageKun.Core;

internal enum CliFailure { None, NotInstalled, Untrusted, Version, Session, Failed, Timeout, Output, Approval }

internal sealed class CliResult(CliFailure failure, string? json = null)
{
    internal CliFailure Failure { get; } = failure;
    internal string? Json { get; } = json;
    public override string ToString() => nameof(CliResult);
}

// Only the exact, separately verified Windows CLI release is eligible.
// Provider refreshes perform a status check and one noninteractive quota read.
internal static class OfficialQuotaClient
{
    internal const int Limit = 1_048_576;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static bool Supports(string? value) =>
        Version.TryParse(value, out var version) && version.Major == 1 &&
        version >= new Version(1, 5, 28);

    internal static ProcessStartInfo Command(string path, string folder, bool checkOnly)
    {
        var info = new ProcessStartInfo
        {
            FileName = path, WorkingDirectory = folder, UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add(checkOnly ? "login" : "usage");
        info.ArgumentList.Add(checkOnly ? "--status" : "--json");
        // Keep the current user's Windows locations. Drop inherited API keys,
        // agent options, debug flags and endpoint overrides from this child.
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SystemRoot", "WINDIR", "SystemDrive", "ComSpec", "ProgramData", "ProgramFiles",
            "APPDATA", "LOCALAPPDATA", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "USERNAME",
            "TEMP", "TMP", "PATH", "PATHEXT", "PROCESSOR_ARCHITECTURE", "OS"
        };
        foreach (var key in info.Environment.Keys.Where(k => !keep.Contains(k)).ToArray())
            info.Environment.Remove(key);
        info.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
        return info;
    }

    internal static Task<CliResult> ReadAsync(Func<bool> approved, CancellationToken token) =>
        ReadCheckedAsync(approved, (status, ct) => ExecuteAsync(approved, status, ct), token);

    // Manual diagnostic approval is separate from live refresh approval.
    internal static Task<CliResult> RunOnceAsync(bool status, CancellationToken token) =>
        ExecuteAsync(() => OfficialAntigravityService.Eligible(new AppConfigStore().Load()), status, token);

    private static async Task<CliResult> ExecuteAsync(Func<bool> approved, bool status, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!approved()) return new(CliFailure.Approval);
        var (code, held) = PinnedAntigravity.Open();
        using var lockedFile = held;
        if (code == "V02") return new(CliFailure.NotInstalled);
        if (code == "V04") return new(CliFailure.Version);
        if (code != "V00" || held == null) return new(CliFailure.Untrusted);
        var info = Command(held.Name, Path.GetDirectoryName(held.Name)!, status);
        // Settings can be revoked during the SHA-512 check.
        if (!approved()) return new(CliFailure.Approval);
        token.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = info };
        if (!process.Start()) return new(CliFailure.Failed);
        void StopOwnChild()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
            catch { }
        }
        using var stop = token.Register(StopOwnChild);
        try
        {
            process.StandardInput.Close();
            var stdout = ReadOutputAsync(process.StandardOutput.BaseStream, status, token);
            var stderr = ReadOutputAsync(process.StandardError.BaseStream, true, token);
            var completion = process.WaitForExitAsync(token);
            // A broken reader must stop the child before a full pipe can block it.
            async Task Watch(Task read)
            {
                try { await read.ConfigureAwait(false); }
                catch { StopOwnChild(); throw; }
            }
            await Task.WhenAll(Watch(stdout), Watch(stderr), completion).WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                return new(status && process.ExitCode == 1 ? CliFailure.Session : CliFailure.Failed);
            return new(CliFailure.None, status ? null : await stdout.ConfigureAwait(false));
        }
        catch (InvalidDataException) { return new(CliFailure.Output); }
        catch (DecoderFallbackException) { return new(CliFailure.Output); }
        finally { StopOwnChild(); }
    }

    internal static async Task<CliResult> ReadCheckedAsync(Func<bool> approved,
        Func<bool, CancellationToken, Task<CliResult>> run, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!approved()) return new(CliFailure.Approval);
        var status = await run(true, token);
        if (status.Failure != CliFailure.None) return new(status.Failure);
        token.ThrowIfCancellationRequested();
        if (!approved()) return new(CliFailure.Approval);
        var reply = await run(false, token);
        token.ThrowIfCancellationRequested();
        return approved() ? reply : new(CliFailure.Approval);
    }

    internal static async Task<string?> ReadOutputAsync(Stream input, bool discard, CancellationToken token)
    {
        var buffer = new byte[8192];
        int total = 0;
        using var output = new MemoryStream();
        while (true)
        {
            var size = await input.ReadAsync(buffer, token);
            if (size == 0) break;
            total += size;
            if (total > Limit) throw new InvalidDataException();
            if (!discard) output.Write(buffer, 0, size);
        }
        return discard ? null : Utf8.GetString(output.GetBuffer(), 0, total);
    }
}
