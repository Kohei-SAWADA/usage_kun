using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using UsageKun.App;
using UsageKun.Core;

namespace UsageKun.UI.Check;

// Opt-in only. This requires a visible interactive Windows desktop and UI Automation.
internal static class DesktopReaderChecks
{
    private enum Fixture
    {
        UsageCard, WrongProcess, SettingsOnly, ViewUsageButton, DecoyCard,
        OutsideEditor, InsideEditor, InsidePassword,
        NamedUsageDialog, SettingsDialogButton, OutsideDialogMarker, DialogEditor,
        DialogModelSibling, DialogViewUsageButton,
        NestedTitle, GroupHeading, DuplicateHeading, DisabledUsageButton, PartialNeighbor,
        FlatBoundary, NestedBoundary, NamedBoundary, BoundaryOnlyEvidence, ObservedBoundary,
        MissingBeforeBoundary, EmptyBeforeBoundary, ExtraBeforeBoundary, InvalidBeforeBoundary,
        SplitPercent, CountdownFirst, NamedBars, OppositeBar, ConflictingBar, UnnamedBar,
        ConflictingAmounts, MissingAmounts,
        RefreshIn, SplitResetIn, RefreshInColon, UnknownPrefix, WeeklyAmountAbsent, InvalidWeeklyReset,
        WeeklyNotice, SplitWeeklyNotice, UnknownNoticeSubject, NoticeAcrossModels,
        NoticeWithoutAmount, NoticeOnShortLimit
    }

    // Like an in-page dialog, this panel has a Window peer and no child HWND.
    // Give it only the supplied name so its descendants cannot label it.
    private sealed class VirtualDialog : StackPanel
    {
        internal VirtualDialog(string name)
        {
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetIsDialog(this, true);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new DialogPeer(this);

        private sealed class DialogPeer(VirtualDialog panel) : FrameworkElementAutomationPeer(panel)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Window;
            protected override bool IsDialogCore() => true;
            protected override string GetNameCore() => AutomationProperties.GetName(Owner);
        }
    }

    private static readonly string[] Expected =
    [
        "Gemini Models",
        "Weekly Limit Remaining", "100%", "Refreshes in 5 days, 13 hours",
        "Five Hour Limit Remaining", "100%", "Refreshes in 4 hours, 45 minutes"
    ];

    private static readonly string[] WeeklyResetOnly =
    [
        "Gemini Models",
        "Weekly Limit Remaining", "100%", "Refreshes in 5 days, 12 hours",
        "Five Hour Limit Remaining", "100%"
    ];

    private static readonly string[] BoundedGemini =
    [
        "Gemini Models",
        "Weekly Limit Remaining", "74%", "Refreshes in 5 days, 12 hours",
        "Five Hour Limit Remaining", "39%", "Refreshes in 3 hours, 25 minutes"
    ];

    private static readonly string[] NormalizedPercent =
    [
        "Gemini Models",
        "Weekly Limit Remaining", "100%", "Refreshes in 5 days, 12 hours",
        "Five Hour Limit Remaining", "63%"
    ];

