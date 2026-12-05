using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// The one pick rule for the far bodies and clusters of the surface sky (AD-107, LSKY-15; design 2.7.1): which drawn sky
/// body a pointer at a screen point means, with an id-keyed hover hold. The app's <c>PlanetWorld.Pick</c> runs it only when
/// the pointer's ray meets no composed sphere and not the ground (step 1, "no picking through": a far body behind a crown
/// world, the world above or the planet is never reached), so hover, click, the telescope's click and the labels all share
/// this one rule.
/// <para>
/// The rule over <see cref="SkyCandidate"/>s (viewport pixels):
/// <list type="number">
/// <item>Only <see cref="SkyCandidate.Pickable"/> candidates count (drawn at least half faded in, and not occluded).</item>
/// <item>A far body qualifies when the pointer is within its pick radius, max(<see cref="SkyInteractionTuning.PickRadiusShare"/>
/// × drawn radius, <see cref="SkyInteractionTuning.PickMinPixels"/>), the overview's FOLLOW-1 rule. Winner: one whose bare
/// disc (its drawn radius) contains the pointer, then the nearest centre, then the larger drawn radius, then the lower id.</item>
/// <item>A cluster qualifies inside its glow radius (its <see cref="SkyCandidate.DrawnPixels"/>), and only when no far body
/// does: an individual body always beats a haze. Among clusters: nearest centre, larger glow, lower id.</item>
/// <item>Hysteresis: the held (hovered) id stays while it is pickable and the pointer is within its hold radius,
/// max(<see cref="SkyInteractionTuning.HoverHoldShare"/> × pick radius + <see cref="SkyInteractionTuning.HoverHoldExtraPixels"/>,
/// <see cref="SkyInteractionTuning.HoverHoldMinPixels"/>); another candidate takes over only when its bare disc contains the
/// pointer and the held one's does not.</item>
/// </list>
/// </para>
/// <para>
/// What a change must preserve: pure and deterministic, with a result independent of the list's order (ties end on the
/// id); allocation-free (it runs per frame over up to the far layer's globe cap); composed candidates in the list are
/// ignored (they are picked by ray); a candidate that is not pickable is never returned, held or not.
/// </para>
/// </summary>
public static class SkyPick
{
    /// <summary>A far body's pick radius, pixels: the drawn radius times the share, never below the minimum. A cluster's is its glow radius.</summary>
    public static float PickRadius(in SkyCandidate c, SkyInteractionTuning t) =>
        c.Kind == SkyCandidateKind.Cluster ? c.DrawnPixels : MathF.Max(t.PickRadiusShare * c.DrawnPixels, t.PickMinPixels);

    /// <summary>How far from its centre a held (hovered) body keeps the hover, pixels.</summary>
    public static float HoldRadius(in SkyCandidate c, SkyInteractionTuning t) =>
        MathF.Max(t.HoverHoldShare * PickRadius(c, t) + t.HoverHoldExtraPixels, t.HoverHoldMinPixels);

    /// <summary>Whether the pointer lies on the body's drawn disc itself (its bare disc), not just within the generous pick radius.</summary>
    public static bool OnBareDisc(in SkyCandidate c, Vector2 pointer) => Vector2.Distance(c.ScreenCentre, pointer) <= c.DrawnPixels;

    /// <summary>
    /// The index in <paramref name="candidates"/> of the body the pointer means, or −1. <paramref name="held"/> is the id hovered
    /// in the previous frame (−1: none), which keeps the hover by the hysteresis rule; pass −1 for a decision from nothing.
    /// </summary>
    public static int Best(ReadOnlySpan<SkyCandidate> candidates, Vector2 pointer, SkyInteractionTuning tuning, int held = -1)
    {
        var heldIndex = -1;
        if (held >= 0)
        {
            for (var i = 0; i < candidates.Length; i++)
            {
                var c = candidates[i];
                if (c.Id != held || c.Kind == SkyCandidateKind.Composed || !c.Pickable) continue;
                if (Vector2.Distance(c.ScreenCentre, pointer) <= HoldRadius(c, tuning)) heldIndex = i;
                break;
            }
        }

        var fresh = Fresh(candidates, pointer, tuning);
        if (heldIndex < 0) return fresh;
        if (fresh < 0 || fresh == heldIndex || candidates[fresh].Id == held) return heldIndex;
        // Another body takes the hover from the held one only when the pointer is on its own drawn disc (and not on the held one's).
        var takeover = OnBareDisc(candidates[fresh], pointer) && !OnBareDisc(candidates[heldIndex], pointer);
        return takeover ? fresh : heldIndex;
    }

    /// <summary>The rule without hysteresis: far bodies first (bare disc, nearest centre, larger, lower id), then clusters.</summary>
    private static int Fresh(ReadOnlySpan<SkyCandidate> candidates, Vector2 pointer, SkyInteractionTuning tuning)
    {
        var best = -1;
        var bestBare = false;
        var bestDistance = float.MaxValue;
        for (var pass = 0; pass < 2 && best < 0; pass++)
        {
            var kind = pass == 0 ? SkyCandidateKind.Far : SkyCandidateKind.Cluster;
            for (var i = 0; i < candidates.Length; i++)
            {
                var c = candidates[i];
                if (c.Kind != kind || !c.Pickable) continue;
                var d = Vector2.Distance(c.ScreenCentre, pointer);
                if (!(d <= PickRadius(c, tuning))) continue;
                var bare = d <= c.DrawnPixels;
                if (best >= 0 && !Better(bare, d, c, bestBare, bestDistance, candidates[best])) continue;
                (best, bestBare, bestDistance) = (i, bare, d);
            }
        }

        return best;
    }

    /// <summary>The winner order: on its bare disc, then the nearer centre, then the larger drawn radius, then the lower id.</summary>
    private static bool Better(bool bare, float distance, in SkyCandidate c, bool bestBare, float bestDistance, in SkyCandidate best)
    {
        // Clusters are only weighed among themselves (pass 2) and qualify inside their glow radius, which is their drawn
        // radius, so for them the bare test is always true and the order falls to the distance.
        if (bare != bestBare) return bare;
        if (distance != bestDistance) return distance < bestDistance;
        if (c.DrawnPixels != best.DrawnPixels) return c.DrawnPixels > best.DrawnPixels;
        return c.Id < best.Id;
    }
}
