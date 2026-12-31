using System.Runtime.InteropServices;
using System.Windows.Automation;
using UsageKun.Core;
using static UsageKun.Core.AntigravityCard;

namespace UsageKun.App;

// Never search the desktop, query input values, change focus or copy screen text.
// A card must be isolated inside an already verified HWND and its process.
internal sealed partial class DesktopUsageReader : IDesktopUsageReader
{
    // No UIA element is retained after this call. An expired leaf identity
    // cannot contribute a quota unless a second independent read agrees.
    private sealed record Proof(AutomationElement Scope, AutomationElement Parent, int Depth,
        AutomationElement Anchor, AutomationElement Marker, NavigationKey? Navigation, bool StaticHeading, CardBlock Change,
        ModelEnd? End, IReadOnlyList<GaugeProof> Gauges);

    public CardRead ReadGeminiCard(int processId, nint window, CancellationToken cancellation)
    {
        try
        {
            var first = ReadOnce(processId, window, cancellation, out var a);
            if (a == null || a.Change == CardBlock.None) return first;
            if (!first.VerifiedDialog || !CardSafety.MayConfirm(a.Change)) return Block(a.Change);
            cancellation.ThrowIfCancellationRequested();
            var second = ReadOnce(processId, window, cancellation, out var b);
            if (b == null)
                return second.Stage == CardStage.Unsafe ? second with { Rechecked = a.Change } :
                    second.Stage == CardStage.Timeout ? second :
                    Block(CardBlock.SecondRead) with { Rechecked = a.Change };
            if (!SameProgress(a.Gauges, b.Gauges)) return Block(CardBlock.GaugeChanged);
            if ((a.End != null || b.End != null) && !SameEnd(a.End, b.End))
                return Block(CardBlock.BoundaryChanged) with { Rechecked = CardBlock.RawOtherModel };
            if (a.Change is CardBlock.RawTitleVerified or CardBlock.BoundedTitleVerified &&
                (b.Change != a.Change || !Automation.Compare(a.Anchor, b.Anchor)))
                return Block(CardBlock.RawRecheck);
            if (b.Change != CardBlock.None && a.Change != b.Change) return Block(CardBlock.SecondRead);
            cancellation.ThrowIfCancellationRequested();
            if (!Current(processId, window, cancellation)) return Block(CardBlock.RecheckOwner);
            var matchingMarker = a.Navigation == b.Navigation &&
                (Automation.Compare(a.Marker, b.Marker) || (a.Change == CardBlock.MarkerIdentity && a.Navigation != null));
            return CardSafety.Confirm(first, second, a.Change,
                Automation.Compare(a.Scope, b.Scope),
                a.Depth == b.Depth && a.StaticHeading == b.StaticHeading && Automation.Compare(a.Parent, b.Parent),
                matchingMarker);
        }
        catch (ElementNotAvailableException) { return Block(CardBlock.SecondRead); }
        catch (OperationCanceledException) { return new(CardStage.Timeout); }
        catch { return new(CardStage.Failed); }
    }

    private static bool Current(int processId, nint window, CancellationToken token) =>
        !token.IsCancellationRequested && processId > 0 && window != 0 &&
        GetWindowThreadProcessId(window, out var owner) != 0 && owner == processId &&
        IsWindowVisible(window) && !IsIconic(window);

    // Capture only fixed predicates while the original node is valid.
    // Never query a replaced navigation element for its current name.
    private enum Section { Usage, ModelsAndUsage, ModelsAmpersandUsage }
    private sealed record NavigationKey(ControlType Role, Section Label);

    private static NavigationKey? NavigationOf(Marker marker)
    {
        if (marker.Kind != CardEvidence.Navigation || marker.Node is not { } item) return null;
        var type = item.Current.ControlType;
        if (item.FindFirst(TreeScope.Element, Named("Usage")) != null) return new(type, Section.Usage);
        if (item.FindFirst(TreeScope.Element, Named("Models & Usage")) != null) return new(type, Section.ModelsAmpersandUsage);
        return item.FindFirst(TreeScope.Element, Named("Models and Usage")) == null ? null : new(type, Section.ModelsAndUsage);
    }