    internal static async Task RunAsync()
    {
        (Fixture Layout, string Label)[] cases =
        [
            (Fixture.UsageCard, "visible Usage card"),
            (Fixture.WrongProcess, "mismatched process"),
            (Fixture.SettingsOnly, "closed Usage pane with Settings only"),
            (Fixture.ViewUsageButton, "closed Usage pane with View Usage button"),
            (Fixture.DecoyCard, "decoy card outside Usage"),
            (Fixture.OutsideEditor, "isolated card with an external editor"),
            (Fixture.InsideEditor, "editor inside card"),
            (Fixture.InsidePassword, "password field inside card"),
            (Fixture.NamedUsageDialog, "Usage marker on the dialog itself"),
            (Fixture.SettingsDialogButton, "direct Usage button in Settings dialog"),
            (Fixture.OutsideDialogMarker, "outside marker cannot validate an unnamed dialog"),
            (Fixture.DialogEditor, "editor inside a Usage dialog card"),
            (Fixture.DialogModelSibling, "independent model heading in an unnamed dialog"),
            (Fixture.DialogViewUsageButton, "View Usage button alone cannot verify a Settings dialog"),
            (Fixture.NestedTitle, "nested title and sibling limits with only weekly reset"),
            (Fixture.GroupHeading, "Gemini heading supplied by the group name"),
            (Fixture.DuplicateHeading, "duplicate Gemini headings are ambiguous"),
            (Fixture.DisabledUsageButton, "disabled Usage button cannot verify a Settings dialog"),
            (Fixture.NamedBoundary, "intact heading stops at an adjacent group name"),
            (Fixture.MissingBeforeBoundary, "intact heading cannot borrow a neighboring five-hour value")
        ];
        // Simulate a local FindAll result with no heading. The original
        // static heading remains present in both the root and raw views.
        (Fixture Layout, string Label)[] omittedHeadingCases =
        [
            (Fixture.NamedUsageDialog, "recover a complete Usage dialog card"),
            (Fixture.NestedTitle, "recover a nested card with only weekly reset"),
            (Fixture.DialogEditor, "recovery refuses an editor inside the card"),
            (Fixture.PartialNeighbor, "recovery cannot borrow a neighboring model limit"),
            (Fixture.OutsideDialogMarker, "recovery cannot borrow an outside marker"),
            (Fixture.DuplicateHeading, "recovery refuses duplicate Gemini headings"),
            (Fixture.ObservedBoundary, "full limits with weekly reset only and adjacent model in Settings"),
            (Fixture.FlatBoundary, "recovery stops at a flat model heading"),
            (Fixture.NestedBoundary, "recovery stops at a nested model heading"),
            (Fixture.NamedBoundary, "recovery stops at a named model group"),
            (Fixture.BoundaryOnlyEvidence, "shared group supplies the only dialog evidence"),
            (Fixture.MissingBeforeBoundary, "neighbor cannot supply a missing five-hour limit"),
            (Fixture.EmptyBeforeBoundary, "neighbor cannot supply both Gemini limits"),
            (Fixture.ExtraBeforeBoundary, "extra percentage before a model boundary"),
            (Fixture.InvalidBeforeBoundary, "invalid countdown before a model boundary"),
            (Fixture.SplitPercent, "fullwidth and separate percent signs"),
            (Fixture.CountdownFirst, "weekly countdown before the percentage"),
            (Fixture.NamedBars, "two named progress bars supply missing text percentages"),
            (Fixture.OppositeBar, "wrong limit name on the weekly progress bar"),
            (Fixture.ConflictingBar, "weekly percentage conflicts with a named progress bar"),
            (Fixture.UnnamedBar, "unnamed progress bar cannot supply weekly quota"),
            (Fixture.ConflictingAmounts, "two conflicting weekly percentages"),
            (Fixture.MissingAmounts, "two empty remaining labels cannot use neighboring percentages"),
            (Fixture.RefreshIn, "Refresh in before a full weekly allowance"),
            (Fixture.SplitResetIn, "Reset in split across two static controls"),
            (Fixture.RefreshInColon, "colon after Refresh in"),
            (Fixture.UnknownPrefix, "unrecognized countdown prefix before a percentage"),
            (Fixture.WeeklyAmountAbsent, "weekly countdown cannot borrow the next model percentage"),
            (Fixture.InvalidWeeklyReset, "weekly countdown beyond seven days"),
            (Fixture.WeeklyNotice, "weekly usage notice before two full allowances"),
            (Fixture.SplitWeeklyNotice, "weekly usage notice and duration split across static controls"),
            (Fixture.UnknownNoticeSubject, "unknown subject cannot introduce the weekly countdown"),
            (Fixture.NoticeAcrossModels, "weekly notice cannot authorize a different model's short limit"),
            (Fixture.NoticeWithoutAmount, "weekly notice without an explicit percentage"),
            (Fixture.NoticeOnShortLimit, "weekly notice cannot supply a five-hour countdown")
        ];
        var failed = false;
        foreach (var (layout, label, omitLocalHeading) in cases.Select(c => (c.Layout, c.Label, false))
            .Concat(omittedHeadingCases.Select(c => (c.Layout, c.Label, true))))
        {
            bool passed;
            try { passed = await ReadFixtureAsync(layout, omitLocalHeading); }
            catch
            {
                // Never forward UI Automation diagnostics, names or handles.
                Console.Error.WriteLine("FAIL synthetic " + label);
                throw new InvalidOperationException("Synthetic usage card check interrupted.");
            }
            if (passed) Console.WriteLine("PASS synthetic " + label);
            else
            {
                Console.Error.WriteLine("FAIL synthetic " + label);
                failed = true;
            }
        }
        if (failed) throw new InvalidOperationException("Synthetic usage card check failed.");
    }

