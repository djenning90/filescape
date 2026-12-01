namespace FileScape.Core.Shell;

/// <summary>The reading view's Open button as shown: whether it is there, whether it acts, its label and its tooltip.</summary>
public sealed record ReaderOpenButton(bool Visible, bool Enabled, string Label, string Tooltip);

/// <summary>What Open from the reading view does next (<see cref="ReaderActions.DecideOpen"/>).</summary>
public enum ReaderOpenStep
{
    /// <summary>This platform's shell cannot open files: report <see cref="ReaderOpenDecision.Refusal"/>, ask nothing.</summary>
    Unsupported,

    /// <summary>The document is the selection: the selection's own Open runs (with the card's rules and questions).</summary>
    OpenSelection,

    /// <summary>The file runs code: ask <see cref="ReaderOpenDecision.Question"/> first, then open it.</summary>
    Confirm,

    /// <summary>Open it with the shell.</summary>
    Open,
}

/// <summary>The decision for Open from the reading view: the step, and the refusal or the question when the step needs one.</summary>
public sealed record ReaderOpenDecision(ReaderOpenStep Step, ShellResult? Refusal = null, string? Question = null);

/// <summary>
/// The reading view's shell rules (PD-2, Milestone C's C4 applied to the reader): its Open button, Open from the reader
/// (the button or Enter) and its web links follow the shell's <see cref="ShellCapabilities"/> as the card does
/// (<c>SelectionActions.For(view, target, capabilities)</c>). On live data a shell that cannot open makes the button off
/// with a "not available here" reason, and Open and web links are refused as unsupported before anything is asked —
/// never a Windows-worded confirmation followed by a failure. The wording names what opens files
/// (<see cref="ShellCapabilities.OpenerName"/>: "Windows") only where the shell names it. Synthetic data keeps the
/// Windows wording and its mock shell (which only describes), as the card does. Pure, so it is tested in Core.
/// Preserve: with <see cref="ShellCapabilities.Windows"/> (and on synthetic data) the button, the question and the order
/// of the steps are exactly what the reader had before (Windows' text); the capability check comes before the question.
/// </summary>
public static class ReaderActions
{
    /// <summary>The Open button for a document (<paramref name="hasPath"/>: it was read from a file, so there is something to open).</summary>
    public static ReaderOpenButton OpenButton(bool hasPath, bool liveData, ShellCapabilities shell)
    {
        var opener = liveData ? shell.OpenerName : ShellCapabilities.Windows.OpenerName;
        var label = opener != null ? $"Open with {opener} ↗ (Enter)" : "Open ↗ (Enter)";
        if (liveData && !shell.CanOpen)
            return new ReaderOpenButton(hasPath, false, label, "Not available here: FileScape cannot open files on this system yet (no shell adapter; see docs/porting.md).");
        var tip = opener != null ? $"Leaves FileScape: opens this file with the app {opener} uses for it." : "Leaves FileScape: opens this file with its default app.";
        return new ReaderOpenButton(hasPath, true, label, tip);
    }

    /// <summary>
    /// Open from the reading view for <paramref name="path"/>: refused first when the shell cannot open (live data); the
    /// selection's own Open when the document is the selection (<paramref name="isSelection"/>); a question first for a
    /// file that runs code (<see cref="LaunchRisk"/>); else a plain open.
    /// </summary>
    public static ReaderOpenDecision DecideOpen(string path, bool isSelection, bool liveData, ShellCapabilities shell)
    {
        if (Refuse(liveData, shell) is { } refusal) return new ReaderOpenDecision(ReaderOpenStep.Unsupported, refusal);
        if (isSelection) return new ReaderOpenDecision(ReaderOpenStep.OpenSelection);
        if (!LaunchRisk.RunsCode(path)) return new ReaderOpenDecision(ReaderOpenStep.Open);
        var opener = liveData ? shell.OpenerName : ShellCapabilities.Windows.OpenerName;
        var question = opener != null
            ? $"“{FileName(path)}” can run a program or script.\n{opener} will execute it with your permissions.\n\nOpen it with {opener}?"
            : $"“{FileName(path)}” can run a program or script.\nIt will run with your permissions.\n\nOpen it?";
        return new ReaderOpenDecision(ReaderOpenStep.Confirm, Question: question);
    }

    /// <summary>
    /// The refusal for a web link (or any open from the reader) when the shell cannot open on live data, else null (ask
    /// the shell). Gated here, not left to the shell, because a recorder answers success whatever it can do.
    /// </summary>
    public static ShellResult? Refuse(bool liveData, ShellCapabilities shell) =>
        liveData && !shell.CanOpen ? ShellOutcome.NotAvailable("open files or web links") : null;

    /// <summary>The last segment of a path in either separator (a Windows path read on any host).</summary>
    private static string FileName(string path)
    {
        var cut = path.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? path[(cut + 1)..] : path;
    }
}
