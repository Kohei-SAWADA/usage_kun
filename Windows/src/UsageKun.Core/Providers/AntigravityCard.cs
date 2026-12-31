using System.Globalization;
using System.Text.RegularExpressions;

namespace UsageKun.Core;

/// Optional read-only bridge to the visible English Settings > Usage card.
/// The caller has already verified the parent application of the Desktop server.
public interface IDesktopUsageReader
{
    CardRead ReadGeminiCard(int processId, nint window, CancellationToken cancellation);
}

public enum CardStage
{
    Window, Tree, Usage, Heading, Unsafe, Layout, Limits, Values,
    Ambiguous, Countdown, Timeout, Failed, Ready
}

// Only canonical quota fields travel across the UI boundary. No window text in diagnostics.
public enum CardBlock
{
    None, BrokenPath, DifferentProcess, PasswordAncestor, EditableAncestor, SelectorAncestor,
    NativeWindow, UnconfirmedDialog, MultipleDialogs, Depth, DialogContext,
    PasswordInGroup, EditorInGroup, SelectorInGroup, WindowInGroup, DocumentInGroup,
    ForeignInGroup, LabelChanged, WritableValue,
    LocalTitleAbsent, LocalTitleIdentity, WindowAfterParse, TitleHidden,
    TitleName, ScopeIdentity, ParentPath, ParentDialog,
    MarkerMissing, MarkerKind, MarkerIdentity, WindowAfterGroup,
    SecondScope, SecondGroup, SecondEvidence, SecondLimits,
    RootTitleMissing, RootTitleIdentity, SecondRead, MarkerRoleChanged,
    RecheckOwner, RawTitleVerified, RawAncestry, RawOrder, RawBudget, RawAnchor, RawNoRows,
    RawOtherModel, RawDuplicate, RawIdentity, RawIncomplete, RawRecheck,
    BoundedTitleVerified, BoundaryEmpty, BoundaryNoLimits, BoundaryWeekOnly,
    BoundaryFiveOnly, BoundaryDuplicate, BoundarySubtitle, BoundaryAmount,
    BoundaryReset, BoundaryTrailing, BoundaryChanged, BoundaryOverlap,
    BoundarySize, BoundaryPath, BoundaryHidden, BoundaryInline, GaugeChanged,
    NoDialogMarkers, MarkerPath, MarkerCount, MarkerRole, MarkerInsideCard, InactiveSection
}

public enum CardEvidence { Standard, DialogTitle, Navigation, OtherGroup }

public sealed record CardRead(CardStage Stage, IReadOnlyList<string>? Labels = null, CardBlock Block = CardBlock.None, bool VerifiedDialog = false,
    CardEvidence Evidence = CardEvidence.Standard, CardBlock Rechecked = CardBlock.None,
    AmountForms Forms = default)
{
    public override string ToString() => Stage.ToString();
}

public static class AntigravityCard
{
    public const string Heading = "Gemini Models";
    public const string Week = "Weekly Limit Remaining";
    public const string FiveHours = "Five Hour Limit Remaining";
    private const string Duration = @"[0-9]{1,3} ?(?:d(?:ays?)?|h(?:ours?)?|m(?:inutes?)?)";
    private static readonly Regex Field = new(
        @"\A(?:" + Week + "|" + FiveHours +
        @"|(?:100(?:\.0{1,3})?|[0-9]{1,2}(?:\.[0-9]{1,3})?) ?%" +
        @"|(?i:(?:refreshes|resets) in " + Duration + "(?:,? ?" + Duration + @"){0,2}\.?))",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    // Some renderers expose one static label per line, others join adjacent fields.
    public static bool AppendFields(string label, List<string> fields)
    {
        if (label.Length is 0 or > 192) return false;
        var rest = string.Join(" ", label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (rest.Length == 0) return false;
        while (rest.Length > 0)
        {
            var match = Field.Match(rest);
            if (!match.Success || fields.Count >= 7) return false;
            fields.Add(match.Value.Replace(" %", "%", StringComparison.Ordinal));
            rest = rest[match.Length..].TrimStart();
        }
        return true;
    }

    // Read a whole card or nothing. A quota must be explicitly labeled remaining,
    // and another model group's limits must never fill gaps in the Gemini card.
    internal static UsageSnapshot? Parse(IReadOnlyList<string> labels, DateTimeOffset now)
    {
        if (labels.Count is < 5 or > 7 || labels[0] != Heading) return null;
        UsageWindow? primary = null, weekly = null;
        for (int index = 1; index < labels.Count;)
        {
            string label = labels[index++];
            bool five = label == FiveHours;
            if ((!five && label != Week) || (five ? primary : weekly) != null ||
                index >= labels.Count) return null;
            string amount = labels[index++];
            if (amount.Length is < 2 or > 12 || !amount.EndsWith('%') ||
                !double.TryParse(amount.AsSpan(0, amount.Length - 1), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var remaining) || !Format.IsValidPercent(remaining)) return null;

            DateTimeOffset? reset = null;
            if (index < labels.Count && Countdown(labels[index]) is { } duration)
            {
                if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(five ? 5 : 168)) return null;
                reset = now.Add(duration);
                index++;
            }
            if (five) primary = new(remaining, reset);
            else weekly = new(remaining, reset);
        }
        if (primary?.PercentLeft is not { } left || weekly?.PercentLeft is not { } week) return null;
        return new UsageSnapshot
        {
            Provider = UsageProvider.Antigravity, Status = UsageStatusRules.Status(left, week),
            Percent = left, Used = left, Unit = "%", MetricTitle = "5 hour left",
            ResetAt = primary.ResetAt, UpdatedAt = now, Weekly = weekly,
            Source = "Antigravity Settings > Usage", LocalLabel = "Usage screen",
            Message = "Visible Gemini Models card. Refresh it in Antigravity first. Reset times are approximate."
        };
    }

    private static TimeSpan? Countdown(string label)
    {
        if (label.Length > 80) return null;
        var match = Regex.Match(label,
            @"^(?:refreshes|resets) in\s+(?:(\d{1,2})\s*d(?:ays?)?[,]?\s*)?(?:(\d{1,3})\s*h(?:ours?)?[,]?\s*)?(?:(\d{1,2})\s*m(?:inutes?)?)?\.?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        if (!match.Success) return null;
        int Unit(int n) => int.TryParse(match.Groups[n].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
        if (Unit(3) >= 60 || Unit(1) != 0 && Unit(2) >= 24) return null;
        return new TimeSpan(Unit(1), Unit(2), Unit(3), 0);
    }
}
