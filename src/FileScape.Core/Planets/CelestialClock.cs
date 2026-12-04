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
        Seconds += ((before + Rate) / 2 * rampSeconds + target * (dt - rampSeconds)) * InstrumentRate;
    }

    /// <summary>[probes] Moves celestial time on (or back) at once, also while stopped: "five minutes later" without waiting.</summary>
    public void Skip(TimeSpan by) => Seconds += by.TotalSeconds;
}
