using System.Text;
using UsageKun.Core;

internal static class OfficialQuotaChecks
{
    internal static async Task RunAsync()
    {
        const string json = """
            {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models",
            "buckets":[{"id":"gemini-5h","remaining_fraction":0.52,"reset_time":"2027-01-01T09:00:00Z"},
            {"id":"gemini-weekly","remaining_fraction":0.94,"reset_time":"2027-01-06T03:42:00+09:00"}]}]}}}
            """;
        var now = new DateTimeOffset(2027,1,1,7,0,0,TimeSpan.Zero);
        bool approved = true;
        int calls = 0;
        var response = json;
        var failure = CliFailure.None;
        using var service = new OfficialAntigravityService(() => approved, (allow, ct) =>
            OfficialQuotaClient.ReadCheckedAsync(allow, (status, _) =>
            {
                calls++;
                return Task.FromResult(status ? new CliResult(failure) : new CliResult(CliFailure.None, response));
            }, ct));
        var first = await service.SnapshotAsync(now);
        Check(first.Percent == 52 && first.Weekly?.PercentLeft == 94 && first.LocalLabel == null &&
            first.ResetAt == now.AddHours(2) && first.Weekly.ResetAt == new DateTimeOffset(2027,1,5,18,42,0,TimeSpan.Zero));
        response = json.Replace("0.52","0.26");
        var second = await service.SnapshotAsync(now.AddMinutes(5));
        Check(calls == 4 && second.Percent == 26 && second.ResetAt == first.ResetAt &&
            UsageStore.TrayEntriesFor([second]).Single().PercentLeft == 26);
        response = json.Replace("0.52", "1").Replace(",\"reset_time\":\"2027-01-01T09:00:00Z\"", "");
        var full = await service.SnapshotAsync(now.AddMinutes(10));
        Check(full.Percent == 100 && full.ResetAt == null && full.Weekly?.ResetAt == first.Weekly?.ResetAt);
        response = "synthetic-private-field";
        var bad = await service.SnapshotAsync(now.AddMinutes(15));
        Check(bad.Percent == null && bad.Weekly?.PercentLeft == null && bad.ResetAt == null &&
            bad.Message!.StartsWith("Q07") && !bad.Message.Contains(response));
        Check(!new CliResult(CliFailure.None,response).ToString().Contains(response));
        var before = calls;
        failure = CliFailure.Session;
        var missing = await service.SnapshotAsync(now);
        Check(missing.Message!.StartsWith("Q05") && calls == before+1 && missing.Percent == null);
        approved = false;
        Check((await service.SnapshotAsync(now)).Message!.StartsWith("Q01") && calls == before+1);
        approved = true;
        var responseCode = await OfficialQuotaClient.ReadCheckedAsync(() => approved, (status, _) =>
        {
            Check(status);
            approved = false;
            return Task.FromResult(new CliResult(CliFailure.None));
        }, default);
        Check(responseCode.Failure == CliFailure.Approval && responseCode.Json == null);
        using var broken = new OfficialAntigravityService(() => true, (_, _) => throw new IOException("synthetic"));
        var fail = await broken.SnapshotAsync(now);
        Check(fail.Message!.StartsWith("Q08") && !fail.Message.Contains("synthetic") && fail.Percent == null);
        Check(!OfficialQuotaClient.Supports("1.5.22") && !OfficialQuotaClient.Supports("1.5.27") &&
            OfficialQuotaClient.Supports("1.5.28") && OfficialQuotaClient.Supports("1.6.6.0") &&
            !OfficialQuotaClient.Supports(null) && !OfficialQuotaClient.Supports("2.43.1"));
        foreach (bool status in new[] { true,false })
        {
            var command = OfficialQuotaClient.Command("fixture.exe","fixture",status);
            Check(!command.UseShellExecute && command.RedirectStandardOutput && command.RedirectStandardInput &&
                command.RedirectStandardError && command.CreateNoWindow && command.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] == "true" &&
                command.ArgumentList.SequenceEqual(status ? new[]{"login","--status"} : new[]{"usage","--json"}));
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var output = await OfficialQuotaClient.ReadOutputAsync(input,status,default);
            Check(status ? output == null : output == json);
        }
        using var huge = new MemoryStream(new byte[OfficialQuotaClient.Limit + 1]);
        try { await OfficialQuotaClient.ReadOutputAsync(huge,false,default); Check(false); }
        catch (InvalidDataException) { }
        using var malformed = new MemoryStream([0xff, 0xfe]);
        try { await OfficialQuotaClient.ReadOutputAsync(malformed,false,default); Check(false); }
        catch (DecoderFallbackException) { }
        Console.WriteLine("PASS synthetic CLI refresh, status and failure gates, absolute times and bounded output. No CLI process launched.");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Synthetic CLI adapter check failed.");
    }
}
