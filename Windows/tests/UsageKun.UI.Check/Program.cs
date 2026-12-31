using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UsageKun.App;
using UsageKun.Core;

namespace UsageKun.UI.Check;

internal static class Program
{
    private static int _checks;

    [STAThread]
    public static int Main(string[] args)
    {
        // Deliberately use WPF Application, never the product App class: no
        // singleton, startup registration, or real providers are started.
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Startup += async (_, _) =>
        {
            var exitCode = 0;
            var temporaryRoot = Path.Combine(Path.GetTempPath(), "usage-kun-ui-check-" + Guid.NewGuid().ToString("N"));
            var windows = new List<Window>();
            try
            {
                Console.WriteLine("usage_kun WPF integration check - TEST DATA ONLY");
                Directory.CreateDirectory(temporaryRoot);
                if (args.SequenceEqual(["--check-usage-card"]))
                    await DesktopReaderChecks.RunAsync();
                else if (args.Contains("--preview"))
                    await PreviewAsync(windows);
                else
                {
                    await RunChecksAsync(temporaryRoot, windows);
                    Console.WriteLine($"PASS: {_checks} WPF checks; production config and credentials were not used.");
                }
            }
            catch (Exception error)
            {
                exitCode = 1;
                // This runner handles only synthetic values and its own temp path.
                Console.Error.WriteLine(args.Contains("--check-usage-card")
                    ? "FAIL: synthetic usage card check." : "FAIL: " + error);
            }
            finally
            {
                foreach (var window in windows.Where(window => window.IsVisible).ToArray())
                    window.Close();
                try { if (Directory.Exists(temporaryRoot)) Directory.Delete(temporaryRoot, recursive: true); }
                catch (Exception error)
                {
                    exitCode = 1;
                    Console.Error.WriteLine("FAIL: temporary fixture cleanup: " + error.Message);
                }
                application.Shutdown(exitCode);
            }
        };
        return application.Run();
    }

    // Opt-in visual check on Windows. The normal test run remains unattended.
    private static async Task PreviewAsync(List<Window> windows)
    {
        Console.WriteLine("TEST DATA ONLY. Refresh cycles Codex 1W, 5H and LIMIT. Close the meter or quit from the tray.");
        using var preview = new PreviewSession();
        var store = preview.Store;
        await store.RefreshAsync();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SettingsWindow? settings = null;
        void OpenSettings()
        {
            if (settings?.IsVisible == true) { settings.Activate(); return; }
            settings = NewSettings(store, windows, preview: true);
            settings.Show();
        }
        var widget = new WidgetWindow(store, OpenSettings, preview: true);
        MarkTestWindow(widget);
        windows.Add(widget);
        widget.Closed += (_, _) =>
        {
            // An in-flight refresh can finish after Close. Never show a closed HWND.
            store.Changed -= SyncVisibility;
            done.TrySetResult();
        };
        void ToggleWidget()
        {
            var display = store.Config.Clone();
            display.DesktopWidgetEnabled = !display.DesktopWidgetEnabled;
            store.UpdateConfig(display);
        }
        void SyncVisibility(object? sender, EventArgs e)
        {
            if (store.Config.DesktopWidgetEnabled != widget.IsVisible)
            {
                if (store.Config.DesktopWidgetEnabled) widget.Show();
                else widget.Hide();
            }
        }
        store.Changed += SyncVisibility;
        using var tray = new TrayIcon(store, ToggleWidget, () => _ = store.RefreshAsync(), OpenSettings, widget.Close,
            PreviewSession.Title);
        widget.Show();
        await done.Task;
    }

    private static async Task CheckPreviewAsync(List<Window> windows)
    {
        using var preview = new PreviewSession();
        var store = preview.Store;
        await store.RefreshAsync();
        var widget = new WidgetWindow(store, () => { }, preview: true);
        MarkTestWindow(widget);
        windows.Add(widget);
        widget.Show();
        await LayoutAsync(widget);
        Check(HasText(widget, "usage · TEST DATA") && store.Snapshots.Count == 3 &&
            store.Snapshots.All(s => s.Source == "TEST DATA") && store.Snapshots[0].PrimaryWindowLabel == "1W",
            "the packaged preview opens with a visible test label and three sample providers");
        var settings = NewSettings(store, windows, preview: true);
        await ShowAndCheckSettingsAsync(settings, "preview");
        Check(!Named<CheckBox>(settings, "LaunchAtLoginCheck").IsEnabled &&
            !Named<CheckBox>(settings, "CodexOfficialCheck").IsEnabled &&
            !Named<ComboBox>(settings, "RefreshIntervalCombo").IsEnabled,
            "preview cannot enable real services or automatic startup");
        await store.RefreshAsync();
        Check(store.Snapshots[0].PercentDisplay == "~32%" && store.Snapshots[0].WeeklyPercentDisplay == "~44.5%" &&
            Named<TextBlock>(settings, "SyncApprovalHelpText").Text.Contains("fictional data"),
            "preview settings retain the test data notice after refresh");
        await store.RefreshAsync();
        Check(store.MostConstrainedPercent == null && store.Snapshots[2].Percent == 100 &&
            store.Snapshots[2].Weekly?.PercentLeft == null, "partial Antigravity preview keeps its known reading");
        settings.Close();
        widget.Close();
    }

    private static async Task CheckVerifyIsolationAsync(string temporaryRoot, List<Window> windows)
    {
        var profile = new AppConfigStore(Path.Combine(temporaryRoot, "verify-profile.json"));
        var service = new FixtureUsageService();
        using (var empty = new VerifySession(profile))
        {
            var paused = new UsageStore(service, empty.Settings);
            await paused.RefreshAsync();
            Check(!paused.Config.SyncApproved && service.CallCount == 0 && !File.Exists(profile.ConfigPath),
                "verification without a saved profile grants no approval and creates no profile");
        }
        File.WriteAllText(profile.ConfigPath, """{"syncApproved":true,"SyncApproved":true}""");
        using (var ambiguous = new VerifySession(profile))
        {
            var paused = new UsageStore(service, ambiguous.Settings);
            await paused.RefreshAsync();
            Check(!paused.Config.SyncApproved && service.CallCount == 0,
                "verification keeps ambiguous approval paused");
        }

        const string original = """
            {"syncApproved":true,"localLogEnabled":false,"claudeOfficialUsageEnabled":false,
             "antigravityProviderEnabled":true,"launchAtLoginEnabled":true,"unrelatedFixture":123}
            """;
        File.WriteAllText(profile.ConfigPath, original);
        string temporaryConfig;
        using (var verify = new VerifySession(profile))
        {
            temporaryConfig = verify.Settings.ConfigPath;
            var store = new UsageStore(service, verify.Settings);
            await store.RefreshAsync();
            Check(store.Config.SyncApproved && service.CallCount == 1 && !store.Config.LocalLogEnabled &&
                !store.Config.ClaudeOfficialUsageEnabled && store.Config.AntigravityProviderEnabled &&
                !File.ReadAllText(temporaryConfig).Contains("unrelatedFixture"),
                "verification copies typed preferences, explicit approval and source opt-outs only");
            var settings = new SettingsWindow(store, manageStartup: false, verify: true);
            windows.Add(settings);
            Check(settings.Title.Contains(VerifySession.Title) && !Named<CheckBox>(settings, "LaunchAtLoginCheck").IsEnabled &&
                Named<TextBlock>(settings, "ConfigPathText").Text.Contains("temporary settings"),
                "live verification labels temporary settings and disables startup controls");
            MarkTestWindow(settings);
            settings.Show();
            await LayoutAsync(settings);
            Named<ComboBox>(settings, "RefreshIntervalCombo").SelectedItem = 10;
            Click(ContentButton(settings, "Save"));
            store.SaveWidgetPosition(29, 53);
            var saved = verify.Settings.Load();
            Check(saved.RefreshIntervalMinutes == 10 && saved.WidgetPositionX == 29 && saved.WidgetPositionY == 53 &&
                saved.LaunchAtLoginEnabled && File.ReadAllText(profile.ConfigPath) == original,
                "verification settings and meter position writes stay in the isolated copy");
        }
        Check(!File.Exists(temporaryConfig) && File.ReadAllText(profile.ConfigPath) == original,
            "verification removes its temporary file and leaves the original unchanged");
    }

