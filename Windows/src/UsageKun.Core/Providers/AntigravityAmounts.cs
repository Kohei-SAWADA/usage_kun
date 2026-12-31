using System.Globalization;
using System.Text.RegularExpressions;
using static UsageKun.Core.AntigravityCard;

namespace UsageKun.Core;

// Fixed structural outcomes only. No text, handles or numeric readings are
// embedded in a diagnostic code. The two rows are classified independently.
public enum AmountForm
{
    None = 0, Percent = 1, ResetFirst = 2, WidePercent = 3, Progress = 4, Agreement = 5,
    ShortRefresh = 6, ShortReset = 7, WeeklyNotice = 8,
    Empty = 10, ResetOnly = 11, NoUnit = 12, MissingMark = 13, Repeated = 14, Multiple = 15,
    NoNumber = 16, InvalidNumber = 17, UnexpectedPrefix = 18, UnexpectedSuffix = 19,
    InvalidReset = 20, NoBarLabel = 21, WrongBarLabel = 22, BadRange = 23, ManyBars = 24,
    Conflict = 25, UnboundBar = 26, UnsupportedMark = 27,
    UnknownNotice = 28, WrongNoticeWindow = 29, InvalidNoticeDuration = 30, InvalidNoticeAmount = 31
}

public readonly record struct AmountForms(AmountForm Weekly, AmountForm Five)
{
    private static string Code(AmountForm form) =>
        Enum.IsDefined(form) ? ((int)form).ToString("D2", CultureInfo.InvariantCulture) : "00";
    public override string ToString() => this == default ? "" : $"W{Code(Weekly)} F{Code(Five)}";
}

// Position counts the already accepted static fragments before this control.
public enum GaugeTitle { Unnamed, Week, Five }
public readonly record struct UsageGauge(int Position, GaugeTitle Title, decimal? Percent)
{
    public override string ToString() => "Quota progress control";
}

public static partial class AntigravityLabels
{
    private static readonly Regex Amount = new(
        @"\A(?:100(?:\.0{1,3})?|[0-9]{1,2}(?:\.[0-9]{1,3})?) ?%\z", Options);
    private static readonly Regex TailAmount = new(
        @"(?:^| )(?<amount>(?:100(?:\.0{1,3})?|[0-9]{1,2}(?:\.[0-9]{1,3})?) ?%)\z", Options);
    // Only at the start of an already isolated remaining row. A physical
    // break before a comma is possible when UIA exposes separate controls.
    private static readonly Regex WeeklyLead = new(
        @"\AYou have used some of your weekly limit ?, ?it will fully refresh in *", Options);
    private static readonly Regex ShortLead = new(@"\A(?<verb>Refresh|Reset) in(?: ?:)? ", Options);
    // Joined text can omit the space between the duration unit and the
    // amount. Retain the unit for validation and never cut through digits.
    private static readonly Regex NoticeAmount = new(
        @"[a-z ](?<amount>(?:100(?:\.0{1,3})?|[0-9]{1,2}(?:\.[0-9]{1,3})?) ?%)\z", Options);
    private static readonly Regex SimpleNumber = new(@"\A[0-9]+(?:\.[0-9]+)?\z", Options);

    private readonly record struct Row(AmountForm Form, CardBlock Block = CardBlock.BoundaryAmount,
        string? AmountText = null, string? ResetText = null);

