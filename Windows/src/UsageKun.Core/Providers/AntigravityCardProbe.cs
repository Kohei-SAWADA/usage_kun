namespace UsageKun.Core;

public sealed record CardReport(string Code, string Hint, UsageSnapshot? Reading = null, AmountForms Forms = default)
{
    public override string ToString() => Code;
}

/// A local-only check. This path has no reference to launch arguments, HTTP,
/// provider credentials, the full composite refresh, settings writes or logging.
public sealed class AntigravityCardProbe
{
    private static int _busy;
    private readonly CardClock _clock = new();
    private readonly Func<AppConfig> _load;
    private readonly Func<DateTimeOffset, Task<CardReport>> _read;

    public AntigravityCardProbe(AppConfigStore store, IDesktopUsageReader reader)
        : this(store.Load, now => ReadAsync(reader, now)) { }

    internal AntigravityCardProbe(Func<AppConfig> load, Func<DateTimeOffset, Task<CardReport>> read)
    {
        _load = load;
        _read = read;
    }

    public async Task<CardReport> CheckAsync()
    {
        bool Approved()
        {
            var config = _load();
            return config.SyncApproved && config.AntigravityProviderEnabled && config.AntigravityUsageEnabled;
        }
        var paused = new CardReport("D00", "Saved Antigravity sync is off or unapproved. No inspection.");
        try
        {
            if (!Approved()) return _clock.Apply(paused);
            var result = await _read(DateTimeOffset.Now);
            return _clock.Apply(Approved() ? result : paused);
        }
        catch { return _clock.Apply(Failure(CardStage.Failed)); }
    }

    internal static async Task<CardReport> ReadAsync(IDesktopUsageReader reader, DateTimeOffset now)
    {
        if (!OperatingSystem.IsWindows()) return new("D01", "Desktop is unavailable.");
        if (Interlocked.Exchange(ref _busy, 1) != 0) return Failure(CardStage.Timeout);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var cancellation = timeout.Token;
        try
        {
            // Off the WPF dispatcher. A hung provider can occupy at most one
            // worker. UI Automation sometimes needs a first query to initialize.
            return await Task.Run(() =>
            {
                try
                {
                    var search = AntigravityDesktop.Find(cancellation);
                    var result = Inspect(search, reader, now, t => t.IsCurrent(), cancellation);
                    if (result.Code is "U02" or "U03" or "U04" && !cancellation.WaitHandle.WaitOne(450))
                        result = Inspect(search, reader, now, t => t.IsCurrent(), cancellation);
                    return result;
                }
                finally { Volatile.Write(ref _busy, 0); }
            }).WaitAsync(cancellation);
        }
        catch (OperationCanceledException) { return Failure(CardStage.Timeout); }
        catch { return Failure(CardStage.Failed); }
    }