    private static async Task RunChecksAsync(string temporaryRoot, List<Window> windows)
    {
        Check(UsageKun.App.App.IsSourceCheck(["--manual-antigravity-167"]) &&
            !UsageKun.App.App.IsSourceCheck(["--diagnose-antigravity-source"]) &&
            !UsageKun.App.App.IsSourceCheck([]) && !UsageKun.App.App.IsSourceCheck(["--verify"]) &&
            !UsageKun.App.App.IsSourceCheck(["--manual-antigravity-167", "--verify"]),
            "source-only startup requires one exact switch");
        Check(!UsageKun.App.App.IsSourceCheck(["--check-antigravity-cli"]) &&
            !UsageKun.App.App.IsSourceCheck(["--manual-antigravity-167", "usage"]),
            "presence and automatic query switches cannot enter the manual session");
        var manual = new AntigravitySourceWindow();
        var diagnosticPanel = (StackPanel)manual.Content;
        Check(diagnosticPanel.Children.OfType<Button>().Single().Content.Equals("1   Verify file only") &&
            diagnosticPanel.Children.OfType<CheckBox>().Single().Visibility == Visibility.Collapsed &&
            diagnosticPanel.Children.OfType<TextBlock>().Any(label => label.Text == "READY"),
            "manual window starts idle with no account action exposed");
        manual.Close();
        var instant = new DateTimeOffset(2027, 1, 3, 12, 23, 57, TimeSpan.Zero);
        var diagnosticRows = AntigravitySourceWindow.QuotaLines(new UsageSnapshot
        {
            Provider = UsageProvider.Antigravity, UpdatedAt = instant.AddDays(-1), Status = UsageStatus.Ok,
            Percent = 100, Weekly = new UsageWindow(64.25, instant), Message = "synthetic-private-field"
        });
        Check(diagnosticRows.Contains("100% left   0% used") && diagnosticRows.Contains("reset unknown") &&
            diagnosticRows.Contains("64.25% left   35.75% used") && !diagnosticRows.Contains("synthetic"),
            "manual results render only allowlisted numeric fields and preserve unknown reset");
        Check(diagnosticRows.Contains(instant.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture))
            && AntigravitySourceWindow.QuotaLines(null) == "",
            "manual reset includes local offset and a failed reading has no values");
        await CheckPreviewAsync(windows);
        await CheckVerifyIsolationAsync(temporaryRoot, windows);
        await CheckDefaultSyncSourcesAsync(temporaryRoot, windows);
        var configStore = new AppConfigStore(Path.Combine(temporaryRoot, "config.json"));
        configStore.SaveWithSyncApproval(new AppConfig
        {
            SyncApproved = true,
            ClaudeProviderEnabled = false,
            CodexProviderEnabled = true,
            AntigravityProviderEnabled = false,
            LaunchAtLoginEnabled = false,
            LocalLogEnabled = false,
            ClaudePlanOverride = "max_5x",
            DesktopWidgetEnabled = true
        });
        var service = new FixtureUsageService { Current = [Quota(UsageProvider.Codex, 10080)] };
        var store = new UsageStore(service, configStore);
        await store.RefreshAsync();
        var settingsOpened = 0;
        var widget = new WidgetWindow(store, () => settingsOpened++);
        MarkTestWindow(widget);
        windows.Add(widget);
        widget.Show();
        await LayoutAsync(widget);

        Check(!widget.Topmost, "the meter starts below other apps by default");
        var rows = Named<StackPanel>(widget, "RowsPanel");
        Check(rows.Children.Count == 1, "one selected provider renders one row");
        Check(HasText(widget, "1W") && !HasText(widget, "5H"), "weekly-only Codex renders 1W, with no 5H label");
        Check(HasText(widget, "1-WEEK PRIMARY") && AutomationProperties.GetName(rows.Children[0]).StartsWith("Codex 1w "),
            "weekly-only Codex header and accessible title both identify the week");

