namespace FileScape.Core.Capture;

/// <summary>
/// What the closing wait counts (SHOT-12, A4 review 2026-11-29): the captures that were unfinished when the window's close
/// began, and how many of them have since finished or been saved, read from the <see cref="CaptureLedger"/> rather than
/// from the worker. The ledger is the main thread's own record (accepted until <see cref="CaptureLedger.Completed"/> or
/// <see cref="CaptureLedger.AcquireFailed"/>), so it has no gap between "the worker finished" and "the main thread read
/// the outcome": a capture the worker finished just before the close, with its outcome still queued, is still
/// outstanding here and is counted when it is read. The worker's <c>Pending</c> drops before its outcome is queued,
/// which once made the overlay say "2 saved" for one saved capture, or a negative "not saved".
/// <para>
/// It also covers the requests accepted but still waiting for their frame (the app keeps taking them during the wait):
/// they are outstanding in the ledger like any other.
/// </para>
/// Preserve: main thread only, like the ledger; no request is accepted after the close (the app refuses them with
/// "FileScape is closing"), so the ledger's outstanding set only shrinks and every count here stays between 0 and
/// <see cref="PendingAtClose"/>.
/// </summary>
public sealed class ClosingTally
{
    private readonly CaptureLedger _ledger;
    private readonly int _savedAtClose;

    /// <summary>Takes the counts at the close: call it after the outcomes already queued have gone to the ledger.</summary>
    public ClosingTally(CaptureLedger ledger)
    {
        _ledger = ledger;
        PendingAtClose = ledger.Outstanding;
        _savedAtClose = ledger.Saved;
    }

    /// <summary>Captures accepted and unfinished when the close began (queued for a frame, being acquired, or in the worker).</summary>
    public int PendingAtClose { get; }

    /// <summary>Of those, how many are still unfinished now.</summary>
    public int Pending => Math.Clamp(_ledger.Outstanding, 0, PendingAtClose);

    /// <summary>Of those, how many have finished since the close (saved or not: a failure is progress too).</summary>
    public int Finished => PendingAtClose - Pending;

    /// <summary>Of those, how many were saved as files (from the worker's outcomes only).</summary>
    public int Saved => Math.Clamp(_ledger.Saved - _savedAtClose, 0, PendingAtClose);

    /// <summary>Of those, how many are not saved, leaving out <paramref name="stillWriting"/> unfinished ones whose save may still
    /// complete (at most <see cref="Pending"/>; never negative, since a saved capture is a finished one).</summary>
    public int NotSaved(int stillWriting = 0) => PendingAtClose - Saved - Math.Clamp(stillWriting, 0, Pending);
}
