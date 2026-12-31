using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using UsageKun.Core;

namespace UsageKun.App;

public partial class WidgetWindow : Window
{
    private static readonly Brush TextPrimaryBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE0, 0xFF, 0xEB)));
    private static readonly Brush TextMutedBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8F, 0xBD, 0x9C)));
    private static readonly Brush TextFaintBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x59, 0x80, 0x63)));
    private static readonly Brush BarTrackBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x75, 0x2E, 0x52, 0x3D)));
    private static readonly Brush RowBackgroundBrush = Frozen(new SolidColorBrush(Color.FromArgb(0xB8, 0x08, 0x0F, 0x0B)));

    private readonly UsageStore _store;
    private readonly Action _openSettings;
    private readonly List<(TextBlock Label, DateTimeOffset ResetAt, bool FromUsageScreen)> _countdowns = [];
    private IReadOnlyList<UsageSnapshot>? _renderedSnapshots;

    public WidgetWindow(UsageStore store, Action openSettings, bool preview = false, bool verify = false)
    {
        _store = store;
        _openSettings = openSettings;
        InitializeComponent();
        if (preview)
        {
            Title = PreviewSession.Title;
            MeterTitle.Text = "usage · TEST DATA";
            MeterTitle.FontSize = 13;
        }
        else if (verify)
        {
            Title = VerifySession.Title;
            MeterTitle.Text = "usage · LIVE VERIFY";
            MeterTitle.FontSize = 12;
        }
        MaxHeight = Math.Max(120, SystemParameters.WorkArea.Height - 48);
        MaxWidth = Math.Max(200, SystemParameters.WorkArea.Width - 32);

        RestorePosition();
        SizeChanged += (_, _) => KeepOnScreen();
        _store.Changed += OnStoreChanged;
        Closed += (_, _) => _store.Changed -= OnStoreChanged;
        Render();
    }

    private void OnStoreChanged(object? sender, EventArgs e) => Render();

    private void RestorePosition()
    {
        var config = _store.Config;
        // Default to the top-left corner, mirroring the macOS pinned meter.
        var left = config.WidgetPositionX ?? SystemParameters.VirtualScreenLeft + 24;
        var top = config.WidgetPositionY ?? SystemParameters.VirtualScreenTop + 24;

        Left = Clamp(left, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width);
        Top = Clamp(top, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80);
    }

    private static double Clamp(double value, double minimum, double maximum) =>
        Math.Min(Math.Max(value, minimum), Math.Max(minimum, maximum));

    private void KeepOnScreen()
    {
        // Adding providers or an unavailable-data explanation can grow the
        // meter. Keep its footer reachable without losing the saved position.
        Left = Clamp(Left, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - ActualWidth);
        Top = Clamp(Top, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - ActualHeight - 48);
    }

    private void OnDragPanel(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        e.Handled = true;
        DragMove();
        _store.SaveWidgetPosition(Left, Top);
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_store.IsRefreshing) return;
        if (_store.Config.SyncApproved) _ = _store.RefreshAsync();
        else _openSettings();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _openSettings();
    }

    private void OnHideClick(object sender, RoutedEventArgs e)
    {
        var config = _store.Config.Clone();
        config.DesktopWidgetEnabled = false;
        _store.UpdateConfig(config);
    }

    private void Render()
    {
        Topmost = _store.Config.AlwaysOnTop;
        ActionLabel.Text = _store.IsRefreshing
            ? "UPDATING"
            : _store.OverallStatus == UsageStatus.Unknown
              && _store.Snapshots.Any(snapshot => snapshot.Provider == UsageProvider.Antigravity && snapshot.Status == UsageStatus.Unknown)
                ? "CHECK"
                : NextActionLabel(_store.OverallStatus).ToUpperInvariant();
        ActionLabel.Foreground = TintBrush(_store.OverallStatus);
        RefreshMenuItem.IsEnabled = RefreshButton.IsEnabled = !_store.IsRefreshing;
        RefreshButton.Content = _store.IsRefreshing ? "…" : "⟳";
        RefreshButton.ToolTip = _store.IsRefreshing ? "Refreshing usage…" :
            _store.Config.SyncApproved ? "Refresh now" : "Open Settings to start sync";
        var incomplete = _store.TrayEntries.Any(entry => entry.PercentLeft == null);
        UpdatedText.Text = _store.IsRefreshing
            ? "REFRESHING…"
            : _store.UpdatedAt is { } updated ? $"{(incomplete ? "CHECKED" : "UPDATED")} {updated.ToLocalTime():HH:mm:ss}" : "WAITING FOR USAGE";
        UpdatedText.ToolTip = "Latest check across providers. Hover over a provider for its own time.";
        ErrorText.Text = _store.LastErrorMessage;
        ErrorText.Visibility = string.IsNullOrEmpty(_store.LastErrorMessage) ? Visibility.Collapsed : Visibility.Visible;

        // The refresh-start event changes the controls, not the previous readings.
        if (_store.IsRefreshing && _store.Snapshots.Count > 0 && ReferenceEquals(_renderedSnapshots, _store.Snapshots))
            return;
        _renderedSnapshots = _store.Snapshots;
        _countdowns.Clear();
        RowsPanel.Children.Clear();
        var first = true;
        foreach (var snapshot in DisplaySnapshots())
        {
            var row = BuildRow(snapshot);
            row.Margin = new Thickness(0, first ? 0 : 11, 0, 0);
            RowsPanel.Children.Add(row);
            first = false;
        }

        if (first)
        {
            RowsPanel.Children.Add(new TextBlock
            {
                Text = _store.IsRefreshing ? "Loading usage…" : "No providers selected. Open Settings to choose a provider.",
                FontSize = 11,
                Foreground = TextMutedBrush,
                TextWrapping = TextWrapping.Wrap
            });
        }
    }

    /// Same provider ordering and visibility rules as the macOS desktop meter.
    private IEnumerable<UsageSnapshot> DisplaySnapshots() =>
        UsageProviderInfo.DisplayOrder.Where(_store.Config.IsProviderEnabled)
            .Select(provider => _store.Snapshots.FirstOrDefault(snapshot => snapshot.Provider == provider))
            .OfType<UsageSnapshot>();

    private static string NextActionLabel(UsageStatus status) => status switch
    {
        UsageStatus.Ok => "Go",
        UsageStatus.Warning => "Go light",
        UsageStatus.Critical => "Hold off",
        UsageStatus.Unknown => "Setup",
        UsageStatus.Error => "Check",
        _ => "Setup"
    };

    private FrameworkElement BuildRow(UsageSnapshot snapshot)
    {
        var accent = AccentBrush(snapshot.Provider);
        var accentColor = ((SolidColorBrush)accent).Color;
        var antigravity = snapshot.Provider == UsageProvider.Antigravity;
        var hasReading = snapshot.Percent != null || snapshot.Weekly?.PercentLeft != null;
        var officialCli = snapshot.IsOfficialCli;
        var cliReceipt = officialCli && hasReading ? $"Received {LocalInstant(snapshot.UpdatedAt)}" : null;
        var subtitle = snapshot.LocalLabel is { } label
            ? $"{snapshot.PrimaryWindowTitle} · {label.ToUpperInvariant()}"
            : $"{snapshot.PrimaryWindowTitle} PRIMARY";
        if (officialCli)
        {
            subtitle = $"{snapshot.PrimaryWindowLabel} · CLI";
            if (hasReading) subtitle += " · " + snapshot.UpdatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }

        var rows = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };

        var chip = new Border
        {
            Width = 25,
            Height = 25,
            CornerRadius = new CornerRadius(6),
            Background = Frozen(new SolidColorBrush(WithAlpha(accentColor, 0x29))),
            BorderBrush = Frozen(new SolidColorBrush(WithAlpha(accentColor, 0x6B))),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = snapshot.Provider.Mark(),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 13,
                FontWeight = FontWeights.Black,
                Foreground = accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        DockPanel.SetDock(chip, Dock.Left);
        header.Children.Add(chip);

        var percentText = new TextBlock
        {
            Text = snapshot.PercentDisplay,
            FontSize = 18,
            FontWeight = FontWeights.Black,
            Foreground = accent,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        DockPanel.SetDock(percentText, Dock.Right);
        header.Children.Add(percentText);

        var titles = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = snapshot.Provider.DisplayName(),
            FontSize = 12,
            FontWeight = FontWeights.Black,
            Foreground = TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titles.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 8,
            FontWeight = FontWeights.Black,
            Foreground = officialCli || snapshot.LocalLabel != null ? TextPrimaryBrush : TextFaintBrush,
            Margin = new Thickness(0, 2, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        header.Children.Add(titles);

        rows.Children.Add(header);
        // The two CLI windows are independent. Show a missing limit explicitly
        // and leave the provider's explanation below the rows.
        rows.Children.Add(LimitLine(
            snapshot.PrimaryWindowLabel,
            snapshot.Percent,
            snapshot.PercentDisplay,
            snapshot.ResetAt,
            antigravity ? "Unknown" : snapshot.UsedDisplay,
            accentColor,
            barHeight: 8,
            isPrimary: true,
            fromUsageScreen: snapshot.IsUsageScreen,
            cliReceipt: cliReceipt));

        var weekly = snapshot.Weekly ?? (officialCli ? new UsageWindow(null, null) : null);
        if (weekly != null)
        {
            var weeklyLine = LimitLine(
                "1w",
                weekly.PercentLeft,
                snapshot.WeeklyPercentDisplay,
                weekly.ResetAt,
                antigravity ? "Unknown" : weekly.Detail,
                accentColor,
                barHeight: 4,
                isPrimary: false,
                fromUsageScreen: snapshot.IsUsageScreen,
                cliReceipt: cliReceipt);
            weeklyLine.Margin = new Thickness(0, 7, 0, 0);
            rows.Children.Add(weeklyLine);
        }

        if ((snapshot.Percent == null || (officialCli && weekly?.PercentLeft == null) ||
             snapshot.Status is UsageStatus.Unknown or UsageStatus.Error)
            && !string.IsNullOrWhiteSpace(snapshot.Message))
        {
            rows.Children.Add(new TextBlock
            {
                Text = snapshot.Message,
                FontSize = 11,
                Foreground = TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            });
        }

        var sourceNote = officialCli ? " · CLI" :
            snapshot.LocalLabel == null ? "" : $" · {snapshot.LocalLabel} · Not official";
        var heading = $"{snapshot.PrimaryMetricTitle} {snapshot.PercentDisplay}{sourceNote}";
        var timing = cliReceipt ?? $"{(hasReading ? "Updated" : "Checked")} {snapshot.UpdatedAt.ToLocalTime():HH:mm:ss}";
        var result = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = RowBackgroundBrush,
            BorderBrush = Frozen(new SolidColorBrush(WithAlpha(accentColor, 0x2E))),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Child = rows,
            ToolTip = $"{heading}\n{snapshot.Message}\nSource: {snapshot.Source}\n{timing}"
        };
        AutomationProperties.SetName(result, heading);
        return result;
    }

    internal void UpdateCountdowns(DateTimeOffset now)
    {
        foreach (var (label, resetAt, fromUsageScreen) in _countdowns)
            label.Text = Format.WidgetReset(resetAt, now, fromUsageScreen);
    }

    private static string LocalInstant(DateTimeOffset value) =>
        value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);

    private FrameworkElement LimitLine(
        string title,
        double? percent,
        string percentDisplay,
        DateTimeOffset? resetAt,
        string? detail,
        Color accentColor,
        double barHeight,
        bool isPrimary,
        bool fromUsageScreen,
        string? cliReceipt)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(title.Length > 3 ? 35 : 22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleText = new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontFamily = new FontFamily("Consolas"),
            FontSize = isPrimary ? 10 : 8,
            FontWeight = FontWeights.Black,
            Foreground = isPrimary ? TextMutedBrush : TextFaintBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(titleText, 0);
        grid.Children.Add(titleText);

        if (percent is { } percentValue && double.IsFinite(percentValue) && percentValue is >= 0 and <= 100)
        {
            var approximate = percentDisplay.StartsWith('~');
            var used = cliReceipt != null ? Format.CliPercent(100 - percentValue) : Format.Percent(100 - percentValue, approximate);
            var resetDetail = resetAt is not { } at ? "Unknown" : cliReceipt != null ? LocalInstant(at)
                : $"{(approximate ? "About " : "")}{at.ToLocalTime():yyyy-MM-dd HH:mm zzz}";
            grid.ToolTip = $"{title.ToUpperInvariant()} · {percentDisplay} left · {used} used\nReset: {resetDetail}" +
                (cliReceipt == null ? "" : $"\nCLI · {cliReceipt}");
            var bar = Bar(percentValue, accentColor, barHeight, muted: !isPrimary);
            Grid.SetColumn(bar, 1);
            grid.Children.Add(bar);

            var percentText = new TextBlock
            {
                Text = percentDisplay,
                FontFamily = new FontFamily("Consolas"),
                FontSize = isPrimary ? 11 : 9,
                FontWeight = FontWeights.Black,
                Foreground = isPrimary ? TextPrimaryBrush : TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
                MinWidth = 36,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(percentText, 2);
            grid.Children.Add(percentText);

            var resetText = new TextBlock
            {
                Text = Format.WidgetReset(resetAt, DateTimeOffset.Now, fromUsageScreen),
                FontFamily = new FontFamily("Consolas"),
                FontSize = isPrimary ? 10 : 9,
                FontWeight = FontWeights.Bold,
                Foreground = TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
                MinWidth = 48,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(resetText, 3);
            grid.Children.Add(resetText);
            if (resetAt is { } date) _countdowns.Add((resetText, date, fromUsageScreen));
        }
        else
        {
            var detailText = new TextBlock
            {
                Text = (detail ?? "Unknown").ToUpperInvariant(),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(detailText, 1);
            Grid.SetColumnSpan(detailText, 3);
            grid.Children.Add(detailText);
        }

        return grid;
    }

    private static FrameworkElement Bar(double percent, Color accentColor, double height, bool muted)
    {
        var clamped = Math.Min(Math.Max(percent, 0), 100);

        var track = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2),
            Background = muted
                ? Frozen(new SolidColorBrush(Color.FromArgb(0x3F, 0x2E, 0x52, 0x3D)))
                : BarTrackBrush,
            VerticalAlignment = VerticalAlignment.Center
        };

        var fill = new Grid();
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(clamped, GridUnitType.Star) });
        fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - clamped, GridUnitType.Star) });

        var level = new Border
        {
            CornerRadius = new CornerRadius(height / 2),
            Background = Frozen(new SolidColorBrush(WithAlpha(accentColor, muted ? (byte)0xA8 : (byte)0xFF))),
            MinWidth = clamped > 0 ? Math.Min(height, 2) : 0,
            Visibility = clamped > 0 ? Visibility.Visible : Visibility.Collapsed
        };
        Grid.SetColumn(level, 0);
        fill.Children.Add(level);

        track.Child = fill;
        return track;
    }

    private static Brush AccentBrush(UsageProvider provider)
    {
        var (r, g, b) = provider.Accent();
        return Frozen(new SolidColorBrush(Color.FromRgb(r, g, b)));
    }

    private static Brush TintBrush(UsageStatus status)
    {
        var (r, g, b) = status.Tint();
        return Frozen(new SolidColorBrush(Color.FromRgb(r, g, b)));
    }

    private static Color WithAlpha(Color color, byte alpha) =>
        Color.FromArgb(alpha, color.R, color.G, color.B);

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
