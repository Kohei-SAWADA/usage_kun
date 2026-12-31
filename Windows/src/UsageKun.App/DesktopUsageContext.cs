using System.Windows.Automation;
using UsageKun.Core;

namespace UsageKun.App;

internal sealed partial class DesktopUsageReader
{
    // A node is retained for identity comparison within a single read only.
    // No accessible names, window IDs or dynamic values enter diagnostic codes.
    private readonly record struct Marker(AutomationElement? Node, CardEvidence Kind, CardBlock Denied = CardBlock.None)
    {
        internal static Marker Refuse(CardBlock block) => new(null, default, block);
    }

    private static Marker ResolveMarker(AutomationElement scope, bool dialog, Condition context,
        Condition visible, int pid, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!dialog)
            return new(FindUsageMarker(scope, context, pid, cancellation), CardEvidence.Standard);

        // The caller proved this is a single, visible, HWND-less dialog within
        // the verified Desktop process. Never look outside it for corroboration.
        var section = new OrCondition(Named("Usage"), Named("Models & Usage"), Named("Models and Usage"));
        if (scope.FindFirst(TreeScope.Element, new AndCondition(visible, section)) != null)
            return new(scope, CardEvidence.DialogTitle);

        var accepted = scope.FindAll(TreeScope.Descendants, context);
        if (accepted.Count > 12) return Marker.Refuse(CardBlock.MarkerCount);
        bool rejectedPath = false;
        foreach (AutomationElement candidate in accepted)
        {
            var type = candidate.Current.ControlType;
            // Validate selectable items only in the separate navigation rule.
            if (type != ControlType.Text && type != ControlType.Header && type != ControlType.Group) continue;
            if (CheckPath(candidate, scope, pid, cancellation, out var nested, marker: true) == CardBlock.None &&
                nested == null) return new(candidate, CardEvidence.Standard);
            rejectedPath = true;
        }

        // Navigation can be a button with no SelectionItem provider. It is
        // never sufficient by itself. Require the isolated two-limit card and
        // prove this control is outside that card again before returning.
        var navigation = scope.FindAll(TreeScope.Descendants, new AndCondition(visible, section,
            new OrCondition(TypeIs(ControlType.Button), TypeIs(ControlType.TabItem), TypeIs(ControlType.ListItem))));
        if (navigation.Count > 1) return Marker.Refuse(CardBlock.MarkerCount);
        if (navigation.Count == 1)
        {
            var item = navigation[0];
            if (CheckPath(item, scope, pid, cancellation, out var nested, marker: true) != CardBlock.None ||
                nested != null) return Marker.Refuse(CardBlock.MarkerPath);
            var selectable = item.GetCurrentPropertyValue(AutomationElement.IsSelectionItemPatternAvailableProperty, true) is true;
            var selected = selectable && item.GetCurrentPropertyValue(SelectionItemPattern.IsSelectedProperty, true) is true;
            if (!CardSafety.AllowNavigation(item.Current.IsEnabled, item.Current.ControlType == ControlType.Button,
                selectable, selected)) return Marker.Refuse(CardBlock.InactiveSection);
            return new(item, CardEvidence.Navigation);
        }

        // A second model heading is independent evidence only. Never read
        // percentages or countdowns belonging to that group.
        var peers = scope.FindAll(TreeScope.Descendants, new AndCondition(visible,
            new OrCondition(TypeIs(ControlType.Text), TypeIs(ControlType.Header)),
            new OrCondition(Named("Claude and GPT Models"), Named("Claude & GPT Models"))));
        if (peers.Count > 1) return Marker.Refuse(CardBlock.MarkerCount);
        if (peers.Count == 1)
        {
            var peer = peers[0];
            if (CheckPath(peer, scope, pid, cancellation, out var nested, marker: true) != CardBlock.None ||
                nested != null) return Marker.Refuse(CardBlock.MarkerPath);
            return new(peer, CardEvidence.OtherGroup);
        }
        if (rejectedPath) return Marker.Refuse(CardBlock.MarkerPath);
        if (scope.FindFirst(TreeScope.Descendants, new AndCondition(visible, section)) != null)
            return Marker.Refuse(CardBlock.MarkerRole);

        // Exact static row titles alone are diagnostic evidence only. Query
        // two fixed predicates without retrieving arbitrary text or values.
        bool HasTitle(string value) => scope.FindFirst(TreeScope.Descendants,
            new AndCondition(visible, TypeIs(ControlType.Text), Named(value))) != null;
        return Marker.Refuse(HasTitle(AntigravityCard.Week) && HasTitle(AntigravityCard.FiveHours)
            ? CardBlock.DialogContext : CardBlock.NoDialogMarkers);
    }
}
