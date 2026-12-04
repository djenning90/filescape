using System.Diagnostics;
using System.Numerics;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// The overview's moving worlds (CMOT-1..3, CMOT-9, CMOT-13; AD-106) through <see cref="OrbitingUniverse"/>, the composition
/// <c>PlanetWorld.Universe.cs</c> draws each frame: time zero is the layout, rings keep their shape, systems are carried
/// and not turned, nothing ever meets, the anchor never moves, and a relayout at any moment starts where things are drawn.
/// Metres and seconds of celestial time.
/// </summary>
public sealed class CelestialUniverseTests(SampleSkyFixture sky, ITestOutputHelper output) : IClassFixture<SampleSkyFixture>
{
    private static readonly CelestialMotion Motion = new(CelestialTuning.Default);

    /// <summary>Celestial times spread over six hours, not multiples of any period.</summary>
    private static readonly double[] Times = [0, 611, 3_407, 9_203, 21_600];

    private const double HalfHour = 1800;

    /// <summary>Ten systems of different sizes, some two levels deeper, ids in breadth-first order.</summary>
    private static FsTree Nested()
    {
        var spec = new Spec("root");
        for (var i = 0; i < 10; i++)
        {
            var d = new Spec($"d{i}");
            for (var j = 0; j < i; j++) d = d.Dir(j % 3 == 0 ? Spec.WithDirs($"d{i}-{j}", 1 + j) : Spec.WithFiles($"d{i}-{j}", j));
            spec = spec.Dir(d);
        }

        return spec.Build();
    }

    private FsTree Sample() => ScanRunner.Run(new DirectoryScanner(sky.Root)).Tree;

    private static Vector3[] Places(OrbitingUniverse u, double t, int anchor = 0, Vector3 at = default, double progress = 1)
    {
        var places = new Vector3[u.Parent.Count];
        u.Compose(t, progress, anchor, at, places);
        return places;
    }

    [Fact]
    public void At_time_zero_every_world_stands_where_the_layout_put_it()
    {
        var bodies = UniverseLayout.Compute(Nested());
        var universe = OrbitingUniverse.Of(bodies, Motion);
        foreach (var anchor in new[] { 0, 7, bodies.Count - 1 })
        {
            var places = Places(universe, 0, anchor);
            for (var i = 0; i < bodies.Count; i++) Vector3.Distance(places[i], bodies[i].Position - bodies[anchor].Position).Should().BeLessThan(2e-3f);
        }

        foreach (var b in bodies.Where(b => b.ParentId >= 0)) b.Offset.Length().Should().BeApproximately(bodies.First(p => p.NodeId == b.ParentId).OrbitRadius, 0.01f);
    }

    [Fact]
    public void Rings_turn_and_keep_their_radius_plane_and_spacing()
    {
        var bodies = UniverseLayout.Compute(Nested());
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var rest = Places(universe, 0);
        foreach (var t in Times)
        {
            var now = Places(universe, t);
            for (var i = 1; i < bodies.Count; i++)
            {
                var p = universe.Parent[i];
                var off = now[i] - now[p];
                off.Length().Should().BeApproximately(bodies[p].OrbitRadius, bodies[p].OrbitRadius * 1e-3f);
                Math.Abs(Vector3.Dot(off, bodies[p].OrbitNormal)).Should().BeLessThan(bodies[p].OrbitRadius * 1e-3f + 1e-3f);
                // The whole ring by the model's angle: right-handed about the layout's normal.
                var expected = CelestialMotion.Turn(rest[i] - rest[p], bodies[p].OrbitNormal, Motion.OrbitRadians(bodies[p].NodeId, t));
                Vector3.Distance(off, expected).Should().BeLessThan(bodies[p].OrbitRadius * 1e-3f);
                universe.TurnRadians(p).Should().Be(Motion.OrbitRadians(bodies[p].NodeId, t));
                for (var j = i + 1; j < bodies.Count && universe.Parent[j] == p; j++)
                {
                    var (was, isNow) = (Vector3.Distance(rest[i], rest[j]), Vector3.Distance(now[i], now[j]));
                    Math.Abs(was - isNow).Should().BeLessThan(was * 1e-3f);
                }
            }
        }
    }