    private static GroupBox Wrapper(string name, params string[] labels)
    {
        var stack = new StackPanel();
        foreach (var label in labels) stack.Children.Add(new TextBlock { Text = label });
        var group = new GroupBox { Content = stack };
        AutomationProperties.SetName(group, name);
        return group;
    }

    private static bool IsAmountFixture(Fixture layout) => layout is Fixture.SplitPercent or Fixture.CountdownFirst
        or Fixture.NamedBars or Fixture.OppositeBar or Fixture.ConflictingBar or Fixture.UnnamedBar
        or Fixture.ConflictingAmounts or Fixture.MissingAmounts;

    private static void AddAmountRows(StackPanel rows, Fixture layout)
    {
        const string weekly = "Weekly Limit Remaining";
        const string shortLimit = "Five Hour Limit Remaining";
        const string countdown = "Refreshes in 5 days, 12 hours";
        void Label(string text) => rows.Children.Add(new TextBlock { Text = text });
        void Bar(string? name, double value)
        {
            // WPF's determinate ProgressBar exposes a read-only RangeValue.
            var bar = new ProgressBar { Minimum = 0, Maximum = 100, Value = value, Height = 12 };
            if (name != null) AutomationProperties.SetName(bar, name);
            rows.Children.Add(bar);
        }

        Label("Gemini Models");
        Label(weekly);
        switch (layout)
        {
            case Fixture.SplitPercent: Label("100％"); break;
            case Fixture.CountdownFirst: Label(countdown); Label("74%"); break;
            case Fixture.NamedBars: Bar(weekly, 74); break;
            case Fixture.OppositeBar: Bar(shortLimit, 74); break;
            case Fixture.ConflictingBar: Label("74%"); Bar(weekly, 44); break;
            case Fixture.UnnamedBar: Bar(null, 74); break;
            case Fixture.ConflictingAmounts: Label("74%"); Label("44%"); break;
            case Fixture.MissingAmounts: Label(shortLimit); return;
        }
        if (layout != Fixture.CountdownFirst) Label(countdown);
        Label(shortLimit);
        if (layout == Fixture.SplitPercent)
        {
            Label("63");
            Label("%");
            return;
        }
        if (layout == Fixture.NamedBars) Bar(shortLimit, 39);
        else Label("39%");
        Label("Refreshes in 3 hours, 25 minutes");
    }

