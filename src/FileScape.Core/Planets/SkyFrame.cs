using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// The surface sky's orientation O (AD-107, LSKY-10): a carried rotation that maps backdrop directions and the far layer's
/// "beyond" directions into the occupied planet's frame. Each surface frame it turns about the pole (the direction to the
/// world above) by the day rate times the surface time step; at a landing it is re-expressed in the new world's frame by the
/// same rotation that re-expresses the camera, so the sky shows no jump at touchdown. That turning sky is the apparent
/// rotation of the world you stand on: the ground itself never turns.
/// <para>
/// Representation: a base rotation and a turn angle (double, radians) about the current pole, O = Rot(pole, turn) · base. A
/// long stay therefore turns by exactly rate × time (no float drift from per-frame products); a change of pole or a
/// re-expression folds the turn into the base first, so nothing jumps. Rotations follow System.Numerics: right-handed, a
/// positive angle turns counter-clockwise seen from the tip of the axis; <c>q1 * q2</c> applies q2 first.
/// </para>
/// <para>
/// What a change must preserve: <see cref="Orientation"/> is continuous through <see cref="Advance"/> (at any pole),
/// <see cref="Reexpress"/> and pole changes; it is always a unit quaternion; only <see cref="Reset"/> may jump, and the app
/// calls it only where nothing of the sky is visible (the session's start, a warp's white-out). One owner (PlanetWorld), the
/// main thread; the far layer reads <see cref="Orientation"/> read-only.
/// </para>
/// </summary>
public sealed class SkyFrame
{
    /// <summary>A pole closer than this (as 1 − cosine) to the current one is the same pole: no fold, so a still pole costs nothing.</summary>
    private const float SamePoleOneMinusCosine = 1e-7f;

    private Quaternion _base;
    private Vector3 _pole;
    private double _turnRadians;

    /// <summary>A sky at <paramref name="orientation"/>, turning about <paramref name="pole"/> (both in the occupied planet's frame).</summary>
    public SkyFrame(Quaternion orientation, Vector3 pole) => Reset(orientation, pole);

    /// <summary>The identity sky turning about +Y.</summary>
    public SkyFrame() : this(Quaternion.Identity, Vector3.UnitY)
    {
    }

    /// <summary>O: sky directions → the occupied planet's frame (unit quaternion).</summary>
    public Quaternion Orientation => Quaternion.Normalize(Quaternion.CreateFromAxisAngle(_pole, (float)Math.IEEERemainder(_turnRadians, 2 * Math.PI)) * _base);

    /// <summary>The axis the sky turns about now, a unit vector in the occupied planet's frame (from its centre towards the world above).</summary>
    public Vector3 Pole => _pole;

    /// <summary>The whole angle turned by <see cref="Advance"/> since the last <see cref="Reset"/>, radians (probes: "5 minutes turned exactly 5 × rate").</summary>
    public double TurnedRadians { get; private set; }

    /// <summary>
    /// One surface frame: turns the sky by <paramref name="radiansPerSecond"/> × <paramref name="deltaSurfaceSeconds"/> about
    /// <paramref name="pole"/> (in the occupied planet's frame; need not be normalised). A pole that changed (the world above
    /// re-seated, a stand-in replaced) changes only the axis from now on: the orientation carries on from where it was.
    /// A zero or non-finite pole keeps the current one; a non-finite step is ignored.
    /// </summary>
    public void Advance(Vector3 pole, double radiansPerSecond, double deltaSurfaceSeconds)
    {
        SetPole(pole);
        var step = radiansPerSecond * deltaSurfaceSeconds;
        if (!double.IsFinite(step) || step == 0) return;
        _turnRadians += step;
        TurnedRadians += step;
    }

    /// <summary>
    /// A landing (PlanetWorld.Land): the old planet's frame becomes the new one by <paramref name="rotation"/> (the rotation
    /// part of the inverse of the target's node transform, the same that re-expresses the camera). O ← rotation · O, and the
    /// pole is carried with it until the new world's pole is given, so on screen nothing changes.
    /// </summary>
    public void Reexpress(Quaternion rotation)
    {
        var q = Quaternion.Normalize(rotation);
        if (!float.IsFinite(q.X + q.Y + q.Z + q.W)) return;
        Fold();
        _base = Quaternion.Normalize(q * _base);
        _pole = Vector3.Normalize(Vector3.Transform(_pole, q));
    }

    /// <summary>A fresh sky (session start, a warp's white-out): the only call that may jump.</summary>
    public void Reset(Quaternion orientation, Vector3 pole)
    {
        _base = Quaternion.Normalize(orientation);
        _pole = Usable(pole) ? Vector3.Normalize(pole) : Vector3.UnitY;
        _turnRadians = 0;
        TurnedRadians = 0;
    }

    /// <summary>A sky direction (unit) in the occupied planet's frame.</summary>
    public Vector3 ToPlanet(Vector3 skyDirection) => Vector3.Transform(skyDirection, Orientation);

    private void SetPole(Vector3 pole)
    {
        if (!Usable(pole)) return;
        var p = Vector3.Normalize(pole);
        if (1 - Vector3.Dot(p, _pole) <= SamePoleOneMinusCosine) return;
        Fold();
        _pole = p;
    }

    /// <summary>Takes the turn so far into the base (O unchanged), so the axis or the frame can change without a jump.</summary>
    private void Fold()
    {
        _base = Orientation;
        _turnRadians = 0;
    }

    private static bool Usable(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z) && v.LengthSquared() > 1e-12f;
}