    private static bool ResetStart(string text) =>
        text.StartsWith("Refreshes in ", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Resets in ", StringComparison.OrdinalIgnoreCase);

    private static bool ValidReset(string text, bool five)
    {
        if (!ResetStart(text)) return false;
        var fields = new List<string>();
        return AppendFields(text, fields) && fields.Count == 1 &&
            Parse(five ? [Heading, Week, "0%", FiveHours, "0%", fields[0]]
                       : [Heading, Week, "0%", fields[0], FiveHours, "0%"], DateTimeOffset.UnixEpoch) != null;
    }

    private static Row ParseBoundedRow(string body, bool five, List<UsageGauge> gauges)
    {
        if (gauges.Count > 1) return new(AmountForm.ManyBars);
        var expected = five ? GaugeTitle.Five : GaugeTitle.Week;
        var gauge = gauges.Count == 1 ? gauges[0] : default;
        if (gauge.Title != GaugeTitle.Unnamed && gauge.Title != expected) return new(AmountForm.WrongBarLabel);
        if (gauge.Title == expected && (gauge.Percent is not { } n || n is < 0 or > 100 || decimal.Round(n, 3) != n))
            return new(AmountForm.BadRange);

        var normalized = body.Replace('％', '%').Replace('\u200b', ' ').Replace('\u202f', ' ').Trim();
        var lead = WeeklyLead.Match(normalized);
        if (lead.Success && five) return new(AmountForm.WrongNoticeWindow);
        if (!lead.Success && normalized.Contains("will fully refresh in", StringComparison.OrdinalIgnoreCase))
            return new(AmountForm.UnknownNotice); // Diagnostic only. Never skip an unknown prefix.
        var shortLead = ShortLead.Match(normalized);
        var prefix = AmountForm.None;
        if (lead.Success)
        {
            prefix = AmountForm.WeeklyNotice;
            normalized = "Refreshes in " + normalized[lead.Length..]
                .Replace(" ,", ",", StringComparison.Ordinal);
        }
        else if (shortLead.Success)
        {
            var refresh = shortLead.Groups["verb"].Value.Equals("Refresh", StringComparison.OrdinalIgnoreCase);
            prefix = refresh ? AmountForm.ShortRefresh : AmountForm.ShortReset;
            normalized = (refresh ? "Refreshes in " : "Resets in ") + normalized[shortLead.Length..];
        }
        var first = normalized.IndexOf('%');
        string? reset = null;
        string amount;
        var form = body.Contains('％') ? AmountForm.WidePercent : AmountForm.Percent;
        if (first < 0)
        {
            var timeOnly = ValidReset(normalized, five);
            if (normalized.Length != 0 && !timeOnly)
            {
                if (SimpleNumber.IsMatch(normalized)) return new(AmountForm.NoUnit);
                if (normalized.IndexOfAny(['٪', '﹪', '‰']) >= 0) return new(AmountForm.UnsupportedMark);
                if (ResetStart(normalized)) return new(AmountForm.InvalidReset, CardBlock.BoundaryReset);
                return new(AmountForm.MissingMark);
            }
            // The new sentence describes usage, never an amount. Require the
            // explicit trailing remaining percentage even if a gauge exists.
            if (prefix != AmountForm.None) return new(AmountForm.ResetOnly);
            if (gauges.Count == 0) return new(timeOnly ? AmountForm.ResetOnly : AmountForm.Empty);
            if (gauge.Title == GaugeTitle.Unnamed) return new(AmountForm.NoBarLabel);
            // Only a read-only, explicitly named 0..100 remaining control
            // may supply an otherwise absent percentage. Never invert a bar.
            amount = gauge.Percent!.Value.ToString("0.###", CultureInfo.InvariantCulture) + "%";
            if (timeOnly) reset = normalized;
            form = AmountForm.Progress;
        }
        else
        {
            if (first != normalized.LastIndexOf('%'))
            {
                var a = normalized[..(first + 1)];
                var b = normalized[(first + 1)..].Trim();
                return new(Amount.IsMatch(a) && a == b ? AmountForm.Repeated : AmountForm.Multiple);
            }
            var part = normalized[..(first + 1)];
            if (Amount.IsMatch(part))
            {
                amount = part;
                var tail = normalized[(first + 1)..].Trim();
                if (tail.Length != 0)
                {
                    if (!ResetStart(tail)) return new(AmountForm.UnexpectedSuffix, CardBlock.BoundaryTrailing);
                    if (!ValidReset(tail, five)) return new(AmountForm.InvalidReset, CardBlock.BoundaryReset);
                    reset = tail;
                }
            }
            else if (ResetStart(normalized))
            {
                var tail = (lead.Success ? NoticeAmount : TailAmount).Match(normalized);
                if (!tail.Success) return new(lead.Success ? AmountForm.InvalidNoticeAmount : AmountForm.InvalidNumber);
                amount = tail.Groups["amount"].Value;
                reset = normalized[..tail.Groups["amount"].Index].TrimEnd();
                if (!ValidReset(reset, five))
                    return new(lead.Success ? AmountForm.InvalidNoticeDuration : AmountForm.InvalidReset,
                        CardBlock.BoundaryReset);
                form = prefix == AmountForm.None ? AmountForm.ResetFirst : prefix;
            }
            else
            {
                if (!part.Any(char.IsAsciiDigit)) return new(AmountForm.NoNumber);
                return new(part.Any(char.IsLetter) ? AmountForm.UnexpectedPrefix : AmountForm.InvalidNumber);
            }
            amount = amount.Replace(" %", "%", StringComparison.Ordinal);
            if (gauge.Title == expected)
            {
                if (!decimal.TryParse(amount[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                        out var shown) || shown != gauge.Percent) return new(AmountForm.Conflict);
                form = AmountForm.Agreement;
            }
        }
        return new(form, CardBlock.None, amount, reset);
    }

    private static CardRead BoundedRows(IReadOnlyList<string> fragments, string rows, MatchCollection limits,
        IReadOnlyList<UsageGauge> gauges)
    {
        var byRow = new[] { new List<UsageGauge>(), new List<UsageGauge>() };
        foreach (var gauge in gauges)
        {
            var before = gauge.Position > 0 && gauge.Position <= fragments.Count
                ? Limit.Matches(Normalize(fragments.Take(gauge.Position))).Count : 0;
            if (before is < 1 or > 2)
                return new(CardStage.Unsafe, Block: CardBlock.BoundaryAmount, Rechecked: CardBlock.RawOtherModel,
                    Forms: new(AmountForm.UnboundBar, AmountForm.UnboundBar));
            byRow[before - 1].Add(gauge);
        }

        var weekly = AmountForm.None;
        var five = AmountForm.None;
        var failure = CardBlock.None;
        var fields = new List<string>(7) { Heading };
        for (int i = 0; i < 2; i++)
        {
            var match = limits[i];
            bool shortWindow = match.Groups["five"].Success;
            var end = i == 0 ? limits[1].Index : rows.Length;
            var row = ParseBoundedRow(rows[(match.Index + match.Length)..end].Trim(), shortWindow, byRow[i]);
            if (shortWindow) five = row.Form;
            else weekly = row.Form;
            if (row.Block != CardBlock.None)
            {
                if (failure == CardBlock.None) failure = row.Block;
                continue;
            }
            fields.Add(shortWindow ? FiveHours : Week);
            fields.Add(row.AmountText!);
            if (row.ResetText != null) fields.Add(row.ResetText);
        }
        var forms = new AmountForms(weekly, five);
        if (failure == CardBlock.None && Parse(fields, DateTimeOffset.UnixEpoch) == null)
            failure = CardBlock.BoundaryReset;
        return failure != CardBlock.None
            ? new(CardStage.Unsafe, Block: failure, Rechecked: CardBlock.RawOtherModel, Forms: forms)
            : new(CardStage.Ready, fields, Forms: forms);
    }
}
