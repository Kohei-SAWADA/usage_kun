namespace UsageKun.Core;

// One approved CLI report per refresh. There is no fallback to a previous
// reading, a screen estimate, another account or private Desktop metadata.
public sealed class OfficialAntigravityService : IAntigravityUsageService, IDisposable
{
    internal const string SourceName = "Antigravity CLI usage";
    private readonly Func<DateTimeOffset>? _clock;
    private readonly Func<bool> _approved;
    private readonly Func<Func<bool>, CancellationToken, Task<CliResult>> _read;
    private readonly CancellationTokenSource _closed = new();
    private int _reading;

    public OfficialAntigravityService(AppConfigStore profile, AppConfigStore active)
        : this(() => Eligible(profile.Load()) && (ReferenceEquals(profile, active) || Eligible(active.Load())),
            OfficialQuotaClient.ReadAsync, () => DateTimeOffset.UtcNow) { }

    internal OfficialAntigravityService(Func<bool> approved, Func<Func<bool>, CancellationToken, Task<CliResult>> read,
        Func<DateTimeOffset>? clock = null)
    {
        _clock = clock;
        _approved = approved;
        _read = read;
    }

    internal static bool Eligible(AppConfig c) =>
        c.SyncApproved && c.AntigravityProviderEnabled && c.AntigravityUsageEnabled;

    internal static UsageSnapshot Disabled(DateTimeOffset now) => new()
    {
        Provider = UsageProvider.Antigravity, Status = UsageStatus.Unknown, UpdatedAt = now,
        Source = "disabled", Weekly = new(null, null), Unit = "%", MetricTitle = "5 hour left",
        Message = "Antigravity CLI sync is disabled in Settings."
    };

    public async Task<UsageSnapshot> SnapshotAsync(DateTimeOffset now)
    {
        UsageSnapshot Failed(CliFailure why) => new()
        {
            Provider = UsageProvider.Antigravity, UpdatedAt = now, Status = UsageStatus.Unknown,
            Percent = null, Weekly = new(null, null), Source = SourceName,
            Unit = "%", MetricTitle = "5 hour left", Message = why switch
            {
                CliFailure.Approval => "Q01 Sync is unavailable or disabled.",
                CliFailure.NotInstalled => "Q02 No eligible installation at the standard location.",
                CliFailure.Untrusted => "Q03 CLI identity could not be verified.",
                CliFailure.Version => "Q04 CLI changed. Only verified Windows x64 release 1.6.7 is supported.",
                CliFailure.Session => "Q05 CLI session not confirmed. No sign-in requested.",
                CliFailure.Timeout => "Q06 CLI check cancelled, timed out or busy.",
                CliFailure.Output => "Q07 No verified Gemini quota in the CLI report.",
                _ => "Q08 CLI check unavailable."
            }
        };

        if (Interlocked.Exchange(ref _reading, 1) != 0) return Failed(CliFailure.Timeout);
        try
        {
            if (_closed.IsCancellationRequested || !_approved()) return Failed(CliFailure.Approval);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            stop.CancelAfter(TimeSpan.FromSeconds(45));
            var result = await _read(_approved, stop.Token).WaitAsync(stop.Token).ConfigureAwait(false);
            // Record receipt time. A fresh request cannot extend a reset.
            now = _clock?.Invoke() ?? now;
            stop.Token.ThrowIfCancellationRequested();
            if (!_approved()) return Failed(CliFailure.Approval);
            if (result.Failure != CliFailure.None) return Failed(result.Failure);
            var (reading, code) = AntigravityCliQuota.Inspect(result.Json ?? "", now);
            if (reading == null)
                return Failed(CliFailure.Output) with { Message = $"Q07 {code} · No current Gemini quota confirmed." };
            if (reading.Percent == null || reading.Weekly?.PercentLeft == null)
                return reading with { Message = $"{code} · One Gemini limit is unavailable." };
            return reading;
        }
        catch (OperationCanceledException) { return Failed(CliFailure.Timeout); }
        catch { return Failed(CliFailure.Failed); }
        finally { Volatile.Write(ref _reading, 0); }
    }

    public void Dispose() => _closed.Cancel();
}
