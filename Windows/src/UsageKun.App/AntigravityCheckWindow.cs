using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using UsageKun.Core;

namespace UsageKun.App;

/// Manual, local-only check. Has no UsageStore, timer, tray, startup
/// registration, settings save path, official provider or RPC client.
internal sealed class AntigravityCheckWindow : Window
{
    private readonly AntigravityCardProbe _probe = new(new AppConfigStore(), new DesktopUsageReader());
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _details = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) };
    private readonly Button _check = new() { Content = "Check visible card in 3 seconds", Padding = new Thickness(8, 5, 8, 5) };

    internal AntigravityCheckWindow()
    {
        Title = "usage_kun · Antigravity local check";
        Width = 390;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.WorkArea.Left + 12;
        Top = SystemParameters.WorkArea.Top + 20;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = "Antigravity Desktop  ·  LOCAL ONLY", FontSize = 16, FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Open Settings > Usage. Keep Gemini Models and both limits visible. " +
                "This manual check does not contact providers or change settings.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16)
        });
        panel.Children.Add(_status);
        panel.Children.Add(_details);
        panel.Children.Add(_check);
        Content = panel;
        _status.Text = "Ready";
        _check.Click += async (_, _) => await RunCheckAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.CompositionTarget is { } target)
            target.RenderMode = RenderMode.SoftwareOnly;
    }

    private async Task RunCheckAsync()
    {
        _check.IsEnabled = false;
        _status.Text = "Switch to Antigravity now…";
        _details.Text = "";
        try
        {
            await Task.Delay(3000);
            if (!IsVisible) return;
            _status.Text = "Checking the visible card…";
            var report = await _probe.CheckAsync();
            var availability = report.Code == "D00" ? "" : $"   ·   {AntigravityLocations.Check()}";
            _status.Text = $"{report.Code}{availability}   ·   {DateTime.Now:HH:mm:ss}";
            _details.Text = report.Forms == default ? report.Hint : $"{report.Forms}\n{report.Hint}";
            if (report.Reading is { } snapshot)
                _details.Text += "\n\n" + Line("5H", snapshot.Percent, snapshot.ResetAt) +
                    "\n" + Line("1W", snapshot.Weekly?.PercentLeft, snapshot.Weekly?.ResetAt);
        }
        catch { _status.Text = "U12   ·   Local check unavailable"; _details.Text = ""; }
        finally { _check.IsEnabled = true; }
    }

    private static string Line(string title, double? left, DateTimeOffset? reset)
    {
        var when = reset is { } at ? $"~{at.ToLocalTime():yyyy-MM-dd HH:mm}" : "unknown";
        return $"{title}   {Format.Percent(left, true)} left   {Format.Percent(100 - left, true)} used\nReset   {when}\n";
    }
}
