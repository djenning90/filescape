using System.Numerics;
using FileScape.Core.Planets;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// Asynchronous discovery in the surface's sky (AD-107, LSKY-13; design 2.6.5): over 60 relayouts while the tree grows, every
/// body already in the visit's layer stays exactly where it was drawn and new ones grow out of their parents; a sibling that
/// would land on another waits; pinned bodies never fade; and the drawn set does not depend on the discovery order.
/// </summary>
public sealed class FarSkyContinuityTests
{
    [Fact]
    public void Sixty_relayouts_never_move_an_existing_far_body()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe);
        // Start with the way to occ, occ's own children and the root's top level listed (a first visit).
        tree.Answer(0);
        tree.Answer(tree.Id("/home"));
        tree.Answer(tree.Id("/home/occ"));
        var job = tree.Job();
        var layer = FarSkyLayer.Build(job);
        layer.FullReplace.Should().BeTrue();
        var rng = new Random(60);
        var addedTotal = 0;
        for (var step = 0; step < 60; step++)
        {
            // Discovery lists a few more folders (two a second for a few seconds).
            var candidates = Enumerable.Range(0, tree.Tree.Count).Where(i => tree.Tree[i].ScanState != Model.DirScanState.Complete).ToList();
            foreach (var id in candidates.OrderBy(_ => rng.Next()).Take(4)) tree.Answer(id);
            var before = Snapshot(layer, FarSkyTests.Frames(layer, job));
            var next = FarSkyLayer.Build(tree.Job(previous: layer));
            next.FullReplace.Should().BeFalse();
            var after = Snapshot(next, FarSkyTests.Frames(next, job)); // frames keyed by anchor id: the same for both layers
            foreach (var (id, dir) in before)
            {
                after.Should().ContainKey(id);
                after[id].Should().Be(dir, $"existing far body {tree.PathOf(id)} must not move within a visit (step {step})");
            }

            foreach (var id in next.Added)
            {
                var i = next.Index[id];
                var p = next.ParentIndex[i];
                next.Bodies[i].Position.Should().Be(next.Bodies[p].Position + next.Bodies[i].Offset, "a new body hangs from its parent's existing place");
            }

            addedTotal += next.Added.Count;
            layer = next;
        }

        addedTotal.Should().BeGreaterThan(30, "discovery added worlds during the visit");
    }

    [Fact]
    public void A_sibling_that_would_land_on_another_waits()
    {
        Vector3[] siblings = [new(10, 0, 0), new(-10, 0, 0)];
        FarSkyContinuity.TooClose(new Vector3(9, 0, 1), siblings, 0.6f).Should().BeTrue();
        FarSkyContinuity.TooClose(new Vector3(0, 0, 10), siblings, 0.6f).Should().BeFalse();
        FarSkyContinuity.TooClose(new Vector3(0, 0, 10), [], 0.6f).Should().BeFalse();
    }

    [Fact]
    public void The_merge_keeps_existing_bodies_takes_their_new_listing_state_and_respects_its_limit()
    {
        var root = new UniverseBody(0, -1, Vector3.Zero, 2, 0, Discovery.Listed, 0, Vector3.UnitY, 10) { Offset = Vector3.Zero };
        var a = new UniverseBody(1, 0, new Vector3(10, 0, 0), 1, 1, Discovery.Unknown, 0, Vector3.UnitY, 0) { Offset = new Vector3(10, 0, 0) };
        var aMoved = a with { Position = new Vector3(0, 0, 12), Offset = new Vector3(0, 0, 12), Discovery = Discovery.Listed, Radius = 3 };
        var b = new UniverseBody(2, 0, new Vector3(-10, 0, 0), 1, 1, Discovery.Unknown, 0, Vector3.UnitY, 0) { Offset = new Vector3(-10, 0, 0) };
        var c = new UniverseBody(3, 2, new Vector3(-11, 0, 0), 1, 2, Discovery.Unknown, 0, Vector3.UnitY, 0) { Offset = new Vector3(-1, 0, 0) };
        var m = FarSkyContinuity.Merge([root, a], [root, aMoved, b, c], 0.6f, 10);
        m.Bodies.Select(x => x.NodeId).Should().Equal(0, 1, 2, 3);
        m.Bodies[1].Position.Should().Be(a.Position);
        m.Bodies[1].Radius.Should().Be(1);
        m.Bodies[1].Discovery.Should().Be(Discovery.Listed);
        m.Added.Should().Equal(2, 3);
        var limited = FarSkyContinuity.Merge([root, a], [root, aMoved, b, c], 0.6f, 3);
        limited.Added.Should().Equal(2);
        limited.Deferred.Should().Equal(3);
    }

    [Fact]
    public void Fades_grow_new_bodies_fade_removed_ones_and_never_drop_a_pinned_one()
    {
        var t = new FarSkyTuning();
        var fades = new FarSkyFades();
        fades.Reset([1, 2]);
        fades.Fade(1).Should().Be(1);
        fades.Want(new HashSet<int> { 1, 3 });
        var dt = TimeSpan.FromSeconds(1.0 / 60);
        var pinned = new HashSet<int>();
        float last3 = 0, last2 = 1;
        for (var f = 0; f < 30; f++)
        {
            fades.Advance(dt, pinned, t);
            (fades.Fade(3) - last3).Should().BeLessThanOrEqualTo((float)(dt.TotalSeconds / t.NewBodyGrow.TotalSeconds) + 1e-5f, "no step larger than one frame's share");
            (last2 - fades.Fade(2)).Should().BeLessThanOrEqualTo((float)(dt.TotalSeconds / t.RemovedFade.TotalSeconds) + 1e-5f);
            last3 = fades.Fade(3);
            last2 = fades.Fade(2);
        }

        fades.Fade(3).Should().BeApproximately(0.25f, 0.01f, "half a second of a two-second grow");
        fades.Grow(3).Should().BeApproximately(0.25f, 0.01f);
        fades.Fade(2).Should().BeApproximately(0.5f, 0.01f, "half a second of a one-second fade");
        pinned.Add(2);
        fades.Want(new HashSet<int> { 3 });
        for (var f = 0; f < 600; f++) fades.Advance(dt, pinned, t);
        fades.Fade(2).Should().Be(1, "a pinned body is held until released");
        fades.Fade(1).Should().Be(0);
        fades.Fade(3).Should().Be(1);
        pinned.Clear();
        for (var f = 0; f < 120; f++) fades.Advance(dt, pinned, t);
        fades.Fade(2).Should().Be(0);
        fades.Count.Should().Be(1);
    }

    [Fact]
    public void The_drawn_set_does_not_depend_on_the_order_bodies_arrive_in()
    {
        // The same places in another order (each level's folders reversed, as another discovery order would list them): the
        // level of detail ranks by size, weight and path, never by position in the list or by id. (A tree discovered in another
        // order gets other ids, and UniverseLayout hashes ids into its tilts and starting angles: that is another map, in the
        // overview as well, so the comparison is made on one map.)
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var t = new FarSkyTuning { MinSpacingPixels = 40, SplitPixels = 44, MergePixels = 36 };
        var job = tree.Job(tuning: t, pixelsPerRadian: 400);
        var layout = OverviewAttention.SurfaceLayout(tree.Tree, null, 0, job.OnTheWay, job.Attention!);
        var reordered = layout.OrderBy(b => b.Depth).ThenByDescending(b => tree.PathOf(b.NodeId), StringComparer.Ordinal).ToList();
        reordered.Select(b => b.NodeId).Should().NotEqual(layout.Select(b => b.NodeId));
        var a = FarSkyLayer.Build(job with { Layout = layout });
        var b = FarSkyLayer.Build(job with { Layout = reordered });
        var drawnA = a.Bodies.Where(x => a.Accepted(x.NodeId)).Select(x => x.NodeId).ToHashSet();
        var drawnB = b.Bodies.Where(x => b.Accepted(x.NodeId)).Select(x => x.NodeId).ToHashSet();
        drawnA.Count.Should().BeGreaterThan(5);
        a.Lod.Folded.Should().BeGreaterThan(0, "the test must make the level of detail choose");
        drawnB.Should().BeEquivalentTo(drawnA);
    }

    [Fact]
    public void A_pinned_body_is_drawn_whatever_the_level_of_detail_decides()
    {
        var tree = new FarSkyTree(FarSkyTree.Universe).ListAll();
        var t = new FarSkyTuning { MinSpacingPixels = 200, SplitPixels = 200, MergePixels = 200 };
        var free = FarSkyLayer.Build(tree.Job(tuning: t));
        var folded = free.Bodies.First(x => free.Member(x.NodeId) && !free.Accepted(x.NodeId)).NodeId;
        var pinned = FarSkyLayer.Build(tree.Job(tuning: t, pinned: new HashSet<int> { folded }));
        pinned.Accepted(folded).Should().BeTrue();
    }

    private static Dictionary<int, Vector3> Snapshot(FarSkyLayer layer, FarGroupFrame[] frames)
    {
        var places = new Vector3[layer.Bodies.Count];
        layer.Compose(0, places);
        var map = new Dictionary<int, Vector3>();
        for (var i = 0; i < layer.Bodies.Count; i++)
        {
            if (layer.Group[i] < 0) continue;
            map[layer.Bodies[i].NodeId] = layer.Drawn(i, places, frames[layer.Group[i]]).Direction;
        }

        return map;
    }
}
