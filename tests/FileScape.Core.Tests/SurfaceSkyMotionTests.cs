using System.Numerics;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using FileScape.Core.Units;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// The living surface sky's motion model (AD-107; LSKY-2..4, LSKY-7, LSKY-9) on real compositions: the crown's
/// station-keeping loop never rests, stays over its pad, above its composed height and clear of its neighbours; spin and
/// drift are spread so no two worlds keep step; the spin leaves the world above where it is and every landing exact; the
/// belt keeps its speed limit from every vantage; and each part is off at zero.
/// </summary>
public sealed class SurfaceSkyMotionTests(SampleSkyFixture sky, ITestOutputHelper output) : IClassFixture<SampleSkyFixture>
{
    private static readonly SurfaceSkyMotion Model = new(new SurfaceMotionTuning());

    private FsTree Sample() => ScanRunner.Run(new DirectoryScanner(sky.Root)).Tree;

    private static IEnumerable<PlanetComposition> Worlds(FsTree tree) => tree.Nodes.Where(n => n.IsDirectory).Select(n => PlanetComposer.Compose(tree, n.Id)).Where(c => c.SkyBodies.Count > 0);

    /// <summary>The sample's worlds (hazard, nested and repository worlds among them) and shapes like the vast fixture's: a wide folder with a belt, a 16-region root, a full crown.</summary>
    private List<PlanetComposition> Compositions() =>
    [
        .. Worlds(Sample()),
        PlanetComposer.Compose(Spec.WithDirs("wide", 60).Build(), 0),
        PlanetComposer.Compose(Spec.WithDirs("regions", 16).Build(), 0),
        PlanetComposer.Compose(Spec.WithDirs("crown", 28).Build(), 0),
        PlanetComposer.Compose(Spec.WithDirs("few", 3).Build(), 0),
    ];

    private static List<SkyBody> Crown(PlanetComposition c) => c.SkyBodies.Where(k => !k.InBelt && !k.IsParent).ToList();

