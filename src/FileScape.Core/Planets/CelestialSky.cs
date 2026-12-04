using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// Where a world in a surface's sky hangs once it has moved (CMOT-1, CMOT-2; AD-106): the geometry between the angles of
/// <see cref="CelestialMotion"/> and a centre in the planet's own frame (metres, +Y the arrival pole). It exists in Core so
/// the app's sky, its picking, its telescope and the tests use one construction.
/// <para>
/// What a change must preserve: the worlds that hang over a planet (its crown) turn by <b>one</b> angle about the arrival
/// pole. So every distance between them, to the planet and above the horizon is the composed one at every moment, and each
/// keeps the bearing of its pad to within the swing. Only centres turn; which way a world is turned is decided by its rest
/// place (PlanetWorld.ChildPlacement), so the ground you land on never rotates. The belt of small moons has no pads and goes
/// round its own tilted ring. Pure; angles are radians.
/// </para>
/// </summary>
public static class CelestialSky
{
    /// <summary>The centre of a world of the crown: its composed centre turned about the arrival pole by the system's swing.</summary>
    public static Vector3 Centre(Vector3 rest, double swingRadians) => CelestialMotion.Turn(rest, Vector3.UnitY, swingRadians);

    /// <summary>How many pads lead down from a world: what decides how far its crown may swing (<see cref="CelestialMotion.SkySwingOf"/>). The way back has its own place and does not count.</summary>
    public static int ChildPads(PlanetComposition comp)
    {
        var n = 0;
        foreach (var l in comp.Launchers)
        {
            if (!l.IsParent) n++;
        }

        return n;
    }

    /// <summary>The centre of a belt moon: turned about the belt's own axis (<see cref="PlanetComposition.BeltNormal"/>).</summary>
    public static Vector3 BeltPlace(Vector3 rest, Vector3 beltNormal, double beltRadians) => CelestialMotion.Turn(rest, beltNormal, beltRadians);

    /// <summary>
    /// A centre part of the way from one place to another, round the planet instead of through it: the direction follows
    /// the great circle and the distance changes evenly. For a world that a new listing hangs somewhere else.
    /// </summary>
    /// <param name="share">0 at <paramref name="from"/>, 1 at <paramref name="to"/>.</param>
    public static Vector3 Between(Vector3 from, Vector3 to, float share)
    {
        if (share <= 0) return from;
        if (share >= 1) return to;
        var (a, b) = (from.Length(), to.Length());
        if (a < 1e-6f || b < 1e-6f) return Vector3.Lerp(from, to, share); // a place at the centre has no direction
        var (u, v) = (from / a, to / b);
        var axis = Vector3.Cross(u, v);
        var sin = axis.Length();
        var angle = MathF.Atan2(sin, Vector3.Dot(u, v));
        // Opposite (or equal) directions have no plane of their own: any perpendicular axis goes round.
        if (sin < 1e-5f) axis = Vector3.Cross(u, MathF.Abs(u.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
        return CelestialMotion.Turn(u, Vector3.Normalize(axis), angle * share) * (a + (b - a) * share);
    }
}
