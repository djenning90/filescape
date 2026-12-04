using System.Numerics;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// Where the worlds in a surface's sky hang as they move (CMOT-2, CMOT-4, CMOT-7, CMOT-9; AD-106), on real compositions:
/// the crown and the belt turn as one rigid sky, which stays as high as it was composed and near its pads, no moon crosses
/// the view faster than a world may, and a pair of worlds sees the same geometry from both surfaces.
/// </summary>
public sealed class CelestialSkyTests(SampleSkyFixture sky, ITestOutputHelper output) : IClassFixture<SampleSkyFixture>
{
    private static readonly CelestialMotion Motion = new(CelestialTuning.Default);

    private FsTree Sample() => ScanRunner.Run(new DirectoryScanner(sky.Root)).Tree;

    private static IEnumerable<PlanetComposition> Worlds(FsTree tree) => tree.Nodes.Where(n => n.IsDirectory).Select(n => PlanetComposer.Compose(tree, n.Id)).Where(c => c.SkyBodies.Count > 0);

    /// <summary>The sample's worlds (its hazard worlds among them), and a wide folder with a belt.</summary>
    private List<PlanetComposition> Compositions() => [.. Worlds(Sample()), PlanetComposer.Compose(Spec.WithDirs("wide", 60).Build(), 0)];

    private static List<SkyBody> Crown(PlanetComposition c) => c.SkyBodies.Where(k => !k.InBelt && !k.IsParent).ToList();

    [Fact]
    public void At_time_zero_everything_hangs_where_it_was_composed()
    {
        foreach (var c in Compositions())
        {
            foreach (var k in c.SkyBodies) CelestialSky.Centre(k.Position, Motion.SkySwingRadians(c.FolderId, CelestialSky.ChildPads(c), 0)).Should().Be(k.Position);
        }
    }

