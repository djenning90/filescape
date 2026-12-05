using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// Every value that decides how the worlds move (CMOT-5, AD-106): how long an orbit takes, how far the worlds in a
/// surface's sky swing, how fast the overview's miniature globes turn, and how the motion
/// starts and stops. It exists so the look can be tuned, or one part of it switched off, in one place.
/// <para>
/// The purpose of the numbers: nothing should be seen to move when you glance at it (seconds), and the sky should have
/// visibly changed when you look again (minutes). <see cref="CelestialMotion"/> turns these values into angles and
/// <see cref="CelestialClock"/> into time; nothing else may set a period, an amplitude or a rate.
/// </para>
/// <para>
/// To remove one part alone: a <see cref="SkySwing"/> and <see cref="CrowdedSkySwing"/> of zero hold the surface's sky
/// still, and a zero <see cref="FastestSpin"/> with a zero <see cref="SlowestSpin"/> the globes. The orbits themselves are what the Off setting stops.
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

    /// <summary>
    /// How many full swings (there and back) the surface's sky makes in one orbit of its system: two give a swing of 30 to
    /// 45 minutes. A whole number, so the swing stays continuous where the orbit's angle wraps.
    /// </summary>
    public int SkySwingsPerOrbit { get; init; } = 2;

    /// <summary>
    /// How far the worlds in a surface's sky swing to each side of their usual place. With <see cref="SkySwingsPerOrbit"/>
    /// its fastest is 0.7 to 1.05° a minute, about the stars' own 1° (PlanetWorld.Sky), which keeps the worlds in view under
    /// 0.45 px/s in a 900 px tall window (CMOT-4). At each end of the swing the sky rests: for a quarter of the time no
    /// world has moved 25 px in the last three minutes. 8° was tried first (2026-12-03): 0.53 px/s near the view's edges, 0.64 for
    /// the ground of the world above, and after ten minutes a world could hang over its neighbour's pad. It is bounded because
    /// a world has to stay near the bearing of the pad that launches to it.
    /// </summary>
    public Degrees SkySwing { get; init; } = Degrees.Of(5);

    /// <summary>A world with more child pads than this is crowded: its pads stand close together, so it uses <see cref="CrowdedSkySwing"/>.</summary>
    public int CrowdedPads { get; init; } = 13;

    /// <summary>The swing to each side in a crowded world, so its worlds stay near their own pads.</summary>
    public Degrees CrowdedSkySwing { get; init; } = Degrees.Of(4);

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
        Require(SkySwingsPerOrbit >= 0 && CrowdedPads >= 0, "the swings per orbit and the crowded pads must not be negative");
        Require(SkySwing.IsFinite && SkySwing.Value >= 0 && CrowdedSkySwing.IsFinite && CrowdedSkySwing.Value >= 0, "the swings must be finite and not negative");
        Require((FastestSpin == TimeSpan.Zero && SlowestSpin == TimeSpan.Zero) || (FastestSpin > TimeSpan.Zero && SlowestSpin >= FastestSpin), "the spin periods must be positive, the slowest not shorter than the fastest, or both zero (no spin)");
        Require(RateEase >= TimeSpan.Zero && LongestStep > TimeSpan.Zero, "the rate's ease must not be negative and the longest step must be positive");
        Require(Surface is not null, "the surface sky's tuning must be given");
        Surface!.Validate();
    }
}
