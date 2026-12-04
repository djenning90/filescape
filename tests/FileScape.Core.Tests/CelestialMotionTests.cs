using System.Numerics;
using FileScape.Core.Planets;
using FileScape.Core.Units;

namespace FileScape.Core.Tests;

/// <summary>
/// The celestial angles (CMOT-1, CMOT-3..5, CMOT-7, CMOT-20; AD-106): every system has its own steady period inside the
/// tuned limits, everything starts where the layout put it and never jumps, the surface's swing is bounded and slow, and
/// each decorative or optional part can be switched off alone. Where the bodies end up is tested with the overview's and
/// the sky's own code (CelestialUniverseTests, CelestialSkyTests).
/// </summary>
public class CelestialMotionTests
{
    private static readonly CelestialMotion Motion = new(CelestialTuning.Default);
    private const double Minute = 60, Hour = 3600;

    /// <summary>The short way round between two angles, radians.</summary>
    private static double Apart(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, Math.Tau));

    [Fact]
    public void Periods_fill_the_tuned_range_and_neighbouring_folders_do_not_turn_in_step()
    {
        var minutes = Enumerable.Range(0, 2000).Select(id => Motion.OrbitPeriod(id).TotalMinutes).ToList();
        minutes.Should().OnlyContain(m => m >= 60 && m <= 90);
        // Evenly spread: each tenth of the range gets its share (200 of 2000) within a third.
        foreach (var tenth in minutes.GroupBy(m => Math.Min(9, (int)((m - 60) / 3)))) tenth.Count().Should().BeInRange(130, 270);
        // Consecutive ids (siblings are usually consecutive) land far apart: 10 min on average if independent.
        minutes.Zip(minutes.Skip(1), (a, b) => Math.Abs(a - b)).Average().Should().BeInRange(8, 12);
    }

    [Fact]
    public void Everything_starts_where_the_layout_put_it()
    {
        foreach (var id in new[] { 0, 1, 7, 41_234, int.MaxValue })
        {
            Motion.OrbitRadians(id, 0).Should().Be(0);
            Motion.SkySwingRadians(id, 5, 0).Should().Be(0);
            Motion.BeltRadians(id, 0).Should().Be(0);
            Motion.SpinRadians(id, 0).Should().Be(0);
        }
    }

    [Fact]
    public void The_angles_depend_only_on_the_folder_and_the_time()
    {
        // Another instance, asked in another order: no state, so no phase to lose when a view is rebuilt.
        var other = new CelestialMotion(CelestialTuning.Default);
        _ = other.OrbitRadians(5, 12 * Hour);
        other.OrbitRadians(5, 1234.5).Should().Be(Motion.OrbitRadians(5, 1234.5));
        other.SkySwingRadians(5, 9, 1234.5).Should().Be(Motion.SkySwingRadians(5, 9, 1234.5));
    }

    [Fact]
    public void No_angle_ever_jumps_also_where_it_wraps_and_before_time_zero()
    {
        // 0.1 s steps over a little more than one orbit (and from before zero): each step is the steady rate, never more.
        const double Step = 0.1;
        foreach (var id in new[] { 3, 4 })
        {
            var period = Motion.OrbitPeriod(id).TotalSeconds;
            for (var t = -30.0; t < period + 60; t += Step)
            {
                Apart(Motion.OrbitRadians(id, t + Step), Motion.OrbitRadians(id, t)).Should().BeApproximately(Math.Tau * Step / period, 1e-9);
                Apart(Motion.BeltRadians(id, t + Step), Motion.BeltRadians(id, t)).Should().BeApproximately(Math.Tau * Step / period / 3, 1e-9);
                Math.Abs(Motion.SkySwingRadians(id, 5, t + Step) - Motion.SkySwingRadians(id, 5, t)).Should().BeLessThan(1e-4);
            }

            Motion.OrbitRadians(id, -1e-30).Should().BeInRange(0, Math.Tau - 1e-12, "the range excludes 2π");
        }
    }

    [Fact]
    public void The_orbit_is_slow_enough_to_miss_at_a_glance_and_turns_once_per_period()
    {
        for (var id = 0; id < 200; id++)
        {
            var perMinute = Motion.OrbitRadians(id, Minute) * 180 / Math.PI;
            perMinute.Should().BeInRange(4 - 1e-6, 6 + 1e-6, "degrees a minute");
            Apart(Motion.OrbitRadians(id, Motion.OrbitPeriod(id).TotalSeconds), 0).Should().BeLessThan(1e-6);
        }
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(13, 5)]
    [InlineData(14, 4)]
    [InlineData(60, 4)]
    public void The_skys_swing_is_bounded_reaches_both_sides_and_stays_slow(int childPads, float degrees)
    {
        Motion.SkySwingOf(childPads).Should().Be(Degrees.Of(degrees));
        for (var id = 0; id < 50; id++)
        {
            var at = Enumerable.Range(0, 91 * 6).Select(i => Motion.SkySwingRadians(id, childPads, i * 10.0) * 180 / Math.PI).ToList();
            at.Max().Should().BeInRange(degrees * 0.999, degrees + 1e-4);
            at.Min().Should().BeInRange(-degrees - 1e-4, -degrees * 0.999);
            // The fastest at any moment, degrees a minute (10 s steps).
            at.Zip(at.Skip(1), (a, b) => Math.Abs(b - a) * 6).Max().Should().BeLessThan(1.1, "the stars' own pace is 1");
        }
    }

    /// <summary>The surface's swing and the overview's ring are one phase (CMOT-8): the swing is A·sin(2·orbit).</summary>
    [Fact]
    public void The_swing_is_a_rendering_of_the_orbits_own_phase()
    {
        for (var t = 0.0; t < 3 * Hour; t += 137)
            Motion.SkySwingRadians(17, 5, t).Should().BeApproximately(Motion.Tuning.SkySwing.Value * Math.PI / 180 * Math.Sin(2 * Motion.OrbitRadians(17, t)), 1e-7);
    }

    [Fact]
    public void The_spin_has_its_own_period()
    {
        var spin = Enumerable.Range(0, 500).Select(id => Motion.SpinRadians(id, Minute) * 180 / Math.PI).ToList(); // degrees in the first minute
        spin.Should().OnlyContain(d => d >= 6 - 1e-6 && d <= 12 + 1e-6);
        // Not a function of the orbit: folders ordered by one are not ordered by the other.
        var orbit = Enumerable.Range(0, 500).Select(id => Motion.OrbitRadians(id, Minute)).ToList();
        double ms = spin.Average(), mo = orbit.Average();
        var correlation = spin.Zip(orbit, (s, o) => (s - ms) * (o - mo)).Sum() / Math.Sqrt(spin.Sum(s => (s - ms) * (s - ms)) * orbit.Sum(o => (o - mo) * (o - mo)));
        Math.Abs(correlation).Should().BeLessThan(0.15, "500 independent pairs");
    }

    [Fact]
    public void A_turn_keeps_lengths_and_follows_the_right_hand_rule()
    {
        CelestialMotion.Turn(Vector3.UnitZ, Vector3.UnitY, Math.PI / 2).X.Should().BeApproximately(1, 1e-6f, "+90° about +Y takes +Z to +X");
        var axis = Vector3.Normalize(new Vector3(0.3f, 0.9f, -0.2f));
        var v = new Vector3(1200, -40, 2100); // a ring's size in the overview, metres
        for (var a = -7.0; a < 7; a += 0.37)
        {
            var turned = CelestialMotion.Turn(v, axis, a);
            turned.Length().Should().BeApproximately(v.Length(), v.Length() * 1e-6f);
            Vector3.Distance(turned, Vector3.Transform(v, Quaternion.CreateFromAxisAngle(axis, (float)a))).Should().BeLessThan(0.01f);
        }
    }

    [Fact]
    public void Each_part_can_be_switched_off_alone()
    {
        const double T = 1000;
        var noSwing = new CelestialMotion(CelestialTuning.Default with { SkySwing = Degrees.Zero, CrowdedSkySwing = Degrees.Zero });
        (noSwing.SkySwingRadians(5, 5, T), noSwing.SkySwingRadians(5, 40, T)).Should().Be((0.0, 0.0));
        noSwing.OrbitRadians(5, T).Should().Be(Motion.OrbitRadians(5, T));
        var noBelt = new CelestialMotion(CelestialTuning.Default with { BeltTurnsPerOrbit = 0 });
        noBelt.BeltRadians(5, T).Should().Be(0);
        noBelt.SkySwingRadians(5, 5, T).Should().Be(Motion.SkySwingRadians(5, 5, T));
        var noSpin = new CelestialMotion(CelestialTuning.Default with { FastestSpin = TimeSpan.Zero, SlowestSpin = TimeSpan.Zero });
        noSpin.SpinRadians(5, T).Should().Be(0);
        noSpin.OrbitRadians(5, T).Should().Be(Motion.OrbitRadians(5, T));
    }

    [Fact]
    public void A_tuning_that_would_lose_or_throw_a_world_is_refused()
    {
        var good = CelestialTuning.Default;
        foreach (var bad in new[]
                 {
                     good with { FastestOrbit = TimeSpan.Zero },
                     good with { SlowestOrbit = TimeSpan.FromMinutes(10) },
                     good with { SkySwing = Degrees.Of(float.NaN) },
                     good with { BeltTurnsPerOrbit = float.PositiveInfinity },
                     good with { FastestSpin = TimeSpan.Zero },
                     good with { LongestStep = TimeSpan.Zero },
                 })
        {
            FluentActions.Invoking(() => new CelestialMotion(bad)).Should().Throw<ArgumentOutOfRangeException>();
            FluentActions.Invoking(() => new CelestialClock(bad)).Should().Throw<ArgumentOutOfRangeException>();
        }
    }
}
