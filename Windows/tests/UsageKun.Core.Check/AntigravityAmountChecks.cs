using UsageKun.Core;
using static UsageKun.Core.AntigravityCard;
using static UsageKun.Core.AmountForm;

internal static class AntigravityAmountChecks
{
    public static void Run()
    {
        const string weeklyReset = "Refreshes in 5 days, 12 hours";
        const string shortReset = "Resets in 3 hours";
        var now = new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.FromHours(9));
        CardRead Read(string w, string f, params UsageGauge[] bars) =>
            AntigravityLabels.BeforeNextModel([Heading, Week, w, FiveHours, f], bars);
        void Correct(CardRead read, double weekly, double five, AmountForm w, AmountForm f)
        {
            Expect(read.Stage == CardStage.Ready && read.Labels != null && read.Forms == new AmountForms(w, f),
                "fixed successful amount diagnostics");
            var parsed = Parse(read.Labels!, now);
            Expect(parsed?.Weekly?.PercentLeft == weekly && parsed.Percent == five, "remaining percentages");
        }
        void Deny(CardRead read, AmountForm w, AmountForm f)
        {
            Expect(read.Stage == CardStage.Unsafe && read.Labels == null && read.Forms == new AmountForms(w, f) &&
                read.Rechecked == CardBlock.RawOtherModel, "invalid amounts must return only structural codes");
        }
        const string notice = "You have used some of your weekly limit, it will fully refresh in ";
        const string full = notice + "5 days, 12 hours";
        var desktop = Read(full + " 100%", "100%");
        Correct(desktop, 100, 100, WeeklyNotice, Percent);
        var reading = Parse(desktop.Labels!, now);
        Expect(desktop.Forms.ToString() == "W08 F01" && desktop.Labels!.SequenceEqual(
            [Heading, Week, "100%", weeklyReset, FiveHours, "100%"]) &&
            reading?.Weekly?.ResetAt == now.AddHours(132) && reading.ResetAt == null,
            "weekly notice gives only a weekly estimate and canonical fields");
        CheckCountdown(reading!, now);
        Correct(AntigravityLabels.BeforeNextModel([Heading, FiveHours, "39%", Week,
            "You have used some of your weekly limit", ",", "it will fully refresh in", "5 days", ",",
            "12 hours", "74", "%"]), 74, 39, WeeklyNotice, Percent);
        Correct(Read(full + "74.5％", "0%"), 74.5, 0, WeeklyNotice, Percent);
        Correct(Read(notice + "1 hour, 5 minutes. 72%", "29%"), 72, 29, WeeklyNotice, Percent);
        Correct(Read("Refresh in 5 days 12 hours 100%", "100%"), 100, 100, ShortRefresh, Percent);
        Correct(Read("Reset in 5 days, 12 hours 74%", "39%"), 74, 39, ShortReset, Percent);
        Correct(Read("Refresh in: 5 days, 12 hours 100%", "63%"), 100, 63, ShortRefresh, Percent);
        Deny(Read("Reports in 5 days 74%", "39%"), UnexpectedPrefix, Percent);
        Deny(Read("Refresh in 8 days 74%", "39%"), InvalidReset, Percent);
        Deny(Read("Reset in 5 days", "39%"), ResetOnly, Percent);
        Deny(Read(full, "39%", new UsageGauge(2, GaugeTitle.Week, 74)), ResetOnly, Percent);
        Deny(Read(full + " 74%", "39%", new UsageGauge(2, GaugeTitle.Week, 26)), Conflict, Percent);
        Deny(Read("untrusted-fixture " + full + " 74%", "39%"), UnknownNotice, Percent);
        Deny(Read("Other limit will fully refresh in 1 day 74%", "39%"), UnknownNotice, Percent);
        Deny(Read("74%", notice + "3 hours 39%"), Percent, WrongNoticeWindow);
        Deny(Read(full + " 74% 43%", "39%"), Multiple, Percent);
        Deny(Read(full + " 100%", ""), WeeklyNotice, Empty);
        foreach (var duration in new[] { "0 minutes", "7 days, 1 minute", "1 day, 24 hours",
            "1 day 60 minutes", "5 days, 12 hours Other Models", "3 hours 1 day", "unknown" })
            Deny(Read(notice + duration + " 74%", "39%"), InvalidNoticeDuration, Percent);
        foreach (var amount in new[] { "101%", "100.1%", ".50%", "-3%", "4% extra" })
            Deny(Read(full + " " + amount, "39%"), InvalidNoticeAmount, Percent);
        var verified = desktop with { VerifiedDialog = true };
        var shortForm = Read(weeklyReset + " 100%", "100%") with { VerifiedDialog = true };
        Expect(CardSafety.Confirm(verified, shortForm, CardBlock.BoundedTitleVerified, true, true, true)
            .Labels == null, "source changes invalidate an otherwise identical pair");
        var observed = Read(weeklyReset + " 100%", "100％");
        Correct(observed, 100, 100, ResetFirst, WidePercent);
        var outcome = Parse(observed.Labels!, now);
        Expect(outcome?.Weekly?.ResetAt == now.AddHours(132) && outcome.ResetAt == null,
            "do not invent a reset time for the full short window");
        Correct(Read("0%", "14.5 %"), 0, 14.5, Percent, Percent);
        Correct(AntigravityLabels.BeforeNextModel([Heading, FiveHours, "62", "%", Week, "87％", weeklyReset]),
            87, 62, WidePercent, Percent);
        Correct(Read("74% " + weeklyReset, shortReset + " 39%"), 74, 39, Percent, ResetFirst);
        var wbar = new UsageGauge(2, GaugeTitle.Week, 74);
        var fbar = new UsageGauge(4, GaugeTitle.Five, 39);
        Correct(Read(weeklyReset, shortReset, wbar, fbar), 74, 39, Progress, Progress);
        Correct(Read("74%", "39%", wbar, fbar), 74, 39, Agreement, Agreement);
        Correct(Read("", "", wbar with { Percent = 0 }, fbar with { Percent = 100 }), 0, 100, Progress, Progress);
        Deny(Read("", ""), Empty, Empty);
        Deny(Read(weeklyReset, "39"), ResetOnly, NoUnit);
        Deny(Read("74％ 74％", "17% 74%"), Repeated, Multiple);
        Deny(Read("52‰", "%"), UnsupportedMark, NoNumber);
        Deny(Read("100.1%", "-4%"), InvalidNumber, InvalidNumber);
        Deny(Read("untrusted-fixture 20%", "40% untrusted-fixture"), UnexpectedPrefix, UnexpectedSuffix);
        Deny(Read("untrusted-fixture", "Resets in 6 hours 45%"), MissingMark, InvalidReset);
        Deny(Read("74%", "39%", wbar with { Percent = 20 }, fbar), Conflict, Agreement);
        Deny(Read(weeklyReset, "", wbar with { Title = GaugeTitle.Unnamed }, fbar with { Title = GaugeTitle.Week }),
            NoBarLabel, WrongBarLabel);
        Deny(Read("74", "", wbar, fbar), NoUnit, Progress);
        Deny(Read("", "39%", wbar, wbar), ManyBars, Percent);
        Deny(Read("", "", wbar with { Percent = null }, fbar with { Percent = 100.1m }), BadRange, BadRange);
        Deny(Read("", "", wbar with { Percent = -1 }, fbar with { Percent = 39.9999m }), BadRange, BadRange);
        Deny(Read("74%", "39%", wbar with { Position = 1 }), UnboundBar, UnboundBar);
        Deny(Read("74%", "39%", wbar with { Position = 6 }), UnboundBar, UnboundBar);
        Deny(Read("74%", "", wbar with { Position = 4 }), Percent, WrongBarLabel);
        Deny(Read("74%", "", fbar with { Position = 2 }), WrongBarLabel, Empty);
        Expect(new AmountForms(Empty, NoUnit).ToString() == "W10 F12" &&
            new AmountForms((AmountForm)911, Conflict).ToString() == "W00 F25",
            "only fixed per-window classifications may appear");
        var first = Read("74%", "39%") with { VerifiedDialog = true };
        var later = Read("", "", wbar, fbar) with { VerifiedDialog = true };
        Expect(CardSafety.Confirm(first, later, CardBlock.BoundedTitleVerified, true, true, true).Labels == null,
            "switching sources between passes cannot confirm a card even with equal percentages");
    }

    private static void CheckCountdown(UsageSnapshot screen, DateTimeOffset now)
    {
        var weekly = screen.Weekly!.ResetAt;
        string At(DateTimeOffset instant) => Format.WidgetReset(weekly, instant, screen.IsUsageScreen);
        Expect(screen.IsUsageScreen && At(now) == "~5d 12h" && At(now.AddSeconds(3)) == "~5d 12h" &&
            At(now.AddSeconds(30)) == "~5d 12h" && At(now.AddMinutes(30)) == "~5d 12h" &&
            At(now.AddMinutes(30).AddTicks(1)) == "~5d 11h" && screen.Weekly!.ResetAt == now.AddHours(132),
            "screen estimate rounds to the nearest hour without changing the reset instant");
        var shortWindow = now.AddMinutes(125);
        Expect(Format.WidgetReset(shortWindow, now.AddSeconds(2), true) == "~2h 5m" &&
            Format.WidgetReset(shortWindow, now.AddSeconds(31), true) == "~2h 4m" &&
            Format.WidgetReset(now.AddDays(1).AddSeconds(-1), now, true) == "~1d 0h" &&
            Format.WidgetReset(now.AddHours(1).AddSeconds(-1), now, true) == "~1h 0m",
            "short screen estimates round to the nearest minute with hour and day carry");
        Expect(Format.WidgetReset(screen.ResetAt, now, true) == "--" &&
            Format.WidgetReset(now.AddSeconds(59), now, true) == "~<1m" &&
            Format.WidgetReset(now.AddTicks(1), now, true) == "~<1m" &&
            Format.WidgetReset(now, now, true) == "--" && Format.WidgetReset(now.AddTicks(-1), now, true) == "--",
            "missing and expired estimates stay unknown and a future estimate never becomes zero");
        var direct = screen with { LocalLabel = null };
        var other = screen with { Provider = UsageProvider.Codex };
        var local = screen with { Provider = UsageProvider.Claude, LocalLabel = "Local logs" };
        Expect(!direct.IsUsageScreen && !other.IsUsageScreen && !local.IsUsageScreen &&
            Format.WidgetReset(weekly, now.AddSeconds(3), direct.IsUsageScreen) == "5d 11h" &&
            Format.WidgetReset(shortWindow, now.AddSeconds(3), local.IsUsageScreen) == "2h 4m" &&
            Format.WidgetReset(now.AddSeconds(59), now, false) == "<1m" &&
            Format.WidgetReset(now, now, false) == "0m",
            "direct and other provider countdowns preserve their original precision");
    }

    private static void Expect(bool passed, string expectation)
    {
        if (!passed) throw new InvalidOperationException("Synthetic Gemini amount check failed: " + expectation);
    }
}
