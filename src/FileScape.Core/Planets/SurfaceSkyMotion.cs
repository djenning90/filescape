using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// The living surface sky's motion model (AD-107; LSKY-1..4, LSKY-7..9): the geometry and rates that make the sky over the
/// world you stand on visibly alive while the ground, the character and the camera stay still. It owns
/// <list type="bullet">
/// <item>the <b>day</b>: the rate at which the backdrop (and the far layer's "beyond" halo) turns about the direction to the
/// world above (<see cref="DayRadiansPerSecond"/>; the turn itself is <see cref="SkyFrame"/>);</item>
/// <item>each crown world's <b>station-keeping ellipse</b> (<see cref="Drift"/>, its amplitude from the room around it in
/// <see cref="Crown"/>): a small loop over its pad that never stops, keyed per world so the crown is not one rigid piece;</item>
/// <item>each crown world's <b>tidal spin</b> about the line to its parent (<see cref="TidalAxis"/>, <see cref="SpinRadiansPerSecond"/>),
/// slowed for a world drawn large so its rim never sweeps past the eye;</item>
/// <item>the <b>belt</b>'s orbit about its own ring normal (<see cref="BeltNormal"/>, <see cref="BeltClears"/>).</item>
/// </list>
/// It exists in Core so the app's sky (PlanetWorld.CelestialSky), its probes and the tests use one construction. Per-world
/// decorative time (what freezes while a world is approached or occupied) is <see cref="DecorativeClocks"/>.
/// <para>
/// Frames and units: a crown centre is in its parent's planet frame (metres, +Y the arrival pole); <see cref="TidalAxis"/> is
/// in the child's local frame of PlanetWorld.ChildPlacement (x, arrival up, back), in which the parent's centre lies exactly
/// on it, so a spin about it leaves the world above where it is. Angles are radians in double precision, rates radians per
/// second of decorative (or surface) time; "px" is a viewport pixel at a 900 px tall window (docs/units.md).
/// </para>
/// <para>
/// What a change must preserve:
/// <list type="bullet">
/// <item>a drift never moves a world below its composed height (the composer keeps every world above the chase camera's
/// horizon with a margin, PlanetComposer), never more than <see cref="SurfaceMotionTuning.DriftAzimuth"/> off its pad's
/// bearing, and never into another crown world (the amplitude shares the clearance between them);</item>
/// <item>the drift's speed never falls below <see cref="SurfaceMotionTuning.DriftElevationShare"/> of its peak (no rest, no
/// reversal: LSKY-3), and periods and phases within one crown are spread by rank, not left to chance;</item>
/// <item>everything here is decoration on top of a world's rest place: a spin turns only about the world's own centre and
/// the tidal axis, so landing frames, pads, picking and names (which use centres) are unaffected;</item>
/// <item>pure and thread-safe; each part is off at zero (the CMOT-20 pattern).</item>
/// </list>
/// </para>
/// </summary>
public sealed class SurfaceSkyMotion
{
    /// <summary>Salts for the ranks within a crown, so drift and spin are not ordered alike (arbitrary odd numbers).</summary>
    private const uint DriftRankSalt = 0x27d4eb2f, SpinRankSalt = 0x165667b1, TiltSalt = 0xd3a2646c;

    /// <summary>The golden angle, radians: consecutive ranks get drift phases this far apart, so worlds whose periods are close never start in step.</summary>
    private const double GoldenAngleRadians = 2.399963229728653;

    /// <summary>The walking camera's scale at the middle of a 900 px tall window, pixels per radian (a 62° lens: 450 / tan 31°).</summary>
    public const double PixelsPerRadian = 900 / 2.0 / 0.6008606190275604;

    public SurfaceSkyMotion(SurfaceMotionTuning tuning)
    {
        tuning.Validate();
        Tuning = tuning;
    }

    /// <summary>The values behind the motion.</summary>
    public SurfaceMotionTuning Tuning { get; }

    /// <summary>The child's local tidal axis: the direction of its parent's centre in ChildPlacement's basis (x, arrival up, back), (0, cos 45°, sin 45°).</summary>
    public static readonly Vector3 TidalAxis = Vector3.Normalize(new Vector3(0, 1, 1));

    /// <summary>The day: how fast the sky layer turns about the pole, radians per second of surface time.</summary>
    public double DayRadiansPerSecond => Tuning.DayDegreesPerMinute * (Math.PI / 180) / 60;

    /// <summary>The belt's orbit about its ring normal, radians per second of surface time.</summary>
    public double BeltRadiansPerSecond => Tuning.BeltDegreesPerMinute * (Math.PI / 180) / 60;