    [Fact]
    public void A_world_passing_the_still_camera_never_fills_the_view()
    {
        // The sample keeps the overview's speed limit in every view (CMOT-4). A large tree does not: from beside a small world
        // deep in it, systems that other rings carry pass faster now and then. That is logged, not limited.
        Passing("the sample", UniverseLayout.Compute(Sample()), everyWorld: 1)[^1].Should().BeLessThan(3);
        Passing("a thousand folders", UniverseLayout.Compute(Thousand()), everyWorld: 41);
    }

    /// <summary>A thousand folders under random parents among the last sixty made (ids in breadth-first order).</summary>
    private static FsTree Thousand()
    {
        var rng = new Random(11);
        var specs = new List<Spec> { new("root") };
        while (specs.Count < 1000)
        {
            var child = new Spec($"d{specs.Count}");
            specs[rng.Next(Math.Max(0, specs.Count - 60), specs.Count)].Dir(child);
            specs.Add(child);
        }

        return specs[0].Build();
    }

    /// <summary>The fastest world in each view, pixels a second at 900 px of height, slowest view first.</summary>
    private List<double> Passing(string what, IReadOnlyList<UniverseBody> bodies, int everyWorld)
    {
        // Every world (or every so many) selected in turn (PlanetWorld.SelectInUniverse's framing and the opening's angles), then an
        // hour without a touch: the camera stands 12 to 35 m from a small world, where its neighbours pass.
        const float Yaw = 0.6f, Pitch = 0.55f, LargestRadians = 0.175f; // 10° from the middle to the edge
        var eye = new Vector3(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var (before, after, inside) = (0f, 0f, 0);
        var speeds = new List<double>(); // per view: the fastest world drawn, pixels a second at 900 px
        var places = new Vector3[bodies.Count];
        for (var a = 0; a < bodies.Count; a += everyWorld)
        {
            var camera = eye * Math.Clamp(OverviewFraming.SystemSize(bodies[a]) * 2.4f, 12f, 3000f);
            var fastest = 0.0;
            Vector3[]? was = null;
            for (var t = 0; t <= 3600; t += 10)
            {
                universe.Compose(t, 1, a, Vector3.Zero, places);
                for (var i = 0; i < bodies.Count; i++)
                {
                    if (i == a) continue;
                    var (d, r) = (Vector3.Distance(places[i], camera), bodies[i].Radius);
                    if (d < r) inside++;
                    var drawn = r * OverviewFraming.NearScale(d, r);
                    before = MathF.Max(before, MathF.Atan2(r, d));
                    after = MathF.Max(after, MathF.Atan2(drawn, d));
                    drawn.Should().BeLessThan(d, "the camera is never inside a drawn world");
                    if (was != null && drawn > 0 && Vector3.Dot(Vector3.Normalize(places[i] - camera), -eye) > 0.68f) // in the view of a 62° lens, 16:9
                    {
                        var (u, v) = (Vector3.Normalize(was[i] - camera), Vector3.Normalize(places[i] - camera));
                        fastest = Math.Max(fastest, Math.Atan2(Vector3.Cross(u, v).Length(), Vector3.Dot(u, v)) / 10 * 900 / 2 / 0.6008606);
                    }
                }

                was = [.. places];
            }

            speeds.Add(fastest);
        }

        speeds.Sort();
        output.WriteLine($"{what}, {speeds.Count} views of an hour: the largest passing world {before * 180 / Math.PI:0}° from middle to edge as laid out ({inside} times round the camera), {after * 180 / Math.PI:0.0}° as drawn; the fastest world in a view {speeds[speeds.Count / 2]:0.0} px/s (median view), {speeds[speeds.Count * 9 / 10]:0.0} (nine in ten), {speeds[^1]:0.0} (worst); {speeds.Count(s => s > 3)} views over 3");
        after.Should().BeLessThan(LargestRadians);
        return speeds;
    }

    [Fact]
    public void A_system_is_carried_by_the_rings_above_it_and_not_turned()
    {
        // A world's offset depends on the angle of its own ring alone, at every depth, so speeds do not add up: twenty
        // levels down the angular speed is still one ring's.
        var tree = Spec.Chain("deep", 20).Build();
        var bodies = UniverseLayout.Compute(tree);
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var last = bodies.Count - 1;
        universe.Parent[last].Should().Be(last - 1);
        foreach (var t in Times)
        {
            for (var i = 1; i < bodies.Count; i++)
            {
                // Anchored on the parent, so the child's place is its offset: read between two places seen from the root,
                // hundreds of kilometres away here, it would carry their float steps.
                var p = universe.Parent[i];
                var (a, b) = (Places(universe, t, p)[i], Places(universe, t + 60, p)[i]);
                var own = CelestialMotion.Turn(bodies[i].Offset, bodies[p].OrbitNormal, Motion.OrbitRadians(bodies[p].NodeId, t));
                Vector3.Distance(a, own).Should().BeLessThan(1e-3f + own.Length() * 1e-6f);
                var degrees = Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / Math.PI;
                degrees.Should().BeInRange(3.8, 6.2, "4 to 6 degrees a minute, also twenty levels down");
            }
        }
    }

    [Fact]
    public void No_two_worlds_of_the_sample_ever_meet()
    {
        var bodies = UniverseLayout.Compute(Sample());
        var universe = OrbitingUniverse.Of(bodies, Motion);
        bodies.Count.Should().BeGreaterThan(40);
        foreach (var t in Times)
        {
            var places = Places(universe, t);
            var least = float.PositiveInfinity;
            for (var i = 0; i < bodies.Count; i++)
                for (var j = i + 1; j < bodies.Count; j++)
                    least = MathF.Min(least, Vector3.Distance(places[i], places[j]) - bodies[i].Radius - bodies[j].Radius);
            output.WriteLine($"t {t:0} s: the least gap between two of {bodies.Count} worlds is {least:0.00} m");
            least.Should().BeGreaterThan(2.4f, "the layout's 2.5 m between systems is kept at every time");
        }
    }

    [Fact]
    public void The_anchor_is_exactly_still_and_choosing_another_moves_nothing()
    {
        var bodies = UniverseLayout.Compute(Nested());
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var at = new Vector3(12.3f, -4.5f, 678.9f);
        var places = Places(universe, 100, 9, at);
        foreach (var t in Times) Places(universe, t, 9, at)[9].Should().Be(at);
        for (var next = 0; next < bodies.Count; next += 5)
        {
            var after = Places(universe, 100, next, places[next]);
            for (var i = 0; i < bodies.Count; i++) Vector3.Distance(after[i], places[i]).Should().BeLessThan(1e-3f);
            places = after;
        }
    }

    [Fact]
    public void A_relayout_at_any_moment_starts_where_the_worlds_are_drawn()
    {
        var tree = Nested();
        var few = UniverseLayout.Compute(tree, n => n.Id == 0 || !n.Name.Contains('-') || n.Name.EndsWith('1'));
        var more = UniverseLayout.Compute(tree, n => !n.Name.StartsWith("child", StringComparison.Ordinal));
        var all = UniverseLayout.Compute(tree);
        (few.Count < more.Count && more.Count < all.Count).Should().BeTrue();
        var anchorId = few[5].NodeId;
        var at = new Vector3(40, 0, -7);

        Dictionary<int, Vector3> Drawn(IReadOnlyList<UniverseBody> bodies, OrbitingUniverse u, double t, double progress) =>
            Places(u, t, u.Index[anchorId], at, progress).Select((p, i) => (bodies[i].NodeId, p)).ToDictionary(x => x.NodeId, x => x.p);

        void Continuous(Dictionary<int, Vector3> before, IReadOnlyList<UniverseBody> bodies, Dictionary<int, Vector3> after)
        {
            foreach (var (id, p) in before) Vector3.Distance(after[id], p).Should().BeLessThan(2e-3f, $"world {id} stands where it was drawn");
            foreach (var b in bodies.Where(b => !before.ContainsKey(b.NodeId))) Vector3.Distance(after[b.NodeId], after[b.ParentId]).Should().BeLessThan(1e-3f, "a new world comes out of its parent");
            after[anchorId].Should().Be(at);
        }

        // Settled; then in the middle of that glide; then 0.3 s later again, as attention's relayouts may follow each other.
        var first = OrbitingUniverse.Of(few, Motion);
        var settled = Drawn(few, first, HalfHour, 1);
        var second = OrbitingUniverse.Of(more, Motion, first);
        Continuous(settled, more, Drawn(more, second, HalfHour, 0));
        var midway = Drawn(more, second, HalfHour + 0.6, 0.5);
        var third = OrbitingUniverse.Of(all, Motion, second, 0.5);
        Continuous(midway, all, Drawn(all, third, HalfHour + 0.6, 0));
        var early = Drawn(all, third, HalfHour + 0.9, 0.16);
        var fourth = OrbitingUniverse.Of(all, Motion, third, 0.16);
        Continuous(early, all, Drawn(all, fourth, HalfHour + 0.9, 0));
        // And it ends in the new layout as it stands at that time.
        var end = Drawn(all, fourth, HalfHour + 3, 1);
        var direct = Drawn(all, OrbitingUniverse.Of(all, Motion), HalfHour + 3, 1);
        foreach (var (id, p) in direct) Vector3.Distance(end[id], p).Should().BeLessThan(1e-3f);
    }

    [Fact]
    public void When_the_anchor_is_gone_its_nearest_surviving_ancestor_can_take_over_without_a_step()
    {
        var tree = Nested();
        var all = UniverseLayout.Compute(tree);
        var few = UniverseLayout.Compute(tree, n => !n.Name.StartsWith("child", StringComparison.Ordinal));
        var before = OrbitingUniverse.Of(all, Motion);
        var lost = all.Last(b => tree[b.NodeId].Name.StartsWith("child", StringComparison.Ordinal));
        var drawn = Places(before, HalfHour, before.Index[lost.NodeId], Vector3.Zero);
        var after = OrbitingUniverse.Of(few, Motion, before);
        var heir = lost.ParentId;
        var places = Places(after, HalfHour, after.Index[heir], drawn[before.Index[heir]], 0);
        foreach (var b in few) Vector3.Distance(places[after.Index[b.NodeId]], drawn[before.Index[b.NodeId]]).Should().BeLessThan(2e-3f);
    }

    [Fact]
    public void Near_the_anchor_steps_are_smooth_however_large_the_universe()
    {
        // A root ring of 3,000 km, then twenty levels of 1 km, and beside the anchor a sibling 5 m away and one of its own
        // children. Their motion as seen from the anchor must not show the far ancestors' float steps (0.25 m).
        const float Far = 3_000_000f, Level = 1_000f;
        var bodies = new List<UniverseBody> { Body(0, -1, Vector3.Zero, Far) };
        for (var i = 1; i <= 20; i++) bodies.Add(Body(i, i - 1, new Vector3(i == 1 ? Far : Level, 0, 0), i == 20 ? 8 : Level));
        bodies.Add(Body(21, 19, Vector3.Normalize(new Vector3(Level, 0, 5)) * Level, 0));
        bodies.Add(Body(22, 20, new Vector3(8, 0, 0), 0));
        bodies.Add(Body(23, 0, Vector3.Normalize(new Vector3(Far, 0, 5)) * Far, 0)); // 5 m from world 1, on the great ring
        var universe = OrbitingUniverse.Of(bodies, Motion);
        foreach (var (anchor, near) in new[] { (20, 21), (20, 22), (1, 23) })
        {
            var last = Places(universe, 7_000, anchor)[near];
            var step0 = Vector3.Zero;
            for (var frame = 1; frame <= 120; frame++)
            {
                var now = Places(universe, 7_000 + frame / 60.0, anchor)[near];
                var step = now - last;
                if (frame > 1) Vector3.Distance(step, step0).Should().BeLessThan(1e-4f, $"world {near} seen from {anchor} moves evenly from frame to frame");
                step.Length().Should().BeLessThan(1e-3f + 8 * (float)(Math.Tau / 3600 / 60));
                (step0, last) = (step, now);
            }
        }

        static UniverseBody Body(int id, int parent, Vector3 offset, float ring) =>
            new(id, parent, offset, 1.2f, 0, Discovery.Listed, 0, Vector3.UnitY, ring) { Offset = offset };
    }

    [Fact]
    public void The_reach_holds_every_world_at_every_time_and_the_rest_places_do_not()
    {
        var bodies = UniverseLayout.Compute(Spec.Chain("deep", 9).Build());
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var farthest = 0f;
        for (var t = 0.0; t <= 6 * 3600; t += 97)
        {
            var places = Places(universe, t);
            for (var i = 0; i < bodies.Count; i++)
            {
                places[i].Length().Should().BeLessThanOrEqualTo(universe.ReachOf(i) * 1.0001f);
                farthest = MathF.Max(farthest, places[i].Length() + bodies[i].Radius);
            }
        }

        farthest.Should().BeLessThanOrEqualTo(universe.ReachMetres * 1.0001f);
        var rest = bodies.Max(b => b.Position.Length() + b.Radius);
        output.WriteLine($"farthest at rest {rest:0.0} m, over six hours {farthest:0.0} m, reach {universe.ReachMetres:0.0} m");
        farthest.Should().BeGreaterThan(rest * 1.05f, "why the extent is not measured from the places of one moment");
    }

    [Fact]
    public void The_nearest_world_changes_only_when_another_is_clearly_nearer()
    {
        Vector3[] places = [Vector3.Zero, new(10, 0, 0), new(30, 0, 0)];
        OrbitingUniverse.Nearest(places, new Vector3(4, 0, 0), -1).Should().Be(0);
        OrbitingUniverse.Nearest(places, new Vector3(5.4f, 0, 0), 0).Should().Be(0, "5.4 m against 4.6 m is not clearly nearer");
        OrbitingUniverse.Nearest(places, new Vector3(6, 0, 0), 0).Should().Be(1, "6 m against 4 m is");
        OrbitingUniverse.Nearest(places, new Vector3(4.6f, 0, 0), 1).Should().Be(1, "and coming back it stays until that is clearly nearer");
        OrbitingUniverse.Nearest(places, new Vector3(29, 0, 0), 0).Should().Be(2);
        OrbitingUniverse.Nearest([], Vector3.Zero, -1).Should().Be(-1);
    }

    [Fact]
    [Trait(TestKinds.Trait, TestKinds.Perf)]
    public void Composing_six_thousand_worlds_is_a_small_part_of_a_frame()
    {
        var spec = new Spec("root");
        for (var i = 0; i < 40; i++)
        {
            var d = new Spec($"d{i}");
            for (var j = 0; j < 12; j++) d = d.Dir(Spec.WithDirs($"d{i}-{j}", 12));
            spec = spec.Dir(d);
        }

        var bodies = UniverseLayout.Compute(spec.Build(), attention: new UniverseLayout.Attention { Budget = 6000 });
        var universe = OrbitingUniverse.Of(bodies, Motion);
        var places = new Vector3[bodies.Count];
        for (var i = 0; i < 200; i++) universe.Compose(i, 1, 3, Vector3.Zero, places); // warm up
        var ms = new List<double>();
        for (var i = 0; i < 400; i++)
        {
            var sw = Stopwatch.StartNew();
            universe.Compose(1000 + i / 60.0, 1, 3, Vector3.Zero, places);
            ms.Add(sw.Elapsed.TotalMilliseconds);
        }

        ms.Sort();
        output.WriteLine($"{bodies.Count} worlds: p50 {ms[200]:0.000} ms, p95 {ms[380]:0.000} ms");
        ms[200].Should().BeLessThan(1, "a guard against a wrong order of growth, not a budget (expected about 0.1 ms)");
    }
}
