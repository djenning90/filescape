using FileScape.Core.Capture;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-09, SHOT-10 (AD-101): the capture ledger. Earlier feedback is hidden at once when a capture is accepted; a
/// completion never shows while a newer capture is outstanding or acquiring; at most
/// <see cref="CaptureLedger.MaxOutstandingCaptures"/> captures are unfinished and a refusal is reported, never hidden
/// behind a success; a burst is summarised honestly.
/// </summary>
public class ScreenshotLedgerTests
{
    private static readonly ScreenshotDestination Pictures = new(Path.Combine("P", "FileScape", "Screenshots"), DestinationSource.Default, null);
    private static readonly ScreenshotDestination Local = new(Path.Combine("L", "FileScape", "Screenshots"), DestinationSource.Fallback, "Pictures unavailable");

    private static string Name(long seq) => $"FileScape 2026-11-29 14-03-07.12{seq}.png";

    private static CaptureOutcome Done(long seq, bool saved = true, bool copied = true, string? saveError = null, string? copyError = null, ScreenshotDestination? dest = null)
    {
        var d = dest ?? Pictures;
        return new CaptureOutcome(seq, saved ? Path.Combine(d.Folder, Name(seq)) : null, saved ? null : saveError ?? "can't write to D:\\Shots (no permission)",
            copied, copied ? null : copyError ?? "the clipboard is busy", d, 1600, 900, TimeSpan.FromMilliseconds(120));
    }

    /// <summary>Accepts, acquires and hands one capture to the worker, as the app does.</summary>
    private static long Take(CaptureLedger l)
    {
        l.TryAccept(out var seq).Should().Be(AcceptResult.Accepted);
        l.AcquireStarted(seq);
        l.AcquireSucceeded(seq);
        return seq;
    }

    [Fact]
    public void One_capture_saved_and_copied_names_the_file_and_offers_its_folder()
    {
        var l = new CaptureLedger();
        l.TryAccept(out var seq).Should().Be(AcceptResult.Accepted);
        seq.Should().Be(1);
        l.HideFeedback.Should().BeTrue("earlier feedback goes before the frame is acquired");
        l.TakeHide().Should().BeTrue();
        l.TakeHide().Should().BeFalse("consumed");
        l.AcquireStarted(seq);
        l.TakeFeedback().Should().BeNull("still acquiring");
        l.AcquireSucceeded(seq);
        l.TakeFeedback().Should().BeNull("still saving");
        l.Completed(Done(seq));
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot saved and copied · " + Name(1));
        f.Tone.Should().Be(FeedbackTone.Success);
        f.RevealPath.Should().Be(Path.Combine(Pictures.Folder, Name(1)));
        l.TakeFeedback().Should().BeNull("shown once");
        (l.Accepted, l.Saved, l.Copied, l.Failed, l.Refused, l.Outstanding).Should().Be((1, 1, 1, 0, 0, 0));
    }

    [Fact]
    public void Partial_results_say_exactly_what_happened()
    {
        var l = new CaptureLedger();
        l.Completed(Done(Take(l), copied: false));
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot saved · not copied: the clipboard is busy");
        f.Tone.Should().Be(FeedbackTone.Partial);
        f.RevealPath.Should().NotBeNull();

        l.Completed(Done(Take(l), saved: false));
        f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot copied · not saved: can't write to D:\\Shots (no permission)");
        f.Tone.Should().Be(FeedbackTone.Partial);
        f.RevealPath.Should().BeNull("nothing to show in a folder");

        l.Completed(Done(Take(l), saved: false, copied: false, saveError: "D:\\Shots isn't available"));
        f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot failed · not saved: D:\\Shots isn't available · not copied: the clipboard is busy");
        f.Tone.Should().Be(FeedbackTone.Failure);
        l.Failed.Should().Be(1);
    }

    [Fact]
    public void A_fallback_folder_is_disclosed()
    {
        var l = new CaptureLedger();
        l.Completed(Done(Take(l), dest: Local));
        l.TakeFeedback()!.Text.Should().Be($"Screenshot saved and copied · {Name(1)} · Pictures unavailable, saved in {Local.Folder}");
    }

    [Fact]
    public void Beyond_four_unfinished_captures_a_request_is_refused_and_the_refusal_is_reported()
    {
        var l = new CaptureLedger();
        var seqs = Enumerable.Range(0, CaptureLedger.MaxOutstandingCaptures).Select(_ => Take(l)).ToList();
        CaptureLedger.MaxOutstandingCaptures.Should().Be(4);
        l.Outstanding.Should().Be(4);
        l.TakeHide();
        l.TryAccept(out var refused).Should().Be(AcceptResult.RefusedBusy);
        refused.Should().Be(0);
        l.HideFeedback.Should().BeFalse("a refusal does not count as a new capture");
        l.Refused.Should().Be(1);
        l.LatestAccepted.Should().Be(4);
        foreach (var s in seqs) l.Completed(Done(s));
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("4 screenshots saved · the latest is on the clipboard · 1 not taken: still saving earlier pictures");
        f.Tone.Should().Be(FeedbackTone.Partial, "a request was not taken");
        f.RevealPath.Should().EndWith(Name(4));

        l.TryAccept(out _).Should().Be(AcceptResult.Accepted, "room again");
    }

