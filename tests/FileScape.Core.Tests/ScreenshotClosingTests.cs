using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using FileScape.Core.Capture;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-12 (A4, 2026-11-29): closing FileScape while captures are still being saved. The wait's policy
/// (<see cref="ClosingDrain"/>: a deadline that grows with the queue, capped, and a stall bound), and the worker's closing
/// mode (<see cref="ScreenshotWorker.BeginClosing"/>: the rest at the fast level in parallel, the clipboard only for the
/// newest; <see cref="ScreenshotWorker.CancelUnstarted"/>: unstarted jobs end as not saved and leave no file). Never the
/// real clipboard. The 4K burst timing is a Perf test (it reports the three ways side by side).
/// </summary>
public class ScreenshotClosingTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;
    private static readonly DateTime When = new(2026, 11, 29, 9, 0, 0, 0, DateTimeKind.Local);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(120); // hang guard, not a speed bound

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Theory]
    [InlineData(0, 2.0)]
    [InlineData(1, 2.0)]
    [InlineData(2, 3.0)]
    [InlineData(4, 6.0)]
    [InlineData(6, 9.0)]
    [InlineData(7, 10.0)]
    [InlineData(100, 10.0)]
    public void The_deadline_is_one_and_a_half_seconds_a_capture_between_two_and_ten(int pending, double seconds) =>
        ClosingDrain.DeadlineFor(pending).Should().Be(S(seconds));

    [Fact]
    public void Finishing_wins_even_at_the_deadline_and_the_deadline_is_fixed_at_the_close()
    {
        var d = new ClosingDrain(4, S(100));
        d.Deadline.Should().Be(S(6));
        d.Step(S(100.5), 4, 0).Should().Be(ClosingStep.Waiting);
        d.Step(S(101.5), 3, 1).Should().Be(ClosingStep.Waiting);
        d.Step(S(106), 0, 4).Should().Be(ClosingStep.AllFinished, "the work did finish in that frame");
        d.Step(S(200), 0, 4).Should().Be(ClosingStep.AllFinished);
    }

    [Fact]
    public void Progress_keeps_the_wait_going_until_the_deadline()
    {
        var d = new ClosingDrain(4, S(0));
        for (var t = 0.0; t < 6; t += 0.5) d.Step(S(t), 4 - (int)(t / 1.6), (int)(t / 1.6)).Should().Be(ClosingStep.Waiting, $"at {t} s");
        d.Step(S(6), 1, 3).Should().Be(ClosingStep.TimedOut);
    }

    [Fact]
    public void Nothing_finishing_for_five_seconds_is_a_stall_before_the_deadline()
    {
        var d = new ClosingDrain(6, S(10)); // deadline 9 s
        d.Step(S(11), 6, 0).Should().Be(ClosingStep.Waiting);
        d.Step(S(12), 5, 1).Should().Be(ClosingStep.Waiting, "a capture finished at 12 s");
        d.Step(S(16.9), 5, 1).Should().Be(ClosingStep.Waiting);
        d.Step(S(17), 5, 1).Should().Be(ClosingStep.Stalled, "5 s since the last progress");

        var still = new ClosingDrain(1, S(0)); // deadline 2 s comes first
        still.Step(S(2), 1, 0).Should().Be(ClosingStep.TimedOut);
    }

    /// <summary>A clipboard that records each call and can hold the first one until the test releases it; never the real one.</summary>
    private sealed class GatedClipboard : IImageClipboard
    {
        public ManualResetEventSlim Gate { get; } = new(false);
        public ConcurrentQueue<long> Calls { get; } = new();

        public ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence)
        {
            Calls.Enqueue(sequence);
            Gate.Wait(Generous);
            return new ClipboardResult(true, null);
        }
    }

    private static CaptureJob Job(long seq, string folder, int w = 6, int h = 4) =>
        new(seq, ScreenshotPngDecoder.Picture(w, h, (int)seq), w, h, When, new ScreenshotDestination(folder, DestinationSource.Configured, null));

    private static List<CaptureOutcome> Collect(ScreenshotWorker worker, int count)
    {
        var got = new List<CaptureOutcome>();
        var deadline = DateTime.UtcNow + Generous;
        while (got.Count < count && DateTime.UtcNow < deadline)
        {
            if (worker.TryTakeOutcome(out var o)) got.Add(o);
            else Thread.Sleep(2);
        }

        got.Should().HaveCount(count);
        return got;
    }

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Generous;
        while (!condition() && DateTime.UtcNow < deadline) Thread.Sleep(2);
        condition().Should().BeTrue();
    }

    [Fact]
    public void Closing_saves_the_rest_in_order_and_copies_only_the_newest()
    {
        using var t = new ScreenshotTempFolder();
        var clip = new GatedClipboard();
        using var worker = new ScreenshotWorker(clip, () => null);
        worker.Submit(Job(1, t.Root)).Should().BeTrue();
        WaitFor(() => clip.Calls.Count == 1); // job 1 is at the clipboard: it ran in the normal mode
        for (var s = 2; s <= 4; s++) worker.Submit(Job(s, t.Root)).Should().BeTrue();
        worker.BeginClosing();
        worker.Closing.Should().BeTrue();
        worker.Submit(Job(5, t.Root)).Should().BeFalse("closing: nothing new is accepted");
        clip.Gate.Set();

        var o = Collect(worker, 4);
        o.Select(x => x.Sequence).Should().Equal(1, 2, 3, 4);
        o.Should().OnlyContain(x => x.SavedPath != null && x.SaveError == null);
        clip.Calls.Should().Equal([1L, 4], "the closing burst's earlier captures skip the clipboard");
        o[1].Copied.Should().BeFalse();
        o[1].CopyError.Should().Be(ScreenshotWorker.SkippedCopyReason);
        o[3].Copied.Should().BeTrue();
        foreach (var x in o)
        {
            var opaque = ScreenshotPngDecoder.Picture(6, 4, (int)x.Sequence);
            for (var a = 3; a < opaque.Length; a += 4) opaque[a] = 255; // the PNG is RGB: alpha reads back opaque
            ScreenshotPngDecoder.Decode(File.ReadAllBytes(x.SavedPath!)).Rgba.Should().Equal(opaque, "the fast level changes the size, never the pixels");
        }

        worker.Pending.Should().Be(0);
        Directory.GetFiles(t.Root, "*.partial").Should().BeEmpty();
    }

    [Fact]
    public void Cancelling_ends_unstarted_jobs_as_not_saved_and_leaves_no_file()
    {
        using var t = new ScreenshotTempFolder();
        var clip = new GatedClipboard();
        using var worker = new ScreenshotWorker(clip, () => null);
        worker.Submit(Job(1, t.Root));
        WaitFor(() => clip.Calls.Count == 1); // job 1 has saved and is at the clipboard
        worker.Submit(Job(2, t.Sub("later")));
        worker.Submit(Job(3, t.Sub("later")));
        worker.BeginClosing();
        worker.CancelUnstarted();
        clip.Gate.Set();

        var o = Collect(worker, 3);
        o[0].SavedPath.Should().NotBeNull("it was already being saved");
        o.Skip(1).Should().OnlyContain(x => x.SavedPath == null && x.SaveError == ScreenshotWorker.CancelledReason && !x.Copied);
        clip.Calls.Should().Equal([1L]);
        Directory.Exists(t.Sub("later")).Should().BeFalse("an unstarted job creates nothing, not even its folder");
        Directory.GetFiles(t.Root, "*.partial").Should().BeEmpty();
        worker.Pending.Should().Be(0);
    }

    private static CaptureOutcome Outcome(long seq, bool saved) =>
        new(seq, saved ? $"/shots/{seq}.png" : null, saved ? null : "not saved", saved, saved ? null : "not copied",
            new ScreenshotDestination("/shots", DestinationSource.Configured, null), 6, 4, TimeSpan.Zero);

    /// <summary>
    /// A4 review (2026-11-29): a burst of four with one finished before the close, its outcome already read; the close is for
    /// the other three. One is saved, one fails, one is never finished: "1 saved, 2 not saved", never the earlier capture
    /// counted as saved during the wait, never a negative count.
    /// </summary>
    [Fact]
    public void The_closing_counts_cover_only_the_captures_unfinished_at_the_close()
    {
        var ledger = new CaptureLedger();
        var seq = new long[4];
        for (var i = 0; i < 4; i++) ledger.TryAccept(out seq[i]).Should().Be(AcceptResult.Accepted);
        for (var i = 0; i < 4; i++) ledger.AcquireSucceeded(seq[i]);
        ledger.Completed(Outcome(seq[0], saved: true)); // finished before the close (the app reads queued outcomes first)

        var t = new ClosingTally(ledger);
        t.PendingAtClose.Should().Be(3);
        (t.Pending, t.Finished, t.Saved, t.NotSaved()).Should().Be((3, 0, 0, 3));

        ledger.Completed(Outcome(seq[1], saved: true));
        ledger.Completed(Outcome(seq[1], saved: true)); // a repeat is ignored by the ledger, so here too
        ledger.Completed(Outcome(seq[2], saved: false));
        (t.Pending, t.Finished, t.Saved, t.NotSaved()).Should().Be((1, 2, 1, 2));
        t.NotSaved(stillWriting: 1).Should().Be(1, "the last one may still be written");
        t.NotSaved(stillWriting: 5).Should().Be(1, "at most the unfinished ones can still be writing");

        ledger.Completed(Outcome(seq[3], saved: true));
        (t.Pending, t.Finished, t.Saved, t.NotSaved()).Should().Be((0, 3, 2, 1));
        t.NotSaved(stillWriting: 1).Should().Be(1, "nothing is unfinished, so nothing can still be writing");
    }

    /// <summary>
    /// Requests accepted but still waiting for their frame at the close are in the count (the app takes them during the
    /// wait); one whose frame then fails is finished and not saved.
    /// </summary>
    [Fact]
    public void Requests_still_waiting_for_their_frame_count_as_unfinished()
    {
        var ledger = new CaptureLedger();
        ledger.TryAccept(out var a);
        ledger.TryAccept(out var b);
        ledger.AcquireStarted(a);
        var t = new ClosingTally(ledger);
        t.PendingAtClose.Should().Be(2);
        ledger.AcquireSucceeded(a);
        ledger.AcquireFailed(b, "FileScape is closing");
        (t.Pending, t.Finished, t.Saved).Should().Be((1, 1, 0));
        ledger.Completed(Outcome(a, saved: true));
        (t.Pending, t.Finished, t.Saved, t.NotSaved()).Should().Be((0, 2, 1, 1));
    }

    /// <summary>
    /// <see cref="ScreenshotWorker.SaveInProgress"/> (the closing log's "1 still being written"): true while a save is
    /// preparing its folder, false otherwise; after <see cref="ScreenshotWorker.CancelUnstarted"/> the jobs not saving end
    /// with no file. The save is held in the fallback lookup: a default destination that is a file falls back to local
    /// app data, whose lookup the test gates.
    /// </summary>
    [Fact]
    public void A_save_in_progress_is_reported_and_the_rest_end_without_a_file_once_cancelled()
    {
        using var t = new ScreenshotTempFolder();
        var blocked = t.Sub("blocked");
        File.WriteAllText(blocked, "a file where the default folder would be");
        using var gate = new ManualResetEventSlim(false);
        using var inLookup = new ManualResetEventSlim(false);
        var clip = new GatedClipboard();
        clip.Gate.Set();
        using var worker = new ScreenshotWorker(clip, () =>
        {
            inLookup.Set();
            gate.Wait(Generous);
            return t.Sub("appdata");
        });
        worker.SaveInProgress.Should().BeFalse();
        worker.Submit(new CaptureJob(1, ScreenshotPngDecoder.Picture(6, 4, 1), 6, 4, When, new ScreenshotDestination(blocked, DestinationSource.Default, null))).Should().BeTrue();
        inLookup.Wait(Generous).Should().BeTrue();
        worker.SaveInProgress.Should().BeTrue("job 1 is preparing its folder");
        worker.Submit(Job(2, t.Sub("later"))).Should().BeTrue();
        worker.BeginClosing();
        worker.CancelUnstarted();
        worker.SaveInProgress.Should().BeTrue("job 1's save had begun before the cancel");
        gate.Set();

        var o = Collect(worker, 2);
        o[0].SavedPath.Should().NotBeNull("a save already under way finishes");
        o[1].SaveError.Should().Be(ScreenshotWorker.CancelledReason);
        Directory.Exists(t.Sub("later")).Should().BeFalse();
        WaitFor(() => !worker.SaveInProgress);
        worker.Pending.Should().Be(0);
    }

    /// <summary>
    /// A4's measurement: four 3840×2160 captures (the ledger's bound) through the worker to disk, three ways — the normal
    /// mode (Optimal, one at a time), Fastest one at a time (encode, DIB, save, as the worker does), and the closing mode
    /// (Fastest, encodes in parallel, one DIB). Both pictures: a smooth gradient with light noise (like a rendered frame)
    /// and pure noise (the worst case). A hang guard, not a speed claim; the figures go to the test output.
    /// </summary>
    [Fact]
    [Trait(TestKinds.Trait, TestKinds.Perf)]
    public void A_four_capture_4K_burst_at_optimal_fastest_and_closing_mode()
    {
        const int w = 3840, h = 2160, n = 4;
        PngEncoder.EncodeRgb(ScreenshotPngDecoder.Picture(64, 64, 1), 64, 64); // JIT warm-up
        foreach (var gradient in new[] { true, false })
        {
            var frames = Enumerable.Range(1, n).Select(i => ScreenshotPngDecoder.Picture(w, h, 40 + i, gradient)).ToArray();
            CaptureJob Big(int i, string folder) => new(i + 1, frames[i], w, h, When, new ScreenshotDestination(folder, DestinationSource.Configured, null));
            var name = gradient ? "gradient+noise" : "random noise";

            // 1. Normal mode: the worker as during play.
            using (var t = new ScreenshotTempFolder())
            {
                var clip = new RecordingImageClipboard();
                using var worker = new ScreenshotWorker(clip, () => null);
                var sw = Stopwatch.StartNew();
                for (var i = 0; i < n; i++) worker.Submit(Big(i, t.Root));
                var o = Collect(worker, n);
                Report(name, "Optimal, sequential (play)", sw.Elapsed, o);
            }

            // 2. Fastest, one at a time, the same steps as the worker's (encode, DIB, save).
            using (var t = new ScreenshotTempFolder())
            {
                var sw = Stopwatch.StartNew();
                long bytes = 0;
                for (var i = 0; i < n; i++)
                {
                    var png = PngEncoder.EncodeRgb(frames[i], w, h, CompressionLevel.Fastest);
                    DibImage.FromRgba(frames[i], w, h);
                    ScreenshotWriter.Save(t.Root, png, When).Path.Should().NotBeNull();
                    bytes += png.Length;
                }

                _out.WriteLine($"{name}: Fastest, sequential: {sw.Elapsed.TotalMilliseconds:0} ms for {n} ({bytes / 1e6 / n:0.0} MB each)");
            }

            // 3. Closing mode: the worker held on a tiny first job, the four queued, the close begins, then it is released.
            using (var t = new ScreenshotTempFolder())
            {
                var clip = new GatedClipboard();
                using var worker = new ScreenshotWorker(clip, () => null);
                worker.Submit(Job(100, t.Root));
                WaitFor(() => clip.Calls.Count == 1);
                for (var i = 0; i < n; i++) worker.Submit(Big(i, t.Root) with { Sequence = 101 + i });
                worker.BeginClosing();
                var sw = Stopwatch.StartNew();
                clip.Gate.Set();
                var o = Collect(worker, n + 1).Skip(1).ToList();
                Report(name, $"closing mode (Fastest, parallel, {Environment.ProcessorCount} cores)", sw.Elapsed, o);
                clip.Calls.Should().Equal([100L, 104]);
            }
        }

        void Report(string picture, string mode, TimeSpan took, List<CaptureOutcome> o)
        {
            o.Should().OnlyContain(x => x.SavedPath != null);
            var mb = o.Average(x => new FileInfo(x.SavedPath!).Length) / 1e6;
            _out.WriteLine($"{picture}: {mode}: {took.TotalMilliseconds:0} ms for {o.Count} ({mb:0.0} MB each; worker times {string.Join(", ", o.Select(x => x.Work.TotalMilliseconds.ToString("0")))} ms)");
            took.Should().BeLessThan(TimeSpan.FromSeconds(120), "a hang guard");
        }
    }
}
