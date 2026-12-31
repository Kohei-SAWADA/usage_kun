using System.Globalization;

namespace UsageKun.Core;

public interface IUsageService
{
    Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now);
}

public interface ILocalLogUsageService : IUsageService
{
    string ClaudePlanOverride { get; set; }
    Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now, bool codexEnabled, bool claudeEnabled);
}

public enum TrayOrigin { Unspecified, LocalLogs, UsageScreen, OfficialCli }

/// One provider line for the tray tooltip/icon; mirrors MenuBarEntry on macOS.
public sealed record TrayEntry(string Mark, double? PercentLeft, UsageStatus Status, bool IsLocal = false)
{
    public TrayOrigin Origin { get; internal init; }
    public string PercentDisplay => Origin == TrayOrigin.OfficialCli ? Format.CliPercent(PercentLeft) : Format.Percent(PercentLeft, IsLocal);
}

public sealed class MockUsageService : IUsageService
{
    public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now)
    {
        IReadOnlyList<UsageSnapshot> snapshots =
        [
            new UsageSnapshot
            {
                Provider = UsageProvider.Claude,
                Status = UsageStatus.Warning,
                Used = 73,
                Limit = 100,
                Percent = 73,
                ResetAt = now.AddHours(3),
                UpdatedAt = now,
                Message = "Session limit is getting close.",
                Source = "mock"
            },
            new UsageSnapshot
            {
                Provider = UsageProvider.Codex,
                Status = UsageStatus.Ok,
                Used = 41,
                Limit = 100,
                Percent = 41,
                ResetAt = now.AddHours(7),
                UpdatedAt = now,
                Message = "Enough room for a larger task.",
                Source = "mock"
            }
        ];

        return Task.FromResult(snapshots);
    }
}

/// Selects only enabled providers and enabled sync sources. Failed authenticated reads
/// leave current quota unknown; historical local activity is not account proof. For Claude,
/// the last official reading can stand in for a while, marked as an estimate.
public sealed class CompositeUsageService : IUsageService
{
    private readonly AppConfigStore _configStore;
    private readonly ILocalLogUsageService _localLogService;
    private readonly IOfficialUsageService _officialService;
    private readonly IAntigravityUsageService _antigravityService;
    private OfficialUsageResult? _lastClaude; // Last successful official read, in memory only.

    public CompositeUsageService(AppConfigStore configStore, ILocalLogUsageService? localLogService = null,
        IOfficialUsageService? officialService = null, IAntigravityUsageService? antigravityService = null)
    {
        _configStore = configStore;
        _localLogService = localLogService ?? new LocalLogUsageService();
        _officialService = officialService ?? new CLIOAuthUsageService();
        _antigravityService = antigravityService ?? new OfficialAntigravityService(configStore, configStore);
    }