        var refresh = Named<Button>(widget, "RefreshButton");
        var settingsButton = Named<Button>(widget, "SettingsButton");
        var beforeRefresh = service.CallCount;
        var beforePosition = new Point(widget.Left, widget.Top);
        var refreshMenu = (MenuItem)((Border)widget.Content).ContextMenu.Items[0];
        var previousRow = rows.Children[0];
        var refreshGate = service.PauseNextRefresh();
        Click(refresh);
        await UntilAsync(() => service.CallCount == beforeRefresh + 1, "refresh handler reaches fixture provider");
        Check(store.IsRefreshing && !refresh.IsEnabled && !refreshMenu.IsEnabled,
            "refresh disables both the button and context menu while refreshing");
        Check(ReferenceEquals(previousRow, rows.Children[0]), "starting a refresh reuses the previous meter rows");
        refreshMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, refreshMenu));
        Check(Named<TextBlock>(widget, "ActionLabel").Text == "UPDATING", "refresh handler displays UPDATING");
        Check(settingsButton.IsEnabled, "settings remains enabled while refreshing");
        Click(settingsButton);
        Check(settingsOpened == 1, "settings Click handler invokes its callback exactly once");
        Check(widget.Left == beforePosition.X && widget.Top == beforePosition.Y, "button handlers do not move the meter");
        refreshGate.SetResult();
        await UntilAsync(() => !store.IsRefreshing, "refresh completes");
        Check(service.CallCount == beforeRefresh + 1 && refresh.IsEnabled && refreshMenu.IsEnabled,
            "an overlapping context menu click does not queue another refresh");
        Check(Named<TextBlock>(widget, "UpdatedText").Text.StartsWith("UPDATED "), "completed refresh displays update time");

        service.Current = [Quota(UsageProvider.Codex, 300) with { Weekly = new UsageWindow(60, DateTimeOffset.Now.AddDays(6)) }];
        await store.RefreshAsync();
        Check(HasText(widget, "5H") && HasText(widget, "1W"), "dual-limit Codex renders both 5H and 1W");
        Check(HasText(widget, "5-HOUR PRIMARY") && AutomationProperties.GetName(rows.Children[0]).StartsWith("Codex 5h "),
            "dual-limit Codex header and accessible title identify the five-hour primary");
        var reset = store.Snapshots.Single().ResetAt!.Value;
        widget.UpdateCountdowns(reset.AddSeconds(-25));
        Check(HasText(widget, "<1m"), "the reset countdown advances without a provider refresh");

        await CheckPercentRenderingAsync(service, store, widget, rows);

        service.Current = [Quota(UsageProvider.Codex, null)];
        await store.RefreshAsync();
        Check(HasText(widget, "LIMIT") && !HasText(widget, "5H") && !HasText(widget, "1W")
            && AutomationProperties.GetName(rows.Children[0]).StartsWith("Codex limit "),
            "unknown-duration Codex renders LIMIT without invented duration");

        service.Current = [Quota(UsageProvider.Codex, 10080), Quota(UsageProvider.Claude, 300), Quota(UsageProvider.Antigravity, 300)];
        var allProviders = store.Config.Clone();
        allProviders.ClaudeProviderEnabled = true;
        allProviders.AntigravityProviderEnabled = true;
        store.UpdateConfig(allProviders);
        await UntilAsync(() => !store.IsRefreshing, "three-provider refresh completes");
        await LayoutAsync(widget);
        Check(rows.Children.Count == 3 && HasText(widget, "Antigravity") && HasText(widget, "A"),
            "all three providers render with the Antigravity name and A mark");
        Check(widget.ActualHeight <= widget.MaxHeight + 1, "three-provider meter respects work-area height");

        service.Current =
        [
            Quota(UsageProvider.Codex, 300) with { Percent = 95, Weekly = new UsageWindow(84, DateTimeOffset.Now.AddDays(6)) },
            Quota(UsageProvider.Claude, 300) with { Percent = 41, Weekly = new UsageWindow(33, DateTimeOffset.Now.AddDays(6)) },
            Quota(UsageProvider.Antigravity, 300) with { Percent = 61, Weekly = new UsageWindow(72, DateTimeOffset.Now.AddDays(6)) }
        ];
        await store.RefreshAsync();
        var providerRows = rows.Children.Cast<DependencyObject>().ToArray();
        Check(HasText(providerRows[0], "Codex") && HasText(providerRows[0], "95%") && HasText(providerRows[0], "84%")
            && !HasText(providerRows[0], "41%"), "Codex renders only its own primary and weekly quotas");
        Check(HasText(providerRows[1], "Claude Code") && HasText(providerRows[1], "41%") && HasText(providerRows[1], "33%")
            && !HasText(providerRows[1], "95%"), "Claude renders only its own primary and weekly quotas");
        Check(HasText(providerRows[2], "Antigravity") && HasText(providerRows[2], "61%") && HasText(providerRows[2], "72%")
            && !HasText(providerRows[2], "95%"), "Antigravity renders only its own primary and weekly quotas");

        var details = Descendants<Grid>(providerRows[2]).Select(grid => grid.ToolTip as string).OfType<string>().ToArray();
        Check(details.Any(text => text.Contains("61% left") && text.Contains("39% used") && text.Contains("Reset:")) &&
            details.Any(text => text.Contains("72% left") && text.Contains("28% used") &&
                text.Contains(store.Snapshots[2].Weekly!.ResetAt!.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm zzz"))),
            "both Antigravity rows expose used, remaining and local reset details");

        await CheckOfficialCliAsync(service, store, widget, rows);
        await CheckTrayOriginsAsync(service, store, rows);
        await CheckLocalAndPartialReadingsAsync(service, store, rows);
        await CheckClaudeEstimateAsync(service, store, rows);

        // A deliberately small viewport exercises scrolling even on a large
        // developer monitor. Every row visibly identifies its synthetic data.
        var longMessage = "TEST DATA. " + string.Concat(Enumerable.Repeat(
            "Quota is unavailable in this fixture. Open the provider application, sign in, then refresh the usage meter. ", 3));
        service.Current = service.Current.Select(snapshot => snapshot with
        {
            Percent = null,
            Status = UsageStatus.Unknown,
            Message = longMessage
        }).ToArray();
        widget.MaxHeight = Math.Min(widget.MaxHeight, 400);
        await store.RefreshAsync();
        await LayoutAsync(widget);
        var rowScroll = Descendants<ScrollViewer>(widget).Single();
        Check(rows.Children.Count == 3 && widget.ActualHeight <= 401, "long unavailable-data rows stay inside the small-screen meter");
        Check(rowScroll.ExtentHeight > rowScroll.ViewportHeight, "overflowing provider rows can scroll");
        Check(IsInsideWindow(Named<TextBlock>(widget, "UpdatedText"), widget), "meter update footer remains visible while rows scroll");
        Check(IsInsideWindow(refresh, widget) && IsInsideWindow(settingsButton, widget), "meter buttons remain visible while rows scroll");

        await CheckAlwaysOnTopAsync(store, configStore, windows, widget);

        var settings = NewSettings(store, windows);
        settings.MaxHeight = Math.Min(settings.MaxHeight, 400);
        await ShowAndCheckSettingsAsync(settings, "small window");
        var save = ContentButton(settings, "Save");
        var cancel = ContentButton(settings, "Cancel");
        Check(IsInsideWindow(save, settings) && IsInsideWindow(cancel, settings), "settings Save/Cancel stay visible on a small screen");
        var settingsScroll = Descendants<ScrollViewer>(settings).First();
        Check(settingsScroll.ExtentHeight > settingsScroll.ViewportHeight, "settings options can scroll on a small screen");
        var cliHelp = Named<TextBlock>(settings, "AntigravityQuotaHelpText").Text;
        Check(Equals(Named<CheckBox>(settings, "AntigravityProviderCheck").Content, "Show Antigravity")
            && Equals(Named<CheckBox>(settings, "AntigravityUsageCheck").Content, "Read quota from the official Antigravity CLI")
            && !Descendants<TextBlock>(settings).Any(block => block.Text.Contains("View Usage"))
            && Descendants<TextBlock>(settings).Any(block => block.Text.Contains("~")),
            "settings distinguish official Antigravity CLI usage from local log estimates");
        Check(cliHelp.Contains("agy usage --json") && cliHelp.Contains("existing sign-in") &&
            cliHelp.Contains("selected interval") && cliHelp.Contains("may contact Google") &&
            cliHelp.Contains("does not start a new sign-in"),
            "settings explain CLI invocation, recurring network access and existing sign-in");
        Check(settings.FindName("ClaudePlanCombo") == null,
            "settings no longer offers a Claude plan selector that would imply a local quota estimate");
        Check(Named<TextBlock>(settings, "ClaudeQuotaHelpText").Text.Contains("Enable Claude usage sync"),
            "settings explains that Claude remaining quota needs usage sync");

        var pending = service.PauseNextRefresh();
        var refreshing = store.RefreshAsync();
        try
        {
            var behavior = Named<CheckBox>(settings, "DesktopWidgetCheck");
            behavior.BringIntoView();
            await LayoutAsync(settings);
            Check(store.IsRefreshing && settingsScroll.VerticalOffset > 0,
                "Behavior can scroll into view while a refresh is pending");
            CheckSettingsFrame(settings, behavior, "scrolled to Behavior during refresh");
        }
        finally
        {
            pending.TrySetResult();
            await refreshing;
        }
        var login = Named<CheckBox>(settings, "LaunchAtLoginCheck");
        Check(!login.IsEnabled && Named<TextBlock>(settings, "StartupStatusText").Text == "Disabled in test mode.",
            "isolated settings leave Windows startup controls disabled");

        Named<CheckBox>(settings, "ClaudeProviderCheck").IsChecked = false;
        Named<CheckBox>(settings, "CodexProviderCheck").IsChecked = true;
        Named<CheckBox>(settings, "AntigravityProviderCheck").IsChecked = true;
        Named<CheckBox>(settings, "ClaudeOfficialCheck").IsChecked = true;
        Named<CheckBox>(settings, "CodexOfficialCheck").IsChecked = true;
        Named<CheckBox>(settings, "AntigravityUsageCheck").IsChecked = true;
        login.IsChecked = true; // Even a programmatic change must leave startup alone.
        Named<CheckBox>(settings, "DesktopWidgetCheck").IsChecked = false;
        Named<ComboBox>(settings, "RefreshIntervalCombo").SelectedItem = 10;
        Click(save);
        await UntilAsync(() => !store.IsRefreshing, "settings-triggered fixture refresh completes");
        var saved = configStore.Load();
        Check(!settings.IsVisible, "Save Click handler closes settings");
        Check(!saved.ClaudeProviderEnabled && saved.CodexProviderEnabled && saved.AntigravityProviderEnabled,
            "Save persists provider selection to the temporary config");
        Check(saved.ClaudeOfficialUsageEnabled && saved.CodexOfficialUsageEnabled && saved.AntigravityUsageEnabled,
            "Save persists sync source choices only to the temporary config");
        Check(saved.RefreshIntervalMinutes == 10 && !saved.DesktopWidgetEnabled && !saved.LaunchAtLoginEnabled,
            "Save persists behavior choices without running the product app");
        Check(saved.ClaudePlanOverride == "max_5x", "Save preserves the unused legacy Claude plan preference");

        var beforeCancel = File.ReadAllText(configStore.ConfigPath);
        var canceledSettings = NewSettings(store, windows);
        canceledSettings.Show();
        await LayoutAsync(canceledSettings);
        Named<CheckBox>(canceledSettings, "CodexProviderCheck").IsChecked = false;
        Named<ComboBox>(canceledSettings, "RefreshIntervalCombo").SelectedItem = 60;
        Click(ContentButton(canceledSettings, "Cancel"));
        Check(!canceledSettings.IsVisible, "Cancel Click handler closes settings");
        Check(File.ReadAllText(configStore.ConfigPath) == beforeCancel && store.Config.CodexProviderEnabled
            && store.Config.RefreshIntervalMinutes == 10, "Cancel leaves saved config and active choices unchanged");
    }

    private static async Task CheckDefaultSyncSourcesAsync(string temporaryRoot, List<Window> windows)
    {
        var configStore = new AppConfigStore(Path.Combine(temporaryRoot, "default-sync.json"));
        var service = new FixtureUsageService();
        var store = new UsageStore(service, configStore);
        var settings = NewSettings(store, windows);
        await ShowAndCheckSettingsAsync(settings, "first open");
        string[] syncControls = ["LocalLogCheck", "ClaudeOfficialCheck", "CodexOfficialCheck", "AntigravityUsageCheck"];
        Check(syncControls.All(name => Named<CheckBox>(settings, name).IsChecked == true),
            "all four Sync sources checkboxes start checked with no saved config");
        Check(!store.Config.SyncApproved && Named<Button>(settings, "StartSyncButton").IsVisible
            && !Named<Button>(settings, "StartSyncButton").IsDefault,
            "fresh settings offer a distinct Start sync action that is not the default Save button");
        var opened = 0;
        var pausedMeter = new WidgetWindow(store, () => opened++);
        windows.Add(pausedMeter);
        Click(Named<Button>(pausedMeter, "RefreshButton"));
        pausedMeter.Close();
        Check(opened == 1 && service.CallCount == 0, "paused meter refresh opens settings without accessing usage sources");
        await store.RefreshAsync();
        Check(service.CallCount == 0, "refresh with initial checked sources does not call the fixture provider before approval");
        Click(ContentButton(settings, "Cancel"));
        Check(!File.Exists(configStore.ConfigPath) && !store.Config.SyncApproved && service.CallCount == 0,
            "initial Cancel leaves no saved approval or provider access");
        settings = NewSettings(store, windows);
        await ShowAndCheckSettingsAsync(settings, "reopen after Cancel");
        Check(Equals(Named<CheckBox>(settings, "AlwaysOnTopCheck").Content, "Always on top")
            && Named<CheckBox>(settings, "AlwaysOnTopCheck").IsChecked == false,
            "Always on top uses an English label and remains off by default");
        foreach (var name in syncControls) Named<CheckBox>(settings, name).IsChecked = false;
        Click(ContentButton(settings, "Save"));
        await UntilAsync(() => !store.IsRefreshing, "disabled default sync fixture refresh completes");
        Check(!store.Config.SyncApproved && !configStore.Load().SyncApproved && service.CallCount == 0,
            "Save preserves choices without granting consent or reading providers");
        var restartedStore = new UsageStore(service, configStore);
        var reopened = NewSettings(restartedStore, windows);
        reopened.Show();
        await LayoutAsync(reopened);
        Check(syncControls.All(name => Named<CheckBox>(reopened, name).IsChecked == false),
            "saved sync opt-outs remain unchecked after reconstructing the store and settings");
        Click(Named<Button>(reopened, "StartSyncButton"));
        await UntilAsync(() => !restartedStore.IsRefreshing, "explicit Start sync fixture refresh completes");
        Check(configStore.Load().SyncApproved && restartedStore.Config.SyncApproved && service.CallCount == 1,
            "Start sync persists approval before calling the fixture provider");
        var approved = NewSettings(restartedStore, windows);
        await ShowAndCheckSettingsAsync(approved, "sync already approved");
        Check(!Named<Button>(approved, "StartSyncButton").IsVisible
            && syncControls.All(name => Named<CheckBox>(approved, name).IsChecked == false),
            "approved settings preserve source opt-outs and hide the initial Start sync action");
        Named<CheckBox>(approved, "CodexOfficialCheck").IsChecked = true;
        File.WriteAllText(configStore.ConfigPath, "{");
        await restartedStore.RefreshAsync();
        Check(Named<Button>(approved, "StartSyncButton").IsVisible
            && Named<TextBlock>(approved, "SyncApprovalHelpText").Text.StartsWith("Sync is paused.")
            && Named<CheckBox>(approved, "CodexOfficialCheck").IsChecked == true && service.CallCount == 1,
            "open settings reflects lost approval while preserving unsaved checkbox choices and blocking reads");
        Click(ContentButton(approved, "Cancel"));
    }

    private static async Task CheckAlwaysOnTopAsync(UsageStore store, AppConfigStore configStore,
        List<Window> windows, WidgetWindow widget)
    {
        var settings = NewSettings(store, windows);
        settings.Show();
        await LayoutAsync(settings);
        Check(!settings.Topmost && Named<CheckBox>(settings, "AlwaysOnTopCheck").IsChecked == false,
            "settings and its always-on-top checkbox default off");
        Named<CheckBox>(settings, "AlwaysOnTopCheck").IsChecked = true;
        Click(ContentButton(settings, "Save"));
        Check(widget.Topmost && configStore.Load().AlwaysOnTop,
            "Save enables always-on-top immediately on the existing meter and persists it");
        await UntilAsync(() => !store.IsRefreshing, "always-on-top enabled refresh completes");

        var restartedStore = new UsageStore(new FixtureUsageService(), configStore);
        var restartedWidget = new WidgetWindow(restartedStore, () => { });
        MarkTestWindow(restartedWidget);
        windows.Add(restartedWidget);
        restartedWidget.Show();
        await LayoutAsync(restartedWidget);
        Check(restartedWidget.Topmost, "a new meter restores the saved always-on-top setting");
        restartedWidget.Close();

        var canceled = NewSettings(store, windows);
        canceled.Show();
        await LayoutAsync(canceled);
        Check(canceled.Topmost && Named<CheckBox>(canceled, "AlwaysOnTopCheck").IsChecked == true,
            "reopened settings restores the enabled checkbox and window behavior");
        Named<CheckBox>(canceled, "AlwaysOnTopCheck").IsChecked = false;
        Click(ContentButton(canceled, "Cancel"));
        Check(widget.Topmost && configStore.Load().AlwaysOnTop,
            "Cancel preserves the saved and active always-on-top state");

        var disabled = NewSettings(store, windows);
        disabled.Show();
        await LayoutAsync(disabled);
        Named<CheckBox>(disabled, "AlwaysOnTopCheck").IsChecked = false;
        Click(ContentButton(disabled, "Save"));
        Check(!widget.Topmost && !configStore.Load().AlwaysOnTop,
            "Save disables always-on-top immediately on the existing meter and persists it");
        await UntilAsync(() => !store.IsRefreshing, "always-on-top disabled refresh completes");

        var reopened = NewSettings(store, windows);
        reopened.Show();
        await LayoutAsync(reopened);
        Check(!reopened.Topmost && Named<CheckBox>(reopened, "AlwaysOnTopCheck").IsChecked == false,
            "reopened settings restores the disabled always-on-top state");
        Click(ContentButton(reopened, "Cancel"));
    }

    private static string TrayTooltip(UsageStore store) => TrayIcon.TooltipText(store.TrayEntries, store.IsRefreshing);

    private static async Task CheckOfficialCliAsync(FixtureUsageService service, UsageStore store,
        WidgetWindow widget, StackPanel rows)
    {
        static string Local(DateTimeOffset time) =>
            time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        static string[] Details(DependencyObject row) =>
            Descendants<Grid>(row).Select(grid => grid.ToolTip as string).OfType<string>().ToArray();
        static bool VisibleText(DependencyObject row, string text)
        {
            var label = Descendants<TextBlock>(row).SingleOrDefault(block => block.Text == text);
            if (label == null || !label.IsVisible) return false;
            var face = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch);
            var measured = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                face, label.FontSize, label.Foreground, VisualTreeHelper.GetDpi(label).PixelsPerDip);
            return label.ActualWidth + 1 >= measured.Width;
        }

        var original = service.Current;
        var latest = DateTimeOffset.Now.AddSeconds(-3);
        var received = latest.AddMinutes(-2);
        var shortReset = received.ToUniversalTime().AddHours(3).AddSeconds(37);
        var weekReset = received.ToUniversalTime().AddDays(5).AddSeconds(23);
        var codex = Quota(UsageProvider.Codex, 300) with { Percent = 67, UpdatedAt = latest };
        var claude = Quota(UsageProvider.Claude, 300) with
        {
            Percent = null, Used = null, Status = UsageStatus.Unknown, UpdatedAt = latest
        };
        var cli = Quota(UsageProvider.Antigravity, 300) with
        {
            Source = "Antigravity CLI usage", Percent = 99.79, Used = 0.21, UpdatedAt = received,
            ResetAt = shortReset, Weekly = new UsageWindow(100, null)
        };
        var subtitle = "5H · CLI · " + received.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        service.Current = [cli, claude, codex];
        await store.RefreshAsync();
        await LayoutAsync(widget);
        var card = rows.Children[2];
        Check(VisibleText(card, subtitle) && Descendants<TextBlock>(card).Count(t => t.Text == "99.79%") == 2 &&
            HasText(card, "100%") && HasText(card, "--") && AutomationProperties.GetName(card).Contains("99.79% · CLI"),
            "the CLI source fits beside a two-decimal value and a missing reset stays unknown");
        Check(Named<TextBlock>(widget, "UpdatedText").Text == $"CHECKED {latest.ToLocalTime():HH:mm:ss}" &&
            ((Border)card).ToolTip is string tip && tip.Contains("Received " + Local(received)) &&
            tip.Contains("Antigravity CLI usage") && !tip.Contains("Not official"),
            "CLI receipt time stays distinct from the latest check when another provider is unavailable");
        var details = Details(card);
        Check(details.Length == 2 && details.All(text => text.Contains("Received " + Local(received))) &&
            details.Any(text => text.Contains("99.79% left · 0.21% used") && text.Contains("Reset: " + Local(shortReset))) &&
            details.Any(text => text.Contains("100% left · 0% used") && text.Contains("Reset: Unknown")),
            "CLI hover details retain exact local seconds and offset, used and remaining percentages");
        Check(TrayTooltip(store) == "usage_kun\nX 67% left\nC -- · Unknown\nA 99.79% left · CLI" &&
            store.MostConstrainedPercent == null, "a missing Claude reading leaves Codex and CLI tray details intact");

        var hideItem = ((Border)widget.Content).ContextMenu.Items.OfType<MenuItem>()
            .Single(item => Equals(item.Header, "Hide usage meter"));
        hideItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, hideItem));
        // This isolated harness has no production App managing widget visibility.
        if (!store.Config.DesktopWidgetEnabled) widget.Hide();
        service.Current = [codex, claude with { Percent = 33, Status = UsageStatus.Ok }, cli with
        {
            Percent = 100, Used = 0, ResetAt = null, Weekly = new UsageWindow(64.25, weekReset)
        }];
        await store.RefreshAsync();
        Check(!widget.IsVisible && TrayTooltip(store) == "usage_kun\nX 67% left\nC 33% left\nA 64.25% left · CLI",
            "refresh while hidden keeps the CLI weekly minimum in the tray without reopening the meter");
        var display = store.Config.Clone();
        display.DesktopWidgetEnabled = true;
        store.UpdateConfig(display);
        widget.Show();
        await LayoutAsync(widget);
        card = rows.Children[2];
        Check(VisibleText(card, subtitle) && HasText(card, "100%") && HasText(card, "64.25%") &&
            !HasText(card, "99.79%") && Details(card).Any(text => text.Contains("64.25% left · 35.75% used") &&
                text.Contains("Reset: " + Local(weekReset))),
            "showing the meter displays the refreshed weekly CLI value with no stale primary or rounded reset");

        var hiddenProvider = display.Clone();
        hiddenProvider.AntigravityProviderEnabled = false;
        store.UpdateConfig(hiddenProvider);
        await UntilAsync(() => !store.IsRefreshing, "hide Antigravity fixture refresh");
        Check(rows.Children.Count == 2 && !HasText(rows, "Antigravity") &&
            TrayTooltip(store) == "usage_kun\nX 67% left\nC 33% left",
            "disabling Antigravity removes only its row and tray entry");
        store.UpdateConfig(display);
        await UntilAsync(() => !store.IsRefreshing, "show Antigravity fixture refresh");
        Check(rows.Children.Count == 3 && HasText(rows.Children[2], subtitle) &&
            TrayTooltip(store).EndsWith("A 64.25% left · CLI"),
            "reenabling Antigravity restores its source and lower CLI limit");

        service.Current = [codex, claude, cli with
        {
            Percent = 12.25, Used = 87.75, Weekly = null, Status = UsageStatus.Critical,
            Message = "Only one CLI limit is available."
        }];
        await store.RefreshAsync();
        card = rows.Children[2];
        Check(HasText(card, "12.25%") && HasText(card, "1W") && HasText(card, "UNKNOWN") &&
            HasText(card, "Only one CLI limit is available.") && TrayTooltip(store).EndsWith("A -- · Unknown"),
            "a partial low CLI result preserves the known limit and leaves the aggregate unknown");
        service.Current = [codex, claude, cli with
        {
            Percent = null, Used = null, ResetAt = null, Weekly = null, Status = UsageStatus.Error,
            Message = "CLI usage unavailable."
        }];
        await store.RefreshAsync();
        card = rows.Children[2];
        Check(HasText(card, "5H · CLI") && HasText(card, "--%") && HasText(card, "CLI usage unavailable.") &&
            Descendants<TextBlock>(card).Count(text => text.Text == "UNKNOWN") == 2 &&
            Details(card).Length == 0 && ((Border)card).ToolTip is string error && !error.Contains("Received") &&
            TrayTooltip(store).EndsWith("A -- · Error"),
            "CLI failure clears both windows and does not claim a successful receipt");
        service.Current = original;
    }

    private static async Task CheckTrayOriginsAsync(FixtureUsageService service, UsageStore store, StackPanel rows)
    {
        var original = service.Current;
        var codex = Quota(UsageProvider.Codex, 300) with { Percent = 67 };
        var claude = Quota(UsageProvider.Claude, 300) with { Percent = null, Used = null, Status = UsageStatus.Unknown };
        var screen = Quota(UsageProvider.Antigravity, 300) with
        {
            LocalLabel = "Usage screen", Percent = 100, Used = 100, ResetAt = null,
            Weekly = new UsageWindow(100, DateTimeOffset.Now.AddDays(5))
        };
        service.Current = [codex, claude, screen];
        await store.RefreshAsync();
        Check(TrayTooltip(store) == "usage_kun\nX 67% left\nC -- · Unknown\nA ~100% left · Usage screen",
            "the tray attributes a visible Antigravity reading to the Usage screen");
        var card = rows.Children[2];
        Check(HasText(card, "5-HOUR · USAGE SCREEN") &&
            Descendants<TextBlock>(card).Count(text => text.Text == "~100%") == 3 &&
            Descendants<Grid>(card).Count(grid => grid.ToolTip is string text &&
                text.Contains("~100% left · ~0% used") && !text.Contains("~~")) == 2,
            "each approximate value has one marker in the meter header, rows and details");

        var local = codex with { LocalLabel = "Local log", Weekly = new UsageWindow(24.2, null) };
        var limited = screen with { Weekly = new UsageWindow(39, null) };
        service.Current = [limited, claude, local];
        await store.RefreshAsync();
        Check(TrayTooltip(store) == "usage_kun\nX ~24.2% left · local logs\nC -- · Unknown\nA ~39% left · Usage screen",
            "mixed tray sources stay on their own lines and use the limiting percentage");
        service.Current = [local, claude, screen with { Weekly = new UsageWindow(null, null) }];
        await store.RefreshAsync();
        Check(TrayTooltip(store) == "usage_kun\nX ~24.2% left · local logs\nC -- · Unknown\nA -- · Unknown",
            "an incomplete screen reading drops its tray amount and source without affecting local logs");
        service.Current = original;

        var unknown = screen with { LocalLabel = "~~fixture", Source = "fixture source", Message = "fixture detail" };
        Check(TrayIcon.TooltipText(UsageStore.TrayEntriesFor([unknown]), false) == "usage_kun\nA ~100% left",
            "unrecognized metadata cannot become tooltip text or duplicate an approximation marker");
        var longest = UsageStore.TrayEntriesFor([
            local with { Percent = 0.01 },
            Quota(UsageProvider.Claude, 300) with { Percent = 0.01, LocalLabel = "Local estimate" },
            screen with { Percent = 0.01 }
        ]);
        var tooltip = TrayIcon.TooltipText(longest, true, VerifySession.Title);
        Check(tooltip.Length <= 127 && tooltip == VerifySession.Title +
            " · updating\nX ~<0.1% left · local logs\nC ~<0.1% left · local logs\nA ~<0.1% left · Usage screen",
            "all source labels fit the Windows tray tooltip while live verification is updating");
    }

    private static async Task CheckLocalAndPartialReadingsAsync(FixtureUsageService service, UsageStore store, StackPanel rows)
    {
        var official = service.Current;
        var codex = official.Single(item => item.Provider == UsageProvider.Codex) with
        {
            LocalLabel = "Local log",
            Percent = 99.5,
            Weekly = new UsageWindow(24.2, DateTimeOffset.Now.AddDays(6))
        };
        var claude = official.Single(item => item.Provider == UsageProvider.Claude);
        var antigravity = official.Single(item => item.Provider == UsageProvider.Antigravity) with
        {
            Status = UsageStatus.Unknown, Source = "Antigravity CLI usage"
        };
        foreach (var primaryMissing in new[] { true, false })
        {
            var partial = primaryMissing ? antigravity with { Percent = null, Used = null, ResetAt = null }
                : antigravity with { Weekly = new UsageWindow(null, null) };
            service.Current = [partial, claude, codex];
            await store.RefreshAsync();
            Check(HasText(rows.Children[0], "5-HOUR · LOCAL LOG")
                && Descendants<TextBlock>(rows.Children[0]).Count(block => block.Text == "~99.5%") == 2
                && HasText(rows.Children[0], "~24.2%")
                && AutomationProperties.GetName(rows.Children[0]).Contains("Not official"),
                "meter marks local header, primary, weekly and accessible values");
            Check(HasText(rows.Children[2], "UNKNOWN")
                && !Descendants<TextBlock>(rows.Children[2]).Any(t => t.Text.Contains("View Usage", StringComparison.OrdinalIgnoreCase))
                && HasText(rows.Children[2], primaryMissing ? "72%" : "61%")
                && store.MostConstrainedPercent == null,
                "partial Antigravity keeps the reported window visible and the aggregate unknown");
            Check(TrayTooltip(store) == "usage_kun\nX ~24.2% left · local logs\nC 33% left\nA -- · Unknown",
                "tray orders X/C/A, identifies the local limiting window and keeps partial Antigravity unknown");
        }
        service.Current = official;
    }

    private static async Task CheckClaudeEstimateAsync(FixtureUsageService service, UsageStore store, StackPanel rows)
    {
        var official = service.Current;
        var read = DateTimeOffset.Now.AddMinutes(-5);
        const string reason = "Official sync unavailable: TEST DATA ONLY. Estimated from an earlier official reading.";
        service.Current = official.Select(snapshot => snapshot.Provider == UsageProvider.Claude
            ? snapshot with { LocalLabel = "Estimate", UpdatedAt = read, Message = reason } : snapshot).ToArray();
        await store.RefreshAsync();
        var card = rows.Children[1];
        Check(HasText(card, "5-HOUR · ESTIMATE") && Descendants<TextBlock>(card).Count(text => text.Text == "~41%") == 2
            && HasText(card, "~33%") && AutomationProperties.GetName(card) == "Claude 5h ~41% · Estimate · Not official",
            "a Claude estimate marks the header, both windows and the accessible name");
        Check(((Border)card).ToolTip is string tip && tip.Contains(reason) && tip.Contains($"Updated {read.ToLocalTime():HH:mm:ss}")
            && !HasText(card, reason), "hovering over a Claude estimate explains it and gives the time of the reading");
        Check(TrayTooltip(store) == "usage_kun\nX 84% left\nC ~33% left\nA 61% left" && store.MostConstrainedPercent == 33,
            "the tray keeps the marked Claude value without calling it a local log");
        service.Current = official;
        await store.RefreshAsync();
        Check(HasText(rows.Children[1], "5-HOUR PRIMARY") && !Descendants<TextBlock>(rows.Children[1]).Any(text => text.Text.Contains('~')),
            "an official Claude reading replaces the estimate");
    }

    private static async Task CheckPercentRenderingAsync(FixtureUsageService service, UsageStore store,
        WidgetWindow widget, StackPanel rows)
    {
        // These are normalized REMAINING percentages, not live account data
        // or API cost. Used percentages are converted in provider fixtures.
        var boundaries = new (double Left, string Text)[]
        {
            (95, "95%"), (94.9, "94.9%"), (95.1, "95.1%"),
            (99, "99%"), (99.5, "99.5%"), (100, "100%")
        };
        foreach (var (left, expected) in boundaries)
        {
            service.Current = [Quota(UsageProvider.Codex, 300) with
            {
                Percent = left,
                Used = left,
                Weekly = new UsageWindow(left, DateTimeOffset.Now.AddDays(6))
            }];
            await store.RefreshAsync();
            await LayoutAsync(widget);
            var row = rows.Children.Cast<DependencyObject>().Single();
            Check(Descendants<TextBlock>(row).Count(block => block.Text == expected) == 3,
                $"remaining {left} renders {expected} in header, primary and weekly lines");
            var bars = Descendants<Grid>(row).Where(grid => grid.ColumnDefinitions.Count == 2
                && grid.ColumnDefinitions.Cast<ColumnDefinition>().All(column => column.Width.GridUnitType == GridUnitType.Star)).ToArray();
            Check(bars.Length == 2 && bars.All(bar => bar.ColumnDefinitions[0].Width.Value == left
                && Math.Abs(bar.ColumnDefinitions[1].Width.Value - (100 - left)) < 0.000001),
                $"remaining {left} keeps its precise primary and weekly bar proportions");
            Check(TrayTooltip(store) == $"usage_kun\nX {expected} left",
                $"remaining {left} keeps the same tray tooltip precision");
            var fillHeight = TrayIcon.MeterFillHeight(left, 28);
            Check(left == 100 ? fillHeight == 28 : fillHeight < 28,
                $"remaining {left} fills the entire tray meter only at exact 100");
        }

        service.Current = [Quota(UsageProvider.Codex, 300) with
        {
            Percent = 94.9,
            Used = 94.9,
            Weekly = new UsageWindow(95.1, DateTimeOffset.Now.AddDays(6))
        }];
        await store.RefreshAsync();
        Check(HasText(widget, "94.9%") && HasText(widget, "95.1%") && !HasText(widget, "100%"),
            "primary and weekly remaining values render independently");

        service.Current = [Quota(UsageProvider.Codex, 300) with
        {
            Percent = 95,
            Weekly = new UsageWindow(null, null)
        }];
        await store.RefreshAsync();
        Check(HasText(widget, "95%") && HasText(widget, "UNKNOWN") && !HasText(widget, "100%"),
            "an unreported weekly quota renders UNKNOWN without inventing 100%");

        foreach (var invalid in new double?[] { null, double.NaN, double.PositiveInfinity, -1, 101 })
        {
            service.Current = [Quota(UsageProvider.Codex, 300) with
            {
                Percent = invalid,
                Used = null,
                Status = UsageStatus.Unknown,
                Weekly = new UsageWindow(invalid, null)
            }];
            await store.RefreshAsync();
            await LayoutAsync(widget);
            Check(HasText(widget, "--%") && HasText(widget, "UNKNOWN") && !HasText(widget, "100%"),
                "an unknown or invalid remaining quota renders unavailable without a numeric fallback");
            Check(TrayTooltip(store) == "usage_kun\nX -- · Unknown",
                "an unknown or invalid remaining quota renders Unknown in the tray tooltip");
        }

        service.Current = [Quota(UsageProvider.Codex, 300) with
        {
            Percent = 100,
            Weekly = new UsageWindow(100, DateTimeOffset.Now.AddDays(6))
        }];
        await store.RefreshAsync();
        Check(HasText(widget, "100%"), "the refresh failure fixture starts from a real synthetic 100%");
        service.FailNextRefresh();
        await store.RefreshAsync();
        Check(HasText(widget, "--%") && HasText(widget, "UNKNOWN") && !HasText(widget, "100%"),
            "a failed refresh replaces the previous 100% with unknown primary and weekly quotas");
        Check(Named<TextBlock>(widget, "ErrorText").IsVisible && store.MostConstrainedPercent == null,
            "a failed refresh shows its safe explanation and leaves the tray quota unknown");

        service.Current = [Quota(UsageProvider.Codex, 300) with
        {
            Percent = 100,
            UpdatedAt = DateTimeOffset.Now.AddHours(-1),
            Weekly = new UsageWindow(100, DateTimeOffset.Now.AddDays(6))
        }];
        await store.RefreshAsync();
        Check(HasText(widget, "--%") && !HasText(widget, "100%"),
            "an expired snapshot cannot display an old 100% as current quota");

        service.Current = [Quota(UsageProvider.Codex, 300) with
        {
            Percent = 100,
            ResetAt = DateTimeOffset.Now.AddMinutes(-1),
            Weekly = new UsageWindow(95, DateTimeOffset.Now.AddDays(6))
        }];
        await store.RefreshAsync();
        Check(HasText(widget, "--%") && HasText(widget, "95%") && !HasText(widget, "100%"),
            "an elapsed primary window is unknown while its current weekly quota stays distinct");
    }

    private static async Task ShowAndCheckSettingsAsync(SettingsWindow settings, string scenario)
    {
        var processMode = RenderOptions.ProcessRenderMode;
        var rendered = false;
        settings.ContentRendered += (_, _) => rendered = true;
        settings.Show();
        await UntilAsync(() => rendered, $"Settings content rendered: {scenario}");
        await LayoutAsync(settings);

        var source = PresentationSource.FromVisual(settings) as HwndSource;
        Check(source?.CompositionTarget?.RenderMode == RenderMode.SoftwareOnly
            && RenderOptions.ProcessRenderMode == processMode, $"Settings uses per-window software rendering: {scenario}");

        CheckSettingsFrame(settings, Named<CheckBox>(settings, "CodexProviderCheck"), scenario);
    }

    private static void CheckSettingsFrame(SettingsWindow settings, CheckBox option, string scenario)
    {
        var save = ContentButton(settings, "Save");
        Check(IsInsideWindow(option, settings) && IsInsideWindow(save, settings)
            && IsInsideWindow(ContentButton(settings, "Cancel"), settings),
            $"Settings option and footer have visible bounds: {scenario}");

        // Render only this synthetic WPF visual in memory. This cannot test desktop capture.
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(settings.ActualWidth),
            (int)Math.Ceiling(settings.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(settings);
        Check(HasContrast(option) && HasContrast(save), $"Settings option and Save render nonblank: {scenario}");

        bool HasContrast(FrameworkElement control)
        {
            var bounds = control.TransformToAncestor(settings).TransformBounds(new Rect(control.RenderSize));
            bounds.Intersect(new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
            if (bounds.IsEmpty || bounds.Width < 2 || bounds.Height < 2) return false;
            var area = new Int32Rect((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
            var pixels = new int[area.Width * area.Height];
            bitmap.CopyPixels(area, pixels, area.Width * sizeof(int), 0);
            // Avoid fixed theme colors and tolerate small antialiasing differences.
            var low = 255;
            var high = 0;
            foreach (var pixel in pixels)
            {
                if ((pixel >>> 24) < 128) continue;
                var brightness = ((pixel >> 16 & 255) + (pixel >> 8 & 255) + (pixel & 255)) / 3;
                low = Math.Min(low, brightness);
                high = Math.Max(high, brightness);
            }
            return high - low >= 24;
        }
    }

    private static SettingsWindow NewSettings(UsageStore store, List<Window> windows, bool preview = false)
    {
        var settings = new SettingsWindow(store, manageStartup: false, preview: preview);
        MarkTestWindow(settings);
        Named<TextBlock>(settings, "ConfigPathText").Text = "TEST DATA ONLY\nUsing temporary settings";
        windows.Add(settings);
        return settings;
    }

    private static void MarkTestWindow(Window window)
    {
        // Only the harness turns the layered meter into a normal opaque window.
        // Settings must select its own render mode, just as in the product.
        if (window is WidgetWindow)
        {
            window.SourceInitialized += (_, _) =>
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                if (source?.CompositionTarget is { } target)
                    target.RenderMode = RenderMode.SoftwareOnly;
            };
        }
        window.AllowsTransparency = false;
        window.WindowStyle = WindowStyle.SingleBorderWindow;
        window.Title = "usage_kun UI CHECK - TEST DATA ONLY";
        window.ShowInTaskbar = true;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = SystemParameters.WorkArea.Left + 16;
        window.Top = SystemParameters.WorkArea.Top + 16;
    }

    private static UsageSnapshot Quota(UsageProvider provider, int? minutes) => new()
    {
        Provider = provider,
        Status = UsageStatus.Ok,
        Percent = 71,
        Used = 71,
        Limit = 100,
        Unit = "%",
        UpdatedAt = DateTimeOffset.Now,
        ResetAt = DateTimeOffset.Now.AddHours(minutes == 10080 ? 121 : 4),
        PrimaryWindowMinutes = minutes,
        Source = "TEST DATA",
        Message = "TEST DATA ONLY. No account or real usage was read."
    };

    private static T Named<T>(FrameworkElement root, string name) where T : FrameworkElement =>
        root.FindName(name) as T ?? throw new InvalidOperationException($"Control '{name}' was not found.");

    private static Button ContentButton(DependencyObject root, string content) =>
        Descendants<Button>(root).Single(button => Equals(button.Content, content));

    private static bool HasText(DependencyObject root, string text) => Descendants<TextBlock>(root).Any(block => block.Text == text);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static bool IsInsideWindow(FrameworkElement element, Window window)
    {
        var bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        return element.IsVisible && bounds.Width > 0 && bounds.Height > 0
            && bounds.Top >= 0 && bounds.Left >= 0
            && bounds.Bottom <= window.ActualHeight + 1 && bounds.Right <= window.ActualWidth + 1;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));

    private static async Task LayoutAsync(Window window)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static async Task UntilAsync(Func<bool> predicate, string operation)
    {
        var watch = Stopwatch.StartNew();
        while (!predicate())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException(operation);
            await Task.Delay(20);
        }
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        _checks++;
        Console.WriteLine("PASS " + name);
    }

    private sealed class FixtureUsageService : IUsageService
    {
        private readonly object _sync = new();
        private IReadOnlyList<UsageSnapshot> _current = [];
        private TaskCompletionSource? _nextGate;
        private bool _failNextRefresh;
        private int _callCount;
        public int CallCount { get { lock (_sync) return _callCount; } }
        public IReadOnlyList<UsageSnapshot> Current
        {
            get { lock (_sync) return _current; }
            set { lock (_sync) _current = value; }
        }

        public TaskCompletionSource PauseNextRefresh()
        {
            lock (_sync)
            {
                _nextGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return _nextGate;
            }
        }

        public void FailNextRefresh()
        {
            lock (_sync) _failNextRefresh = true;
        }

        public async Task<IReadOnlyList<UsageSnapshot>> SnapshotsAsync(DateTimeOffset now)
        {
            TaskCompletionSource? gate;
            IReadOnlyList<UsageSnapshot> snapshots;
            bool fail;
            lock (_sync)
            {
                _callCount++;
                gate = _nextGate;
                _nextGate = null;
                snapshots = _current;
                fail = _failNextRefresh;
                _failNextRefresh = false;
            }
            if (gate != null) await gate.Task;
            if (fail) throw new InvalidOperationException("TEST DATA ONLY. Synthetic refresh failure.");
            return snapshots;
        }
    }
}