    /// <summary>A world's spin axis in its local frame: the tidal axis, leaned by <see cref="SurfaceMotionTuning.SpinAxisTilt"/> about local x (the side by the world's hash).</summary>
    public Vector3 SpinAxis(int id)
    {
        var tilt = Tuning.SpinAxisTilt.ToRadians();
        if (tilt == 0) return TidalAxis;
        var side = CelestialMotion.Unit(id, TiltSalt) < 0.5 ? -1 : 1;
        return Vector3.Normalize(CelestialMotion.Turn(TidalAxis, Vector3.UnitX, side * tilt));
    }

    /// <summary>
    /// The spin rate of a world whose fastest visible point moves <paramref name="drawnRadiusPixels"/> per radian (px at 900 px
    /// tall, <see cref="DrawnRadiusPixels"/> with <see cref="OffAxisFactor"/>; 0 or less: not drawn, the nominal rate), radians
    /// per second: 2π / its period, but never so fast that its rim moves more than
    /// <see cref="SurfaceMotionTuning.SpinRimLimitPixelsPerSecond"/> on screen (LSKY-2).
    /// </summary>
    public double SpinRadiansPerSecond(double periodSeconds, double drawnRadiusPixels)
    {
        if (periodSeconds <= 0) return 0;
        var nominal = Math.Tau / periodSeconds;
        return drawnRadiusPixels > 0 ? Math.Min(nominal, Tuning.SpinRimLimitPixelsPerSecond / drawnRadiusPixels) : nominal;
    }

    /// <summary>The drift's angular rate along its loop for a period, radians of phase per second (0: no drift).</summary>
    public static double DriftRadiansPerSecond(double periodSeconds) => periodSeconds > 0 ? Math.Tau / periodSeconds : 0;

    /// <summary>
    /// A crown centre on its station-keeping loop: <paramref name="rest"/> (the composed centre in the parent's frame) moved
    /// on the sphere about the planet's centre by an ellipse in the tangent plane at its direction, east by
    /// a·cos φ and up (towards the arrival pole) by a·share·(1 + sin φ). So it never drops below its composed height, strays
    /// at most a off its bearing, and its speed along the loop is between share and 1 of a·φ̇: it never rests. Its distance
    /// from the planet's centre is kept.
    /// </summary>
    /// <param name="amplitudeRadians">a, the loop's reach to each side (from <see cref="Crown"/>).</param>
    /// <param name="phaseRadians">φ, the world's integrated drift phase (<see cref="DecorativeClocks"/>).</param>
    public Vector3 Drift(Vector3 rest, double amplitudeRadians, double phaseRadians) => Drift(rest, amplitudeRadians, Tuning.DriftElevationShare, phaseRadians);

    /// <inheritdoc cref="Drift(Vector3, double, double)"/>
    public static Vector3 Drift(Vector3 rest, double amplitudeRadians, double elevationShare, double phaseRadians)
    {
        if (amplitudeRadians == 0) return rest;
        var length = rest.Length();
        if (length < 1e-6f) return rest;
        var u = rest / length;
        var (east, north) = Tangents(u);
        var (sin, cos) = Math.SinCos(phaseRadians);
        var de = amplitudeRadians * cos;
        var dn = amplitudeRadians * elevationShare * (1 + sin);
        var angle = Math.Sqrt(de * de + dn * dn);
        if (angle < 1e-12) return rest;
        var along = Vector3.Normalize(east * (float)de + north * (float)dn);
        // The great circle from u towards that tangent direction, by that angle.
        var axis = Vector3.Normalize(Vector3.Cross(u, along));
        return CelestialMotion.Turn(rest, axis, angle);
    }

    /// <summary>The largest distance a loop of amplitude 1 takes a world from its rest direction, as a multiple of a: √(1 + 4·share²) bounds it.</summary>
    public double DriftReachFactor => Math.Sqrt(1 + 4 * Tuning.DriftElevationShare * Tuning.DriftElevationShare);

