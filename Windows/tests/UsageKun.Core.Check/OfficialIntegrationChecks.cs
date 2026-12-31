using System.Text.Json;
using UsageKun.Core;

// Exercises the same store refresh path used by startup, the meter, the tray
// and timer ticks. The profile is temporary and every provider is injected.
internal static class OfficialIntegrationChecks
{
    internal static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("usage-kun-official-check-");
        try
        {
            var config = new AppConfigStore(Path.Combine(folder.FullName, "synthetic.json"));
            await ExerciseAsync(config);
        }
        finally { folder.Delete(recursive: true); }
        Console.WriteLine("PASS synthetic CLI integration, refresh, tray, failure recovery, opt-outs and cancellation.");
    }

    private static async Task ExerciseAsync(AppConfigStore config)
    {
        // Keep the real store's freshness checks active on any date or host timezone.
        var jst = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9));
        var minute = new DateTimeOffset(jst.Year, jst.Month, jst.Day, jst.Hour, jst.Minute, 0, jst.Offset);
        var five = minute.AddMinutes(12).AddSeconds(17);
        var week = minute.AddDays(5).AddHours(12).AddSeconds(43);
        CliResult Report(decimal primary, decimal weekly, bool omitReset = false)
        {
            object shortRow = omitReset
                ? new { id = "gemini-5h", remaining_fraction = primary }
                : new { id = "gemini-5h", remaining_fraction = primary, reset_time = five };
            object[] buckets = [shortRow, new { id = "gemini-weekly", remaining_fraction = weekly, reset_time = week }];
            var groups = new[] { new { name = "Gemini Models", buckets } };
            return new CliResult(CliFailure.None, JsonSerializer.Serialize(new
            {
                status = "SUCCESS", command = new { name = "usage", data = new { groups } }
            }));
        }

        var other = new Providers();
        var response = Report(1m, 0.9979m);
        int calls = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool pause = false;
        using var cli = new OfficialAntigravityService(
            () => OfficialAntigravityService.Eligible(config.Load()),
            async (allow, cancel) =>
            {
                calls++;
                if (!allow()) return new CliResult(CliFailure.Approval);
                if (pause)
                {
                    entered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancel);
                }
                return response;
            });
        var composite = new CompositeUsageService(config, other, other, cli);
        var selected = new AppConfig { AntigravityProviderEnabled = true, SyncApproved = true };
        config.Save(selected);
        var paused = new UsageStore(composite, config);
        await paused.RefreshAsync();
        Expect(!config.Load().SyncApproved && !paused.Config.SyncApproved && paused.UpdatedAt == null &&
            paused.Snapshots.Count == 3 && paused.Snapshots.All(s => s.Source == "not started") &&
            calls == 0 && other.Codex == 0 && other.Claude == 0 && other.Logs == 0, "Save cannot authorize reads");

        // Simulate a normal startup with a previously approved profile.
        config.SaveWithSyncApproval(selected);
        var store = new UsageStore(composite, config);
        UsageSnapshot Reading(UsageProvider provider) => store.Snapshots.Single(s => s.Provider == provider);
        UsageSnapshot Gemini() => Reading(UsageProvider.Antigravity);
        TrayEntry Meter() => store.TrayEntries.Single(t => t.Mark == "A");
        Task Tick() => store.RefreshIfIdleAsync();
        bool ExactTimes() => Gemini().ResetAt is { } a && a.EqualsExact(five.ToUniversalTime()) &&
            Gemini().Weekly?.ResetAt is { } b && b.EqualsExact(week.ToUniversalTime());
        void ExpectSource()
        {
            var a = Gemini();
            Expect(a.Source == "Antigravity CLI usage" && a.IsOfficialCli && !a.IsUsageScreen && a.LocalLabel == null &&
                Meter().Origin == TrayOrigin.OfficialCli && !Meter().IsLocal && other.Logs == 0 &&
                store.LastErrorMessage == null, "only CLI quota reaches the Antigravity row and tray");
        }

        await store.RefreshIfIdleAsync();
        ExpectSource();
        Expect(calls == 1 && other.Claude == 1 && other.Codex == 1 &&
            store.TrayEntries.Select(t => t.Mark).SequenceEqual(["X", "C", "A"]) &&
            Reading(UsageProvider.Codex).PercentDisplay == "67%" &&
            Reading(UsageProvider.Claude).Percent == null && store.MostConstrainedPercent == null,
            "unsigned Claude leaves the combined meter unknown without hiding Codex or Gemini");
        Expect(Gemini().Percent == 100 && Gemini().PercentDisplay == Format.CliPercent(100) &&
            Gemini().Weekly?.PercentLeft == 99.79 && Gemini().WeeklyPercentDisplay == "99.79%" &&
            Meter().PercentLeft == 99.79 && Meter().PercentDisplay == "99.79%" && ExactTimes(),
            "full 5H, precise weekly percentage and explicit +09:00 seconds survive startup");

        other.SignedIn = true;
        response = Report(0.5127m, 0.7223m);
        await store.RefreshAsync(); // Manual meter or tray refresh.
        ExpectSource();
        Expect(calls == 2 && Reading(UsageProvider.Codex).PercentDisplay == "67%" &&
            Reading(UsageProvider.Claude).PercentDisplay == "77.8%" &&
            Gemini().PercentDisplay == "51.27%" && Gemini().WeeklyPercentDisplay == "72.23%" &&
            Meter().PercentDisplay == "51.27%" && store.MostConstrainedPercent == 51.27 && ExactTimes(),
            "manual refresh changes remaining amounts without shifting reset times or other provider precision");

        response = Report(0.1234m, 0.7223m);
        await Tick();
        ExpectSource();
        Expect(calls == 3 && other.Codex == 3 && other.Claude == 3 && Gemini().PercentDisplay == "12.34%" &&
            ExactTimes() && store.OverallStatus == UsageStatus.Critical && store.MostConstrainedPercent == 12.34,
            "a timer tick obtains a fresh low quota");
        store.ExpireReadings(five);
        Expect(calls == 3 && Gemini().Percent == null && Gemini().ResetAt == null &&
            Gemini().Weekly?.PercentLeft == 72.23 && Meter().PercentLeft == null,
            "expiry clears only the 5H quota and never assumes replenishment");

        response = Report(1m, 0.9979m, omitReset: true);
        await Tick();
        Expect(Gemini().Percent == 100 && Gemini().ResetAt == null && Gemini().Weekly?.ResetAt == week &&
            store.MostConstrainedPercent == 67, "no inferred 5H reset and aggregate uses signed-in providers");
        foreach (var (failure, code) in new[]
        {
            (new CliResult(CliFailure.Session), "Q05"),
            (new CliResult(CliFailure.None, "synthetic-untrusted-output"), "Q07"),
            (new CliResult(CliFailure.Untrusted), "Q03")
        })
        {
            response = failure;
            await Tick();
            ExpectSource();
            Expect(Gemini().Percent == null && Gemini().ResetAt == null &&
                Gemini().Weekly is { PercentLeft: null, ResetAt: null } && Meter().PercentLeft == null &&
                Gemini().Message is { } hint && hint.StartsWith(code, StringComparison.Ordinal) &&
                !hint.Contains("synthetic-untrusted-output") && Reading(UsageProvider.Codex).Percent == 67 &&
                Reading(UsageProvider.Claude).PercentDisplay == "77.8%", "failure discards prior quota and isolates errors");
            response = Report(0.8712m, 0.3145m);
            await store.RefreshAsync();
            ExpectSource();
            Expect(Meter().PercentDisplay == "31.45%" && ExactTimes(), "fresh data recovers after a failed check");
        }

        var before = calls;
        foreach (bool showProvider in new[] { true, false })
        {
            var disabled = config.Load();
            disabled.AntigravityProviderEnabled = showProvider;
            disabled.AntigravityUsageEnabled = !showProvider;
            config.Save(disabled);
            var optedOut = new UsageStore(composite, config);
            await optedOut.RefreshAsync();
            Expect(calls == before && other.Logs == 0 &&
                optedOut.TrayEntries.Any(t => t.Mark == "A") == showProvider &&
                optedOut.Snapshots.All(s => s.Provider != UsageProvider.Antigravity || s.Percent == null),
                "source and provider opt-outs both block CLI access");
        }
        config.Save(selected);
        pause = true;
        var pending = store.RefreshAsync();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Tick();
            Expect(store.IsRefreshing && calls == before + 1, "timer skips an in-flight manual refresh");
        }
        finally { cli.Dispose(); }
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Expect(!store.IsRefreshing && calls == before + 1 && Gemini().Message?.StartsWith("Q06") == true &&
            Meter().PercentLeft == null && Gemini().ResetAt == null && other.Logs == 0,
            "shutdown cancels pending CLI work without displaying stale or fallback readings");
    }

    private sealed class Providers : IOfficialUsageService, ILocalLogUsageService
    {
        public bool SignedIn;
        public int Claude, Codex, Logs;
        public string ClaudePlanOverride { get; set; } = "auto";

        public Task<OfficialUsageResult> SnapshotAsync(UsageProvider provider, DateTimeOffset now)
        {
            if (provider == UsageProvider.Claude)
            {
                Claude++;
                if (!SignedIn) return Task.FromResult(new OfficialUsageResult(null, "Claude Code CLI not signed in."));
            }
            else if (provider == UsageProvider.Codex) Codex++;
            else throw new InvalidOperationException("Unexpected official provider.");
            var windows = new OfficialUsageReading(
                new(provider == UsageProvider.Codex ? 33 : 22.22, now.AddHours(2), 300),
                new(10, now.AddDays(4), 10080), null);
            var reading = CLIOAuthUsageService.MakeSnapshot(provider, windows, now, "Fixture", "Synthetic quota.");
            return Task.FromResult(new OfficialUsageResult(reading, null));
        }

        public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now) =>
            SnapshotsAsync(now, true, true);

        public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now, bool codexEnabled, bool claudeEnabled)
        {
            Logs++;
            throw new InvalidOperationException("An official refresh must not fall back to logs.");
        }
    }

    private static void Expect(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException("Synthetic CLI integration check failed: " + message);
    }
}
