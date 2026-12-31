using System.Globalization;
using System.Net;
using UsageKun.Core;

// While an official Claude read fails, the last official reading stays on the meter,
// marked as an estimate. It must be recent, inside its windows and from the same
// sign-in. Profiles, tokens and responses are synthetic; nothing reaches the network.
internal static class ClaudeEstimateChecks
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-09T12:00:00Z", CultureInfo.InvariantCulture);
    private static readonly DateTimeOffset FiveHourReset = Now.AddHours(2);
    private static readonly DateTimeOffset WeeklyReset = Now.AddDays(5);

    public static async Task RunAsync()
    {
        await CheckFailuresKeepTheLastReading();
        await CheckAgeAndResetLimits();
        await CheckSignInAndSourceChanges();
        await CheckCodexStaysUnknown();
        await CheckStoreExpiry();
        Console.WriteLine("PASS Claude estimate: marked last reading, recovery, age, resets, sign-in changes, opt-outs, no log reads.");
    }

    private static async Task CheckFailuresKeepTheLastReading()
    {
        using var profile = new Profile();
        profile.Respond(HttpStatusCode.TooManyRequests);
        Unknown(await profile.ReadClaudeAsync(Now), "a failure without an earlier reading", "HTTP 429");
        profile.Respond(Usage(52, 9));
        var official = await profile.ReadClaudeAsync(Now);
        Require(official.PercentDisplay == "48%" && official.WeeklyPercentDisplay == "91%" && official.LocalLabel == null,
            "a current official reading carries no estimate marker");

        foreach (var (fail, reason) in new (Action<Profile> Fail, string Reason)[]
        {
            (p => p.Respond(HttpStatusCode.TooManyRequests), "HTTP 429"),
            (p => p.Respond(HttpStatusCode.InternalServerError), "HTTP 500"),
            (p => p.Respond(HttpStatusCode.Unauthorized), "HTTP 401"),
            (p => p.Respond("synthetic-private-diagnostic"), "unrecognized usage format"),
            (p => p.Respond("{}"), "unrecognized usage format"),
            (p => p.Disconnect(), "Check the network"),
            (p => p.SignIn("synthetic-token", expiresAt: 1), "token has expired")
        })
        {
            fail(profile);
            var estimate = await profile.ReadClaudeAsync(Now.AddMinutes(5));
            Estimated(estimate, 48, 91, reason);
            Require(estimate.ResetAt == FiveHourReset && estimate.Weekly?.ResetAt == WeeklyReset && estimate.UpdatedAt == Now,
                "an estimate keeps the reported resets and the time of its reading");
            Require(estimate.Message!.EndsWith("Estimated from the official reading at " +
                    Now.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ".", StringComparison.Ordinal) &&
                !estimate.Message.Contains("synthetic-private") && !estimate.Message.Contains("synthetic-token"),
                "the message gives the time of the reading and no private details");
            var entry = UsageStore.TrayEntriesFor([estimate]).Single();
            Require(entry is { PercentLeft: 48, IsLocal: true, Origin: TrayOrigin.Unspecified, PercentDisplay: "~48%" },
                "the tray keeps the marked value and does not attribute it to local logs");
        }

        profile.SignIn("synthetic-token");
        profile.Respond(Usage(60, 12));
        var recovered = await profile.ReadClaudeAsync(Now.AddMinutes(10));
        Require(recovered.PercentDisplay == "40%" && recovered.LocalLabel == null && recovered.UpdatedAt == Now.AddMinutes(10),
            "the next successful read replaces the estimate");
        profile.Respond(HttpStatusCode.TooManyRequests);
        Estimated(await profile.ReadClaudeAsync(Now.AddMinutes(15)), 40, 88, "HTTP 429");
    }

    private static async Task CheckAgeAndResetLimits()
    {
        using var profile = new Profile();
        profile.Respond(Usage(52, 9));
        await profile.ReadClaudeAsync(Now);
        profile.Respond(HttpStatusCode.TooManyRequests);
        Estimated(await profile.ReadClaudeAsync(Now.AddMinutes(30).AddTicks(-1)), 48, 91, "HTTP 429");
        Unknown(await profile.ReadClaudeAsync(Now.AddMinutes(30)), "a reading that is 30 minutes old", "HTTP 429");
        Unknown(await profile.ReadClaudeAsync(Now.AddMinutes(-6)), "a reading dated after the clock", "HTTP 429");

        foreach (var (fiveHour, weekly) in new[] { (Now.AddMinutes(10), WeeklyReset), (FiveHourReset, Now.AddMinutes(10)) })
        {
            profile.Respond(Usage(99, 9, fiveHour, weekly));
            await profile.ReadClaudeAsync(Now);
            profile.Respond(HttpStatusCode.TooManyRequests);
            Estimated(await profile.ReadClaudeAsync(Now.AddMinutes(9)), 1, 91, "HTTP 429");
            Unknown(await profile.ReadClaudeAsync(Now.AddMinutes(10)), "a window that has reset since the reading", "HTTP 429");
        }

        // An official 100% without a reset time is a reported value, not an assumption.
        profile.Respond("""{"five_hour":{"utilization":0,"resets_at":null},"seven_day":{"utilization":9}}""");
        await profile.ReadClaudeAsync(Now);
        profile.Respond(HttpStatusCode.TooManyRequests);
        Estimated(await profile.ReadClaudeAsync(Now.AddMinutes(5)), 100, 91, "HTTP 429");
    }

    private static async Task CheckSignInAndSourceChanges()
    {
        foreach (var (change, name) in new (Action<Profile> Change, string Name)[]
        {
            (p => p.SignIn("synthetic-token-two"), "another sign-in"),
            (p => p.SignOut(), "a removed sign-in"),
            (p => File.WriteAllText(p.CredentialsPath, "{"), "an unreadable sign-in")
        })
        {
            using var profile = new Profile();
            profile.Respond(Usage(52, 9));
            await profile.ReadClaudeAsync(Now);
            change(profile);
            profile.Respond(HttpStatusCode.TooManyRequests);
            Unknown(await profile.ReadClaudeAsync(Now.AddMinutes(5)), name);
        }

        foreach (var (change, name) in new (Action<AppConfig> Change, string Name)[]
        {
            (c => c.ClaudeOfficialUsageEnabled = false, "turning Claude usage sync off"),
            (c => c.ClaudeProviderEnabled = false, "hiding Claude"),
            (c => c.SyncApproved = false, "revoking approval")
        })
        {
            using var profile = new Profile();
            profile.Respond(Usage(52, 9));
            await profile.ReadClaudeAsync(Now);
            profile.Respond(HttpStatusCode.TooManyRequests);
            var config = new AppConfig { SyncApproved = true, LocalLogEnabled = false };
            change(config);
            profile.Configure(config);
            var changed = await profile.Service.SnapshotsAsync(Now.AddMinutes(1));
            Require(changed.All(snapshot => snapshot.Percent == null), name + " shows no quota");
            profile.Configure(new AppConfig { SyncApproved = true });
            Unknown(await profile.ReadClaudeAsync(Now.AddMinutes(2)), name + " and back", "HTTP 429");
        }
    }

    private static async Task CheckCodexStaysUnknown()
    {
        using var profile = new Profile();
        profile.SignInToCodex();
        profile.Respond("""
            {"rate_limit":{"primary_window":{"used_percent":20,"limit_window_seconds":18000,"reset_after_seconds":3600},
            "secondary_window":{"used_percent":30,"limit_window_seconds":604800,"reset_after_seconds":86400}}}
            """);
        Require((await profile.ReadAsync(UsageProvider.Codex, Now)).Percent == 80, "synthetic Codex reading is official");
        profile.Respond(HttpStatusCode.TooManyRequests);
        Unknown(await profile.ReadAsync(UsageProvider.Codex, Now.AddMinutes(5)), "a failed Codex read", "HTTP 429");
    }

    private static async Task CheckStoreExpiry()
    {
        using var profile = new Profile();
        var clock = DateTimeOffset.Now;
        profile.Respond(Usage(52, 9, clock.AddHours(2), clock.AddDays(5)));
        profile.Configure(new AppConfig { SyncApproved = true, CodexProviderEnabled = false });
        var store = new UsageStore(profile.Service, profile.Config);
        await store.RefreshAsync();
        Require(store.MostConstrainedPercent == 48 && !store.TrayEntries.Single().IsLocal, "the store shows the official reading");
        var read = store.UpdatedAt!.Value;
        profile.Respond(HttpStatusCode.TooManyRequests);
        await store.RefreshAsync();
        Estimated(store.Snapshots.Single(), 48, 91, "HTTP 429");
        Require(store.MostConstrainedPercent == 48 && store.UpdatedAt == read && store.LastErrorMessage == null,
            "the meter keeps the estimate and still reports when it was read");
        store.ExpireReadings(read.AddMinutes(29));
        Estimated(store.Snapshots.Single(), 48, 91, "HTTP 429");
        store.ExpireReadings(read.AddMinutes(30));
        Require(store.Snapshots.Single().PercentDisplay == "--%" && store.MostConstrainedPercent == null,
            "an estimate expires between scheduled reads like any other reading");
    }

    private static string Usage(double fiveHourUsed, double weeklyUsed, DateTimeOffset? fiveHourReset = null, DateTimeOffset? weeklyReset = null) =>
        """{"five_hour":{"utilization":@5@,"resets_at":"@5R@"},"seven_day":{"utilization":@7@,"resets_at":"@7R@"}}"""
            .Replace("@5@", fiveHourUsed.ToString(CultureInfo.InvariantCulture))
            .Replace("@7@", weeklyUsed.ToString(CultureInfo.InvariantCulture))
            .Replace("@5R@", (fiveHourReset ?? FiveHourReset).ToString("O", CultureInfo.InvariantCulture))
            .Replace("@7R@", (weeklyReset ?? WeeklyReset).ToString("O", CultureInfo.InvariantCulture));

    private static void Estimated(UsageSnapshot snapshot, double left, double weeklyLeft, string reason) =>
        Require(snapshot.Percent == left && snapshot.Weekly?.PercentLeft == weeklyLeft && snapshot.LocalLabel == "Estimate" &&
            snapshot.Status == UsageStatusRules.Status(left, weeklyLeft) &&
            snapshot.PercentDisplay == "~" + Format.Percent(left) && snapshot.WeeklyPercentDisplay == "~" + Format.Percent(weeklyLeft) &&
            snapshot.Message is { } message && message.StartsWith("Official sync unavailable: ", StringComparison.Ordinal) && message.Contains(reason),
            $"a failed read ({reason}) must keep ~{left}% and explain why; got {snapshot.PercentDisplay}, {snapshot.LocalLabel ?? "no label"}");

    private static void Unknown(UsageSnapshot snapshot, string situation, string? reason = null) =>
        Require(snapshot.PercentDisplay == "--%" && snapshot.Weekly?.PercentLeft == null && snapshot.LocalLabel == null &&
            snapshot.Status == UsageStatus.Unknown && snapshot.Message is { } message &&
            message.StartsWith("Official sync unavailable: ", StringComparison.Ordinal) &&
            message.EndsWith("Current quota is unknown.", StringComparison.Ordinal) && (reason == null || message.Contains(reason)),
            $"{situation} must leave quota unknown with its reason; got {snapshot.PercentDisplay}, {snapshot.Message}");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Claude estimate check failed: " + message);
    }

    /// The production services on a temporary profile, with a replaceable response.
    private sealed class Profile : IDisposable
    {
        private readonly string _home = Directory.CreateTempSubdirectory("usage-kun-claude-estimate-").FullName;
        private readonly HttpClient _client;
        private readonly FixtureHttpHandler _handler;
        internal AppConfigStore Config { get; }
        internal CompositeUsageService Service { get; }
        internal string CredentialsPath => Path.Combine(_home, ".claude", ".credentials.json");

        internal Profile()
        {
            _handler = new FixtureHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            _client = new HttpClient(_handler);
            Config = new AppConfigStore(Path.Combine(_home, "config.json"));
            Service = new CompositeUsageService(Config, new NoLogReads(), new CLIOAuthUsageService(_home, _client));
            Directory.CreateDirectory(Path.Combine(_home, ".claude"));
            SignIn("synthetic-token");
            Configure(new AppConfig { SyncApproved = true });
        }

        internal void SignIn(string token, long expiresAt = 9999999999999) => File.WriteAllText(CredentialsPath,
            """{"claudeAiOauth":{"accessToken":"@TOKEN@","expiresAt":@EXPIRES@}}""".Replace("@TOKEN@", token)
                .Replace("@EXPIRES@", expiresAt.ToString(CultureInfo.InvariantCulture)));
        internal void SignOut() => File.Delete(CredentialsPath);
        internal void SignInToCodex()
        {
            Directory.CreateDirectory(Path.Combine(_home, ".codex"));
            File.WriteAllText(Path.Combine(_home, ".codex", "auth.json"), """{"tokens":{"access_token":"synthetic-codex-token"}}""");
        }

        internal void Respond(HttpStatusCode status) => _handler.Responder = _ => new HttpResponseMessage(status);
        internal void Respond(string body) => _handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        internal void Disconnect() => _handler.Responder = _ => throw new HttpRequestException("synthetic-private-diagnostic");

        internal void Configure(AppConfig config)
        {
            // Save can only keep an approval. Only SaveWithSyncApproval grants one.
            if (config.SyncApproved) Config.SaveWithSyncApproval(config);
            else Config.Save(config);
        }

        internal Task<UsageSnapshot> ReadClaudeAsync(DateTimeOffset now) => ReadAsync(UsageProvider.Claude, now);
        internal async Task<UsageSnapshot> ReadAsync(UsageProvider provider, DateTimeOffset now) =>
            (await Service.SnapshotsAsync(now)).Single(snapshot => snapshot.Provider == provider);

        public void Dispose()
        {
            _client.Dispose();
            Directory.Delete(_home, recursive: true);
        }
    }

    private sealed class NoLogReads : ILocalLogUsageService
    {
        public string ClaudePlanOverride { get; set; } = "auto";
        public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now) => SnapshotsAsync(now, true, true);
        public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now, bool codexEnabled, bool claudeEnabled) =>
            throw new InvalidOperationException("Claude estimate check failed: official sync must not read local logs.");
    }
}
