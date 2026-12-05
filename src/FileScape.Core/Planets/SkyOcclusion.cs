using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// One opaque sphere that can hide sky bodies behind it (the occupied ground, the world above, a crown world at its drawn
/// radius, a belt moon of at least <see cref="SkyInteractionTuning.OccludingMoonMinRadius"/>), in the occupied world's frame.
/// </summary>
/// <param name="Centre">Its centre, metres.</param>
/// <param name="Radius">Its drawn radius, metres (a smooth ball: relief is ignored).</param>
/// <param name="Id">The folder it is (lets a body ignore its own sphere), or −1.</param>
public readonly record struct SkySphere(Vector3 Centre, float Radius, int Id = -1);

/// <summary>
/// Whether something opaque stands between the camera and a point in the sky (AD-107, LSKY-14): the one occlusion rule for
/// picking, labels and keyboard focus, so a hidden body is never selectable or named through the planet, the world above or
/// a crown world. Drawing needs no rule: the depth buffer hides what is behind (everything composed is nearer than the far
/// shell). It generalises <c>PlanetWorld.HiddenByWorlds</c> (the world you stand on and the one above only) to any list of
/// spheres, with <c>PlanetWorld.RayPlanet</c>'s semantics.
/// <para>
/// What a change must preserve: pure and allocation-free (it runs per candidate per frame); a sphere hides a point only if
/// the ray's first entry into it lies strictly between the eye and the point; a sphere that contains the eye hides nothing
/// (as <c>RayPlanet</c>: its entry is behind), and a sphere whose <see cref="SkySphere.Id"/> is the point's own is ignored.
/// </para>
/// </summary>
public static class SkyOcclusion
{
    /// <summary>
    /// Where a ray (origin <paramref name="origin"/>, unit direction <paramref name="direction"/>) first enters a sphere, as a
    /// distance along the ray; null if it misses or the entry is not ahead (behind the origin, or the origin is inside).
    /// </summary>
    public static float? Enter(Vector3 origin, Vector3 direction, Vector3 centre, float radius)
    {
        var o = origin - centre;
        var b = Vector3.Dot(o, direction);
        var c = o.LengthSquared() - radius * radius;
        var disc = b * b - c;
        if (disc < 0) return null;
        var t = -b - MathF.Sqrt(disc);
        return t > 0 ? t : null;
    }

    /// <summary>
    /// Whether any of <paramref name="spheres"/> (other than one whose id is <paramref name="ownId"/>) hides
    /// <paramref name="point"/> from <paramref name="eye"/>.
    /// </summary>
    public static bool Hidden(Vector3 eye, Vector3 point, ReadOnlySpan<SkySphere> spheres, int ownId = -1) => FirstOccluder(eye, point, spheres, ownId) >= 0;

    /// <summary>The index in <paramref name="spheres"/> of the nearest sphere that hides <paramref name="point"/> (its entry nearest the eye), or −1.</summary>
    public static int FirstOccluder(Vector3 eye, Vector3 point, ReadOnlySpan<SkySphere> spheres, int ownId = -1)
    {
        var to = point - eye;
        var distance = to.Length();
        if (!(distance > 0) || !float.IsFinite(distance)) return -1;
        var direction = to / distance;
        var (best, bestT) = (-1, distance);
        for (var i = 0; i < spheres.Length; i++)
        {
            var s = spheres[i];
            if (ownId >= 0 && s.Id == ownId) continue;
            if (Enter(eye, direction, s.Centre, s.Radius) is { } t && t < bestT) (best, bestT) = (i, t);
        }

        return best;
    }
}