    /// <summary>
    /// What moves a composition's crown and belt (<see cref="CrownMotion"/>): for each crown world its drift amplitude from the
    /// room around it, its drift period and starting phase and its spin period (both spread by rank within this crown, so
    /// no two worlds keep step), the belt's ring normal, and whether the belt can turn without meeting a drifting crown world.
    /// <paramref name="extraSpheres"/> (centre, radius in this composition's frame) are other things the belt must clear,
    /// such as the world above as drawn.
    /// </summary>
    public CrownMotion Crown(PlanetComposition comp, IEnumerable<(Vector3 Centre, float Radius)>? extraSpheres = null)
    {
        var crown = comp.SkyBodies.Where(k => !k.InBelt && !k.IsParent).ToList();
        var worlds = new Dictionary<int, CrownWorld>(crown.Count);
        var maxDrift = Tuning.DriftAzimuth.ToRadians();
        var share = Tuning.DriftClearanceShare;
        var margin = Tuning.DriftClearanceMargin.Value;
        var reach = DriftReachFactor;
        var driftRank = Ranks(crown, DriftRankSalt);
        var spinRank = Ranks(crown, SpinRankSalt);
        var n = crown.Count;
        for (var i = 0; i < n; i++)
        {
            var k = crown[i];
            var gap = double.PositiveInfinity;
            for (var j = 0; j < n; j++)
            {
                if (j != i) gap = Math.Min(gap, Vector3.Distance(k.Position, crown[j].Position) - k.Radius - crown[j].Radius);
            }

            var offset = k.Position.Length();
            double amplitude = maxDrift;
            if (double.IsFinite(gap) && offset > 1e-3f) amplitude = Math.Min(amplitude, Math.Max(0, share * (gap - margin)) / (offset * reach));
            var spread = (driftRank[i] + 0.5) / n;
            var driftPeriod = Lerp(Tuning.FastestDrift.TotalSeconds, Tuning.SlowestDrift.TotalSeconds, spread);
            var spinPeriod = Lerp(Tuning.FastestSpin.TotalSeconds, Tuning.SlowestSpin.TotalSeconds, (spinRank[i] + 0.5) / n);
            var phase = Math.IEEERemainder(spinRank[i] * GoldenAngleRadians, Math.Tau); // by the spin's rank: worlds with close spin periods start far apart
            if (phase < 0) phase += Math.Tau;
            // The spin starts at its own rank's angle too (the drift's rank, so not in step with the phase): seen at the first
            // frames, a crown whose worlds all start at their rest turn shows every landmark pointing the same way.
            var spin0 = Math.IEEERemainder(driftRank[i] * GoldenAngleRadians, Math.Tau);
            if (spin0 < 0) spin0 += Math.Tau;
            worlds[k.TargetId] = new CrownWorld(maxDrift == 0 || Tuning.SlowestDrift == TimeSpan.Zero ? 0 : amplitude, driftPeriod, phase, spinPeriod, spin0);
        }

        var moons = comp.SkyBodies.Where(k => k.InBelt).ToList();
        var normal = BeltNormal(moons.Select(m => m.Position));
        var spheres = crown.Select(k => (k.Position, k.Radius + (float)(k.Position.Length() * worlds[k.TargetId].DriftRadians * reach))).ToList();
        if (extraSpheres != null) spheres.AddRange(extraSpheres);
        var turns = moons.Count > 0 && Tuning.BeltDegreesPerMinute > 0 && BeltClears(moons.Select(m => (m.Position, m.Radius)), normal, spheres, Tuning.BeltClearanceMargin.Value);
        return new CrownMotion(worlds, normal, turns);
    }

    /// <summary>
    /// The normal of the ring a belt's moons lie on (the composer puts them on a tilted ring through the planet's centre),
    /// on the side of the arrival pole; +Y when there are too few moons to tell.
    /// </summary>
    public static Vector3 BeltNormal(IEnumerable<Vector3> moons)
    {
        var list = moons.ToList();
        var sum = Vector3.Zero;
        for (var i = 0; i < list.Count; i++)
        {
            for (var j = i + 1; j < list.Count; j++)
            {
                var c = Vector3.Cross(list[i], list[j]);
                if (c.LengthSquared() < 1e-6f) continue; // opposite or equal places say nothing of the plane
                sum += c.Y >= 0 ? c : -c;
            }
        }

        return sum.LengthSquared() > 1e-9f ? Vector3.Normalize(sum) : Vector3.UnitY;
    }

    /// <summary>
    /// Whether every moon, carried all the way round <paramref name="normal"/>, stays at least <paramref name="margin"/> clear
    /// of every sphere (a crown world grown by its drift's reach, the world above): the circle each moon sweeps against each
    /// sphere's centre. A belt that cannot clear holds still (rate 0) rather than pass through a world.
    /// </summary>
    public static bool BeltClears(IEnumerable<(Vector3 Position, float Radius)> moons, Vector3 normal, IReadOnlyList<(Vector3 Centre, float Radius)> spheres, float margin)
    {
        var n = Vector3.Normalize(normal);
        foreach (var (p, r) in moons)
        {
            var height = Vector3.Dot(n, p);
            var rho = (p - n * height).Length();
            foreach (var (c, cr) in spheres)
            {
                var ch = Vector3.Dot(n, c);
                var cperp = (c - n * ch).Length();
                var distance = Math.Sqrt((ch - height) * (ch - height) + (cperp - rho) * (cperp - rho));
                if (distance < r + cr + margin) return false;
            }
        }

        return true;
    }

