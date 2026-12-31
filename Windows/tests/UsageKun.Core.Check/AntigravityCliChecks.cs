using UsageKun.Core;

internal static class AntigravityCliChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 19, 16, 0, 0, TimeSpan.FromHours(9));
        const string five = """
            {"id":"gemini-5h","remaining_fraction":0.73125,"reset_time":"2026-12-19T17:09:02.250+09:00"}
            """;
        const string week = """
            {"id":"gemini-weekly","remaining_fraction":0.125,"reset_time":"2026-12-26T03:09:02Z"}
            """;
        const string unused = """{"id":"gemini-5h","remaining_fraction":1}""";
        const string other = """
            {"name":"Other Models","buckets":[{"id":"gemini-5h","remaining_fraction":0.02}]}
            """;
        static string Group(params string[] buckets) =>
            "{\"name\":\"Gemini Models\",\"buckets\":[" + string.Join(",", buckets) + "]}";
        static string Envelope(params string[] groups) =>
            "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
            string.Join(",", groups) + "]}}}";
        UsageSnapshot? Parse(string json) => AntigravityCliQuota.Parse(json, now);

        var valid = Envelope(other, Group(week, five));
        var reading = Parse(valid);
        Expect(reading?.Provider == UsageProvider.Antigravity && reading.Source == "Antigravity CLI usage" &&
            reading.UpdatedAt == now && reading.LocalLabel == null && reading.Percent == 73.125 &&
            reading.Weekly?.PercentLeft == 12.5 && reading.Status == UsageStatus.Critical &&
            UsageStore.TrayEntriesFor([reading])[0].PercentLeft == 12.5, "exact group, IDs and lower weekly quota");
        Expect(reading?.ResetAt == now.UtcDateTime.AddHours(1).AddMinutes(9).AddSeconds(2).AddMilliseconds(250) &&
            reading.ResetAt.Value.Offset == TimeSpan.Zero &&
            reading.Weekly?.ResetAt == new DateTimeOffset(2026, 12, 26, 3, 9, 2, TimeSpan.Zero),
            "explicit offsets and fractional seconds normalize to UTC");
        var full = Parse(Envelope(Group(unused, week.Replace("0.125", "1"))));
        Expect(full?.Percent == 100 && full.ResetAt == null && full.Weekly?.PercentLeft == 100 &&
            full.Weekly.ResetAt != null && full.Status == UsageStatus.Ok, "no invented five-hour reset");
        var zero = Parse(Envelope(Group(unused.Replace(":1}", ":0}"))));
        Expect(zero?.Percent == 0 && zero.Weekly?.PercentLeft == null && zero.Status == UsageStatus.Critical &&
            UsageStore.TrayEntriesFor([zero])[0].PercentLeft == null, "explicit zero survives a missing weekly window");
        var noReset = Parse(Envelope(Group(unused.Replace(":1}", ":0.624}"),
            """{"id":"gemini-weekly","remaining_fraction":0.38}""")));
        Expect(noReset?.Percent == 62.4 && noReset.Weekly?.PercentLeft == 38 &&
            noReset.ResetAt == null && noReset.Weekly.ResetAt == null,
            "explicit intermediate fractions without absolute resets carry no countdown");
        var exactEndpoints = Parse(Envelope(Group(unused.Replace(":1}", ":100e-2}"), week.Replace("0.125", "0.00e12"))));
        Expect(exactEndpoints?.Percent == 100 && exactEndpoints.Weekly?.PercentLeft == 0,
            "exact endpoints remain valid in scientific notation");

        const string fiveTime = "2026-12-19T17:09:02.250+09:00";
        const string weekTime = "2026-12-26T03:09:02Z";
        // The fixed observation time is 07:00 UTC. Allow exactly five minutes
        // of skew after the end of each maximum window.
        var horizon = Parse(Envelope(Group(five.Replace(fiveTime, "2026-12-19T12:05:00Z"),
            week.Replace(weekTime, "2026-12-26T16:05:00+09:00"))));
        Expect(horizon?.ResetAt == now.AddHours(5).AddMinutes(5) &&
            horizon.Weekly?.ResetAt == now.AddDays(7).AddMinutes(5), "window-specific reset horizons include bounded skew");
        var lateWeek = Parse(Envelope(Group(five, week.Replace(weekTime, "2026-12-26T07:05:00.001Z"))));
        Expect(lateWeek?.Percent == 73.125 && lateWeek.ResetAt == reading?.ResetAt &&
            lateWeek.Weekly is { PercentLeft: null, ResetAt: null } && lateWeek.Status == UsageStatus.Unknown &&
            UsageStore.TrayEntriesFor([lateWeek])[0].PercentLeft == null,
            "an implausible weekly reset invalidates only that window and keeps the aggregate unknown");
        Expect(Parse(Envelope(Group(five.Replace(fiveTime, "2027-12-19T12:00:00Z"),
            week.Replace(weekTime, "2027-12-26T07:00:00Z")))) == null,
            "two far-future timestamps cannot manufacture a current reading");

        var duplicate = Parse(Envelope(Group(five, week, week)));
        Expect(duplicate?.Percent == 73.125 && duplicate.Weekly?.PercentLeft == null &&
            duplicate.Status == UsageStatus.Unknown, "ambiguous weekly buckets leave the five-hour reading intact");
        var nearDuplicate = Parse(Envelope(Group(five, five.Replace("gemini-5h", " Gemini-5H "), week)));
        Expect(nearDuplicate?.Weekly?.PercentLeft == 12.5 && nearDuplicate.Percent == null &&
            nearDuplicate.ResetAt == null, "ambiguous bucket identities cannot silently select one fraction");
        var partial = Parse(Envelope(Group(week), other));
        Expect(partial?.Weekly?.PercentLeft == 12.5 && partial.Percent == null &&
            partial.Status == UsageStatus.Critical, "never fill missing limits from a different group");

        void RejectFive(string bucket)
        {
            var result = Parse(Envelope(Group(bucket, week)));
            Expect(result?.Weekly?.PercentLeft == 12.5 && result.Percent == null && result.ResetAt == null &&
                result.Status == UsageStatus.Critical && UsageStore.TrayEntriesFor([result])[0].PercentLeft == null,
                "invalid five-hour data cannot complete, reset or mask a known low weekly quota");
        }
        foreach (var bad in new[] { "true", "null", "\"0.9\"", "-0.01", "1.01", "1e500", "{}", "[]",
            "1e-500", "-1e-500", "1.00000000000000000000000000000001", "0.99999999999999999999999999999999" })
            RejectFive(five.Replace("0.73125", bad));
        foreach (var bad in new[]
        {
            "null", "3600", "\"in 2 hours\"", "\"2026-12-19T08:00:00\"", "\"2026-12-19T07:00:00Z\"",
            "\"2026-12-19T15:59:59+09:00\"", "\"2026-13-20T07:00:00Z\"",
            "\"2026-12-19T12:05:00.001Z\"", "\"2026-12-19T21:06:00+09:00\"", "\"9999-12-31T23:59:59Z\""
        })
            RejectFive(five.Replace("\"2026-12-19T17:09:02.250+09:00\"", bad));
        foreach (var bad in new[] { "\"disabled\":true", "\"disabled\":\"false\"", "\"disabled\":null",
            "\"window\":\"weekly\"", "\"remaining_amount\":1", "\"remainingAmount\":2", "\"remaining_count\":0",
            "\"enabled\":false", "\"Disabled\":true", "\"remainingFraction\":0", "\"resetTime\":\"unknown\"" })
            RejectFive(unused[..^1] + "," + bad + "}");
        RejectFive("""{"id":"gemini-5h","reset_time":"2026-12-19T08:00:00Z"}""");
        RejectFive("""{"id":"gemini-5h","remaining_amount":22,"reset_time":"2026-12-19T08:00:00Z"}""");
        RejectFive("""{"id":"gemini-5h","remaining_count":0}""");
        RejectFive(five.Replace("gemini-5h", "gemini-5H"));
        var relative = Parse(Envelope(Group(unused[..^1] + ",\"reset_in\":3600}", week)));
        Expect(relative?.Percent == 100 && relative.ResetAt == null, "ignore relative reset fields");

        foreach (var malformed in new[]
        {
            "", "{}", "null", "[]", "invalid", valid + "{}", valid[..^1], Envelope(), Envelope(other),
            Envelope(Group()), Envelope(Group(five), Group(week)), Envelope(Group(five, five)),
            Envelope(Group(five, week), Group(five).Replace("Gemini Models", " GEMINI MODELS ")),
            Envelope(Group(five).Replace("Gemini Models", "Gemini models")),
            Envelope(Group(five).Replace("\"buckets\"", "\"disabled\":true,\"buckets\"")),
            valid.Replace("SUCCESS", "ERROR"), valid.Replace("usage", "status"),
            valid.Replace("\"status\":", "\"status\":\"ERROR\",\"status\":"),
            valid.Replace("\"status\":", "\"Status\":\"ERROR\",\"status\":"),
            valid.Replace("\"status\":", "\"note\":\"\\uD800\",\"status\":"),
            valid.Replace("\"status\":", "\"note\":\"" + new string('\u3042', 350_000) + "\",\"status\":"),
            valid.Replace("\"status\":", "\"note\":" + new string('[', 32) + new string(']', 32) + ",\"status\":"),
            valid.Replace("\"groups\":", "\"groups\":[],\"groups\":"),
            valid.Replace("\"remaining_fraction\":", "\"remaining_fraction\":0,\"remaining_fraction\":"),
            valid.Replace("\"id\":", "\"\\u0069d\":\"another\",\"id\":"),
            valid.Replace("Gemini Models", "\\uD800"), valid + new string(' ', 1_048_576)
        })
            Expect(Parse(malformed) == null, "reject malformed, ambiguous or unsuccessful envelopes");

        var annotated = Parse(valid.Replace("\"status\":", "\"note\":\"untrusted-fixture\",\"status\":"));
        Expect(annotated == reading, "unrelated metadata never appears in a snapshot");

        // Exact equality keeps all diagnostics independent of field names,
        // metadata, parser messages, numeric values and input sizes.
        void Code(string json, string expected) => Expect(AntigravityCliQuota.Explain(json, now) == expected,
            "diagnostics must contain only the expected fixed structural code");
        Code(valid, "J00");
        Code(valid.Replace("0.73125", "0.38").Replace("\"status\":", "\"note\":\"fixture\\nJ04\",\"status\":"), "J00");
        Code("not JSON: fixture", "J01");
        Code(valid + new string(' ', 1_048_576), "J01");
        Code(valid.Replace("SUCCESS", "\\uD800"), "J01");
        Code(valid.Replace("\"status\":", "\"\\u0073tatus\":\"fixture\",\"status\":"), "J02");
        Code("[]", "J03");
        Code("""{"fixture":"J00"}""", "J04");
        Code(valid.Replace("SUCCESS", "J00\\nfixture"), "J05");
        Code(valid.Replace("usage", "fixture"), "J06");
        Code(valid.Replace("\"groups\"", "\"fixture\""), "J07");
        Code(Envelope(other), "J08");
        Code(Envelope(Group(five), Group(week)), "J09");
        Code(Envelope(Group(five).Replace("\"buckets\"", "\"disabled\":true,\"buckets\"")), "J10");
        Code(Envelope("""{"name":"Gemini Models"}"""), "J11");
        Code(Envelope(Group()), "5H J12 / 1W J12");
        Code(Envelope(Group(five, five, week)), "5H J13 / 1W J00");
        Code(Envelope(Group(five, week, week)), "5H J00 / 1W J13");
        void FiveCode(string bucket, string expected) => Code(Envelope(Group(bucket, week)), $"5H {expected} / 1W J00");
        FiveCode(unused[..^1] + ",\"enabled\":false}", "J14");
        FiveCode(unused[..^1] + ",\"window\":\"weekly\"}", "J15");
        FiveCode("""{"id":"gemini-5h","remaining_amount":98241}""", "J16");
        FiveCode("""{"id":"gemini-5h"}""", "J17");
        FiveCode(five.Replace("0.73125", "\"J00\""), "J18");
        FiveCode(five.Replace("0.73125", "1e-500"), "J18");
        FiveCode(unused, "J19");
        FiveCode(unused[..^1] + ",\"reset_in\":3600}", "J20");
        FiveCode(five.Replace(fiveTime, "2026-12-19T08:00:00"), "J21");
        FiveCode(five.Replace(fiveTime, "fixture\\nJ00"), "J22");
        FiveCode(five.Replace(fiveTime, "2026-12-19T07:00:00Z"), "J23");
        FiveCode(five.Replace(fiveTime, "2026-12-19T12:05:00.001Z"), "J24");
        Code(Envelope(Group(unused, week.Replace(weekTime, "2027-12-26T03:09:02Z"))), "5H J19 / 1W J24");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Antigravity CLI check failed: " + message);
    }
}
