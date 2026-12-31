using UsageKun.Core;
using static UsageKun.Core.AntigravitySourceProbe;

internal static class AntigravitySourceChecks
{
    internal static async Task RunAsync()
    {
        var profile = new AppConfig { SyncApproved = true, AntigravityProviderEnabled = true, AntigravityUsageEnabled = true };
        var hits = 0;
        Result Inspect(CancellationToken _) { hits++; return Result.NoSupportedOption; }
        foreach (var which in new[] { 0, 1, 2 })
        {
            var deny = profile.Clone();
            if (which == 0) deny.SyncApproved = false;
            if (which == 1) deny.AntigravityUsageEnabled = false;
            if (which == 2) deny.AntigravityProviderEnabled = false;
            Check(await AntigravitySourceProbe.RunAsync(() => deny, Inspect) == "D00" && hits == 0);
        }
        Check(await AntigravitySourceProbe.RunAsync(() => profile, Inspect) == "L08" && hits == 1);
        Check(await AntigravitySourceProbe.RunAsync(() => profile, _ =>
        {
            profile.SyncApproved = false;
            return Result.OptionSeen;
        }) == "D00");
        profile.SyncApproved = true;
        Check(await AntigravitySourceProbe.RunAsync(() => profile, _ => throw new Exception("synthetic")) == "L12");
        Check(await AntigravitySourceProbe.RunAsync(() => profile, _ => throw new OperationCanceledException()) == "L11");
        using var entered = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var pending = AntigravitySourceProbe.RunAsync(() => profile, ct =>
        {
            entered.Set();
            resume.Wait(ct);
            return Result.NoLaunchMetadata;
        });
        try
        {
            Check(entered.Wait(TimeSpan.FromSeconds(5)));
            Check(await AntigravitySourceProbe.RunAsync(() => profile, Inspect) == "L11" && hits == 1);
        }
        finally { resume.Set(); }
        Check(await pending == "L07");

        var codes = Enum.GetValues<Result>().Select(Code).ToArray();
        Check(codes.Distinct().Count() == codes.Length && codes.All(s =>
            s == "D00" || s.Length == 3 && s[0] == 'L' && s[1..].All(char.IsAsciiDigit)));
        Check(Code((Result)998) == "L12");
        foreach (var p in Enum.GetValues<Predicate>())
        {
            var query = Query(123, 45, 1, p);
            Check(query.StartsWith("SELECT ProcessId FROM Win32_Process WHERE ", StringComparison.Ordinal) &&
                query.Contains("ProcessId=123 AND ParentProcessId=45 AND SessionId=1 AND Name='language_server.exe'") &&
                !query.Contains("SELECT *") && !query.Contains("SELECT CommandLine"));
        }
        Check(Query(1, 2, 3, Predicate.LegacyOption).Contains("[_]"));
        Check(CheckShape(p => p != Predicate.LegacyOption, () => true) == Result.NoSupportedOption);
        Check(CheckShape(_ => true, () => true) == Result.OptionSeen);
        Check(CheckShape(_ => false, () => true) == Result.Changed);
        bool asked = false;
        Check(CheckShape(p =>
        {
            if (p == Predicate.LegacyOption) asked = true;
            return p == Predicate.Same;
        }, () => true) == Result.NoLaunchMetadata && !asked);
        Check(CheckShape(_ => throw new Exception("synthetic"), () => true) == Result.LookupFailed);
        int reads = 0;
        Check(CheckShape(p => p != Predicate.LegacyOption || ++reads == 1, () => true) == Result.Inconsistent);
        reads = 0;
        Check(CheckShape(_ => true, () => ++reads < 3) == Result.Changed);
        Check(CheckShape(_ => throw new Exception(), () => false) == Result.Changed);
        Check(AntigravityLocations.ExtraCode(false, false, false) == "E0" &&
            AntigravityLocations.ExtraCode(true, false, false) == "E1" &&
            AntigravityLocations.ExtraCode(false, true, false) == "E2" &&
            AntigravityLocations.ExtraCode(false, false, true) == "E3" &&
            AntigravityLocations.ExtraCode(true, false, true) == "E4");
        Console.WriteLine("PASS source diagnostics: synthetic approval gates, fixed codes, identity, projection, repeated checks and redaction");
    }

    private static void Check(bool passed)
    {
        if (!passed) throw new InvalidOperationException("Synthetic source diagnostics check failed.");
    }
}
