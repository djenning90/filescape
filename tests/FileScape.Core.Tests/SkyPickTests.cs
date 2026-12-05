using System.Numerics;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// The one pick rule for far bodies and clusters in the surface sky (AD-107, LSKY-15, design 2.7.1): the 8 px minimum, the
/// bare disc before the nearest centre, the tie order, an individual body before a cluster, nothing hidden or faded out,
/// composed bodies left to the ray, and the id-keyed hover hold. Also the keyboard focus order of <c>]</c>/<c>[</c>
/// (<see cref="SkyFocusCycle"/>, LSKY-20): nearest the centre first, kept while the camera holds, hidden bodies skipped.
/// </summary>
public class SkyPickTests
{
    private static readonly SkyInteractionTuning T = new();

    private static SkyCandidate Far(int id, float x, float y, float px, bool occluded = false, float fade = 1f) =>
        new(id, SkyCandidateKind.Far, new Vector2(x, y), px, 2000f, occluded, fade);

    private static SkyCandidate Cluster(int id, float x, float y, float glow) =>
        new(id, SkyCandidateKind.Cluster, new Vector2(x, y), glow, 2000f, false, 1f);

    private static int PickId(SkyCandidate[] c, float x, float y, int held = -1)
    {
        var i = SkyPick.Best(c, new Vector2(x, y), T, held);
        return i < 0 ? -1 : c[i].Id;
    }

    [Fact]
    public void A_small_body_is_picked_within_the_minimum_radius_and_not_beyond()
    {
        SkyCandidate[] c = [Far(7, 100, 100, 2)];
        PickId(c, 107.9f, 100).Should().Be(7, "within 8 px of a 2 px body");
        PickId(c, 108.1f, 100).Should().Be(-1, "beyond the 8 px minimum");
    }

    [Fact]
    public void A_large_body_is_picked_within_a_quarter_more_than_its_drawn_radius()
    {
        SkyCandidate[] c = [Far(7, 100, 100, 20)];
        PickId(c, 124.9f, 100).Should().Be(7, "1.25 × 20 px");
        PickId(c, 125.1f, 100).Should().Be(-1);
    }

    [Fact]
    public void The_bare_disc_wins_over_a_nearer_centre()
    {
        // The pointer is 9 px from the large body's centre (on its 10 px disc) and 6 px from the small one's (within its 8 px minimum, off its 2 px disc).
        SkyCandidate[] c = [Far(1, 100, 100, 10), Far(2, 115, 100, 2)];
        PickId(c, 109, 100).Should().Be(1);
    }

    [Fact]
    public void Then_the_nearest_centre_then_the_larger_then_the_lower_id()
    {
        PickId([Far(1, 100, 100, 3), Far(2, 110, 100, 3)], 106, 100).Should().Be(2, "nearer centre");
        PickId([Far(1, 100, 100, 3), Far(2, 110, 100, 4)], 105, 100).Should().Be(2, "equal distance: the larger");
        PickId([Far(5, 100, 100, 3), Far(4, 110, 100, 3)], 105, 100).Should().Be(4, "equal distance and size: the lower id");
        PickId([Far(4, 110, 100, 3), Far(5, 100, 100, 3)], 105, 100).Should().Be(4, "whatever the list's order");
    }

    [Fact]
    public void An_individual_body_beats_a_cluster_and_a_cluster_picks_inside_its_glow()
    {
        SkyCandidate[] c = [Cluster(30, 100, 100, 25), Far(3, 115, 100, 2)];
        PickId(c, 110, 100).Should().Be(3, "the body qualifies (5 px from it), so the haze around it does not");
        PickId(c, 90, 100).Should().Be(30, "inside the glow, no body near");
        PickId(c, 70, 100).Should().Be(-1, "outside the glow");
    }

    [Fact]
    public void Hidden_and_faded_bodies_and_composed_candidates_are_never_picked()
    {
        PickId([Far(1, 100, 100, 10, occluded: true)], 100, 100).Should().Be(-1, "occluded");
        PickId([Far(1, 100, 100, 10, fade: 0.49f)], 100, 100).Should().Be(-1, "not yet drawn");
        PickId([Far(1, 100, 100, 10, fade: 0.5f)], 100, 100).Should().Be(1, "drawn at half fade");
        PickId([new SkyCandidate(9, SkyCandidateKind.Composed, new Vector2(100, 100), 40, 30, false, 1)], 100, 100).Should().Be(-1, "composed bodies are picked by ray");
        PickId([Far(1, 100, 100, 10, occluded: true)], 100, 100, held: 1).Should().Be(-1, "a held body that became hidden is let go");
    }

