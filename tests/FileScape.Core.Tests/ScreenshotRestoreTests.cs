using FileScape.Core.Capture;
using FileScape.Core.Interaction;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-03 (AD-100): what the capture changes is undone in reverse order, every step even when one throws; input that
/// arrives while the frame is frozen is kept (releases always) within a bound and replayed afterwards.
/// </summary>
public class ScreenshotRestoreTests
{
    [Fact]
    public void Undo_steps_run_in_reverse_order_once()
    {
        var log = new List<string>();
        var r = new CaptureRestore();
        r.Push("freeze", () => log.Add("freeze"));
        r.Push("markers", () => log.Add("markers"));
        r.Push("cull mask", () => log.Add("cull mask"));
        r.Count.Should().Be(3);
        r.Run().Should().BeEmpty();
        log.Should().Equal("cull mask", "markers", "freeze");
        r.Count.Should().Be(0);
        r.Run().Should().BeEmpty("a second run has nothing left to undo");
        log.Should().HaveCount(3);
    }

    [Fact]
    public void Every_step_runs_even_when_some_throw_and_the_failures_are_named()
    {
        var log = new List<string>();
        var r = new CaptureRestore();
        r.Push("camera", () => log.Add("camera"));
        r.Push("markers", () => throw new InvalidOperationException("node freed"));
        r.Push("input", () => log.Add("input"));
        r.Push("interface", () => throw new NullReferenceException());
        var failures = r.Run();
        log.Should().Equal("input", "camera");
        failures.Should().HaveCount(2);
        failures[0].Should().StartWith("interface: ");
        failures[1].Should().Be("markers: node freed");
    }

    [Fact]
    public void Frozen_input_is_kept_within_the_bound_motion_first_to_go_and_releases_always()
    {
        CaptureInputPolicy.Keep(BufferedInputKind.KeyEcho, 0).Should().BeFalse("a held key's repeats are not replayed");
        foreach (var k in Enum.GetValues<BufferedInputKind>().Where(k => k != BufferedInputKind.KeyEcho))
        {
            CaptureInputPolicy.Keep(k, 0).Should().BeTrue(k.ToString());
        }

        CaptureInputPolicy.Keep(BufferedInputKind.MouseMotion, CaptureInputPolicy.MotionBudgetEvents - 1).Should().BeTrue();
        CaptureInputPolicy.Keep(BufferedInputKind.MouseMotion, CaptureInputPolicy.MotionBudgetEvents).Should().BeFalse("motion is dropped first");
        CaptureInputPolicy.Keep(BufferedInputKind.KeyPress, CaptureInputPolicy.MotionBudgetEvents).Should().BeTrue();
        CaptureInputPolicy.Keep(BufferedInputKind.KeyPress, CaptureInputPolicy.MaxBufferedEvents).Should().BeFalse("full");
        CaptureInputPolicy.Keep(BufferedInputKind.Wheel, CaptureInputPolicy.MaxBufferedEvents).Should().BeFalse();
        CaptureInputPolicy.Keep(BufferedInputKind.MouseButton, CaptureInputPolicy.MaxBufferedEvents).Should().BeFalse();
        CaptureInputPolicy.Keep(BufferedInputKind.KeyRelease, CaptureInputPolicy.MaxBufferedEvents + 50).Should().BeTrue("a lost release leaves a key held");
        CaptureInputPolicy.Keep(BufferedInputKind.MouseRelease, CaptureInputPolicy.MaxBufferedEvents + 50).Should().BeTrue("a lost release leaves a drag going");
        CaptureInputPolicy.MaxBufferedEvents.Should().Be(128);
        CaptureInputPolicy.MotionBudgetEvents.Should().BeLessThan(CaptureInputPolicy.MaxBufferedEvents);
    }

    [Fact]
    public void Screenshot_is_a_game_command_that_acts_everywhere_and_keeps_the_telescope_view()
    {
        foreach (var context in Enum.GetValues<PlayContext>()) PlayCommands.Answer(context, GameCommand.Screenshot).Should().Be(CommandAnswer.Act, context.ToString());
        HelpSheet.Planets.Should().Contain("{F12} screenshot").And.Contain("camera button").And.NotContain("📷", "the toolbar shows a drawn camera icon, not the emoji (A1)");
        HelpSheet.Legacy.Should().Contain("{F12} screenshot");
        UiText.Keys(HelpSheet.Markup).Should().Contain("F12");
    }

    [Fact]
    public void The_screenshot_folder_preference_round_trips_and_older_files_keep_the_default()
    {
        Preferences.Default.ScreenshotFolder.Should().BeNull("null is the OS default");
        var chosen = Preferences.Default with { ScreenshotFolder = "D:\\Bilder\\Ünïcødé 写真" };
        chosen.Should().NotBe(Preferences.Default, "equality includes the folder");
        var json = chosen.ToJson();
        json.Should().Contain("\"screenshotFolder\"");
        var back = Preferences.FromJson(json, out var problem);
        problem.Should().BeNull();
        back.Should().Be(chosen);
        back.ScreenshotFolder.Should().Be("D:\\Bilder\\Ünïcødé 写真");
        Preferences.Default.ToJson().Should().NotContain("screenshotFolder", "the default writes no key");
        chosen.Describe().Should().EndWith("; screenshots to a chosen folder");
        Preferences.Default.Describe().Should().NotContain("screenshot");

        Preferences.FromJson("{\"version\":1,\"showWelcome\":false}", out _).ScreenshotFolder.Should().BeNull("an older file");
        Preferences.FromJson("{\"screenshotFolder\":5}", out _).ScreenshotFolder.Should().BeNull("malformed: ignored");
        Preferences.FromJson("{\"screenshotFolder\":\"   \"}", out _).ScreenshotFolder.Should().BeNull("blank is the default");
        Preferences.FromJson("{\"screenshotFolder\":\"  D:\\\\Shots \"}", out _).ScreenshotFolder.Should().Be("D:\\Shots", "trimmed");
        (Preferences.Default with { ScreenshotFolder = " " }).Normalized().ScreenshotFolder.Should().BeNull();
        (Preferences.Default with { ScreenshotFolder = " D:\\Shots" }).Normalized().ScreenshotFolder.Should().Be("D:\\Shots");
    }

    [Fact]
    public void Reset_to_defaults_keeps_the_pins_and_the_screenshot_folder()
    {
        var p = (Preferences.Default with { ScreenshotFolder = "D:\\Shots", SoundMuted = true, FlyAlongGaze = true }).WithPin("C:\\Work", true);
        var reset = p.ResetToDefaults();
        reset.ScreenshotFolder.Should().Be("D:\\Shots");
        reset.Pins.Should().Equal("C:\\Work");
        reset.SoundMuted.Should().BeFalse();
        reset.FlyAlongGaze.Should().BeFalse();
        reset.Should().Be(Preferences.Default with { ScreenshotFolder = "D:\\Shots", Pins = ["C:\\Work"] });
    }

    [Fact]
    public void A_Unicode_screenshot_folder_survives_save_and_load_in_a_Unicode_folder()
    {
        using var t = new ScreenshotTempFolder();
        var file = t.Sub("Einstellungen Ünï 設定", "preferences.json");
        var p = Preferences.Default with { ScreenshotFolder = "\\\\nas\\Bilder\\Ünïcødé 写真 😀" };
        p.Save(file);
        Preferences.Load(file, out var problem).Should().Be(p);
        problem.Should().BeNull();
    }
}