    public async Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now)
    {
        var config = _configStore.Load();
        if (!config.SyncApproved || !config.ClaudeProviderEnabled || !config.ClaudeOfficialUsageEnabled)
            _lastClaude = null;
        // Guard every entry path before local logs, credential discovery, or HTTP.
        if (!config.SyncApproved) return ApprovalRequiredSnapshots(config, now);
        _localLogService.ClaudePlanOverride = config.ClaudePlanOverride;
        // Historical logs cannot establish the signed-in account's quota.
        // Skip both the scan and the SQLite query when their results cannot be used.
        var localCodex = config.LocalLogEnabled && config.CodexProviderEnabled && !config.CodexOfficialUsageEnabled;
        var localClaude = config.LocalLogEnabled && config.ClaudeProviderEnabled && !config.ClaudeOfficialUsageEnabled;
        var local = localCodex || localClaude
            ? _localLogService.SnapshotsAsync(now, localCodex, localClaude)
            : null;
        var tasks = new List<Task<UsageSnapshot>>();
        foreach (var provider in UsageProviderInfo.DisplayOrder)
        {
            if (!config.IsProviderEnabled(provider)) continue;
            tasks.Add(ReadProviderAsync(provider));
        }
        return await Task.WhenAll(tasks);

        async Task<UsageSnapshot> ReadProviderAsync(UsageProvider provider)
        {
            if (provider == UsageProvider.Antigravity)
                return config.AntigravityUsageEnabled ? await _antigravityService.SnapshotAsync(now) :
                    OfficialAntigravityService.Disabled(now);
            var officialEnabled = provider == UsageProvider.Claude ? config.ClaudeOfficialUsageEnabled : config.CodexOfficialUsageEnabled;
            if (officialEnabled)
            {
                var result = await _officialService.SnapshotAsync(provider, now);
                if (result.Snapshot is { } official && official.Provider == provider)
                {
                    if (provider == UsageProvider.Claude) _lastClaude = result;
                    return official;
                }
                var reason = result.FailureReason ?? "The usage provider returned an unexpected result.";
                if (provider == UsageProvider.Claude && LastClaudeReading(result.SignIn, now) is { } last)
                    return last with
                    {
                        LocalLabel = "Estimate",
                        Message = "Official sync unavailable: " + reason + " Estimated from the official reading at " +
                            last.UpdatedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + "."
                    };
                return new UsageSnapshot
                {
                    Provider = provider, Status = config.LocalLogEnabled ? UsageStatus.Unknown : UsageStatus.Error, UpdatedAt = now,
                    Source = provider == UsageProvider.Claude ? "Claude official usage API" : "Codex official usage API",
                    Unit = "%", MetricTitle = "Usage left",
                    Message = "Official sync unavailable: " + reason + " Current quota is unknown."
                };
            }
            var estimate = local == null ? null : (await local).FirstOrDefault(snapshot => snapshot.Provider == provider);
            return estimate ?? new UsageSnapshot
            {
                Provider = provider, Status = UsageStatus.Unknown, UpdatedAt = now,
                Source = "disabled", MetricTitle = "Status", SecondaryTitle = "Sync",
                Message = "Enable local logs or official CLI sync in Settings."
            };
        }
    }

    /// The reading must come from the sign-in that failed now, and the meter's own freshness and
    /// reset rules must still accept it. Local logs are not read to update it.
    private UsageSnapshot? LastClaudeReading(string? signIn, DateTimeOffset now) =>
        signIn != null && _lastClaude is { Snapshot: { Percent: not null } reading } last && last.SignIn == signIn &&
        UsageStore.ValidateForDisplay(reading, now) == reading ? reading : null;

    internal static IReadOnlyList<UsageSnapshot> ApprovalRequiredSnapshots(AppConfig config, DateTimeOffset now) =>
        UsageProviderInfo.DisplayOrder
            .Where(config.IsProviderEnabled).Select(provider => new UsageSnapshot
            {
                Provider = provider, Status = UsageStatus.Unknown, UpdatedAt = now,
                Source = "not started", Unit = "%", MetricTitle = "Usage left",
                SecondaryTitle = "Sync", SecondaryValue = "Not started",
                Message = "Sync has not started. Review sources in Settings, then choose Start sync. " +
                    "No CLI logs or sign-in credentials are read before you start."
            }).ToArray();
}

/// Display state the UI subscribes to; mirrors UsageStore on macOS.
/// Refresh must be driven from a single thread (the WPF dispatcher).
public sealed class UsageStore
{
    private const string RefreshFailureMessage = "Usage refresh failed. Check the sync sources in Settings, then refresh.";
    private readonly IUsageService _service;
    private readonly AppConfigStore _configStore;
    private int _configRevision;
    private bool _refreshPending;

    public IReadOnlyList<UsageSnapshot> Snapshots { get; private set; } = [];
    public bool IsRefreshing { get; private set; }
    public AppConfig Config { get; private set; }
    public string? LastErrorMessage { get; private set; }

    /// Raised after snapshots, refresh state, or config change.
    public event EventHandler? Changed;

