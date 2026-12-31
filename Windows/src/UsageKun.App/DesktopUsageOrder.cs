using System.Windows.Automation;
using UsageKun.Core;

namespace UsageKun.App;

internal sealed partial class DesktopUsageReader
{
    private readonly bool _omitLocalHeadingForCheck;

    internal DesktopUsageReader() { }

    // Only the in-process UI.Check fixture uses this constructor. There is no
    // switch, environment variable or persisted option to select this behavior.
    internal DesktopUsageReader(bool omitLocalHeadingForCheck) =>
        _omitLocalHeadingForCheck = omitLocalHeadingForCheck;

    private sealed class WalkBudget
    {
        // Shared across candidate groups in a single pass.
        private int _remaining = 144;
        public bool Take() => --_remaining >= 0;
    }

    // Retained only during the current check. The boundary is excluded
    // from the eligible fields and may never provide a quota value.
    private sealed record ModelEnd(AutomationElement Node, AutomationElement Parent,
        ControlType Role, bool Ampersand);

    private static bool SameEnd(ModelEnd? a, ModelEnd? b) =>
        a != null && b != null && a.Role == b.Role && a.Ampersand == b.Ampersand &&
        Automation.Compare(a.Node, b.Node) && Automation.Compare(a.Parent, b.Parent);

    private static bool EndIsCurrent(ModelEnd end, AutomationElement group, int pid, CancellationToken cancellation)
    {
        var node = end.Node;
        var parent = TreeWalker.RawViewWalker.GetParent(node);
        if (parent == null || !Automation.Compare(parent, end.Parent) || node.Current.ControlType != end.Role ||
            RawGuard(node, pid) != CardBlock.None || CheckPath(node, group, pid, cancellation, out var nested,
                marker: true) != CardBlock.None || nested != null) return false;
        var expected = end.Ampersand ? "Claude & GPT Models" : "Claude and GPT Models";
        return node.FindFirst(TreeScope.Element, Named(expected)) != null;
    }

