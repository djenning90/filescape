using System.Collections.Concurrent;
using System.Diagnostics;

namespace FileScape.Core.Capture;

/// <summary>
/// One accepted capture's pixels, handed from the main thread to the worker (AD-101): top-down RGBA as the engine read
/// the frame back, the local time it was taken (for its name) and the destination resolved when it was requested. The
/// worker drops its reference when done; the main thread keeps none, so at most the ledger's bound of full-resolution
/// buffers are alive.
/// </summary>
public sealed record CaptureJob(long Sequence, byte[] Rgba, int Width, int Height, DateTime Local, ScreenshotDestination Destination);

/// <summary>
/// What became of one capture (SHOT-09): the saved file or why not, whether it reached the clipboard or why not, the
/// folder actually used (it differs from the job's when the default fell back), the size, and the worker time it took.
/// </summary>
public sealed record CaptureOutcome(long Sequence, string? SavedPath, string? SaveError, bool Copied, string? CopyError, ScreenshotDestination UsedDestination, int Width, int Height, TimeSpan Work);

/// <summary>
/// The screenshot worker (SHOT-03, SHOT-05, SHOT-10, SHOT-12, AD-101): one dedicated background thread ("FileScape
/// screenshots", STA on Windows, as the clipboard wants) that takes captures in submission order and, for each, encodes the
/// PNG and the DIB from the same RGBA, prepares the destination (<see cref="ScreenshotDestination.Prepare"/>), saves
/// (<see cref="ScreenshotWriter"/>), then puts the picture on the clipboard. Its outcomes queue up for the main thread
/// (<see cref="TryTakeOutcome"/>, read once per frame). So the main thread only reads the frame back and hands over the
/// bytes: encoding, disk and a busy clipboard never stall the game.
/// <para>
/// One thread rather than a pool: the clipboard needs one STA thread anyway, and FIFO order on one thread is what makes
/// the clipboard end with the latest capture (SHOT-09). The bound on buffers lives in <see cref="CaptureLedger"/> (the app
/// accepts a capture there before it reads a frame), not here.
/// </para>
/// <para>
/// Closing mode (SHOT-12, A4 2026-11-29: a four-capture 4K burst took longer than the old 2 s drain): after
/// <see cref="BeginClosing"/> the jobs not yet started are encoded at <see cref="PngEncoder.ClosingLevel"/> (Fastest),
/// in parallel on the thread pool (only then: during play the cores belong to the game and the audio thread), and only
/// the newest capture still goes to the clipboard (the earlier ones would be replaced at once). Saves and the clipboard
/// stay first-in-first-out on this thread. <see cref="CancelUnstarted"/> (the close ran out of time, or "Close now") makes
/// every job that has not begun its save end as not saved, without creating a file.
/// </para>
/// Preserve: one job's failure (encoding, saving, the clipboard) never stops the thread or the next job, and a save failure
/// never skips the clipboard, nor the other way round; the thread is a background thread, so a drain that times out cannot
/// keep the process alive; <see cref="Drain"/> stops accepting before it waits; an outcome says "saved" only for a file
/// that <see cref="ScreenshotWriter.Save"/> moved to its final name.
/// </summary>
public sealed class ScreenshotWorker : IDisposable
{
    /// <summary>How long closing FileScape waits for queued captures (SHOT-12: 2 s, enough for a few 4K saves; after it the
    /// process exits anyway and at most a .partial is left behind).</summary>
    public static readonly TimeSpan ShutdownDrain = TimeSpan.FromSeconds(2);

    private readonly IImageClipboard _clipboard;
    private readonly Func<string?> _localAppData;
    private readonly BlockingCollection<CaptureJob> _jobs = new(new ConcurrentQueue<CaptureJob>());
    private readonly ConcurrentQueue<CaptureOutcome> _outcomes = new();
    private readonly Thread _thread;
    private int _pending;
    private bool _disposed;

    /// <summary>Set by <see cref="BeginClosing"/> (read by the worker when it takes a job).</summary>
    private volatile bool _closing;

    /// <summary>The highest sequence ever submitted: while closing, only that capture goes to the clipboard.</summary>
    private long _newestSequence;

    private readonly CancellationTokenSource _cancel = new();

    /// <summary>Why an unstarted job ended when the close stopped waiting (the feedback's and the log's words).</summary>
    public const string CancelledReason = "FileScape closed before it was saved";

    /// <summary>Why an earlier capture of a closing burst skipped the clipboard. It states the policy, not that the newest was
    /// copied: the newest may itself fail or be cancelled (A4 review, 2026-11-29).</summary>
    public const string SkippedCopyReason = "while closing, only the newest picture is copied";

