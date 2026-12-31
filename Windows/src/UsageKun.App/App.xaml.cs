using System.Windows;
using System.Windows.Threading;
using UsageKun.Core;

namespace UsageKun.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private UsageStore? _store;
    private TrayIcon? _trayIcon;
    private WidgetWindow? _widget;
    private SettingsWindow? _settings;
    private DispatcherTimer? _refreshTimer;
    private DispatcherTimer? _displayTimer;
    private PreviewSession? _preview;
    private VerifySession? _verify;
    private OfficialAntigravityService? _antigravity;

    internal static bool IsSourceCheck(string[] args) => args.Length == 1 &&
        string.Equals(args[0], "--manual-antigravity-167", StringComparison.OrdinalIgnoreCase);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (IsSourceCheck(e.Args))
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow = new AntigravitySourceWindow();
            MainWindow.Show();
            return;
        }
        if (e.Args.Length > 0 && (e.Args.Length != 1 ||
            !(e.Args[0].Equals("--preview", StringComparison.OrdinalIgnoreCase) ||
              e.Args[0].Equals("--verify", StringComparison.OrdinalIgnoreCase))))
        {
            // A typo in a diagnostic command must never start live sync.
            Shutdown(2);
            return;
        }

        var preview = e.Args.Contains("--preview", StringComparer.OrdinalIgnoreCase);
        var verify = !preview && e.Args.Contains("--verify", StringComparer.OrdinalIgnoreCase);
        // Both live modes share the same mutex. Only the fictional preview is independent.
        var mutexName = preview ? @"Local\usage_kun_preview" : @"Local\usage_kun_windows";
        _singleInstanceMutex = new Mutex(initiallyOwned: true, mutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            if (verify)
                MessageBox.Show("Quit the existing usage_kun from its tray icon before starting live verification.",
                    VerifySession.Title, MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        if (preview)
        {
            _preview = new PreviewSession();
            _store = _preview.Store;
        }
        else
        {
            var profile = new AppConfigStore();
            var configStore = profile;
            if (verify)
            {
                try
                {
                    _verify = new VerifySession(configStore);
                    configStore = _verify.Settings;
                }
                catch
                {
                    MessageBox.Show("Could not create temporary settings. Live verification stopped.",
                        VerifySession.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    Shutdown(1);
                    return;
                }
            }
            _antigravity = new OfficialAntigravityService(profile, configStore);
            var service = new CompositeUsageService(configStore, antigravityService: _antigravity);
            _store = new UsageStore(service, configStore);
            // Loading a new executable must not migrate the existing Run entry
            // or rewrite settings. Only an explicit settings change may do so.
        }
        _store.Changed += OnStoreChanged;

        _trayIcon = new TrayIcon(
            _store,
            toggleWidget: ToggleWidget,
            refresh: RefreshOrOpenSettings,
            openSettings: OpenSettings,
            quit: Shutdown,
            title: preview ? PreviewSession.Title : verify ? VerifySession.Title : "usage_kun");

        _refreshTimer = new DispatcherTimer();
        _refreshTimer.Tick += (_, _) =>
        {
            // A slow provider should not enqueue another full poll on each tick.
            _ = _store.RefreshIfIdleAsync();
        };
        ApplyRefreshInterval();

        _displayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _displayTimer.Tick += (_, _) =>
        {
            var now = DateTimeOffset.Now;
            _store.ExpireReadings(now);
            _widget?.UpdateCountdowns(now);
        };
        _displayTimer.Start();

        SyncWidgetVisibility();
        if (_store.Config.SyncApproved) _ = _store.RefreshIfIdleAsync();
        else OpenSettings();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _displayTimer?.Stop();
        _refreshTimer?.Stop();
        if (_store != null) _store.Changed -= OnStoreChanged;
        _antigravity?.Dispose();
        _trayIcon?.Dispose();
        _preview?.Dispose();
        _verify?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        ApplyRefreshInterval();
        SyncWidgetVisibility();
    }

    private void ApplyRefreshInterval()
    {
        if (_refreshTimer == null || _store == null)
        {
            return;
        }

        var interval = TimeSpan.FromMinutes(_store.Config.RefreshIntervalMinutes);
        if (_refreshTimer.Interval != interval)
        {
            _refreshTimer.Interval = interval;
        }
        if (_store.Config.SyncApproved && _preview == null) _refreshTimer.Start();
        else _refreshTimer.Stop();
    }

    private void RefreshOrOpenSettings()
    {
        if (_store?.Config.SyncApproved == true) _ = _store.RefreshAsync();
        else OpenSettings();
    }

    private void SyncWidgetVisibility()
    {
        if (_store == null)
        {
            return;
        }

        if (_store.Config.DesktopWidgetEnabled)
        {
            if (_widget == null)
            {
                _widget = new WidgetWindow(_store, OpenSettings, preview: _preview != null, verify: _verify != null);
                _widget.Closed += (_, _) => _widget = null;
                _widget.Show();
            }
        }
        else if (_widget != null)
        {
            var widget = _widget;
            _widget = null;
            widget.Close();
        }
    }

    private void ToggleWidget()
    {
        if (_store == null)
        {
            return;
        }

        var config = _store.Config.Clone();
        config.DesktopWidgetEnabled = !config.DesktopWidgetEnabled;
        _store.UpdateConfig(config);
    }

    private void OpenSettings()
    {
        if (_store == null)
        {
            return;
        }

        if (_settings == null)
        {
            _settings = new SettingsWindow(_store, manageStartup: _preview == null && _verify == null,
                preview: _preview != null, verify: _verify != null);
            _settings.Closed += (_, _) => _settings = null;
            _settings.Show();
        }

        // The settings window is independent of the meter, so it stays usable
        // when the meter is hidden from this same settings window.
        if (_settings.WindowState == WindowState.Minimized)
        {
            _settings.WindowState = WindowState.Normal;
        }
        _settings.Activate();
        _settings.Focus();
    }
}