    public UsageStore(IUsageService service, AppConfigStore? configStore = null)
    {
        _service = service;
        _configStore = configStore ?? new AppConfigStore();
        Config = _configStore.Load();
        if (!Config.SyncApproved)
            Snapshots = CompositeUsageService.ApprovalRequiredSnapshots(Config, DateTimeOffset.Now);
    }

    public IReadOnlyList<TrayEntry> TrayEntries => TrayEntriesFor(Snapshots);

    public static IReadOnlyList<TrayEntry> TrayEntriesFor(IReadOnlyList<UsageSnapshot> snapshots)
    {
        var entries = new List<TrayEntry>();

        foreach (var provider in UsageProviderInfo.DisplayOrder)
        {
            if (snapshots.FirstOrDefault(snapshot => snapshot.Provider == provider) is not { } snapshot)
            {
                continue;
            }

            double? effectivePercent = snapshot.Status is UsageStatus.Unknown or UsageStatus.Error ||
                (provider == UsageProvider.Antigravity && snapshot.Weekly == null) ||
                (snapshot.Weekly != null && (snapshot.Weekly.PercentLeft is not { } weekly || !Format.IsValidPercent(weekly)))
                ? null
                : snapshot.Percent is { } primary && Format.IsValidPercent(primary)
                ? Math.Min(primary, snapshot.Weekly?.PercentLeft ?? 100)
                : null;

            // A local reading may come from a visible card or a log. Never
            // forward free-form source details or labels to the tray.
            var origin = (provider, snapshot.LocalLabel) switch
            {
                (UsageProvider.Antigravity, null) when snapshot.IsOfficialCli => TrayOrigin.OfficialCli,
                (UsageProvider.Antigravity, "Usage screen") => TrayOrigin.UsageScreen,
                (UsageProvider.Codex or UsageProvider.Claude, "Local log" or "Local estimate") => TrayOrigin.LocalLogs,
                _ => TrayOrigin.Unspecified
            };
            entries.Add(new TrayEntry(provider.Mark(), effectivePercent, snapshot.Status, snapshot.LocalLabel != null)
            {
                Origin = origin
            });
        }

        return entries;
    }

    public double? MostConstrainedPercent
    {
        get
        {
            var entries = TrayEntries;
            if (entries.Any(entry => entry.PercentLeft == null)) return null;
            double? minimum = null;
            foreach (var entry in entries)
            {
                if (entry.PercentLeft is { } percent && (minimum == null || percent < minimum))
                {
                    minimum = percent;
                }
            }

            return minimum;
        }
    }

    public UsageStatus OverallStatus => UsageStatusInfo.MostSevere(Snapshots.Select(snapshot => snapshot.Status));

    public DateTimeOffset? UpdatedAt
    {
        get
        {
            if (!Config.SyncApproved) return null;
            DateTimeOffset? latest = null;
            foreach (var snapshot in Snapshots)
            {
                if (latest == null || snapshot.UpdatedAt > latest)
                {
                    latest = snapshot.UpdatedAt;
                }
            }

            return latest;
        }
    }

    // Startup and the WPF timer must never queue a second refresh during a slow request.
    public Task RefreshIfIdleAsync() => Config.SyncApproved && !IsRefreshing
        ? RefreshAsync() : Task.CompletedTask;

