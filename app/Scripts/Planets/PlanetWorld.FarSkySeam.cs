using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>How many far bodies the far layer holds now (AD-107): laid out (candidates), drawn as globes, drawn as clusters, and folded into clusters.</summary>
/// <param name="Laid">Bodies of the surface layout not composed in this sky (the far layer's candidates).</param>
/// <param name="Globes">Drawn individually this frame.</param>
/// <param name="Clusters">Cluster hazes drawn this frame.</param>
/// <param name="Folded">Bodies represented by a cluster rather than drawn.</param>
public readonly record struct FarSkyCounts(int Laid, int Globes, int Clusters, int Folded);

/// <summary>
/// Slice U's seam (AD-107, the discovered universe in the surface's sky): what the frame, picking, travel and the overview ask
/// of the far layer, and the hooks that tell it what happened. Slice F (foundation) wrote this file with stubs (an empty far
/// layer); slice U (universe in the sky) owns it and implements it, with the drawing in PlanetWorld.FarSky.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge; a change of signature goes through the
/// integrator): main thread only; <see cref="UpdateFarSky"/> runs once a frame in <c>Tick</c> right after the composed sky is
/// placed, so everything read later in the frame (picking, labels, flights) sees this frame's far layer; positions are in the
/// occupied world's frame (Godot global coordinates on the surface); a far body that is not drawn has no centre and is no
/// candidate; nothing here moves a composed body or the ground.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>
    /// Once a frame from <c>Tick</c>, after <c>UpdateCelestialSky</c> (also while a flight is in progress and in the overview,
    /// where it should do nothing visible). <paramref name="dt"/> is the frame's seconds; surface motion reads
    /// <see cref="SurfaceNow"/>. [stub: nothing]
    /// </summary>
    private void UpdateFarSky(float dt)
    {
    }

    /// <summary>
    /// The far bodies and clusters drawn this frame as seen from <paramref name="camera"/>, with screen centre, drawn radius,
    /// depth, occlusion (<see cref="SkyOcclusion"/>) and fade: the input of the pick rule, labels and focus. [stub: none]
    /// </summary>
    public IReadOnlyList<SkyCandidate> FarCandidates(Camera3D camera) => [];

    /// <summary>
    /// Where the far body (or the cluster standing for it) that leads to <paramref name="folderId"/> is drawn now, in the
    /// occupied world's frame; false when the far layer does not draw it. Used by the wind-up's camera and Face (F).
    /// [stub: false]
    /// </summary>
    public bool FarCentre(int folderId, out Godot.Vector3 at)
    {
        at = default;
        return false;
    }

    /// <summary>
    /// The ids the far layer must keep drawn whatever its level of detail and budget decide (selected, hovered, focused, a
    /// trip's destination): replaces the previous set. A pinned body never vanishes under the pointer (LSKY-13). [stub: nothing]
    /// </summary>
    public void FarPin(IReadOnlyCollection<int> folderIds)
    {
    }

    /// <summary>The far layer's counts now (probes, the stalls log). [stub: zeros]</summary>
    public FarSkyCounts FarCounts => default;

    /// <summary>Called by <c>OpenUniverse</c> once the overview exists (its first frame already shows it). [stub: nothing]</summary>
    private void OnOverviewOpened()
    {
    }

    /// <summary>Called by <c>CloseUniverse</c> after the overview is gone (the surface is shown from this frame on). [stub: nothing]</summary>
    private void OnOverviewClosed()
    {
    }

    /// <summary>
    /// Called by <c>StartFlight</c> at the release: towards <paramref name="targetId"/>, by a flight to a neighbour or, with
    /// <paramref name="warp"/>, a warp to a world not in this sky. [stub: nothing]
    /// </summary>
    private void OnFlightReleased(int targetId, bool warp)
    {
    }

    /// <summary>Called at the end of building the world you stand on (see <see cref="SkyArrival"/>): a new far layout may be queued. [stub: nothing]</summary>
    private void OnFarSkyArrived(int folderId, SkyArrival how)
    {
    }

    /// <summary>Slice U's part of the probe state's <c>"sky"</c> object: empty, or <c>,"key":value…</c> (a leading comma). [stub: empty]</summary>
    private string FarSkyStateJson() => "";
}