    /// <summary>
    /// How far a spinning ball's fastest visible point moves on screen per radian of spin, in pixels at 900 px tall: its
    /// nearest surface point, at <c>distance − radius</c> from the eye, carries <c>radius</c> per radian, so radius /
    /// (distance − radius) radians. Larger than its drawn angular radius when it is close (by 1/(1 − r/d)), which is why the
    /// rim cap uses this and not the drawn size (measured in the app: a world 0.3 of its distance away moved 1.3× faster
    /// at its near side than ω times its drawn radius). 0 when the eye is inside it.
    /// </summary>
    public static double DrawnRadiusPixels(double radius, double distance) => distance > radius && radius > 0 ? radius / (distance - radius) * PixelsPerRadian : 0;

    /// <summary>
    /// How much faster than at the view's centre a motion appears <paramref name="radiansFromViewAxis"/> off the camera's axis:
    /// 1 / cos² (a rectilinear projection stretches by that much along the radius; at the edges of a 1600 × 900 view, 48° off,
    /// about 2.2×). Measured first without it: a world near the edge spun 1.3× faster on screen than the cap (ladder B).
    /// Off-axis angles beyond <see cref="MaxOffAxisRadians"/> are taken at that angle (out of view anyway).
    /// </summary>
    public static double OffAxisFactor(double radiansFromViewAxis)
    {
        var c = Math.Cos(Math.Min(Math.Abs(radiansFromViewAxis), MaxOffAxisRadians));
        return 1 / (c * c);
    }

    /// <summary>The off-axis angle <see cref="OffAxisFactor"/> stops growing at, radians (70°: beyond any corner of the walking view).</summary>
    public const double MaxOffAxisRadians = 70 * Math.PI / 180;

    /// <summary>East and north (towards +Y) unit tangents at a direction; at the pole any pair (the same for the same input).</summary>
    private static (Vector3 East, Vector3 North) Tangents(Vector3 u)
    {
        var east = Vector3.Cross(Vector3.UnitY, u);
        if (east.LengthSquared() < 1e-8f) east = Vector3.Cross(Vector3.UnitX, u);
        east = Vector3.Normalize(east);
        return (east, Vector3.Normalize(Vector3.Cross(u, east)));
    }

    /// <summary>Each body's rank (0..n−1) in the order of its id's hash with <paramref name="salt"/>; ties by id.</summary>
    private static int[] Ranks(List<SkyBody> bodies, uint salt)
    {
        var order = Enumerable.Range(0, bodies.Count).OrderBy(i => CelestialMotion.Unit(bodies[i].TargetId, salt)).ThenBy(i => bodies[i].TargetId).ToList();
        var ranks = new int[bodies.Count];
        for (var r = 0; r < order.Count; r++) ranks[order[r]] = r;
        return ranks;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

/// <summary>
/// How one crown world moves (<see cref="SurfaceSkyMotion.Crown"/>): its drift loop's reach (radians, 0: none), the loop's
/// period and starting phase (seconds, radians), its spin period (seconds, 0: none) and the spin's starting angle (radians).
/// Immutable; recomputed when the parent's composition changes (the starting values are used only when a world is first
/// tracked, so a recompose never jumps a phase).
/// </summary>
public readonly record struct CrownWorld(double DriftRadians, double DriftPeriodSeconds, double DriftPhaseRadians, double SpinPeriodSeconds, double SpinPhaseRadians = 0);

/// <summary>
/// What moves a composition's crown and belt (<see cref="SurfaceSkyMotion.Crown"/>): each crown world by folder id, the
/// belt's ring normal (in the composition's frame) and whether the belt turns (<see cref="SurfaceSkyMotion.BeltClears"/>).
/// </summary>
public sealed record CrownMotion(IReadOnlyDictionary<int, CrownWorld> Worlds, Vector3 BeltNormal, bool BeltTurns)
{
    /// <summary>A crown world's motion, or a still one for an id the crown does not hang.</summary>
    public CrownWorld Of(int id) => Worlds.TryGetValue(id, out var w) ? w : default;
}