    // A filtered descendant list can omit the exact static heading that
    // the verified outer window found. Discard that list entirely. Follow
    // the heading's own raw sibling chain, stopping at the candidate's
    // boundary. No global text search, fabricated title or positional lookup.
    private static CardBlock OrderedCard(AutomationElement anchor, AutomationElement group,
        AutomationElement dialog, AutomationElement root, int pid, WalkBudget budget,
        CancellationToken cancellation, out AutomationElement[] ordered, out ModelEnd? end)
    {
        ordered = [];
        end = null;
        ModelEnd? stop = null;
        var walker = TreeWalker.RawViewWalker;
        var items = new List<AutomationElement>(32);
        var path = CheckPath(anchor, root, pid, cancellation, out var currentDialog);
        if (path != CardBlock.None) return path;
        if (currentDialog == null || !Automation.Compare(currentDialog, dialog)) return CardBlock.ScopeIdentity;
        path = CheckPath(anchor, group, pid, cancellation, out var crossed);
        if (path != CardBlock.None || crossed != null) return CardBlock.RawAncestry;
        if (anchor.Current.ControlType != ControlType.Text || anchor.Current.IsOffscreen ||
            anchor.Current.IsPassword || !string.Equals(anchor.Current.Name, AntigravityCard.Heading,
                StringComparison.OrdinalIgnoreCase)) return CardBlock.RawAnchor;
        items.Add(anchor);

        // Build the complete chain before visiting any siblings. Never step
        // from an unverified ancestor into the rest of a dialog or document.
        var chain = new List<(AutomationElement Child, AutomationElement Parent)>();
        var cursor = anchor;
        while (!Automation.Compare(cursor, group))
        {
            cancellation.ThrowIfCancellationRequested();
            if (chain.Count >= 12 || !budget.Take()) return CardBlock.RawBudget;
            var parent = walker.GetParent(cursor);
            if (parent == null || Automation.Compare(parent, dialog) || Automation.Compare(parent, root))
                return CardBlock.RawAncestry;
            var unsafeNode = RawGuard(parent, pid);
            if (unsafeNode != CardBlock.None) return unsafeNode;
            chain.Add((cursor, parent));
            cursor = parent;
        }
        if (chain.Count == 0) return CardBlock.RawAncestry;

        var ampersand = Named("Claude & GPT Models");
        var otherModel = new OrCondition(Named("Claude and GPT Models"), ampersand);
        CardBlock Visit(AutomationElement? node, AutomationElement? previous,
            AutomationElement expectedParent, int depth, bool inText)
        {
            while (node != null)
            {
                cancellation.ThrowIfCancellationRequested();
                if (depth > 12 || !budget.Take()) return CardBlock.RawBudget;
                var actualParent = walker.GetParent(node);
                if (actualParent == null || !Automation.Compare(expectedParent, actualParent))
                    return CardBlock.RawAncestry;
                var prior = walker.GetPreviousSibling(node);
                if ((previous == null) != (prior == null) ||
                    (previous != null && !Automation.Compare(previous, prior!))) return CardBlock.RawOrder;
                var unsafeNode = RawGuard(node, pid);
                if (unsafeNode != CardBlock.None) return unsafeNode;

                var type = node.Current.ControlType;
                var isText = type == ControlType.Text;
                if (node.FindFirst(TreeScope.Element, otherModel) != null)
                {
                    if (inText) return CardBlock.BoundaryInline;
                    if (type != ControlType.Group && type != ControlType.Header && !isText)
                        return CardBlock.BoundaryPath;
                    // Terminate every recursion level *before* adding the title,
                    // visiting its children or requesting any later values.
                    stop = new(node, expectedParent, type, node.FindFirst(TreeScope.Element, ampersand) != null);
                    return CardBlock.RawOtherModel;
                }
                if ((isText || type == ControlType.ProgressBar) && !inText && !node.Current.IsOffscreen)
                {
                    if (items.Count >= 32) return CardBlock.RawBudget;
                    if (Automation.Compare(anchor, node) ||
                        node.FindFirst(TreeScope.Element, Named(AntigravityCard.Heading)) != null)
                        return CardBlock.RawDuplicate;
                    items.Add(node);
                }
                // Inline text fragments under an accessible text node must
                // not duplicate its value. Inspect descendant safety anyway.
                var child = walker.GetFirstChild(node);
                if (child != null)
                {
                    var problem = Visit(child, null, node, depth + 1, inText || isText);
                    if (problem != CardBlock.None) return problem;
                }
                previous = node;
                node = walker.GetNextSibling(node);
            }
            return CardBlock.None;
        }

        foreach (var (child, parent) in chain)
        {
            cancellation.ThrowIfCancellationRequested();
            var current = walker.GetParent(child);
            if (current == null || !Automation.Compare(current, parent)) return CardBlock.RawAncestry;
            var issue = Visit(walker.GetNextSibling(child), child, parent, 1, false);
            if (issue == CardBlock.RawOtherModel)
            {
                if (stop == null || !EndIsCurrent(stop, group, pid, cancellation)) return CardBlock.BoundaryPath;
                end = stop;
                break;
            }
            if (issue != CardBlock.None) return issue;
        }
        if (items.Count <= 1 && end == null) return CardBlock.RawNoRows;
        ordered = items.ToArray();
        return CardBlock.None;
    }

    private static CardBlock RawGuard(AutomationElement element, int pid)
    {
        if (element.Current.ProcessId != pid) return CardBlock.ForeignInGroup;
        if (element.Current.IsPassword) return CardBlock.PasswordInGroup;
        var type = element.Current.ControlType;
        if (type == ControlType.Edit) return CardBlock.EditorInGroup;
        if (type == ControlType.ComboBox) return CardBlock.SelectorInGroup;
        if (type == ControlType.Window) return CardBlock.WindowInGroup;
        if (type == ControlType.Document) return CardBlock.DocumentInGroup;
        if (HasWritableValue(element)) return CardBlock.WritableValue;
        return CardBlock.None;
    }
}