    // Both sections belong to one group, so finding a complete Gemini pair
    // requires recognizing the neighboring heading and checking all preceding fields.
    private static void AddSharedSections(StackPanel rows, Fixture layout)
    {
        const string notice = "You have used some of your weekly limit, it will fully refresh in";
        string[] gemini = layout switch
        {
            Fixture.WeeklyNotice => ["Gemini Models", "Weekly Limit Remaining", notice + " 5 days, 12 hours",
                "100%", "Five Hour Limit Remaining", "100%"],
            Fixture.SplitWeeklyNotice => ["Gemini Models", "Weekly Limit Remaining",
                "You have used some of your weekly limit,", "it will fully refresh in", "5 days,", "12 hours",
                "74%", "Five Hour Limit Remaining", "39%"],
            Fixture.UnknownNoticeSubject => ["Gemini Models", "Weekly Limit Remaining",
                "Your workspace has used some of your weekly limit, it will fully refresh in 5 days, 12 hours",
                "74%", "Five Hour Limit Remaining", "39%"],
            Fixture.NoticeAcrossModels => ["Gemini Models", "Weekly Limit Remaining", notice, "5 days, 12 hours", "74%"],
            Fixture.NoticeWithoutAmount => ["Gemini Models", "Weekly Limit Remaining", notice, "5 days, 12 hours",
                "Five Hour Limit Remaining", "39%"],
            Fixture.NoticeOnShortLimit => ["Gemini Models", "Weekly Limit Remaining", "74%",
                "Five Hour Limit Remaining", notice + " 3 hours, 25 minutes", "39%"],
            Fixture.RefreshIn => ["Gemini Models", "Weekly Limit Remaining", "Refresh in 5 days 12 hours",
                "100%", "Five Hour Limit Remaining", "100%"],
            Fixture.SplitResetIn => ["Gemini Models", "Weekly Limit Remaining", "Reset", "in", "5 days, 12 hours",
                "74%", "Five Hour Limit Remaining", "39%"],
            Fixture.RefreshInColon => ["Gemini Models", "Weekly Limit Remaining", "Refresh in: 5 days, 12 hours",
                "100%", "Five Hour Limit Remaining", "63%"],
            Fixture.UnknownPrefix => ["Gemini Models", "Weekly Limit Remaining", "Reports in 5 days, 12 hours",
                "74%", "Five Hour Limit Remaining", "39%"],
            Fixture.WeeklyAmountAbsent => ["Gemini Models", "Weekly Limit Remaining", "Reset in 5 days, 12 hours",
                "Five Hour Limit Remaining", "39%"],
            Fixture.InvalidWeeklyReset => ["Gemini Models", "Weekly Limit Remaining", "Refresh in 8 days, 12 hours",
                "74%", "Five Hour Limit Remaining", "39%"],
            Fixture.ObservedBoundary => WeeklyResetOnly,
            Fixture.MissingBeforeBoundary => BoundedGemini[..4],
            Fixture.EmptyBeforeBoundary => BoundedGemini[..1],
            Fixture.ExtraBeforeBoundary => [.. BoundedGemini, "17%"],
            Fixture.InvalidBeforeBoundary => [.. BoundedGemini[..^1], "Refreshes in 8 hours, 5 minutes"],
            _ => BoundedGemini
        };
        if (IsAmountFixture(layout)) AddAmountRows(rows, layout);
        else foreach (var text in gemini) rows.Children.Add(new TextBlock { Text = text });

        // If the boundary is ignored, the short-only neighbor completes the
        // preceding weekly-only Gemini record with a plausible but wrong value.
        string[] neighbor = (layout is Fixture.MissingBeforeBoundary or Fixture.NoticeAcrossModels)
            ? ["Five Hour Limit Remaining", "83%", "Refreshes in 2 hours"]
            : ["Weekly Limit Remaining", "92%", "Refreshes in 4 days",
               "Five Hour Limit Remaining", "83%", "Refreshes in 2 hours"];
        if (layout == Fixture.NamedBoundary)
            rows.Children.Add(Wrapper("Claude & GPT Models", neighbor));
        else if (layout == Fixture.NestedBoundary)
            rows.Children.Add(Wrapper("Synthetic neighbor", ["Claude and GPT Models", .. neighbor]));
        else
        {
            var heading = layout == Fixture.FlatBoundary ? "Claude & GPT Models" : "Claude and GPT Models";
            rows.Children.Add(new TextBlock { Text = heading });
            foreach (var text in neighbor) rows.Children.Add(new TextBlock { Text = text });
        }
    }