    /// <param name="clipboard">Where pictures are copied (see <see cref="IImageClipboard"/> for which one).</param>
    /// <param name="localAppData">The fallback's parent folder (<see cref="ScreenshotDestination.OsLocalAppData"/>).</param>
    public ScreenshotWorker(IImageClipboard clipboard, Func<string?> localAppData)
    {
        _clipboard = clipboard;
        _localAppData = localAppData;
        _thread = new Thread(Run) { IsBackground = true, Name = "FileScape screenshots" };
        if (OperatingSystem.IsWindows()) _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Jobs submitted and not yet finished (queued or in progress).</summary>
    public int Pending => Volatile.Read(ref _pending);

    /// <summary>1 while a job is preparing its folder or writing its file (this thread; saves are serial, so at most one).</summary>
    private int _saving;

    /// <summary>
    /// A save is under way now: its folder is being prepared or its file written (closing's log: "1 still being written").
    /// After <see cref="CancelUnstarted"/> has returned, a job that is not saving now never writes: the flag is set (a full
    /// fence) before the save looks at the cancellation, so either the save sees the cancel or the caller sees the flag.
    /// </summary>
    public bool SaveInProgress => Volatile.Read(ref _saving) != 0;

    /// <summary>Queues <paramref name="job"/>; false once draining or disposed (the caller reports it as not taken).</summary>
    public bool Submit(CaptureJob job)
    {
        Interlocked.Increment(ref _pending);
        try
        {
            if (_jobs.TryAdd(job))
            {
                for (var seen = Volatile.Read(ref _newestSequence); job.Sequence > seen; seen = Volatile.Read(ref _newestSequence))
                {
                    if (Interlocked.CompareExchange(ref _newestSequence, job.Sequence, seen) == seen) break;
                }

                return true;
            }
        }
        catch (InvalidOperationException)
        {
            // Adding was completed (shutting down), or the queue is disposed (ObjectDisposedException is one too).
        }

        Interlocked.Decrement(ref _pending);
        return false;
    }

    /// <summary>True after <see cref="BeginClosing"/>.</summary>
    public bool Closing => _closing;

    /// <summary>
    /// The window is closing with captures still pending (main thread): stop accepting jobs and finish the queued ones in
    /// closing mode (see the class summary). Does not wait; the caller polls <see cref="Pending"/> and outcomes each frame.
    /// </summary>
    public void BeginClosing()
    {
        _closing = true;
        try
        {
            _jobs.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// The close stops waiting (main thread): every job that has not started saving ends as not saved
    /// (<see cref="CancelledReason"/>) and leaves no file. A save already writing cannot be interrupted; it either
    /// finishes or the process exits under it (then at most a .partial is left, deleted by a later capture).
    /// </summary>
    public void CancelUnstarted()
    {
        _closing = true;
        try
        {
            _cancel.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>The next finished capture, in submission order (call from the main thread).</summary>
    public bool TryTakeOutcome(out CaptureOutcome outcome) => _outcomes.TryDequeue(out outcome!);

    /// <summary>Stops accepting jobs and waits up to <paramref name="timeout"/> for the queued ones; true if all finished.</summary>
    public bool Drain(TimeSpan timeout)
    {
        try
        {
            _jobs.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
        }

        // Polled with Thread.Sleep rather than Thread.Join: the caller is Godot's main thread, probably an STA (Godot's Windows
        // display server initialises OLE for drag and drop; not verified, review 2026-11-29), and the CLR pumps messages
        // during a blocking wait on an STA thread, so the engine's window procedure could run in the middle of shutdown.
        // A sleep does not pump.
        var sw = Stopwatch.StartNew();
        while (_thread.IsAlive)
        {
            var left = timeout - sw.Elapsed;
            if (left <= TimeSpan.Zero) return false;
            Thread.Sleep(left < DrainPoll ? left : DrainPoll);
        }

        return true;
    }

    /// <summary>How often <see cref="Drain"/> looks whether the thread has finished (10 ms: closing waits at most this much longer than the work).</summary>
    private static readonly TimeSpan DrainPoll = TimeSpan.FromMilliseconds(10);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Drain(ShutdownDrain)) _jobs.Dispose();
    }

    private void Run()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            if (!_closing)
            {
                Finish(job, () => Process(job, Encode(job, PngEncoder.Level, withDib: true), copy: true));
                continue;
            }

            // Closing: this job and every one still queued (adding is complete, so the set is final) are encoded side by
            // side, then saved and copied in order as each encode is ready.
            var batch = new List<CaptureJob> { job };
            while (_jobs.TryTake(out var more)) batch.Add(more);
            var newest = Volatile.Read(ref _newestSequence);
            var encodes = batch.Select(j => Task.Run(() => _cancel.IsCancellationRequested ? null : Encode(j, PngEncoder.ClosingLevel, withDib: j.Sequence == newest))).ToArray();
            for (var i = 0; i < batch.Count; i++)
            {
                var j = batch[i];
                Finish(j, () =>
                {
                    var encoded = encodes[i].GetAwaiter().GetResult();
                    return encoded == null || _cancel.IsCancellationRequested
                        ? new(j.Sequence, null, CancelledReason, false, CancelledReason, j.Destination, j.Width, j.Height, TimeSpan.Zero)
                        : Process(j, encoded, copy: j.Sequence == newest);
                });
            }
        }
    }

    /// <summary>Runs one job's remaining work, turns an escaping exception into its failure, and publishes the outcome.</summary>
    private void Finish(CaptureJob job, Func<CaptureOutcome> work)
    {
        CaptureOutcome outcome;
        try
        {
            outcome = work();
        }
        catch (Exception e)
        {
            // An exception escaping a background thread would end the process: report it as this capture's failure.
            var why = "something went wrong (" + e.Message + ")";
            outcome = new(job.Sequence, null, why, false, why, job.Destination, job.Width, job.Height, TimeSpan.Zero);
        }

        // Pending drops before the outcome appears, so "nothing pending" is true by the time the last one is read.
        Interlocked.Decrement(ref _pending);
        _outcomes.Enqueue(outcome);
    }

    /// <summary>A job's PNG (and DIB when it will be copied) at <paramref name="level"/>, or the reason it couldn't be prepared; with the time it took.</summary>
    private sealed record Encoded(byte[]? Png, byte[]? Dib, string? Error, TimeSpan Took);

    private static Encoded Encode(CaptureJob job, System.IO.Compression.CompressionLevel level, bool withDib)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var png = PngEncoder.EncodeRgb(job.Rgba, job.Width, job.Height, level);
            var dib = withDib ? DibImage.FromRgba(job.Rgba, job.Width, job.Height) : null;
            return new(png, dib, null, sw.Elapsed);
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException)
        {
            return new(null, null, "the picture couldn't be prepared (" + e.Message + ")", sw.Elapsed);
        }
    }

    /// <summary>Saves and copies one encoded job (this thread). <paramref name="copy"/> false: a closing burst's earlier capture skips the clipboard.</summary>
    private CaptureOutcome Process(CaptureJob job, Encoded encoded, bool copy)
    {
        var sw = Stopwatch.StartNew();
        if (encoded.Png == null)
        {
            var why = encoded.Error ?? "the picture couldn't be prepared";
            return new(job.Sequence, null, why, false, why, job.Destination, job.Width, job.Height, encoded.Took + sw.Elapsed);
        }

        var png = encoded.Png;
        string? path = null, saveError;
        ScreenshotDestination dest;
        Interlocked.Exchange(ref _saving, 1); // before the cancel check: see SaveInProgress
        try
        {
            if (_cancel.IsCancellationRequested)
            {
                // The close stopped waiting before this save began: nothing is written (no folder, no .partial).
                return new(job.Sequence, null, CancelledReason, false, CancelledReason, job.Destination, job.Width, job.Height, encoded.Took + sw.Elapsed);
            }

            string? prepareError;
            (dest, prepareError) = ScreenshotDestination.Prepare(job.Destination, _localAppData);
            if (prepareError != null)
            {
                saveError = prepareError;
            }
            else
            {
                var saved = ScreenshotWriter.Save(dest.Folder, png, job.Local);
                (path, saveError) = (saved.Path, saved.Error);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _saving, 0);
        }

        ClipboardResult copied;
        if (!copy || encoded.Dib == null)
        {
            copied = new(false, SkippedCopyReason);
        }
        else
        {
            try
            {
                copied = _clipboard.SetImage(png, encoded.Dib, job.Width, job.Height, job.Sequence);
            }
            catch (Exception e)
            {
                // A clipboard implementation should report, not throw; if one does, the saved file still counts.
                copied = new(false, "the clipboard failed (" + e.Message + ")");
            }
        }

        return new(job.Sequence, path, path == null ? saveError ?? "not saved" : null, copied.Copied, copied.Copied ? null : copied.Error ?? "not copied", dest, job.Width, job.Height, encoded.Took + sw.Elapsed);
    }
}
