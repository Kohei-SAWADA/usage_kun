using System.IO;
using UsageKun.Core;

namespace UsageKun.App;

/// The optional --preview session has no production providers, startup entry
/// or saved approval. The WPF check uses the same sample readings.
internal sealed class PreviewSession : IUsageService, IDisposable
{
    internal const string Title = "usage_kun TEST DATA";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("usage-kun-preview-");
    private int _step;

    internal UsageStore Store { get; }

    public PreviewSession()
    {
        var settings = new AppConfigStore(Path.Combine(_folder.FullName, "preview.json"));
        settings.SaveWithSyncApproval(new AppConfig
        {
            LaunchAtLoginEnabled = false,
            AntigravityProviderEnabled = true,
            WidgetPositionX = System.Windows.SystemParameters.WorkArea.Left + 24,
            WidgetPositionY = System.Windows.SystemParameters.WorkArea.Top + 24
        });
        Store = new UsageStore(this, settings);
    }

    public Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now)
    {
        var step = _step++ % 3;
        UsageSnapshot Sample(UsageProvider provider, int? minutes, double percent, double? weekly) => new()
        {
            Provider = provider,
            PrimaryWindowMinutes = minutes,
            Percent = percent, Used = percent, Unit = "%",
            Status = provider == UsageProvider.Antigravity && weekly == null
                ? UsageStatus.Unknown : UsageStatusRules.Status(percent, weekly),
            LocalLabel = provider == UsageProvider.Codex && step == 1 ? "Local log" : null,
            UpdatedAt = now,
            ResetAt = minutes == 10080 ? now.AddDays(5) : now.AddHours(4),
            Weekly = weekly != null || provider == UsageProvider.Antigravity
                ? new UsageWindow(weekly, weekly == null ? null : now.AddDays(3)) : null,
            Source = "TEST DATA",
            Message = "Preview uses fictional data. Refresh to see the next example."
        };
        return Task.FromResult<IReadOnlyList<UsageSnapshot>>(
        [
            Sample(UsageProvider.Codex, step switch { 0 => 10080, 1 => 300, _ => null },
                step == 1 ? 32 : 70, step == 1 ? 44.5 : null),
            Sample(UsageProvider.Claude, 300, 92, 52),
            Sample(UsageProvider.Antigravity, 300, 100, step == 2 ? null : 88)
        ]);
    }

    public void Dispose()
    {
        try { _folder.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
