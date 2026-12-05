using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// Every value that decides how the worlds move (CMOT-5, AD-106): how long an overview orbit takes, how fast the overview's
/// miniature globes turn, how the motion starts and stops, and (in <see cref="Surface"/>, AD-107) everything the surface's
/// sky does. It exists so the look can be tuned, or one part of it switched off, in one place.
/// <para>
/// The purpose of the numbers: nothing should be seen to move when you glance at it (seconds), and the sky should have
/// visibly changed when you look again (minutes). <see cref="CelestialMotion"/> turns these values into angles and
/// <see cref="CelestialClock"/> into time; nothing else may set a period, an amplitude or a rate. The surface sky's own
/// values (<see cref="SurfaceSkyTuning"/>) are livelier on purpose (LSKY-1: visible within a second or two); the overview's
/// orbit values here were accepted by David as they are (2026-12-04) and must not change.
/// </para>
/// <para>
/// To remove one part alone: a zero <see cref="FastestSpin"/> with a zero <see cref="SlowestSpin"/> holds the globes; each
/// surface part has its own zero (<see cref="SurfaceMotionTuning"/>). The orbits themselves are what the Off setting stops.
/// The surface's old swing (AD-106: SkySwing, CrowdedSkySwing, SkySwingsPerOrbit, CrowdedPads) was removed by AD-107.
/// </para>
/// </summary>
public sealed record CelestialTuning
{
    /// <summary>
    /// The shortest time a system's ring of child worlds takes to turn once (6° a minute). With <see cref="SlowestOrbit"/>
    /// it spreads the systems' periods, so neighbouring rings never sweep in step. Shorter reads as machinery turning.
    /// </summary>
    public TimeSpan FastestOrbit { get; init; } = TimeSpan.FromMinutes(60);

    /// <summary>The longest time a system's ring takes to turn once (4° a minute). Longer and five minutes change nothing you would notice.</summary>
    public TimeSpan SlowestOrbit { get; init; } = TimeSpan.FromMinutes(90);

    /// <summary>The shortest time one of the overview's miniature globes takes to turn on its own axis (12° a minute). Decoration only.</summary>
    public TimeSpan FastestSpin { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>The longest time one of the overview's miniature globes takes to turn on its own axis (6° a minute).</summary>
    public TimeSpan SlowestSpin { get; init; } = TimeSpan.FromMinutes(60);

    /// <summary>How long the motion takes to slow to a stop or to get going again (the setting, the window losing or regaining focus): it never cuts.</summary>
    public TimeSpan RateEase { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>The most celestial time one frame may add. A longer frame (a stall, a minimised window) is not caught up, so no world jumps after it.</summary>
    public TimeSpan LongestStep { get; init; } = TimeSpan.FromSeconds(0.1);

    /// <summary>
    /// The living surface sky's own tuning (AD-107, LSKY-1..23): day, drift, spin, belt, far layer and interaction. It is
    /// separate from the values above so that tuning the surface can never change the accepted overview's orbits.
    /// </summary>
    public SurfaceSkyTuning Surface { get; init; } = SurfaceSkyTuning.Default;

    /// <summary>The values the game uses.</summary>
    public static readonly CelestialTuning Default = new();

    /// <summary>Throws when a value would give a world no place or a place that jumps (called by the types that use the tuning).</summary>
    public void Validate()
    {
        static void Require(bool ok, string what)
        {
            if (!ok) throw new ArgumentOutOfRangeException(nameof(CelestialTuning), what);
        }

        Require(FastestOrbit > TimeSpan.Zero && SlowestOrbit >= FastestOrbit, "the orbit periods must be positive, the slowest not shorter than the fastest");
        Require((FastestSpin == TimeSpan.Zero && SlowestSpin == TimeSpan.Zero) || (FastestSpin > TimeSpan.Zero && SlowestSpin >= FastestSpin), "the spin periods must be positive, the slowest not shorter than the fastest, or both zero (no spin)");
        Require(RateEase >= TimeSpan.Zero && LongestStep > TimeSpan.Zero, "the rate's ease must not be negative and the longest step must be positive");
        Require(Surface is not null, "the surface sky's tuning must be given");
        Surface!.Validate();
    }
}