    [Fact]
    public void The_hover_holds_beyond_the_pick_radius_until_another_body_is_under_the_pointer()
    {
        // A 4 px body: pick radius 8 px, hold radius max(1.5 × 8 + 4, 10) = 16 px.
        SkyCandidate[] c = [Far(1, 100, 100, 4), Far(2, 122, 100, 4)];
        PickId(c, 112, 100).Should().Be(-1, "from nothing, 12 px and 10 px are outside both pick radii");
        PickId(c, 112, 100, held: 1).Should().Be(1, "held: 12 px is inside the hold");
        PickId(c, 115, 100, held: 1).Should().Be(1, "the other body's pick radius (7 px from it) does not take the hover: only its own disc would");
        PickId(c, 116.5f, 100, held: 1).Should().Be(2, "past the 16 px hold, the other body (5.5 px away) is picked");
        PickId(c, 119, 100, held: 1).Should().Be(2);
        SkyCandidate[] close = [Far(1, 100, 100, 4), Far(2, 112, 100, 4)];
        PickId(close, 109, 100, held: 1).Should().Be(2, "on the other body's own disc: it takes over");
        PickId(close, 103, 100, held: 1).Should().Be(1);
    }

    [Fact]
    public void The_hold_radius_is_never_below_its_minimum()
    {
        SkyPick.HoldRadius(Far(1, 0, 0, 0.5f), T with { PickMinPixels = 2, HoverHoldMinPixels = 10 }).Should().Be(10);
        SkyPick.PickRadius(Cluster(1, 0, 0, 30), T).Should().Be(30);
    }

    // ------------------------------------------------------------------ the keyboard focus order

    private static readonly Vector3 Ahead = new(0, 0, -1);

    private static SkyFocusEntry[] Entries(params (int Id, float Degrees)[] e) => e.Select(x => new SkyFocusEntry(x.Id, x.Degrees * MathF.PI / 180f)).ToArray();

    [Fact]
    public void Focus_steps_nearest_the_centre_first_and_wraps_both_ways()
    {
        var cycle = new SkyFocusCycle();
        var v = Entries((10, 20), (11, 5), (12, 12));
        var now = TimeSpan.FromSeconds(1);
        var a = cycle.Step(v, 1, Ahead, now, -1, T);
        a.Should().Be(11);
        var b = cycle.Step(v, 1, Ahead, now, a, T);
        b.Should().Be(12);
        var c = cycle.Step(v, 1, Ahead, now, b, T);
        c.Should().Be(10);
        cycle.Step(v, 1, Ahead, now, c, T).Should().Be(11, "wraps round");
        cycle.Step(v, -1, Ahead, now, 11, T).Should().Be(10, "[ steps back and wraps");
        new SkyFocusCycle().Step(v, -1, Ahead, now, -1, T).Should().Be(11, "the first press of either key goes to the nearest");
    }

    [Fact]
    public void The_order_is_kept_while_the_camera_holds_and_taken_again_after_a_turn_or_a_pause()
    {
        var cycle = new SkyFocusCycle();
        var now = TimeSpan.FromSeconds(1);
        var first = cycle.Step(Entries((1, 5), (2, 10), (3, 15)), 1, Ahead, now, -1, T);
        first.Should().Be(1);
        // The sky turns a little: body 3 is now nearest the centre, but the snapshot keeps the order.
        var moved = Entries((1, 9), (2, 8), (3, 2));
        cycle.Step(moved, 1, Ahead, now + TimeSpan.FromSeconds(1), 1, T).Should().Be(2);
        // After the hold (3 s), a fresh order: nearest first, continuing from the current body's place in it.
        cycle.Step(moved, 1, Ahead, now + TimeSpan.FromSeconds(5), 2, T).Should().Be(1, "fresh order 3, 2, 1: after 2 comes 1");
        // A turn of more than 2° takes a fresh order too.
        var turned = Vector3.Normalize(new Vector3(MathF.Sin(3 * MathF.PI / 180), 0, -MathF.Cos(3 * MathF.PI / 180)));
        cycle.Step(Entries((1, 9), (2, 8), (3, 2)), 1, turned, now + TimeSpan.FromSeconds(5.5), 3, T).Should().Be(2);
    }

    [Fact]
    public void A_body_that_is_no_longer_visible_is_skipped_and_nothing_in_view_focuses_nothing()
    {
        var cycle = new SkyFocusCycle();
        var now = TimeSpan.FromSeconds(1);
        cycle.Step(Entries((1, 5), (2, 10), (3, 15)), 1, Ahead, now, -1, T).Should().Be(1);
        cycle.Step(Entries((1, 5), (3, 15)), 1, Ahead, now, 1, T).Should().Be(3, "body 2 went behind a world: skipped");
        cycle.Step([], 1, Ahead, now, 3, T).Should().Be(-1);
    }
}
