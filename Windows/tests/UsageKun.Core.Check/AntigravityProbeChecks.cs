using UsageKun.Core;

internal static class AntigravityProbeChecks
{
    internal static async Task RunAsync()
    {
        var config = new AppConfig { AntigravityProviderEnabled = true };
        int calls = 0;
        var probe = new AntigravityCardProbe(() => config, _ =>
        {
            calls++;
            return Task.FromResult(new CardReport("U03", "Test"));
        });
        Expect((await probe.CheckAsync()).Code == "D00" && calls == 0, "pre-approval gate");
        config.SyncApproved = true;
        config.AntigravityUsageEnabled = false;
        Expect((await probe.CheckAsync()).Code == "D00" && calls == 0, "source opt-out");
        config.AntigravityUsageEnabled = true;
        config.AntigravityProviderEnabled = false;
        Expect((await probe.CheckAsync()).Code == "D00" && calls == 0, "provider opt-out");
        config.AntigravityProviderEnabled = true;
        Expect((await probe.CheckAsync()).Code == "U03" && calls == 1, "approved check runs once");
        var revoked = new AntigravityCardProbe(() => config, _ =>
        {
            config.SyncApproved = false;
            return Task.FromResult(new CardReport("U00", "Test"));
        });
        Expect((await revoked.CheckAsync()).Code == "D00", "approval rechecked after reading");
        config.SyncApproved = true;
        var error = await new AntigravityCardProbe(() => config, _ => throw new IOException("fixture")).CheckAsync();
        Expect(error.Code == "U12" && !error.Hint.Contains("fixture"), "exception details suppressed");
        var now = DateTimeOffset.UtcNow;
        var first = new DesktopTarget(42, now.UtcDateTime, 1);
        var second = first with { Window = 2 };
        var card = AntigravityLabels.Extract(["Gemini Models", "Weekly Limit Remaining", "100%",
            "Refreshes in 5 days, 13 hours", "Five Hour Limit Remaining", "100%"]);
        CardReport Inspect(DesktopSearch search, Func<nint, CardRead> read, Func<DesktopTarget, bool>? valid = null) =>
            AntigravityCardProbe.Inspect(search, new TestReader(read), now, valid ?? (_ => true), default);
        var both = new DesktopSearch(DesktopStatus.Ready, [first, second]);
        var result = Inspect(both, hwnd => hwnd == 1 ? new(CardStage.Usage) : card);
        Expect(result.Code == "U00" && result.Reading?.Percent == 100 &&
            result.Reading.Weekly?.ResetAt == now.AddHours(133) && result.Reading.ResetAt == null,
            "Settings in second window works without local authentication");
        var clock = new CardClock();
        var original = clock.Apply(result);
        var later = clock.Apply(result with { Reading = AntigravityCard.Parse(card.Labels!, now.AddMinutes(10)) });
        Expect(original.Reading?.Weekly?.ResetAt == now.AddHours(133) &&
            later.Reading?.Weekly?.ResetAt == original.Reading.Weekly.ResetAt &&
            later.Reading?.UpdatedAt == now.AddMinutes(10), "repeated refresh does not extend a rounded countdown");
        var stale = clock.Apply(result with { Reading = AntigravityCard.Parse(card.Labels!, now.AddHours(133)) });
        Expect(stale.Code == "U10" && stale.Reading == null, "expired screen estimate cannot imply renewal");
        Expect(clock.Apply(new("U03", "closed")).Reading == null, "closing the pane clears the estimate");
        var single = new DesktopSearch(DesktopStatus.Ready, [first]);
        Expect(Inspect(single, _ => card with { VerifiedDialog = true }).Code == "U00-V",
            "a confirmed virtual dialog is distinguishable from the ordinary card");
        foreach (var (evidence, code) in new[]
        {
            (CardEvidence.DialogTitle, "U00-D"), (CardEvidence.Navigation, "U00-N"), (CardEvidence.OtherGroup, "U00-P")
        })
        {
            var verified = card with { Evidence = evidence, VerifiedDialog = true };
            var valid = Inspect(single, _ => verified);
            Expect(valid.Code == code && valid.Reading?.Percent == 100 && valid.Reading.ResetAt == null &&
                valid.Reading.Weekly?.ResetAt == now.AddHours(133), "validated dialog evidence and separate clocks");
            Expect(Inspect(single, _ => verified with { VerifiedDialog = false }).Reading == null,
                "dialog evidence cannot authenticate a bare window");
            Expect(Inspect(single, _ => verified with { Labels = ["Gemini Models", "Weekly Limit Remaining", "100%"] })
                .Reading == null, "a dialog marker alone cannot verify a partial card");
            Expect(Inspect(both, hwnd => hwnd == 1 ? verified : new(CardStage.Unsafe)).Reading == null,
                "an unclassified rejection in a second window cannot be hidden");
        }
        for (int bits = 0; bits < 16; bits++)
        {
            bool set(int bit) => (bits & bit) != 0;
            var allowed = CardSafety.AllowNavigation(set(1), set(2), set(4), set(8));
            Expect(allowed == (set(1) && ((set(4) && set(8)) || (!set(4) && set(2)))),
                "reject disabled navigation, unselected items and non-button controls without selection");
        }
        var current = AntigravityLabels.Extract(["Gemini Models", "Weekly Limit Remaining", "100%",
            "Refreshes in 5 days 12 hours", "Five Hour Limit Remaining", "100%"]);
        var currentReading = Inspect(single, _ => current with { VerifiedDialog = true, Evidence = CardEvidence.Navigation });
        Expect(currentReading.Code == "U00-N" && currentReading.Reading?.Weekly?.ResetAt == now.AddHours(132) &&
            currentReading.Reading.Percent == 100 && currentReading.Reading.ResetAt == null,
            "test.4 live card shape with no comma and no visible five-hour deadline");
        Expect(!AntigravityCardProbe.Failure(CardStage.Heading).Hint.Contains("Usage found"),
            "closed pane never asserts successful Usage detection");
        // Only a replaced leaf in an otherwise unchanged verified dialog
        // can be confirmed. Never use a stale first result after failure.
        var pass = current with { VerifiedDialog = true, Evidence = CardEvidence.Navigation };
        foreach (var cause in Enum.GetValues<CardBlock>())
        {
            bool eligible = cause is CardBlock.LocalTitleIdentity or CardBlock.MarkerIdentity or CardBlock.RootTitleIdentity or CardBlock.RawTitleVerified
                or CardBlock.BoundedTitleVerified;
            Expect(CardSafety.MayConfirm(cause) == eligible, "only verified ordered traversal and eligible leaf identities may be rechecked");
            for (var bits = 0; bits < 8; bits++)
            {
                var confirmed = CardSafety.Confirm(pass, pass, cause, (bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0);
                Expect((confirmed.Stage == CardStage.Ready) == (eligible && bits == 7),
                    "two independent verified readings require matching scope, group and context");
                if (confirmed.Stage != CardStage.Ready)
                    Expect(confirmed.Labels == null, "no fields retained on disagreement");
            }
        }
        foreach (var (cause, expected) in new[]
        {
            (CardBlock.LocalTitleIdentity, "U00-N/S02"), (CardBlock.MarkerIdentity, "U00-N/S11"),
            (CardBlock.RootTitleIdentity, "U00-N/S18"), (CardBlock.RawTitleVerified, "U00-N/S01R"),
            (CardBlock.BoundedTitleVerified, "U00-N/S27R")
        })
        {
            var confirmed = CardSafety.Confirm(pass, pass, cause, true, true, true);
            var success = Inspect(single, _ => confirmed);
            Expect(success.Code == expected && success.Reading?.Percent == 100 && success.Reading.ResetAt == null &&
                success.Reading.Weekly?.ResetAt == now.AddHours(132), "rechecked code and separate weekly reset");
            foreach (var bad in new[]
            {
                pass with { VerifiedDialog = false }, pass with { Evidence = CardEvidence.DialogTitle },
                pass with { Stage = CardStage.Unsafe }, pass with { Block = CardBlock.WritableValue },
                pass with { Labels = null }, pass with { Labels = ["Gemini Models"] },
                pass with { Labels = pass.Labels!.Select(x => x == "100%" ? "99%" : x).ToList() },
                pass with { Labels = pass.Labels!.Select(x => x.Replace("12 hours", "11 hours")).ToList() }
            })
            {
                var refused = CardSafety.Confirm(pass, bad, cause, true, true, true);
                Expect(refused.Stage == CardStage.Unsafe && refused.Labels == null &&
                    Inspect(single, _ => refused).Reading == null, "disagreeing or unsafe repeated read cannot show a value");
            }
        }
        Expect(!CardSafety.MayConfirm(CardBlock.LocalTitleAbsent) &&
            Inspect(single, _ => pass with { Rechecked = CardBlock.LocalTitleAbsent }).Reading == null,
            "missing heading alone never authenticates quota");
        Expect(Inspect(single, _ => current with { Rechecked = CardBlock.RawTitleVerified }).Reading == null,
            "ordered traversal cannot escape the verified dialog");
        Expect(Inspect(single, _ => new(CardStage.Unsafe, Block: CardBlock.RawOrder,
            Rechecked: CardBlock.LocalTitleAbsent)).Code == "U05-S23/S01", "ordered failure is specific and redacted");
        Expect(AntigravityLabels.ContainsLimit(["Gemini Models", "Weekly Limit", "Remaining", "46%"]) &&
            AntigravityLabels.ContainsLimit(["Gemini Models", "5-Hour Limit Remaining", "97%"]) &&
            !AntigravityLabels.ContainsLimit(["Gemini Models", "Shared limits"]),
            "partial rows stop upward expansion but title wrappers may be followed");
        Expect(!CardSafety.MayConfirm(CardBlock.RawOtherModel) &&
            Inspect(single, _ => current with { Rechecked = CardBlock.BoundedTitleVerified }).Reading == null,
            "a neighbor cannot establish a verified Gemini context on its own");
        var incomplete = AntigravityLabels.BeforeNextModel(["Gemini Models", "Weekly Limit Remaining", "80%"]);
        Expect(Inspect(single, _ => incomplete).Code == "U05-S34/S27" &&
            Inspect(single, _ => incomplete).Reading == null, "a missing window before a boundary remains missing");
        var detail = AntigravityLabels.BeforeNextModel(["Gemini Models", "Weekly Limit Remaining",
            "untrusted-fixture", "Five Hour Limit Remaining", "71%"]);
        var redacted = Inspect(single, _ => detail);
        Expect(redacted.Reading == null && redacted.Code == "U05-S38/S27" && redacted.Forms.ToString() == "W13 F01" &&
            !redacted.Hint.Contains("untrusted-fixture") && !redacted.Hint.Contains("71%"),
            "both fixed row codes are available without returning any amount or rejected text");
        var notice = AntigravityLabels.BeforeNextModel(["Gemini Models", "Weekly Limit Remaining",
            "You have used some of your weekly limit, it will fully refresh in", "5 days, 12 hours", "100%",
            "Five Hour Limit Remaining", "100%"]) with { VerifiedDialog = true, Evidence = CardEvidence.Navigation };
        var twice = CardSafety.Confirm(notice, notice, CardBlock.BoundedTitleVerified, true, true, true);
        var reported = Inspect(single, _ => twice);
        Expect(reported.Code == "U00-N/S27R" && reported.Forms.ToString() == "W08 F01" &&
            reported.Reading?.Weekly?.ResetAt == now.AddHours(132) && reported.Reading.ResetAt == null &&
            reported.Reading.Percent == 100 && reported.Reading.Weekly.PercentLeft == 100 &&
            !reported.Hint.Contains("weekly limit"), "two verified readings report the bounded weekly estimate");
        var other = AntigravityLabels.BeforeNextModel(["Gemini Models", "Weekly Limit Remaining",
            "untrusted-fixture will fully refresh in 3 hours 51%", "Five Hour Limit Remaining", "22%"]);
        var refusedNotice = Inspect(single, _ => other);
        Expect(refusedNotice.Code == "U05-S38/S27" && refusedNotice.Forms.ToString() == "W28 F01" &&
            refusedNotice.Reading == null && !refusedNotice.Hint.Contains("untrusted-fixture") &&
            !refusedNotice.Hint.Contains("51%"), "a shared phrase cannot authorize another subject");
        var changed = CardSafety.Confirm(pass, pass, CardBlock.LocalTitleIdentity, true, false, true);
        Expect(Inspect(single, _ => changed).Code == "U05-S14/S02", "failure also identifies the original check");
        Expect(Inspect(single, _ => new(CardStage.Unsafe, Block: CardBlock.MarkerMissing, Rechecked: CardBlock.MarkerPath))
            .Code == "U05-S09/J1", "include only a fixed marker failure label");
        var peer = pass with { Evidence = CardEvidence.OtherGroup };
        Expect(CardSafety.Confirm(peer, peer, CardBlock.MarkerIdentity, true, true, true).Labels == null,
            "secondary heading changes cannot be retried as navigation");
        var blockedCodes = new HashSet<string>();
        foreach (var reason in Enum.GetValues<CardBlock>().Where(b => b != CardBlock.None))
        {
            var report = Inspect(both, hwnd => hwnd == 1 ? new(CardStage.Usage) :
                new(CardStage.Unsafe, ["untrusted fixture"], reason));
            Expect(report.Code.StartsWith("U05-") && blockedCodes.Add(report.Code) &&
                report.Reading == null && !report.Hint.Contains("fixture"), "unique, redacted refusal reasons");
        }
        Expect(Inspect(both, hwnd => hwnd == 1 ? card : new(CardStage.Unsafe, Block: CardBlock.DifferentProcess))
            .Code == "U05-B", "a conflicting unsafe scope cannot be hidden by another card");
        for (int bits = 0; bits < 32; bits++)
        {
            bool set(int bit) => (bits & bit) != 0;
            var scope = CardSafety.CheckDialog(set(1) ? 73 : 0, set(2), set(4), set(8), set(16));
            Expect((scope == CardBlock.None) == ((bits & 7) == 0 && (bits & 24) != 0),
                "only a visible single virtual dialog with positive semantics qualifies");
        }
        Expect(AntigravityLocations.Code(false, false, false) == "B0" &&
            AntigravityLocations.Code(true, false, false) == "B1" &&
            AntigravityLocations.Code(false, true, false) == "B2" &&
            AntigravityLocations.Code(false, false, true) == "B3",
            "fixed availability labels do not treat a hub as a supported CLI");
        Expect(Inspect(both, _ => card).Code == "U09", "two cards rejected");
        Expect(Inspect(both, _ => throw new InvalidOperationException(), _ => false).Code == "U01",
            "invalidated handles not read");
        int validated = 0;
        Expect(Inspect(both, _ => card, _ => ++validated == 1).Code == "U01",
            "window owner rechecked before returning");
        foreach (var stage in Enum.GetValues<CardStage>().Where(s => s != CardStage.Ready))
        {
            var failed = Inspect(both, _ => new(stage, ["fixture"]));
            Expect(failed.Reading == null && failed.Code.StartsWith("U") &&
                !failed.Hint.Contains("fixture"), "no stale quota or untrusted text after failure");
        }
        var unverified = Inspect(new(DesktopStatus.Unverified, [first]), _ => throw new InvalidOperationException());
        Expect(unverified.Code == "D02" && unverified.Reading == null, "failed verification never inspects controls");
    }

    private sealed class TestReader(Func<nint, CardRead> read) : IDesktopUsageReader
    {
        public CardRead ReadGeminiCard(int processId, nint window, CancellationToken cancellation) => read(window);
    }

    private static void Expect(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Local card test failed: " + message);
    }
}
