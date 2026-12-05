using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// Where a world in a surface's sky hangs once it has moved (AD-107, superseding AD-106's swing; LSKY-4, LSKY-7, LSKY-9): the
/// geometry between <see cref="SurfaceSkyMotion"/>'s model and a transform in the planet's own frame (metres, +Y the arrival
/// pole). It exists in Core so the app's sky (PlanetWorld.CelestialSky), its picking, its telescope and the tests use one
/// construction.
/// <para>
/// A crown world's <b>seat</b> is <c>Seat = Translate(drifted centre) · RestBasis · Spin(axis, θ)</c>: its composed rest place
/// (PlanetWorld.ChildPlacement, whose basis comes from the composed position only) with its centre moved along its drift loop
/// and its body turned about its own tidal axis. The world above, seen from the child, is that seat's inverse. A belt moon is
/// its composed centre turned about the belt's ring normal.
/// </para>
/// <para>
/// What a change must preserve: the basis is the rest basis times a pure rotation about the world's own centre, so the
/// inverse is exact and a landing (which multiplies by it) shows no jump at any drift and spin; the spin's axis is the local
/// direction of the parent's centre, so it does not move the world above; nothing here may touch the world you stand on
/// (it stays the identity). Pure; angles are radians, rotations right-handed (System.Numerics: a row vector times the matrix).
/// </para>
/// </summary>
public static class CelestialSky
{
    /// <summary>
    /// A seat as a System.Numerics matrix (row vectors: the spin applies first, in the child's frame, then the rest basis
    /// with its scale, then the drifted centre). For tests and Core callers; the app builds the same with Godot types.
    /// </summary>
    /// <param name="restBasis">The rest place's basis with its scale (translation ignored).</param>
    public static Matrix4x4 Seat(Matrix4x4 restBasis, Vector3 driftedCentre, Vector3 localAxis, double spinRadians)
    {
        var basis = restBasis;
        basis.Translation = Vector3.Zero;
        var m = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(localAxis), (float)spinRadians) * basis;
        m.Translation = driftedCentre;
        return m;
    }

    /// <summary>A belt moon's centre: its composed centre turned about the belt's ring normal (unit) by the belt's angle.</summary>
    public static Vector3 BeltCentre(Vector3 rest, Vector3 unitNormal, double radians) => radians == 0 ? rest : CelestialMotion.Turn(rest, unitNormal, radians);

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
