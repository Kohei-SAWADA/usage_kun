using System.Windows.Automation;
using UsageKun.Core;
using static UsageKun.Core.AntigravityCard;

namespace UsageKun.App;

internal sealed partial class DesktopUsageReader
{
    private sealed record GaugeProof(AutomationElement Bar, AutomationElement? RowTitle, UsageGauge Gauge);

    // Called only for an already verified visible ProgressBar inside the
    // two-heading interval. No ValuePattern, input, tooltip or help text.
    private static GaugeProof InspectProgress(AutomationElement bar, AutomationElement? rowTitle,
        int position, int pid)
    {
        var title = bar.FindFirst(TreeScope.Element, Named(Week)) != null ? GaugeTitle.Week :
            bar.FindFirst(TreeScope.Element, Named(FiveHours)) != null ? GaugeTitle.Five : GaugeTitle.Unnamed;
        GaugeProof Result(decimal? value) => new(bar, rowTitle, new(position, title, value));
        if (title == GaugeTitle.Unnamed || rowTitle == null ||
            rowTitle.Current.ControlType != ControlType.Text || rowTitle.Current.ProcessId != pid ||
            rowTitle.Current.IsOffscreen || rowTitle.Current.IsPassword ||
            rowTitle.FindFirst(TreeScope.Element, Named(title == GaugeTitle.Week ? Week : FiveHours)) == null)
            return Result(null);
        var walker = TreeWalker.RawViewWalker;
        var parent = walker.GetParent(bar);
        var rowParent = walker.GetParent(rowTitle);
        if (parent == null || rowParent == null || !Automation.Compare(parent, rowParent)) return Result(null);
        if (bar.Current.ProcessId != pid || bar.Current.ControlType != ControlType.ProgressBar ||
            bar.Current.IsPassword || bar.Current.IsOffscreen || RawGuard(bar, pid) != CardBlock.None)
            return Result(null);
        // Use the non-defaulting property accessor for all four properties.
        // Unavailable metadata or an indeterminate control must never imply zero.
        if (bar.GetCurrentPropertyValue(AutomationElement.IsRangeValuePatternAvailableProperty, true) is not true ||
            bar.GetCurrentPropertyValue(RangeValuePattern.IsReadOnlyProperty, true) is not true ||
            bar.GetCurrentPropertyValue(RangeValuePattern.MinimumProperty, true) is not double minimum || minimum != 0 ||
            bar.GetCurrentPropertyValue(RangeValuePattern.MaximumProperty, true) is not double maximum || maximum != 100 ||
            bar.GetCurrentPropertyValue(RangeValuePattern.ValueProperty, true) is not double value ||
            !double.IsFinite(value) || value is < 0 or > 100 || Math.Round(value, 3) != value)
            return Result(null);
        return Result((decimal)value);
    }

    private static bool SameProgress(IReadOnlyList<GaugeProof> first, IReadOnlyList<GaugeProof> second)
    {
        if (first.Count != second.Count) return false;
        for (int i = 0; i < first.Count; i++)
        {
            var a = first[i];
            var b = second[i];
            if (a.Gauge != b.Gauge || !Automation.Compare(a.Bar, b.Bar) ||
                (a.RowTitle == null) != (b.RowTitle == null) ||
                (a.RowTitle != null && !Automation.Compare(a.RowTitle, b.RowTitle!))) return false;
        }
        return true;
    }
}
