using System.Numerics;
using FileScape.Core.Planets;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// The far layer's geometry (AD-107, LSKY-11; design 2.6.2): groups follow the tree, the halo keeps azimuth and order and never
/// draws a member inside its anchor's disc, the beyond halo covers the whole sky outside the world above, angular size is
/// atan(r/d), and the far globes' spin is a hashed, steady decoration. Also <c>SurfaceLayout</c>'s purity (the overview's
/// next layout is unchanged by a surface layout in between).
/// </summary>
public sealed class FarSkyTests
{
    private const float Eps = 1e-4f;

    private static UniverseBody Body(int id, int parent) => new(id, parent, Vector3.Zero, 1f, 0, Discovery.Listed, 0, Vector3.UnitY, 0f);

    [Fact]
    public void Groups_follow_the_tree_and_leave_composed_bodies_out()
    {
        // 0 root; 1 home (world above); 2 occ; 3 sib; 4 c1 (crown); 5 c2 (crown); 6 belt moon; 7 omitted child;
        // 8 under c1; 9 under the belt moon; 10 under the omitted child; 11 under the sibling.
        int[] parents = [-1, 0, 1, 1, 2, 2, 2, 2, 4, 6, 7, 3];
        var bodies = parents.Select((p, i) => Body(i, p)).ToList();
        var scene = new FarSkyScene(2, 1, [4, 5], [6]);
        var (group, groups) = FarSky.Assign(bodies, scene);
        GroupOf(0).Should().Be((FarGroupKind.Beyond, 1));
        GroupOf(3).Should().Be((FarGroupKind.Beyond, 1));
        GroupOf(11).Should().Be((FarGroupKind.Beyond, 1));
        GroupOf(8).Should().Be((FarGroupKind.Family, 4));
        GroupOf(7).Should().Be((FarGroupKind.Own, 2));
        GroupOf(9).Should().Be((FarGroupKind.Own, 2));
        GroupOf(10).Should().Be((FarGroupKind.Own, 2));
        foreach (var composed in new[] { 1, 2, 4, 5, 6 }) group[composed].Should().Be(-1, $"body {composed} is drawn by the composed sky");
        groups.Sum(g => g.Members).Should().Be(7);

        (FarGroupKind, int) GroupOf(int i) => (groups[group[i]].Kind, groups[group[i]].AnchorId);
    }

    [Fact]
    public void At_the_tree_root_there_is_no_beyond()
    {
        int[] parents = [-1, 0, 0, 1];
        var bodies = parents.Select((p, i) => Body(i, p)).ToList();
        var (group, groups) = FarSky.Assign(bodies, new FarSkyScene(0, -1, [1], []));
        group[3].Should().BeGreaterThanOrEqualTo(0);
        groups[group[3]].Kind.Should().Be(FarGroupKind.Family);
        group[2].Should().BeGreaterThanOrEqualTo(0);
        groups[group[2]].Kind.Should().Be(FarGroupKind.Own, "a child neither hung nor in the belt");
        groups.Should().NotContain(g => g.Kind == FarGroupKind.Beyond);
    }

    [Fact]
    public void Halo_coordinates_round_trip_to_the_same_direction()
    {
        var rng = new Random(107);
        for (var k = 0; k < 2000; k++)
        {
            var u = RandomVector(rng) * (1 + 50 * (float)rng.NextDouble());
            var ua = RandomVector(rng) * 30;
            var reference = RandomVector(rng);
            var (alpha, psi) = FarSky.HaloCoordinates(u, ua, reference);
            var back = FarSky.HaloDirection(alpha, psi, Vector3.Normalize(ua), FarSky.Across(Vector3.Normalize(ua), reference));
            Vector3.Distance(back, Vector3.Normalize(u)).Should().BeLessThan(2e-4f);
        }
    }

    [Fact]
    public void Halo_angle_is_monotone_starts_at_the_disc_and_beyond_reaches_the_antipode()
    {
        const float disc = 0.3f, cone = 0.15f, max = 0.8f;
        FarSky.HaloAngle(0, max, disc, cone).Should().BeApproximately(disc, Eps);
        FarSky.HaloAngle(max, max, disc, cone).Should().BeApproximately(disc + cone, Eps);
        FarSky.HaloAngle(max * 3, max, disc, cone).Should().BeApproximately(disc + cone, Eps, "a body found later stays at the rim");
        var last = -1f;
        for (var a = 0f; a <= max; a += 0.01f)
        {
            var h = FarSky.HaloAngle(a, max, disc, cone);
            h.Should().BeGreaterThan(last);
            h.Should().BeGreaterThanOrEqualTo(disc);
            last = h;
        }

        FarSky.HaloAngle(MathF.PI, MathF.PI, disc, FarSky.BeyondCone(disc)).Should().BeApproximately(MathF.PI, Eps);
    }

