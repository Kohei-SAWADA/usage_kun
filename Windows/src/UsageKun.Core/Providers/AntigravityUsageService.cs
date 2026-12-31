using System.Text;
using System.Text.Json;

namespace UsageKun.Core;

public interface IAntigravityUsageService
{
    Task<UsageSnapshot> SnapshotAsync(DateTimeOffset now);
}

/// Reads the Windows Desktop or IDE quota. The ephemeral
/// CSRF credential never leaves loopback and is neither persisted nor logged.
public sealed class AntigravityUsageService : IAntigravityUsageService
{
    private readonly IDesktopUsageReader? _card;
    private readonly CardClock _clock = new();

    public AntigravityUsageService(IDesktopUsageReader? card = null) => _card = card;

    public async Task<UsageSnapshot> SnapshotAsync(DateTimeOffset now)
    {
        var discovery = await AntigravityConnection.DiscoverAsync();
        var reading = await ReadAsync(now, discovery.Connections, connection => connection.CreateHandler(), discovery.Stage);
        // Preserve direct readings, including partial responses. Local card
        // discovery can find the separate Settings HWND even if the server
        // parent has no main window. Never combine two sources.
        if (_card == null || KnownWindows(reading) > 0) { _clock.Clear(); return reading; }
        var card = _clock.Apply(await AntigravityCardProbe.ReadAsync(_card, now));
        if (card.Reading is { } onScreen) return onScreen;
        if (card.Code == "D01") return reading;
        var reason = reading.Message?.Split(' ')[0];
        return Unavailable(now, $"{reason} / {card.Code} {card.Hint}");
    }

    internal static string DiscoveryMessage(DiscoveryStage stage) => (stage switch
    {
        DiscoveryStage.NoListener => "AG03 No verified local listener.",
        DiscoveryStage.NoLaunchAccess => "AG04 Local authentication unavailable.",
        DiscoveryStage.Busy => "AG05 Detection busy or timed out.",
        DiscoveryStage.WmiFailure => "AG06 Windows process query failed.",
        DiscoveryStage.Unverified => "AG02 Server identity not verified.",
        _ => "AG01 No supported Antigravity server found."
    }) + " Open Antigravity Settings > Usage or IDE View Usage, then refresh.";

