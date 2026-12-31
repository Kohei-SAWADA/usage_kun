using System.Text;
using System.Text.Json;

namespace UsageKun.Core;

/// Parses one agy usage --json result. Only the two Gemini remaining quotas
/// and their explicit reset timestamps may leave this boundary.
public static class AntigravityCliQuota
{
    private const int MaxOutputBytes = 1_048_576;
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    public static UsageSnapshot? Parse(string json, DateTimeOffset now) => Inspect(json, now).Reading;

    /// Returns only fixed structural codes, never response fields or exception text.
    public static string Explain(string json, DateTimeOffset now) => Inspect(json, now).Code;

    internal static (UsageSnapshot? Reading, string Code) Inspect(string json, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxOutputBytes ||
            Encoding.UTF8.GetByteCount(json) > MaxOutputBytes) return (null, "J01");
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, "J03");
            if (!UniqueProperties(root)) return (null, "J02");
            if (JsonValue.Property(root, "status").ValueKind == JsonValueKind.Undefined) return (null, "J04");
            if (JsonValue.String(root, "status") != "SUCCESS") return (null, "J05");
            var command = JsonValue.Property(root, "command");
            if (JsonValue.String(command, "name") != "usage") return (null, "J06");

            var groups = JsonValue.Property(JsonValue.Property(command, "data"), "groups");
            if (groups.ValueKind != JsonValueKind.Array) return (null, "J07");
            var group = Unique(groups, "name", "Gemini Models", out var ambiguous);
            if (ambiguous) return (null, "J09");
            if (group.ValueKind == JsonValueKind.Undefined) return (null, "J08");
            if (!Enabled(group)) return (null, "J10");
            var buckets = JsonValue.Property(group, "buckets");
            if (buckets.ValueKind != JsonValueKind.Array) return (null, "J11");
            var (five, fiveCode) = Window(buckets, "gemini-5h", "5h", now, TimeSpan.FromHours(5));
            var (week, weekCode) = Window(buckets, "gemini-weekly", "weekly", now, TimeSpan.FromDays(7));
            var code = fiveCode == "J00" && weekCode == "J00" ? "J00" : $"5H {fiveCode} / 1W {weekCode}";
            if (five.PercentLeft == null && week.PercentLeft == null) return (null, code);

            var complete = five.PercentLeft != null && week.PercentLeft != null;
            var status = complete ? UsageStatusRules.Status(five.PercentLeft!.Value, week.PercentLeft) :
                five.PercentLeft <= 15 || week.PercentLeft <= 15 ? UsageStatus.Critical : UsageStatus.Unknown;
            return (new UsageSnapshot
            {
                Provider = UsageProvider.Antigravity, Source = OfficialAntigravityService.SourceName,
                Percent = five.PercentLeft, Used = 100 - five.PercentLeft, Unit = "%", MetricTitle = "5 hour left",
                UpdatedAt = now, ResetAt = five.ResetAt, Weekly = week, Status = status,
                Message = complete ? "Gemini Models limits reported by the Antigravity CLI." :
                    "The Antigravity CLI reported only one usable Gemini limit. The other remains unknown."
            }, code);
        }
        catch (JsonException) { return (null, "J01"); }
        catch (ArgumentException) { return (null, "J01"); } // Invalid UTF-16 input.
        catch (InvalidOperationException) { return (null, "J01"); } // Invalid escaped Unicode.
    }

    // Check decoded names, including escaped aliases, before TryGetProperty
    // can silently choose the last value in an ambiguous object.
    private static bool UniqueProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in value.EnumerateObject())
                if (!names.Add(property.Name.Trim()) || !UniqueProperties(property.Value)) return false;
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                if (!UniqueProperties(item)) return false;
        }
        else if (value.ValueKind == JsonValueKind.String)
        {
            // JsonDocument defers validation of escaped surrogate pairs.
            _ = value.GetString();
        }
        return true;
    }

    private static JsonElement Unique(JsonElement array, string key, string expected, out bool ambiguous)
    {
        ambiguous = true;
        JsonElement found = default;
        foreach (var item in array.EnumerateArray())
        {
            var value = JsonValue.String(item, key);
            if (string.IsNullOrWhiteSpace(value)) return default;
            if (!value.Trim().Equals(expected, StringComparison.OrdinalIgnoreCase)) continue;
            if (value != expected || found.ValueKind != JsonValueKind.Undefined) return default;
            found = item;
        }
        ambiguous = false;
        return found;
    }

    private static bool Enabled(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return false;
        foreach (var property in item.EnumerateObject())
        {
            var name = property.Name.Trim();
            if (name.Equals("disabled", StringComparison.OrdinalIgnoreCase) &&
                (property.Name != "disabled" || property.Value.ValueKind != JsonValueKind.False)) return false;
            if (name.Equals("enabled", StringComparison.OrdinalIgnoreCase) &&
                (property.Name != "enabled" || property.Value.ValueKind != JsonValueKind.True)) return false;
        }
        return true;
    }

    private static (UsageWindow Value, string Code) Window(JsonElement buckets, string id,
        string expected, DateTimeOffset now, TimeSpan duration)
    {
        var bucket = Unique(buckets, "id", id, out var ambiguous);
        if (ambiguous) return (new(null, null), "J13");
        if (bucket.ValueKind == JsonValueKind.Undefined) return (new(null, null), "J12");
        if (!Enabled(bucket)) return (new(null, null), "J14");
        // Do not confuse a count or a conflicting alternate spelling with a
        // verified fraction, duration or absolute reset in the CLI schema.
        foreach (var field in bucket.EnumerateObject())
        {
            var name = field.Name;
            switch (name.Trim().Replace("_", "").Replace("-", "").ToLowerInvariant())
            {
                case "remainingamount" or "remainingcount":
                    return (new(null, null), "J16");
                case "remainingfraction" when name != "remaining_fraction":
                case "resettime" when name != "reset_time":
                case "window" when name != "window" || JsonValue.String(bucket, "window") != expected:
                    return (new(null, null), "J15");
            }
        }
        var fraction = JsonValue.Property(bucket, "remaining_fraction");
        if (fraction.ValueKind == JsonValueKind.Undefined) return (new(null, null), "J17");
        if (fraction.ValueKind != JsonValueKind.Number || !fraction.TryGetDecimal(out var remaining) ||
            remaining is < 0 or > 1) return (new(null, null), "J18");

        var left = remaining == 1m ? 100d : (double)(remaining * 100);
        // TryGetDecimal can underflow or round a long significand to an
        // endpoint. Only an exact zero or one may produce 0% or 100%.
        if (left is 0 or 100)
        {
            var digits = fraction.GetRawText().AsSpan();
            int exponent = digits.IndexOfAny('e', 'E');
            if (exponent >= 0) digits = digits[..exponent];
            int ones = 0;
            foreach (var digit in digits)
            {
                if (digit is >= '2' and <= '9') return (new(null, null), "J18");
                if (digit == '1') ones++;
            }
            if (ones != (left == 0 ? 0 : 1)) return (new(null, null), "J18");
        }

        // A missing countdown is distinct from an invalid or expired timestamp.
        // Never infer a timezone or substitute reset_in or a relative duration.
        var reset = JsonValue.Property(bucket, "reset_time");
        if (reset.ValueKind == JsonValueKind.Undefined)
            return (new(left, null), JsonValue.Property(bucket, "reset_in").ValueKind == JsonValueKind.Undefined
                ? "J19" : "J20");
        if (AntigravityReset.Absolute(reset) is not { } at)
        {
            bool zoneMissing = reset.ValueKind == JsonValueKind.String &&
                reset.GetString()!.Contains('T') && reset.TryGetDateTime(out var local) &&
                local.Kind == DateTimeKind.Unspecified;
            return (new(null, null), zoneMissing ? "J21" : "J22");
        }
        if (at <= now) return (new(null, null), "J23");
        if (at - now > duration + ClockSkew) return (new(null, null), "J24");
        return (new(left, at), "J00");
    }
}
