using System.Globalization;
using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// The living surface sky's tuning surface (AD-107, LSKY-1..23): one aggregate of the three records that the build slices own
/// apart (<see cref="SurfaceMotionTuning"/> for motion and spin, <see cref="FarSkyTuning"/> for the discovered universe in the
/// sky, <see cref="SkyInteractionTuning"/> for picking, labels and focus), reached as <see cref="CelestialTuning.Surface"/> and
/// validated with it. It exists so the surface's artistic parameters live in one documented place, with no user-facing
/// controls (brief §2), and so a measurement can override them without a rebuild (<see cref="ApplyTestSky"/>).
/// <para>
/// What a change must preserve: the overview's accepted motion is not here (its orbit and spin values stay in
/// <see cref="CelestialTuning"/>), so nothing in this aggregate can change the overview's orbits; <see cref="ApplyTestSky"/>
/// only ever changes the overview's globe spin when its <c>ovspin</c> key is given; every override is validated.
/// </para>
/// </summary>
public sealed record SurfaceSkyTuning
{
    /// <summary>Day, drift, tidal spin, belt, decorative time, far orbits and far spin (slice M).</summary>
    public SurfaceMotionTuning Motion { get; init; } = new();

    /// <summary>The far layer: shell, level of detail, budgets, fades, halos (slice U).</summary>
    public FarSkyTuning Far { get; init; } = new();

    /// <summary>Picking, hover, rings, focus, path context (slice N).</summary>
    public SkyInteractionTuning Interaction { get; init; } = new();

    /// <summary>The values the game uses.</summary>
    public static readonly SurfaceSkyTuning Default = new();

    /// <summary>Throws when any part's values are invalid (called by <see cref="CelestialTuning.Validate"/>).</summary>
    public void Validate()
    {
        if (Motion is null || Far is null || Interaction is null) throw new ArgumentOutOfRangeException(nameof(SurfaceSkyTuning), "every part of the surface sky's tuning must be given");
        Motion.Validate();
        Far.Validate();
        Interaction.Validate();
    }

    /// <summary>
    /// The keys of <c>--test-sky=</c> (diagnostic, not user-facing), each <c>key:value</c>, comma-separated. A range is
    /// <c>a-b</c> minutes (a single number sets both ends). day °/min; drift °; driftperiod, spin, farspin and ovspin minutes;
    /// belt °/min; farorbit a factor; tilt °; rim px/s.
    /// </summary>
    public static readonly IReadOnlyList<string> TestSkyKeys = ["day", "drift", "driftperiod", "spin", "belt", "farorbit", "farspin", "tilt", "rim", "ovspin"];

    /// <summary>
    /// <c>--test-sky=day:8,drift:2.5,driftperiod:4-7,spin:3-6,belt:1.5,farorbit:1,ovspin:8-16</c>: <paramref name="basis"/> with
    /// those values replaced, for recording the trial ladder without a rebuild (design §2.4.7). Keys not given keep the
    /// basis's value. Throws <see cref="FormatException"/> for an unknown key or a malformed number, and
    /// <see cref="ArgumentOutOfRangeException"/> when the result does not validate, so a typo never silently measures defaults.
    /// </summary>
    public static CelestialTuning ApplyTestSky(CelestialTuning basis, string spec)
    {
        ArgumentNullException.ThrowIfNull(basis);
        var motion = basis.Surface.Motion;
        var (fastestOverview, slowestOverview) = (basis.FastestSpin, basis.SlowestSpin);
        foreach (var part in (spec ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split(':', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2 || kv[1].Length == 0) throw new FormatException($"--test-sky: '{part}' is not key:value");
            var (key, value) = (kv[0].ToLowerInvariant(), kv[1]);
            switch (key)
            {
                case "day": motion = motion with { DayDegreesPerMinute = Number(key, value) }; break;
                case "drift": motion = motion with { DriftAzimuth = Degrees.Of(Number(key, value)) }; break;
                case "driftperiod": { var (a, b) = Minutes(key, value); motion = motion with { FastestDrift = a, SlowestDrift = b }; break; }
                case "spin": { var (a, b) = Minutes(key, value); motion = motion with { FastestSpin = a, SlowestSpin = b }; break; }
                case "belt": motion = motion with { BeltDegreesPerMinute = Number(key, value) }; break;
                case "farorbit": motion = motion with { FarOrbitFactor = Number(key, value) }; break;
                case "farspin": { var (a, b) = Minutes(key, value); motion = motion with { FarFastestSpin = a, FarSlowestSpin = b }; break; }
                case "tilt": motion = motion with { SpinAxisTilt = Degrees.Of(Number(key, value)) }; break;
                case "rim": motion = motion with { SpinRimLimitPixelsPerSecond = Number(key, value) }; break;
                case "ovspin": (fastestOverview, slowestOverview) = Minutes(key, value); break;
                default: throw new FormatException($"--test-sky: unknown key '{kv[0]}' (keys: {string.Join(", ", TestSkyKeys)})");
            }
        }

        var result = basis with { Surface = basis.Surface with { Motion = motion }, FastestSpin = fastestOverview, SlowestSpin = slowestOverview };
        result.Validate();
        return result;
    }

    private static float Number(string key, string value) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && float.IsFinite(v) ? v : throw new FormatException($"--test-sky: {key}:{value} is not a number");

    /// <summary>"a-b" or "a", minutes; a negative number is not a range's first end, so "-" always separates.</summary>
    private static (TimeSpan Fastest, TimeSpan Slowest) Minutes(string key, string value)
    {
        var ends = value.Split('-', 2, StringSplitOptions.TrimEntries);
        var a = Number(key, ends[0]);
        var b = ends.Length == 2 ? Number(key, ends[1]) : a;
        return (TimeSpan.FromMinutes(a), TimeSpan.FromMinutes(b));
    }
}