    private CardRead ReadOnce(int processId, nint window, CancellationToken cancellation, out Proof? proof)
    {
        proof = null;
        bool Current() => DesktopUsageReader.Current(processId, window, cancellation);
        try
        {
            if (!Current()) return new(CardStage.Window);
            var root = AutomationElement.FromHandle(window);
            if (root.Current.ProcessId != processId || !Current()) return new(CardStage.Window);
            var visible = new AndCondition(
                new PropertyCondition(AutomationElement.ProcessIdProperty, processId),
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
                new PropertyCondition(AutomationElement.IsPasswordProperty, false));
            var text = new AndCondition(visible, TypeIs(ControlType.Text));
            // A Settings icon or a View Usage menu action can be present with
            // the pane closed. Neither is evidence that the card is active.
            var context = new AndCondition(visible,
                new OrCondition(Named("Usage"), Named("Models & Usage"), Named("Models and Usage"), Named("View Usage")),
                new OrCondition(TypeIs(ControlType.Text), TypeIs(ControlType.Header), TypeIs(ControlType.Group),
                    new PropertyCondition(SelectionItemPattern.IsSelectedProperty, true)));
            var headingCondition = new AndCondition(text, Named(Heading));
            var headings = root.FindAll(TreeScope.Descendants, headingCondition);
            if (headings.Count == 0)
                headings = root.FindAll(TreeScope.Descendants, new AndCondition(visible, Named(Heading),
                    new OrCondition(TypeIs(ControlType.Header), TypeIs(ControlType.Group), TypeIs(ControlType.Custom))));
            if (headings.Count == 0)
            {
                if (root.FindFirst(TreeScope.Descendants, text) == null) return new(CardStage.Tree);
                return new(FindUsageMarker(root, context, processId, cancellation) == null
                    ? CardStage.Usage : CardStage.Heading);
            }
            if (headings.Count > 1) return new(CardStage.Ambiguous);
            var anchor = headings[0];
            var refusal = CheckPath(anchor, root, processId, cancellation, out var dialog);
            if (refusal != CardBlock.None) return Block(refusal);

            // A verified virtual dialog may surround an isolated card. The card
            // itself may never contain or cross a document or window boundary.
            var scope = dialog ?? root;
            var marker = ResolveMarker(scope, dialog != null, context, visible, processId, cancellation);
            if (marker.Node == null)
                return dialog == null ? new(CardStage.Usage) : Block(marker.Denied);
            if (!Current()) return new(CardStage.Window);
            var navigation = NavigationOf(marker);
            if (marker.Kind == CardEvidence.Navigation && navigation == null) return Block(CardBlock.MarkerRoleChanged);
            bool staticHeading = anchor.Current.ControlType == ControlType.Text;
            var parent = anchor;
            var result = new CardRead(CardStage.Layout);
            var budget = new WalkBudget();
            for (int depth = 0; depth < 12; depth++)
            {
                if (!Current()) return new(CardStage.Window);
                if (depth > 0 || staticHeading) parent = TreeWalker.RawViewWalker.GetParent(parent);
                if (parent == null || Automation.Compare(parent, scope)) break;
                var type = parent.Current.ControlType;
                if (type == ControlType.Document || type == ControlType.Window) break;
                if (parent.Current.ProcessId != processId) return Block(CardBlock.DifferentProcess);
                if (parent.Current.IsPassword) return Block(CardBlock.PasswordAncestor);
                if (type == ControlType.Edit) return Block(CardBlock.EditableAncestor);
                if (type == ControlType.ComboBox) return Block(CardBlock.SelectorAncestor);
                var collection = parent.FindAll(TreeScope.Descendants, text);
                if (collection.Count <= (staticHeading ? 1 : 0)) continue;
                if (collection.Count > 32) break;
                var blocked = CheckGroup(parent, processId, cancellation);
                if (blocked != CardBlock.None) return Block(blocked);
                // Snapshot this collection once. Re-enumerating its wrappers
                // cannot erase an already verified index.
                // A named Group or Header can separate providers even if
                // FindAll(Text) omitted it. Never join their flattened rows.
                var sharedGroup = parent.FindFirst(TreeScope.Descendants,
                    new OrCondition(Named("Claude and GPT Models"), Named("Claude & GPT Models"))) != null;
                if (sharedGroup && (!staticHeading || dialog == null)) return Block(CardBlock.BoundaryPath);
                var labels = collection.Cast<AutomationElement>().ToArray();
                if (_omitLocalHeadingForCheck && processId == Environment.ProcessId && staticHeading)
                    labels = labels.Where(x => !Automation.Compare(x, anchor)).ToArray();
                ModelEnd? end = null;
                var change = CardBlock.None;
                var localAnchor = anchor;
                int start = 0;
                if (staticHeading)
                {
                    start = -1;
                    for (int i = 0; i < labels.Length; i++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var candidate = labels[i];
                        if (!Automation.Compare(candidate, anchor) &&
                            candidate.FindFirst(TreeScope.Element, headingCondition) == null) continue;
                        if (start >= 0) return new(CardStage.Ambiguous);
                        start = i;
                    }
                    if (start < 0 || sharedGroup)
                    {
                        if (dialog == null) return Block(CardBlock.LocalTitleAbsent);
                        // Discard the unanchored list, including all of its values.
                        var issue = OrderedCard(anchor, parent, dialog, root, processId, budget, cancellation, out labels, out end);
                        if (issue != CardBlock.None)
                            return Block(issue) with { Rechecked = start < 0 ? CardBlock.LocalTitleAbsent : CardBlock.RawOtherModel };
                        if (sharedGroup && end == null) return Block(CardBlock.BoundaryPath);
                        start = 0;
                        change = end == null ? CardBlock.RawTitleVerified : CardBlock.BoundedTitleVerified;
                    }
                    localAnchor = labels[start];
                    if (!Automation.Compare(localAnchor, anchor))
                    {
                        if (dialog == null) return Block(CardBlock.LocalTitleIdentity);
                        refusal = CheckPath(localAnchor, root, processId, cancellation, out var localDialog);
                        if (refusal != CardBlock.None) return Block(refusal);
                        if (localDialog == null || !Automation.Compare(localDialog, dialog))
                            return Block(CardBlock.ScopeIdentity);
                        change = CardBlock.LocalTitleIdentity;
                    }
                }
                var fragments = new List<string>(32);
                var gauges = new List<GaugeProof>(2);
                AutomationElement? lastRowTitle = null;
                if (!staticHeading) fragments.Add(Heading);
                for (int i = start; i < labels.Length; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var label = labels[i];
                    if (label.Current.ProcessId != processId || label.Current.IsPassword || label.Current.IsOffscreen)
                        return Block(CardBlock.LabelChanged);
                    // Before requesting each static label, revalidate its path
                    // to this card. A sibling editor must not supply values.
                    var progress = label.Current.ControlType == ControlType.ProgressBar;
                    if (!progress && label.Current.ControlType != ControlType.Text) return Block(CardBlock.LabelChanged);
                    var path = CheckPath(label, parent, processId, cancellation, out var nested,
                        marker: progress, outside: end?.Node);
                    if (path == CardBlock.MarkerInsideCard) return Block(CardBlock.BoundaryOverlap);
                    if (path != CardBlock.None) return Block(path);
                    if (nested != null) return Block(CardBlock.WindowInGroup);
                    if (progress)
                    {
                        if (end != null)
                        {
                            if (gauges.Count >= 4) return Block(CardBlock.BoundarySize);
                            gauges.Add(InspectProgress(label, lastRowTitle, fragments.Count, processId));
                        }
                        continue;
                    }
                    var value = label.Current.Name.Trim();
                    if (value.Equals(Week, StringComparison.OrdinalIgnoreCase) ||
                        value.Equals(FiveHours, StringComparison.OrdinalIgnoreCase)) lastRowTitle = label;
                    if (value.Length > 256) return end != null ? Block(CardBlock.BoundarySize) : new(CardStage.Layout);
                    if (value.Length == 0) continue;
                    if (value.Equals("Claude and GPT Models", StringComparison.OrdinalIgnoreCase) ||
                        value.Equals("Claude & GPT Models", StringComparison.OrdinalIgnoreCase))
                    {
                        // A newly appearing boundary invalidates the earlier order.
                        return Block(CardBlock.BoundaryChanged);
                    }
                    fragments.Add(value);
                }
                result = end == null ? AntigravityLabels.Extract(fragments) :
                    AntigravityLabels.BeforeNextModel(fragments, gauges.Select(g => g.Gauge).ToArray());
                if (end != null && result.Stage != CardStage.Ready) return result;
                if (change == CardBlock.RawTitleVerified && result.Stage == CardStage.Limits &&
                    AntigravityLabels.ContainsLimit(fragments)) return Block(CardBlock.RawIncomplete);
                if (result.Stage == CardStage.Ready)
                {
                    if (!Current()) return Block(CardBlock.WindowAfterParse);
                    if (localAnchor.Current.IsOffscreen) return Block(CardBlock.TitleHidden);
                    if (!string.Equals(localAnchor.Current.Name, Heading, StringComparison.OrdinalIgnoreCase))
                        return Block(CardBlock.TitleName);
                    refusal = CheckPath(localAnchor, root, processId, cancellation, out var finalDialog);
                    if (refusal != CardBlock.None) return Block(refusal);
                    if (!Automation.Compare(scope, finalDialog ?? root)) return Block(CardBlock.ScopeIdentity);
                    refusal = CheckPath(localAnchor, parent, processId, cancellation, out var inner);
                    if (refusal == CardBlock.BrokenPath) return Block(CardBlock.ParentPath);
                    if (refusal != CardBlock.None) return Block(refusal);
                    if (inner != null) return Block(CardBlock.ParentDialog);
                    if (staticHeading)
                    {
                        var finalTitles = root.FindAll(TreeScope.Descendants, headingCondition);
                        if (finalTitles.Count == 0) return Block(CardBlock.RootTitleMissing);
                        if (finalTitles.Count != 1) return new(CardStage.Ambiguous);
                        if (!Automation.Compare(localAnchor, finalTitles[0]))
                        {
                            if (change is CardBlock.RawTitleVerified or CardBlock.BoundedTitleVerified)
                                return Block(CardBlock.RawIdentity);
                            if (dialog == null) return Block(CardBlock.RootTitleIdentity);
                            refusal = CheckPath(finalTitles[0], parent, processId, cancellation, out var crossed);
                            if (refusal != CardBlock.None) return Block(refusal);
                            if (crossed != null) return Block(CardBlock.ParentDialog);
                            if (change == CardBlock.None) change = CardBlock.RootTitleIdentity;
                        }
                    }
                    var finalMarker = ResolveMarker(scope, dialog != null, context, visible, processId, cancellation);
                    if (finalMarker.Node == null)
                        return Block(CardBlock.MarkerMissing) with { Rechecked = finalMarker.Denied };
                    if (marker.Kind != finalMarker.Kind) return Block(CardBlock.MarkerKind);
                    if (navigation != NavigationOf(finalMarker)) return Block(CardBlock.MarkerRoleChanged);
                    if (!Automation.Compare(marker.Node, finalMarker.Node))
                    {
                        if (change != CardBlock.None || dialog == null || marker.Kind != CardEvidence.Navigation)
                            return Block(CardBlock.MarkerIdentity);
                        change = CardBlock.MarkerIdentity;
                    }
                    if (end != null && !EndIsCurrent(end, parent, processId, cancellation))
                        return Block(CardBlock.BoundaryChanged);
                    if (marker.Kind == CardEvidence.OtherGroup && end != null)
                    {
                        // The visible peer must be precisely the excluded end,
                        // never just a similarly named item in a shared wrapper.
                        if (!Automation.Compare(finalMarker.Node, end.Node) || end.Node.Current.IsOffscreen)
                            return Block(CardBlock.BoundaryHidden);
                        if (CheckPath(end.Node, scope, processId, cancellation, out var crossed,
                                marker: true) != CardBlock.None || crossed != null)
                            return Block(CardBlock.BoundaryPath);
                    }
                    else if (marker.Kind is CardEvidence.Navigation or CardEvidence.OtherGroup)
                    {
                        // A button or a second model title cannot authenticate its own card.
                        var path = CheckPath(finalMarker.Node, scope, processId, cancellation, out var nested,
                            marker: true, outside: parent);
                        if (path != CardBlock.None) return Block(path);
                        if (nested != null) return Block(CardBlock.MarkerPath);
                    }
                    blocked = CheckGroup(parent, processId, cancellation);
                    if (blocked != CardBlock.None) return Block(blocked);
                    if (!Current()) return Block(CardBlock.WindowAfterGroup);
                    proof = new(scope, parent, depth, localAnchor, finalMarker.Node, navigation, staticHeading, change, end, gauges);
                    return result with { VerifiedDialog = dialog != null, Evidence = marker.Kind };
                }
                if (result.Stage != CardStage.Limits) break;
            }
            return result;
        }
        catch (OperationCanceledException) { return new(CardStage.Timeout); }
        catch (ElementNotAvailableException) { return new(CardStage.Window); }
        catch { return new(CardStage.Failed); }
    }

