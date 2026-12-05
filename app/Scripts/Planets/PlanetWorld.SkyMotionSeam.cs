using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Slice M's seam (AD-107, the living surface sky): the hooks through which travel, the overview and arrivals tell the surface
/// sky's motion what happened, and its part of the probe state. Slice F (foundation) wrote this file with stubs that change
/// nothing visible; slice M (motion and spin) owns it and fills the bodies (it may move them into PlanetWorld.CelestialSky).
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
    /// by its rotation so the backdrop shows no jump at touchdown (LSKY-10). [stub: re-expresses <see cref="Sky"/>, which
    /// nothing draws yet]
    /// </summary>
    private void OnSkyLanded(Transform3D inv)
    {
        var q = inv.Basis.Orthonormalized().GetRotationQuaternion();
        Sky.Reexpress(new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
    }

    /// <summary>
    /// Called by <c>Depart</c> once the transfer exists, before any run or wind-up: a departure towards
    /// <paramref name="targetId"/> begins (it may still be cancelled; see <see cref="SkyApproachTarget"/>). [stub: nothing]
    /// </summary>
    private void OnDepartureBegins(int targetId)
    {
    }

    /// <summary>
    /// Called at the end of building the world you stand on (after its neighbours are seated): see <see cref="SkyArrival"/>
    /// for what happened. A fresh orientation may be chosen only for <see cref="SkyArrival.Warped"/> and
    /// <see cref="SkyArrival.Fresh"/> (nothing of the sky is visible then). [stub: nothing]
    /// </summary>
    private void OnSkyMotionArrived(int folderId, SkyArrival how)
    {
    }

    /// <summary>Slice M's part of the probe state's <c>"sky"</c> object: empty, or <c>,"key":value…</c> (a leading comma). [stub: empty]</summary>
    private string SkyMotionStateJson() => "";
}
