using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// How far the overview camera may zoom out, from what is in view (PLANET-192, AD-98). DJ (seventh pass): "allow zooming
/// far enough out to understand the selected system and its neighbors … Derive useful framing limits from the visible
/// system and current focus." Before, the wheel stopped at a fixed 6,000 m whatever the universe; at the Ubuntu root,
/// whose ring of top-level folders and their systems is kilometres across, that cut off the neighbourhood.
/// <para>
/// It owns the sizes the overview frames by and the wheel's limits; <c>PlanetWorld.Universe.cs</c> draws, smooths and
/// clamps with them. The farthest zoom is <see cref="NeighbourhoodSystems"/> × the focus's neighbourhood (its own system,
/// or the system it orbits in, which holds its siblings: its neighbours), never less than <see cref="FloorMetres"/> (the
/// old fixed limit, so no universe is more constrained than before) and never more than <see cref="UniverseSystems"/> ×
/// the whole universe's extent (or <see cref="CeilingMetres"/>), so you can always see the selection among its
/// neighbours but not lose the map in empty space.
/// </para>
/// <para>The universe's extent is <see cref="OrbitingUniverse.ReachMetres"/>, which holds at every moment of the worlds' motion
/// (CMOT-4): measured from the places of one moment it would be up to 1.7 times too small a while later, and the limits
/// would drift with the time.</para>
/// <para>It also owns how a world that drifts up to the still camera gets out of its way (<see cref="NearScale"/>, CMOT-4).</para>
/// <para>What a change must preserve: the wheel never jumps the camera (a limit that shrinks below the current distance
/// stops zooming out there; it does not pull the camera in: <see cref="WheelDistance"/>); the plain notch is
/// <see cref="OverviewControls.WheelDistanceFactor"/>'s; the far clip always contains the universe from the farthest zoom.</para>
/// </summary>
public static class OverviewFraming
{
    /// <summary>The closest the wheel goes, metres (unchanged from the 2026-11-11 tuning).</summary>
    public const float MinMetres = 4f;

    /// <summary>The farthest zoom is never less than this, metres: the fixed limit before PLANET-192.</summary>
    public const float FloorMetres = 6000f;

    /// <summary>
    /// The farthest zoom: this many neighbourhood sizes from the focus. With the 62° lens a system of size S (its ring plus a
    /// margin) fills about 2·S/(2·d·tan 31°) of the view's height at distance d: at 3 × it fills ≈ 55 %, the whole
    /// neighbourhood in view with room round it.
    /// </summary>
    public const float NeighbourhoodSystems = 3f;

    /// <summary>The farthest zoom is never more than this many universe extents (the whole map then fills ≈ 55 % of the view).</summary>
    public const float UniverseSystems = 3f;

    /// <summary>An absolute ceiling, metres: the vast fixture's laid-out universe is hundreds of kilometres across (AD-81).</summary>
    public const float CeilingMetres = 2_000_000f;

    /// <summary>The far clip is at least this, metres (the overview's before PLANET-192).</summary>
    public const float FarFloorMetres = 30000f;

    /// <summary>
    /// A system's size for framing, metres: its ring plus a margin (1.3 × the ring radius + the body) or, for a world with
    /// no children, a few body radii (4 ×), so a lone world is not framed as a speck. (Moved from the app, unchanged.)
    /// </summary>
    public static float SystemSize(UniverseBody b) => MathF.Max(b.Radius * 4f, b.OrbitRadius * 1.3f + b.Radius);

    /// <summary>
    /// The size of <paramref name="focus"/>'s neighbourhood, metres from the focus: its own system, or the system of
    /// <paramref name="parent"/> it orbits in (its siblings are its neighbours) measured from the focus, whichever is larger.
    /// </summary>
    public static float NeighbourhoodSize(UniverseBody focus, UniverseBody? parent)
    {
        var own = SystemSize(focus);
        if (parent is not { } p) return own;
        return MathF.Max(own, Vector3.Distance(focus.Position, p.Position) + SystemSize(p));
    }

