namespace FileScape.Core.Capture;

/// <summary>What the closing wait does next (<see cref="ClosingDrain.Step"/>).</summary>
public enum ClosingStep
{
    /// <summary>Captures are still being saved and there is time left: keep drawing the "Saving N screenshots…" overlay.</summary>
    Waiting,

    /// <summary>Every capture queued at the close is finished (saved or failed): quit now.</summary>
    AllFinished,

    /// <summary>The deadline (<see cref="ClosingDrain.Deadline"/>) passed with captures unfinished: say so, then quit.</summary>
    TimedOut,

    /// <summary>No capture finished for <see cref="ClosingDrain.StallBound"/> (a stalled disk or share): say so, then quit.</summary>
    Stalled,
}

/// <summary>
/// How long closing FileScape waits for captures still being saved (SHOT-12, AD-101 amendment, A4 2026-11-29): the
/// policy, without a clock or the engine, so it is tested in Core. The app (Main.Screenshot.cs) keeps drawing while it
/// waits — an overlay says how many are left and offers "Close now" — and asks <see cref="Step"/> once per frame.
/// <para>
/// The deadline grows with the work queued at the close: <see cref="PerCapture"/> per capture, never less than
/// <see cref="MinDeadline"/> nor more than <see cref="MaxDeadline"/> (four 4K captures: 6 s). A wait that sees no
/// capture finish for <see cref="StallBound"/> stops earlier, so a stalled write cannot hold the window for the full
/// deadline when nothing is moving. Why not wait for ever: a person who closed the window expects it to go, and a hung
/// network share must not keep FileScape running; why not the old fixed 2 s: a burst of four 4K captures takes longer
/// than that, and those were accepted pictures.
/// </para>
/// Preserve: <see cref="Step"/> is deterministic given the same calls in the same order (it is stateful: it remembers the
/// last finished count and when it changed, for the stall bound; no clock or engine of its own); AllFinished wins over a deadline reached in the same
/// frame (the work did finish); the deadline is fixed at the close (later captures cannot be added, the worker refuses them).
/// </summary>
public sealed class ClosingDrain
{
    /// <summary>The shortest wait, however few captures are queued (2 s: the earlier fixed bound, enough for one 4K save).</summary>
    public static readonly TimeSpan MinDeadline = TimeSpan.FromSeconds(2);

    /// <summary>The longest wait, however many (10 s: past this a closed window that stays reads as a hang).</summary>
    public static readonly TimeSpan MaxDeadline = TimeSpan.FromSeconds(10);

    /// <summary>Time allowed per queued capture (1.5 s: a 4K capture at the closing level takes ≈ 0.3-0.9 s to encode plus its save,
    /// measured 2026-11-29; the rest is margin for a slow disk).</summary>
    public static readonly TimeSpan PerCapture = TimeSpan.FromSeconds(1.5);

    /// <summary>No capture finished for this long: the save is stalled (a disk or share not answering), stop waiting (5 s).</summary>
    public static readonly TimeSpan StallBound = TimeSpan.FromSeconds(5);

    private TimeSpan _lastProgressAt;
    private int _lastFinished;

    /// <param name="pendingAtClose">Captures queued or in progress when the close began (≥ 1; with none the app quits at once).</param>
    /// <param name="startedAt">The close's time on the caller's monotonic clock.</param>
    public ClosingDrain(int pendingAtClose, TimeSpan startedAt)
    {
        PendingAtClose = Math.Max(0, pendingAtClose);
        StartedAt = startedAt;
        _lastProgressAt = startedAt;
        Deadline = DeadlineFor(PendingAtClose);
    }

    /// <summary>The captures this wait is for.</summary>
    public int PendingAtClose { get; }

    /// <summary>When the close began, on the caller's monotonic clock (the deadline and the stall bound count from it).</summary>
    public TimeSpan StartedAt { get; }

    /// <summary>How long this wait may last at most, from <see cref="StartedAt"/>.</summary>
    public TimeSpan Deadline { get; }

    /// <summary>min(<see cref="MaxDeadline"/>, max(<see cref="MinDeadline"/>, <see cref="PerCapture"/> × <paramref name="pending"/>)).</summary>
    public static TimeSpan DeadlineFor(int pending)
    {
        var t = PerCapture * Math.Max(0, pending);
        if (t < MinDeadline) t = MinDeadline;
        return t > MaxDeadline ? MaxDeadline : t;
    }

    /// <summary>
    /// One frame of the wait at <paramref name="now"/> (the same clock as <see cref="StartedAt"/>) with
    /// <paramref name="pending"/> captures still unfinished; <paramref name="finished"/> counts those finished since the
    /// close (any outcome: progress is progress, a failed save is finished too).
    /// </summary>
    public ClosingStep Step(TimeSpan now, int pending, int finished)
    {
        if (pending <= 0) return ClosingStep.AllFinished;
        if (finished != _lastFinished)
        {
            _lastFinished = finished;
            _lastProgressAt = now;
        }

        if (now - StartedAt >= Deadline) return ClosingStep.TimedOut;
        return now - _lastProgressAt >= StallBound ? ClosingStep.Stalled : ClosingStep.Waiting;
    }
}