    private static StackPanel ContentFor(Fixture layout)
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        if (layout == Fixture.ViewUsageButton)
        {
            panel.Children.Add(new Button { Content = "View Usage" });
            return panel;
        }
        var shared = IsAmountFixture(layout) || layout is Fixture.ObservedBoundary or Fixture.FlatBoundary or Fixture.NestedBoundary or Fixture.NamedBoundary
            or Fixture.BoundaryOnlyEvidence or Fixture.MissingBeforeBoundary or Fixture.EmptyBeforeBoundary
            or Fixture.ExtraBeforeBoundary or Fixture.InvalidBeforeBoundary
            or Fixture.RefreshIn or Fixture.SplitResetIn or Fixture.RefreshInColon
            or Fixture.UnknownPrefix or Fixture.WeeklyAmountAbsent or Fixture.InvalidWeeklyReset
            or Fixture.WeeklyNotice or Fixture.SplitWeeklyNotice or Fixture.UnknownNoticeSubject
            or Fixture.NoticeAcrossModels or Fixture.NoticeWithoutAmount or Fixture.NoticeOnShortLimit;
        var dialog = layout switch
        {
            Fixture.BoundaryOnlyEvidence => new VirtualDialog(""),
            Fixture.ObservedBoundary => new VirtualDialog("Settings"),
            _ when shared => new VirtualDialog("Usage"),
            Fixture.NamedUsageDialog or Fixture.DialogEditor or Fixture.NestedTitle or Fixture.GroupHeading
                or Fixture.DuplicateHeading or Fixture.PartialNeighbor => new VirtualDialog("Usage"),
            Fixture.SettingsDialogButton or Fixture.DialogViewUsageButton or Fixture.DisabledUsageButton =>
                new VirtualDialog("Settings"),
            Fixture.OutsideDialogMarker or Fixture.DialogModelSibling => new VirtualDialog(""),
            _ => null
        };
        if (dialog == null || layout == Fixture.OutsideDialogMarker)
        {
            var settings = layout is Fixture.SettingsOnly or Fixture.DecoyCard;
            panel.Children.Add(new TextBlock { Text = settings ? "Settings" : "Usage" });
        }
        if (layout == Fixture.SettingsOnly) return panel;

