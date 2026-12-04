using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// Celestial time (CMOT-10, CMOT-15, CMOT-16; AD-106): it starts and stops by easing, never jumps, does not catch up a
/// long frame, waits while held and continues from the same moment, and comes out the same at any frame rate.
/// </summary>
public class CelestialClockTests
{
    private const double Frame = 1 / 60.0;

    private static CelestialClock Running()
    {
        var c = new CelestialClock(CelestialTuning.Default);
        c.SetMoving(true, snap: true);
        return c;
    }

    /// <summary>Advances by whole frames; returns the largest step the time took.</summary>
    private static double Run(CelestialClock c, double seconds, bool held = false, double frame = Frame)
    {
        var largest = 0.0;
        for (var i = 0; i < (int)Math.Round(seconds / frame); i++)
        {
            var before = c.Seconds;
            c.Advance(frame, held);
            (c.Seconds - before).Should().BeGreaterThanOrEqualTo(0, "time never goes back");
            largest = Math.Max(largest, c.Seconds - before);
        }

        return largest;
    }

    [Fact]
    public void Started_with_the_motion_off_the_time_stays_zero()
    {
        var c = new CelestialClock(CelestialTuning.Default);
        c.SetMoving(false, snap: true);
        Run(c, 10);
        (c.Seconds, c.Rate).Should().Be((0.0, 0.0), "today's still sky");
    }

    [Fact]
    public void Started_with_the_motion_on_it_runs_at_once_in_real_time()
    {
        var c = Running();
        c.Rate.Should().Be(1);
        Run(c, 5);
        c.Seconds.Should().BeApproximately(5, 1e-9);
    }

    [Fact]
    public void Off_slows_to_a_stop_over_two_seconds_and_on_resumes_from_there()
    {
        var c = Running();
        Run(c, 10);
        c.SetMoving(false, snap: false);
        c.Seconds.Should().BeApproximately(10, 1e-9, "the switch itself moves nothing");
        Run(c, 1);
        c.Rate.Should().BeApproximately(0.5, 1e-9);
        Run(c, 1.5).Should().BeLessThanOrEqualTo(Frame);
        c.Rate.Should().Be(0);
        c.Seconds.Should().BeApproximately(11, 1e-9, "the area under a 2 s ramp from 1 to 0");
        Run(c, 60);
        c.Seconds.Should().BeApproximately(11, 1e-9, "stopped where it was, not reset");
        c.SetMoving(true, snap: false);
        Run(c, 4).Should().BeLessThanOrEqualTo(Frame + 1e-12);
        c.Rate.Should().Be(1);
        c.Seconds.Should().BeApproximately(11 + 1 + 2, 1e-9);
    }

    [Fact]
    public void Switching_back_mid_ease_turns_round_without_a_step()
    {
        var c = Running();
        c.SetMoving(false, snap: false);
        Run(c, 1);
        c.SetMoving(true, snap: false);
        c.Rate.Should().BeApproximately(0.5, 1e-9);
        Run(c, 1);
        c.Rate.Should().BeApproximately(1, 1e-9);
        c.Seconds.Should().BeApproximately(1.5, 1e-9);
    }

    [Fact]
    public void Held_in_the_background_it_waits_and_the_setting_is_kept()
    {
        var c = Running();
        Run(c, 3, held: true);
        c.Rate.Should().Be(0);
        c.Seconds.Should().BeApproximately(1, 1e-9);
        Run(c, 600, held: true);
        c.Seconds.Should().BeApproximately(1, 1e-9);
        Run(c, 2);
        c.Rate.Should().BeApproximately(1, 1e-9, "the focus came back: it moves again by itself");
        c.Seconds.Should().BeApproximately(2, 1e-9);
        // With the setting off, letting go starts nothing.
        c.SetMoving(false, snap: true);
        Run(c, 5);
        c.Seconds.Should().BeApproximately(2, 1e-9);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(0.5)]
    public void A_stall_is_not_caught_up(double stallSeconds)
    {
        var c = Running();
        c.Advance(stallSeconds, held: false);
        c.Seconds.Should().BeApproximately(0.1, 1e-12);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    [InlineData(0)]
    public void An_unusable_delta_is_ignored(double delta)
    {
        var c = Running();
        c.Advance(delta, held: true);
        (c.Seconds, c.Rate).Should().Be((0.0, 1.0));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(11)] // a frame longer than 1/11 s would meet the long-frame limit
    public void The_time_does_not_depend_on_the_frame_rate(int framesPerSecond)
    {
        var c = Running();
        var frame = 1.0 / framesPerSecond;
        Run(c, 3, frame: frame);
        c.SetMoving(false, snap: false);
        Run(c, 5, frame: frame);
        c.SetMoving(true, snap: false);
        Run(c, 5, frame: frame);
        c.Seconds.Should().BeApproximately(3 + 1 + 1 + 3, 1e-9);
    }

    [Fact]
    public void A_probes_skip_works_while_off_and_keeps_the_rate()
    {
        var c = new CelestialClock(CelestialTuning.Default);
        c.SetMoving(false, snap: true);
        c.Skip(TimeSpan.FromMinutes(5));
        (c.Seconds, c.Rate).Should().Be((300.0, 0.0));
        c.Skip(TimeSpan.FromMinutes(-5));
        c.Seconds.Should().Be(0);
    }

    [Fact]
    public void A_time_lapse_speeds_the_time_but_not_the_ease_and_keeps_the_long_frame_limit()
    {
        var c = new CelestialClock(CelestialTuning.Default) { InstrumentRate = 60 };
        c.SetMoving(true, snap: true);
        Run(c, 1);
        c.Seconds.Should().BeApproximately(60, 1e-9);
        c.Advance(10, held: false);
        c.Seconds.Should().BeApproximately(66, 1e-9);
        c.SetMoving(false, snap: false);
        Run(c, 1);
        c.Rate.Should().BeApproximately(0.5, 1e-9, "the ease is still two real seconds");
    }
}