    /// <summary>
    /// The farthest the wheel may take the camera from the focus, metres: <see cref="NeighbourhoodSystems"/> ×
    /// <paramref name="neighbourhood"/>, at least <see cref="FloorMetres"/>, at most <see cref="UniverseSystems"/> ×
    /// (<paramref name="universeExtent"/> + <paramref name="focusFromCentre"/>, the farthest the focus ever is from the root
    /// (<see cref="OrbitingUniverse.ReachOf"/>), so a focus at the edge can still see the whole map) and <see cref="CeilingMetres"/>.
    /// </summary>
    public static float MaxDistance(float neighbourhood, float universeExtent, float focusFromCentre = 0f)
    {
        var ceiling = MathF.Min(CeilingMetres, MathF.Max(FloorMetres, UniverseSystems * (universeExtent + focusFromCentre)));
        return Math.Clamp(NeighbourhoodSystems * neighbourhood, FloorMetres, ceiling);
    }

    /// <summary>
    /// One wheel notch: <paramref name="current"/> (the distance target) × <paramref name="factor"/>, within
    /// [<see cref="MinMetres"/>, <paramref name="max"/>]; a limit already passed (the focus changed to a smaller
    /// neighbourhood) stops a zoom out where it is and never pulls the camera in.
    /// </summary>
    public static float WheelDistance(float current, float factor, float max)
    {
        var next = current * factor;
        if (factor > 1f) return current >= max ? current : MathF.Min(next, max); // out: stop at the limit, or where it already is past it
        return MathF.Max(next, MathF.Min(current, MinMetres)); // in: stop at the closest
    }

    /// <summary>A world nearer to the camera than this many of its radii begins to shrink (it is 19° across then), and is gone at the second, well before the camera could be in it.</summary>
    public const float NearFullRadii = 6f, NearGoneRadii = 2.5f;

    /// <summary>
    /// How much of its size a world keeps at this distance from the camera: 1 from <see cref="NearFullRadii"/> on, 0 within
    /// <see cref="NearGoneRadii"/>. The camera stands still beside the world it looks at while the others go round, and some
    /// come by: without this one would grow to fill the view and vanish as the camera went through its surface. It never
    /// applies to the world held still, which is the one looked at and flown to.
    /// </summary>
    public static float NearScale(float distanceMetres, float radiusMetres)
    {
        var u = Math.Clamp((distanceMetres / MathF.Max(radiusMetres, 1e-6f) - NearGoneRadii) / (NearFullRadii - NearGoneRadii), 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    /// <summary>The far clip for the camera at <paramref name="distance"/> from a universe of <paramref name="extent"/>, metres: all of it, with room, from any focus inside it and however its rings stand.</summary>
    public static float FarClip(float distance, float extent) => MathF.Max(FarFloorMetres, 1.1f * (distance + 2f * extent));

    /// <summary>
    /// The far clip is at most this many times the near clip. Godot derives the far plane from the projection matrix, where
    /// 2 × near / far is added to 1 in single precision: beyond about 3 × 10⁷ it is lost, the view has no far plane, and the
    /// engine draws no world at all (found on the vast fixture, where only the names were left). At 2 × 10⁶ the far plane
    /// is right to about an eighth, within what <see cref="FarClip"/> leaves behind the farthest world from all but the rim.
    /// </summary>
    public const float MaxFarToNear = 2e6f;

    /// <summary>The near clip is at most this share of the camera's distance from its focus, so it never cuts into the world looked at.</summary>
    public const float MaxNearShare = 0.1f;

    /// <summary>
    /// The overview camera's near and far clips, metres: <see cref="FarClip"/>, and a near clip of
    /// <paramref name="usualNear"/> raised as far as the far one needs (<see cref="MaxFarToNear"/>). Only where that would
    /// reach into the world looked at (<see cref="MaxNearShare"/>) is the far clip shortened instead: worlds thousands of
    /// kilometres behind it are then left out while you are metres away, instead of everything.
    /// </summary>
    public static (float Near, float Far) Clips(float distance, float extent, float usualNear)
    {
        var far = FarClip(distance, extent);
        var near = MathF.Max(usualNear, MathF.Min(far / MaxFarToNear, distance * MaxNearShare));
        return (near, MathF.Min(far, near * MaxFarToNear));
    }
}
