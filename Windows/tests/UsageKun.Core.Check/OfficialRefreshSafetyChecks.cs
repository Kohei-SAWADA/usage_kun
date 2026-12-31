using UsageKun.Core;

internal static class OfficialRefreshSafetyChecks
{
    internal static async Task RunAsync()
    {
        var request = new DateTimeOffset(2026, 12, 31, 16, 16, 30, TimeSpan.FromHours(9));
        var received = request.AddSeconds(10);
        const string json = """
            {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models",
            "buckets":[{"id":"gemini-5h","remaining_fraction":1,"reset_time":"2026-12-31T21:16:37+09:00"},
            {"id":"gemini-weekly","remaining_fraction":0.9979,"reset_time":"2027-01-06T04:07:00+09:00"}]}]}}}
            """;
        var reply = json;
        using var provider = new OfficialAntigravityService(() => true, (_, _) =>
            Task.FromResult(new CliResult(CliFailure.None, reply)), () => received);
        var full = await provider.SnapshotAsync(request);
        Require(full.UpdatedAt.EqualsExact(received) && full.PercentDisplay == "100%" &&
            full.WeeklyPercentDisplay == "99.79%" && full.Used == 0 && full.UsedDisplay == "0%" &&
            Format.CliPercent(100 - full.Weekly?.PercentLeft) == "0.21%");
        Require(full.ResetAt == new DateTimeOffset(2026,12,31,12,16,37,TimeSpan.Zero) &&
            full.Weekly?.ResetAt == new DateTimeOffset(2027,1,5,19,7,0,TimeSpan.Zero));
        var stale = UsageStore.ValidateForDisplay(full, received.AddMinutes(30));
        Require(stale.Percent == null && stale.ResetAt == null && stale.Weekly?.PercentLeft == null &&
            stale.Weekly?.ResetAt == null && stale.Used == null && stale.Status == UsageStatus.Unknown);
        var low = UsageStore.ValidateForDisplay(full with { Weekly = new(11, full.Weekly!.ResetAt),
            ResetAt = received.AddSeconds(2) }, received.AddSeconds(3));
        Require(low.Percent == null && low.Weekly?.PercentLeft == 11 && low.Status == UsageStatus.Critical &&
            UsageStore.TrayEntriesFor([low]).Single().PercentLeft == null);

        reply = json.Replace("21:16:37", "16:16:37");
        var crossed = await provider.SnapshotAsync(request);
        Require(crossed.Percent == null && crossed.WeeklyPercentDisplay == "99.79%" &&
            crossed.Message!.Contains("J23") && crossed.Status == UsageStatus.Unknown);
        Require(Format.CliPercent(null) == "--%" && Format.CliPercent(double.NaN) == "--%" &&
            Format.CliPercent(0.001) == "<0.01%" && Format.CliPercent(99.9999) == ">99.99%" &&
            Format.CliPercent(100.01) == "--%" && Format.CliPercent(-1) == "--%");

        // Exercise saved approval revocation while an in-flight response is pending.
        bool allowed = true;
        using var revoked = new OfficialAntigravityService(() => allowed, (_, _) =>
        {
            allowed = false;
            return Task.FromResult(new CliResult(CliFailure.None, json));
        });
        var refused = await revoked.SnapshotAsync(request);
        Require(refused.Percent == null && refused.Weekly?.PercentLeft == null &&
            refused.Message!.StartsWith("Q01", StringComparison.Ordinal));
        Console.WriteLine("PASS fixed-offset CLI reading, independent receipt time, stale/expired, low, revoked and precision checks.");
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Synthetic CLI receipt validation failed.");
    }
}