    internal static CardReport Inspect(DesktopSearch search, IDesktopUsageReader reader, DateTimeOffset now,
        Func<DesktopTarget, bool> current, CancellationToken cancellation)
    {
        if (search.Status != DesktopStatus.Ready) return search.Status switch
        {
            DesktopStatus.Missing => new("D01", "Open Antigravity Desktop in this Windows session."),
            DesktopStatus.Unverified => new("D02", "Could not verify the Desktop owner or installation."),
            DesktopStatus.NoWindow => new("D03", "Restore the Desktop window. Keep Settings > Usage visible."),
            DesktopStatus.Ambiguous => new("D04", "Multiple Desktop candidates. Keep one Usage window visible."),
            _ => new("D05", "Windows could not verify the application.")
        };
        UsageSnapshot? found = null;
        bool verifiedDialog = false;
        var evidence = CardEvidence.Standard;
        AmountForms forms = default, refusedForms = default;
        CardBlock rechecked = CardBlock.None;
        CardStage furthest = CardStage.Window;
        CardBlock blocked = CardBlock.None;
        CardBlock detail = CardBlock.None;
        foreach (var target in search.Windows)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!current(target)) continue;
            var card = reader.ReadGeminiCard(target.ProcessId, target.Window, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!current(target)) return Failure(CardStage.Window);
            if (card.Stage == CardStage.Ambiguous) return Failure(CardStage.Ambiguous);
            if (card.Stage != CardStage.Ready)
            {
                if (card.Stage == CardStage.Unsafe && card.Block == CardBlock.None) return Failure(CardStage.Unsafe);
                if (card.Stage == CardStage.Unsafe && blocked == CardBlock.None)
                {
                    blocked = card.Block;
                    detail = card.Rechecked;
                    refusedForms = card.Forms;
                }
                if (card.Stage > furthest) furthest = card.Stage;
                continue;
            }
            if (found != null) return Failure(CardStage.Ambiguous);
            if (card.Labels == null || AntigravityCard.Parse(card.Labels, now) is not { } parsed)
                return Failure(CardStage.Values);
            if (!card.VerifiedDialog && (card.Evidence != CardEvidence.Standard || card.Rechecked != CardBlock.None))
                return Refusal(CardBlock.DialogContext);
            evidence = card.Evidence;
            rechecked = card.Rechecked;
            forms = card.Forms;
            found = parsed;
            verifiedDialog = card.VerifiedDialog;
        }
        if (blocked != CardBlock.None)
        {
            var denied = Refusal(blocked) with { Forms = refusedForms };
            var suffix = Refusal(detail).Code;
            return suffix.StartsWith("U05-", StringComparison.Ordinal)
                ? denied with { Code = denied.Code + "/" + suffix[4..] } : denied;
        }
        if (found == null) return Failure(furthest);
        if (!verifiedDialog) return new("U00", "Visible Gemini card. Times are approximate.", found);
        CardReport report = evidence switch
        {
            CardEvidence.Standard => new("U00-V", "Verified dialog section. Times are approximate.", found),
            CardEvidence.DialogTitle => new("U00-D", "Verified Usage dialog title. Times are approximate.", found),
            CardEvidence.Navigation => new("U00-N", "Verified dialog navigation and limits. Times are approximate.", found),
            CardEvidence.OtherGroup => new("U00-P", "Verified sibling model heading and limits. Times are approximate.", found),
            _ => Refusal(CardBlock.DialogContext)
        };
        if (rechecked == CardBlock.None) return report;
        if (!CardSafety.MayConfirm(rechecked) || report.Reading == null) return Refusal(rechecked);
        return report with { Forms = forms, Code = report.Code + "/" + Refusal(rechecked).Code[4..],
            Hint = "Two independent card checks agree. Times are approximate." };
    }

    internal static CardReport Refusal(CardBlock block) => block switch
    {
        CardBlock.BrokenPath => new("U05-A", "The verified window root was not reached."),
        CardBlock.DifferentProcess => new("U05-B", "The owner changed along the control path."),
        CardBlock.PasswordAncestor => new("U05-C", "A protected ancestor blocked the check."),
        CardBlock.EditableAncestor => new("U05-D", "An editor contains the control."),
        CardBlock.SelectorAncestor => new("U05-E", "A selector contains the control."),
        CardBlock.NativeWindow => new("U05-F", "A nested native window requires separate verification."),
        CardBlock.UnconfirmedDialog => new("U05-G", "A nested window lacks verified dialog semantics."),
        CardBlock.MultipleDialogs => new("U05-H", "More than one nested dialog surrounds the card."),
        CardBlock.Depth => new("U05-I", "The control path exceeds the safety limit."),
        CardBlock.DialogContext => new("U05-J", "Both row titles are visible but no independent section marker was verified."),
        CardBlock.NoDialogMarkers => new("U05-J0", "No section marker and no complete pair of static row titles."),
        CardBlock.MarkerPath => new("U05-J1", "A section marker failed same-dialog path verification."),
        CardBlock.MarkerCount => new("U05-J2", "Too many section markers or ambiguous navigation."),
        CardBlock.MarkerRole => new("U05-J3", "The section marker has no supported control role."),
        CardBlock.MarkerInsideCard => new("U05-J4", "The corroborating marker is inside the candidate card."),
        CardBlock.InactiveSection => new("U05-J5", "Navigation is disabled or explicitly unselected."),
        CardBlock.PasswordInGroup => new("U05-K", "The candidate group contains a protected field."),
        CardBlock.EditorInGroup => new("U05-L", "The candidate group contains an editor."),
        CardBlock.SelectorInGroup => new("U05-M", "The candidate group contains a selector."),
        CardBlock.WindowInGroup => new("U05-N", "The candidate group includes another window."),
        CardBlock.DocumentInGroup => new("U05-O", "The candidate group includes another document."),
        CardBlock.ForeignInGroup => new("U05-P", "The candidate group spans multiple owners."),
        CardBlock.LabelChanged => new("U05-Q", "A visible label changed during the check."),
        CardBlock.WritableValue => new("U05-R", "A writable or unverifiable value control was found."),
        CardBlock.LocalTitleAbsent => new("U05-S01", "The local text list did not contain the verified heading."),
        CardBlock.RawTitleVerified => new("U05-S01R", "The ordered heading path still needs two matching readings."),
        CardBlock.RawAncestry => new("U05-S22", "A control does not belong to the original card path."),
        CardBlock.RawOrder => new("U05-S23", "The forward and backward sibling links disagree."),
        CardBlock.RawBudget => new("U05-S24", "The isolated control tree exceeded its size or depth bound."),
        CardBlock.RawAnchor => new("U05-S25", "The original static heading is no longer visible and exact."),
        CardBlock.RawNoRows => new("U05-S26", "The heading has no verified following rows in this group."),
        CardBlock.BoundedTitleVerified => new("U05-S27R", "The Gemini section before the next model needs two matching readings."),
        CardBlock.BoundaryEmpty => new("U05-S32", "No visible static rows between the two model headings."),
        CardBlock.BoundaryNoLimits => new("U05-S33", "Text before the next model has no recognized remaining-limit titles."),
        CardBlock.BoundaryWeekOnly => new("U05-S34", "Only the weekly title was found before the next model."),
        CardBlock.BoundaryFiveOnly => new("U05-S35", "Only the five-hour title was found before the next model."),
        CardBlock.BoundaryDuplicate => new("U05-S36", "Repeated limit or heading before the next model."),
        CardBlock.BoundarySubtitle => new("U05-S37", "An unrecognized subtitle precedes the Gemini limits."),
        CardBlock.BoundaryAmount => new("U05-S38", "Remaining amounts could not be confirmed. W = weekly, F = five-hour."),
        CardBlock.GaugeChanged => new("U05-S47", "Progress control identity, position or value changed."),
        CardBlock.BoundaryReset => new("U05-S39", "The Gemini reset duration could not be validated."),
        CardBlock.BoundaryTrailing => new("U05-S40", "Unrecognized text follows a Gemini percentage."),
        CardBlock.BoundaryChanged => new("U05-S41", "The ending heading or its parent changed between passes."),
        CardBlock.BoundaryOverlap => new("U05-S42", "A field overlaps the next model heading or its controls."),
        CardBlock.BoundarySize => new("U05-S43", "The visible Gemini section exceeds the card limits."),
        CardBlock.BoundaryPath => new("U05-S44", "The ending heading failed same-group verification."),
        CardBlock.BoundaryHidden => new("U05-S45", "The only section marker is not the excluded heading."),
        CardBlock.BoundaryInline => new("U05-S46", "The next model heading is inside a text label."),
        CardBlock.RawOtherModel => new("U05-S27", "A separate model group would be crossed."),
        CardBlock.RawDuplicate => new("U05-S28", "A second heading appears on the card path."),
        CardBlock.RawIdentity => new("U05-S29", "The heading identity changed during ordered verification."),
        CardBlock.RawIncomplete => new("U05-S30", "Only one limit was isolated. Neighboring groups were excluded."),
        CardBlock.RawRecheck => new("U05-S31", "The repeated ordered pass did not confirm the original heading."),
        CardBlock.LocalTitleIdentity => new("U05-S02", "The local heading has a different element identity."),
        CardBlock.WindowAfterParse => new("U05-S03", "The window failed validation after quota parsing."),
        CardBlock.TitleHidden => new("U05-S04", "The heading became offscreen after parsing."),
        CardBlock.TitleName => new("U05-S05", "The heading no longer matches the fixed title."),
        CardBlock.ScopeIdentity => new("U05-S06", "The verified dialog identity changed."),
        CardBlock.ParentPath => new("U05-S07", "The heading path no longer reaches the original group."),
        CardBlock.ParentDialog => new("U05-S08", "A nested dialog now separates the heading from the group."),
        CardBlock.MarkerMissing => new("U05-S09", "The original section evidence is no longer available."),
        CardBlock.MarkerKind => new("U05-S10", "The type of section evidence changed."),
        CardBlock.MarkerIdentity => new("U05-S11", "The section element identity changed."),
        CardBlock.WindowAfterGroup => new("U05-S12", "The window failed its final visibility or owner check."),
        CardBlock.SecondScope => new("U05-S13", "The repeated check found a different verified scope."),
        CardBlock.SecondGroup => new("U05-S14", "The repeated check found a different card container or depth."),
        CardBlock.SecondEvidence => new("U05-S15", "The repeated check found a different type of evidence."),
        CardBlock.SecondLimits => new("U05-S16", "The two complete readings disagree. No values were used."),
        CardBlock.RootTitleMissing => new("U05-S17", "The unique heading was lost from the original window."),
        CardBlock.RootTitleIdentity => new("U05-S18", "The heading identity changed at the final window check."),
        CardBlock.SecondRead => new("U05-S19", "The second pass did not confirm a complete card."),
        CardBlock.MarkerRoleChanged => new("U05-S20", "The section control changed role or exact title."),
        CardBlock.RecheckOwner => new("U05-S21", "The window changed before confirmation."),
        _ => new("U05", "Card isolation could not be verified.")
    };

    internal static CardReport Failure(CardStage stage) => stage switch
    {
        CardStage.Window => new("U01", "The window changed or is hidden. Restore it and retry."),
        CardStage.Tree => new("U02", "Windows exposes no visible controls. Keep Usage open and retry."),
        CardStage.Usage => new("U03", "No confirmed Usage section. Open Settings > Usage."),
        CardStage.Heading => new("U04", "No visible Gemini Models heading. The Usage pane may be closed."),
        CardStage.Unsafe => new("U05", "Card isolation could not be verified."),
        CardStage.Layout => new("U06", "Gemini Models found. The card is not isolated in this layout."),
        CardStage.Limits => new("U07", "Keep both remaining-limit labels visible on the Gemini card."),
        CardStage.Values => new("U08", "Both remaining percentages could not be verified."),
        CardStage.Ambiguous => new("U09", "Multiple or mixed cards. Show one Gemini Models card."),
        CardStage.Countdown => new("U10", "The reset countdown could not be verified."),
        CardStage.Timeout => new("U11", "The local check is busy or timed out. Retry once."),
        _ => new("U12", "Windows UI Automation could not read the card.")
    };
}
