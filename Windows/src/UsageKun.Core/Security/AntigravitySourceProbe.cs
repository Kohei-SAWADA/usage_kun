using System.Diagnostics;
using System.Runtime.Versioning;
using static UsageKun.Core.AntigravityConnection;

namespace UsageKun.Core;

// This is a compatibility check for the old Desktop discovery stage. WMI
// evaluates fixed predicates locally. Its output contains identity columns
// only. Do not request argument values, read process memory, open a socket,
// start a CLI or derive any authentication material from this check.
public static class AntigravitySourceProbe
{
    private static int _busy;
    internal enum Result
    {
        NoServer, WrongIdentity, Multiple, NoListener, Changed, LookupFailed,
        NoLaunchMetadata, NoSupportedOption, OptionSeen, Inconsistent, Unavailable,
        Busy, NoApproval
    }

    internal static string Code(Result value) => value switch
    {
        Result.NoApproval => "D00",
        Result.NoServer => "L01",
        Result.WrongIdentity => "L02",
        Result.Multiple => "L03",
        Result.NoListener => "L04",
        Result.Changed => "L05",
        Result.LookupFailed => "L06",
        Result.NoLaunchMetadata => "L07",
        Result.NoSupportedOption => "L08",
        Result.OptionSeen => "L09",
        Result.Inconsistent => "L10",
        Result.Busy => "L11",
        _ => "L12"
    };

    public static Task<string> RunAsync() =>
        RunAsync(new AppConfigStore().Load, ct => OperatingSystem.IsWindows() ? Inspect(ct) : Result.Unavailable);

    internal static async Task<string> RunAsync(Func<AppConfig> load, Func<CancellationToken, Result> inspect)
    {
        bool Approved() => load() is
            { SyncApproved: true, AntigravityProviderEnabled: true, AntigravityUsageEnabled: true };
        try
        {
            if (!Approved()) return Code(Result.NoApproval);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var token = timeout.Token;
            if (Interlocked.Exchange(ref _busy, 1) != 0) return Code(Result.Busy);
            var status = await Task.Run(() =>
            {
                try { return inspect(token); }
                finally { Volatile.Write(ref _busy, 0); }
            }).WaitAsync(token);
            return Code(Approved() ? status : Result.NoApproval);
        }
        catch (OperationCanceledException) { return Code(Result.Busy); }
        catch { return Code(Result.Unavailable); }
    }

    // Only an option *name* can match. This never establishes syntax,
    // presence of a value, token validity, account identity or API support.
    internal enum Predicate { Same, HasMetadata, LegacyOption }
    internal static string Query(int pid, int parent, int session, Predicate predicate)
    {
        if (pid <= 0 || parent <= 0 || session < 0) throw new ArgumentException();
        var filter = predicate switch
        {
            Predicate.Same => "",
            Predicate.HasMetadata => " AND CommandLine IS NOT NULL AND CommandLine <> ''",
            Predicate.LegacyOption => " AND (CommandLine LIKE '%--csrf[_]token%' OR CommandLine LIKE '%--csrf-token%')",
            _ => throw new ArgumentException()
        };
        return FormattableString.Invariant(
            $"SELECT ProcessId FROM Win32_Process WHERE ProcessId={pid} AND ParentProcessId={parent} AND SessionId={session} AND Name='language_server.exe'") + filter;
    }

    internal static Result CheckShape(Func<Predicate, bool> matches, Func<bool> current)
    {
        try
        {
            if (!current() || !matches(Predicate.Same)) return Result.Changed;
            var present = matches(Predicate.HasMetadata);
            var option = present && matches(Predicate.LegacyOption);
            if (!current() || !matches(Predicate.Same)) return Result.Changed;
            if (present != matches(Predicate.HasMetadata) ||
                (present && option != matches(Predicate.LegacyOption))) return Result.Inconsistent;
            if (!current()) return Result.Changed;
            return !present ? Result.NoLaunchMetadata : option ? Result.OptionSeen : Result.NoSupportedOption;
        }
        catch (OperationCanceledException) { throw; }
        catch { return Result.LookupFailed; }
    }

    [SupportedOSPlatform("windows")]
    private static Result Inspect(CancellationToken cancel)
    {
        using var self = Process.GetCurrentProcess();
        int sid = self.SessionId;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) return Result.Unavailable;
        var session = new WindowsSession();
        var candidates = new List<(int Id, int Parent)>();
        var query = FormattableString.Invariant(
            $"SELECT ProcessId, ParentProcessId, ExecutablePath FROM Win32_Process WHERE SessionId={sid} AND Name='language_server.exe'");
        foreach (dynamic row in session.Wmi.ExecQuery(query))
        {
            cancel.ThrowIfCancellationRequested();
            string? path = row.Properties_.Item("ExecutablePath").Value;
            if (path == null || !IsDesktopServer(path, local)) continue;
            candidates.Add(((int)row.Properties_.Item("ProcessId").Value,
                (int)row.Properties_.Item("ParentProcessId").Value));
            if (candidates.Count > 1) return Result.Multiple;
        }
        if (candidates.Count == 0) return Result.NoServer;
        var (pid, parentId) = candidates[0];
        if (pid <= 0 || parentId <= 0 || pid == parentId) return Result.WrongIdentity;
        try
        {
            using var server = Process.GetProcessById(pid);
            using var parent = Process.GetProcessById(parentId);
            var born = server.StartTime.ToUniversalTime();
            var parentBorn = parent.StartTime.ToUniversalTime();
            bool Current()
            {
                cancel.ThrowIfCancellationRequested();
                return !server.HasExited && !parent.HasExited && parentBorn <= born &&
                    server.SessionId == sid && parent.SessionId == sid &&
                    server.StartTime.ToUniversalTime() == born && parent.StartTime.ToUniversalTime() == parentBorn &&
                    IsDesktopServer(server.MainModule?.FileName ?? "", local) &&
                    IsDesktopParent(parent.MainModule?.FileName, local) &&
                    session.Owns(pid) && session.Owns(parentId) && !server.HasExited && !parent.HasExited;
            }
            if (!Current()) return Result.WrongIdentity;
            bool Listening() => AntigravityTcp.Listeners(pid).Count > 0 ||
                (System.Net.Sockets.Socket.OSSupportsIPv6 && AntigravityTcp.Listeners(pid, true).Count > 0);
            if (!Listening()) return Result.NoListener;
            bool Matches(Predicate predicate)
            {
                cancel.ThrowIfCancellationRequested();
                var seen = false;
                foreach (dynamic item in session.Wmi.ExecQuery(Query(pid, parentId, sid, predicate)))
                {
                    if (seen || (int)item.Properties_.Item("ProcessId").Value != pid) return false;
                    seen = true;
                }
                return seen;
            }
            var result = CheckShape(Matches, Current);
            return Current() && Listening() ? result : Result.Changed;
        }
        catch (OperationCanceledException) { throw; }
        catch { return Result.WrongIdentity; }
    }
}