    internal static async Task<UsageSnapshot> ReadAsync(DateTimeOffset now,
        IReadOnlyList<AntigravityConnection> connections, Func<AntigravityConnection, HttpMessageHandler> handler,
        DiscoveryStage stage = DiscoveryStage.Missing)
    {
        if (connections.Count == 0) return Unavailable(now, DiscoveryMessage(stage));

        bool denied = false, answered = false;
        UsageSnapshot? partial = null;
        using var overallTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var connection in connections.Take(8))
        {
            if (overallTimeout.IsCancellationRequested) break;
            try
            {
                // Keep connections isolated across IDE restarts and port reuse.
                using var client = new HttpClient(handler(connection)) { Timeout = TimeSpan.FromSeconds(8) };
                // Probe only HTTP. Never relax TLS validation for a local TLS socket.
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    $"http://{connection.Authority}/exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary");
                request.Content = new StringContent("{\"request\":{},\"forceRefresh\":true}", Encoding.UTF8, "application/json");
                request.Headers.Add("Connect-Protocol-Version", "1");
                connection.Authorize(request);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(overallTimeout.Token);
                // The IDE may have to fetch fresh data before it can reply.
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                    denied = true;
                if (response.StatusCode != System.Net.HttpStatusCode.OK) continue;
                answered = true;
                var reading = ParseSummary(await JsonValue.ReadBoundedAsync(response.Content, timeout.Token), now, currentOnly: true);
                if (reading == null || KnownWindows(reading) == 0) continue;
                if (reading.Percent != null && reading.Weekly?.PercentLeft != null) return reading;
                if (partial == null || KnownWindows(reading) > KnownWindows(partial)) partial = reading;
            }
            catch
            {
                // Do not expose a body, CSRF token, or network diagnostic.
            }
        }
        if (partial != null) return partial;
        var issue = answered ? "AG09 No current Gemini limits in response." :
            denied ? "AG08 Local request refused." : "AG07 Local quota service did not respond.";
        return Unavailable(now, issue + " Check Settings > Usage or IDE View Usage, then refresh.");
    }

    public static UsageSnapshot? ParseSummary(string json, DateTimeOffset now) =>
        ParseSummary(json, now, currentOnly: false);

    private static UsageSnapshot? ParseSummary(string json, DateTimeOffset now, bool currentOnly)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var groups = JsonValue.Property(JsonValue.Property(document.RootElement, "response"), "groups");
            if (groups.ValueKind != JsonValueKind.Array) return null;
            var gemini = groups.EnumerateArray().Where(group => JsonValue.String(group, "displayName") == "Gemini Models").ToList();
            if (gemini.Count != 1) return null;
            var buckets = JsonValue.Property(gemini[0], "buckets");
            var primary = Window(buckets, "gemini-5h", "5h");
            var weekly = Window(buckets, "gemini-weekly", "weekly");
            // A lingering IDE can return both fractions after one window expired.
            // Exclude it before ranking responses, while preserving raw parser results.
            if (currentOnly)
            {
                if (primary.ResetAt <= now) primary = new(null, null);
                if (weekly.ResetAt <= now) weekly = new(null, null);
            }
            var complete = primary.PercentLeft != null && weekly.PercentLeft != null;
            var status = complete ? UsageStatusRules.Status(primary.PercentLeft!.Value, weekly.PercentLeft) :
                primary.PercentLeft <= 15 || weekly.PercentLeft <= 15 ? UsageStatus.Critical : UsageStatus.Unknown;
            return new UsageSnapshot
            {
                Provider = UsageProvider.Antigravity, Status = status,
                Used = primary.PercentLeft, Percent = primary.PercentLeft,
                ResetAt = primary.ResetAt, UpdatedAt = now, Weekly = weekly,
                Source = "Antigravity View Usage", Unit = "%", MetricTitle = "5 hour left",
                Message = complete ? "Same limits as Gemini Models in Antigravity's View Usage." :
                    "Some Antigravity limits are unavailable. Check Settings > Usage or IDE View Usage, then refresh. Missing values remain unknown."
            };
        }
        catch (JsonException) { return null; }
    }

    private static UsageWindow Window(JsonElement buckets, string id, string window)
    {
        if (buckets.ValueKind != JsonValueKind.Array) return new(null, null);
        var matches = buckets.EnumerateArray().Where(bucket => JsonValue.String(bucket, "bucketId") == id).ToList();
        if (matches.Count != 1) return new(null, null);
        var bucket = matches[0];
        var windowValue = JsonValue.Property(bucket, "window");
        if (windowValue.ValueKind != JsonValueKind.Undefined && JsonValue.String(bucket, "window") != window) return new(null, null);
        var disabled = JsonValue.Property(bucket, "disabled");
        if (disabled.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.False)) return new(null, null);
        var fraction = JsonValue.Property(bucket, "remainingFraction");
        double? percent = null;
        if (JsonValue.Property(bucket, "remainingAmount").ValueKind == JsonValueKind.Undefined &&
            fraction.ValueKind == JsonValueKind.Number && fraction.TryGetDouble(out var number) &&
            double.IsFinite(number) && number is >= 0 and <= 1)
            percent = number * 100;
        // A passed reset time never implies replenished Gemini quota.
        var reset = JsonValue.Property(bucket, "resetTime");
        if (reset.ValueKind == JsonValueKind.Undefined) return new(percent, null);
        return AntigravityReset.Absolute(reset) is { } at ? new(percent, at) : new(null, null);
    }

    private static int KnownWindows(UsageSnapshot snapshot) =>
        (snapshot.Percent == null ? 0 : 1) + (snapshot.Weekly?.PercentLeft == null ? 0 : 1);

    internal static UsageSnapshot Unavailable(DateTimeOffset now, string message) => new()
    {
        Provider = UsageProvider.Antigravity, Status = UsageStatus.Unknown,
        UpdatedAt = now, Message = message, Source = "Antigravity View Usage",
        Unit = "%", MetricTitle = "5 hour left", Weekly = new UsageWindow(null, null)
    };
}
