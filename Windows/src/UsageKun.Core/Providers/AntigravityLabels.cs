using System.Text.RegularExpressions;
using static UsageKun.Core.AntigravityCard;

namespace UsageKun.Core;

/// Recognizes only static text from a previously verified, visible Gemini card.
/// Never include unrecognized UI text in either a successful result or an error.
public static partial class AntigravityLabels
{
    private const RegexOptions Options =
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    private static readonly Regex Limit = new(
        @"(?:(?<five>(?:Five|5)[ -]Hours?|5H)|Weekly|1[ -]Week) Limit Remaining *:? *", Options);

    // A card may list Gemini variants below its heading. Do not skip arbitrary
    // prose, other model groups or extra percentages while looking for limits.
    private const string Variant = @"Gemini(?: [0-9](?:\.[0-9])?)? (?:Pro|Flash)(?: \((?:High|Low)\))?";
    private static readonly Regex Subtitle = new(
        @"\A(?:(?:Model )?Usage(?: limits)?|Shared limits?|Limits shared across models|" +
        @"(?:Includes:? )?" + Variant + @"(?:(?:,? | [·&] | and )" + Variant + @")*)\.?\z", Options);

    // Do not assemble two limits by climbing out of a partial model card.
    public static bool ContainsLimit(IReadOnlyList<string> fragments) =>
        Limit.IsMatch(string.Join(" ", string.Join(" ", fragments).Split((char[]?)null,
            StringSplitOptions.RemoveEmptyEntries)));

    private static string Normalize(IEnumerable<string> text) =>
        string.Join(" ", string.Join(" ", text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static CardRead Extract(IReadOnlyList<string> text) => Extract(text, bounded: false, []);

    // Caller has already stopped at the *first* verified next model heading.
    // Parse only this prefix with strict per-window amount validation. Every
    // refusal is terminal: never widen the group to fill in a missing field.
    public static CardRead BeforeNextModel(IReadOnlyList<string> prefix, IReadOnlyList<UsageGauge>? gauges = null) =>
        Extract(prefix, bounded: true, gauges ?? []);

    private static CardRead Extract(IReadOnlyList<string> text, bool bounded, IReadOnlyList<UsageGauge> gauges)
    {
        CardRead Reject(CardStage stage, CardBlock reason) => bounded
            ? new(CardStage.Unsafe, Block: reason, Rechecked: CardBlock.RawOtherModel)
            : new(stage);

        if (text.Count is 0 or > 32) return Reject(CardStage.Layout, CardBlock.BoundarySize);
        int length = 0;
        foreach (var part in text)
        {
            if (part is null || part.Length > 256 || (length += part.Length) > 1024)
                return Reject(CardStage.Layout, CardBlock.BoundarySize);
        }

        // UI Automation can combine a row into one string, or expose separate
        // words, numbers, and percent signs. Preserve the original reading order.
        var card = Normalize(text);
        if (!card.StartsWith(Heading, StringComparison.OrdinalIgnoreCase)) return Reject(CardStage.Heading, CardBlock.BoundaryPath);
        var rows = card[Heading.Length..].TrimStart();
        if (rows.Contains(Heading, StringComparison.OrdinalIgnoreCase)) return Reject(CardStage.Ambiguous, CardBlock.BoundaryDuplicate);

        var limits = Limit.Matches(rows);
        if (limits.Count == 0)
            return Reject(CardStage.Limits, rows.Length == 0 ? CardBlock.BoundaryEmpty : CardBlock.BoundaryNoLimits);
        if (limits.Count == 1)
            return Reject(CardStage.Limits, limits[0].Groups["five"].Success
                ? CardBlock.BoundaryFiveOnly : CardBlock.BoundaryWeekOnly);
        if (limits.Count != 2 || limits[0].Groups["five"].Success == limits[1].Groups["five"].Success)
            return Reject(CardStage.Ambiguous, CardBlock.BoundaryDuplicate);
        var subtitle = rows[..limits[0].Index].TrimEnd();
        if (subtitle.Length > 0 && !Subtitle.IsMatch(subtitle))
            return Reject(CardStage.Ambiguous, CardBlock.BoundarySubtitle);

        if (bounded) return BoundedRows(text, rows, limits, gauges);

        var fields = new List<string>(7) { Heading };
        for (int i = 0; i < limits.Count; i++)
        {
            var match = limits[i];
            var end = i + 1 < limits.Count ? limits[i + 1].Index : rows.Length;
            var body = rows[(match.Index + match.Length)..end].TrimEnd();
            int percent = body.IndexOf('%');
            if (percent < 0) return Reject(CardStage.Values, CardBlock.BoundaryAmount);
            if (percent != body.LastIndexOf('%')) return Reject(CardStage.Ambiguous, CardBlock.BoundaryAmount);
            fields.Add(match.Groups["five"].Success ? FiveHours : Week);
            if (!AppendFields(body[..(percent + 1)], fields)) return Reject(CardStage.Values, CardBlock.BoundaryAmount);
            var countdown = body[(percent + 1)..].TrimStart();
            if (countdown.Length == 0) continue;
            if (!countdown.StartsWith("Refreshes in ", StringComparison.OrdinalIgnoreCase) &&
                !countdown.StartsWith("Resets in ", StringComparison.OrdinalIgnoreCase))
                return Reject(CardStage.Ambiguous, CardBlock.BoundaryTrailing);
            if (!AppendFields(countdown, fields)) return Reject(CardStage.Countdown, CardBlock.BoundaryReset);
        }

        // Use the card parser as the single authority for valid durations. The
        // caller assigns the actual observation time when creating its snapshot.
        return Parse(fields, DateTimeOffset.UnixEpoch) == null
            ? Reject(CardStage.Countdown, CardBlock.BoundaryReset)
            : new(CardStage.Ready, fields);
    }
}