    private static CardRead Block(CardBlock reason) => new(CardStage.Unsafe, Block: reason);
    private static PropertyCondition Named(string name) =>
        new(AutomationElement.NameProperty, name, PropertyConditionFlags.IgnoreCase);
    private static PropertyCondition TypeIs(ControlType type) => new(AutomationElement.ControlTypeProperty, type);

    private static AutomationElement? FindUsageMarker(AutomationElement scope, Condition context,
        int pid, CancellationToken cancellation)
    {
        var markers = scope.FindAll(TreeScope.Descendants, context);
        if (markers.Count > 12) return null;
        foreach (AutomationElement element in markers)
        {
            if (CheckPath(element, scope, pid, cancellation, out var nested, marker: true) == CardBlock.None &&
                nested == null) return element;
        }
        return null;
    }

    private static CardBlock CheckPath(AutomationElement node, AutomationElement root, int pid,
        CancellationToken cancellation, out AutomationElement? dialog, bool marker = false, AutomationElement? outside = null)
    {
        dialog = null;
        for (int i = 0; i < 48; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (node.Current.ProcessId != pid) return CardBlock.DifferentProcess;
            if (outside != null && Automation.Compare(node, outside)) return CardBlock.MarkerInsideCard;
            if (Automation.Compare(node, root)) return CardBlock.None;
            var type = node.Current.ControlType;
            if (node.Current.IsPassword) return CardBlock.PasswordAncestor;
            if (type == ControlType.Edit) return CardBlock.EditableAncestor;
            if (type == ControlType.ComboBox) return CardBlock.SelectorAncestor;
            if (marker && i > 0 && (type == ControlType.Button || type == ControlType.MenuItem ||
                type == ControlType.TabItem || type == ControlType.ListItem))
                return CardBlock.DialogContext;
            if (HasWritableValue(node)) return CardBlock.WritableValue;
            if (type == ControlType.Window)
            {
                var denied = CardSafety.CheckDialog(node.Current.NativeWindowHandle, dialog != null,
                    node.Current.IsOffscreen,
                    node.GetCurrentPropertyValue(AutomationElement.IsDialogProperty, true) is true,
                    node.GetCurrentPropertyValue(WindowPattern.IsModalProperty, true) is true);
                if (denied != CardBlock.None) return denied;
                dialog = node;
            }
            node = TreeWalker.RawViewWalker.GetParent(node);
            if (node == null) return CardBlock.BrokenPath;
        }
        return CardBlock.Depth;
    }