    [Fact]
    public void The_halo_keeps_the_arrangement_unmirrored()
    {
        // Three bodies counter-clockwise round the anchor in the overview stay counter-clockwise round it in the drawn sky.
        var ua = new Vector3(0, 0, 10);
        var n = Vector3.UnitY;
        Vector3[] us = [new(1, 0, 10), new(0, 1, 10), new(-1, 0, 10)];
        var drawnAnchor = Vector3.Normalize(new Vector3(0.3f, 0.8f, -0.5f));
        var e1 = FarSky.Across(drawnAnchor, Vector3.UnitX);
        var drawn = us.Select(u =>
        {
            var (a, p) = FarSky.HaloCoordinates(u, ua, n);
            return FarSky.HaloDirection(0.2f + a, p, drawnAnchor, e1);
        }).ToArray();
        var overviewTurn = Vector3.Dot(Vector3.Cross(us[1] - us[0], us[2] - us[0]), Vector3.Normalize(ua));
        var drawnTurn = Vector3.Dot(Vector3.Cross(drawn[1] - drawn[0], drawn[2] - drawn[0]), drawnAnchor);
        MathF.Sign(drawnTurn).Should().Be(MathF.Sign(overviewTurn));
    }

    [Fact]
    public void A_family_cone_grows_with_the_family_within_its_limits()
    {
        var t = new FarSkyTuning();
        FarSky.FamilyCone(0, t).Should().BeApproximately(4f * MathF.PI / 180, Eps);
        FarSky.FamilyCone(99, t).Should().BeApproximately(8f * MathF.PI / 180, Eps);
        FarSky.FamilyCone(100_000, t).Should().BeApproximately(10f * MathF.PI / 180, Eps);
    }

    [Fact]
    public void No_member_is_drawn_inside_its_anchors_disc_and_angular_size_is_true()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var job = tree.Job();
        var layer = FarSkyLayer.Build(job);
        layer.Members.Should().BeGreaterThan(50);
        var places = new Vector3[layer.Bodies.Count];
        layer.Compose(0, places);
        var frames = Frames(layer, job);
        var checkedMembers = 0;
        for (var i = 0; i < layer.Bodies.Count; i++)
        {
            var g = layer.Group[i];
            if (g < 0) continue;
            var (dir, angular) = layer.Drawn(i, places, frames[g]);
            var r = layer.Bodies[i].Radius;
            angular.Should().BeApproximately(MathF.Atan(r / places[i].Length()), 1e-5f);
            dir.Length().Should().BeApproximately(1f, 1e-4f);
            if (layer.Groups[g].Kind == FarGroupKind.Own) continue;
            var fromAnchor = MathF.Acos(Math.Clamp(Vector3.Dot(dir, frames[g].Anchor), -1f, 1f));
            fromAnchor.Should().BeGreaterThanOrEqualTo(frames[g].DiscRadians - 1e-3f, $"member {tree.PathOf(layer.Bodies[i].NodeId)} hangs outside its anchor's disc");
            checkedMembers++;
        }

