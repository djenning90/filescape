using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// How the surface's sky moves (LSKY-1..4, LSKY-7..10; AD-107): the day turn of the backdrop and the far "beyond" layer about
/// the world above, the crown's station-keeping drift and tidal spin, the belt's orbit, each crown world's decorative time,
/// and the far layer's own orbits and spin. It exists so the living sky is tuned in one documented place, apart from the
/// accepted overview (<see cref="CelestialTuning"/>'s orbit and spin values), which this record never touches.
/// <para>
/// Slice F (foundation) created this record with the design's first defaults; slice M (motion) owns it and its consumers
/// (SurfaceSkyMotion, DecorativeClocks, PlanetWorld.CelestialSky); integration set the day and drift values chosen by the
/// ladders. The values are provisional until David has watched the normal-speed clips (decision D1). Rates are in the units their names say; "px" is a viewport pixel of a 1600×900
/// window at the 62° field of view (749 px per radian, 13.07 px per degree at the view's centre: docs/units.md).
/// </para>
/// <para>
/// What a change must preserve: every motion part switches off alone at 0 (the CMOT-20 pattern) and <see cref="Validate"/>
/// accepts that; none of these values may move the ground you stand on, the character or the camera (LSKY-8).
/// </para>
/// </summary>
public sealed record SurfaceMotionTuning
{
    /// <summary>
    /// The day: how fast the backdrop and the far "beyond" layer turn about the direction to the world above, degrees per
    /// minute of surface time (12: one turn in 30 minutes; 2.61 px/s at 90° from the pole by arithmetic, a measured mean of
    /// 1.45 px/s over the backdrop in view from the arrival, 0.3-0.95 px/s at the forward horizon, which lies near the
    /// anti-pole). The trial ladder was 4, 6, 8, 12, 16 (ladder A, 2026-12-04): 8 measured 0.97 px/s mean, below the 1 px/s
    /// aim; 16 reached the 3.5 px/s cap 90° from the pole. Chosen by measurement and stills, not by watching the motion (D1).
    /// Zero holds the sky layer still.
    /// </summary>
    public float DayDegreesPerMinute { get; init; } = 12f;

    /// <summary>
    /// How far a crown world's station-keeping ellipse reaches in azimuth to each side of its rest bearing (today's swing is
    /// 5°). Bounded because a world must stay over the pad that launches to it (LSKY-4). Ladder 0, 1.5, 2.5, 3.5. Zero: no drift.
    /// </summary>
    public Degrees DriftAzimuth { get; init; } = Degrees.Of(2.5f);

    /// <summary>
    /// The loop's vertical reach as a share of <see cref="DriftAzimuth"/> (0.5: a/2), so a world never rests at a reversal:
    /// its speed along the loop never falls below this share of its peak. The loop only rises from the composed height
    /// (SurfaceSkyMotion.Drift: up by a·share·(1 + sin φ)), because the composer keeps each world just above the chase
    /// camera's horizon with a 3° margin that a drift downwards would eat into (LSKY-4).
    /// </summary>
    public float DriftElevationShare { get; init; } = 0.5f;

