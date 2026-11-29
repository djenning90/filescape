using System.Globalization;

namespace FileScape.Core.Capture;

/// <summary>Whether a capture request was accepted (SHOT-10).</summary>
public enum AcceptResult
{
    Accepted,

    /// <summary><see cref="CaptureLedger.MaxOutstandingCaptures"/> captures are still unfinished: not taken, and reported.</summary>
    RefusedBusy,
}

/// <summary>How the capture feedback is coloured: everything worked, some of it did, or nothing did.</summary>
public enum FeedbackTone
{
    Success,
    Partial,
    Failure,
}

/// <summary>The capture feedback to show (SHOT-09): its text, tone, and the latest saved file for "Show in folder" (or null).</summary>
public sealed record CaptureFeedback(string Text, FeedbackTone Tone, string? RevealPath);

/// <summary>
/// The capture ledger (SHOT-09, SHOT-10, AD-101): the main thread's record of every capture request from acceptance to its
/// outcome, which decides when feedback may be hidden or shown and what it says.
/// <list type="bullet">
/// <item>A request is accepted only while fewer than <see cref="MaxOutstandingCaptures"/> are unfinished (accepted, not yet
/// saved and copied): that bounds the full-resolution buffers alive at once. A request beyond it is refused and counted.</item>
/// <item>Accepting sets <see cref="HideFeedback"/>: the app hides any earlier capture feedback before it acquires the new
/// frame, so feedback never appears in a screenshot.</item>
/// <item><see cref="TakeFeedback"/> returns a summary only when nothing is outstanding and nothing is being acquired, so an
/// older completion can never show (or be drawn into a frame) while a newer capture is on its way. The summary covers every
/// capture since the last one shown — a burst — honestly: how many were saved, copied, failed or not taken, and the
/// clipboard holds the latest successful copy because the worker is FIFO.</item>
/// </list>
/// Main thread only (not thread-safe). Preserve: every accepted sequence ends in exactly one of <see cref="AcquireFailed"/>
/// or <see cref="Completed"/>; no refusal or failure is left out of the next summary; the texts are pinned by
/// ScreenshotLedgerTests (probes may read them).
/// </summary>
public sealed class CaptureLedger
{
    /// <summary>At most this many captures accepted and unfinished (4: four quick presses still all get taken). This bounds the
    /// full-size buffers, not every byte: at 4K each waiting capture holds ≈ 33 MB of RGBA (≈ 130 MB for four), and the one
    /// the worker is on adds its temporaries on top — the compressed stream (up to ≈ 2× the PNG, which is ≈ 25 MB for a noisy
    /// frame), the PNG itself and the 33 MB clipboard DIB — so the worst case is ≈ 250 MB at 4K, still bounded (SHOT-10).
    /// Estimated from the worker's allocations (review, 2026-11-29), not profiled.</summary>
    public const int MaxOutstandingCaptures = 4;

    /// <summary>The reason given for a request refused because earlier captures are still being saved.</summary>
    public const string BusyReason = "still saving earlier pictures";

    /// <summary>One finished capture in the current burst: its outcome, or why its frame was not taken.</summary>
    private sealed record Entry(long Sequence, CaptureOutcome? Outcome, string? NotTakenReason);

    private readonly HashSet<long> _outstanding = [];
    private readonly List<Entry> _burst = [];
    private readonly List<string> _notTaken = [];
    private long _next = 1;
    private long? _acquiring;

    /// <summary>Captures accepted and not yet finished.</summary>
    public int Outstanding => _outstanding.Count;

    /// <summary>The newest accepted sequence (0 before the first).</summary>
    public long LatestAccepted { get; private set; }

    /// <summary>The capture whose frame is being acquired, or null.</summary>
    public long? Acquiring => _acquiring;

    /// <summary>Totals for probes: accepted, refused or not taken, saved, copied, and failed (no file and no clipboard).</summary>
    public int Accepted { get; private set; }

    public int Refused { get; private set; }

    public int Saved { get; private set; }

    public int Copied { get; private set; }

    public int Failed { get; private set; }

    /// <summary>Set by an accepted request: earlier feedback must be hidden now (read with <see cref="TakeHide"/>).</summary>
    public bool HideFeedback { get; private set; }

    /// <summary>Whether to hide the feedback, clearing the request.</summary>
    public bool TakeHide()
    {
        var h = HideFeedback;
        HideFeedback = false;
        return h;
    }

    /// <summary>A capture request: accepted with a new <paramref name="sequence"/>, or refused (sequence 0) and counted.</summary>
    public AcceptResult TryAccept(out long sequence)
    {
        if (_outstanding.Count >= MaxOutstandingCaptures)
        {
            NotTaken(BusyReason);
            sequence = 0;
            return AcceptResult.RefusedBusy;
        }

        sequence = _next++;
        _outstanding.Add(sequence);
        LatestAccepted = sequence;
        Accepted++;
        HideFeedback = true;
        return AcceptResult.Accepted;
    }

    /// <summary>A request the app refused before the ledger (closing, minimised, a dialog open): reported in the next summary.</summary>
    public void NotTaken(string reason)
    {
        Refused++;
        _notTaken.Add(reason);
    }

