using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Sky motion (PLANET-60, AD-64; the turn since AD-107): writes the sky orientation into the current world's sky material
/// (planet_sky.gdshader's <c>sky_turn</c>) and owns the occasional faint shooting star (<c>meteor_*</c>: timing, intervals,
/// durations, where it appears). Why: DJ asked for a sky that is a little alive without being a show; David then asked for a
/// surface sky visibly alive within a second or two (the living surface sky, LSKY-1).
/// <para>
/// The turn is no longer this file's: since AD-107 the backdrop shows the carried orientation <see cref="Sky"/> (O), which
/// PlanetWorld.CelestialSky turns about the direction to the world above at the day rate
/// (<see cref="SurfaceMotionTuning.DayDegreesPerMinute"/>) on surface time, and re-expresses at a landing. So the stars stop
/// under Off with everything else (a change from PLANET-60's "they keep their slow turn", decision D3), hold while the overview
/// is open, and turn about the same pole as the far layer's "beyond" halo. The stars' own accumulator (1°/min about a fixed
/// slanted axis) was removed.
/// </para>
/// <para>
/// What a change must preserve: the shader turns a world direction into a sky direction (<c>sdir = sky_turn * dir</c>), so it
/// is given O's inverse; a shooting star is rare, short and faint, never during a launch's wind-up or the first seconds after
/// a landing, and never in the overview; the nebulae, twinkling stars, galaxies and the commit-graph constellation are kept
/// (they turn with the sphere).
/// </para>
/// </summary>
public partial class PlanetWorld
{
    // ---- shooting stars
    /// <summary>Seconds between shooting stars: uniformly random in this range (≈ one a minute; most minutes have one, some none).</summary>
    public const float MeteorMinIntervalSeconds = 40f, MeteorMaxIntervalSeconds = 90f;

    /// <summary>A shooting star lasts this long, seconds (a glance's worth: it is over before you could turn to it).</summary>
    public const float MeteorSeconds = 0.8f;

    /// <summary>It travels this far across the sky in its life, degrees, trailing a streak of <see cref="MeteorTrailDegrees"/>.</summary>
    private const float MeteorArcDegrees = 14f, MeteorTrailDegrees = 6f;

    /// <summary>
    /// Peak brightness of its head, in the sky shader's units: a bright star's core is ≈ 1.6–2.0 (star_brightness 1.8),
    /// so a shooting star is no brighter than the brightest stars and stays under the glow threshold (1.1 after tone
    /// mapping) for most of its life: faint, never a flash.
    /// </summary>
    private const float MeteorStrength = 1.1f;

    /// <summary>No shooting star within this long after a landing or while travelling (the arrival is its own moment), seconds.</summary>
    private const float MeteorQuietAfterLandingSeconds = 10f;

    /// <summary>
    /// A shooting star starts in the upper part of the view, as fractions of the window: across 0.15–0.85 of its width
    /// and 0.08–0.4 of its height from the top (in view, rarely central), on open sky (a start whose line of sight meets
    /// the planet is drawn again, up to <see cref="MeteorPlacementTries"/> times, else skipped).
    /// </summary>
    private const float MeteorMinX = 0.15f, MeteorMaxX = 0.85f, MeteorMinY = 0.08f, MeteorMaxY = 0.4f;

    private const int MeteorPlacementTries = 6;

    /// <summary>It falls on a slant on screen: between this many degrees below the horizontal, left or right.</summary>
    private const float MeteorMinDipDegrees = 20f, MeteorMaxDipDegrees = 55f;

    private readonly RandomNumberGenerator _skyRng = new();
    private float _meteorAge = -1f, _nextMeteorIn = -1f, _sinceLandingSeconds;
    private Vector3 _meteorFrom = Vector3.Up, _meteorAlong = Vector3.Right;

    /// <summary>The sky's turn about its pole since the session's start (or the last fresh sky), degrees, not wrapped (probes).</summary>
    public double SkyTurnDegrees => Sky.TurnedRadians * (180 / Math.PI);

    /// <summary>The day rate in force, degrees per minute of surface time (probes; <see cref="SurfaceMotionTuning.DayDegreesPerMinute"/>).</summary>
    public float SkyDayDegreesPerMinute => CelestialTuning.Surface.Motion.DayDegreesPerMinute;

    /// <summary>Writes this frame's sky orientation into the backdrop: the shader maps world → sky, so it gets O⁻¹. Called by PlanetWorld.CelestialSky after the turn.</summary>
    private void WriteSkyOrientation()
    {
        if (_worldEnv?.Environment?.Sky?.SkyMaterial is not ShaderMaterial m) return;
        var o = Sky.Orientation;
        m.SetShaderParameter("sky_turn", new Basis(new Quaternion(-o.X, -o.Y, -o.Z, o.W)));
    }