        var rows = new StackPanel();
        if (shared) AddSharedSections(rows, layout);
        else if (layout == Fixture.PartialNeighbor)
        {
            // The two sibling cards would form a plausible complete limit pair
            // only if the reader crossed the model boundary.
            rows.Children.Add(Wrapper("Synthetic weekly card", "Gemini Models", "Weekly Limit Remaining",
                "46%", "Refreshes in 5 days, 12 hours"));
            rows.Children.Add(Wrapper("Synthetic neighboring card", "Claude and GPT Models",
                "Five Hour Limit Remaining", "97%", "Refreshes in 4 hours, 45 minutes"));
        }
        else if (layout == Fixture.NestedTitle)
        {
            // The first group has two static labels but no limit. Both rows
            // live at the next level and the five-hour row has no countdown.
            rows.Children.Add(Wrapper("Synthetic title", "Gemini Models", "Shared limits"));
            rows.Children.Add(Wrapper("Synthetic weekly row", "Weekly Limit Remaining",
                "100%", "Refreshes in 5 days, 12 hours"));
            rows.Children.Add(Wrapper("Synthetic short row", "Five Hour Limit Remaining", "100%"));
        }
        else
        {
            var first = layout == Fixture.GroupHeading ? 1 : 0;
            for (int i = first; i < Expected.Length; i++) rows.Children.Add(new TextBlock { Text = Expected[i] });
            if (layout == Fixture.DuplicateHeading) rows.Children.Add(new TextBlock { Text = "Gemini Models" });
        }
        // Empty controls suffice. Reject the entire card even if all static
        // quota labels are present, without ever requesting an input value.
        if (layout is Fixture.InsideEditor or Fixture.DialogEditor) rows.Children.Add(new TextBox());
        if (layout == Fixture.InsidePassword) rows.Children.Add(new PasswordBox());
        var card = new GroupBox { Content = rows, Padding = new Thickness(8) };
        AutomationProperties.SetName(card, layout == Fixture.GroupHeading ? "Gemini Models" : "Synthetic quota card");
        if (dialog != null)
        {
            if (layout is Fixture.SettingsDialogButton or Fixture.DisabledUsageButton or Fixture.ObservedBoundary)
                dialog.Children.Add(new Button { Content = "Usage", IsEnabled = layout != Fixture.DisabledUsageButton });
            if (layout == Fixture.DialogViewUsageButton)
                dialog.Children.Add(new Button { Content = "View Usage" });
            if (layout == Fixture.OutsideDialogMarker)
                dialog.Children.Add(new TextBlock { Text = "General preferences" });
            dialog.Children.Add(card);
            if (layout == Fixture.DialogModelSibling)
                dialog.Children.Add(new TextBlock { Text = "Claude and GPT Models" });
            panel.Children.Add(dialog);
        }
        else if (layout == Fixture.OutsideEditor)
        {
            var siblings = new StackPanel();
            siblings.Children.Add(new TextBox());
            siblings.Children.Add(card);
            var wrapper = new GroupBox { Content = siblings, Padding = new Thickness(4) };
            AutomationProperties.SetName(wrapper, "Synthetic settings pane");
            panel.Children.Add(wrapper);
        }
        else panel.Children.Add(card);
        return panel;
    }

    private static bool Matches(Fixture layout, CardRead read, bool omitLocalHeading)
    {
        if (layout is Fixture.RefreshIn or Fixture.SplitResetIn or Fixture.RefreshInColon
            or Fixture.WeeklyNotice or Fixture.SplitWeeklyNotice)
        {
            string[] canonical = layout switch
            {
                Fixture.WeeklyNotice => WeeklyResetOnly,
                Fixture.SplitWeeklyNotice => ["Gemini Models", "Weekly Limit Remaining", "74%",
                    "Refreshes in 5 days, 12 hours", "Five Hour Limit Remaining", "39%"],
                Fixture.RefreshIn => ["Gemini Models", "Weekly Limit Remaining", "100%", "Refreshes in 5 days 12 hours",
                    "Five Hour Limit Remaining", "100%"],
                Fixture.SplitResetIn => ["Gemini Models", "Weekly Limit Remaining", "74%", "Resets in 5 days, 12 hours",
                    "Five Hour Limit Remaining", "39%"],
                _ => NormalizedPercent
            };
            return omitLocalHeading && read.Stage == CardStage.Ready && read.VerifiedDialog &&
                read.Evidence == CardEvidence.DialogTitle && read.Rechecked == CardBlock.BoundedTitleVerified &&
                read.Labels?.SequenceEqual(canonical) == true;
        }
        if (layout is Fixture.UnknownPrefix or Fixture.WeeklyAmountAbsent or Fixture.InvalidWeeklyReset
            or Fixture.UnknownNoticeSubject or Fixture.NoticeAcrossModels or Fixture.NoticeWithoutAmount
            or Fixture.NoticeOnShortLimit)
            return omitLocalHeading && read.Labels == null &&
                read.Stage is CardStage.Unsafe or CardStage.Values or CardStage.Ambiguous or CardStage.Countdown or CardStage.Limits;
        if (layout is Fixture.SplitPercent or Fixture.CountdownFirst or Fixture.NamedBars)
            return omitLocalHeading && read.Stage == CardStage.Ready && read.VerifiedDialog &&
                read.Evidence == CardEvidence.DialogTitle && read.Rechecked == CardBlock.BoundedTitleVerified &&
                read.Labels?.SequenceEqual(layout == Fixture.SplitPercent ? NormalizedPercent : BoundedGemini) == true;
        if (IsAmountFixture(layout))
            return omitLocalHeading && read.Labels == null &&
                read.Stage is CardStage.Unsafe or CardStage.Limits or CardStage.Values or CardStage.Ambiguous;
        if (layout == Fixture.ObservedBoundary)
            return read.Stage == CardStage.Ready && read.VerifiedDialog && read.Evidence == CardEvidence.Navigation &&
                read.Rechecked == CardBlock.BoundedTitleVerified && read.Labels?.SequenceEqual(WeeklyResetOnly) == true;
        if (layout is Fixture.FlatBoundary or Fixture.NestedBoundary or Fixture.NamedBoundary or Fixture.BoundaryOnlyEvidence)
            return read.Stage == CardStage.Ready && read.VerifiedDialog &&
                read.Rechecked == CardBlock.BoundedTitleVerified &&
                read.Evidence == (layout == Fixture.BoundaryOnlyEvidence ? CardEvidence.OtherGroup : CardEvidence.DialogTitle) &&
                read.Labels?.SequenceEqual(BoundedGemini) == true;
        if (layout is Fixture.MissingBeforeBoundary or Fixture.EmptyBeforeBoundary or Fixture.ExtraBeforeBoundary
            or Fixture.InvalidBeforeBoundary)
            return read.Labels == null && read.Stage == CardStage.Unsafe &&
                read.Rechecked == CardBlock.RawOtherModel && read.Block == (layout switch
                {
                    Fixture.MissingBeforeBoundary => CardBlock.BoundaryWeekOnly,
                    Fixture.EmptyBeforeBoundary => CardBlock.BoundaryEmpty,
                    Fixture.ExtraBeforeBoundary => CardBlock.BoundaryAmount,
                    _ => CardBlock.BoundaryReset
                });
        var verifiedDialog = layout is Fixture.NamedUsageDialog or Fixture.SettingsDialogButton or Fixture.DialogModelSibling
            or Fixture.NestedTitle or Fixture.GroupHeading;
        var evidence = layout switch
        {
            Fixture.NamedUsageDialog or Fixture.NestedTitle or Fixture.GroupHeading => CardEvidence.DialogTitle,
            Fixture.SettingsDialogButton => CardEvidence.Navigation,
            Fixture.DialogModelSibling => CardEvidence.OtherGroup,
            _ => CardEvidence.Standard
        };
        if (verifiedDialog || layout is Fixture.UsageCard or Fixture.OutsideEditor)
            return read.Stage == CardStage.Ready && read.VerifiedDialog == verifiedDialog && read.Evidence == evidence &&
                (!omitLocalHeading || read.Rechecked == CardBlock.RawTitleVerified) &&
                read.Labels?.SequenceEqual(layout == Fixture.NestedTitle ? WeeklyResetOnly : Expected) == true;
        if (read.Labels is { Count: > 0 }) return false;
        return layout switch
        {
            Fixture.WrongProcess => read.Stage == CardStage.Window,
            Fixture.SettingsOnly or Fixture.ViewUsageButton or Fixture.DecoyCard =>
                read.Stage is CardStage.Usage or CardStage.Tree,
            Fixture.InsideEditor or Fixture.InsidePassword => read.Stage == CardStage.Unsafe,
            Fixture.OutsideDialogMarker => read.Stage == CardStage.Unsafe && read.Block == CardBlock.DialogContext,
            Fixture.DialogEditor => read.Stage == CardStage.Unsafe && read.Block == CardBlock.EditorInGroup,
            Fixture.DialogViewUsageButton or Fixture.DisabledUsageButton => read.Stage == CardStage.Unsafe,
            Fixture.DuplicateHeading => read.Stage == CardStage.Ambiguous,
            Fixture.PartialNeighbor => read.Stage is CardStage.Limits or CardStage.Layout or CardStage.Unsafe
                or CardStage.Ambiguous or CardStage.Values,
            _ => false
        };
    }

    private static async Task<bool> ReadFixtureAsync(Fixture layout, bool omitLocalHeading)
    {
        var window = new Window
        {
            Title = "usage_kun UI CHECK - TEST DATA ONLY",
            Width = 340,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowActivated = false,
            ShowInTaskbar = false,
            Content = ContentFor(layout)
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var cancellation = deadline.Token;
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.ContentRendered += (_, _) => rendered.TrySetResult();
        try
        {
            window.Show();
            await rendered.Task.WaitAsync(cancellation);
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == 0 || !window.IsVisible) return false;

            // Keep the dispatcher free to serve the provider callbacks from the
            // MTA reader. The only handle supplied is this fixture's own HWND.
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker = new Thread(() =>
            {
                try
                {
                    var reader = omitLocalHeading
                        ? new DesktopUsageReader(omitLocalHeadingForCheck: true)
                        : new DesktopUsageReader();
                    var pid = Environment.ProcessId;
                    if (layout == Fixture.WrongProcess) pid = pid == 1 ? 2 : 1;
                    var read = reader.ReadGeminiCard(pid, hwnd, cancellation);
                    var ok = !cancellation.IsCancellationRequested && Matches(layout, read, omitLocalHeading);
                    if (!ok) Console.Error.WriteLine($"Synthetic outcome {read.Stage} / {read.Block} / {read.Evidence}");
                    result.TrySetResult(ok);
                }
                catch { result.TrySetResult(false); }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            return await result.Task.WaitAsync(cancellation);
        }
        finally
        {
            deadline.Cancel();
            if (window.IsVisible) window.Close();
        }
    }
}
