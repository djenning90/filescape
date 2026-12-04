using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// What the command line fixes for a measurement (<c>--test-celestial</c>, <c>--test-celestial-minutes</c>,
/// <c>--test-celestial-rate</c>): the setting (null: the preferences decide), how far celestial time has already run at the
/// start, and how many times faster than real it runs. The default is the game.
/// </summary>
public readonly record struct CelestialInstruments(CelestialMotionSetting? Setting, TimeSpan Start, double Rate)
{
    /// <summary>The game: no argument given.</summary>
    public static readonly CelestialInstruments None = new(null, TimeSpan.Zero, 1);
}

/// <summary>What the celestial clock says: the setting in force, celestial time in seconds, the eased rate (0 stopped, 1 moving) and whether the window in the background holds it.</summary>
public readonly record struct CelestialReading(CelestialMotionSetting Setting, double Seconds, double Rate, bool Held);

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
/// </summary>
public partial class PlanetWorld
{
    private readonly CelestialClock _celestialClock = new(CelestialTuning.Default);
    private CelestialMotionSetting _celestialSetting = CelestialMotionSetting.Off;
    private readonly CelestialMotionSetting? _celestialOverride;

    /// <summary>The model that turns a folder and <see cref="CelestialNow"/> into an angle.</summary>
    public CelestialMotion Celestial { get; } = new(CelestialTuning.Default);

    /// <summary>Celestial time of this frame, seconds. Every placement in a frame uses this and nothing reads the clock itself.</summary>
    public double CelestialNow { get; private set; }

    /// <summary>The window is in the background or minimised: the motion eases to a stop and goes on when it returns (CMOT-16).</summary>
    public bool CelestialHeld { get; set; }

    /// <summary>The measurement arguments, given when the world is made. An overriding setting always wins over the preferences.</summary>
    public CelestialInstruments CelestialInstruments
    {
        init
        {
            _celestialOverride = value.Setting;
            _celestialClock = new CelestialClock(CelestialTuning.Default) { InstrumentRate = value.Rate };
            AdvanceCelestial(value.Start);
            CelestialNow = _celestialClock.Seconds;
        }
    }

    /// <summary>The clock as it stands (probes, the log). <see cref="CelestialReading.Seconds"/> is this frame's once the frame has begun.</summary>
    public CelestialReading CelestialTime => new(_celestialSetting, _celestialClock.Seconds, _celestialClock.Rate, CelestialHeld);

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
    /// [direct] Moves celestial time and the stars' turn on by the same amount (probes: "five minutes later" as a player
    /// would see it, also while Off). The worlds follow in the next frame.
    /// </summary>
    public void AdvanceCelestial(TimeSpan by)
    {
        _celestialClock.Skip(by);
        AdvanceSkyTurn((float)by.TotalMinutes);
    }

    /// <summary>Advances the clock by this frame and takes the frame's reading.</summary>
    private void UpdateCelestialClock(double deltaSeconds)
    {
        _celestialClock.Advance(deltaSeconds, CelestialHeld);
        CelestialNow = _celestialClock.Seconds;
    }

    /// <summary>The clock's part of the probe state: <c>"celestial":{…},</c> (time with milliseconds, so two frames tell apart).</summary>
    private string CelestialStateJson() => System.FormattableString.Invariant(
        $"\"celestial\":{{\"setting\":\"{CelestialMotionSettings.Key(_celestialSetting)}\",\"seconds\":{CelestialNow:0.###},\"rate\":{_celestialClock.Rate:0.###},\"held\":{(CelestialHeld ? "true" : "false")}}},");
}