    /// <summary>
    /// How far the backdrop as the shader will draw it (the current environment's <c>sky_turn</c>) is from this frame's sky
    /// orientation O, degrees (probes, LSKY-10: what is drawn, not the model); null when there is no sky material.
    /// </summary>
    public double? DrawnSkyTurnErrorDegrees()
    {
        if (_worldEnv?.Environment?.Sky?.SkyMaterial is not ShaderMaterial m || m.GetShaderParameter("sky_turn").Obj is not Basis drawn) return null;
        var o = Sky.Orientation;
        var want = new Quaternion(-o.X, -o.Y, -o.Z, o.W);
        var got = drawn.Orthonormalized().GetRotationQuaternion();
        var dot = Math.Min(1.0, Math.Abs((double)want.X * got.X + (double)want.Y * got.Y + (double)want.Z * got.Z + (double)want.W * got.W));
        return 2 * Math.Acos(dot) * (180 / Math.PI);
    }

    /// <summary>Shooting stars shown so far this session (probes).</summary>
    public int MeteorsShown { get; private set; }

    /// <summary>A shooting star is crossing the sky now (probes).</summary>
    public bool MeteorShowing => _meteorAge >= 0;

    /// <summary>Where the current or last shooting star started, a world direction (probes).</summary>
    public Vector3 MeteorFrom => _meteorFrom;

    /// <summary>Advances the shooting stars and writes them into the current sky material (the turn is written by <see cref="WriteSkyOrientation"/>).</summary>
    private void UpdateSky(float dt)
    {
        _sinceLandingSeconds = Busy ? 0 : _sinceLandingSeconds + dt;
        if (_nextMeteorIn < 0) _nextMeteorIn = _skyRng.RandfRange(MeteorMinIntervalSeconds, MeteorMaxIntervalSeconds);
        if (_meteorAge >= 0)
        {
            _meteorAge += dt;
            if (_meteorAge > MeteorSeconds) _meteorAge = -1;
        }
        else if ((_nextMeteorIn -= dt) <= 0)
        {
            // Due: show one if this is a quiet moment, else wait for the next interval.
            if (_universe == null && _sinceLandingSeconds > MeteorQuietAfterLandingSeconds && !_meteorsPaused) StartMeteor();
            _nextMeteorIn = _skyRng.RandfRange(MeteorMinIntervalSeconds, MeteorMaxIntervalSeconds);
        }

        if (_worldEnv?.Environment?.Sky?.SkyMaterial is not ShaderMaterial m) return;
        m.SetShaderParameter("meteor_age", _meteorAge);
        if (_meteorAge < 0) return;
        m.SetShaderParameter("meteor_from", _meteorFrom);
        m.SetShaderParameter("meteor_along", _meteorAlong);
        m.SetShaderParameter("meteor_seconds", MeteorSeconds);
        m.SetShaderParameter("meteor_arc", Mathf.DegToRad(MeteorArcDegrees));
        m.SetShaderParameter("meteor_trail", Mathf.DegToRad(MeteorTrailDegrees));
        m.SetShaderParameter("meteor_strength", MeteorStrength);
    }

    /// <summary>Probes recording a clip pause the random shooting stars and show one when they choose.</summary>
    private bool _meteorsPaused;

    /// <summary>Pauses or resumes the random shooting stars (probes: a clip shows one at a chosen moment).</summary>
    public void PauseMeteors(bool paused) => _meteorsPaused = paused;

    /// <summary>
    /// Starts a shooting star now in the upper part of the view: <paramref name="xFraction"/> and
    /// <paramref name="yFraction"/> (0…1) pick where in that band, <paramref name="dipFraction"/> its slant,
    /// <paramref name="leftward"/> which way it falls; random when omitted (the app's own shooting stars). False when no
    /// start on open sky was found (the view is all ground).
    /// </summary>
    public bool StartMeteor(float? xFraction = null, float? yFraction = null, float? dipFraction = null, bool? leftward = null)
    {
        var size = GetViewport().GetVisibleRect().Size;
        var cam = _camera.GlobalPosition;
        for (var tries = 0; tries < MeteorPlacementTries; tries++)
        {
            var at = new Vector2(size.X * Mathf.Lerp(MeteorMinX, MeteorMaxX, xFraction ?? _skyRng.Randf()), size.Y * Mathf.Lerp(MeteorMinY, MeteorMaxY, yFraction ?? _skyRng.Randf()));
            var from = _camera.ProjectRayNormal(at);
            if (_current != null && RayPlanet(cam, from, _current.Comp.Shape.Radius + _current.Comp.Shape.HillAmplitude) != null) continue; // ground there
            // Its direction of travel: a slant down-left or down-right on screen, made a tangent of the sky at its start.
            var dip = Mathf.DegToRad(Mathf.Lerp(MeteorMinDipDegrees, MeteorMaxDipDegrees, dipFraction ?? _skyRng.Randf()));
            var sign = leftward ?? _skyRng.Randf() < 0.5f ? -1f : 1f;
            var next = _camera.ProjectRayNormal(at + new Vector2(sign * Mathf.Cos(dip), Mathf.Sin(dip)) * 40f);
            var along = next - from * next.Dot(from);
            if (along.LengthSquared() < 1e-10f) continue;
            _meteorFrom = from;
            _meteorAlong = along.Normalized();
            _meteorAge = 0;
            MeteorsShown++;
            return true;
        }

        return false;
    }

    /// <summary>[direct] Makes the next random shooting star due now (probes: it must not show in the overview or just after a landing).</summary>
    public void MeteorDueNow() => _nextMeteorIn = 0.001f;
}
