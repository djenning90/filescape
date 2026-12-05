using System.Numerics;
using FileScape.Core.Planets;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// The far layer's level of detail (AD-107, LSKY-12; design 2.6.3): greedy spacing per group, largest first, pins always drawn,
/// resolution, hysteresis, caps that fold the lowest-ranked first, independence from item (discovery) order, and folding into
/// clusters that are each counted once.
/// </summary>
public sealed class FarSkyLodTests
{
    private const float Ppr = 749f; // pixels per radian of the 1600×900 window at 62°
    private static readonly FarSkyTuning T = new();

    /// <summary>A direction <paramref name="pxRight"/>, <paramref name="pxUp"/> pixels from the view centre along +Z.</summary>
    private static Vector3 At(float pxRight, float pxUp = 0) => Vector3.Normalize(new Vector3(pxRight / Ppr, pxUp / Ppr, 1));

    private static FarLodItem Item(int i, Vector3 d, float px, int group = 0, bool pinned = false, bool was = false, int parent = -1, float weight = 0) =>
        new(i, group, d, px, weight, $"k{i:D5}", pinned, was, parent);

    [Fact]
    public void No_two_drawn_bodies_of_a_group_are_closer_than_the_spacing()
    {
        var rng = new Random(3);
        var items = Enumerable.Range(0, 2000).Select(i => Item(i, At((float)rng.NextDouble() * 800 - 400, (float)rng.NextDouble() * 400 - 200), 2 + 10 * (float)rng.NextDouble())).ToList();
        var r = FarSkyLod.Decide(items, items.Count, Ppr, T, firstDecision: true);
        var drawn = items.Where(it => r.Accepted[it.Index]).ToList();
        drawn.Count.Should().BeGreaterThan(300);
        for (var a = 0; a < drawn.Count; a++)
        {
            for (var b = a + 1; b < drawn.Count; b++)
            {
                var px = 2 * MathF.Asin(Vector3.Distance(drawn[a].Direction, drawn[b].Direction) / 2) * Ppr;
                px.Should().BeGreaterThanOrEqualTo(T.MinSpacingPixels - 0.01f);
            }
        }
    }

    [Fact]
    public void The_larger_body_wins_and_pins_always_draw()
    {
        var items = new List<FarLodItem> { Item(0, At(0), 3), Item(1, At(5), 9), Item(2, At(150), 1f, pinned: true), Item(3, At(300), 1f), Item(4, At(153), 20) };
        var r = FarSkyLod.Decide(items, 5, Ppr, T, firstDecision: true);
        r.Accepted[1].Should().BeTrue("the larger");
        r.Accepted[0].Should().BeFalse("too close to the larger");
        r.Accepted[2].Should().BeTrue("pinned, however small or crowded");
        r.Accepted[4].Should().BeFalse("a pinned body keeps its room even against a larger one");
        r.Accepted[3].Should().BeFalse("below the resolve threshold");
    }

    [Fact]
    public void Hysteresis_keeps_what_was_drawn_and_asks_more_of_a_newcomer()
    {
        // Two bodies 11 px apart: the first decision (12 px) draws one; drawn before, both stay (merge at 10 px).
        var pair = new List<FarLodItem> { Item(0, At(0), 5), Item(1, At(11), 4) };
        FarSkyLod.Decide(pair, 2, Ppr, T, firstDecision: true).Globes.Should().Be(1);
        var kept = pair.Select(p => p with { WasAccepted = true }).ToList();
        FarSkyLod.Decide(kept, 2, Ppr, T, firstDecision: false).Globes.Should().Be(2);
        // A newcomer 13 px from a drawn body needs 14 px (split): it stays folded.
        var newcomer = new List<FarLodItem> { Item(0, At(0), 5, was: true), Item(1, At(13), 4) };
        FarSkyLod.Decide(newcomer, 2, Ppr, T, firstDecision: false).Accepted[1].Should().BeFalse();
        var far = new List<FarLodItem> { Item(0, At(0), 5, was: true), Item(1, At(15), 4) };
        FarSkyLod.Decide(far, 2, Ppr, T, firstDecision: false).Accepted[1].Should().BeTrue();
    }

