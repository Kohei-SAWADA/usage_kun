using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using UsageKun.Core;

namespace UsageKun.App;

internal sealed class AntigravitySourceWindow : Window
{
    private readonly ManualCliCheck _session = new();
    private readonly Button _action = new() { Content = "1   Verify file only", Padding = new Thickness(8, 7, 8, 7) };
    private readonly CheckBox _consent = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
    private readonly TextBlock _code = new()
    {
        FontFamily = new FontFamily("Consolas"), FontSize = 15, FontWeight = FontWeights.Bold,
        Margin = new Thickness(0, 12, 0, 12), Text = "READY", TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _help = new()
    {
        Text = "Check the installed file against the reviewed SHA-512. This step does not start the CLI or use your account.",
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
    };
    private const string Notice = "The CLI may contact Google, refresh an existing session and write its own logs or cache. " +
        "Cancel any sign-in prompt. No automatic retries.";
    private int _step = 1;
    private bool _busy, _closed;

    internal AntigravitySourceWindow()
    {
        Title = "usage_kun · MANUAL ONLY";
        Width = 495;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.Height;
        var layout = new StackPanel { Margin = new Thickness(20) };
        layout.Children.Add(new TextBlock
            { Text = "Antigravity CLI 1.6.7   ·   Windows x64", FontSize = 16, FontWeight = FontWeights.Bold });
        layout.Children.Add(_help);
        layout.Children.Add(_code);
        layout.Children.Add(_consent);
        layout.Children.Add(_action);
        Content = layout;
        _action.Click += RunStep;
        _consent.Checked += (_, _) => _action.IsEnabled = !_busy && _step is 2 or 3;
        _consent.Unchecked += (_, _) => _action.IsEnabled = false;
        Closed += (_, _) => { _closed = true; _session.Dispose(); };
    }

    private async void RunStep(object sender, RoutedEventArgs args)
    {
        var approved = _consent.IsChecked == true;
        if (_busy || _closed || _step is < 1 or > 3 || (_step != 1 && !approved)) return;
        _busy = true;
        _action.IsEnabled = false;
        _consent.IsChecked = false;
        _consent.Visibility = Visibility.Collapsed;
        _code.Text = "CHECKING";
        ManualCliCheck.Result result;
        try
        {
            result = _step switch
            {
                1 => await _session.VerifyFileAsync(),
                2 => await _session.CheckStatusAsync(approved),
                _ => await _session.ReadQuotaAsync(approved)
            };
        }
        catch { result = new("D05"); }
        if (_closed) return;
        _busy = false;
        _code.Text = result.Code + QuotaLines(result.Quota);
        if (_step == 1 && result.Code == "V00")
        {
            _step = 2;
            _help.Text = "File verified. Optional session check runs agy login --status once. " + Notice;
            _consent.Content = "Allow one CLI session check";
            _action.Content = "2   Check status once";
            _consent.Visibility = Visibility.Visible;
        }
        else if (_step == 2 && result.Code == "S00")
        {
            _step = 3;
            _help.Text = "Session reported. Account and plan are unverified. Optional query runs agy usage --json once. " + Notice;
            _consent.Content = "Allow one CLI quota request";
            _action.Content = "3   Fetch usage once";
            _consent.Visibility = Visibility.Visible;
        }
        else
        {
            _step = 4;
            _help.Text = "Check finished. Close this window to end the session. No further requests will run.";
            _action.Visibility = Visibility.Collapsed;
        }
    }

    internal static string QuotaLines(UsageSnapshot? quota)
    {
        if (quota == null) return "";
        static string Row(string label, double? left, DateTimeOffset? reset)
        {
            if (left is not double value || !double.IsFinite(value) || value < 0 || value > 100)
                return "\n" + label + "  unknown";
            var at = reset?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) ?? "unknown";
            return FormattableString.Invariant($"\n{label}  {Format.CliPercent(value)} left   {Format.CliPercent(100 - value)} used\n    reset {at}");
        }
        return Row("5H", quota.Percent, quota.ResetAt) +
            Row("1W", quota.Weekly?.PercentLeft, quota.Weekly?.ResetAt);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.CompositionTarget is { } target)
            target.RenderMode = RenderMode.SoftwareOnly;
    }
}
