using FileScape.App.Ui;
using FileScape.App.Visual;
using FileScape.Core.Interaction;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using Godot;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App.Planets;

/// <summary>
/// Slice N's part of the surface sky (AD-107, LSKY-14..16, 18, 20; design 2.7): what the pointer, the keys and the labels
/// may reach in the sky beyond the composed neighbours. It gathers this frame's far candidates (the far layer's
/// <see cref="FarCandidates"/>, or the probes' fake far layer, PlanetWorld.SkyFakeFar), runs Core's <see cref="SkyPick"/> on
/// them behind the composed ray test of <see cref="PickHit"/>, keeps the hover's hold, builds the composed bodies' screen
/// candidates (rings, the <c>]</c>/<c>[</c> focus), steps the keyboard focus (<see cref="SkyFocusCycle"/>), and writes the far
/// bodies' contextual names and detail lines (path context, the pad a G would leave from).
/// <para>
/// Why: the brief asks for every discernible destination in the sky to be identifiable, highlighted, selectable and
/// focusable without labelling everything, through the existing selection, departure planner and history. One rule
/// (<see cref="PickHit"/>) serves hover, click, the telescope's click and the labels, so they agree by construction.
/// </para>
/// <para>
/// What a change must preserve: main thread only; a far body is never reached through a composed sphere or the ground (the
/// ray test comes first), and never when its candidate is occluded or faded below half (<see cref="SkyCandidate.Pickable"/>);
/// far names appear only on hover, selection, keyboard focus or as a trip's destination, never by look-at or on the
/// overlook; a click on a far body or its name selects only, and a double-click selects and faces it (decision D2: only G
/// travels to a far world, through <see cref="LaunchToSelection"/>); the candidate cache is keyed by the frame and the
/// camera's transform, so a pick made after the camera moved never uses stale screen positions.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>The interaction's tuning (pick radii, hold, rings, focus snapshot, path context), from the shared celestial tuning.</summary>
    private SkyInteractionTuning SkyTuning => CelestialTuning.Surface.Interaction;

    /// <summary>What a pick found: the node, whether it is in the sky, and (for a sky body) what kind of sky body.</summary>
    /// <param name="Id">The node, or −1.</param>
    /// <param name="Sky">A body in the sky (composed or far), not an object or a pad on the ground.</param>
    /// <param name="Kind">For a sky body: <see cref="SkyCandidateKind.Composed"/> for a neighbour, else far or cluster.</param>
    private readonly record struct SkyHit(int Id, bool Sky, SkyCandidateKind Kind)
    {
        public static readonly SkyHit None = new(-1, false, SkyCandidateKind.Composed);

        /// <summary>A far body or a cluster of the discovered universe (not a composed neighbour).</summary>
        public bool Far => Sky && Kind != SkyCandidateKind.Composed;
    }

    // ------------------------------------------------------------------ this frame's far candidates

    private readonly List<SkyCandidate> _farCandidates = [];
    private ulong _farCandidatesFrame = ulong.MaxValue;
    private Transform3D _farCandidatesCamera;
    private float _farCandidatesFov;

    /// <summary>
    /// The far bodies and clusters drawn now as seen from the camera: the far layer's (<see cref="FarCandidates"/>), or the
    /// probes' fake layer when it is on. Cached per frame and camera transform (an input event and the frame's labels may see
    /// different cameras in one frame). Empty in the overview, while travelling and in the telescope.
    /// </summary>
    private IReadOnlyList<SkyCandidate> FarSkyCandidates()
    {
        var frame = Engine.GetProcessFrames();
        var cam = _camera.GlobalTransform;
        if (frame == _farCandidatesFrame && cam.IsEqualApprox(_farCandidatesCamera) && _camera.Fov == _farCandidatesFov) return _farCandidates;
        _farCandidatesFrame = frame;
        _farCandidatesCamera = cam;
        _farCandidatesFov = _camera.Fov;
        _farCandidates.Clear();
        _farNamesakes = null;
        // In the telescope the survey owns clicks, G and Enter (they aim at and fly to the framed neighbour), so far bodies are
        // drawn there but not offered for hover, names or picking: a far body named "G: go" that G would not reach, or a
        // click that selects nothing, is worse than none (review). Far bodies are chosen from the open sky.
        if (_current == null || _universe != null || _phase != Phase.Walking || _scope != null) return _farCandidates;
        _farCandidates.AddRange(FakeFarOn ? FakeFarCandidates(_camera) : FarCandidates(_camera));
        return _farCandidates;
    }

    /// <summary>The drawn far candidate leading to <paramref name="id"/> this frame, if any.</summary>
    private SkyCandidate? FarCandidateOf(int id)
    {
        foreach (var c in FarSkyCandidates())
        {
            if (c.Id == id) return c;
        }

        return null;
    }

    /// <summary>Where the far body leading to <paramref name="id"/> is drawn now (the far layer's, or the fake's), world space; null when it is not drawn.</summary>
    private Godot.Vector3? SkyFarCentre(int id)
    {
        if (id < 0 || _universe != null) return null;
        if (FakeFarOn) return FakeFarCentre(id);
        return FarCentre(id, out var at) ? at : null;
    }

    /// <summary>A folder drawn as a far body or cluster in this sky (not a composed neighbour): its clicks select, its double-click faces (D2).</summary>
    private bool IsFarSkyBody(int id) => id >= 0 && !_children.ContainsKey(id) && _parent?.FolderId != id && !IsBeltMoon(id) && SkyFarCentre(id) != null;

    private bool IsBeltMoon(int id) => _current?.Comp.SkyBodies.Any(k => k.InBelt && k.TargetId == id) == true;

    // ------------------------------------------------------------------ the one pick rule

    /// <summary>The far body hovered in the last frame (−1: none): the hold of <see cref="SkyPick"/>'s hysteresis.</summary>
    private int _skyHoverHeld = -1;

    /// <summary>What kind of sky body the hover is on (probes: the hover is on a far body, a cluster or a neighbour).</summary>
    private SkyHit _hoverHit = SkyHit.None;

    /// <summary>
    /// The pick rule (design 2.7.1): the composed ray test of <see cref="PickComposed"/> (objects, pads, crown worlds, belt
    /// moons, the world above, the ground blocking what is behind it); only when the ray meets nothing composed and not the
    /// ground, the far candidates by <see cref="SkyPick.Best"/>, with <paramref name="held"/> as the hover's hold.
    /// </summary>
    private SkyHit PickHit(Vector2 screen, int held)
    {
        if (_current == null) return SkyHit.None;
        var (id, sky, blocked) = PickComposed(screen);
        if (id >= 0) return new SkyHit(id, sky, SkyCandidateKind.Composed);
        if (blocked) return SkyHit.None; // the ground is in the way: nothing behind it is picked
        var far = FarSkyCandidates();
        if (far.Count == 0) return SkyHit.None;
        var span = far is List<SkyCandidate> list ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list) : far.ToArray();
        var i = SkyPick.Best(span, new NVector2(screen.X, screen.Y), SkyTuning, held);
        if (i < 0 || _s.Tree is not { } tree || !tree.Contains(far[i].Id)) return SkyHit.None;
        return new SkyHit(far[i].Id, true, far[i].Kind);
    }

    /// <summary>The far world or cluster whose drawn disc contains <paramref name="screen"/> by the pick rule (not just its generous pick radius), or null.</summary>
    private int? FarBodyOnBareDisc(Vector2 screen)
    {
        var hit = PickHit(screen, _skyHoverHeld);
        if (!hit.Far || FarCandidateOf(hit.Id) is not { } c) return null;
        return SkyPick.OnBareDisc(c, new NVector2(screen.X, screen.Y)) ? hit.Id : null;
    }

    // ------------------------------------------------------------------ composed bodies on screen (rings, focus)

    /// <summary>The opaque spheres of this sky (the ground, the world above, crown worlds at their drawn radius, belt moons of at least the occluding size), for the occlusion of labels, rings and focus.</summary>
    private readonly List<SkySphere> _skySpheres = [];

    /// <summary>Fills <see cref="_skySpheres"/> for this frame (the ground slightly inset, as the names' own test).</summary>
    private List<SkySphere> SkyOccluders()
    {
        _skySpheres.Clear();
        if (_current == null) return _skySpheres;
        _skySpheres.Add(new SkySphere(NVector3.Zero, _current.Comp.Shape.Radius - OcclusionInsetMetres, _current.FolderId));
        foreach (var (fid, b) in _children) _skySpheres.Add(new SkySphere(Nv(b.Node.GlobalPosition), b.Node.Transform.Basis.Scale.X * b.Comp.Shape.Radius, fid));
        if (_parent != null) _skySpheres.Add(new SkySphere(Nv(_parent.Node.GlobalPosition), _parent.Node.Transform.Basis.Scale.X * _parent.Comp.Shape.Radius, _parent.FolderId));
        foreach (var moon in _current.Comp.SkyBodies)
        {
            if (moon.InBelt && moon.Radius >= SkyTuning.OccludingMoonMinRadius.Value) _skySpheres.Add(new SkySphere(Nv(SkyPlaceNow(moon)), moon.Radius, moon.TargetId));
        }

        return _skySpheres;
    }

    /// <summary>Pixels per radian at the view's centre for the camera now (the vertical field of view over the viewport's height).</summary>
    private float PixelsPerRadian => GetViewport().GetVisibleRect().Size.Y / (2f * MathF.Tan(Mathf.DegToRad(_camera.Fov) / 2f));

    /// <summary>A sphere's drawn radius on screen, pixels: atan(r / d) at the camera's pixels per radian (0 when the camera is inside it).</summary>
    private float DrawnPixelsOf(Godot.Vector3 centre, float radius)
    {
        var d = _camera.GlobalPosition.DistanceTo(centre);
        return d > radius ? MathF.Atan(radius / d) * PixelsPerRadian : 0f;
    }

    /// <summary>
    /// The composed sky bodies (crown worlds, the world above, belt moons) in front of the camera as screen candidates, with
    /// occlusion by the other opaque spheres (each ignores its own). Rings and the keyboard focus use them with the far ones.
    /// </summary>
    private List<SkyCandidate> ComposedSkyCandidates()
    {
        var list = new List<SkyCandidate>();
        if (_current == null) return list;
        var spheres = SkyOccluders();
        var eye = Nv(_camera.GlobalPosition);
        void Add(int id, Godot.Vector3 centre, float radius)
        {
            if (_camera.IsPositionBehind(centre)) return;
            var s = _camera.UnprojectPosition(centre);
            var hidden = SkyOcclusion.Hidden(eye, Nv(centre), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(spheres), id);
            list.Add(new SkyCandidate(id, SkyCandidateKind.Composed, new NVector2(s.X, s.Y), DrawnPixelsOf(centre, radius), _camera.GlobalPosition.DistanceTo(centre), hidden, 1f));
        }

        foreach (var (fid, b) in _children) Add(fid, b.Node.GlobalPosition, b.Node.Transform.Basis.Scale.X * b.Comp.Shape.Radius);
        if (_parent != null) Add(_parent.FolderId, _parent.Node.GlobalPosition, _parent.Node.Transform.Basis.Scale.X * _parent.Comp.Shape.Radius);
        foreach (var moon in _current.Comp.SkyBodies)
        {
            if (moon.InBelt) Add(moon.TargetId, SkyPlaceNow(moon), moon.Radius);
        }

        return list;
    }

    /// <summary>The screen candidate of a sky body (composed or far) leading to <paramref name="id"/> this frame, or null.</summary>
    private SkyCandidate? SkyCandidateOf(int id)
    {
        if (id < 0) return null;
        if (_children.ContainsKey(id) || _parent?.FolderId == id || IsBeltMoon(id))
        {
            foreach (var c in ComposedSkyCandidates())
            {
                if (c.Id == id) return c;
            }

            return null;
        }

        return FarCandidateOf(id);
    }

    // ------------------------------------------------------------------ ] and [ (keyboard focus)

    private readonly SkyFocusCycle _skyFocus = new();

    /// <summary>The body ] or [ focused last (−1: none, or the selection has moved on): named, ringed and selected.</summary>
    private int _skyFocusedId = -1;

    /// <summary>Presses of ] and [ that focused a body (probes).</summary>
    public int SkyFocusSteps { get; private set; }

    /// <summary>Keeps <see cref="_skyFocusedId"/> honest: the focus is the selection it made, and goes when the selection moves on.</summary>
    private void TrackSkyFocus()
    {
        if (_skyFocusedId >= 0 && _s.Selection.Selected != _skyFocusedId) _skyFocusedId = -1;
    }

    /// <summary>
    /// ] (<paramref name="direction"/> +1) or [ (−1) on the surface (design 2.7.3): selects the next or previous pickable,
    /// drawn, unoccluded sky body in view, nearest the view's centre first, in an order kept while the camera holds still.
    /// Says so when nothing in the sky is in view.
    /// </summary>
    private void StepSkyFocus(int direction)
    {
        if (_current == null || _s.Tree is not { } tree) return;
        var visible = new List<SkyFocusEntry>();
        var view = GetViewport().GetVisibleRect().Grow(-FocusEdgeInsetPixels);
        var fwd = -_camera.GlobalBasis.Z;
        void Consider(SkyCandidate c)
        {
            if (!c.Pickable || !tree.Contains(c.Id) || !view.HasPoint(new Vector2(c.ScreenCentre.X, c.ScreenCentre.Y)) || OverHud(new Vector2(c.ScreenCentre.X, c.ScreenCentre.Y))) return;
            var dir = _camera.ProjectRayNormal(new Vector2(c.ScreenCentre.X, c.ScreenCentre.Y));
            visible.Add(new SkyFocusEntry(c.Id, fwd.AngleTo(dir)));
        }

        foreach (var c in ComposedSkyCandidates()) Consider(c);
        foreach (var c in FarSkyCandidates()) Consider(c);
        var id = _skyFocus.Step(visible, direction, Nv(fwd), _s.Now, _s.Selection.Selected, SkyTuning);
        if (id < 0)
        {
            _s.Toast("No world in the sky is in view to step to: look up (drag, or ↑) and press ] again.");
            return;
        }

        _s.Select(id);
        _skyFocusedId = id;
        SkyFocusSteps++;
        _audio.Select();
    }

    /// <summary>Bodies this close to the screen's edge, pixels, are not stepped to by ] and [ (half off screen, their name would not show).</summary>
    private const float FocusEdgeInsetPixels = 8f;

    // ------------------------------------------------------------------ clicks on far bodies

    /// <summary>The sky body the last single click selected (−1: none) and when: a double-click's second press within the hold acts on it, wherever the sky has turned it.</summary>
    private int _lastSkyClick = -1;
    private TimeSpan _lastSkyClickAt;

    /// <summary>Double-clicks on a far body that selected and faced it rather than travelling (probes, D2).</summary>
    public int FarDoubleClickFaces { get; private set; }

    /// <summary>
    /// The double-click hold (design 2.7.3, the re-pick item): within <see cref="SkyInteractionTuning.DoubleClickHold"/> of a
    /// single click on a sky body, the second press acts on that body if it is still in the sky, whatever is under the pointer now.
    /// </summary>
    private int? HeldSkyClick(bool doubleClick)
    {
        if (!doubleClick || _lastSkyClick < 0 || _s.Now - _lastSkyClickAt >= SkyTuning.DoubleClickHold) return null;
        var id = _lastSkyClick;
        return SkyCandidateOf(id) is { Pickable: true } ? id : null;
    }

    /// <summary>Notes a click's sky target for the double-click hold (a double-click ends the hold).</summary>
    private void NoteSkyClick(int id, bool sky, bool doubleClick)
    {
        _lastSkyClick = sky && !doubleClick ? id : -1;
        _lastSkyClickAt = _s.Now;
    }

    /// <summary>
    /// A click or double-click on a far body or cluster (or its name): select it; a double-click also turns you to face it
    /// (decision D2: never a journey; the prompt then offers G).
    /// </summary>
    private void ClickFar(int id, bool doubleClick)
    {
        _s.Select(id);
        _audio.Select();
        if (!doubleClick) return;
        FaceSkyPoint(id);
        FarDoubleClickFaces++;
    }

    /// <summary>Turns the camera to face a far body (F's facing, kept for F's way back), without F's toggle back.</summary>
    private void FaceSkyPoint(int id)
    {
        if (FacePoint(id) is not { } p) return;
        var prior = _camFwd;
        var up = Gd(_walker.Up);
        var to = p - Gd(_walker.Feet);
        to -= up * to.Dot(up);
        if (to.LengthSquared() > 1e-4f) _camFwd = to.Normalized();
        _sinceOrbitSeconds = 0;
        _faceToggle.Faced(FaceWhere(), prior);
        LastFaceAction = "face";
    }

    // ------------------------------------------------------------------ names and detail lines for far bodies

    /// <summary>Display name → the drawn sky folders with it (composed and far), this frame; built only when a far name is shown.</summary>
    private Dictionary<string, List<int>>? _farNamesakes;

    /// <summary>The far layer's pins last sent (<see cref="FarPin"/> replaces the set; sent only when it changes).</summary>
    private readonly HashSet<int> _farPinsSent = [];

    /// <summary>The departure role a G to a far body would take, per folder, for the world it was asked on (cleared on a new world).</summary>
    private readonly Dictionary<int, string> _farVia = [];
    private int _farViaWorld = -1;

    /// <summary>Folders a cluster stands for (its known subfolders), per cluster root, for its detail line.</summary>
    private readonly Dictionary<int, int> _clusterWorlds = [];

    /// <summary>A cluster's count of known worlds is walked at most this far (a vast tree would otherwise cost a frame), folders.</summary>
    private const int ClusterCountLimit = 20_000;

    /// <summary>The far name's lift above its body's top on screen, pixels (clear of the hover ring).</summary>
    private const float FarNameLiftPixels = 6f;

    /// <summary>A far name's priority boost among the signs (as a looked-at crown world's): it never hides a focused pad's name.</summary>
    private const float FarNameBoost = 40f;

    /// <summary>The trip's destination (−1: no trip): its far body keeps its name while the trip runs (intentional guidance).</summary>
    private int TripDestination => _trip is { Hops.Count: > 0 } t ? t.Hops[^1] : -1;

    /// <summary>
    /// Adds the far bodies' names to this frame's signs (design 2.7.2): only for the hovered, selected, ]/[-focused far body
    /// and a trip's destination, each only while drawn and unoccluded; the sign's id is the world-name key (<see cref="SignIds.World"/>), so
    /// a click on it goes through <see cref="SignTarget"/>. Also pins those bodies in the far layer.
    /// </summary>
    private void AddFarSigns(FsTree tree, int selected)
    {
        TrackSkyFocus();
        PinFarBodies(selected);
        _farSignsOffered.Clear();
        var far = FarSkyCandidates();
        if (far.Count == 0) return;
        var trip = TripDestination;
        foreach (var c in far)
        {
            var id = c.Id;
            var wanted = id == _hovered || id == selected || id == _skyFocusedId || id == trip;
            if (!wanted || !c.Pickable || !tree.Contains(id)) continue;
            var top = new Vector2(c.ScreenCentre.X, c.ScreenCentre.Y - c.DrawnPixels - FarNameLiftPixels);
            var anchor = _camera.ProjectPosition(top, c.Depth);
            var n = tree[id];
            var color = PlanetArt.Palette(PlanetComposer.ThemeOf(tree, id)).Accent.Lightened(0.35f);
            var detail = FarDetail(tree, id, c.Kind);
            _signs.Add(new SignCandidate(SignIds.World(id), anchor, tree.DisplayName(id), detail, color, FileIcons.For(n), true, FarNameBoost, FixedAnchor: true));
            _farSignsOffered.Add((id, tree.DisplayName(id), detail));
        }
    }

    /// <summary>The far names offered to the sign layer this frame, with their detail lines (probes: the layer reports names only).</summary>
    public IReadOnlyList<(int Id, string Name, string Detail)> FarSignsOffered => _farSignsOffered;
    private readonly List<(int Id, string Name, string Detail)> _farSignsOffered = [];

    /// <summary>Tells the far layer which bodies must stay drawn (selected, hovered, focused, the trip's destination), when that set changes.</summary>
    private void PinFarBodies(int selected)
    {
        Span<int> want = [selected, _hovered, _skyFocusedId, TripDestination];
        var same = true;
        var count = 0;
        foreach (var id in want)
        {
            if (id < 0) continue;
            count++;
            if (!_farPinsSent.Contains(id)) same = false;
        }

        if (same && count == _farPinsSent.Count) return;
        _farPinsSent.Clear();
        foreach (var id in want)
        {
            if (id >= 0) _farPinsSent.Add(id);
        }

        FarPin(_farPinsSent.ToArray());
    }

    /// <summary>
    /// A far name's detail line: "‹path context› · G: go (via ‹pad› / the way back)" for a far body, "System ‹name› · N worlds"
    /// for a cluster. The context tells it from other drawn folders of the same name (<see cref="PathContext"/>).
    /// </summary>
    private string FarDetail(FsTree tree, int id, SkyCandidateKind kind)
    {
        if (kind == SkyCandidateKind.Cluster)
        {
            if (!_clusterWorlds.TryGetValue(id, out var worlds)) _clusterWorlds[id] = worlds = KnownWorldsUnder(tree, id);
            return $"System {tree.DisplayName(id)} · {worlds:N0} known worlds";
        }

        var context = PathContext.Distinguishing(tree, id, Namesakes(tree, tree.DisplayName(id)), SkyTuning.PathContextMaxNames, SkyTuning.PathContextMaxChars);
        var go = $"G: go ({FarVia(tree, id)})";
        return context.Length > 0 ? $"{context} · {go}" : go;
    }

    /// <summary>The drawn sky folders (composed and far) named <paramref name="name"/> this frame.</summary>
    private List<int> Namesakes(FsTree tree, string name)
    {
        if (_farNamesakes == null)
        {
            _farNamesakes = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            void Note(int id)
            {
                if (!tree.Contains(id)) return;
                var n = tree.DisplayName(id);
                if (!_farNamesakes.TryGetValue(n, out var l)) _farNamesakes[n] = l = [];
                l.Add(id);
            }

            foreach (var c in FarSkyCandidates()) Note(c.Id);
            foreach (var id in _children.Keys) Note(id);
            if (_parent != null) Note(_parent.FolderId);
        }

        return _farNamesakes.TryGetValue(name, out var list) ? list : [];
    }

    /// <summary>Where a G to <paramref name="id"/> would leave from, in words, from the departure planner's role (cached per world).</summary>
    private string FarVia(FsTree tree, int id)
    {
        if (_current == null) return "";
        if (_farViaWorld != _current.FolderId)
        {
            _farVia.Clear();
            _clusterWorlds.Clear();
            _farViaWorld = _current.FolderId;
        }

        if (_farVia.TryGetValue(id, out var via)) return via;
        var plan = DeparturePlanner.Plan(new DepartureQuery(tree, _current.Comp, _walker.Up, id, DepartureEntry.GoInside));
        via = plan.Role switch
        {
            DeparturePadRole.WayBack or DeparturePadRole.WayOut => "via the way back",
            DeparturePadRole.Toward or DeparturePadRole.Own or DeparturePadRole.Link when plan.Pad is { } pad && tree.Contains(pad.TargetId) => $"via {tree.DisplayName(pad.TargetId)}",
            _ => "from here",
        };
        _farVia[id] = via;
        return via;
    }

    /// <summary>Subfolders and links known under <paramref name="root"/> (breadth first, bounded by <see cref="ClusterCountLimit"/>).</summary>
    private static int KnownWorldsUnder(FsTree tree, int root)
    {
        var count = 0;
        var queue = new Queue<int>();
        queue.Enqueue(root);
        while (queue.Count > 0 && count < ClusterCountLimit)
        {
            foreach (var c in tree[queue.Dequeue()].Children)
            {
                if (!tree[c].IsDirectory) continue;
                count++;
                queue.Enqueue(c);
            }
        }

        return count;
    }

    /// <summary>
    /// The prompt for a selected far body when nothing on the ground is in focus (design 2.7.3): G goes, through the departure
    /// planner's pad. Null when the selection is not a far body drawn in this sky.
    /// </summary>
    private (string Prompt, string Detail)? FarSelectionPrompt()
    {
        var id = _s.Selection.Selected;
        if (_s.Tree is not { } tree || !tree.Contains(id) || !IsFarSkyBody(id)) return null;
        return ($"{K("G")} · go to {PromptName(tree.DisplayName(id))} ({FarVia(tree, id)})", UiText.Lit(PathContext.MiddleEllipsis(tree.FullPath(id), FarPromptPathChars)));
    }

    /// <summary>The far prompt's second line shows the destination's full path shortened in the middle to this many characters.</summary>
    private const int FarPromptPathChars = 72;

    /// <summary>Slice N's part of the probe state's <c>"sky"</c> object (see PlanetWorld.SkyHighlight).</summary>
    private string SkyPickStateJson() => System.FormattableString.Invariant(
        $",\"hover\":{_hovered},\"hoverKind\":\"{(_hoverHit.Sky ? _hoverHit.Kind.ToString() : "")}\",\"hoverHeld\":{_skyHoverHeld},\"focused\":{_skyFocusedId},\"focusSteps\":{SkyFocusSteps},\"farFaces\":{FarDoubleClickFaces},\"farDrawn\":{FarSkyCandidates().Count},\"fakeFar\":{(FakeFarOn ? _fakeFar.Count : 0)},\"farOnScreen\":{(ClickableFarWorld() is { } cf ? $"[{cf.Id},{cf.Centre.X:0},{cf.Centre.Y:0},{cf.Pixels:0.#}]" : "null")}");

    /// <summary>
    /// The largest far world drawn now that a click at its centre would pick, clear of the screen's edges and the HUD (the
    /// real-input probe's target, as <c>worldOnScreen</c> is for neighbours), or null. Viewport units.
    /// </summary>
    public (int Id, Vector2 Centre, float Pixels)? ClickableFarWorld()
    {
        var size = GetViewport().GetVisibleRect().Size;
        foreach (var c in FarSkyCandidates().Where(c => c.Pickable && c.Kind == SkyCandidateKind.Far).OrderByDescending(c => c.DrawnPixels).Take(ClickableFarTries).ToList())
        {
            var at = new Vector2(c.ScreenCentre.X, c.ScreenCentre.Y);
            if (at.X < 60 || at.Y < 160 || at.X > size.X - 60 || at.Y > size.Y - 120 || OverHud(at)) continue; // as ClickableWorld: clear of the edges and the HUD bars
            if (PickHit(at, -1).Id == c.Id) return (c.Id, at, c.DrawnPixels);
        }

        return null;
    }

    /// <summary>How many of the largest far worlds <see cref="ClickableFarWorld"/> tries (each costs one pick).</summary>
    private const int ClickableFarTries = 8;
}
