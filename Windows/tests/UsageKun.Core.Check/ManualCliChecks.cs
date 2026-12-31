using UsageKun.Core;

internal static class ManualCliChecks
{
    internal static async Task RunAsync()
    {
        const string json = """
          {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models",
          "buckets":[{"id":"gemini-5h","remaining_fraction":1},{"id":"gemini-weekly","remaining_fraction":0.4}]}]}}}
          """;
        int calls = 0, approvals = 0, files = 0;
        var order = new List<bool>();
        bool allow = true;
        var error = CliFailure.None;
        string payload = json;
        ManualCliCheck New(string verified = "V00") => new(() => { files++; return verified; },
            () => { approvals++; return allow; }, (status, token) =>
            {
                calls++;
                order.Add(status);
                return Task.FromResult(new CliResult(error, status ? "discard-status" : payload));
            });
        using (var session = New())
        {
            Check(calls == 0 && approvals == 0 && files == 0);
            Check((await session.ReadQuotaAsync(true)).Code == "D01");
            Check((await session.CheckStatusAsync(true)).Code == "D01");
            Check((await session.VerifyFileAsync()).Code == "V00" && approvals == 0 && calls == 0 && files == 1);
            Check((await session.CheckStatusAsync(false)).Code == "D01" && approvals == 0);
            Check((await session.ReadQuotaAsync(true)).Code == "D01" && calls == 0);
            var checkedStatus = await session.CheckStatusAsync(true);
            Check(checkedStatus.Code == "S00" && checkedStatus.Quota == null && calls == 1);
            Check((await session.CheckStatusAsync(true)).Code == "D01" && calls == 1);
            Check((await session.ReadQuotaAsync(false)).Code == "D01" && calls == 1);
            var result = await session.ReadQuotaAsync(true);
            Check(result.Quota?.Percent == 100 && result.Quota.Weekly?.PercentLeft == 40 &&
                result.Quota.ResetAt == null && result.Code == "5H J19 / 1W J19");
            Check((await session.ReadQuotaAsync(true)).Code == "D01" && order.SequenceEqual([true,false]));
        }
        using (var session = New("V04"))
        {
            Check((await session.VerifyFileAsync()).Code == "V04");
            Check((await session.CheckStatusAsync(true)).Code == "D01" && calls == 2);
        }
        using (var session = New())
        {
            allow = false;
            await session.VerifyFileAsync();
            Check((await session.CheckStatusAsync(true)).Code == "D00" && calls == 2);
        }
        allow = true;
        foreach (var (failure, code) in new[] { (CliFailure.Session,"S01"), (CliFailure.Failed,"S02"),
            (CliFailure.Timeout,"D02"), (CliFailure.Untrusted,"D03"), (CliFailure.Output,"D04") })
        {
            using var session = New();
            var count = calls;
            error = failure;
            await session.VerifyFileAsync();
            Check((await session.CheckStatusAsync(true)).Code == code);
            Check((await session.ReadQuotaAsync(true)).Code == "D01" && calls == count + 1);
        }
        error = CliFailure.None;
        using (var session = New())
        {
            await session.VerifyFileAsync();
            await session.CheckStatusAsync(true);
            payload = "synthetic-private-value";
            var invalid = await session.ReadQuotaAsync(true);
            Check(invalid.Quota == null && invalid.Code == "J01" && !invalid.ToString().Contains(payload));
        }
        using (var session = new ManualCliCheck(() => "V00", () => true, (_, _) => throw new IOException(payload)))
        {
            await session.VerifyFileAsync();
            Check((await session.CheckStatusAsync(true)).Code == "D05");
        }
        using (var session = new ManualCliCheck(() => "V00", () => allow, (_, _) =>
        {
            allow = false;
            return Task.FromResult(new CliResult(CliFailure.None));
        }))
        {
            await session.VerifyFileAsync();
            Check((await session.CheckStatusAsync(true)).Code == "D00");
        }
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var session = new ManualCliCheck(() => "V00", () => true, async (_, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new CliResult(CliFailure.None);
        }))
        {
            await session.VerifyFileAsync();
            var pending = session.CheckStatusAsync(true);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4));
            Check((await session.CheckStatusAsync(true)).Code == "D01");
            session.Dispose();
            Check((await pending).Code == "D02" && (await session.ReadQuotaAsync(true)).Code == "D01");
        }
        Check((await OfficialQuotaClient.ReadAsync(() => false, default)).Failure == CliFailure.Approval);
        var info = OfficialQuotaClient.Command("fixture.exe", "fixture", false);
        Check(info.WorkingDirectory == "fixture" && !info.Environment.ContainsKey("GEMINI_API_KEY")
            && !info.Environment.ContainsKey("GOOGLE_APPLICATION_CREDENTIALS"));
        Console.WriteLine("PASS manual one-shot gates, cancellation, no retry, status isolation and fixed codes. No CLI launched.");
    }

    private static void Check(bool pass)
    {
        if (!pass) throw new InvalidOperationException("Synthetic one-shot diagnostic regression");
    }
}
