namespace FileScape.Core.Planets;

/// <summary>
/// Celestial time (CMOT-10, CMOT-15, CMOT-16; AD-106): the seconds the worlds have been moving, from which
/// <see cref="CelestialMotion"/> computes every angle. It exists apart from the game clock because it stops and starts by
/// itself: it runs at the Subtle setting while the window has the focus, and slows to a stop (or gets going again) over
/// <see cref="CelestialTuning.RateEase"/> otherwise.
/// <para>
/// What a change must preserve: time is continuous. Switching the setting, holding and letting go change its
/// <see cref="Rate"/>, never the time itself, so no world jumps and a phase is never lost; a long frame adds at most
/// <see cref="CelestialTuning.LongestStep"/>. The result does not depend on the frame rate (the eased rate is integrated
/// exactly). Only a probe's <see cref="Skip"/> jumps. One owner (PlanetWorld.Celestial), one thread, one
/// <see cref="Advance"/> per frame; everything drawn in a frame must use the same reading.
/// </para>
/// <para>
/// One time base, two consumers (AD-107, LSKY-5, LSKY-6): the overview reads <see cref="Seconds"/>, exactly as before (bit for
/// bit: its accepted motion must not change), and the surface's sky reads <see cref="SurfaceSeconds"/>, which advances by the
/// same eased, held and capped step but only while <see cref="SurfaceShown"/>. So surface time pauses while the overview is
/// open and resumes from the same instant (an exact return), and the overview never fast-forwards because time was spent on
/// the surface. What a change must preserve: <see cref="SurfaceSeconds"/> never advances more than <see cref="Seconds"/> in a
/// step, and the two are equal for as long as the surface has always been shown.
/// </para>
/// </summary>
public sealed class CelestialClock
{
    private readonly double _easeSeconds, _longestStepSeconds;
    private bool _moving;

    public CelestialClock(CelestialTuning tuning)
    {
        tuning.Validate();
        _easeSeconds = tuning.RateEase.TotalSeconds;
        _longestStepSeconds = tuning.LongestStep.TotalSeconds;
    }

    /// <summary>Celestial time, seconds; 0 at the start, when every world stands where the layout put it.</summary>
    public double Seconds { get; private set; }

    /// <summary>
    /// The surface sky's time, seconds (AD-107): the same steps as <see cref="Seconds"/>, taken only while
    /// <see cref="SurfaceShown"/>. 0 at the start, where every surface motion stands at its rest.
    /// </summary>
    public double SurfaceSeconds { get; private set; }

    /// <summary>
    /// The surface is what the screen shows (PlanetWorld: the overview is not open). Set by the owner before each
    /// <see cref="Advance"/>; while false, <see cref="SurfaceSeconds"/> holds. True by default, so a clock nobody tells
    /// about the overview keeps both times equal.
    /// </summary>
    public bool SurfaceShown { get; set; } = true;

    /// <summary>How fast it runs now, as a share of real time: 0 stopped, 1 moving, between them while it eases. Without <see cref="InstrumentRate"/>.</summary>
    public double Rate { get; private set; }

    /// <summary>
    /// A measurement's time-lapse (--test-celestial-rate=K): celestial time runs this many times faster. Applied after
    /// the long-frame limit, so K = 60 really shows a minute each second. Always 1 in the game.
    /// </summary>
    public double InstrumentRate { get; init; } = 1;

    /// <summary>
    /// The setting: moving or stopped. The change is eased by the next <see cref="Advance"/> calls;
    /// <paramref name="snap"/> takes the new rate at once, for the start of the app only (there is nothing on screen to ease).
    /// </summary>
    public void SetMoving(bool moving, bool snap)
    {
        _moving = moving;
        if (snap) Rate = moving ? 1 : 0;
    }

    /// <summary>
    /// One frame of <paramref name="deltaSeconds"/>. <paramref name="held"/> stops it without changing the setting (the
    /// window is in the background). A delta that is negative or not a number is ignored.
    /// </summary>
    public void Advance(double deltaSeconds, bool held)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0) return;
        var dt = Math.Min(deltaSeconds, _longestStepSeconds);
        double target = _moving && !held ? 1 : 0;
        // The rate moves to its target at a constant pace; the time is the area under it: a trapezoid, then a rectangle.
        var rampSeconds = Math.Min(dt, Math.Abs(target - Rate) * _easeSeconds);
        var before = Rate;
        Rate = rampSeconds < dt || _easeSeconds <= 0 ? target : Math.Clamp(Rate + Math.Sign(target - Rate) * dt / _easeSeconds, 0, 1);
        // One step for both consumers, computed once: the overview's time is the same expression as before AD-107.
        var step = ((before + Rate) / 2 * rampSeconds + target * (dt - rampSeconds)) * InstrumentRate;
        Seconds += step;
        if (SurfaceShown) SurfaceSeconds += step;
    }

    /// <summary>
    /// [probes] Moves celestial time on (or back) at once, also while stopped: "five minutes later" without waiting.
    /// <paramref name="surface"/> moves the surface's time by as much (the default: a player who stood there that long);
    /// false moves only the overview's (time spent in the overview, which the surface does not see).
    /// </summary>
    public void Skip(TimeSpan by, bool surface = true)
    {
        Seconds += by.TotalSeconds;
        if (surface) SurfaceSeconds += by.TotalSeconds;
    }
}
