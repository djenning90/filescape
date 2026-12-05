using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// Each world's decorative time (AD-107, LSKY-7): it runs with surface time while the world is a sky body, stops within
/// <see cref="SurfaceMotionTuning.ApproachSettle"/> of an approach (before a flight releases), stays at exactly zero while
/// occupied, runs again after you leave, and never jumps: its drift phase and spin are integrated, so a changing rate
/// (the spin's size cap) is continuous too.
/// </summary>
public sealed class DecorativeClocksTests
{
    private static readonly SurfaceMotionTuning Tuning = new();
    private static (double, double) Rates(int id) => (0.02, 0.03);

    private static void Run(DecorativeClocks clocks, double seconds, int occupied, int approached, double frame = 1 / 60.0)
    {
        for (var i = 0; i < (int)Math.Round(seconds / frame); i++) clocks.Advance(frame, occupied, approached, Rates);
    }

    [Fact]
    public void A_sky_body_runs_with_surface_time_and_integrates_its_phases()
    {
        var clocks = new DecorativeClocks(Tuning);
        clocks.Track(7, driftPhase: 1.0);
        Run(clocks, 10, occupied: 1, approached: -1);
        var r = clocks.Read(7);
        r.Seconds.Should().BeApproximately(10, 1e-6);
        r.Factor.Should().Be(1);
        r.DriftPhase.Should().BeApproximately(1.0 + 0.2, 1e-6);
        r.Spin.Should().BeApproximately(0.3, 1e-6);
    }

    [Fact]
    public void An_approached_world_is_still_within_the_settle_time_and_runs_again_without_a_jump()
    {
        var clocks = new DecorativeClocks(Tuning);
        clocks.Track(7, 0);
        Run(clocks, 5, occupied: 1, approached: -1);
        var (lastSpin, largest) = (clocks.Read(7).Spin, 0.0);
        var settled = -1.0;
        for (var t = 0.0; t < 3; t += 1 / 60.0)
        {
            clocks.Advance(1 / 60.0, 1, approached: 7, Rates);
            var r = clocks.Read(7);
            largest = Math.Max(largest, r.Spin - lastSpin);
            lastSpin = r.Spin;
            if (settled < 0 && r.Factor == 0) settled = t + 1 / 60.0;
        }

        settled.Should().BeInRange(0, Tuning.ApproachSettle.TotalSeconds + 1e-6, "still before the shortest run-hop and wind-up release a flight (1.2 s)");
        largest.Should().BeLessThanOrEqualTo(0.03 / 60 + 1e-12, "it slows; it never steps");
        var frozen = clocks.Read(7);
        // Landed: it is the ground now, and stays exactly still.
        Run(clocks, 600, occupied: 7, approached: -1);
        clocks.Read(7).Seconds.Should().Be(frozen.Seconds);
        clocks.Read(7).Spin.Should().Be(frozen.Spin);
        // Left again: it eases back in over the decorative ease.
        Run(clocks, Tuning.DecorativeEase.TotalSeconds + 0.05, occupied: 1, approached: -1);
        clocks.Read(7).Factor.Should().Be(1);
        clocks.Read(7).Seconds.Should().BeApproximately(frozen.Seconds + 0.05 + Tuning.DecorativeEase.TotalSeconds / 2, 0.02, "the ease's area is half its length");
    }

    /// <summary>
    /// Review (LSKY-7): a flight made while surface time stands (Off, the window in the background) lands on a world whose
    /// factor is still 1, because factors ease only with surface time. Standing there, the arrival must stop it at once, or
    /// the world above rolls and slides for a second when the clock resumes.
    /// </summary>
    [Fact]
    public void A_landing_made_while_surface_time_stood_is_still_once_the_clock_resumes()
    {
        var clocks = new DecorativeClocks(Tuning);
        clocks.Track(1, 0);
        clocks.Track(7, 0);
        Run(clocks, 5, occupied: 1, approached: -1); // standing on 1 under Subtle; 7 hangs in the sky
        for (var i = 0; i < 180; i++) clocks.Advance(0, 1, 7, Rates); // Off: a 3 s flight to 7, no surface time
        clocks.Read(7).Factor.Should().Be(1, "factors ease only with surface time");
        clocks.Occupy(7, 0); // the landing's arrival
        var before = clocks.Read(7);
        Run(clocks, 5, occupied: 7, approached: -1); // Subtle again, standing on 7
        var after = clocks.Read(7);
        after.Seconds.Should().Be(before.Seconds);
        after.Spin.Should().Be(before.Spin);
        after.DriftPhase.Should().Be(before.DriftPhase);
    }

    [Fact]
    public void A_world_tracked_as_the_ground_or_frozen_at_once_adds_nothing()
    {
        var clocks = new DecorativeClocks(Tuning);
        clocks.Track(3, 0, frozen: true);
        clocks.Track(4, 0);
        clocks.Freeze(4);
        Run(clocks, 30, occupied: 3, approached: 4);
        clocks.Read(3).Seconds.Should().Be(0);
        clocks.Read(4).Seconds.Should().Be(0);
        clocks.Track(3, 5); // tracked already: nothing changes
        clocks.Read(3).DriftPhase.Should().Be(0);
    }

    [Fact]
    public void No_surface_time_moves_nothing_and_a_skip_moves_every_running_world_by_as_much()
    {
        var clocks = new DecorativeClocks(Tuning);
        clocks.Track(7, 0);
        clocks.Advance(0, 1, -1, Rates);
        clocks.Advance(double.NaN, 1, -1, Rates);
        clocks.Read(7).Seconds.Should().Be(0);
        clocks.Advance(300, 1, -1, Rates); // [probe] five minutes at once
        clocks.Read(7).Seconds.Should().BeApproximately(300, 1e-9);
        clocks.Advance(-300, 1, -1, Rates);
        clocks.Read(7).Seconds.Should().BeApproximately(0, 1e-9);
    }

    [Fact]
    public void The_result_does_not_depend_on_the_frame_rate()
    {
        double SecondsAt(double frame)
        {
            var c = new DecorativeClocks(Tuning);
            c.Track(9, 0);
            Run(c, 2, 1, -1, frame);
            Run(c, 1.5, 1, 9, frame);
            Run(c, 3, 1, -1, frame);
            return c.Read(9).Seconds;
        }

        SecondsAt(1 / 30.0).Should().BeApproximately(SecondsAt(1 / 144.0), 0.03);
    }
}
