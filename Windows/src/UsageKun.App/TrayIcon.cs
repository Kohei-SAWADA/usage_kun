using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using UsageKun.Core;

namespace UsageKun.App;

/// System tray residency: the Windows counterpart of the macOS menu bar item.
/// The icon is drawn at runtime as a small vertical meter of the most
/// constrained remaining percent, tinted with the overall status color.
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly UsageStore _store;
    private readonly string _title;
    private readonly Action _toggleWidget;
    private readonly ToolStripMenuItem _toggleWidgetItem;
    private readonly ToolStripMenuItem _refreshItem;
    private Icon? _currentIcon;
    private (double? Percent, UsageStatus Status) _renderedMeter;

    public TrayIcon(UsageStore store, Action toggleWidget, Action refresh, Action openSettings, Action quit,
        string title = "usage_kun")
    {
        _store = store;
        _title = title;
        _toggleWidget = toggleWidget;

        var menu = new ContextMenuStrip();
        _toggleWidgetItem = new ToolStripMenuItem("Show usage meter", null, (_, _) => toggleWidget());
        menu.Items.Add(_toggleWidgetItem);
        _refreshItem = new ToolStripMenuItem("Refresh now", null, (_, _) => refresh());
        menu.Items.Add(_refreshItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings...", null, (_, _) => openSettings()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"Quit {title}", null, (_, _) => quit()));
        menu.Opening += (_, _) =>
        {
            _toggleWidgetItem.Text = _store.Config.DesktopWidgetEnabled
                ? "Hide usage meter"
                : "Show usage meter";
        };

        _notifyIcon = new NotifyIcon
        {
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.MouseUp += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
            {
                _toggleWidget();
            }
        };

        _store.Changed += OnStoreChanged;
        Update();
    }

    private void OnStoreChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        var entries = _store.TrayEntries;
        _refreshItem.Enabled = !_store.IsRefreshing;
        _refreshItem.Text = _store.IsRefreshing ? "Refreshing…" : "Refresh now";
        _notifyIcon.Text = TooltipText(entries, _store.IsRefreshing, _title);

        // Refresh state and presentation changes often affect only the tooltip.
        // Avoid allocating another bitmap and native icon for the same reading.
        var meter = (Percent: _store.MostConstrainedPercent, Status: _store.OverallStatus);
        if (_currentIcon != null && meter == _renderedMeter) return;
        var previousIcon = _currentIcon;
        _currentIcon = DrawMeterIcon(meter.Percent, meter.Status);
        _renderedMeter = meter;
        _notifyIcon.Icon = _currentIcon;
        previousIcon?.Dispose();
    }

    private static Icon DrawMeterIcon(double? percentLeft, UsageStatus status)
    {
        const int size = 32;
        const int barWidth = 16;
        const int barHeight = 28;
        var barLeft = (size - barWidth) / 2;
        var barTop = (size - barHeight) / 2;

        var (r, g, b) = status.Tint();
        var tint = Color.FromArgb(r, g, b);

        using var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var trackPath = RoundedRect(new Rectangle(barLeft, barTop, barWidth, barHeight), 5);
            using (var trackBrush = new SolidBrush(Color.FromArgb(88, tint)))
            {
                graphics.FillPath(trackBrush, trackPath);
            }

            if (percentLeft is { } percent && double.IsFinite(percent) && percent is >= 0 and <= 100)
            {
                var fillHeight = MeterFillHeight(percent, barHeight);
                if (fillHeight >= 3)
                {
                    var fillRect = new Rectangle(barLeft, barTop + (barHeight - fillHeight), barWidth, fillHeight);
                    using var fillPath = RoundedRect(fillRect, 5);
                    using var fillBrush = new SolidBrush(tint);
                    graphics.FillPath(fillBrush, fillPath);
                }
            }
            else
            {
                // One unknown window makes the combined level unknown.
                using var font = new Font("Segoe UI", 21, FontStyle.Bold, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(tint);
                using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                graphics.DrawString("?", font, brush, new RectangleF(0, 0, size, size), centered);
            }

            using var borderPen = new Pen(Color.FromArgb(200, tint), 1.6f);
            graphics.DrawPath(borderPen, trackPath);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var fromHandle = Icon.FromHandle(handle);
            return (Icon)fromHandle.Clone();
        }
        finally
        {
            // GetHicon allocates an unmanaged icon that Icon.FromHandle does not own.
            DestroyIcon(handle);
        }
    }

    internal static string TooltipText(IReadOnlyList<TrayEntry> entries, bool refreshing, string title = "usage_kun")
    {
        var lines = new List<string> { refreshing ? title + " · updating" : title };
        foreach (var entry in entries)
        {
            if (entry.PercentLeft is { } left && Format.IsValidPercent(left))
            {
                // PercentDisplay already marks an approximate value once.
                var source = entry.Origin switch
                {
                    TrayOrigin.OfficialCli => " · CLI",
                    TrayOrigin.UsageScreen => " · Usage screen",
                    TrayOrigin.LocalLogs => " · local logs",
                    _ => ""
                };
                lines.Add($"{entry.Mark} {entry.PercentDisplay} left{source}");
            }
            else
                lines.Add($"{entry.Mark} -- · {(entry.Status == UsageStatus.Error ? "Error" : "Unknown")}");
        }

        if (entries.Count == 0)
            lines.Add("Choose providers in Settings");
        // NotifyIcon.Text accepts at most 127 characters.
        var text = string.Join("\n", lines);
        return text.Length <= 127 ? text : text[..127];
    }

    internal static int MeterFillHeight(double percent, int barHeight)
    {
        // A tray icon has few pixels. Reserve a full bar for an exact 100% so
        // a rounded pixel cannot imply that a partially used quota is full.
        var height = (int)Math.Round(barHeight * percent / 100);
        return percent < 100 ? Math.Min(height, barHeight - 1) : barHeight;
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));

        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _store.Changed -= OnStoreChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
    }
}
