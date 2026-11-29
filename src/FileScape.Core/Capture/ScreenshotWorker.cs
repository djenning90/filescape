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
/// Preserve: one job's failure (encoding, saving, the clipboard) never stops the thread or the next job, and a save failure
/// never skips the clipboard, nor the other way round; the thread is a background thread, so a drain that times out cannot
/// keep the process alive; <see cref="Drain"/> stops accepting before it waits.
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

    /// <summary>Queues <paramref name="job"/>; false once draining or disposed (the caller reports it as not taken).</summary>
    public bool Submit(CaptureJob job)
    {
        Interlocked.Increment(ref _pending);
        try
        {
            if (_jobs.TryAdd(job)) return true;
        }
        catch (InvalidOperationException)
        {
            // Adding was completed (shutting down), or the queue is disposed (ObjectDisposedException is one too).
        }

        Interlocked.Decrement(ref _pending);
        return false;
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
            CaptureOutcome outcome;
            try
            {
                outcome = Process(job);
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
    }

    private CaptureOutcome Process(CaptureJob job)
    {
        var sw = Stopwatch.StartNew();
        byte[] png, dib;
        try
        {
            png = PngEncoder.EncodeRgb(job.Rgba, job.Width, job.Height);
            dib = DibImage.FromRgba(job.Rgba, job.Width, job.Height);
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException)
        {
            var why = "the picture couldn't be prepared (" + e.Message + ")";
            return new(job.Sequence, null, why, false, why, job.Destination, job.Width, job.Height, sw.Elapsed);
        }

        string? path = null, saveError;
        var (dest, prepareError) = ScreenshotDestination.Prepare(job.Destination, _localAppData);
        if (prepareError != null)
        {
            saveError = prepareError;
        }
        else
        {
            var saved = ScreenshotWriter.Save(dest.Folder, png, job.Local);
            (path, saveError) = (saved.Path, saved.Error);
        }

        ClipboardResult copy;
        try
        {
            copy = _clipboard.SetImage(png, dib, job.Width, job.Height, job.Sequence);
        }
        catch (Exception e)
        {
            // A clipboard implementation should report, not throw; if one does, the saved file still counts.
            copy = new(false, "the clipboard failed (" + e.Message + ")");
        }

        return new(job.Sequence, path, path == null ? saveError ?? "not saved" : null, copy.Copied, copy.Copied ? null : copy.Error ?? "not copied", dest, job.Width, job.Height, sw.Elapsed);
    }
}
