using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// What the command line fixes for a measurement (<c>--test-celestial</c>, <c>--test-celestial-minutes</c>,
/// <c>--test-celestial-rate</c>, <c>--test-sky</c>): the setting (null: the preferences decide), how far celestial time has
/// already run at the start, how many times faster than real it runs, and the tuning in force (null: the game's,
/// <see cref="CelestialTuning.Default"/>; <c>--test-sky=</c> overrides the surface sky's, AD-107). The default is the game.
/// </summary>
public readonly record struct CelestialInstruments(CelestialMotionSetting? Setting, TimeSpan Start, double Rate, CelestialTuning? Tuning = null)
{
    /// <summary>The game: no argument given.</summary>
    public static readonly CelestialInstruments None = new(null, TimeSpan.Zero, 1);
}

/// <summary>
/// What building the world you stand on was, for the sky's arrival hooks (AD-107; PlanetWorld.SkyMotionSeam and
/// PlanetWorld.FarSkySeam): a flight's touchdown carries the sky over (re-expressed), a warp or a direct arrival may start a
/// fresh one (nothing of the sky is visible), a recompose keeps everything.
/// </summary>
public enum SkyArrival
{
    /// <summary>A flight touched down (<c>Land</c>): the sky was re-expressed by <c>OnSkyLanded</c> just before.</summary>
    Landed,

    /// <summary>A warp built the world at its white-out.</summary>
    Warped,

    /// <summary>Arrived directly: the first world, a new tree, a folder changed while not travelling.</summary>
    Fresh,

    /// <summary>The same world composed again (a new listing): nothing about the sky changes.</summary>
    Recomposed,
}

/// <summary>What the celestial clock says: the setting in force, celestial time in seconds (the overview's), the eased rate (0 stopped, 1 moving), whether the window in the background holds it, and the surface's time in seconds (AD-107).</summary>
public readonly record struct CelestialReading(CelestialMotionSetting Setting, double Seconds, double Rate, bool Held, double SurfaceSeconds);