    private static double Angle(Vector3 a, Vector3 b) => Math.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b));

    [Fact]
    public void The_drift_never_rests_never_reverses_and_its_speed_stays_above_the_share_of_its_peak()
    {
        var rest = new Vector3(30, 35, -40);
        var a = Degrees.Of(2.5f).ToRadians();
        var speeds = new List<double>();
        const int Steps = 3600;
        for (var i = 0; i < Steps; i++)
        {
            var (p, q) = (i * Math.Tau / Steps, (i + 1) * Math.Tau / Steps);
            speeds.Add(Angle(Model.Drift(rest, a, p), Model.Drift(rest, a, q)) / (q - p));
        }

        var (min, max) = (speeds.Min(), speeds.Max());
        output.WriteLine($"along the loop: {min / a:0.000}–{max / a:0.000} × a·φ̇");
        (min / max).Should().BeGreaterThanOrEqualTo(0.45, "LSKY-3: never below 0.45 of its peak");
        max.Should().BeLessThanOrEqualTo(a * 1.001);
    }

    [Fact]
    public void The_drift_never_lowers_a_world_or_strays_off_its_bearing_and_keeps_its_distance()
    {
        foreach (var rest in new[] { new Vector3(30, 35, -40), new Vector3(0, 60, 1), new Vector3(50, 2, 0), new Vector3(-10, 5, 70) })
        {
            var a = Degrees.Of(2.5f).ToRadians();
            for (var phase = 0.0; phase < Math.Tau; phase += 0.01)
            {
                var at = Model.Drift(rest, a, phase);
                at.Length().Should().BeApproximately(rest.Length(), rest.Length() * 1e-5f);
                // Height above the equator (towards the arrival pole) never below the composed one.
                // (A world within the loop's reach of the arrival pole goes over it instead: still far above the horizon.)
                if (Angle(rest, Vector3.UnitY) > 2 * a * Model.DriftReachFactor) (at.Y / at.Length()).Should().BeGreaterThanOrEqualTo(rest.Y / rest.Length() - 1e-5f);
                Angle(at, rest).Should().BeLessThanOrEqualTo(a * Model.DriftReachFactor + 1e-5);
                // Off its bearing (the angle in the tangent's east direction) by at most a.
                var east = Vector3.Cross(Vector3.UnitY, rest);
                if (east.LengthSquared() > 1e-4f) Math.Abs(Math.Asin(Vector3.Dot(Vector3.Normalize(east), at / at.Length()))).Should().BeLessThanOrEqualTo(a + 1e-4);
            }
        }
    }

    /// <summary>LSKY-4: 200 moments over six hours, every crown world of every world in its loop at its own phase.</summary>
    [Fact]
    public void Over_six_hours_every_crown_stays_over_its_pads_clear_of_its_neighbours_and_above_its_composed_height()
    {
        var rng = new Random(11);
        var (worlds, closest, bearing, damped) = (0, double.MaxValue, 0.0, 0);
        foreach (var c in Compositions())
        {
            var crown = Crown(c);
            if (crown.Count < 2) continue;
            worlds++;
            var motion = Model.Crown(c);
            damped += crown.Count(k => motion.Of(k.TargetId).DriftRadians < Model.Tuning.DriftAzimuth.ToRadians() - 1e-9);
            for (var sample = 0; sample < 200; sample++)
            {
                var t = rng.NextDouble() * 6 * 3600;
                var at = crown.Select(k =>
                {
                    var w = motion.Of(k.TargetId);
                    var phase = w.DriftPhaseRadians + SurfaceSkyMotion.DriftRadiansPerSecond(w.DriftPeriodSeconds) * t;
                    return Model.Drift(k.Position, w.DriftRadians, phase);
                }).ToList();
                for (var i = 0; i < crown.Count; i++)
                {
                    var w = motion.Of(crown[i].TargetId);
                    w.DriftRadians.Should().BeLessThanOrEqualTo(Model.Tuning.DriftAzimuth.ToRadians() + 1e-9);
                    (at[i].Y / at[i].Length()).Should().BeGreaterThanOrEqualTo(crown[i].Position.Y / crown[i].Position.Length() - 1e-5f, "never below the composer's horizon margin");
                    var east = Vector3.Cross(Vector3.UnitY, crown[i].Position);
                    if (east.LengthSquared() > 1e-4f) bearing = Math.Max(bearing, Math.Abs(Math.Asin(Vector3.Dot(Vector3.Normalize(east), Vector3.Normalize(at[i])))) - w.DriftRadians);
                    for (var j = 0; j < i; j++)
                    {
                        var gap = Vector3.Distance(at[i], at[j]) - crown[i].Radius - crown[j].Radius;
                        closest = Math.Min(closest, gap);
                    }
                }
            }
        }

        output.WriteLine($"{worlds} crowns; the closest two crown worlds came {closest:0.00} m apart; bearing beyond each world's own reach {bearing * 180 / Math.PI:0.0000}°; {damped} worlds with less reach than {Model.Tuning.DriftAzimuth.Value}° for lack of room");
        worlds.Should().BeGreaterThan(5);
        closest.Should().BeGreaterThanOrEqualTo(Model.Tuning.DriftClearanceMargin.Value);
        bearing.Should().BeLessThan(1e-4);
    }

    /// <summary>LSKY-3: within one sky no two crown worlds have spin periods within 3 % and drift phases within 10°.</summary>
    [Fact]
    public void Within_one_sky_no_two_worlds_keep_step()
    {
        foreach (var c in Compositions())
        {
            var w = Crown(c).Select(k => Model.Crown(c).Of(k.TargetId)).ToList();
            for (var i = 0; i < w.Count; i++)
            {
                w[i].SpinPeriodSeconds.Should().BeInRange(Model.Tuning.FastestSpin.TotalSeconds, Model.Tuning.SlowestSpin.TotalSeconds);
                w[i].DriftPeriodSeconds.Should().BeInRange(Model.Tuning.FastestDrift.TotalSeconds, Model.Tuning.SlowestDrift.TotalSeconds);
                for (var j = 0; j < i; j++)
                {
                    var periods = Math.Abs(w[i].SpinPeriodSeconds - w[j].SpinPeriodSeconds) / w[j].SpinPeriodSeconds;
                    var phases = Math.Abs(Math.IEEERemainder(w[i].DriftPhaseRadians - w[j].DriftPhaseRadians, Math.Tau)) * 180 / Math.PI;
                    (periods < 0.03 && phases < 10).Should().BeFalse($"worlds {i} and {j} of {c.FolderId}: spin periods {periods:P1} apart, drift phases {phases:0.0}° apart");
                    if (w.Count <= 36) (Math.Abs(Math.IEEERemainder(w[i].SpinPhaseRadians - w[j].SpinPhaseRadians, Math.Tau)) * 180 / Math.PI).Should().BeGreaterThan(1, "the spins start at different turns, so the landmarks do not all point one way");
                }
            }
        }
    }

    [Fact]
    public void The_spin_is_slowed_for_a_world_drawn_large_and_continuous_as_it_grows()
    {
        var period = 180.0;
        Model.SpinRadiansPerSecond(period, 0).Should().BeApproximately(Math.Tau / period, 1e-12, "not drawn: nominal");
        Model.SpinRadiansPerSecond(period, 60).Should().BeApproximately(Math.Tau / period, 1e-12, "60 px at 3 min: 2.1 px/s at the rim, under the cap");
        var last = Model.SpinRadiansPerSecond(period, 1);
        for (var px = 1.0; px < 600; px += 0.5)
        {
            var w = Model.SpinRadiansPerSecond(period, px);
            (w * px).Should().BeLessThanOrEqualTo(Model.Tuning.SpinRimLimitPixelsPerSecond + 1e-9, "the rim never moves faster than the cap");
            Math.Abs(w - last).Should().BeLessThan(0.01 * Math.Tau / period + 1e-6, "no step as the world grows");
            last = w;
        }

        output.WriteLine($"a world 290 px across (an 8 m world 20 m up) spins at {Model.SpinRadiansPerSecond(period, 290) * 180 / Math.PI:0.00}°/s");
    }

    /// <summary>LSKY-7: the world above's direction from the child does not depend on the spin (the axis is the line to it).</summary>
    [Fact]
    public void The_spin_never_moves_the_world_above()
    {
        var tree = Sample();
        var pairs = 0;
        foreach (var parent in Worlds(tree))
        {
            foreach (var k in Crown(parent).Where(k => tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                pairs++;
                var rest = Rest(k, child);
                Vector3? first = null;
                foreach (var theta in new[] { 0.0, 1, Math.PI, 5.9, 2.2 })
                {
                    Matrix4x4.Invert(CelestialSky.Seat(rest, k.Position, Model.SpinAxis(k.TargetId), theta), out var up);
                    var above = Vector3.Normalize(up.Translation);
                    first ??= above;
                    Angle(above, first.Value).Should().BeLessThan(1e-5);
                }
            }
        }

        pairs.Should().BeGreaterThan(10);
    }

    /// <summary>
    /// LSKY-9 on the seat the app draws (PlanetWorld.CelestialSky.PlaceAt builds it with <see cref="CelestialSky.Seat"/>):
    /// at every spin, drift phase and time on the grid the seat is a rigid placement with one scale (no shear: a landing,
    /// which multiplies by its inverse, carries the camera into the child's frame undistorted), the arrival point on the
    /// child's ground is drawn on the drawn sphere with its up along the drawn surface normal, and the world above as seen
    /// from the child (the inverse seat) stands off the spin axis by exactly the drift's own offset whatever the spin (so the
    /// spin is about the tidal axis and only the drift, within its bound, moves the world above after a landing). A landing's
    /// re-expression by the exact inverse is algebra and is not what this tests (review: the earlier version checked only
    /// that M⁻¹·M is the identity).
    /// </summary>
    [Fact]
    public void A_landing_is_exact_at_any_spin_drift_and_time()
    {
        var tree = Sample();
        var (pairs, worstShear, worstFoot, worstNormal, worstAbove) = (0, 0.0, 0.0, 0.0, 0.0);
        foreach (var parent in Worlds(tree))
        {
            var motion = Model.Crown(parent);
            foreach (var k in Crown(parent).Where(k => tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                var w = motion.Of(k.TargetId);
                pairs++;
                var foot = child.Surface.PointAt(child.Arrival.Up);
                var up = Vector3.Normalize(child.Arrival.Up);
                var rest = Rest(k, child);
                var scale = new Vector3(rest.M11, rest.M12, rest.M13).Length();
                foreach (var theta in new[] { 0.0, 1, Math.PI, 5.9 })
                {
                    foreach (var phase in new[] { 0.0, Math.PI / 2, Math.PI })
                    {
                        foreach (var minutes in new[] { 0.0, 7, 41, 333 })
                        {
                            var drifted = Model.Drift(k.Position, w.DriftRadians, phase + SurfaceSkyMotion.DriftRadiansPerSecond(w.DriftPeriodSeconds) * minutes * 60);
                            var seat = CelestialSky.Seat(rest, drifted, Model.SpinAxis(k.TargetId), theta + minutes);
                            var (x, y, z) = (new Vector3(seat.M11, seat.M12, seat.M13), new Vector3(seat.M21, seat.M22, seat.M23), new Vector3(seat.M31, seat.M32, seat.M33));
                            var shear = Math.Max(Math.Max(Math.Abs(Vector3.Dot(x, y)), Math.Abs(Vector3.Dot(y, z))), Math.Abs(Vector3.Dot(z, x))) / (scale * scale);
                            var stretch = Math.Max(Math.Max(Math.Abs(x.Length() - scale), Math.Abs(y.Length() - scale)), Math.Abs(z.Length() - scale)) / scale;
                            worstShear = Math.Max(worstShear, Math.Max(shear, stretch));
                            seat.GetDeterminant().Should().BePositive("a seat never mirrors");
                            var drawnFoot = Vector3.Transform(foot, seat);
                            worstFoot = Math.Max(worstFoot, Math.Abs(Vector3.Distance(drawnFoot, drifted) - foot.Length() * scale));
                            var drawnUp = Vector3.Normalize(Vector3.TransformNormal(up, seat));
                            worstNormal = Math.Max(worstNormal, Math.Abs(Angle(drawnUp, Vector3.Normalize(drawnFoot - drifted)) - Angle(up, Vector3.Normalize(foot))) * 180 / Math.PI);
                            Matrix4x4.Invert(seat, out var inverse).Should().BeTrue();
                            // The world above from the child's centre stands off the spin axis by exactly the drift's own offset (the
                            // spin turns it round the axis, never away from it): within the drift bound whatever the spin.
                            var offAxis = Angle(Vector3.Normalize(inverse.Translation), SurfaceSkyMotion.TidalAxis); // the line to the parent, not the model's own axis
                            worstAbove = Math.Max(worstAbove, Math.Abs(offAxis - Angle(drifted, k.Position)) * 180 / Math.PI);
                        }
                    }
                }
            }
        }

        output.WriteLine($"{pairs} pairs: shear or stretch {worstShear:0.0e0}, the foot off the drawn sphere {worstFoot * 1000:0.000} mm, its up off the drawn normal {worstNormal:0.0000}°, the world above off the axis by other than the drift's offset {worstAbove:0.00000}°");
        pairs.Should().BeGreaterThan(10);
        worstShear.Should().BeLessThan(1e-5);
        worstFoot.Should().BeLessThan(1e-4);
        worstNormal.Should().BeLessThan(0.01);
        worstAbove.Should().BeLessThan(1e-3);
    }

    [Fact]
    public void A_pair_of_worlds_never_touches_at_any_drift()
    {
        var tree = Sample();
        var smallest = double.MaxValue;
        foreach (var parent in Worlds(tree))
        {
            var motion = Model.Crown(parent);
            foreach (var k in Crown(parent).Where(k => tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                var childMotion = Model.Crown(child);
                var scale = k.Radius / child.Shape.Radius;
                foreach (var phase in new[] { 0.0, Math.PI / 2, Math.PI, 3 * Math.PI / 2 })
                {
                    var drifted = Model.Drift(k.Position, motion.Of(k.TargetId).DriftRadians, phase);
                    Matrix4x4.Invert(CelestialSky.Seat(Rest(k, child), drifted, Model.SpinAxis(k.TargetId), phase * 3), out var up);
                    foreach (var g in Crown(child))
                    {
                        foreach (var its in new[] { 0.0, Math.PI / 2, Math.PI, 3 * Math.PI / 2 })
                            smallest = Math.Min(smallest, Vector3.Distance(up.Translation, Model.Drift(g.Position, childMotion.Of(g.TargetId).DriftRadians, its)) - parent.Shape.Radius / scale - g.Radius);
                    }
                }
            }
        }

        output.WriteLine($"the smallest gap between a world above and a crown world beside it, over every drift: {smallest:0.0} m");
        smallest.Should().BeGreaterThan(10);
    }

    /// <summary>
    /// LSKY-2: the belt's moons from their own arrival meadow and from each crown world below (where the belt of the world
    /// above hangs large and close), over four hours: never faster than 2 px/s. From below, the world above is still (its
    /// child's decorative time is frozen while you stand there), so only the belt's own orbit moves them.
    /// </summary>
    [Fact]
    public void The_belts_moons_keep_their_speed_limit_on_their_own_world_and_on_the_worlds_below_it()
    {
        const double LimitPixelsPerSecond = 2, Step = 10; // seconds
        var tree = Sample();
        var (moonsSeen, own, above, belts, turning) = (0, 0.0, 0.0, 0, 0);
        var sampleIds = Worlds(tree).Select(c => c.FolderId).ToHashSet();
        var candidates = Worlds(tree).Select(c => (Comp: c, Sample: true)).Concat(Compositions().Skip(sampleIds.Count).Select(c => (Comp: c, Sample: false)));
        foreach (var (c, inSample) in candidates.Where(x => x.Comp.SkyBodies.Any(k => k.InBelt)))
        {
            belts++;
            var motion = Model.Crown(c);
            if (!motion.BeltTurns) continue;
            turning++;
            var moons = c.SkyBodies.Where(k => k.InBelt).ToList();
            var eyes = new List<(Vector3 Eye, Matrix4x4? ToChild, float Hides)> { (c.Surface.PointAt(c.Arrival.Up) + c.Arrival.Up * 2, null, c.Shape.Radius - 0.5f) };
            if (inSample)
            {
                foreach (var k in Crown(c).Where(k => tree[k.TargetId].IsDirectory))
                {
                    var child = PlanetComposer.Compose(tree, k.TargetId);
                    Matrix4x4.Invert(CelestialSky.Seat(Rest(k, child), k.Position, Model.SpinAxis(k.TargetId), 1.3), out var inverse);
                    eyes.Add((child.Surface.PointAt(child.Arrival.Up) + child.Arrival.Up * 2, inverse, child.Shape.Radius - 0.5f));
                }
            }

            foreach (var (eye, toChild, ground) in eyes)
            {
                Vector3 Seen(SkyBody m, double t)
                {
                    var at = CelestialSky.BeltCentre(m.Position, motion.BeltNormal, Model.BeltRadiansPerSecond * t);
                    return (toChild is { } inv ? Vector3.Transform(at, inv) : at) - eye;
                }

                for (var t = 0.0; t < 4 * 3600; t += 120)
                {
                    foreach (var m in moons)
                    {
                        var (a, b) = (Seen(m, t), Seen(m, t + Step));
                        var along = Math.Clamp(Vector3.Dot(-eye, a) / a.LengthSquared(), 0, 1);
                        if (Vector3.Distance(eye + a * (float)along, Vector3.Zero) < ground) continue; // behind the ground
                        moonsSeen++;
                        var speed = Angle(a, b) / Step * SurfaceSkyMotion.PixelsPerRadian;
                        if (toChild == null) own = Math.Max(own, speed);
                        else above = Math.Max(above, speed);
                    }
                }
            }
        }

        output.WriteLine($"{belts} belts, {turning} clear their crown and turn; {moonsSeen} moons above a horizon over four hours; the fastest {own:0.00} px/s from their own meadow, {above:0.00} px/s from a world below");
        turning.Should().BeGreaterThan(0);
        own.Should().BeLessThan(LimitPixelsPerSecond);
        above.Should().BeLessThan(LimitPixelsPerSecond);
    }

    [Fact]
    public void The_belt_turns_about_its_own_ring_and_holds_where_it_would_meet_a_world()
    {
        var c = PlanetComposer.Compose(Spec.WithDirs("wide", 60).Build(), 0);
        var moons = c.SkyBodies.Where(k => k.InBelt).Select(k => k.Position).ToList();
        var normal = SurfaceSkyMotion.BeltNormal(moons);
        normal.Y.Should().BeGreaterThan(0);
        foreach (var m in moons) Math.Abs(Vector3.Dot(m, normal)).Should().BeLessThan(m.Length() * 1e-3f, "the moons lie on one ring through the centre");
        Model.Crown(c).BeltTurns.Should().BeTrue("the composer puts the belt outside the crown");
        var blocker = (moons[0] * 1.02f, 3f);
        Model.Crown(c, [blocker]).BeltTurns.Should().BeFalse("a world in its way holds it still");
    }

    [Fact]
    public void Each_part_switches_off_alone_and_bad_values_are_refused()
    {
        var c = PlanetComposer.Compose(Spec.WithDirs("crown", 12).Build(), 0);
        var noDrift = new SurfaceSkyMotion(new SurfaceMotionTuning() with { DriftAzimuth = Degrees.Zero });
        Crown(c).Should().OnlyContain(k => noDrift.Crown(c).Of(k.TargetId).DriftRadians == 0);
        Crown(c).Should().OnlyContain(k => noDrift.Crown(c).Of(k.TargetId).SpinPeriodSeconds > 0, "the spin stays");
        var noSpin = new SurfaceSkyMotion(new SurfaceMotionTuning() with { FastestSpin = TimeSpan.Zero, SlowestSpin = TimeSpan.Zero });
        Crown(c).Should().OnlyContain(k => noSpin.SpinRadiansPerSecond(noSpin.Crown(c).Of(k.TargetId).SpinPeriodSeconds, 10) == 0);
        Crown(c).Should().OnlyContain(k => noSpin.Crown(c).Of(k.TargetId).DriftRadians > 0, "the drift stays");
        new SurfaceSkyMotion(new SurfaceMotionTuning() with { DayDegreesPerMinute = 0 }).DayRadiansPerSecond.Should().Be(0);
        new SurfaceSkyMotion(new SurfaceMotionTuning() with { BeltDegreesPerMinute = 0 }).Crown(PlanetComposer.Compose(Spec.WithDirs("wide", 60).Build(), 0)).BeltTurns.Should().BeFalse();
        foreach (var bad in new[]
                 {
                     new SurfaceMotionTuning() with { DayDegreesPerMinute = -1 },
                     new SurfaceMotionTuning() with { SpinAxisTilt = Degrees.Of(11) },
                     new SurfaceMotionTuning() with { FastestDrift = TimeSpan.FromMinutes(8) },
                     new SurfaceMotionTuning() with { SpinRimLimitPixelsPerSecond = 0 },
                 })
        {
            FluentActions.Invoking(() => new SurfaceSkyMotion(bad)).Should().Throw<ArgumentOutOfRangeException>();
            FluentActions.Invoking(() => new DecorativeClocks(bad)).Should().Throw<ArgumentOutOfRangeException>();
        }
    }

    [Fact]
    public void Off_axis_motion_is_capped_by_the_projections_stretch()
    {
        SurfaceSkyMotion.OffAxisFactor(0).Should().Be(1);
        SurfaceSkyMotion.OffAxisFactor(48 * Math.PI / 180).Should().BeApproximately(1 / Math.Pow(Math.Cos(48 * Math.PI / 180), 2), 1e-9);
        SurfaceSkyMotion.OffAxisFactor(Math.PI / 2).Should().Be(SurfaceSkyMotion.OffAxisFactor(SurfaceSkyMotion.MaxOffAxisRadians), "beyond view, held");
    }

    [Fact]
    public void A_tilted_spin_axis_leans_by_the_tilt()
    {
        var tilted = new SurfaceSkyMotion(new SurfaceMotionTuning() with { SpinAxisTilt = Degrees.Of(10) });
        foreach (var id in new[] { 1, 2, 3, 4 }) (Angle(tilted.SpinAxis(id), SurfaceSkyMotion.TidalAxis) * 180 / Math.PI).Should().BeApproximately(10, 1e-3);
        Model.SpinAxis(5).Should().Be(SurfaceSkyMotion.TidalAxis);
    }

    /// <summary>The day's rate on screen at the first default (design 2.4.1): 1.74 px/s at 90° from the pole, inside the LSKY-1 and LSKY-2 band.</summary>
    [Fact]
    public void The_day_rate_falls_in_the_noticeable_and_calm_band()
    {
        var at90 = Model.DayRadiansPerSecond * SurfaceSkyMotion.PixelsPerRadian;
        var horizon = at90 * Math.Sin(135 * Math.PI / 180);
        output.WriteLine($"{Model.Tuning.DayDegreesPerMinute}°/min: {at90:0.00} px/s 90° from the pole, {horizon:0.00} px/s at the forward horizon");
        horizon.Should().BeGreaterThanOrEqualTo(1.0);
        at90.Should().BeLessThanOrEqualTo(3.5);
    }

    /// <summary>PlanetWorld.ChildPlacement's basis (with scale) in System.Numerics, its translation the composed centre.</summary>
    internal static Matrix4x4 Rest(SkyBody k, PlanetComposition child)
    {
        var toParent = -Vector3.Normalize(k.Position);
        var t = Vector3.Normalize(Vector3.Cross(MathF.Abs(toParent.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, toParent));
        var up = Vector3.Normalize(toParent + t);
        var back = Vector3.Normalize(toParent - up * Vector3.Dot(toParent, up));
        var x = Vector3.Normalize(Vector3.Cross(up, back));
        var s = MathF.Max(0.02f, k.Radius / child.Shape.Radius);
        var c = k.Position;
        return new Matrix4x4(x.X * s, x.Y * s, x.Z * s, 0, up.X * s, up.Y * s, up.Z * s, 0, back.X * s, back.Y * s, back.Z * s, 0, c.X, c.Y, c.Z, 1);
    }
}