        checkedMembers.Should().BeGreaterThan(40);
    }

    [Fact]
    public void Composed_ids_are_never_members_and_members_are_the_layout_less_the_composed()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var job = tree.Job();
        var layer = FarSkyLayer.Build(job);
        var layout = OverviewAttention.SurfaceLayout(tree.Tree, null, 0, job.OnTheWay, job.Attention!);
        var expected = layout.Select(b => b.NodeId).Where(id => !job.Scene.Composed(id)).ToHashSet();
        var members = layer.Bodies.Where(b => layer.Member(b.NodeId)).Select(b => b.NodeId).ToHashSet();
        members.Should().BeEquivalentTo(expected);
        foreach (var id in job.Scene.Crown.Append(job.Scene.Occupied).Append(job.Scene.Parent).Concat(job.Scene.Belt)) layer.Member(id).Should().BeFalse();
    }

    [Fact]
    public void Spin_is_hashed_steady_and_in_range()
    {
        var fast = TimeSpan.FromMinutes(3);
        var slow = TimeSpan.FromMinutes(6);
        var periods = new HashSet<int>();
        for (var id = 1; id < 200; id++)
        {
            var a0 = FarSky.SpinRadians(id, 100, fast, slow);
            var a1 = FarSky.SpinRadians(id, 101, fast, slow);
            a0.Should().BeInRange(0, 2 * Math.PI);
            var step = a1 - a0;
            if (step < 0) step += 2 * Math.PI;
            var period = 2 * Math.PI / step;
            period.Should().BeInRange(fast.TotalSeconds - 1e-6, slow.TotalSeconds + 1e-6);
            periods.Add((int)Math.Round(period));
        }

        periods.Count.Should().BeGreaterThan(50, "neighbours do not turn in step");
    }

    [Fact]
    public void The_shortest_rotation_maps_the_ring_onto_the_belt()
    {
        var rng = new Random(5);
        for (var k = 0; k < 200; k++)
        {
            var a = RandomVector(rng);
            var b = RandomVector(rng);
            Vector3.Distance(Vector3.Transform(a, FarSky.ShortestRotation(a, b)), b).Should().BeLessThan(1e-4f);
        }

        Vector3.Distance(Vector3.Transform(Vector3.UnitY, FarSky.ShortestRotation(Vector3.UnitY, -Vector3.UnitY)), -Vector3.UnitY).Should().BeLessThan(1e-4f);
    }

    [Fact]
    public void A_surface_layout_leaves_the_overviews_next_layout_unchanged()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var occ = tree.Id("/home/occ");
        var pinned = new HashSet<int> { 0, tree.Id("/home"), occ };
        var rules = new OverviewAttention.Rules { Budget = 120 };

        IReadOnlyList<UniverseBody> Run(bool surfaceBetween, out int folded, out int laid)
        {
            var a = new OverviewAttention(rules) { Current = occ, Selected = tree.Id("/b2") };
            a.Note(tree.Id("/b1"));
            a.Layout(tree.Tree, null, 0, pinned, keep: false);
            a.Selected = tree.Id("/home/s3");
            if (surfaceBetween)
            {
                var s = a.SurfaceLayout(tree.Tree, null, 0, pinned, occ);
                s.Should().NotBeEmpty();
            }

            var next = a.Layout(tree.Tree, null, 0, pinned, keep: true);
            (folded, laid) = (a.BudgetFolded, a.LaidOut);
            return next;
        }

        var without = Run(false, out var f0, out var l0);
        var with = Run(true, out var f1, out var l1);
        with.Should().BeEquivalentTo(without, o => o.WithStrictOrdering());
        (f1, l1).Should().Be((f0, l0));
    }

    [Fact]
    public void The_surface_layout_follows_where_you_stand_not_the_selection()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var occ = tree.Id("/home/occ");
        var a = new OverviewAttention(new OverviewAttention.Rules { Budget = 80 }) { Current = occ, Selected = tree.Id("/b3") };
        var one = a.SurfaceLayout(tree.Tree, null, 0, null, occ).Select(b => b.NodeId).ToList();
        a.Selected = tree.Id("/b0");
        var two = a.SurfaceLayout(tree.Tree, null, 0, null, occ).Select(b => b.NodeId).ToList();
        two.Should().Equal(one);
        one.Should().Contain(tree.Id("/home/occ/c0/m0"), "where you stand unfolds first");
    }

    /// <summary>Drawn frames for a test: anchors in fixed directions, each family on its own bearing (keyed by its anchor's id).</summary>
    internal static FarGroupFrame[] Frames(FarSkyLayer layer, FarSkyJob job)
    {
        var frames = new FarGroupFrame[layer.Groups.Length];
        for (var g = 0; g < frames.Length; g++)
        {
            var gr = layer.Groups[g];
            var anchor = gr.Kind == FarGroupKind.Beyond ? Vector3.Normalize(new Vector3(0, 0.7f, 0.7f)) : Vector3.Normalize(new Vector3(MathF.Cos(gr.AnchorId), 0.6f, MathF.Sin(gr.AnchorId))); // by anchor, so a later layer's groups match
            var disc = FarSky.AnchorDisc(job.AnchorRadii.GetValueOrDefault(gr.AnchorId), job.Tuning);
            frames[g] = new FarGroupFrame(anchor, FarSky.Across(anchor, Vector3.UnitY), disc, Quaternion.Identity);
        }

        return frames;
    }

    private static Vector3 RandomVector(Random rng)
    {
        while (true)
        {
            var v = new Vector3((float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1);
            if (v.LengthSquared() is > 0.01f and < 1f) return Vector3.Normalize(v);
        }
    }

    /// <summary>
    /// Review (LSKY-8): far globes spin about their vertical, so their bands and caps must lean off it as the overview's do, or
    /// the spin shows nothing and a world looks different in the two views. The far shader carries the overview's lean: the
    /// same uniform with the same default and the same lean lines.
    /// </summary>
    [Fact]
    public void The_far_globes_lean_their_patterns_as_the_overview_does()
    {
        var root = PlatformBoundaryTests.RepoRoot();
        static List<string> Lean(string text) => text.Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith("uniform float pattern_tilt_max", StringComparison.Ordinal) || l.StartsWith("float lean =", StringComparison.Ordinal)
                        || l.StartsWith("float lc =", StringComparison.Ordinal) || l.StartsWith("p = vec3(p.x, lc", StringComparison.Ordinal))
            .Select(l => l.Split("//")[0].Trim()).ToList();
        var overview = Lean(File.ReadAllText(Path.Combine(root, "app/Shaders/overview_world.gdshader")));
        var far = Lean(File.ReadAllText(Path.Combine(root, "app/Shaders/far_world.gdshader")));
        overview.Should().HaveCount(4);
        far.Should().Equal(overview);
    }
}