    public void AcquireStarted(long seq) => _acquiring = seq;

    /// <summary>The frame was read and handed to the worker.</summary>
    public void AcquireSucceeded(long seq)
    {
        if (_acquiring == seq) _acquiring = null;
    }

    /// <summary>No frame could be read (timeout, engine error): the capture is finished with no file and no clipboard.</summary>
    public void AcquireFailed(long seq, string reason)
    {
        if (_acquiring == seq) _acquiring = null;
        if (!_outstanding.Remove(seq)) return;
        Failed++;
        _burst.Add(new Entry(seq, null, reason));
    }

    /// <summary>The worker's outcome for an accepted capture (unknown or repeated sequences are ignored).</summary>
    public void Completed(CaptureOutcome outcome)
    {
        if (!_outstanding.Remove(outcome.Sequence)) return;
        if (outcome.SavedPath != null) Saved++;
        if (outcome.Copied) Copied++;
        if (outcome.SavedPath == null && !outcome.Copied) Failed++;
        _burst.Add(new Entry(outcome.Sequence, outcome, null));
    }

    /// <summary>
    /// The summary to show now, or null: only when nothing is outstanding or being acquired and something happened since
    /// the last summary. Taking it starts a new burst.
    /// </summary>
    public CaptureFeedback? TakeFeedback()
    {
        if (_outstanding.Count > 0 || _acquiring != null) return null;
        if (_burst.Count == 0 && _notTaken.Count == 0) return null;
        var feedback = Summarise([.. _burst.OrderBy(e => e.Sequence)], [.. _notTaken]);
        _burst.Clear();
        _notTaken.Clear();
        return feedback;
    }

    private static CaptureFeedback Summarise(List<Entry> entries, List<string> notTaken)
    {
        foreach (var e in entries) if (e.NotTakenReason != null) notTaken.Add(e.NotTakenReason);
        var taken = entries.Where(e => e.Outcome != null).Select(e => e.Outcome!).ToList();
        var groups = notTaken.GroupBy(r => r, StringComparer.Ordinal).Select(g => (Reason: g.Key, Count: g.Count())).ToList();

        int n = taken.Count, saved = taken.Count(o => o.SavedPath != null), copied = taken.Count(o => o.Copied);
        var latestSaved = taken.LastOrDefault(o => o.SavedPath != null);
        string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        string text;
        if (n == 0)
        {
            var (r0, c0) = groups[0];
            text = (c0 == 1 ? $"Screenshot not taken: {r0}" : Inv($"{c0} screenshots not taken: {r0}")) + string.Concat(groups.Skip(1).Select(g => Inv($" · {g.Count} not taken: {g.Reason}")));
        }
        else
        {
            var saveError = taken.LastOrDefault(o => o.SavedPath == null)?.SaveError;
            var copyError = taken.LastOrDefault(o => !o.Copied)?.CopyError;
            text = n == 1 ? Single(taken[0]) : Burst(n, saved, copied, taken[^1].Copied, saveError, copyError);
            text += string.Concat(groups.Select(g => Inv($" · {g.Count} not taken: {g.Reason}")));
            var fallback = taken.LastOrDefault(o => o.SavedPath != null && o.UsedDestination.Source == DestinationSource.Fallback);
            if (fallback != null) text += $" · Pictures unavailable, saved in {fallback.UsedDestination.Folder}";
        }

        var tone = saved == 0 && copied == 0 ? FeedbackTone.Failure
            : saved == n && copied == n && groups.Count == 0 ? FeedbackTone.Success
            : FeedbackTone.Partial;
        return new CaptureFeedback(text, tone, latestSaved?.SavedPath);
    }

    private static string Single(CaptureOutcome o) => (o.SavedPath != null, o.Copied) switch
    {
        (true, true) => "Screenshot saved and copied · " + Path.GetFileName(o.SavedPath!),
        (true, false) => "Screenshot saved · not copied: " + o.CopyError,
        (false, true) => "Screenshot copied · not saved: " + o.SaveError,
        _ => $"Screenshot failed · not saved: {o.SaveError} · not copied: {o.CopyError}",
    };

    private static string Burst(int n, int saved, int copied, bool latestCopied, string? saveError, string? copyError)
    {
        var c = CultureInfo.InvariantCulture;
        if (saved == 0 && copied == 0) return string.Create(c, $"{n} screenshots failed · not saved: {saveError} · not copied: {copyError}");

        var clip = copied == n ? "the latest is on the clipboard"
            : copied == 0 ? "not copied: " + copyError
            : string.Create(c, $"{(latestCopied ? "the latest is on the clipboard" : "the clipboard holds an earlier one")} · {n - copied} not copied: {copyError}");
        if (saved == 0) return string.Create(c, $"{n} screenshots not saved: {saveError} · {clip}");
        var head = saved == n ? string.Create(c, $"{n} screenshots saved") : string.Create(c, $"{saved} of {n} screenshots saved");
        return head + " · " + clip + (saved < n ? string.Create(c, $" · {n - saved} not saved: {saveError}") : "");
    }
}
