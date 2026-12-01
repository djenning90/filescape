using FileScape.Core.Shell;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// PD-2 (Milestone C, C4 in the reading view): the reader's Open button, Open from the reader and its web links follow
/// the shell's capabilities, and every shell outcome is presented by one rule (<see cref="ShellOutcome"/>). With
/// Windows' capabilities and on synthetic data the reader is exactly as before; where the shell cannot open, nothing is
/// asked and the refusal is "not available here", never a failure.
/// </summary>
public class ReaderActionsTests
{
    private static readonly ShellCapabilities Files = new(true, true, false, true, "Files"); // an adapter that opens, with no opener name

    [Fact]
    public void With_windows_the_button_is_as_before()
    {
        ReaderActions.OpenButton(hasPath: true, liveData: true, ShellCapabilities.Windows)
            .Should().Be(new ReaderOpenButton(true, true, "Open with Windows ↗ (Enter)", "Leaves FileScape: opens this file with the app Windows uses for it."));
        ReaderActions.OpenButton(hasPath: false, liveData: true, ShellCapabilities.Windows).Visible.Should().BeFalse("nothing to open without a file");
    }

    [Fact]
    public void Synthetic_data_keeps_the_windows_button_whatever_the_shell()
    {
        ReaderActions.OpenButton(true, liveData: false, ShellCapabilities.None)
            .Should().Be(ReaderActions.OpenButton(true, liveData: true, ShellCapabilities.Windows), "the mock shell only describes, as the card's");
    }

    [Fact]
    public void Without_a_shell_adapter_the_button_is_off_and_says_why()
    {
        var b = ReaderActions.OpenButton(true, liveData: true, ShellCapabilities.None);
        b.Visible.Should().BeTrue();
        b.Enabled.Should().BeFalse();
        b.Label.Should().NotContain("Windows");
        b.Tooltip.Should().StartWith("Not available here").And.Contain("docs/porting.md");
    }

    [Fact]
    public void A_shell_without_an_opener_name_gets_generic_wording()
    {
        var b = ReaderActions.OpenButton(true, liveData: true, Files);
        b.Should().Be(new ReaderOpenButton(true, true, "Open ↗ (Enter)", "Leaves FileScape: opens this file with its default app."));
        ReaderActions.DecideOpen("/home/a/run.sh.exe", isSelection: false, liveData: true, Files).Question
            .Should().Be("“run.sh.exe” can run a program or script.\nIt will run with your permissions.\n\nOpen it?");
    }

    [Fact]
    public void With_windows_open_from_the_reader_is_as_before()
    {
        ReaderActions.DecideOpen(@"C:\p\notes.md", isSelection: true, liveData: true, ShellCapabilities.Windows).Should().Be(new ReaderOpenDecision(ReaderOpenStep.OpenSelection));
        ReaderActions.DecideOpen(@"C:\p\notes.md", isSelection: false, liveData: true, ShellCapabilities.Windows).Should().Be(new ReaderOpenDecision(ReaderOpenStep.Open));
        ReaderActions.DecideOpen(@"C:\p\setup.exe", isSelection: false, liveData: true, ShellCapabilities.Windows).Should().Be(new ReaderOpenDecision(ReaderOpenStep.Confirm,
            Question: "“setup.exe” can run a program or script.\nWindows will execute it with your permissions.\n\nOpen it with Windows?"));
        ReaderActions.Refuse(liveData: true, ShellCapabilities.Windows).Should().BeNull();
    }

    [Fact]
    public void Without_a_shell_adapter_open_is_refused_before_any_question()
    {
        foreach (var (path, selection) in new[] { (@"C:\p\setup.exe", false), ("/home/a/setup.exe", false), ("/home/a/notes.md", true) })
        {
            var d = ReaderActions.DecideOpen(path, selection, liveData: true, ShellCapabilities.None);
            d.Step.Should().Be(ReaderOpenStep.Unsupported, path);
            d.Question.Should().BeNull("nothing is asked for an action that cannot happen here");
            d.Refusal!.Unsupported.Should().BeTrue();
            d.Refusal.Succeeded.Should().BeFalse();
            d.Refusal.WasMock.Should().BeFalse();
        }

        ReaderActions.Refuse(liveData: true, ShellCapabilities.None)!.Unsupported.Should().BeTrue("web links too");
    }

    [Fact]
    public void Synthetic_data_goes_to_the_mock_shell_as_before()
    {
        ReaderActions.Refuse(liveData: false, ShellCapabilities.None).Should().BeNull();
        ReaderActions.DecideOpen("/a/setup.exe", false, liveData: false, ShellCapabilities.None).Should()
            .Be(ReaderActions.DecideOpen("/a/setup.exe", false, liveData: true, ShellCapabilities.Windows));
    }

    [Fact]
    public void Shell_outcomes_are_presented_by_one_rule()
    {
        ShellOutcome.Of(new ShellResult(true, false, "Opened with Windows: C:\\a")).Should().Be(new ShellReport("Opened with Windows: C:\\a", ShellTone.Succeeded));
        ShellOutcome.Of(new ShellResult(false, true, "MOCK — x")).Should().Be(new ShellReport("MOCK — x", ShellTone.Mock));
        ShellOutcome.Of(new ShellResult(false, false, "Could not open a")).Should().Be(new ShellReport("Could not open a", ShellTone.Failed));
        var unsupported = ShellOutcome.Of(new ShellResult(false, false, "FileScape cannot open x on Linux yet") { Unsupported = true });
        unsupported.Should().Be(new ShellReport("Not available here. FileScape cannot open x on Linux yet", ShellTone.Unsupported));
        unsupported.StaysLong.Should().BeTrue();
        ShellOutcome.Of(new ShellResult(false, false, "x")).StaysLong.Should().BeTrue();
        ShellOutcome.Of(new ShellResult(true, false, "x")).StaysLong.Should().BeFalse();
        ShellOutcome.Of(new ShellResult(false, true, "x")).StaysLong.Should().BeFalse();
        ShellOutcome.Of(ShellOutcome.NotAvailable("open files")).Tone.Should().Be(ShellTone.Unsupported);
    }
}
