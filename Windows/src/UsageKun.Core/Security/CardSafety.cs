namespace UsageKun.Core;

public static class CardSafety
{
    // Additional conditions enforced by the reader: full path to one verified
    // root, unchanged PID, no inputs, same-dialog Usage marker and isolated card.
    public static CardBlock CheckDialog(int nativeHandle, bool nested, bool offscreen, bool isDialog, bool modal)
    {
        if (nativeHandle != 0) return CardBlock.NativeWindow;
        if (nested) return CardBlock.MultipleDialogs;
        if (offscreen || !(isDialog || modal)) return CardBlock.UnconfirmedDialog;
        return CardBlock.None;
    }

    public static bool AllowNavigation(bool enabled, bool button, bool selectable, bool selected) =>
        enabled && (selectable ? selected : button);

    // A qualified leaf replacement or a verified bounded traversal can
    // require confirmation. LocalTitleAbsent alone is never eligible.
    // No changed owner, dialog, group, role, text, or unsafe path qualifies.
    public static bool MayConfirm(CardBlock cause) => cause is CardBlock.LocalTitleIdentity
        or CardBlock.MarkerIdentity or CardBlock.RootTitleIdentity or CardBlock.RawTitleVerified
        or CardBlock.BoundedTitleVerified;

    public static CardRead Confirm(CardRead first, CardRead second, CardBlock cause,
        bool sameScope, bool sameGroup, bool sameEvidence)
    {
        CardRead Deny(CardBlock why) => new(CardStage.Unsafe, Block: why, Rechecked: cause);
        if (!MayConfirm(cause) || !first.VerifiedDialog || !second.VerifiedDialog || !sameScope)
            return Deny(CardBlock.SecondScope);
        if (!sameGroup) return Deny(CardBlock.SecondGroup);
        if (!sameEvidence || first.Evidence != second.Evidence ||
            (cause == CardBlock.MarkerIdentity && first.Evidence != CardEvidence.Navigation))
            return Deny(CardBlock.SecondEvidence);
        if (first.Stage != CardStage.Ready || second.Stage != CardStage.Ready ||
            first.Block != CardBlock.None || second.Block != CardBlock.None ||
            first.Labels == null || second.Labels == null ||
            AntigravityCard.Parse(first.Labels, DateTimeOffset.UnixEpoch) == null ||
            AntigravityCard.Parse(second.Labels, DateTimeOffset.UnixEpoch) == null)
            return Deny(CardBlock.SecondRead);
        if (first.Forms != second.Forms || !first.Labels.SequenceEqual(second.Labels, StringComparer.Ordinal))
            return Deny(CardBlock.SecondLimits);
        return second with { Rechecked = cause };
    }
}
