using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// Celestial time (CMOT-10, CMOT-15, CMOT-16; AD-106): it starts and stops by easing, never jumps, does not catch up a
/// long frame, waits while held and continues from the same moment, and comes out the same at any frame rate. Since AD-107
/// (LSKY-5, LSKY-6) the surface's time is a second reading of the same steps, taken only while the surface is shown: the
/// overview's time is bit for bit what it was before, and the surface resumes exactly where it was left.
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
    // ------------------------------------------------------------------ the surface's time (AD-107, LSKY-5, LSKY-6)

    /// <summary>The clock's step before AD-107, verbatim: the reference the overview's time must equal bit for bit.</summary>
    private sealed class ClockBefore(double ease, double longest, double instrument)
    {
        private bool _moving;
        public double Seconds { get; private set; }
        public double Rate { get; private set; }

        public void SetMoving(bool moving, bool snap)
        {
            _moving = moving;
            if (snap) Rate = moving ? 1 : 0;
        }

        public void Advance(double deltaSeconds, bool held)
        {
            if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0) return;
            var dt = Math.Min(deltaSeconds, longest);
            double target = _moving && !held ? 1 : 0;
            var rampSeconds = Math.Min(dt, Math.Abs(target - Rate) * ease);
            var before = Rate;
            Rate = rampSeconds < dt || ease <= 0 ? target : Math.Clamp(Rate + Math.Sign(target - Rate) * dt / ease, 0, 1);
            Seconds += ((before + Rate) / 2 * rampSeconds + target * (dt - rampSeconds)) * instrument;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    public void The_overviews_time_is_bit_for_bit_what_it_was_before_the_surface_clock(double instrument)
    {
        var tuning = CelestialTuning.Default;
        var now = new CelestialClock(tuning) { InstrumentRate = instrument };
        var before = new ClockBefore(tuning.RateEase.TotalSeconds, tuning.LongestStep.TotalSeconds, instrument);
        now.SetMoving(true, snap: true);
        before.SetMoving(true, snap: true);
        var random = new Random(107);
        for (var i = 0; i < 20_000; i++)
        {
            // Uneven frames, stalls, holds, the setting switched and the overview opened and closed at random.
            var delta = random.Next(10) == 0 ? random.NextDouble() * 0.5 : 1 / (30 + random.NextDouble() * 114);
            var held = random.Next(50) == 0;
            if (random.Next(400) == 0)
            {
                var moving = random.Next(2) == 0;
                now.SetMoving(moving, snap: false);
                before.SetMoving(moving, snap: false);
            }

            if (random.Next(300) == 0) now.SurfaceShown = !now.SurfaceShown;
            now.Advance(delta, held);
            before.Advance(delta, held);
            if (BitConverter.DoubleToInt64Bits(now.Seconds) != BitConverter.DoubleToInt64Bits(before.Seconds) || now.Rate != before.Rate)
            {
                Assert.Fail($"frame {i}: {now.Seconds:R} s at rate {now.Rate:R}, before AD-107 {before.Seconds:R} s at rate {before.Rate:R}");
            }
        }
    }

    [Fact]
    public void Shown_all_the_time_the_surfaces_time_is_the_overviews()
    {
        var c = Running();
        Run(c, 3);
        c.SetMoving(false, snap: false);
        Run(c, 1);
        Run(c, 2, held: true);
        c.Skip(TimeSpan.FromMinutes(5));
        c.SurfaceSeconds.Should().Be(c.Seconds, "nothing ever hid the surface");
    }

    [Fact]
    public void While_the_overview_is_open_the_surface_holds_and_resumes_exactly_where_it_was()
    {
        var c = Running();
        Run(c, 10);
        var left = c.SurfaceSeconds;
        c.SurfaceShown = false;
        Run(c, 600);
        c.SurfaceSeconds.Should().Be(left, "not a tick of surface time passed while it was not shown");
        c.Seconds.Should().BeApproximately(610, 1e-6, "the overview ran on at real time, as before");
        c.SurfaceShown = true;
        var largest = 0.0;
        for (var i = 0; i < 60; i++)
        {
            var b = c.SurfaceSeconds;
            c.Advance(Frame, held: false);
            largest = Math.Max(largest, c.SurfaceSeconds - b);
        }

        largest.Should().BeLessThanOrEqualTo(Frame + 1e-12, "it resumes with an ordinary frame's step, no catching up");
        c.SurfaceSeconds.Should().BeApproximately(left + 1, 1e-9);
        (c.Seconds - c.SurfaceSeconds).Should().BeApproximately(600, 1e-6, "the overview never fast-forwards to meet the surface, nor the surface the overview");
    }

    [Fact]
    public void The_surfaces_time_shares_the_ease_the_hold_and_the_long_frame_limit()
    {
        var c = Running();
        c.SetMoving(false, snap: false);
        Run(c, 3);
        c.SurfaceSeconds.Should().BeApproximately(1, 1e-9, "the same 2 s ease to a stop");
        c.SetMoving(true, snap: false);
        Run(c, 1, held: true);
        c.SurfaceSeconds.Should().BeApproximately(1, 1e-9, "held: still");
        c.Advance(30, held: false);
        (c.SurfaceSeconds - 1).Should().BeLessThanOrEqualTo(0.1 + 1e-12, "a stall is not caught up");
    }

    [Fact]
    public void Hidden_while_easing_the_surface_takes_up_the_ease_where_it_stands()
    {
        var c = Running();
        c.SetMoving(false, snap: false);
        Run(c, 0.5);
        c.SurfaceShown = false;
        Run(c, 1); // the rate eases on while hidden: it is one shared rate
        c.SurfaceShown = true;
        var b = c.SurfaceSeconds;
        Run(c, 1);
        c.Rate.Should().Be(0);
        (c.SurfaceSeconds - b).Should().BeApproximately(0.0625, 1e-9, "the last half second of the ramp, from 0.25 to 0");
    }

    [Fact]
    public void A_skip_moves_the_surface_too_unless_it_is_overview_time()
    {
        var c = Running();
        c.Skip(TimeSpan.FromMinutes(7));
        (c.Seconds, c.SurfaceSeconds).Should().Be((420.0, 420.0));
        c.Skip(TimeSpan.FromMinutes(10), surface: false);
        (c.Seconds, c.SurfaceSeconds).Should().Be((1020.0, 420.0));
    }
}
