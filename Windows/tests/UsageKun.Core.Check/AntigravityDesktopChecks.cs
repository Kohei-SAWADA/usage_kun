using UsageKun.Core;

// Only synthetic window identities. The checks never inspect a running Desktop app.
internal static class AntigravityDesktopChecks
{
    internal static void Run()
    {
        var main = new DesktopTarget(501, DateTime.UnixEpoch, 1001);
        var settings = main with { Window = 1002 };
        var found = AntigravityDesktop.Select(true, [main, settings]);
        Expect(found.Status == DesktopStatus.Ready && found.Windows.SequenceEqual([main, settings]),
            "one verified Desktop can expose separate main and owned Settings windows");
        found = AntigravityDesktop.Select(true, [settings]);
        Expect(found.Status == DesktopStatus.Ready && found.Windows.Single() == settings,
            "the Settings window can be the only eligible target");

        ExpectEmpty(AntigravityDesktop.Select(false, [main]), DesktopStatus.Unverified);
        ExpectEmpty(AntigravityDesktop.Select(true, []), DesktopStatus.NoWindow);
        ExpectEmpty(AntigravityDesktop.Select(true, [main with { Window = 0 }]), DesktopStatus.Unverified);
        ExpectEmpty(AntigravityDesktop.Select(true, [main with { ProcessId = 0 }]), DesktopStatus.Unverified);
        ExpectEmpty(AntigravityDesktop.Select(true, [main with { Started = default }]), DesktopStatus.Unverified);
        ExpectEmpty(AntigravityDesktop.Select(true, [main, settings with { ProcessId = 502 }]), DesktopStatus.Ambiguous);
        ExpectEmpty(AntigravityDesktop.Select(true, [main, settings with { Started = main.Started.AddTicks(1) }]),
            DesktopStatus.Ambiguous);
        var windows = Enumerable.Range(1, AntigravityDesktop.WindowLimit + 1)
            .Select(index => main with { Window = index }).ToArray();
        Expect(AntigravityDesktop.Select(true, windows[..^1]).Status == DesktopStatus.Ready, "window limit inclusive");
        ExpectEmpty(AntigravityDesktop.Select(true, windows), DesktopStatus.Ambiguous);
        ExpectEmpty(AntigravityDesktop.Find(new CancellationToken(canceled: true)), DesktopStatus.Failed);
        Expect(!AntigravityDesktop.IsCurrent(main with { Window = 0 }) &&
            !AntigravityDesktop.IsCurrent(main with { ProcessId = 0 }), "invalid target rejected before access");
        if (!OperatingSystem.IsWindows())
            ExpectEmpty(AntigravityDesktop.Find(CancellationToken.None), DesktopStatus.Missing);
    }

    private static void ExpectEmpty(DesktopSearch search, DesktopStatus status) =>
        Expect(search.Status == status && search.Windows.Count == 0, "no handles on " + status);

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Antigravity Desktop check failed: " + message);
    }
}