    [Fact]
    public void A_stale_completion_never_shows_while_a_newer_capture_is_outstanding_or_acquiring()
    {
        var l = new CaptureLedger();
        var first = Take(l);
        l.TryAccept(out var second).Should().Be(AcceptResult.Accepted);
        l.AcquireStarted(second);
        l.Completed(Done(first));
        l.TakeFeedback().Should().BeNull("the second capture is being acquired: no feedback may be drawn into its frame");
        l.AcquireSucceeded(second);
        l.TakeFeedback().Should().BeNull("the second is still being saved");
        l.Completed(Done(second));
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("2 screenshots saved · the latest is on the clipboard");
        f.RevealPath.Should().EndWith(Name(2));
        f.Tone.Should().Be(FeedbackTone.Success);
    }

    [Fact]
    public void A_burst_with_mixed_results_counts_each_kind()
    {
        var l = new CaptureLedger();
        var a = Take(l);
        var b = Take(l);
        var c = Take(l);
        l.Completed(Done(a));
        l.Completed(Done(b, saved: false, saveError: "the disk is full (D:\\Shots)"));
        l.Completed(Done(c, copied: false));
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("2 of 3 screenshots saved · the clipboard holds an earlier one · 1 not copied: the clipboard is busy · 1 not saved: the disk is full (D:\\Shots)");
        f.Tone.Should().Be(FeedbackTone.Partial);
        f.RevealPath.Should().EndWith(Name(3), "the latest saved file");

        var x = Take(l);
        var y = Take(l);
        l.Completed(Done(x, saved: false, copied: false));
        l.Completed(Done(y, saved: false, copied: false));
        f = l.TakeFeedback()!;
        f.Text.Should().Be("2 screenshots failed · not saved: can't write to D:\\Shots (no permission) · not copied: the clipboard is busy");
        f.Tone.Should().Be(FeedbackTone.Failure);
        f.RevealPath.Should().BeNull();

        var p = Take(l);
        var q = Take(l);
        l.Completed(Done(p, copied: false));
        l.Completed(Done(q));
        l.TakeFeedback()!.Text.Should().Be("2 screenshots saved · the latest is on the clipboard · 1 not copied: the clipboard is busy");

        var m = Take(l);
        var n = Take(l);
        l.Completed(Done(m, copied: false));
        l.Completed(Done(n, copied: false));
        l.TakeFeedback()!.Text.Should().Be("2 screenshots saved · not copied: the clipboard is busy");
    }

    [Fact]
    public void A_failed_acquisition_finishes_the_capture_and_is_reported()
    {
        var l = new CaptureLedger();
        l.TryAccept(out var seq);
        l.AcquireStarted(seq);
        l.AcquireFailed(seq, "the frame didn't arrive in time");
        l.Outstanding.Should().Be(0);
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot not taken: the frame didn't arrive in time");
        f.Tone.Should().Be(FeedbackTone.Failure);
        l.Failed.Should().Be(1);

        var ok = Take(l);
        l.TryAccept(out var bad);
        l.AcquireStarted(bad);
        l.AcquireFailed(bad, "the frame didn't arrive in time");
        l.Completed(Done(ok));
        l.TakeFeedback()!.Text.Should().Be($"Screenshot saved and copied · {Name(ok)} · 1 not taken: the frame didn't arrive in time");
    }

    [Fact]
    public void A_refusal_alone_is_reported_at_once()
    {
        var l = new CaptureLedger();
        l.NotTaken("a dialog is open");
        var f = l.TakeFeedback()!;
        f.Text.Should().Be("Screenshot not taken: a dialog is open");
        f.Tone.Should().Be(FeedbackTone.Failure);
        f.RevealPath.Should().BeNull();
        l.NotTaken(CaptureLedger.BusyReason);
        l.NotTaken(CaptureLedger.BusyReason);
        l.TakeFeedback()!.Text.Should().Be("2 screenshots not taken: still saving earlier pictures");
        l.Refused.Should().Be(3);
        CaptureLedger.BusyReason.Should().Be("still saving earlier pictures");
    }

    [Fact]
    public void Unknown_or_repeated_completions_are_ignored()
    {
        var l = new CaptureLedger();
        var s = Take(l);
        l.Completed(Done(99));
        l.TakeFeedback().Should().BeNull("99 was never accepted; 1 is still outstanding");
        l.Completed(Done(s));
        l.Completed(Done(s));
        l.TakeFeedback()!.Text.Should().StartWith("Screenshot saved and copied");
        l.TakeFeedback().Should().BeNull();
        l.Saved.Should().Be(1);
    }
}
