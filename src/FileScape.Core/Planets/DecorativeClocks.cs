namespace FileScape.Core.Planets;

/// <summary>
/// Each world's decorative time (AD-107, LSKY-7): the seconds a world's own drift and spin have run, and the integrated drift
/// phase and spin angle they produced, keyed by folder id for the session. It exists because a world's drift and spin are
/// part of the exact pair transform between it and its parent (PlanetWorld.CelestialSky): they must hold still while the
/// world is <b>occupied</b> (so the world above, which is that transform seen from below, does not move over you) and while it
/// is <b>approached</b> (so a flight lands on a still target), and run again when you leave.
/// <para>
/// Each step of surface time adds its share to every tracked world, scaled by an eased factor: 1 while the world is a sky
/// body, 0 while it is occupied or approached. The factor falls at 1 / <see cref="SurfaceMotionTuning.ApproachSettle"/> per
/// second (so an approached world is still before a flight releases) and rises at 1 /
/// <see cref="SurfaceMotionTuning.DecorativeEase"/> per second; the time added is the area under it (a trapezoid), as the
/// celestial clock integrates its rate, so nothing ever jumps. The phase and the angle are integrated from rates the
/// caller gives per world (the spin's size cap changes as a world is drawn larger), so a changed rate is continuous too.
/// </para>
/// <para>
/// What a change must preserve: values only ever move by integration (no world jumps); a frozen world adds exactly 0; one
/// owner (PlanetWorld), one thread, one <see cref="Advance"/> per frame; entries are kept for the session (a world that
/// comes back into the sky continues where it was).
/// </para>
/// </summary>
public sealed class DecorativeClocks
{
    private readonly double _riseSeconds, _fallSeconds;
    private readonly Dictionary<int, State> _worlds = [];

    public DecorativeClocks(SurfaceMotionTuning tuning)
    {
        tuning.Validate();
        _riseSeconds = tuning.DecorativeEase.TotalSeconds;
        _fallSeconds = tuning.ApproachSettle.TotalSeconds;
    }

    /// <summary>One world's decorative state: its seconds, its factor now (0 frozen … 1 running), its drift phase and spin angle (radians), and the time it added in the last step.</summary>
    public readonly record struct Reading(double Seconds, double Factor, double DriftPhase, double Spin, double LastStep);

    /// <summary>One world's mutable entry (see <see cref="Reading"/> for the fields); owned by this class alone.</summary>
    private sealed class State
    {
        public double Seconds, Factor = 1, DriftPhase, Spin, LastStep;
    }

    /// <summary>The worlds tracked so far.</summary>
    public int Count => _worlds.Count;

    /// <summary>
    /// Starts tracking a world (nothing when it is already tracked): its drift phase starts at <paramref name="driftPhase"/>,
    /// its spin at <paramref name="spin"/>, and its factor at 1, or at 0 when <paramref name="frozen"/> (it is occupied or
    /// approached from the start).
    /// </summary>
    public void Track(int id, double driftPhase, bool frozen = false, double spin = 0)
    {
        if (_worlds.ContainsKey(id)) return;
        _worlds[id] = new State { DriftPhase = driftPhase, Spin = spin, Factor = frozen ? 0 : 1 };
    }

    /// <summary>Whether a world is tracked.</summary>
    public bool Tracks(int id) => _worlds.ContainsKey(id);

    /// <summary>Stops a world's decorative time at once (a world built as the ground without an approach: a warp, a direct arrival, where nothing of it is seen moving).</summary>
    public void Freeze(int id)
    {
        if (_worlds.TryGetValue(id, out var s)) s.Factor = 0;
    }

    /// <summary>
    /// The world you now stand on (every arrival: a landing, a warp, a direct arrival, a recompose): tracked if it was not, and
    /// its decorative time stopped at once. A landing normally finds it already still (it was approached), but the factor eases
    /// only with surface time: a flight made while surface time stands (Off, the window in the background) lands with the
    /// factor still at 1, and the world above would then roll and slide for a second when the clock resumes (review, LSKY-7).
    /// Stopping a world already still changes nothing.
    /// </summary>
    public void Occupy(int id, double driftPhase, double spin = 0)
    {
        Track(id, driftPhase, frozen: true, spin: spin);
        Freeze(id);
    }

    /// <summary>A world's state; a still default for one not tracked.</summary>
    public Reading Read(int id) => _worlds.TryGetValue(id, out var s) ? new Reading(s.Seconds, s.Factor, s.DriftPhase, s.Spin, s.LastStep) : new Reading(0, 1, 0, 0, 0);

    /// <summary>
    /// One frame of <paramref name="surfaceStep"/> seconds of surface time (0 while the overview is open or under Off; a
    /// probe's skip may be large or negative, and moves every running world by as much): eases each factor towards its goal
    /// (0 for <paramref name="occupied"/> and <paramref name="approached"/>, 1 otherwise) and integrates its seconds, then its
    /// drift phase and spin angle at the rates <paramref name="rates"/> gives for it (radians per decorative second).
    /// </summary>
    public void Advance(double surfaceStep, int occupied, int approached, Func<int, (double Drift, double Spin)> rates)
    {
        if (!double.IsFinite(surfaceStep) || surfaceStep == 0)
        {
            foreach (var s in _worlds.Values) s.LastStep = 0;
            return;
        }

        var dt = Math.Abs(surfaceStep);
        var sign = Math.Sign(surfaceStep);
        foreach (var (id, s) in _worlds)
        {
            double target = id == occupied || id == approached ? 0 : 1;
            var ease = target < s.Factor ? _fallSeconds : _riseSeconds;
            var ramp = ease <= 0 ? 0 : Math.Min(dt, Math.Abs(target - s.Factor) * ease);
            var before = s.Factor;
            s.Factor = ramp < dt || ease <= 0 ? target : Math.Clamp(s.Factor + Math.Sign(target - s.Factor) * dt / ease, 0, 1);
            var step = sign * ((before + s.Factor) / 2 * ramp + target * (dt - ramp));
            s.LastStep = step;
            if (step == 0) continue;
            s.Seconds += step;
            var (drift, spin) = rates(id);
            s.DriftPhase = Wrap(s.DriftPhase + drift * step);
            s.Spin = Wrap(s.Spin + spin * step);
        }
    }

    /// <summary>An angle in [0, 2π).</summary>
    private static double Wrap(double radians)
    {
        var r = radians % Math.Tau;
        return r < 0 ? r + Math.Tau : r;
    }
}
