namespace FileScape.Core.Shell;

/// <summary>How a shell action's outcome is shown: its colour family and how long it stays (see <see cref="ShellOutcome"/>).</summary>
public enum ShellTone
{
    /// <summary>Synthetic data: the mock shell only described what would have happened (UX-06).</summary>
    Mock,

    /// <summary>The OS (or the test recorder) did it.</summary>
    Succeeded,

    /// <summary>This platform has no adapter for it (C4): said in a neutral colour, never as a failure.</summary>
    Unsupported,

    /// <summary>The OS refused or it went wrong: the failure colour.</summary>
    Failed,
}

/// <summary>A shell outcome as the person reads it: the text (an unsupported one starts with
/// <see cref="ShellOutcome.NotAvailablePrefix"/>) and its tone; <see cref="StaysLong"/> for a reason that is a sentence to read.</summary>
public sealed record ShellReport(string Text, ShellTone Tone)
{
    /// <summary>A failure or an unsupported action stays on screen longer than a success (its reason is a sentence to read).</summary>
    public bool StaysLong => Tone is ShellTone.Unsupported or ShellTone.Failed;
}

/// <summary>
/// The one rule for presenting a <see cref="ShellResult"/> (Milestone C, C4; PD-2): every place that shows a shell
/// outcome — the card's actions and toasts (Main.ReportShell) and the reading view (its Open and its web links) — words
/// and colours it the same way, so an action this platform cannot do is "Not available here." in a neutral tone wherever
/// it is asked for, and never a red failure. It also builds the refusal for an action a caller gates off before asking
/// the shell (<see cref="NotAvailable"/>), so a gated refusal reads like the shell's own. Pure, so it is tested in Core.
/// Preserve: a result that is neither unsupported nor mock keeps its message unchanged (the Windows wording); the tone
/// order is mock, then success, then unsupported, then failure, as ReportShell always coloured them.
/// </summary>
public static class ShellOutcome
{
    /// <summary>How an unsupported outcome's text starts.</summary>
    public const string NotAvailablePrefix = "Not available here. ";

    /// <summary>The text and tone for <paramref name="r"/>.</summary>
    public static ShellReport Of(ShellResult r) =>
        new(r.Unsupported ? NotAvailablePrefix + r.Message : r.Message,
            r.WasMock ? ShellTone.Mock : r.Succeeded ? ShellTone.Succeeded : r.Unsupported ? ShellTone.Unsupported : ShellTone.Failed);

    /// <summary>
    /// The refusal for <paramref name="what"/> ("open files") when the caller already knows from the shell's capabilities
    /// that it cannot be done here, so the shell is not asked (a recorder would record it as done: docs/porting.md).
    /// </summary>
    public static ShellResult NotAvailable(string what) =>
        new(false, false, $"FileScape cannot {what} on this system yet: it has no shell adapter for it (see docs/porting.md).") { Unsupported = true };
}
