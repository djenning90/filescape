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
/// of the far layer, and the hooks that tell it what happened. Slice F (foundation) wrote this file with stubs; slice U
/// (universe in the sky) owns it and implements it here, with the job, the drawing and the fades in PlanetWorld.FarSky.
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
    /// where it draws nothing). <paramref name="dt"/> is the frame's seconds; far orbits and spin read <see cref="SurfaceNow"/>.
    /// </summary>
    private void UpdateFarSky(float dt)
    {
        if (!_active) return;
        UpdateFarSkyNow(dt);
    }

    /// <summary>
    /// The far bodies and clusters drawn this frame as seen from <paramref name="camera"/>, with screen centre, drawn radius,
    /// depth, occlusion (<see cref="SkyOcclusion"/> against the ground, the world above, the crown and the larger belt moons)
    /// and fade: the input of the pick rule, labels and focus. Bodies behind the camera or off the screen (beyond their drawn
    /// radius) and the diagnostic population are left out (after its projection and occlusion, so it costs what a real one does).
    /// </summary>
    public IReadOnlyList<SkyCandidate> FarCandidates(Camera3D camera)
    {
        if (_farDrawn.Count == 0) return [];
        var list = new List<SkyCandidate>(_farDrawn.Count);
        var eye = camera.GlobalPosition;
        var view = camera.GetViewport().GetVisibleRect().Size;
        var spheres = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_farOccluders);
        foreach (var d in _farDrawn)
        {
            if (camera.IsPositionBehind(d.At)) continue;
            var screen = camera.UnprojectPosition(d.At);
            var margin = MathF.Max(d.Pixels, CelestialTuning.Surface.Interaction.PickMinPixels);
            if (screen.X < -margin || screen.Y < -margin || screen.X > view.X + margin || screen.Y > view.Y + margin) continue;
            var occluded = SkyOcclusion.Hidden(Nv(eye), Nv(d.At), spheres);
            // The diagnostic population pays the same per-body cost as a real one (the stress figures of LSKY-22 include the
            // pick and label path; review) but is never a candidate: it leads nowhere.
            if (d.Id >= FarStressIdBase) continue;
            list.Add(new SkyCandidate(d.Id, d.Kind, Nv2(screen), d.Pixels, eye.DistanceTo(d.At), occluded, d.Fade));
        }

        return list;
    }

    /// <summary>
    /// Where the far body (or the cluster standing for it) that leads to <paramref name="folderId"/> is drawn now, in the
    /// occupied world's frame; false when the far layer does not draw it (not a member, folded into no drawn cluster, its
    /// anchor not in the sky, or the layer hidden). Used by the wind-up's camera and Face (F). Worked out for any direction,
    /// in view or not.
    /// </summary>
    public bool FarCentre(int folderId, out Godot.Vector3 at)
    {
        at = default;
        if (_farLayer is not { } layer || folderId >= FarStressIdBase || _current == null || UniverseOpen || FarHiddenForProbe) return false;
        if (!layer.Index.TryGetValue(folderId, out var i) || layer.Group[i] < 0) return false;
        if (!layer.Lod.Accepted[i] && !_farPinned.Contains(folderId) && _farFades.Fade(folderId) <= 0f)
        {
            var root = layer.Lod.ClusterOf[i];
            if (root < 0) return false;
            i = root;
        }

        if (layer.Group[i] < 0 || layer.Group[i] >= _farFrameUsable.Length || !_farFrameUsable[layer.Group[i]]) return false;
        var (dir, _) = FarDirection(layer, i);
        at = _farEye + Gd(dir) * FarTuning.Shell.Value;
        return true;
    }

    /// <summary>
    /// The ids the far layer must keep drawn whatever its level of detail and budget decide (selected, hovered, focused, a
    /// trip's destination): replaces the previous set. A pinned body is drawn at once and never vanishes under the pointer
    /// (LSKY-13); an unpinned one that the level of detail folds fades out.
    /// </summary>
    public void FarPin(IReadOnlyCollection<int> folderIds)
    {
        if (_farPinned.SetEquals(folderIds)) return;
        _farPinned.Clear();
        foreach (var id in folderIds) _farPinned.Add(id);
        if (_farLayer is not { } layer) return;
        _farFades.Want(FarShownIds(layer));
        RebuildFarDrawList();
    }

    /// <summary>The far layer's counts now (probes, the stalls log): laid out and not composed, globes and hazes drawn this frame, bodies folded into drawn clusters.</summary>
    public FarSkyCounts FarCounts => _farLayer is { } l ? new FarSkyCounts(l.Members, _farGlobesDrawn, _farHazesDrawn, l.Lod.Folded) : default;

    /// <summary>
    /// Called by <c>Refresh</c> (the show-hidden toggle): the far layer was laid out under the old visibility rule, and an
    /// append-only merge would keep every body it holds, so it is placed afresh (it fades out and in again), and a job in
    /// flight under the old rule is discarded (review: hidden folders stayed drawn, named and reachable in the sky).
    /// </summary>
    private void OnVisibilityRuleChanged()
    {
        if (_farLayer == null && _farTask == null) return;
        _farGeneration++;
        _farFullWanted = true;
        _farMergeWanted = _farRedecideWanted = false;
        FarRuleReplaces++;
    }

    /// <summary>Far layers placed afresh because the visibility rule changed (probes).</summary>
    public int FarRuleReplaces { get; private set; }

    /// <summary>Called by <c>OpenUniverse</c> once the overview exists: the far layer hides (it draws nothing in the overview) and starts no job.</summary>
    private void OnOverviewOpened()
    {
        if (_farNode != null) _farNode.Visible = false;
    }

    /// <summary>Called by <c>CloseUniverse</c> after the overview is gone: an append-only merge of what was discovered meanwhile (no re-place, so the sky is as it was left).</summary>
    private void OnOverviewClosed()
    {
        if (_farLayer != null) _farMergeWanted = true;
    }

    /// <summary>
    /// Called by <c>StartFlight</c> at the release (a flight to a neighbour, or a warp): the far layer fades out over
    /// <see cref="FarSkyTuning.FlightFadeOut"/>; the destination's layer is placed after touchdown (<see cref="OnFarSkyArrived"/>).
    /// </summary>
    private void OnFlightReleased(int targetId, bool warp)
    {
        _farLayerShown = false;
    }

    /// <summary>
    /// Called at the end of building the world you stand on: a landing, a warp or a direct arrival drops the old layer (it
    /// belongs to another world's frame) and asks for a full re-place, which fades in when ready; a recompose changes nothing
    /// here (a change of the composed sky is noticed by the next frame's pump, which re-places).
    /// </summary>
    private void OnFarSkyArrived(int folderId, SkyArrival how)
    {
        if (how == SkyArrival.Recomposed) return;
        _farGeneration++;
        _farLayer = null;
        _farFades.Reset([]);
        _farHazeFades.Reset([]);
        _farDrawList.Clear();
        _farLayerFade = 0f;
        _farLayerShown = true;
        _farReplacing = false;
        _farFullWanted = true;
        _farMergeWanted = _farRedecideWanted = false;
        if (_farNode != null) _farNode.Visible = false;
    }

    /// <summary>Slice U's part of the probe state's <c>"sky"</c> object: <c>,"far":{laid, globes, clusters, folded, accepted, fade, jobs, lastJobMs, ready}</c>.</summary>
    private string FarSkyStateJson()
    {
        var c = FarCounts;
        return System.FormattableString.Invariant(
            $",\"far\":{{\"laid\":{c.Laid},\"globes\":{c.Globes},\"clusters\":{c.Clusters},\"folded\":{c.Folded},\"accepted\":{FarAccepted},\"fade\":{_farLayerFade:0.###},\"jobs\":{FarJobs},\"lastJobMs\":{FarLastJobMs:0.#},\"ready\":{(FarReady ? "true" : "false")}}}");
    }

    private static System.Numerics.Vector2 Nv2(Godot.Vector2 v) => new(v.X, v.Y);
}
