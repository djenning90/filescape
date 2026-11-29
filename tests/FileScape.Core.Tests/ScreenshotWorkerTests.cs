using System.Collections.Concurrent;
using FileScape.Core.Capture;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-05, SHOT-10, SHOT-12 (AD-101): the one background worker encodes, saves and copies in submission order; a save
/// failure still copies and a copy failure still saves; draining waits for the queue within a bound. Never the real
/// clipboard: a test fake or <see cref="RecordingImageClipboard"/>.
/// </summary>
public class ScreenshotWorkerTests
{
    private static readonly DateTime When = new(2026, 11, 29, 9, 0, 0, 0, DateTimeKind.Local);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60); // hang guard, not a speed bound

    /// <summary>A clipboard that records each call (sequence, bytes, thread) and answers as the test says; never the real one.</summary>
    private sealed class FakeClipboard(Func<long, ClipboardResult> answer) : IImageClipboard
    {
        public ConcurrentQueue<(long Seq, byte[] Png, byte[] Dib, int Thread)> Calls { get; } = new();

        public ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence)
        {
            Calls.Enqueue((sequence, png, dib, Environment.CurrentManagedThreadId));
            return answer(sequence);
        }
    }

    private static CaptureJob Job(long seq, string folder, int w = 4, int h = 3, DestinationSource source = DestinationSource.Configured) =>
        new(seq, ScreenshotPngDecoder.Picture(w, h, (int)seq), w, h, When, new ScreenshotDestination(folder, source, null));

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

    [Fact]
    public void Jobs_are_saved_and_copied_in_submission_order_on_one_thread()
    {
        using var t = new ScreenshotTempFolder();
        var clip = new FakeClipboard(_ => new ClipboardResult(true, null));
        using var worker = new ScreenshotWorker(clip, () => t.Sub("Local"));
        for (var s = 1; s <= 6; s++) worker.Submit(Job(s, t.Root)).Should().BeTrue();
        var outcomes = Collect(worker, 6);
        outcomes.Select(o => o.Sequence).Should().Equal(1, 2, 3, 4, 5, 6);
        clip.Calls.Select(c => c.Seq).Should().Equal([1L, 2, 3, 4, 5, 6], "the clipboard ends with the latest");
        clip.Calls.Select(c => c.Thread).Distinct().Should().ContainSingle("one worker thread (the clipboard's STA thread on Windows)");
        clip.Calls.Select(c => c.Thread).Should().NotContain(Environment.CurrentManagedThreadId);
        outcomes.Should().OnlyContain(o => o.SavedPath != null && o.Copied && o.SaveError == null && o.CopyError == null);
        outcomes.Select(o => o.SavedPath).Distinct().Should().HaveCount(6, "same millisecond, distinct files");
        worker.Pending.Should().Be(0);

        foreach (var (o, call) in outcomes.Zip(clip.Calls))
        {
            File.ReadAllBytes(o.SavedPath!).Should().Equal(call.Png, "the file and the clipboard get the same PNG");
            var decoded = ScreenshotPngDecoder.Decode(call.Png);
            decoded.Width.Should().Be(4);
            call.Dib.Length.Should().Be(40 + 4 * 3 * 4);
            (o.Width, o.Height).Should().Be((4, 3));
        }
    }

    [Fact]
    public void A_save_failure_still_copies()
    {
        using var t = new ScreenshotTempFolder();
        var file = t.Sub("not a folder");
        File.WriteAllText(file, "x");
        var clip = new FakeClipboard(_ => new ClipboardResult(true, null));
        using var worker = new ScreenshotWorker(clip, () => t.Sub("Local"));
        worker.Submit(Job(1, file));
        var o = Collect(worker, 1)[0];
        o.SavedPath.Should().BeNull();
        o.SaveError.Should().Contain("not a folder");
        o.Copied.Should().BeTrue();
        Directory.Exists(t.Sub("Local")).Should().BeFalse("a chosen folder is never redirected");
    }

    [Fact]
    public void A_clipboard_failure_or_crash_still_saves()
    {
        using var t = new ScreenshotTempFolder();
        var clip = new FakeClipboard(s => s == 1 ? new ClipboardResult(false, "the clipboard is busy") : throw new InvalidOperationException("boom"));
        using var worker = new ScreenshotWorker(clip, () => t.Sub("Local"));
        worker.Submit(Job(1, t.Root));
        worker.Submit(Job(2, t.Root));
        var o = Collect(worker, 2);
        o[0].SavedPath.Should().NotBeNull();
        o[0].Copied.Should().BeFalse();
        o[0].CopyError.Should().Be("the clipboard is busy");
        o[1].SavedPath.Should().NotBeNull();
        o[1].CopyError.Should().Contain("boom");
    }

    [Fact]
    public void The_default_destination_falls_back_and_the_outcome_says_where()
    {
        using var t = new ScreenshotTempFolder();
        var blocked = t.Sub("Pictures");
        Directory.CreateDirectory(blocked);
        File.WriteAllText(Path.Combine(blocked, "FileScape"), "in the way");
        var dest = ScreenshotDestination.Resolve(null, () => blocked, () => t.Sub("Local"));
        var clip = new RecordingImageClipboard();
        using var worker = new ScreenshotWorker(clip, () => t.Sub("Local"));
        worker.Submit(Job(1, "", 2, 2) with { Destination = dest });
        var o = Collect(worker, 1)[0];
        o.UsedDestination.Source.Should().Be(DestinationSource.Fallback);
        o.SavedPath.Should().StartWith(Path.Combine(t.Sub("Local"), "FileScape", "Screenshots"));
        clip.Records.Should().ContainSingle().Which.Sequence.Should().Be(1);
    }

    [Fact]
    public void A_bad_job_reports_both_failures_instead_of_stopping_the_worker()
    {
        using var t = new ScreenshotTempFolder();
        var clip = new FakeClipboard(_ => new ClipboardResult(true, null));
        using var worker = new ScreenshotWorker(clip, () => null);
        worker.Submit(new CaptureJob(1, new byte[5], 4, 4, When, new ScreenshotDestination(t.Root, DestinationSource.Configured, null)));
        worker.Submit(Job(2, t.Root));
        var o = Collect(worker, 2);
        o[0].SavedPath.Should().BeNull();
        o[0].Copied.Should().BeFalse();
        o[0].SaveError.Should().NotBeNullOrEmpty();
        o[1].SavedPath.Should().NotBeNull("the worker carries on");
    }

    [Fact]
    public void Drain_finishes_the_queue_then_refuses_new_work()
    {
        using var t = new ScreenshotTempFolder();
        var gate = new ManualResetEventSlim(false);
        var clip = new FakeClipboard(_ =>
        {
            gate.Wait(Generous);
            return new ClipboardResult(true, null);
        });
        var worker = new ScreenshotWorker(clip, () => null);
        for (var s = 1; s <= 3; s++) worker.Submit(Job(s, t.Root));
        worker.Pending.Should().BeGreaterThan(0);
        worker.Drain(TimeSpan.FromMilliseconds(50)).Should().BeFalse("the clipboard is still held");
        worker.Submit(Job(9, t.Root)).Should().BeFalse("shutting down: nothing new is accepted");
        gate.Set();
        worker.Drain(Generous).Should().BeTrue();
        worker.Pending.Should().Be(0);
        var outcomes = new List<CaptureOutcome>();
        while (worker.TryTakeOutcome(out var o)) outcomes.Add(o);
        outcomes.Select(o => o.Sequence).Should().Equal(1, 2, 3);
        Directory.GetFiles(t.Root, "*.png").Should().HaveCount(3);
        Directory.GetFiles(t.Root, "*.partial").Should().BeEmpty();
        worker.Dispose();
        worker.Dispose();
    }

    [Fact]
    public void The_recording_clipboard_logs_sequence_size_and_a_hash_and_the_unsupported_one_says_why()
    {
        var rec = new RecordingImageClipboard();
        byte[] png = [1, 2, 3];
        rec.SetImage(png, new byte[56], 2, 2, 7).Should().Be(new ClipboardResult(true, null));
        var r = rec.Records.Should().ContainSingle().Subject;
        (r.Sequence, r.Width, r.Height, r.PngBytes, r.DibBytes).Should().Be((7L, 2, 2, 3, 56));
        r.PngSha256.Should().Be("039058c6f2c0cb49", "the first 16 hex digits of SHA-256(01 02 03)");
        rec.Describe().Should().Be("7:2x2:039058c6f2c0cb49");

        var no = new UnsupportedImageClipboard().SetImage(png, [], 1, 1, 1);
        no.Copied.Should().BeFalse();
        no.Error.Should().Be("copying pictures isn't supported on this system");
    }
}