    public async Task RefreshAsync()
    {
        if (!HasSyncApproval()) return;
        if (IsRefreshing)
        {
            _refreshPending = true;
            return;
        }

        IsRefreshing = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            do
            {
                _refreshPending = false;
                if (!HasSyncApproval()) break;
                var revision = _configRevision;
                try
                {
                    // Log parsing is file-heavy; keep it off the UI thread.
                    var result = await Task.Run(() => _service.SnapshotsAsync(DateTimeOffset.Now));
                    // Approval may have been removed while a provider was responding.
                    if (revision == _configRevision && HasSyncApproval())
                    {
                        var now = DateTimeOffset.Now;
                        Snapshots = result.Where(snapshot => Config.IsProviderEnabled(snapshot.Provider))
                            .Select(snapshot => ValidateForDisplay(snapshot, now)).ToArray();
                        if (LastErrorMessage == RefreshFailureMessage) LastErrorMessage = null;
                    }
                }
                catch
                {
                    // Provider failures must never crash the app or expose diagnostics.
                    if (revision == _configRevision && HasSyncApproval())
                    {
                        LastErrorMessage = RefreshFailureMessage;
                        // A retained old value must not look like a successful current reading.
                        Snapshots = UsageProviderInfo.DisplayOrder
                            .Where(Config.IsProviderEnabled)
                            .Select(provider => UnknownAfterFailure(provider, DateTimeOffset.Now)).ToArray();
                    }
                }
            } while (_refreshPending);
        }
        finally
        {
            IsRefreshing = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool HasSyncApproval()
    {
        // Re-read the persisted approval so damaged or removed settings cannot
        // retain an in-memory authorization for a timer or direct service caller.
        if (Config.SyncApproved && _configStore.Load().SyncApproved) return true;
        _configRevision++;
        Config = Config.Clone();
        Config.SyncApproved = false;
        Snapshots = CompositeUsageService.ApprovalRequiredSnapshots(Config, DateTimeOffset.Now);
        Changed?.Invoke(this, EventArgs.Empty);
        return false;
    }

    // A 60-minute poll interval can outlast both a reset and our 30-minute
    // freshness limit. Expire affected readings without starting another poll.
    public void ExpireReadings(DateTimeOffset now)
    {
        if (!Config.SyncApproved) return;
        UsageSnapshot[]? updated = null;
        for (var i = 0; i < Snapshots.Count; i++)
        {
            var reading = Snapshots[i];
            if (reading.Percent == null && reading.Weekly?.PercentLeft == null) continue;
            var current = ValidateForDisplay(reading, now);
            if (current == reading) continue;
            updated ??= Snapshots.ToArray();
            updated[i] = current;
        }
        if (updated == null) return;
        Snapshots = updated;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static UsageSnapshot ValidateForDisplay(UsageSnapshot snapshot, DateTimeOffset now)
    {
        // A local activity summary can describe older events without claiming
        // any current quota. Keep its provider-specific guidance intact.
        if (snapshot.Status is UsageStatus.Unknown or UsageStatus.Error &&
            snapshot.Percent == null && snapshot.ResetAt == null &&
            snapshot.Weekly?.PercentLeft == null && snapshot.Weekly?.ResetAt == null)
            return snapshot;
        var stale = now - snapshot.UpdatedAt >= LocalLogUsageService.LocalQuotaMaximumAge ||
            snapshot.UpdatedAt - now > LocalLogUsageService.LocalClockSkewTolerance;
        var primary = snapshot.Percent is { } percent && Format.IsValidPercent(percent) && !stale &&
            (snapshot.ResetAt == null || snapshot.ResetAt > now) ? snapshot.Percent : null;
        var weekly = snapshot.Weekly;
        if (weekly != null && (stale || weekly.PercentLeft is not { } left || !Format.IsValidPercent(left) ||
            weekly.ResetAt <= now))
            weekly = weekly with { PercentLeft = null, ResetAt = null };
        if (primary == snapshot.Percent && weekly == snapshot.Weekly && !stale) return snapshot;
        return snapshot with
        {
            Percent = primary, Used = snapshot.IsOfficialCli ? 100 - primary : snapshot.Unit == "%" ? primary : snapshot.Used,
            ResetAt = primary == null ? null : snapshot.ResetAt, Weekly = weekly,
            Status = snapshot.IsOfficialCli && (primary <= 15 || weekly?.PercentLeft <= 15)
                ? UsageStatus.Critical : UsageStatus.Unknown,
            SecondaryValue = primary == null ? "unknown" : snapshot.SecondaryValue,
            Message = "Some quota is stale, expired, or invalid. Refresh for a current reading."
        };
    }

    private UsageSnapshot UnknownAfterFailure(UsageProvider provider, DateTimeOffset now)
    {
        var previous = Snapshots.FirstOrDefault(snapshot => snapshot.Provider == provider);
        return new UsageSnapshot
        {
            Provider = provider, Status = UsageStatus.Error, UpdatedAt = previous?.UpdatedAt ?? now,
            Source = previous?.Source ?? "unavailable", Unit = "%", MetricTitle = "Usage left",
            PrimaryWindowMinutes = previous?.PrimaryWindowMinutes,
            Weekly = previous?.Weekly != null || provider == UsageProvider.Antigravity ? new UsageWindow(null, null) : null,
            Message = RefreshFailureMessage
        };
    }

    /// Windows only: persists the floating-widget position after a drag.
    /// A normal drag neither refreshes nor raises Changed. Revoked approval
    /// updates the paused display without kicking off a log rescan.
    public void SaveWidgetPosition(double x, double y)
    {
        var config = Config.Clone();
        config.SyncApproved = config.SyncApproved && _configStore.Load().SyncApproved;
        var approvalRevoked = Config.SyncApproved && !config.SyncApproved;
        config.WidgetPositionX = x;
        config.WidgetPositionY = y;
        Config = config;

        try
        {
            _configStore.Save(config);
        }
        catch
        {
            // Position persistence is best-effort.
        }
        if (approvalRevoked)
        {
            _configRevision++;
            Snapshots = CompositeUsageService.ApprovalRequiredSnapshots(config, DateTimeOffset.Now);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void UpdateConfig(AppConfig newConfig) => SaveConfig(newConfig, approveSync: false);

    /// Only the explicit Start sync button calls this. A failed save grants no approval.
    public bool StartSync(AppConfig newConfig) => SaveConfig(newConfig, approveSync: true);

    private bool SaveConfig(AppConfig newConfig, bool approveSync)
    {
        var config = newConfig.Clone();
        // Ordinary settings changes can preserve or revoke approval, never grant it.
        config.SyncApproved = approveSync || (Config.SyncApproved && config.SyncApproved && _configStore.Load().SyncApproved);

        try
        {
            if (approveSync) _configStore.SaveWithSyncApproval(config);
            else _configStore.Save(config);
            LastErrorMessage = null;
        }
        catch
        {
            _configStore.SuspendSyncApproval();
            config.SyncApproved = false;
            Config = config;
            _configRevision++;
            Snapshots = CompositeUsageService.ApprovalRequiredSnapshots(config, DateTimeOffset.Now);
            LastErrorMessage = "Failed to save settings.";
            Changed?.Invoke(this, EventArgs.Empty);
            return false;
        }

        // A display change should neither restart a scan nor discard a pending reading.
        var needsRefresh = approveSync || config.SyncApproved != Config.SyncApproved
            || config.LocalLogEnabled != Config.LocalLogEnabled
            || config.CodexOfficialUsageEnabled != Config.CodexOfficialUsageEnabled
            || config.ClaudeOfficialUsageEnabled != Config.ClaudeOfficialUsageEnabled
            || config.AntigravityUsageEnabled != Config.AntigravityUsageEnabled
            || config.ClaudePlanOverride != Config.ClaudePlanOverride
            || UsageProviderInfo.DisplayOrder.Any(p => config.IsProviderEnabled(p) != Config.IsProviderEnabled(p));
        if (needsRefresh) _configRevision++;
        Config = config;
        Snapshots = config.SyncApproved
            ? Snapshots.Where(snapshot => config.IsProviderEnabled(snapshot.Provider))
                .Select(snapshot => snapshot.IsOfficialCli && !config.AntigravityUsageEnabled
                    ? OfficialAntigravityService.Disabled(DateTimeOffset.Now) : snapshot).ToArray()
            : CompositeUsageService.ApprovalRequiredSnapshots(config, DateTimeOffset.Now);
        Changed?.Invoke(this, EventArgs.Empty);
        if (config.SyncApproved && needsRefresh) _ = RefreshAsync();
        return true;
    }
}
