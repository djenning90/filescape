using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Slice M's seam (AD-107, the living surface sky): the hooks through which travel, the overview and arrivals tell the surface
/// sky's motion what happened, and its part of the probe state. Slice F (foundation) wrote this file with stubs; slice M
/// (motion and spin) filled the bodies here, beside the motion itself (PlanetWorld.CelestialSky), so the frozen hook
/// signatures stay in one place.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge; a change of signature goes through the
/// integrator): each hook is called on the main thread at the place named below, once per event; a hook never reads the
/// clock itself (it uses <see cref="SurfaceNow"/>) and never moves the ground you stand on. <see cref="SkyApproachTarget"/> is
/// state, not an event: it is authoritative for "this world is being approached", also after a cancelled departure.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>
    /// The folder a departure in progress is heading for (from <c>Depart</c> to <c>Land</c> or the warp's arrival; −1
    /// otherwise). The decorative time of the world approached eases to zero while this names it (design 2.3).
    /// </summary>
    public int SkyApproachTarget => _transfer is { } tr ? tr.Change?.To ?? tr.LaunchTarget : -1;

    /// <summary>
    /// Called by <c>Land</c> right after the camera is re-expressed and before the new world is built: <paramref name="inv"/>
    /// is the inverse of the target's node transform (it carries the target's scale). The sky orientation must be re-expressed
    /// by its rotation so the backdrop shows no jump at touchdown (LSKY-10). The pole is carried with it; the next frame's
    /// <c>UpdateCelestialSky</c> gives the new world's pole (towards the world you came from, or the root's), which only
    /// changes the axis from then on.
    /// </summary>
    private void OnSkyLanded(Transform3D inv)
    {
        var q = inv.Basis.Orthonormalized().GetRotationQuaternion();
        Sky.Reexpress(new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
        // The backdrop was written at the top of this frame's Tick with the orientation before the landing; this frame renders
        // the camera already re-expressed, so the shader must get the re-expressed orientation now (review: one frame of the
        // stars turned wrongly at every touchdown). ApplyAtmosphere writes it again into the new world's environment.
        WriteSkyOrientation();
    }

    /// <summary>
    /// Called by <c>Depart</c> once the transfer exists, before any run or wind-up: a departure towards
    /// <paramref name="targetId"/> begins (it may still be cancelled; see <see cref="SkyApproachTarget"/>). Nothing to do
    /// here: the target's decorative time eases to zero from the next frame because <see cref="SkyApproachTarget"/> names it,
    /// and a cancelled departure lets it run again the same way. Logged for the frame diagnosis.
    /// </summary>
    private void OnDepartureBegins(int targetId) => FrameDiag.Note(System.FormattableString.Invariant($"sky: approach {targetId}, its decorative factor {Decorative.Read(targetId).Factor:0.00}"));

    /// <summary>
    /// Called at the end of building the world you stand on (after its neighbours are seated): see <see cref="SkyArrival"/>
    /// for what happened. A fresh orientation may be chosen only for <see cref="SkyArrival.Warped"/> and
    /// <see cref="SkyArrival.Fresh"/> (nothing of the sky is visible then).
    /// <para>
    /// The world you now stand on is frozen at once (<see cref="DecorativeClocks.Occupy"/>), however you came: after a warp
    /// or a direct arrival nothing of it was seen moving; after a landing it is usually still already (it was approached), but
    /// not when surface time stood during the approach (Off, the window in the background), and the world above must not
    /// roll or slide for a second when the clock resumes (LSKY-7). The orientation is kept as it is (it is arbitrary in a new world's frame, and keeping it
    /// costs nothing); choosing its roll so the far layer's densest part stands above the horizon is the far layer's (slice U)
    /// and is not done here. The belt's freedom to turn is decided against the world above as now drawn.
    /// </para>
    /// </summary>
    private void OnSkyMotionArrived(int folderId, SkyArrival how)
    {
        var motion = _parent?.Seat is { Inverse: true } up ? up.Motion : default;
        Decorative.Occupy(folderId, motion.DriftPhaseRadians, spin: motion.SpinPhaseRadians); // still at once, however you came
        DecideCurrentBelt();
    }

    /// <summary>Slice M's part of the probe state's <c>"sky"</c> object: the day rate, the world approached, the worlds with a decorative time, the current world's decorative factor and its belt (a leading comma).</summary>
    private string SkyMotionStateJson()
    {
        var here = _current == null ? default : Decorative.Read(_current.FolderId);
        var (turns, belt) = CurrentBelt;
        return System.FormattableString.Invariant(
            $",\"day\":{SkyDayDegreesPerMinute:0.###},\"approach\":{SkyApproachTarget},\"decorative\":{Decorative.Count},\"hereFactor\":{here.Factor:0.###},\"beltTurns\":{(turns ? "true" : "false")},\"belt\":{belt:0.#####}");
    }
}