    [Fact]
    public void Every_well_spaced_resolvable_body_is_drawn_unless_the_cap_is_reached()
    {
        var items = new List<FarLodItem>();
        for (var x = 0; x < 40; x++)
        {
            for (var y = 0; y < 20; y++) items.Add(Item(items.Count, At(x * 20 - 400, y * 20 - 200), 3f + (x + y) % 5));
        }

        var r = FarSkyLod.Decide(items, items.Count, Ppr, T, firstDecision: true);
        r.Globes.Should().Be(items.Count);
        var capped = FarSkyLod.Decide(items, items.Count, Ppr, T with { GlobeCap = 100 }, firstDecision: true);
        capped.Globes.Should().Be(100);
        capped.GlobesCapped.Should().Be(items.Count - 100);
        var smallestDrawn = items.Where(it => capped.Accepted[it.Index]).Min(it => it.Pixels);
        var largestFolded = items.Where(it => !capped.Accepted[it.Index]).Max(it => it.Pixels);
        smallestDrawn.Should().BeGreaterThanOrEqualTo(largestFolded, "the lowest-ranked fold first");
    }

    [Fact]
    public void The_drawn_set_does_not_depend_on_item_order()
    {
        var rng = new Random(11);
        var items = Enumerable.Range(0, 1500).Select(i => Item(i, At((float)rng.NextDouble() * 600 - 300, (float)rng.NextDouble() * 300 - 150), 2 + 4 * (float)rng.Next(0, 3), group: i % 3)).ToList();
        var forward = FarSkyLod.Decide(items, items.Count, Ppr, T, firstDecision: true);
        var shuffled = items.OrderBy(_ => rng.Next()).ToList();
        var other = FarSkyLod.Decide(shuffled, items.Count, Ppr, T, firstDecision: true);
        other.Accepted.Should().Equal(forward.Accepted);
        other.ClusterOf.Should().Equal(forward.ClusterOf);
    }

    [Fact]
    public void Groups_are_spaced_independently()
    {
        var items = new List<FarLodItem> { Item(0, At(0), 5, group: 0), Item(1, At(0), 5, group: 1) };
        FarSkyLod.Decide(items, 2, Ppr, T, firstDecision: true).Globes.Should().Be(2);
    }

    [Fact]
    public void Folded_bodies_join_their_nearest_drawn_ancestor_or_their_top_system_and_count_once()
    {
        // 0 a large system root; 1, 2 its moons right beside it (folded into 0); 3 a small top system with 4 under it (both folded
        // because 3 sits beside the large root): 4 joins 3's cluster, 3 its own.
        var items = new List<FarLodItem>
        {
            Item(0, At(0), 10),
            Item(1, At(3), 4, parent: 0),
            Item(2, At(-3), 4, parent: 0),
            Item(3, At(6), 3),
            Item(4, At(7), 2, parent: 3),
        };
        var r = FarSkyLod.Decide(items, 5, Ppr, T, firstDecision: true);
        r.Accepted.Should().Equal(true, false, false, false, false);
        r.ClusterOf.Should().Equal(-1, 0, 0, 3, 3);
        r.Folded.Should().Be(4);
        r.Clusters.Should().HaveCount(2);
        r.Clusters.Single(c => c.Root == 0).RootAccepted.Should().BeTrue();
        var capped = FarSkyLod.Decide(items, 5, Ppr, T with { ClusterCap = 1 }, firstDecision: true);
        capped.Clusters.Should().ContainSingle().Which.Root.Should().Be(0);
        capped.ClustersCapped.Should().Be(1);
        capped.ClusterOf.Should().Equal(-1, 0, 0, -1, -1);
    }
}