    [Fact]
    public void The_crown_turns_as_one_ring_at_its_composed_height_and_stays_near_its_pads()
    {
        foreach (var c in Compositions())
        {
            var rest = Crown(c);
            var pads = CelestialSky.ChildPads(c);
            var limit = Motion.SkySwingOf(pads).Value * Math.PI / 180;
            foreach (var swing in new[] { -limit, limit * 0.37, limit })
            {
                var at = rest.Select(k => CelestialSky.Centre(k.Position, swing)).ToList();
                for (var i = 0; i < at.Count; i++)
                {
                    at[i].Length().Should().BeApproximately(rest[i].Position.Length(), 1e-3f);
                    at[i].Y.Should().Be(rest[i].Position.Y, "the turn is about the arrival pole, so a world keeps its height above the horizon");
                    var bearing = PlanetFrame.AzimuthOf(Vector3.Normalize(at[i])) - PlanetFrame.AzimuthOf(Vector3.Normalize(rest[i].Position));
                    Math.Abs(MathF.IEEERemainder(bearing, 2 * MathF.PI)).Should().BeLessThan((float)limit + 1e-4f);
                    for (var j = 0; j < i; j++)
                    {
                        var d = Vector3.Distance(rest[i].Position, rest[j].Position);
                        Vector3.Distance(at[i], at[j]).Should().BeApproximately(d, d * 1e-3f + 1e-4f);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(13, false)]
    [InlineData(14, true)]
    [InlineData(40, true)]
    public void The_swing_depends_on_the_pads_that_lead_down(int folders, bool crowded)
    {
        var tree = new Spec("above").Dir(Spec.WithDirs("here", folders)).Build();
        var c = PlanetComposer.Compose(tree, tree.Find("here").Id);
        var pads = CelestialSky.ChildPads(c);
        pads.Should().Be(c.Launchers.Count - 1, "the way back does not count");
        if (folders <= 14) pads.Should().Be(folders);
        Motion.SkySwingOf(pads).Should().Be(crowded ? Motion.Tuning.CrowdedSkySwing : Motion.Tuning.SkySwing);
    }

    [Fact]
    public void The_belt_swings_with_the_crown_and_never_meets_it()
    {
        var belts = Compositions().Where(c => c.SkyBodies.Any(k => k.InBelt)).ToList();
        belts.Should().NotBeEmpty();
        foreach (var c in belts)
        {
            var moons = c.SkyBodies.Where(k => k.InBelt).Select(k => k.Position).ToList();
            moons[0].Length().Should().BeGreaterThan(Crown(c).Max(k => k.Position.Length() + k.Radius) + 2, "the belt is outside the crown, and both keep their distance from the planet");
            var swing = Motion.SkySwingOf(CelestialSky.ChildPads(c)).Value * Math.PI / 180;
            foreach (var k in Crown(c))
            {
                foreach (var m in moons) Vector3.Distance(CelestialSky.Centre(m, swing), CelestialSky.Centre(k.Position, swing)).Should().BeApproximately(Vector3.Distance(m, k.Position), 0.01f, "one sky, turned as a whole");
            }
        }
    }

    [Fact]
    public void A_pair_of_worlds_sees_one_geometry_from_both_surfaces_and_never_touches()
    {
        // What PlanetWorld does with the same numbers: from the parent a child hangs at its turned centre; from the child the
        // parent hangs at the inverse. A landing multiplies by that inverse, so it must undo the placement at any time.
        var tree = Sample();
        var (pairs, smallest) = (0, float.MaxValue);
        foreach (var parent in Worlds(tree))
        {
            foreach (var k in Crown(parent).Where(k => tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                pairs++;
                foreach (var minutes in new[] { 0.0, 7, 41, 333 })
                {
                    var down = Placement(k, child, Motion.SkySwingRadians(parent.FolderId, CelestialSky.ChildPads(parent), minutes * 60));
                    Matrix4x4.Invert(down, out var up).Should().BeTrue();
                    var foot = child.Surface.PointAt(child.Arrival.Up);
                    Vector3.Distance(Vector3.Transform(Vector3.Transform(foot, down), up), foot).Should().BeLessThan(0.01f);
                }

                // Both swings at all their ends: the parent as large as it looms in the child's sky, against the child's own crown.
                var scale = k.Radius / child.Shape.Radius;
                var (a, b) = (Motion.SkySwingOf(CelestialSky.ChildPads(parent)).Value * Math.PI / 180, Motion.SkySwingOf(CelestialSky.ChildPads(child)).Value * Math.PI / 180);
                foreach (var (mine, its) in new[] { (a, b), (a, -b), (-a, b), (-a, -b) })
                {
                    Matrix4x4.Invert(Placement(k, child, mine), out var up);
                    foreach (var g in Crown(child)) smallest = MathF.Min(smallest, Vector3.Distance(up.Translation, CelestialSky.Centre(g.Position, its)) - parent.Shape.Radius / scale - g.Radius);
                }
            }
        }

        output.WriteLine($"{pairs} parent-child pairs in the sample; the smallest gap between a parent and a world beside it, over every swing: {smallest:0.0} m");
        pairs.Should().BeGreaterThan(10);
        smallest.Should().BeGreaterThan(10);
    }

    /// <summary>The walking camera's scale at the middle of a 900 px tall window, pixels per radian (a 62° lens, PlanetWorld.Walk).</summary>
    private const double PixelsPerRadian = 900 / 2.0 / 0.6008606;

    [Fact]
    public void The_belts_moons_keep_the_skys_speed_limit_on_their_own_world_and_on_the_worlds_below_it()
    {
        // From a child world the belt of the world above is three to five times as large and hangs close by. The child swings
        // round the world above too, so a belt with a turn of its own adds the two speeds (it did, to 2.2 px/s).
        const double LimitPixelsPerSecond = 0.45, Step = 10; // seconds
        var tree = Sample();
        var (moonsSeen, own, above) = (0, 0.0, 0.0);
        foreach (var c in Worlds(tree).Where(c => c.SkyBodies.Any(k => k.InBelt)))
        {
            var moons = c.SkyBodies.Where(k => k.InBelt).ToList();
            var eyes = new List<(Vector3 Eye, SkyBody? Child, PlanetComposition? Comp)> { (c.Surface.PointAt(c.Arrival.Up) + c.Arrival.Up * 2, null, null) };
            foreach (var k in Crown(c).Where(k => tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                eyes.Add((child.Surface.PointAt(child.Arrival.Up) + child.Arrival.Up * 2, k, child));
            }

            foreach (var (eye, child, comp) in eyes)
            {
                // Where a moon is, seen from the eye's world, which stands still.
                Vector3 Seen(SkyBody m, double t)
                {
                    var at = CelestialSky.Centre(m.Position, Motion.SkySwingRadians(c.FolderId, CelestialSky.ChildPads(c), t));
                    if (child == null) return at - eye;
                    Matrix4x4.Invert(Placement(child, comp!, Motion.SkySwingRadians(c.FolderId, CelestialSky.ChildPads(c), t)), out var inverse);
                    return Vector3.Transform(at, inverse) - eye;
                }

                // Hidden by the ground you stand on, or by the world above (a ball of its own radius, seen from here).
                static bool Hides(Vector3 eye, Vector3 toMoon, Vector3 centre, float radius)
                {
                    var along = Math.Clamp(Vector3.Dot(centre - eye, toMoon) / toMoon.LengthSquared(), 0, 1);
                    return Vector3.Distance(eye + toMoon * along, centre) < radius;
                }

                var ground = (comp ?? c).Shape.Radius - 0.5f; // a little less: relief
                for (var t = 0.0; t < 4 * 3600; t += 120)
                {
                    foreach (var m in moons)
                    {
                        var (a, b) = (Seen(m, t), Seen(m, t + Step));
                        if (Hides(eye, a, Vector3.Zero, ground)) continue;
                        if (child != null)
                        {
                            Matrix4x4.Invert(Placement(child, comp!, Motion.SkySwingRadians(c.FolderId, CelestialSky.ChildPads(c), t)), out var above1);
                            if (Hides(eye, a, above1.Translation, c.Shape.Radius * comp!.Shape.Radius / child.Radius)) continue;
                        }

                        moonsSeen++;
                        var speed = Math.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b)) / Step * PixelsPerRadian;
                        if (child == null) own = Math.Max(own, speed);
                        else above = Math.Max(above, speed);
                    }
                }
            }
        }

        output.WriteLine($"{moonsSeen} moons above a horizon over four hours; the fastest {own:0.00} px/s from their own arrival meadow, {above:0.00} px/s from a world below");
        moonsSeen.Should().BeGreaterThan(0);
        own.Should().BeLessThan(LimitPixelsPerSecond);
        above.Should().BeLessThan(LimitPixelsPerSecond);
    }

    /// <summary>PlanetWorld.ChildPlacement in System.Numerics, its centre turned as the app turns it. The basis is the rest one.</summary>
    private static Matrix4x4 Placement(SkyBody k, PlanetComposition child, double swing)
    {
        var toParent = -Vector3.Normalize(k.Position);
        var t = Vector3.Normalize(Vector3.Cross(MathF.Abs(toParent.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, toParent));
        var up = Vector3.Normalize(toParent + t);
        var back = Vector3.Normalize(toParent - up * Vector3.Dot(toParent, up));
        var x = Vector3.Normalize(Vector3.Cross(up, back));
        var s = MathF.Max(0.02f, k.Radius / child.Shape.Radius);
        var c = CelestialSky.Centre(k.Position, swing);
        return new Matrix4x4(x.X * s, x.Y * s, x.Z * s, 0, up.X * s, up.Y * s, up.Z * s, 0, back.X * s, back.Y * s, back.Z * s, 0, c.X, c.Y, c.Z, 1);
    }

    [Fact]
    public void A_world_that_gets_another_place_goes_round_the_planet_and_never_through_it()
    {
        var rng = new Random(5);
        Vector3 Place() => Vector3.Normalize(new Vector3(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f)) * (40 + 40 * rng.NextSingle());
        var pairs = Enumerable.Range(0, 200).Select(_ => (A: Place(), B: Place())).Append((A: new Vector3(0, 50, 0), B: new Vector3(0, -60, 0))).Append((A: new Vector3(50, 1, 0), B: new Vector3(50, 1, 0)));
        foreach (var (a, b) in pairs)
        {
            CelestialSky.Between(a, b, 0).Should().Be(a);
            CelestialSky.Between(a, b, 1).Should().Be(b);
            var last = a;
            for (var i = 1; i <= 100; i++)
            {
                var p = CelestialSky.Between(a, b, i / 100f);
                p.Length().Should().BeInRange(MathF.Min(a.Length(), b.Length()) - 0.01f, MathF.Max(a.Length(), b.Length()) + 0.01f);
                Vector3.Distance(p, last).Should().BeLessThan(MathF.PI * 80 / 100 + 0.5f);
                last = p;
            }
        }
    }
}
