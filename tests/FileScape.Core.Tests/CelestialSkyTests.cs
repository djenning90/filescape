using System.Numerics;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// The seat construction of a world in a surface's sky (AD-107, superseding AD-106's swing; LSKY-7, LSKY-9): at no drift and
/// no spin a seat is the rest place exactly, a spin turns the body about its own centre only (pads and picking read centres),
/// a belt moon turns about the ring normal at the composed distance, and a world that gets another place goes round the
/// planet. The model's behaviour on real compositions is SurfaceSkyMotionTests.
/// </summary>
public sealed class CelestialSkyTests(SampleSkyFixture sky) : IClassFixture<SampleSkyFixture>
{
    private FsTree Sample() => ScanRunner.Run(new DirectoryScanner(sky.Root)).Tree;

    [Fact]
    public void At_no_drift_and_no_spin_a_seat_is_the_rest_place_and_a_spin_keeps_the_centre_and_the_scale()
    {
        var tree = Sample();
        var checkedPairs = 0;
        foreach (var parent in tree.Nodes.Where(n => n.IsDirectory).Select(n => PlanetComposer.Compose(tree, n.Id)))
        {
            foreach (var k in parent.SkyBodies.Where(k => !k.InBelt && !k.IsParent && tree[k.TargetId].IsDirectory))
            {
                var child = PlanetComposer.Compose(tree, k.TargetId);
                var rest = SurfaceSkyMotionTests.Rest(k, child);
                CelestialSky.Seat(rest, k.Position, SurfaceSkyMotion.TidalAxis, 0).Should().Be(rest);
                var spun = CelestialSky.Seat(rest, k.Position, SurfaceSkyMotion.TidalAxis, 2.1);
                spun.Translation.Should().Be(k.Position);
                Vector3.TransformNormal(Vector3.UnitX, spun).Length().Should().BeApproximately(Vector3.TransformNormal(Vector3.UnitX, rest).Length(), 1e-5f);
                checkedPairs++;
            }
        }

        checkedPairs.Should().BeGreaterThan(10);
    }

    [Fact]
    public void A_belt_moon_turns_about_the_ring_normal_at_its_composed_distance_and_height_on_the_ring()
    {
        var c = PlanetComposer.Compose(Spec.WithDirs("wide", 60).Build(), 0);
        var moons = c.SkyBodies.Where(k => k.InBelt).ToList();
        moons.Should().NotBeEmpty();
        var normal = SurfaceSkyMotion.BeltNormal(moons.Select(m => m.Position));
        foreach (var m in moons)
        {
            CelestialSky.BeltCentre(m.Position, normal, 0).Should().Be(m.Position);
            foreach (var a in new[] { 0.3, 2.0, -1.0 })
            {
                var at = CelestialSky.BeltCentre(m.Position, normal, a);
                at.Length().Should().BeApproximately(m.Position.Length(), 1e-3f);
                Vector3.Dot(at, normal).Should().BeApproximately(Vector3.Dot(m.Position, normal), 1e-3f);
            }
        }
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
