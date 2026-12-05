using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App.Planets;

/// <summary>
/// The discovered universe in the surface's sky (AD-107, LSKY-11..14; design 2.6): the far layer's worker job, its MultiMeshes,
/// and its per-frame mapping, culling and fades. The overview's discovered universe (<see cref="OverviewAttention.SurfaceLayout(FsTree, Func{FsNode, bool}?, int, IReadOnlySet{int}?, int)"/>,
/// the same data and budget) is drawn on a shell <see cref="FarSkyTuning.Shell"/> from the camera at true angular size: each
/// crown world carries a halo of its own descendants, the world above a halo of everything beyond (wheeling with the sky's
/// orientation <see cref="Sky"/>), and the belt plane the occupied world's omitted children. The seam
/// (<see cref="PlanetWorld"/>.FarSkySeam) is what the rest of the game asks of it.
/// <para>
/// Why a worker: the layout costs 42–115 ms at the Vast root; a <see cref="FarSkyLayer"/> is built off the main thread under
/// the tree's read lease (Main defers scan batches meanwhile, as for <see cref="BackgroundComposer"/>), and the main thread
/// only swaps it in and draws. Why append-only: a relayout seen from inside moves worlds by tens of degrees, so within a visit a
/// layer is only ever merged into (<see cref="FarSkyContinuity"/>), and a full re-place happens only while the layer is hidden
/// (an arrival, a warp, a recompose that changed the composed sky).
/// </para>
/// <para>
/// What a change must preserve: nothing here moves a composed body, the ground or the camera; the far layer draws nothing in
/// the overview and nothing for the world you stand on, its crown, belt or the world above; a frame's far placement is made
/// in <see cref="UpdateFarSky"/> (once, in Tick) so picking, labels and screenshots read one instant; per-frame work is
/// linear in the drawn bodies plus one composition of the layer (skipped when the far orbits are off); a job never runs
/// while a transfer is under way or the overview is open; the diagnostic population (<c>--test-sky-population=N</c>) is never
/// offered to picking or travel.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>A far body or haze whose fade is below this is not drawn at all.</summary>
    private const float FarLiveFadeMin = 0.002f;

    /// <summary>A cluster haze is drawn at least this radius, pixels: a speck of a haze would read as one more star.</summary>
    private const float FarClusterMinPixels = 6f;

    /// <summary>…and at most this radius, pixels, so a large folded family never veils the nebula (36 px read as a crowd of bubbles at the Vast root, first stills 2026-12-04).</summary>
    private const float FarClusterMaxPixels = 24f;

    /// <summary>A cluster haze's opacity: base, growth per tenfold more members, and cap (dimmer than the overview's 0.10/0.06/0.26: it sits over the nebula).</summary>
    private const float FarHazeBaseAlpha = 0.08f, FarHazeAlphaPerDecade = 0.05f, FarHazeMaxAlpha = 0.2f;

    /// <summary>A ghost's colour (a folder known only by name), as the overview's ghosts: pale and faint.</summary>
    private static readonly Color FarGhostColor = new(0.7f, 0.72f, 0.95f);

    /// <summary>A ghost's brightness share on top of the size ramp: known only by name, so dimmer than a listed world.</summary>
    private const float FarGhostBrightness = 0.55f;

    /// <summary>The cluster haze's tint (the overview's haze colour).</summary>
    private static readonly Color FarHazeTint = new(0.75f, 0.82f, 1f);

    /// <summary>Synthetic ids of the diagnostic population start here: far above any tree's ids, never a folder.</summary>
    private const int FarStressIdBase = 1 << 29;

    /// <summary>The diagnostic population's root hangs this far from the world you stand on, overview metres (inside it, as at the Vast root, so the level of detail and the caps are exercised).</summary>
    private const float StressOffsetMetres = 40f;

    /// <summary>Segments of a far globe's sphere (radial × rings ≈ 100 triangles): a globe is at most 48 px across.</summary>
    private const int FarGlobeRadialSegments = 10, FarGlobeRings = 5;

    private FarSkyTuning FarTuning => CelestialTuning.Surface.Far;

    private Node3D? _farNode;
    private LiveMultiMesh? _farGlobes, _farHazes;

    /// <summary>The visit's layer (null: none yet) and the job building the next one.</summary>
    private FarSkyLayer? _farLayer;
    private Task<(FarSkyLayer Layer, Color[] Base, Color[] Custom, List<UniverseBody>? Stress, int StressAnchor)>? _farTask;
    private int _farTaskGeneration;

    /// <summary>Bumped by every arrival and new tree: a job started under an older generation is dropped when collected.</summary>
    private int _farGeneration;
    private FsTree? _farTree;

    /// <summary>Wanted jobs: a full re-place (arrival), an append-only merge (discovery, the overview closed), a new level of detail (the view's scale changed).</summary>
    private bool _farFullWanted, _farMergeWanted, _farRedecideWanted;
    private TimeSpan _farLastMergeAt;

    /// <summary>The layer's fade (0 hidden … 1 shown) and where it is heading; separate from each body's own fade.</summary>
    private float _farLayerFade;
    private bool _farLayerShown = true;

    /// <summary>A full re-place is wanted or under way: the layer stays hidden (fading out) until the new one is applied.</summary>
    private bool _farReplacing;

    private readonly FarSkyFades _farFades = new();

    /// <summary>The cluster hazes as drawn: each fades in and out and eases its size on its own (review: drawn straight from the decision, they popped at every merge).</summary>
    private readonly FarHazeFades _farHazeFades = new();

    /// <summary>A layer's decided hazes as the haze fades take them: root folder id, members, spread (radians).</summary>
    private static IEnumerable<(int RootId, int Members, float Spread)> HazesOf(FarSkyLayer layer) =>
        layer.Lod.Clusters.Select(c => (layer.Bodies[c.Root].NodeId, c.Members, c.ExtentRadians));
    private readonly HashSet<int> _farPinned = [];

    /// <summary>The bodies drawn or fading (indices into the layer): accepted, pinned members, and those fading out.</summary>
    private readonly List<int> _farDrawList = [];
    private Color[] _farBase = [], _farCustom = [];

    /// <summary>The colours of the layer just collected (made on the worker), taken with it.</summary>
    private Color[] _farNextBase = [], _farNextCustom = [];
    private NVector3[] _farPlaces = [];

    /// <summary>The Beyond halo's reference in sky coordinates (fixed at the layer's arrival, turned with the sky by O).</summary>
    private NVector3 _farBeyondSkyRef = NVector3.UnitX;

    /// <summary>The Own group's rotation (the occupied world's overview ring normal onto its belt's normal), fixed per layer.</summary>
    private NQuaternion _farOwnRotation = NQuaternion.Identity;

    /// <summary>This frame's group frames, camera, scale and drawn entries (read by picking, FarCentre and probes in the same frame).</summary>
    private FarGroupFrame[] _farFrames = [];
    private bool[] _farFrameUsable = [];
    private Vector3 _farEye;
    private float _farPixelsPerRadian = 749f;
    private readonly List<FarDrawn> _farDrawn = [];
    private readonly Dictionary<int, int> _farDrawnIndex = [];
    private readonly List<SkySphere> _farOccluders = [];
    private int _farGlobesDrawn, _farHazesDrawn;

    /// <summary>The diagnostic population (<c>--test-sky-population=N</c>, 0: none) and its synthetic bodies, made once per visit.</summary>
    private int _farStressPopulation = -1;
    private List<UniverseBody>? _farStressBodies;
    private int _farStressParent = int.MinValue;

    /// <summary>One far body or haze drawn this frame: its id, kind, where (the occupied planet's frame), drawn radius (pixels) and fade.</summary>
    private readonly record struct FarDrawn(int Id, SkyCandidateKind Kind, Vector3 At, float Pixels, float Fade);

    /// <summary>Far-layer jobs collected, the last one's worker time, whether a cap was reached (probes, the log).</summary>
    public int FarJobs { get; private set; }

    public double FarLastJobMs { get; private set; }

    /// <summary>The layer is ready and fully faded in.</summary>
    public bool FarReady => _farLayer != null && _farLayerFade >= 0.999f && _farTask == null && !_farFullWanted;

    /// <summary>Bodies the level of detail draws one by one in the whole sky (not only in view): LSKY-12's count.</summary>
    public int FarAccepted => _farLayer?.Lod.Globes ?? 0;

    /// <summary>[probe] Hides the far layer's drawing (picking too), for a before/after still of the nebula.</summary>
    public bool FarHiddenForProbe { get; set; }

    /// <summary>[direct] Asks for an append-only merge now (probes: discovery without waiting for the interval).</summary>
    public void FarRelayoutNowForProbe() => _farMergeWanted = true;

    /// <summary>
    /// [probe] The first far globe's instance transform as uploaded for drawing (read back from its buffer, not worked out
    /// again; LSKY-17: a screenshot is one instant), or null when no globe is drawn. The buffer is rewritten only by the
    /// frame's far update, so while a capture holds play it keeps the captured frame's bits.
    /// </summary>
    public Transform3D? FarGlobeInstanceForProbe()
    {
        if (_farGlobes is not { Live: > 0 } g || _farNode is not { Visible: true }) return null;
        var b = g.Buffer;
        return new Transform3D(new Basis(new Vector3(b[0], b[4], b[8]), new Vector3(b[1], b[5], b[9]), new Vector3(b[2], b[6], b[10])), new Vector3(b[3], b[7], b[11]));
    }

    /// <summary>[probe] This frame's drawn far bodies (not hazes): id, drawn radius px, true angular radius px (unclamped), place.</summary>
    public IEnumerable<(int Id, float Pixels, float TruePixels, Vector3 At)> FarDrawnSample()
    {
        if (_farLayer is not { } layer) yield break;
        foreach (var d in _farDrawn)
        {
            if (d.Kind != SkyCandidateKind.Far || !layer.Index.TryGetValue(d.Id, out var i)) continue;
            var truePx = FarSky.AngularRadius(layer.Bodies[i].Radius, _farPlaces.Length > i ? _farPlaces[i].Length() : layer.Places[i].Length()) * _farPixelsPerRadian;
            yield return (d.Id, d.Pixels, truePx, d.At);
        }
    }

    /// <summary>
    /// [probe] How many far bodies a surface layout made now (on the main thread, by the same rules as the job) would give, and
    /// whether the layer can be compared with it exactly (a full re-place made from the tree as it is now).
    /// </summary>
    public (int Expected, bool Exact) FarExpectedMembersForProbe()
    {
        if (_s.Tree is not { } tree || _current == null || _farLayer is not { } layer) return (0, false);
        var onTheWay = new HashSet<int>();
        for (var a = _current.FolderId; a >= 0 && tree.Contains(a); a = tree[a].ParentId) onTheWay.Add(a);
        var layout = Attention.SurfaceLayout(tree, n => _s.IsVisible(n) || onTheWay.Contains(n.Id), tree.Root.Id, onTheWay, _current.FolderId);
        var scene = FarSceneNow(tree);
        var expected = layout.Count(b => !scene.Composed(b.NodeId) && (scene.Parent >= 0 || IsBelow(tree, b.NodeId, scene.Occupied)));
        return (expected, layer.FullReplace && layer.TreeVersion == tree.Version);

        static bool IsBelow(FsTree t, int id, int ancestor)
        {
            for (var a = id; a >= 0; a = t[a].ParentId)
            {
                if (a == ancestor) return true;
            }

            return false;
        }
    }

    /// <summary>[probe] The ids the composed sky draws now (never far candidates).</summary>
    public HashSet<int> FarComposedIdsForProbe()
    {
        if (_s.Tree is not { } tree || _current == null) return [];
        var scene = FarSceneNow(tree);
        return [.. scene.Crown, .. scene.Belt, scene.Occupied, scene.Parent];
    }

    /// <summary>The diagnostic population in force (0: none).</summary>
    public int FarStressPopulation => StressPopulation();

    // ------------------------------------------------------------------ the frame

    /// <summary>The main-thread milliseconds of the last frame's far layer (collect, start, map, cull and write): probes' measurements.</summary>
    public double FarUpdateMs { get; private set; }

    /// <summary>The frame's far layer, timed (see <see cref="UpdateFarSkyTimed"/>).</summary>
    private void UpdateFarSkyNow(float dt)
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        UpdateFarSkyTimed(dt);
        FarUpdateMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    /// <summary>The frame's far layer: collects and starts jobs, then maps, culls and draws (see the class summary).</summary>
    private void UpdateFarSkyTimed(float dt)
    {
        var tree = _s.Tree;
        if (!ReferenceEquals(tree, _farTree))
        {
            DropFarLayer();
            _farTree = tree;
        }

        _farPixelsPerRadian = GetViewport().GetVisibleRect().Size.Y / (2f * MathF.Tan(Mathf.DegToRad(_camera.Fov) / 2f));
        if (_current != null) EnsureFarNodes(); // once, with the first world (its shader load is not part of taking a layer in)
        PumpFarSky(tree);
        _farDrawn.Clear();
        _farDrawnIndex.Clear();
        _farGlobesDrawn = _farHazesDrawn = 0;
        var shown = _farLayer != null && _current != null && !UniverseOpen && !FarHiddenForProbe && tree != null;
        // The layer fades towards shown unless a flight's release is fading it out or a re-place is waiting.
        var target = shown && _farLayerShown && !_farReplacing && !_farFullWanted ? 1f : 0f;
        var rate = 1f / MathF.Max(1e-3f, (float)(target > _farLayerFade ? FarTuning.FadeIn : FarTuning.FlightFadeOut).TotalSeconds);
        _farLayerFade = target > _farLayerFade ? MathF.Min(target, _farLayerFade + rate * dt) : MathF.Max(target, _farLayerFade - rate * dt);
        _farFades.Advance(Core.Units.Durations.FromSeconds(dt), _farPinned, FarTuning);
        _farHazeFades.Advance(Core.Units.Durations.FromSeconds(dt), FarTuning);
        if (!shown || _farLayerFade < FarLiveFadeMin)
        {
            if (_farNode != null) _farNode.Visible = false;
            return;
        }

        DrawFarSky(_farLayer!);
    }

    /// <summary>Collects a finished job, then starts the next wanted one when nothing holds it back.</summary>
    private void PumpFarSky(FsTree? tree)
    {
        if (_farTask is { IsCompleted: true } done)
        {
            _farTask = null;
            FarSkyLayer? made = null;
            try
            {
                var (layer, baseColors, customColors, stress, stressAnchor) = done.Result;
                made = layer;
                (_farNextBase, _farNextCustom) = (baseColors, customColors);
                if (stress != null) (_farStressBodies, _farStressParent) = (stress, stressAnchor); // kept for the visit's merges
            }
            catch (Exception e) { GD.PushWarning($"far layer job failed: {e.GetBaseException().Message}"); }
            if (made != null && _farTaskGeneration == _farGeneration && _current != null && made.Scene.Occupied == _current.FolderId) ApplyFarLayer(made);
        }

        if (_farTask != null || tree == null || tree.Count == 0 || _current == null || UniverseOpen || Busy || _s.AwaitingArrival) return;
        if (_farLayer == null && !_farFullWanted) _farFullWanted = true; // the first visit after start-up or a new tree
        var scene = FarSceneNow(tree);
        if (_farLayer != null && !_farFullWanted && !scene.SameBodies(_farLayer.Scene)) _farFullWanted = true; // the composed sky changed
        var t = FarTuning;
        if (!_farFullWanted && _farLayer != null)
        {
            if (_s.Now - _farLastMergeAt >= t.RelayoutInterval && _farLayer.TreeVersion != tree.Version) _farMergeWanted = true;
            var scale = _farPixelsPerRadian / MathF.Max(1f, _farLayer.PixelsPerRadian);
            if (MathF.Abs(scale - 1f) > t.RedecideScaleShare) _farRedecideWanted = true;
        }

        if (!_farFullWanted && !_farMergeWanted && !_farRedecideWanted) return;
        StartFarJob(tree, scene, full: _farFullWanted, reuseLayout: !_farFullWanted && !_farMergeWanted);
    }

    /// <summary>Captures everything a job needs on the main thread and starts it on a worker under the tree's read lease.</summary>
    private void StartFarJob(FsTree tree, FarSkyScene scene, bool full, bool reuseLayout)
    {
        var onTheWay = new HashSet<int>();
        for (var a = _current!.FolderId; a >= 0 && tree.Contains(a); a = tree[a].ParentId) onTheWay.Add(a);
        Func<FsNode, bool> visible = _s.IsVisible; // a pure rule over the node and one setting (as the composer's jobs use it)
        bool Visible(FsNode n) => visible(n) || onTheWay.Contains(n.Id);
        var job = new FarSkyJob
        {
            Tree = tree,
            Visible = Visible,
            Root = tree.Root.Id,
            OnTheWay = onTheWay,
            Attention = Attention.SurfaceAttention(_current.FolderId),
            Scene = scene,
            Previous = full ? null : _farLayer,
            ReuseLayout = reuseLayout && _farLayer != null,
            AnchorRadii = FarAnchorRadii(),
            PixelsPerRadian = _farPixelsPerRadian,
            Pinned = new HashSet<int>(_farPinned),
            FarSeconds = FarSeconds(),
            Motion = Celestial,
            Tuning = FarTuning,
        };
        var stress = StressPopulation();
        var stressAnchor = scene.Parent >= 0 ? scene.Parent : scene.Occupied;
        var stressKept = _farStressParent == stressAnchor ? _farStressBodies : null;
        var lookCache = new Dictionary<int, WorldLook>();
        job = job with
        {
            KeyOf = id => id >= FarStressIdBase ? "~stress/" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) : tree.FullPath(id),
            LookOf = b => b.NodeId >= FarStressIdBase ? StressLook(b.NodeId) : OverviewWorldLook.Of(tree, b.NodeId, visible),
        };
        var lease = tree.BeginBackgroundRead();
        _farTaskGeneration = _farGeneration;
        if (full) _farReplacing = true;
        _farFullWanted = _farMergeWanted = _farRedecideWanted = false;
        if (!full && !reuseLayout) _farLastMergeAt = _s.Now;
        _farTask = Task.Run(() =>
        {
            try
            {
                var j = job;
                if (stress > 0 && !j.ReuseLayout)
                {
                    // The diagnostic population is made here, on the worker (an in-memory tree and its layout: tens of ms).
                    var stressBodies = stressKept ?? StressBodies(stressAnchor, stress);
                    var layout = OverviewAttention.SurfaceLayout(tree, j.Visible, j.Root, j.OnTheWay, j.Attention!);
                    j = j with { Layout = layout.Concat(stressBodies).ToList() };
                    var built = FarSkyLayer.Build(j);
                    var (b, c) = FarColors(built);
                    return (built, b, c, stressBodies, stressAnchor);
                }

                var layer = FarSkyLayer.Build(j);
                var (baseColors, customColors) = FarColors(layer);
                return (layer, baseColors, customColors, (List<UniverseBody>?)null, stressAnchor);
            }
            finally
            {
                lease.Dispose(); // the tree may change again from here
            }
        });
    }

    /// <summary>Takes a finished layer: a full re-place shows it afresh (the layer fades in); a merge or a new level of detail only adds and folds.</summary>
    private void ApplyFarLayer(FarSkyLayer layer)
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        ApplyFarLayerNow(layer);
        FarLastApplyMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        FarLongestApplyMs = Math.Max(FarLongestApplyMs, FarLastApplyMs);
    }

    /// <summary>The main-thread milliseconds of the last far layer taken in, and the longest this session (LSKY-22's apply budget).</summary>
    public double FarLastApplyMs { get; private set; }

    public double FarLongestApplyMs { get; private set; }

    private void ApplyFarLayerNow(FarSkyLayer layer)
    {
        FarJobs++;
        FarLastJobMs = layer.Elapsed.TotalMilliseconds;
        FrameDiag.Note(FormattableString.Invariant($"far layer {(layer.FullReplace ? "placed" : "merged")}: {layer.Members} far, {layer.Lod.Globes} drawn, {layer.Lod.Clusters.Count} clusters, +{layer.Added.Count} ({layer.Deferred} deferred) in {FarLastJobMs:0}ms (worker)"));
        if (layer.Lod.GlobesCapped > 0 || layer.Lod.ClustersCapped > 0)
            GD.Print(FormattableString.Invariant($"far layer: budget reached, {layer.Lod.GlobesCapped} bodies folded by the globe cap, {layer.Lod.ClustersCapped} clusters by the cluster cap"));
        _farLayer = layer;
        _farPlaces = new NVector3[layer.Bodies.Count];
        Array.Copy(layer.Places, _farPlaces, layer.Places.Length);
        (_farBase, _farCustom) = (_farNextBase, _farNextCustom); // worked out on the worker with the layer

        if (layer.FullReplace)
        {
            _farFades.Reset(FarShownIds(layer));
            _farHazeFades.Reset(HazesOf(layer));
            _farLayerFade = 0f;
            _farLayerShown = true;
            _farReplacing = false;
            _farLastMergeAt = _s.Now;
            FarArrivalFrames(layer);
        }
        else
        {
            _farFades.Want(FarShownIds(layer));
            _farHazeFades.Want(HazesOf(layer));
        }

        RebuildFarDrawList();
    }

    /// <summary>What should be drawn one by one: the accepted bodies and every pinned member.</summary>
    private HashSet<int> FarShownIds(FarSkyLayer layer)
    {
        var shown = new HashSet<int>();
        for (var i = 0; i < layer.Bodies.Count; i++)
        {
            if (layer.Lod.Accepted[i]) shown.Add(layer.Bodies[i].NodeId);
        }

        foreach (var id in _farPinned)
        {
            if (layer.Member(id)) shown.Add(id);
        }

        return shown;
    }

    /// <summary>The draw list: every member that is shown (the fades know every wanted id) or still fading out.</summary>
    private void RebuildFarDrawList()
    {
        _farDrawList.Clear();
        if (_farLayer is not { } layer) return;
        foreach (var id in _farFades.Ids)
        {
            if (layer.Index.TryGetValue(id, out var i) && layer.Group[i] >= 0) _farDrawList.Add(i);
        }

        _farDrawList.Sort(); // layer order: parents before their children, the same order every frame
    }

    /// <summary>Every member's colours as the far shader takes them (on the worker: pure arithmetic on the layer's looks).</summary>
    private static (Color[] Base, Color[] Custom) FarColors(FarSkyLayer layer)
    {
        var n = layer.Bodies.Count;
        var baseColors = new Color[n];
        var custom = new Color[n];
        for (var i = 0; i < n; i++)
        {
            if (layer.Group[i] >= 0) (baseColors[i], custom[i]) = FarLookColors(layer.Looks[i], layer.Bodies[i].Discovery);
        }

        return (baseColors, custom);
    }

    /// <summary>At a full re-place: the Beyond halo's reference fixed in sky coordinates, and the Own group's rotation onto the belt.</summary>
    private void FarArrivalFrames(FarSkyLayer layer)
    {
        var o = Sky.Orientation;
        var up = Nv(_camera.GlobalPosition - GroundTransform.Origin);
        up = up.LengthSquared() > 0 ? NVector3.Normalize(up) : NVector3.UnitY;
        var anchor = _parent != null && GodotObject.IsInstanceValid(_parent.Node) ? NVector3.Normalize(Nv(_parent.Node.GlobalPosition - _camera.GlobalPosition)) : Sky.Pole;
        var e1 = FarSky.Across(anchor, up);
        _farBeyondSkyRef = NVector3.Transform(e1, NQuaternion.Conjugate(o));
        var ringNormal = layer.OccupiedIndex >= 0 ? layer.Bodies[layer.OccupiedIndex].OrbitNormal : NVector3.UnitY;
        _farOwnRotation = FarSky.ShortestRotation(ringNormal, BeltNormal());
    }

    /// <summary>The belt's plane normal in the occupied planet's frame, from two of its moons (up when there is no belt).</summary>
    private NVector3 BeltNormal()
    {
        if (_current == null) return NVector3.UnitY;
        var moons = _current.Comp.SkyBodies.Where(k => k.InBelt).ToList();
        if (moons.Count < 2) return NVector3.UnitY;
        var a = Nv(SkyPlaceNow(moons[0]));
        var b = Nv(SkyPlaceNow(moons[moons.Count / 4 > 0 ? moons.Count / 4 : 1]));
        var n = NVector3.Cross(a, b);
        if (n.LengthSquared() < 1e-8f) return NVector3.UnitY;
        n = NVector3.Normalize(n);
        return n.Y < 0 ? -n : n;
    }

    /// <summary>Maps, culls and writes every drawn far body and haze of this frame.</summary>
    private void DrawFarSky(FarSkyLayer layer)
    {
        var t = FarTuning;
        var cam = _camera;
        _farEye = cam.GlobalPosition;
        var eye = Nv(_farEye);
        var ground = Nv(GroundTransform.Origin);
        var up = NVector3.Normalize(eye - ground is var u && u.LengthSquared() > 0 ? u : NVector3.UnitY);
        var forward = Nv(-cam.GlobalBasis.Z);
        var coneCos = MathF.Cos(t.ViewCone.Value * MathF.PI / 180f);
        var ppr = _farPixelsPerRadian;
        var shell = t.Shell.Value;
        if (CelestialTuning.Surface.Motion.FarOrbitFactor > 0) layer.Compose(FarSeconds(), _farPlaces);
        BuildFarFrames(layer, eye, up);
        BuildFarOccluders();

        var motion = CelestialTuning.Surface.Motion;
        _farGlobes!.Begin();
        foreach (var i in _farDrawList)
        {
            var id = layer.Bodies[i].NodeId;
            var fade = _farFades.Fade(id) * _farLayerFade;
            if (fade < FarLiveFadeMin || !_farFrameUsable[layer.Group[i]]) continue;
            var (dir, angular) = FarDirection(layer, i);
            var pinned = _farPinned.Contains(id);
            var px = MathF.Min(t.MaxPixels, angular * ppr);
            if (pinned) px = MathF.Max(px, t.ResolvePixels);
            if (px <= 0f) continue;
            var elevation = NVector3.Dot(dir, up);
            if (layer.Groups[layer.Group[i]].Kind == FarGroupKind.Own && elevation < 0f) continue; // below the horizon
            if (NVector3.Dot(dir, forward) < coneCos) continue;
            var at = _farEye + Gd(dir) * shell;
            var r = shell * MathF.Tan(px / ppr);
            var ramp = Math.Clamp((px - t.ResolvePixels) / MathF.Max(1e-3f, t.FullBrightPixels - t.ResolvePixels), 0f, 1f);
            var brightness = Mathf.Lerp(t.FaintBrightnessShare, 1f, ramp) * Mathf.Lerp(t.HorizonDimShare, 1f, Math.Clamp(MathF.Asin(Math.Clamp(elevation, -1f, 1f)) / (t.HorizonFullElevation.Value * MathF.PI / 180f), 0f, 1f));
            var (sin, cos) = MathF.SinCos((float)FarSky.SpinRadians(id, SurfaceNow, motion.FarFastestSpin, motion.FarSlowestSpin));
            var o = _farGlobes.Next();
            var buf = _farGlobes.Buffer;
            LiveMultiMesh.WriteTransform(buf, o, new Vector3(r * cos, 0, -r * sin), new Vector3(0, r, 0), new Vector3(r * sin, 0, r * cos), at);
            var b = _farBase[i];
            var c = _farCustom[i];
            LiveMultiMesh.WriteColor(buf, o + 12, new Color(b.R * brightness, b.G * brightness, b.B * brightness, fade));
            LiveMultiMesh.WriteColor(buf, o + 16, new Color(c.R * brightness, c.G * brightness, c.B * brightness, c.A));
            _farDrawnIndex[id] = _farDrawn.Count;
            _farDrawn.Add(new FarDrawn(id, SkyCandidateKind.Far, at, px, fade));
            _farGlobesDrawn++;
        }

        _farGlobes.End();

        _farHazes!.Begin();
        foreach (var (rootId, haze) in _farHazeFades.Hazes)
        {
            // Each haze as its own fade has it (FarHazeFades): one dropped by the decision is drawn until it has faded out.
            if (!layer.Index.TryGetValue(rootId, out var i) || layer.Group[i] < 0 || !_farFrameUsable[layer.Group[i]]) continue;
            var fade = _farLayerFade * haze.Fade;
            var (dir, _) = FarDirection(layer, i);
            if (layer.Groups[layer.Group[i]].Kind == FarGroupKind.Own && NVector3.Dot(dir, up) < 0f) continue;
            if (NVector3.Dot(dir, forward) < coneCos) continue;
            var alpha = fade * MathF.Min(FarHazeMaxAlpha, FarHazeBaseAlpha + FarHazeAlphaPerDecade * MathF.Log10(1 + haze.Members));
            if (alpha < FarLiveFadeMin) continue;
            var px = Math.Clamp(haze.Spread * ppr, FarClusterMinPixels, FarClusterMaxPixels);
            var at = _farEye + Gd(dir) * shell;
            var r = shell * MathF.Tan(px / ppr);
            var o = _farHazes.Next();
            var buf = _farHazes.Buffer;
            LiveMultiMesh.WriteTransform(buf, o, new Vector3(r, 0, 0), new Vector3(0, r, 0), new Vector3(0, 0, r), at);
            LiveMultiMesh.WriteColor(buf, o + 12, new Color(FarHazeTint.R, FarHazeTint.G, FarHazeTint.B, alpha));
            LiveMultiMesh.WriteColor(buf, o + 16, new Color((uint)(rootId * 2654435761u) / (float)uint.MaxValue, 0, 0, 0));
            _farDrawnIndex.TryAdd(rootId, _farDrawn.Count); // a drawn globe keeps its own entry
            _farDrawn.Add(new FarDrawn(rootId, SkyCandidateKind.Cluster, at, px, fade));
            _farHazesDrawn++;
        }

        _farHazes.End();
        _farNode!.Visible = true;
    }

    /// <summary>A member's drawn direction and angular radius now, growing out of its parent's place while it is new.</summary>
    private (NVector3 Direction, float AngularRadius) FarDirection(FarSkyLayer layer, int i)
    {
        var (dir, angular) = layer.Drawn(i, _farPlaces, _farFrames[layer.Group[i]]);
        var grow = _farFades.Grow(layer.Bodies[i].NodeId);
        if (grow >= 1f) return (dir, angular);
        var p = layer.ParentIndex[i];
        var from = p >= 0 && layer.Group[p] == layer.Group[i] ? layer.Drawn(p, _farPlaces, _farFrames[layer.Group[p]]).Direction : _farFrames[layer.Group[i]].Anchor;
        var eased = grow * grow * (3 - 2 * grow);
        var mixed = NVector3.Lerp(from, dir, eased);
        return (mixed.LengthSquared() > 1e-8f ? NVector3.Normalize(mixed) : dir, angular * eased);
    }

    /// <summary>Each group's drawn frame this frame: its anchor as seen from the camera, the halo's start and its reference.</summary>
    private void BuildFarFrames(FarSkyLayer layer, NVector3 eye, NVector3 up)
    {
        if (_farFrames.Length != layer.Groups.Length)
        {
            _farFrames = new FarGroupFrame[layer.Groups.Length];
            _farFrameUsable = new bool[layer.Groups.Length];
        }

        var pole = Sky.Pole;
        var beyondRef = NVector3.Transform(_farBeyondSkyRef, Sky.Orientation);
        for (var g = 0; g < layer.Groups.Length; g++)
        {
            var gr = layer.Groups[g];
            if (gr.Kind == FarGroupKind.Own)
            {
                _farFrames[g] = new FarGroupFrame(up, FarSky.Across(up, NVector3.UnitX), 0f, _farOwnRotation);
                _farFrameUsable[g] = true;
                continue;
            }

            var body = gr.Kind == FarGroupKind.Beyond ? _parent : _children.GetValueOrDefault(gr.AnchorId);
            if (body == null || !GodotObject.IsInstanceValid(body.Node))
            {
                _farFrameUsable[g] = false;
                continue;
            }

            var (centre, radius) = DrawnSphere(body);
            var to = Nv(centre) - eye;
            var distance = to.Length();
            if (!(distance > 1e-3f))
            {
                _farFrameUsable[g] = false;
                continue;
            }

            var anchor = to / distance;
            var disc = FarSky.AnchorDisc(MathF.Asin(MathF.Min(1f, radius / distance)), FarTuning);
            var e1 = FarSky.Across(anchor, gr.Kind == FarGroupKind.Beyond ? beyondRef : pole);
            _farFrames[g] = new FarGroupFrame(anchor, e1, disc, NQuaternion.Identity);
            _farFrameUsable[g] = true;
        }
    }

    /// <summary>A composed body's drawn sphere: its centre and radius in the occupied planet's frame.</summary>
    private static (Vector3 Centre, float Radius) DrawnSphere(Body b)
    {
        var tr = b.Node.GlobalTransform;
        return (tr.Origin, b.Comp.Shape.Radius * tr.Basis.Scale.X);
    }

    /// <summary>Each halo anchor's drawn angular radius from the camera now (radians), for the next job's level of detail.</summary>
    private Dictionary<int, float> FarAnchorRadii()
    {
        var radii = new Dictionary<int, float>();
        var eye = _camera.GlobalPosition;
        foreach (var b in _children.Values.Append(_parent).OfType<Body>())
        {
            if (!GodotObject.IsInstanceValid(b.Node)) continue;
            var (c, r) = DrawnSphere(b);
            var d = eye.DistanceTo(c);
            radii[b.FolderId] = d > r ? MathF.Asin(r / d) : MathF.PI / 2;
        }

        return radii;
    }

    /// <summary>
    /// What stands between the camera and the far shell this frame (picking, labels and focus; LSKY-14): the ground, the world
    /// above, and the crown worlds and belt moons at the radii the pick's ray test gives them (<see cref="CrownPickScale"/>,
    /// <see cref="BeltMoonPickRadius"/>).
    /// </summary>
    private void BuildFarOccluders()
    {
        _farOccluders.Clear();
        if (_current == null) return;
        // The ground at its full radius, as the pick's own ray test (PickComposed's RayPlanet): a far body the ground hides from
        // the click is never offered as a candidate (integration found one 0.3 m inset let a body near the horizon be offered
        // that a click then could not reach).
        _farOccluders.Add(new SkySphere(Nv(GroundTransform.Origin), _current.Comp.Shape.Radius, _current.FolderId));
        // Every composed sphere as the pick's ray test sees it (PickComposed: crown worlds a little larger than drawn, every belt
        // moon at its generous pick radius), so a far body the pointer can never reach (the moon or world in front wins the
        // click) is never focused or named either (review: the two rules disagreed for belt moons and the crown's rim).
        foreach (var b in _children.Values.Append(_parent).OfType<Body>())
        {
            if (!GodotObject.IsInstanceValid(b.Node)) continue;
            var (c, r) = DrawnSphere(b);
            _farOccluders.Add(new SkySphere(Nv(c), b == _parent ? r : r * CrownPickScale, b.FolderId));
        }

        foreach (var moon in _current.Comp.SkyBodies)
        {
            if (moon.InBelt) _farOccluders.Add(new SkySphere(Nv(SkyPlaceNow(moon)), BeltMoonPickRadius(moon.Radius), moon.TargetId));
        }
    }

    /// <summary>The far layer's orbit time: surface seconds × the far orbit factor (0: still).</summary>
    private double FarSeconds() => SurfaceNow * Math.Max(0f, CelestialTuning.Surface.Motion.FarOrbitFactor);

    /// <summary>The composed sky now: the world you stand on, the world above, the crown and the belt (never far bodies).</summary>
    private FarSkyScene FarSceneNow(FsTree tree)
    {
        var comp = _current!.Comp;
        var crown = comp.SkyBodies.Where(k => !k.InBelt && !k.IsParent && k.TargetId >= 0).Select(k => k.TargetId);
        var belt = comp.SkyBodies.Where(k => k.InBelt && k.TargetId >= 0).Select(k => k.TargetId);
        var parent = tree.Contains(_current.FolderId) ? tree[_current.FolderId].ParentId : -1;
        return new FarSkyScene(_current.FolderId, parent, crown, belt);
    }

    /// <summary>The look's colours as the far shader takes them (see far_world.gdshader): base and (second, pattern code).</summary>
    private static (Color Base, Color Custom) FarLookColors(WorldLook? look, Discovery discovery)
    {
        if (look is not { } l) return (FarGhostColor * FarGhostBrightness, new Color(FarGhostColor.R * FarGhostBrightness, FarGhostColor.G * FarGhostBrightness, FarGhostColor.B * FarGhostBrightness, 0f));
        var baseColor = new Color(l.Base.X, l.Base.Y, l.Base.Z);
        var second = new Color(l.Second.X, l.Second.Y, l.Second.Z);
        if (discovery == Discovery.Partial)
        {
            baseColor = baseColor.Darkened(0.35f);
            second = second.Darkened(0.35f);
        }

        return (baseColor, new Color(second.R, second.G, second.B, ((int)l.Pattern + MathF.Min(l.Phase, 0.99f)) / 8f));
    }

    /// <summary>Makes the far layer's node and MultiMeshes once (one draw for the globes, one for the hazes).</summary>
    private void EnsureFarNodes()
    {
        if (_farNode != null && GodotObject.IsInstanceValid(_farNode)) return;
        _farNode = new Node3D { Name = "FarSky", Visible = false };
        AddChild(_farNode);
        var sphere = new SphereMesh { Radius = 1, Height = 2, RadialSegments = FarGlobeRadialSegments, Rings = FarGlobeRings };
        var globes = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = sphere };
        _farGlobes = new LiveMultiMesh(globes);
        _farNode.AddChild(new MultiMeshInstance3D
        {
            Name = "FarGlobes",
            Multimesh = globes,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/far_world.gdshader") },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16384f, // instances span the whole shell round the camera: never cull the batch by its own bounds
        });
        var hazes = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = new QuadMesh { Size = new Vector2(2, 2) } };
        _farHazes = new LiveMultiMesh(hazes);
        _farNode.AddChild(new MultiMeshInstance3D
        {
            Name = "FarHazes",
            Multimesh = hazes,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/far_haze.gdshader") },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16384f,
        });
    }

    /// <summary>Forgets the layer (a new tree): the next frame with a world asks for a full re-place.</summary>
    private void DropFarLayer()
    {
        _farGeneration++;
        _farLayer = null;
        _farFades.Reset([]);
        _farHazeFades.Reset([]);
        _farDrawList.Clear();
        _farLayerFade = 0f;
        _farReplacing = false;
        _farFullWanted = _farMergeWanted = _farRedecideWanted = false;
        _farStressBodies = null;
        _farStressParent = int.MinValue;
        if (_farNode != null) _farNode.Visible = false;
    }

    // ------------------------------------------------------------------ the diagnostic population (--test-sky-population=N)

    /// <summary><c>--test-sky-population=N</c> (diagnostic, AD-107 LSKY-22): N synthetic far bodies of the vast fixture's shape added to the layer (0: none).</summary>
    private int StressPopulation()
    {
        if (_farStressPopulation >= 0) return _farStressPopulation;
        _farStressPopulation = 0;
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            const string Key = "--test-sky-population=";
            if (a.StartsWith(Key, StringComparison.Ordinal) && int.TryParse(a[Key.Length..], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)) _farStressPopulation = Math.Max(0, n);
        }

        return _farStressPopulation;
    }

    /// <summary>
    /// The diagnostic population's bodies: an in-memory tree of the vast fixture's shape (regions, sectors, clusters, systems and
    /// moons, fan-out 6, twelve moons) cut at <paramref name="count"/> folders, laid out by the overview's layout and hung as a
    /// sibling of the world you stand on (under the world above; under it, as omitted children, at the tree's root). Synthetic
    /// ids from <see cref="FarStressIdBase"/>. Made on the far layer's worker, once per world above (the caller keeps it).
    /// </summary>
    private static List<UniverseBody> StressBodies(int anchor, int count)
    {
        var tree = new FsTree(new DataSourceInfo(DataOrigin.Synthetic, "synthetic://sky-population", "sky population"));
        var batch = new ScanBatch();
        batch.NewNodes.Add(new NodeRecord(0, -1, "Population", NodeKind.Directory, 0, 0, 0, null, null, null, 0, DirScanState.Complete));
        int[] fan = [16, 6, 6, 6, 12];
        var frontier = new List<int> { 0 };
        var next = 1;
        for (var level = 0; level < fan.Length && next <= count; level++)
        {
            var below = new List<int>();
            foreach (var p in frontier)
            {
                for (var k = 0; k < fan[level] && next <= count; k++)
                {
                    batch.NewNodes.Add(new NodeRecord(next, p, FormattableString.Invariant($"L{level}-{k:D2}"), NodeKind.Directory, 0, 0, 0, null, null, null, level + 1, DirScanState.Complete));
                    below.Add(next++);
                }
            }

            frontier = below;
        }

        tree.Apply(batch);
        var laid = UniverseLayout.Compute(tree, null, 0, null, new UniverseLayout.Attention { Foci = [new AttentionFocus(0, 0)], Budget = count + 1 });
        // Hung StressOffsetMetres beside the world you stand on, so you look at it from inside, as from the Vast root: near
        // systems resolve and far ones fold (a cost test of a full sky; shrinking it instead piled its worlds on each other).
        var offset = new NVector3(StressOffsetMetres, StressOffsetMetres * 0.25f, -StressOffsetMetres * 0.6f);
        var bodies = new List<UniverseBody>(laid.Count);
        foreach (var b in laid)
        {
            var id = FarStressIdBase + b.NodeId;
            var parent = b.ParentId < 0 ? anchor : FarStressIdBase + b.ParentId;
            bodies.Add(b with { NodeId = id, ParentId = parent, Offset = b.ParentId < 0 ? offset : b.Offset, Discovery = Discovery.Listed });
        }

        return bodies;
    }

    /// <summary>A synthetic body's look: one of the overview's patterns and a hue from its id.</summary>
    private static WorldLook StressLook(int id)
    {
        var h = (uint)(id * 2654435761u);
        var c = Color.FromHsv(h % 360 / 360f, 0.45f, 0.85f);
        var d = c.Darkened(0.4f);
        return new WorldLook(new NVector3(c.R, c.G, c.B), new NVector3(d.R, d.G, d.B), (WorldPattern)(h % 5), (h >> 8) % 100 / 100f);
    }
}
