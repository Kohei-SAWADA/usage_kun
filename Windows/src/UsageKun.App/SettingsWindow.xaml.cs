using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using UsageKun.Core;

namespace UsageKun.App;

public partial class SettingsWindow : Window
{
    private static readonly int[] IntervalChoices = [1, 2, 5, 10, 15, 30, 60];

    private readonly UsageStore _store;
    private readonly bool _manageStartup;
    private readonly bool _preview;

    public SettingsWindow(UsageStore store) : this(store, manageStartup: true) { }

    // The isolated UI checks must not read or change the user's startup entry.
    internal SettingsWindow(UsageStore store, bool manageStartup, bool preview = false, bool verify = false)
    {
        _store = store;
        _preview = preview;
        _manageStartup = manageStartup && !preview && !verify;
        InitializeComponent();
        MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height - 48);
        MaxWidth = Math.Max(280, SystemParameters.WorkArea.Width - 32);

        var config = _store.Config;
        Topmost = config.AlwaysOnTop;
        ClaudeProviderCheck.IsChecked = config.ClaudeProviderEnabled;
        CodexProviderCheck.IsChecked = config.CodexProviderEnabled;
        AntigravityProviderCheck.IsChecked = config.AntigravityProviderEnabled;
        LocalLogCheck.IsChecked = config.LocalLogEnabled;
        ClaudeOfficialCheck.IsChecked = config.ClaudeOfficialUsageEnabled;
        CodexOfficialCheck.IsChecked = config.CodexOfficialUsageEnabled;
        AntigravityUsageCheck.IsChecked = config.AntigravityUsageEnabled;
        UpdateSyncApprovalDisplay();
        DesktopWidgetCheck.IsChecked = config.DesktopWidgetEnabled;
        AlwaysOnTopCheck.IsChecked = config.AlwaysOnTop;
        LaunchAtLoginCheck.IsChecked = config.LaunchAtLoginEnabled;
        LaunchAtLoginCheck.IsEnabled = _manageStartup;
        StartupStatusText.Text = _manageStartup ? LaunchAtLogin.StatusMessage() : "Disabled in test mode.";
        var assembly = typeof(SettingsWindow).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
            ?? assembly.GetName().Version?.ToString(3);
        ConfigPathText.Text = $"usage_kun {version} · Windows\nSettings file: %APPDATA%\\usage_kun\\config.json";
        if (_preview)
        {
            Title = PreviewSession.Title + " · Settings";
            ConfigPathText.Text = $"usage_kun {version} · TEST DATA\nTemporary settings are discarded on exit.";
            SyncSourcesPanel.IsEnabled = false;
            RefreshIntervalCombo.IsEnabled = false;
        }
        else if (verify)
        {
            Title = VerifySession.Title + " · Settings";
            ConfigPathText.Text = $"usage_kun {version} · LIVE VERIFY\nLive usage with temporary settings. Changes last only until exit.";
            StartupStatusText.Text = "Live verification leaves Windows startup unchanged.";
        }

        foreach (var minutes in IntervalChoices)
        {
            RefreshIntervalCombo.Items.Add(minutes);
        }
        RefreshIntervalCombo.SelectedItem = IntervalChoices.Contains(config.RefreshIntervalMinutes)
            ? config.RefreshIntervalMinutes
            : 5;
        _store.Changed += OnStoreChanged;
        Closed += (_, _) => _store.Changed -= OnStoreChanged;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Some remote displays show a blank opaque window even while the layered
        // meter is visible. Keep this fallback local to each Settings HWND.
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        if (source?.CompositionTarget is { } target)
            target.RenderMode = RenderMode.SoftwareOnly;
    }

    private void OnStoreChanged(object? sender, EventArgs e) => UpdateSyncApprovalDisplay();

    private void UpdateSyncApprovalDisplay()
    {
        if (_preview)
        {
            StartSyncButton.Visibility = Visibility.Collapsed;
            SyncApprovalHelpText.Text = "Preview uses fictional data. No accounts or logs are read. Click Refresh to cycle through the examples.";
            return;
        }
        // Leave unsaved source choices alone when a timer discovers lost approval.
        StartSyncButton.Visibility = _store.Config.SyncApproved ? Visibility.Collapsed : Visibility.Visible;
        SyncApprovalHelpText.Text = _store.Config.SyncApproved
            ? "Sync has been started. Only selected sources and providers are read."
            : "Sync is paused. Review the selected sources, then choose Start sync to allow local log reads, " +
                "existing CLI sign-in reads, and usage requests. Save keeps sync paused.";
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveSettings(startSync: false);

    private void OnStartSyncClick(object sender, RoutedEventArgs e) => SaveSettings(startSync: true);

    private void SaveSettings(bool startSync)
    {
        var config = _store.Config.Clone();
        config.ClaudeProviderEnabled = ClaudeProviderCheck.IsChecked == true;
        config.CodexProviderEnabled = CodexProviderCheck.IsChecked == true;
        config.AntigravityProviderEnabled = AntigravityProviderCheck.IsChecked == true;
        config.LocalLogEnabled = LocalLogCheck.IsChecked == true;
        config.ClaudeOfficialUsageEnabled = ClaudeOfficialCheck.IsChecked == true;
        config.CodexOfficialUsageEnabled = CodexOfficialCheck.IsChecked == true;
        config.AntigravityUsageEnabled = AntigravityUsageCheck.IsChecked == true;
        config.DesktopWidgetEnabled = DesktopWidgetCheck.IsChecked == true;
        config.AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true;
        if (_manageStartup) config.LaunchAtLoginEnabled = LaunchAtLoginCheck.IsChecked == true;
        var startupChanged = _manageStartup && config.LaunchAtLoginEnabled != _store.Config.LaunchAtLoginEnabled;
        if (startupChanged) config.LaunchAtLoginInitialized = true;
        config.RefreshIntervalMinutes = RefreshIntervalCombo.SelectedItem is int minutes ? minutes : 5;

        if (startSync) _store.StartSync(config);
        else _store.UpdateConfig(config);
        if (_store.LastErrorMessage is { } error)
        {
            SaveErrorText.Text = error;
            SaveErrorText.Visibility = Visibility.Visible;
            return;
        }
        if (startupChanged)
        {
            LaunchAtLogin.Apply(config.LaunchAtLoginEnabled);
            StartupStatusText.Text = LaunchAtLogin.StatusMessage();
            if (LaunchAtLogin.LastError != null || StartupStatusText.Text.StartsWith("Disabled by Windows")) return;
        }
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