    /// <summary>
    /// The shortest drift period, spread per child by rank between this and <see cref="SlowestDrift"/> so the crown is not one
    /// rigid piece. 3-5 minutes (integration, 2026-12-04; the first default was 4-7): the crown keeps station under a sky that
    /// turns at 1.5-2 px/s, and at 4-7 minutes its centres moved only 0.3-1.3 px/s while the spin was already at its rim cap,
    /// so the drift is the one way left to give the near worlds more life of their own within LSKY-2's 2 px/s (lead's
    /// amendment b). About 1.4 times faster: peaks near 1.8 px/s by that measurement.
    /// </summary>
    public TimeSpan FastestDrift { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>The longest drift period (ladder 3-5, 4-7, 6-10 minutes; see <see cref="FastestDrift"/>).</summary>
    public TimeSpan SlowestDrift { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>A crown world's drift may use at most this share of its clearance to the nearest crown sphere (a_k = min(a, share × (gap − margin) / |offset|)).</summary>
    public float DriftClearanceShare { get; init; } = 0.4f;

    /// <summary>The clearance kept free of any drift between two crown spheres, metres.</summary>
    public Meters DriftClearanceMargin { get; init; } = Meters.Of(0.5f);

    /// <summary>
    /// The shortest time a crown world takes to spin once about its tidal axis (the line to its parent), hashed per child id
    /// between this and <see cref="SlowestSpin"/>. Ladder 2-4, 3-6, 6-12 minutes. Both zero: no spin.
    /// </summary>
    public TimeSpan FastestSpin { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>The longest crown spin period.</summary>
    public TimeSpan SlowestSpin { get; init; } = TimeSpan.FromMinutes(6);

    /// <summary>
    /// The fastest a spinning world's rim may move on screen, pixels per second: a large world close overhead spins slower
    /// (ω = min(nominal, limit / drawn radius in px)), so it never sweeps past the eye (LSKY-2).
    /// </summary>
    public float SpinRimLimitPixelsPerSecond { get; init; } = 4f;

    /// <summary>
    /// How far a crown world's spin axis leans away from its tidal axis. Zero keeps the world above exactly still from below;
    /// a tilt moves it by up to twice the tilt after a landing, so it is limited to 10° (a last resort if spin reads poorly).
    /// </summary>
    public Degrees SpinAxisTilt { get; init; } = Degrees.Zero;

    /// <summary>The belt of small moons: degrees per minute of surface time about its own ring normal (ladder 1, 1.5, 2.5). Zero holds it.</summary>
    public float BeltDegreesPerMinute { get; init; } = 1.5f;

    /// <summary>The clearance a turning belt must keep from every crown sphere and its drift, metres; a belt that cannot keep it holds still.</summary>
    public Meters BeltClearanceMargin { get; init; } = Meters.Of(0.5f);

    /// <summary>How long a world's decorative time takes to ease between running and frozen (approached, occupied, left again).</summary>
    public TimeSpan DecorativeEase { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// From the start of a departure towards a world, its decorative time must have stopped within this long: before the
    /// shortest run-hop (≤ 0.8 s) plus wind-up (0.4 s) releases the flight, so the target holds still while it is approached.
    /// </summary>
    public TimeSpan ApproachSettle { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The far layer's internal orbits as a multiple of the overview's own angular rates, driven by surface time (0 off, 1, 2).</summary>
    public float FarOrbitFactor { get; init; } = 1f;

    /// <summary>The shortest spin period of a far globe, hashed per id (visible only on globes larger than about 15 px). Both zero: no far spin.</summary>
    public TimeSpan FarFastestSpin { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>The longest far-globe spin period.</summary>
    public TimeSpan FarSlowestSpin { get; init; } = TimeSpan.FromMinutes(6);

    /// <summary>The largest <see cref="SpinAxisTilt"/> allowed, degrees (see there).</summary>
    public const float MaxSpinAxisTiltDegrees = 10f;

    /// <summary>Throws when a value would make a world jump, run backwards or leave its pad (called through <see cref="CelestialTuning.Validate"/>).</summary>
    public void Validate()
    {
        static void Require(bool ok, string what)
        {
            if (!ok) throw new ArgumentOutOfRangeException(nameof(SurfaceMotionTuning), what);
        }

        static bool Periods(TimeSpan fastest, TimeSpan slowest) =>
            (fastest == TimeSpan.Zero && slowest == TimeSpan.Zero) || (fastest > TimeSpan.Zero && slowest >= fastest);

        Require(float.IsFinite(DayDegreesPerMinute) && DayDegreesPerMinute >= 0, "the day rate must be finite and not negative");
        Require(DriftAzimuth.IsFinite && DriftAzimuth.Value >= 0, "the drift must be finite and not negative");
        Require(DriftElevationShare is >= 0 and <= 1, "the drift's elevation share must be between 0 and 1");
        Require(Periods(FastestDrift, SlowestDrift), "the drift periods must be positive, the slowest not shorter than the fastest, or both zero");
        Require(DriftClearanceShare is >= 0 and <= 1 && DriftClearanceMargin.IsFinite && DriftClearanceMargin.Value >= 0, "the drift's clearance share must be between 0 and 1 and its margin not negative");
        Require(Periods(FastestSpin, SlowestSpin), "the spin periods must be positive, the slowest not shorter than the fastest, or both zero");
        Require(float.IsFinite(SpinRimLimitPixelsPerSecond) && SpinRimLimitPixelsPerSecond > 0, "the spin's rim limit must be positive");
        Require(SpinAxisTilt.IsFinite && SpinAxisTilt.Value >= 0 && SpinAxisTilt.Value <= MaxSpinAxisTiltDegrees, "the spin axis tilt must be between 0 and 10 degrees");
        Require(float.IsFinite(BeltDegreesPerMinute) && BeltDegreesPerMinute >= 0 && BeltClearanceMargin.IsFinite && BeltClearanceMargin.Value >= 0, "the belt rate and its margin must be finite and not negative");
        Require(DecorativeEase >= TimeSpan.Zero && ApproachSettle > TimeSpan.Zero, "the decorative ease must not be negative and the approach settle must be positive");
        Require(float.IsFinite(FarOrbitFactor) && FarOrbitFactor >= 0, "the far orbit factor must be finite and not negative");
        Require(Periods(FarFastestSpin, FarSlowestSpin), "the far spin periods must be positive, the slowest not shorter than the fastest, or both zero");
    }
}
