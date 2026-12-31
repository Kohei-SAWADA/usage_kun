using UsageKun.Core;
using static UsageKun.Core.AntigravityCard;

internal static class AntigravityLabelChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 31, 14, 42, 21, TimeSpan.FromHours(9));
        const string reset = "Refreshes in 5 days, 13 hours";
        var split = AntigravityLabels.Extract([
            "  gemini", "MODELS\n", "Weekly Limit", "Remaining", "100", "%",
            "Refreshes", "in 5 days,", "13 hours", "FIVE HOUR", "LIMIT REMAINING100%"
        ]);
        Expect(split.Stage == CardStage.Ready && split.Labels != null &&
            split.Labels.SequenceEqual([Heading, Week, "100%", reset, FiveHours, "100%"]),
            "normalize split labels and preserve an absent countdown");
        var full = Parse(split.Labels!, now);
        Expect(full?.ResetAt == null && full?.Percent == 100 && full.Weekly?.PercentLeft == 100 &&
            full.Weekly.ResetAt == now.AddHours(133), "only the weekly window has a reset");

        var joined = AntigravityLabels.Extract([
            "Gemini ModelsFive-Hour Limit Remaining: 98.5%Resets in 3h 45mWeekly Limit Remaining8%Refreshes in 1 day"
        ]);
        var card = joined.Labels == null ? null : Parse(joined.Labels, now);
        Expect(joined.Stage == CardStage.Ready && card?.Percent == 98.5 && card.ResetAt == now.AddMinutes(225) &&
            card.Weekly?.PercentLeft == 8 && card.Weekly.ResetAt == now.AddDays(1) &&
            UsageStore.TrayEntriesFor([card])[0].PercentLeft == 8,
            "joined rows use their own labels, values, and countdowns");

        foreach (var subtitle in new[] { "", "Usage limits", "Shared limits", "Gemini 3.1 Pro (High), Gemini 3 Flash" })
        {
            var result = AntigravityLabels.Extract([
                Heading, subtitle, " Weekly\u00a0Limit  Remaining:0 % ", "5 hour limit remaining", "72.5 %", "RESETS IN 2 HOURS"
            ]);
            Expect(result.Stage == CardStage.Ready && result.Labels?.Count == 6 &&
                result.Labels[1] == Week && result.Labels[2] == "0%" && result.Labels[3] == FiveHours &&
                result.Labels[4] == "72.5%", "only quota fields survive a safe subtitle");
        }

        string[][] invalid =
        [
            [], [Heading], ["Other Models", Week, "90%", FiveHours, "80%"],
            [Heading, Heading, Week, "90%", FiveHours, "80%"],
            [Heading, Week, "90%", Week, "80%"],
            [Heading, Week, "90%", FiveHours, "80%", FiveHours, "80%"],
            [Heading, "Claude and GPT Models", Week, "90%", FiveHours, "80%"],
            [Heading, Week, "90%", "Claude and GPT Models", FiveHours, "80%"],
            [Heading, Week, "90%", FiveHours, "80%", "Other Models"],
            [Heading, "Gemini 3 Pro and GPT", Week, "90%", FiveHours, "80%"],
            [Heading, "Bonus 20%", Week, "90%", FiveHours, "80%"],
            [Heading, Week, "90%", "75%", FiveHours, "80%"],
            [Heading, Week, "90%", FiveHours, "80%", "13%"],
            [Heading, Week, "90%", FiveHours],
            [Heading, Week, FiveHours, "90%", "80%"],
            [Heading, "90%", Week, "80%", FiveHours],
            [Heading, "Weekly Limit Used", "90%", FiveHours, "80%"],
            [Heading, Week, "90", FiveHours, "80%"],
            [Heading, Week, "-1%", FiveHours, "80%"],
            [Heading, Week, "100.1%", FiveHours, "80%"],
            [Heading, Week, "90%", reset, reset, FiveHours, "80%"],
            [Heading, Week, "90%", "Refreshes in 8 days", FiveHours, "80%"],
            [Heading, Week, "90%", FiveHours, "80%", "Refreshes in 5 hours, 1 minute"],
            [Heading, Week, "90%", FiveHours, "80%", "Resets in 0 minutes"],
            [Heading, Week, "90%", FiveHours, "80%", "Resets in 1 day 25 hours"],
            [Heading, Week, "90%", FiveHours, "80%", "Resets in 2 hours and more"],
            [Heading, new string(' ', 257), Week, "90%", FiveHours, "80%"],
            [Heading, .. Enumerable.Repeat(" ", 32), Week, "90%", FiveHours, "80%"],
            [Heading, .. Enumerable.Repeat(new string(' ', 250), 5), Week, "90%", FiveHours, "80%"]
        ];
        foreach (var fragments in invalid)
        {
            var failure = AntigravityLabels.Extract(fragments);
            Expect(failure.Stage != CardStage.Ready && failure.Labels == null,
                "reject mixed, ambiguous, malformed or oversized cards without returning their text");
        }

        var bounded = AntigravityLabels.BeforeNextModel([Heading, Week, "100%",
            "Refreshes in 5 days 12 hours", FiveHours, "100%"]);
        var confirmed = Parse(bounded.Labels!, now);
        Expect(bounded.Stage == CardStage.Ready && confirmed?.Weekly?.ResetAt == now.AddHours(132) &&
            confirmed.ResetAt == null && confirmed.Percent == 100 && confirmed.Weekly.PercentLeft == 100,
            "test.7 card before a following model has only one reset estimate");
        foreach (var fragments in invalid)
        {
            var rejected = AntigravityLabels.BeforeNextModel(fragments);
            Expect(rejected.Stage == CardStage.Unsafe && rejected.Labels == null &&
                rejected.Rechecked == CardBlock.RawOtherModel, "invalid prefix never widens across model boundary");
        }
        foreach (var (parts, reason) in new (string[], CardBlock)[]
        {
            ([Heading], CardBlock.BoundaryEmpty),
            ([Heading, "untrusted-fixture"], CardBlock.BoundaryNoLimits),
            ([Heading, Week, "67%"], CardBlock.BoundaryWeekOnly),
            ([Heading, FiveHours, "81%"], CardBlock.BoundaryFiveOnly),
            ([Heading, Week, "81%", Week, "70%"], CardBlock.BoundaryDuplicate),
            ([Heading, "untrusted-fixture", Week, "81%", FiveHours, "71%"], CardBlock.BoundarySubtitle),
            ([Heading, Week, "81%", FiveHours, "71%", "91%"], CardBlock.BoundaryAmount),
            ([Heading, Week, "81%", FiveHours, "71%", "Resets in 8 hours"], CardBlock.BoundaryReset),
            ([Heading, Week, "81%", FiveHours, "71%", "untrusted-fixture"], CardBlock.BoundaryTrailing)
        })
        {
            var failure = AntigravityLabels.BeforeNextModel(parts);
            Expect(failure.Block == reason && failure.Labels == null &&
                !AntigravityCardProbe.Refusal(failure.Block).Hint.Contains("untrusted-fixture"),
                "prefix diagnostics carry fixed codes only");
        }

        static void Expect(bool success, string message)
        {
            if (!success) throw new InvalidOperationException("Antigravity label check failed: " + message);
        }
    }
}
