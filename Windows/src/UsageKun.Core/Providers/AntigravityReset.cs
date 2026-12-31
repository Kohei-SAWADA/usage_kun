using System.Text.Json;

namespace UsageKun.Core;

internal static class AntigravityReset
{
    // The service must supply the zone. An unqualified timestamp is ambiguous
    // across time zones and cannot safely be assigned to Windows local time.
    internal static DateTimeOffset? Absolute(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: >= 20 } text ||
            !(text.EndsWith('Z') || (text[^6] is '+' or '-' && text[^3] == ':')) ||
            !value.TryGetDateTimeOffset(out var at)) return null;
        return at.ToUniversalTime();
    }
}

// A rounded countdown on screen is an estimate. Re-reading the identical
// countdown must not push its estimated deadline forward on every poll.
internal sealed class CardClock
{
    private readonly Limit _five = new();
    private readonly Limit _week = new();

    internal CardReport Apply(CardReport report)
    {
        if (report.Reading is not { } card || card.Weekly is not { } week)
        {
            Clear();
            return report;
        }
        var primaryReset = _five.Observe(card.Percent, card.ResetAt, card.UpdatedAt);
        var weeklyReset = _week.Observe(week.PercentLeft, week.ResetAt, card.UpdatedAt);
        if (primaryReset <= card.UpdatedAt || weeklyReset <= card.UpdatedAt)
            return new("U10", "A displayed countdown expired. Refresh Usage before checking again.");
        return report with { Reading = card with
        {
            ResetAt = primaryReset, Weekly = week with { ResetAt = weeklyReset }
        }};
    }

    internal void Clear() { _five.Clear(); _week.Clear(); }

    private sealed class Limit
    {
        private double? _remaining;
        private TimeSpan? _duration;
        private DateTimeOffset? _deadline;

        internal void Clear() { _remaining = null; _duration = null; _deadline = null; }

        internal DateTimeOffset? Observe(double? remaining, DateTimeOffset? deadline, DateTimeOffset now)
        {
            var duration = deadline - now;
            if (remaining != _remaining || duration != _duration || deadline < _deadline)
                _deadline = deadline;
            _remaining = remaining;
            _duration = duration;
            return _deadline;
        }
    }
}