    private static bool HasWritableValue(AutomationElement node) =>
        node.GetCurrentPropertyValue(AutomationElement.IsValuePatternAvailableProperty, true) is true &&
        node.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true) is not true;

    private static CardBlock CheckGroup(AutomationElement parent, int pid, CancellationToken cancellation)
    {
        // Query only control metadata. Never ask the provider for an edit value.
        var guard = new OrCondition(TypeIs(ControlType.Edit), TypeIs(ControlType.ComboBox),
            TypeIs(ControlType.Window), TypeIs(ControlType.Document),
            new PropertyCondition(AutomationElement.IsPasswordProperty, true),
            new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true),
            new NotCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, pid)));
        foreach (AutomationElement item in parent.FindAll(TreeScope.Subtree, guard))
        {
            cancellation.ThrowIfCancellationRequested();
            if (item.Current.ProcessId != pid) return CardBlock.ForeignInGroup;
            if (item.Current.IsPassword) return CardBlock.PasswordInGroup;
            var type = item.Current.ControlType;
            if (type == ControlType.Edit) return CardBlock.EditorInGroup;
            if (type == ControlType.ComboBox) return CardBlock.SelectorInGroup;
            if (type == ControlType.Window) return CardBlock.WindowInGroup;
            if (type == ControlType.Document) return CardBlock.DocumentInGroup;
            if (HasWritableValue(item)) return CardBlock.WritableValue;
        }
        return CardBlock.None;
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool IsIconic(nint window);
}
