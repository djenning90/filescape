using System.Numerics;
using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// Where the worlds have turned to at a moment (CMOT-1, AD-106): the one function from a folder and a celestial time
/// (<see cref="CelestialClock.Seconds"/>) to an angle. The surface's sky and the overview both ask it, which is what makes
/// them show the same systems at the same time. It keeps no state: the same folder and time always give the same angle,
/// so opening the overview, changing folder or a rescan can never reset a phase.
/// <para>
/// The unit of motion is a <b>system</b>: a folder and the ring of its child folders. Each system has one period (hashed
/// from its folder id), and its whole ring turns by one angle about the ring's own axis (<see cref="UniverseBody.OrbitNormal"/>
/// in the overview, the arrival pole +Y in a surface's sky). Positive is the right-handed turn about that axis. At time
/// zero every angle is zero, so every world stands where the layout put it.
/// </para>
/// <para>
/// What a change must preserve:
/// <list type="bullet">
/// <item>one angle per ring. Worlds of one ring with different speeds would meet, and the layout only guarantees room
/// between systems that keep their order and spacing round the ring (<see cref="UniverseLayout"/>); the overview's level of
/// detail also counts on the distances between siblings never changing;</item>
/// <item>a child's own system is carried along by its parent's turn but not turned by it: its axis and arrangement stay
/// as laid out. That is why angular speeds do not add up with depth;</item>
/// <item>the spin (<see cref="SpinRadians"/>) is decoration and never enters a position. Nothing you can stand on spins;</item>
/// <item>the hash is not <see cref="UniverseLayout"/>'s, which already sets each ring's tilt and starting angle: using it
/// again would make equally tilted rings turn equally fast.</item>
/// </list>
/// Folder ids are stable while a tree is open but not between runs, so a folder's period is not either (the layout's
/// tilts have the same property). Pure and thread-safe. Angles are radians in double precision, because they go straight
/// into trigonometry; times are seconds, and may be negative.
/// </para>
/// </summary>
public sealed class CelestialMotion
{
    /// <summary>Different salts, so a folder's spin is not tied to its orbit. Arbitrary odd numbers.</summary>
    private const uint OrbitSalt = 0x9e3779b1, SpinSalt = 0x5bd1e995;

    private readonly double _skySwingRadians, _crowdedSkySwingRadians;

    public CelestialMotion(CelestialTuning tuning)
    {
        tuning.Validate();
        Tuning = tuning;
        _skySwingRadians = tuning.SkySwing.Value * (Math.PI / 180);
        _crowdedSkySwingRadians = tuning.CrowdedSkySwing.Value * (Math.PI / 180);
    }

    /// <summary>The values behind the angles.</summary>
    public CelestialTuning Tuning { get; }

    /// <summary>How long the ring of <paramref name="folderId"/>'s child worlds takes to turn once.</summary>
    public TimeSpan OrbitPeriod(int folderId) => Durations.FromSeconds(OrbitSeconds(folderId));

    /// <summary>How far the ring of <paramref name="folderId"/>'s child worlds has turned since time zero, [0, 2π).</summary>
    public double OrbitRadians(int folderId, double tSeconds) => Math.Tau * Fraction(tSeconds / OrbitSeconds(folderId));

    /// <summary>How far the worlds in the sky of a surface with this many child pads swing to each side.</summary>
    public Degrees SkySwingOf(int childPads) => childPads > Tuning.CrowdedPads ? Tuning.CrowdedSkySwing : Tuning.SkySwing;

    /// <summary>
    /// How far the worlds in <paramref name="folderId"/>'s sky stand from their usual places now, about the arrival pole:
    /// a bounded rendering of the same phase as <see cref="OrbitRadians"/>, A·sin(n·orbit angle). Zero at time zero.
    /// </summary>
    public double SkySwingRadians(int folderId, int childPads, double tSeconds) =>
        (childPads > Tuning.CrowdedPads ? _crowdedSkySwingRadians : _skySwingRadians) * Math.Sin(Tuning.SkySwingsPerOrbit * OrbitRadians(folderId, tSeconds));

    /// <summary>How far <paramref name="folderId"/>'s belt of small moons has turned about its own axis since time zero, [0, 2π).</summary>
    public double BeltRadians(int folderId, double tSeconds) =>
        Math.Tau * Fraction(tSeconds / OrbitSeconds(folderId) * Tuning.BeltTurnsPerOrbit); // from the unwrapped time: a part turn per orbit does not close when the orbit does

    /// <summary>How far <paramref name="folderId"/>'s miniature globe has turned on its own axis, [0, 2π). Decoration: never use it for a position.</summary>
    public double SpinRadians(int folderId, double tSeconds) =>
        Tuning.SlowestSpin == TimeSpan.Zero ? 0 : Math.Tau * Fraction(tSeconds / PeriodSeconds(folderId, SpinSalt, Tuning.FastestSpin, Tuning.SlowestSpin));

    /// <summary><paramref name="v"/> turned by <paramref name="radians"/> about <paramref name="unitAxis"/> (right-handed); the axis must have length 1.</summary>
    public static Vector3 Turn(Vector3 v, Vector3 unitAxis, double radians)
    {
        var (sin, cos) = Math.SinCos(radians);
        return Turn(v, unitAxis, sin, cos);
    }

    /// <summary>The same with the angle's sine and cosine given, for turning a whole ring by one angle.</summary>
    public static Vector3 Turn(Vector3 v, Vector3 unitAxis, double sin, double cos)
    {
        // Rodrigues: v·cos + (k × v)·sin + k·(k·v)(1 − cos), in double so a large ring keeps its radius.
        double kx = unitAxis.X, ky = unitAxis.Y, kz = unitAxis.Z, x = v.X, y = v.Y, z = v.Z;
        var along = (kx * x + ky * y + kz * z) * (1 - cos);
        return new Vector3(
            (float)(x * cos + (ky * z - kz * y) * sin + kx * along),
            (float)(y * cos + (kz * x - kx * z) * sin + ky * along),
            (float)(z * cos + (kx * y - ky * x) * sin + kz * along));
    }

    private double OrbitSeconds(int folderId) => PeriodSeconds(folderId, OrbitSalt, Tuning.FastestOrbit, Tuning.SlowestOrbit);

    /// <summary>A period between the two limits, spread evenly by the folder's hash.</summary>
    private static double PeriodSeconds(int folderId, uint salt, TimeSpan fastest, TimeSpan slowest) =>
        fastest.TotalSeconds + (slowest - fastest).TotalSeconds * (Mix(unchecked((uint)folderId + salt)) / (double)uint.MaxValue);

    /// <summary>The part of a turn count after the whole turns, [0, 1), also for negative counts.</summary>
    private static double Fraction(double turns)
    {
        var f = turns - Math.Floor(turns);
        return f < 1 ? f : 0; // a tiny negative count rounds up to exactly 1
    }

    /// <summary>Spreads neighbouring ids over all 32 bits (an xor-shift and multiply finaliser).</summary>
    private static uint Mix(uint h)
    {
        unchecked
        {
            h ^= h >> 16;
            h *= 0x7feb352d;
            h ^= h >> 15;
            h *= 0x846ca68b;
            return h ^ (h >> 16);
        }
    }
}