/// <summary>
/// Celestial motion's time in the planets (CMOT-1, CMOT-8, CMOT-14..16; AD-106): owns the clock and the motion model, and
/// reads the clock once a frame into <see cref="CelestialNow"/>. Everything that places a world, in the surface's sky
/// (.CelestialSky) and in the overview (.Universe), uses that one value with <see cref="Celestial"/>, so a frame is one
/// moment of one model and a screenshot cannot mix two.
/// <para>
/// What a change must preserve: nothing else reads the clock; it advances only in <see cref="Tick"/>, first thing, so
/// what is built later in the frame stands at the same moment, and a screenshot's frozen frame (no Tick) does not move it.
/// Opening the overview, travelling, a new tree and a legacy view leave it alone. Dialogs do not hold it, so Settings
/// shows what Off and Subtle do; only the window in the background does (<see cref="CelestialHeld"/>, set by Main).
/// </para>
/// <para>
/// The living surface sky (AD-107, slice F): the clock has two readings. <see cref="CelestialNow"/> is the overview's,
/// unchanged; <see cref="SurfaceNow"/> is the surface's, which holds while the overview is open (<see cref="SurfaceShown"/>)
/// and resumes from the same instant, so returning from the overview finds the surface exactly as it was left. Every surface
/// motion (sky layer, drift, spin, belt, far layer) is to read <see cref="SurfaceNow"/> (slices M and U switch their readers);
/// the overview never does. This file also owns the sky's carried orientation <see cref="Sky"/> (O, <see cref="SkyFrame"/>):
/// slice M turns it each frame and re-expresses it at a landing (<c>OnSkyLanded</c>); the far layer reads it. What a change
/// must preserve, besides the above: <see cref="SurfaceShown"/> is decided before the clock advances, from whether the
/// overview exists at that moment, so the frame that opens the overview (its input comes before Tick) already holds surface time.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    private readonly CelestialClock _celestialClock = new(CelestialTuning.Default);
    private CelestialMotionSetting _celestialSetting = CelestialMotionSetting.Off;
    private readonly CelestialMotionSetting? _celestialOverride;

    /// <summary>
    /// Every value that decides how the worlds move: the game's (<see cref="CelestialTuning.Default"/>) unless a measurement
    /// gave <c>--test-sky=</c>. The surface sky's own values are <c>CelestialTuning.Surface</c> (AD-107).
    /// </summary>
    public CelestialTuning CelestialTuning { get; private set; } = CelestialTuning.Default;

    /// <summary>The model that turns a folder and <see cref="CelestialNow"/> into an angle.</summary>
    public CelestialMotion Celestial { get; private set; } = new(CelestialTuning.Default);

    /// <summary>Celestial time of this frame, seconds: the overview's. Every overview placement in a frame uses this and nothing reads the clock itself.</summary>
    public double CelestialNow { get; private set; }

    /// <summary>
    /// The surface sky's time of this frame, seconds (AD-107): every surface motion is to read this, never <see cref="CelestialNow"/>.
    /// It holds while the overview is open, so it equals <see cref="CelestialNow"/> until the overview is first opened.
    /// </summary>
    public double SurfaceNow { get; private set; }

    /// <summary>The surface is what the screen shows: the overview is not open (its flash and pull-back already show the universe).</summary>
    public bool SurfaceShown => !UniverseOpen;

    /// <summary>
    /// The surface sky's carried orientation O (AD-107, <see cref="SkyFrame"/>): backdrop and far "beyond" directions into the
    /// occupied planet's frame. Slice M advances it about the pole and re-expresses it at a landing; slice U reads it.
    /// </summary>
    public SkyFrame Sky { get; } = new();

    /// <summary>The window is in the background or minimised: the motion eases to a stop and goes on when it returns (CMOT-16).</summary>
    public bool CelestialHeld { get; set; }

    /// <summary>
    /// [direct] Holds the clock as the background does (the same 2 s ease to a stop, both views), without taking the window's
    /// focus, so a probe can still look and click (planets-living-sky's transition compares the far layer before and after an
    /// overview round trip at one surface time). Never set outside probes.
    /// </summary>
    public bool CelestialHeldForProbe { get; set; }

    /// <summary>The measurement arguments, given when the world is made. An overriding setting always wins over the preferences.</summary>
    public CelestialInstruments CelestialInstruments
    {
        init
        {
            _celestialOverride = value.Setting;
            CelestialTuning = value.Tuning ?? CelestialTuning.Default;
            Celestial = new CelestialMotion(CelestialTuning);
            _celestialClock = new CelestialClock(CelestialTuning) { InstrumentRate = value.Rate };
            AdvanceCelestial(value.Start);
            CelestialNow = _celestialClock.Seconds;
            SurfaceNow = _celestialClock.SurfaceSeconds;
        }
    }

    /// <summary>The clock as it stands (probes, the log). <see cref="CelestialReading.Seconds"/> is this frame's once the frame has begun.</summary>
    public CelestialReading CelestialTime => new(_celestialSetting, _celestialClock.Seconds, _celestialClock.Rate, CelestialHeld, _celestialClock.SurfaceSeconds);

    /// <summary>
    /// The setting in force (Main decides it from the preference and the system). It eases in over
    /// <see cref="CelestialTuning.RateEase"/>; <paramref name="snap"/> only when the preferences are loaded at the start.
    /// </summary>
    public void SetCelestialMotion(CelestialMotionSetting setting, bool snap)
    {
        _celestialSetting = _celestialOverride ?? setting;
        _celestialClock.SetMoving(_celestialSetting != CelestialMotionSetting.Off, snap);
    }

    /// <summary>
    /// [direct] Moves celestial time on (the sky, the stars included, follows it) (probes: "five minutes later" as a player
    /// would see it, also while Off). The worlds follow in the next frame. <paramref name="surface"/> false moves only the
    /// overview's time (a stay in the overview, which the surface does not see: AD-107).
    /// </summary>
    public void AdvanceCelestial(TimeSpan by, bool surface = true)
    {
        _celestialClock.Skip(by, surface); // the stars turn by the surface clock's own step, so they follow in the next frame too
    }

    /// <summary>Advances the clock by this frame and takes the frame's two readings (the overview's and the surface's).</summary>
    private void UpdateCelestialClock(double deltaSeconds)
    {
        _celestialClock.SurfaceShown = SurfaceShown;
        _celestialClock.Advance(deltaSeconds, CelestialHeld || CelestialHeldForProbe);
        CelestialNow = _celestialClock.Seconds;
        SurfaceNow = _celestialClock.SurfaceSeconds;
    }

    /// <summary>
    /// The clock's part of the probe state: <c>"celestial":{…},"sky":{…},</c> (time with milliseconds, so two frames tell apart).
    /// The sky's object carries the surface time, whether the surface is shown, O and its pole, then each slice's own part
    /// (<c>SkyMotionStateJson</c>, <c>FarSkyStateJson</c>, <c>SkyInteractionStateJson</c>: each empty or <c>,"key":…</c>).
    /// </summary>
    private string CelestialStateJson() => System.FormattableString.Invariant(
        $"\"celestial\":{{\"setting\":\"{CelestialMotionSettings.Key(_celestialSetting)}\",\"seconds\":{CelestialNow:0.###},\"rate\":{_celestialClock.Rate:0.###},\"held\":{(CelestialHeld ? "true" : "false")}}},{SkyStateJson()},");

    /// <summary>
    /// The end of building the world you stand on (<c>BuildCurrentNow</c>, after its neighbours are seated): tells the motion
    /// and the far layer (AD-107). <paramref name="arriveFrom"/> and <paramref name="landed"/> are BuildCurrent's: −2 is a
    /// recompose, a reused body a flight's touchdown; otherwise a warp while one is in progress, else a direct arrival.
    /// </summary>
    private void OnSkyArrived(int folderId, int arriveFrom, bool landed)
    {
        var how = arriveFrom == -2 ? SkyArrival.Recomposed : landed ? SkyArrival.Landed : _phase == Phase.Warping ? SkyArrival.Warped : SkyArrival.Fresh;
        OnSkyMotionArrived(folderId, how);
        OnFarSkyArrived(folderId, how);
    }

    /// <summary>The surface sky's state (AD-107): <c>"sky":{"surfaceSeconds":…,"surfaceShown":…,"orientation":[x,y,z,w],"pole":[x,y,z],"turned":…[, slice parts]}</c>.</summary>
    private string SkyStateJson()
    {
        var (o, p) = (Sky.Orientation, Sky.Pole);
        return System.FormattableString.Invariant(
            $"\"sky\":{{\"surfaceSeconds\":{SurfaceNow:0.###},\"surfaceShown\":{(SurfaceShown ? "true" : "false")},\"orientation\":[{o.X:0.######},{o.Y:0.######},{o.Z:0.######},{o.W:0.######}],\"pole\":[{p.X:0.#####},{p.Y:0.#####},{p.Z:0.#####}],\"turned\":{Sky.TurnedRadians:0.######}{SkyMotionStateJson()}{FarSkyStateJson()}{SkyInteractionStateJson()}}}");
    }
}
