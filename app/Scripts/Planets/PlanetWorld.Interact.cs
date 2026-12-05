using System.Globalization;
using FileScape.App.Places;
using FileScape.App.Ui;
using FileScape.App.Visual;
using FileScape.Core.Interaction;
using FileScape.Core.Model;
using FileScape.Core.Places;
using FileScape.Core.Planets;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App.Planets;

/// <summary>
/// Finding, inspecting and opening on a planet (PLANET-13): the nearest thing in front of you is the focus and the
/// prompt says what E (look closer) or Space (on a launcher) will do; E selects it in the shared session (the card
/// shows its metadata and actions), and shows a preview: the picture for an image, the first lines for text, a few
/// seconds for a sound. Enter opens it with Windows, with the session's usual confirmations. Clicking an object or a
/// world in the sky selects it; double-clicking a world launches there. J opens the planet's list (every folder and
/// file here, filterable: the direct route for folders too large to show as objects).
/// <para>
/// Input arrives in two passes from Main: <see cref="Input"/> (before the GUI) takes the camera drags, the wheel and the
/// click-or-drag decision (AD-47, PLANET-24/25); <see cref="UnhandledInput"/> (after the GUI) takes the world's keys.
/// Everything a click or key does to files goes through the session (<see cref="IWorldSession"/>), never directly.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>What E would act on now: an object in front of you, the pad you stand on, or the telescope/bench.</summary>
    private PlanetItem? _focusItem;
    private PlanetLauncher? _focusLauncher;
    private bool _focusTelescope;

    /// <summary>The pad whose world was last built ahead of a launch (so standing on it builds once, not every frame).</summary>
    private int _prepared = -1;
    private bool _orbiting;

    /// <summary>Where the cursor was when the drag began (it is captured during the drag and put back there after).</summary>
    private Vector2 _orbitStart;

    // ---- the chase camera's mouse controls (by eye, 2026-11-10; rationale not recorded)
    /// <summary>Drag sensitivity, degrees per screen pixel: across (a 360 px drag turns 90°) and up and down (slower).</summary>
    private const float OrbitYawDegreesPerPixel = 0.25f, OrbitPitchDegreesPerPixel = 0.15f;

    /// <summary>How far the chase camera's boom may pitch, degrees: a little below level (looking up at the sky) to well above.</summary>
    private const float MinCamPitchDegrees = -8f, MaxCamPitchDegrees = 70f;

    /// <summary>
    /// Past the boom's lowest pitch a drag up goes on tilting the view up by this much more, degrees (PLANET-68): the boom
    /// cannot go lower without the eye meeting the ground, so the aim rises above the traveller instead and the sky and
    /// its worlds come into view. Kept under <see cref="KeepInFrameWalkingDegrees"/> less the ≈ 4.5° between the aim and
    /// the traveller's middle, so the keep-in-frame rule never takes the last of it back (a dead end to the drag).
    /// </summary>
    private const float LookUpPastBoomDegrees = 12f;

    /// <summary>The lowest look a drag can choose, degrees on the pitch's scale (below the boom's floor it is the look-up tilt).</summary>
    private const float LowestLookDegrees = MinCamPitchDegrees - LookUpPastBoomDegrees;

    /// <summary>One wheel notch multiplies the chase distance by 0.9 (in) or 1.1 (out); the distance stays within 3.5–16 m.</summary>
    private const float ChaseWheelIn = 0.9f, ChaseWheelOut = 1.1f, ChaseMinDistanceMetres = 3.5f, ChaseMaxDistanceMetres = 16f;

    /// <summary>The node in focus (an object's, or the pad's target), or −1.</summary>
    public int FocusNodeId => _focusItem?.NodeId ?? _focusLauncher?.TargetId ?? -1;
    /// <summary>The prompt as shown, plain (key caps as their names; probes compare it with <see cref="UiText.Plain"/> of
    /// the markup constants below).</summary>
    public string PromptText => _promptPlain;

    /// <summary>The prompt's quieter second line, plain (probes).</summary>
    public string PromptDetail => _promptDetailPlain;

    // ------------------------------------------------------------------ input

    /// <summary>A left press on the world, not yet a click or a drag (PLANET-24): it becomes a drag after
    /// <see cref="DragThresholdPixels"/> of travel, otherwise a click on release.</summary>
    private Vector2? _leftPress;
    private bool _leftPressDouble;

    /// <summary>The button holding the current drag (its release, and only its, ends it).</summary>
    private MouseButton _orbitButton = MouseButton.None;
    private bool _pointerBlocked;

    /// <summary>The last left press became a drag (or was dropped): the next press cannot be the second of a double-click.</summary>
    private bool _lastLeftWasDrag;

    /// <summary>Set by Main as each event arrives (focus can return with the very click that should start a look).</summary>
    public bool PointerBlocked { set => _pointerBlocked = value; }

    /// <summary>
    /// Set by Main (<c>Main.KeyboardOwner</c>, AD-83): asked when a left click on the world is released without a drag;
    /// true when it closed the open panels that close on a click, so the click does nothing else.
    /// </summary>
    public Func<bool>? WorldClickDismisses { get; set; }

    /// <summary>
    /// Main consumed a press on the world to close a panel (AD-83): the next press cannot be the second half of a
    /// double-click, and nothing is pending.
    /// </summary>
    public void ForgetPress()
    {
        _leftPress = null;
        _lastLeftWasDrag = true;
    }

    /// <summary>How far (screen pixels) a held left button travels before the press is a drag, not a click.</summary>
    public const float DragThresholdPixels = 6f;

    /// <summary>How fast ← → turn the camera (and orbit the overview), degrees per second.</summary>
    public const float KeyLookDegreesPerSecond = 110f;

    /// <summary>A left- or right-drag is looking around now (probes).</summary>
    public bool Orbiting => _orbiting;

    /// <summary>
    /// From Main._Input: the camera drags and the wheel (before the GUI sees them). Left-drag and right-drag both look
    /// around (AD-47); a left press over the world is only a click if it is released before it travels
    /// <see cref="DragThresholdPixels"/>, and the click acts on release, so a drag never selects or launches whatever
    /// happens to be under the cursor when it ends. Presses over the HUD and the planet's panels go to the GUI.
    /// </summary>
    public bool Input(InputEvent e)
    {
        if (_scope != null && TelescopeMouse(e)) return true; // AD-85: looking through the telescope (PlanetWorld.Telescope.cs)
        // Releases first, whatever else is going on: a drag always ends with its button.
        if (e is InputEventMouseButton { Pressed: false } up && (up.ButtonIndex == MouseButton.Left || up.ButtonIndex == MouseButton.Right))
        {
            if (_orbiting && up.ButtonIndex == _orbitButton)
            {
                EndOrbit();
                _leftPress = null;
                return true;
            }

            if (up.ButtonIndex == MouseButton.Left && _leftPress is { } at)
            {
                _leftPress = null;
                Click(at, _leftPressDouble);
                return true;
            }
        }

        if (_universe != null && UniverseInput(e)) return true;
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right or MouseButton.Left } press when !_orbiting && !_pointerBlocked && !OverHud(press.Position):
                // The world under the cursor: GUI keyboard focus (a list's filter, say) must not end the look (PLANET-25).
                GetViewport().GuiReleaseFocus();
                HurryBlend();
                if (press.ButtonIndex == MouseButton.Right)
                {
                    BeginOrbit(MouseButton.Right, press.Position);
                    return true;
                }

                _leftPress = press.Position;
                // A double-click only counts when the press before it was a click too (a drag warps the cursor back to its
                // start, so a click right after a quick drag would otherwise read as a double-click and launch).
                _leftPressDouble = press.DoubleClick && !_lastLeftWasDrag;
                _lastLeftWasDrag = false;
                return true;
            case InputEventMouseMotion mm when _leftPress is { } from && !_orbiting:
                if (mm.Position.DistanceTo(from) >= DragThresholdPixels)
                {
                    BeginOrbit(MouseButton.Left, from);
                    Look(mm.Position - from);
                }

                return true;
            case InputEventMouseMotion mm when _orbiting:
                Look(mm.ScreenRelative);
                return true;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel when _universe == null && !OverHud(wheel.Position):
                _camDistance = Mathf.Clamp(_camDistance * (wheel.ButtonIndex == MouseButton.WheelUp ? ChaseWheelIn : ChaseWheelOut), ChaseMinDistanceMetres, ChaseMaxDistanceMetres);
                return true;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _orbiting:
                EndOrbit();
                return true;
        }

        return false;
    }

    /// <summary>Starts a drag-to-look: the mouse is captured (hidden, unbounded motion) until <see cref="EndOrbit"/>.</summary>
    private void BeginOrbit(MouseButton button, Vector2 start)
    {
        if (button == MouseButton.Left) _lastLeftWasDrag = true;
        _orbiting = true;
        _orbitButton = button;
        _orbitStart = start;
        _leftPress = null;
        Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Captured;
    }

    /// <summary>Mouse travel while dragging: the overview orbits, the surface camera turns.</summary>
    private void Look(Vector2 screenPixels)
    {
        if (_universe != null) OrbitUniverse(screenPixels);
        else OrbitCamera(screenPixels);
    }

    /// <summary>The overview name a single click just focused (−1: none) and when (game time): a double-click's second
    /// press within <see cref="NameDoubleClickWindow"/> acts on that name, wherever the names have moved since.</summary>
    private int _lastNameClick = -1;
    private TimeSpan _lastNameClickAt;

    /// <summary>A double-click's second press counts as on the same name within this time (longer than the OS's usual 0.5 s would not be a double-click anyway).</summary>
    private static readonly TimeSpan NameDoubleClickWindow = TimeSpan.FromSeconds(0.6);

    /// <summary>Clicks on an overview name that focused its world (probes, PLANET-194).</summary>
    public int UniverseLabelFocuses { get; private set; }

    /// <summary>A left click released without a drag: select what is under it; a double-click goes to a folder or opens a
    /// file (the rule is in PlanetWorld.Actions). Each click's resolution is traced.</summary>
    private void Click(Vector2 at, bool doubleClick)
    {
        // AD-83 (PLANET-117): a click on the world while a panel beside it is open (Destinations, the location actions,
        // the reader) only puts the panel away; it selects and launches nothing, and the next press starts afresh (it
        // cannot be the second half of a double-click).
        if (WorldClickDismisses?.Invoke() == true)
        {
            _lastLeftWasDrag = true;
            TraceClick($"click at ({at.X:0},{at.Y:0}): closed the open panel(s), nothing else");
            return;
        }

        if (_universe != null)
        {
            // PLANET-194 (AD-98): a name acts on the world it names, not on whatever world lies under it. A click or a
            // double-click on a name focuses its world (selects it and frames its system); landing stays Enter, or a
            // double-click on the world itself, so a name is never a way to leave by accident.
            // The second press of a double-click on a name stays on that name: the first click's focus moves the camera
            // and the names with it, so the second press could otherwise fall on another name, or on a world and land
            // (planets-overview-sample, seventh-pass integration: #14 then #116).
            int? nameHit = doubleClick && _lastNameClick >= 0 && _s.Now - _lastNameClickAt < NameDoubleClickWindow && _uniIndex.ContainsKey(_lastNameClick)
                ? _lastNameClick : SignTarget(at);
            // A world drawn under the pointer beats another world's name lying over it (seventh-pass candidate run: the
            // "you are here" name was placed over home's disc while home was not yet named, so a click on home focused
            // the root and Enter then did nothing): the name placement keeps clear of named worlds only.
            if (nameHit is { } over && _lastNameClick != over && PickUniverseDisc(at) is var disc && disc >= 0 && disc != over) nameHit = null;
            if (nameHit is { } nameOf && _uniIndex.ContainsKey(nameOf))
            {
                _lastNameClick = doubleClick ? -1 : nameOf;
                _lastNameClickAt = _s.Now;
                SelectInUniverse(nameOf);
                UniverseLabelFocuses++;
                TraceClick($"{(doubleClick ? "double" : "single")} at ({at.X:0},{at.Y:0}): the overview's name of #{nameOf} → focus it");
                return;
            }

            _lastNameClick = -1;
            var uid = PickUniverse(at);
            if (uid < 0) return;
            SelectInUniverse(uid);
            if (doubleClick) BeginUniverseLanding(uid); // travel: OverviewLanding
            return;
        }

        var how = doubleClick ? "double" : "single";
        if (Busy) { TraceClick($"{how} at ({at.X:0},{at.Y:0}): ignored (travelling)"); return; }
        var tile = PickBenchTile(at);
        if (ClickedBenchTile(at, doubleClick)) { TraceClick($"{how} at ({at.X:0},{at.Y:0}): bench card #{tile} → {ActionWord(tile, doubleClick)}"); return; }
        // AD-107 (design 2.7.3): a double-click's second press within the hold acts on the sky body the first click selected,
        // wherever the sky has turned it since (a far body is small and moves; the second press could miss it or hit another).
        if (HeldSkyClick(doubleClick) is { } heldSky)
        {
            _lastSkyClick = -1;
            if (IsFarSkyBody(heldSky))
            {
                TraceClick($"double at ({at.X:0},{at.Y:0}): held on far world #{heldSky} → select and face it (G goes)");
                ClickFar(heldSky, true);
            }
            else
            {
                TraceClick($"double at ({at.X:0},{at.Y:0}): held on world in the sky #{heldSky} → {ActionWord(heldSky, true)}");
                ClickBrowse(heldSky, true, true);
            }

            return;
        }

        // A name on screen is what you see at that point, so a click on it acts on what it names (PLANET-58): where a
        // near and a far pad line up, each name selects its own destination.
        var signNamed = SignTarget(at);
        // A far world drawn under the pointer beats another world's name lying over it (as in the overview, seventh pass): the
        // hover, which follows the bodies, is on that world, and the click must agree with it (AD-107, LSKY-15).
        if (signNamed is { } covering && FarBodyOnBareDisc(at) is { } under && under != covering) signNamed = null;
        if (signNamed is { } named)
        {
            if (IsFarSkyBody(named))
            {
                // A far world's name (AD-107): select it; a double-click selects and faces it, never a journey (D2).
                TraceClick($"{how} at ({at.X:0},{at.Y:0}): the name of far world #{named} → {(doubleClick ? "select and face it (G goes)" : "select")}");
                NoteSkyClick(named, true, doubleClick);
                ClickFar(named, doubleClick);
                return;
            }

            TraceClick($"{how} at ({at.X:0},{at.Y:0}): the name of #{named} → {ActionWord(named, doubleClick)}");
            ClickBrowse(named, false, doubleClick);
            return;
        }

        var hitFull = PickHit(at, _skyHoverHeld);
        var hit = (hitFull.Id, hitFull.Sky);
        if (hit.Id < 0)
        {
            var bench = ClickedBench(at);
            // AD-94: a click on empty ground beside an open preview puts it away and does nothing else.
            _lastSkyClick = -1; // a click on nothing ends the double-click hold
            var dismissed = !bench && ClickBrowse(-1, false, doubleClick);
            TraceClick($"{how} at ({at.X:0},{at.Y:0}): nothing picked → {(bench ? "the workbench (reveal)" : dismissed ? "closed the preview, nothing else" : "nothing")}");
            if (dismissed) _lastLeftWasDrag = true; // the next press starts afresh
            return;
        }

        NoteSkyClick(hit.Id, hit.Sky, doubleClick);
        if (hitFull.Far)
        {
            // A far world or cluster (AD-107, decision D2): a click selects it; a double-click selects and faces it, and the
            // prompt offers G. A far world may be many levels away: one incidental click never starts that journey.
            TraceClick($"{how} at ({at.X:0},{at.Y:0}): far {(hitFull.Kind == SkyCandidateKind.Cluster ? "cluster" : "world")} #{hit.Id} → {(doubleClick ? "select and face it (G goes)" : "select")}");
            ClickFar(hit.Id, doubleClick);
            return;
        }

        TraceClick($"{how} at ({at.X:0},{at.Y:0}): {(hit.Sky ? "world in the sky" : "object or pad")} #{hit.Id} → {ActionWord(hit.Id, doubleClick)}");
        ClickBrowse(hit.Id, hit.Sky, doubleClick); // PLANET-43 / AD-94: a folder goes there, a picture is looked at, another file opens
    }

    /// <summary>
    /// A click or double-click on <paramref name="id"/> (−1: nothing), through the gallery's browsing rule (AD-94): a
    /// picture is looked at (click) or viewed large (double-click), never opened with Windows; another file is selected,
    /// the open preview following it, and a double-click opens it (AD-57); a folder, link or world is selected and a
    /// double-click goes there. True when the rule used the click up (it closed the preview and does nothing else).
    /// </summary>
    private bool ClickBrowse(int id, bool sky, bool doubleClick) =>
        ApplyBrowse(GalleryBrowse.On(BrowseNow, doubleClick ? BrowseGesture.DoubleClick : BrowseGesture.Click, BrowseTargetOf(id, sky), id), id);

    /// <summary>
    /// The folder or file named by the sign drawn topmost at a point, or null: a node's own id for a pad, object or moon,
    /// the folder for a world's name (<see cref="SignIds.World"/>); grove and workbench names are left to their own handling.
    /// </summary>
    private int? SignTarget(Vector2 at)
    {
        if (_s.Signs.IdAt(at) is not { } id || _s.Tree is not { } tree) return null;
        var node = id >= 0 ? id : SignIds.WorldOf(id);
        return node >= 0 && tree.Contains(node) ? node : null;
    }

    /// <summary>Ends a drag (or a pending press): releases the mouse and puts the cursor back where the drag began.</summary>
    private void EndOrbit()
    {
        _leftPress = null;
        if (!_orbiting) return;
        _orbiting = false;
        _orbitButton = MouseButton.None;
        Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Visible;
        if (_orbitStart != Vector2.Zero) Godot.Input.WarpMouse(_orbitStart);
    }

    /// <summary>
    /// A drag on a planet: turn the chase camera about the local up (drag right turns right) and pitch it (drag down
    /// raises it, so the view looks further down); the swing-in waits while you do (<see cref="SwingInDelaySeconds"/>).
    /// <para>
    /// PLANET-67: the chosen pitch is kept inside the range the current framing leaves (the arrival and overlook framings
    /// add <see cref="_framingPitchDegrees"/> on top of it, <see cref="UpdateCamera"/>), clamped first and then moved, so
    /// every pixel of a drag moves the view until it reaches an end, whatever framing is in force — framings that
    /// replaced the chosen pitch made vertical drags do nothing on arrival and on the overlook (DJ, playtest of
    /// bcde9b33b338). The planets camera does not use the Places look settings (reverse, levelling; AD-67).
    /// </para>
    /// </summary>
    private void OrbitCamera(Vector2 screenPixels)
    {
        _sinceOrbitSeconds = 0;
        var up = Gd(_walker.Up);
        _camFwd = _camFwd.Rotated(up, -screenPixels.X * Mathf.DegToRad(OrbitYawDegreesPerPixel)).Normalized();
        if (screenPixels.Y != 0) _sincePitchLookSeconds = 0; // the walk's return to the usual pitch waits (PLANET-84)
        var lo = LowestLookDegrees - _framingPitchDegrees;
        var hi = MaxCamPitchDegrees - _framingPitchDegrees;
        _camPitchDegrees = Mathf.Clamp(Mathf.Clamp(_camPitchDegrees, lo, hi) + screenPixels.Y * OrbitPitchDegreesPerPixel, lo, hi);
    }

    /// <summary>From Main._UnhandledInput after the panels have had the key (Main.KeyboardOwner, AD-68: a trip's Esc,
    /// <see cref="ListKey"/>): Space, E, clicks. Returns true when consumed (other keys go to the shared commands).</summary>
    public bool UnhandledInput(InputEvent e)
    {
        if (_universe != null) return UniverseCommand(e);
        if (_scope != null && TelescopeKey(e)) return true; // AD-85: the telescope's keys (PlanetWorld.Telescope.cs)
        if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) HurryBlend();
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } k when k.IsAction(InputBindings.Jump):
                _jumpQueued = true;
                return true;
            case InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.E }:
                if (!Busy) InspectFocus();
                return true;
            case InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.N, CtrlPressed: false }:
                RequestSoundToggle(); // PlanetWorld.Sound.cs: the same control as the toolbar's sound button
                return true;
            case InputEventKey { Pressed: true, Echo: false } j when j.IsAction(InputBindings.Destinations):
                ToggleContents();
                return true;
            case InputEventKey { Pressed: true, PhysicalKeycode: Key.Bracketleft or Key.Bracketright, CtrlPressed: false, AltPressed: false } step:
                // AD-107 (LSKY-20): ] and [ step through the worlds in the sky in view, nearest the centre first (PlanetWorld.SkyPick).
                // Free on the surface (the overview's ] and [ step round a ring in UniverseCommand, above); a panel that owns the
                // keyboard has them first (Main.KeyboardOwner).
                if (!Busy) StepSkyFocus(step.PhysicalKeycode == Key.Bracketright ? 1 : -1);
                return true;
        }

        return false;
    }

    /// <summary>Enter or a double-click in the planet's list (J): a world or link launches there; a file here is approached
    /// (the list is the "where is it?" tool; on the world itself a double-click opens a file, PlanetWorld.Actions).</summary>
    private void Activate(int id, bool sky)
    {
        var tree = _s.Tree;
        if (tree == null || !tree.Contains(id)) return;
        _s.Select(id);
        if (sky || tree[id].IsDirectory || tree[id].Kind == NodeKind.Link) LaunchToSelection(); // travel: ListHere
        else Approach(id);
    }

    /// <summary>
    /// What is under a screen point: the objects on this planet and the worlds in the sky by ray (<see cref="PickComposed"/>),
    /// then, when the ray meets nothing composed and not the ground, the far bodies of the discovered universe by Core's
    /// <see cref="SkyPick"/> (AD-107, PlanetWorld.SkyPick). <c>Sky</c> is true for a world in the sky. A pick from nothing:
    /// the hover's hold applies only to the hover itself (and so to what a click on the hovered body selects).
    /// </summary>
    public (int Id, bool Sky) Pick(Vector2 screen)
    {
        var h = PickHit(screen, _skyHoverHeld);
        return (h.Id, h.Sky);
    }

    /// <summary>
    /// A ray from the camera against the objects on this planet and the worlds in the sky. Each is tested as a sphere
    /// (generous, so small things are easy to hit) and the nearest hit wins; the planet itself blocks what is behind it.
    /// <c>Sky</c> is true for a world in the sky (a double-click launches there rather than walking to it); <c>Blocked</c>
    /// is true when nothing composed was hit but the ray meets the ground (so nothing beyond it may be picked either).
    /// </summary>
    private (int Id, bool Sky, bool Blocked) PickComposed(Vector2 screen)
    {
        if (_current == null) return (-1, false, true);
        var o = _camera.ProjectRayOrigin(screen);
        var d = _camera.ProjectRayNormal(screen);
        var best = float.MaxValue;
        var id = -1;
        var sky = false;
        void Test(Godot.Vector3 c, float r, int nodeId, bool isSky)
        {
            var oc = o - c;
            var b = oc.Dot(d);
            var cc = oc.LengthSquared() - r * r;
            var disc = b * b - cc;
            if (disc < 0) return;
            var t = -b - MathF.Sqrt(disc);
            if (t < 0 || t >= best) return;
            best = t;
            id = nodeId;
            sky = isSky;
        }

        var surf = _current.Comp.Surface;
        foreach (var it in _current.Comp.Items)
        {
            if (it.NodeId < 0) continue;
            Test(Gd(surf.PointAt(it.Direction, 0.55f * it.Scale)), 0.65f * it.Scale, it.NodeId, false); // a sphere round the object's middle
        }

        // A pad: a 1.3 m sphere just above the ground (about the pad's radius); a world: its drawn radius plus 5 %.
        foreach (var l in _current.Comp.Launchers) Test(Gd(surf.PointAt(l.Direction, 0.3f)), 1.3f, l.TargetId, false);
        foreach (var (fid, body) in _children) Test(body.Node.GlobalPosition, body.Node.Transform.Basis.Scale.X * body.Comp.Shape.Radius * CrownPickScale, fid, true);
        foreach (var moon in _current.Comp.SkyBodies)
        {
            if (moon.InBelt) Test(SkyPlaceNow(moon), BeltMoonPickRadius(moon.Radius), moon.TargetId, true); // the ring of small moons: click to select, G to go
        }

        if (_parent != null) Test(_parent.Node.GlobalPosition, _parent.Node.Transform.Basis.Scale.X * _parent.Comp.Shape.Radius, _parent.FolderId, true);
        // The ground in front blocks what is behind it.
        var groundT = RayPlanet(o, d, surf.Radius);
        if (groundT is { } gt && gt < best) return (-1, false, true);
        return (id, sky, id < 0 && groundT != null);
    }

    /// <summary>A crown world's pick sphere is its drawn radius times this (a little generous at the rim); the far layer's occlusion uses the same.</summary>
    private const float CrownPickScale = 1.05f;

    /// <summary>A belt moon's pick sphere: this many times its radius, metres…</summary>
    private const float BeltMoonPickScale = 1.4f;

    /// <summary>…but never smaller than this, metres (small moons stay clickable); the far layer's occlusion uses the same.</summary>
    private const float BeltMoonPickMinMetres = 1.2f;

    /// <summary>A belt moon's pick radius, metres, from its drawn radius (metres).</summary>
    private static float BeltMoonPickRadius(float radius) => MathF.Max(radius * BeltMoonPickScale, BeltMoonPickMinMetres);

    /// <summary>
    /// Where a ray (origin <paramref name="o"/>, unit direction <paramref name="d"/>) first meets a sphere of radius
    /// <paramref name="r"/> round the origin (the current planet's centre), as a distance along the ray; null if it
    /// misses or the sphere is behind. The planet's occlusion test everywhere (names, picking, probes).
    /// </summary>
    private static float? RayPlanet(Godot.Vector3 o, Godot.Vector3 d, float r)
    {
        var b = o.Dot(d);
        var c = o.LengthSquared() - r * r;
        var disc = b * b - c;
        if (disc < 0) return null;
        var t = -b - MathF.Sqrt(disc);
        return t > 0 ? t : null;
    }

    // ------------------------------------------------------------------ focus and prompts

    /// <summary>The launcher pad under the traveller, if any.</summary>
    private PlanetLauncher? FocusLauncher()
    {
        if (_current == null) return null;
        foreach (var l in _current.Comp.Launchers)
        {
            if (PlanetShape.Angle(_walker.Up, l.Direction) * _current.Comp.Shape.Radius < PadRadius + 0.25f) return l; // 0.25 m of slack at the rim
        }

        return null;
    }

    /// <summary>A launcher pad's radius along the ground, metres: standing within it (plus a little slack) is standing on the pad.</summary>
    private const float PadRadius = 1.3f;

    // ---- the focus (what E acts on; by eye, rationale not recorded)
    /// <summary>An object is in reach within this distance to its edge, metres (its edge is 0.3 × its scale from its centre).</summary>
    private const float FocusReachMetres = 2.8f;

    /// <summary>Being straight ahead counts as this much nearer, metres (scaled by the cosine to it), so what you face wins
    /// over what is merely close.</summary>
    private const float FocusAheadBonusMetres = 0.8f;

    /// <summary>The object you last looked at closer (−1: none) and where you stood then: it stays the focus (PLANET-198,
    /// Core <see cref="ObjectFocus"/>) until you walk <see cref="HeldFocusWalkMetres"/> or its preview closes or moves on.</summary>
    private int _heldFocusNode = -1;
    private NVector3 _heldFocusFeet;

    /// <summary>The objects in reach this frame (reused: the focus runs every frame).</summary>
    private readonly List<FocusCandidate> _focusCandidates = [];

    /// <summary>Walking this far from where you looked closer lets the focus go back to the nearest, metres (a step; a
    /// gallery's browse-by-walking moves on within it).</summary>
    private const float HeldFocusWalkMetres = 0.5f;

    /// <summary>
    /// Every frame on a planet: what is in focus and what the prompt says. The pad you stand on wins; otherwise the best
    /// object in reach (nearest, favouring what is ahead; something behind you only when within 1 m); otherwise the
    /// telescope on the overlook or the bench. Standing on a pad also builds its world in full (<see cref="Prepare"/>).
    /// </summary>
    private void UpdateFocus()
    {
        var tree = _s.Tree;
        if (_current == null || tree == null) return;
        _focusLauncher = FocusLauncher();
        if (_focusLauncher is { } pad && pad.TargetId != _prepared)
        {
            _prepared = pad.TargetId;
            Prepare(pad.TargetId);
        }
        _focusItem = null;
        _focusTelescope = false;
        UpdateRootMarkGlow(); // PLANET-45: a root landmark's cue brightens as you come near (PlanetWorld.RootMark.cs)
        UpdateTelescopeCue(); // PLANET-55: the telescope's sign on approach (PlanetWorld.Bell.cs)
        _focusTelescopeFoot = _focusLighthouse = false; // set again below when nothing nearer is in focus (PlanetWorld.Bell.cs, .Whimsy.cs)
        UpdateSceneryCue(); // PLANET-75: the nearest answering piece of scenery shimmers (PlanetWorld.Whimsy.cs)
        if (_focusLauncher == null)
        {
            var r = _current.Comp.Shape.Radius;
            var items = _current.Comp.Items;
            // PLANET-198: what you just looked at closer stays the focus until you walk on or the preview moves on.
            if (_heldFocusNode >= 0 && (NVector3.Distance(_walker.Feet, _heldFocusFeet) > HeldFocusWalkMetres || !_previewPanel.Visible || _previewShownId != _heldFocusNode))
                _heldFocusNode = -1;
            var candidates = _focusCandidates;
            candidates.Clear();
            var held = -1;
            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var dist = PlanetShape.Angle(_walker.Up, it.Direction) * r - 0.3f * it.Scale;
                if (dist > FocusReachMetres) continue;
                var to = it.Direction - _walker.Up * NVector3.Dot(it.Direction, _walker.Up);
                var ahead = to.LengthSquared() > 1e-6f ? NVector3.Dot(NVector3.Normalize(to), _walker.Facing) : 1;
                candidates.Add(new FocusCandidate(i, dist, ahead));
                if (_heldFocusNode >= 0 && it.NodeId == _heldFocusNode) held = i;
            }

            var pick = ObjectFocus.Best(candidates, FocusReachMetres, FocusAheadBonusMetres, held); // Core: nearest, favouring ahead
            if (pick >= 0) _focusItem = items[pick];

            if (_focusItem == null && (OnOverlook || StandingOnBench())) _focusTelescope = true;
        }

        if (_focusLauncher is { } l && tree.Contains(l.TargetId))
        {
            // Names and link targets are filesystem text: literal (PLANET-153), and shortened past PromptNameChars.
            var name = PromptName(tree.DisplayName(l.TargetId));
            var linkShort = UiText.Lit(PlaceText.LinkShort(tree, tree[l.TargetId]));
            var what = l.IsParent ? $"{K("Space")} · fly back up to {name}"
                : l.IsLink ? (l.Followable ? $"{K("Space")} · follow the link to {name}" : $"{name}: this link can't be followed ({linkShort})")
                : $"{K("Space")} · fly to {name}";
            SetPrompt(what, l.IsParent ? "the way back" : l.IsLink ? $"a link · {linkShort}" : UiText.Lit(_s.Summary(l.TargetId)));
        }
        else if (_focusItem is { } it2)
        {
            if (it2.Kind == PlanetItemKind.Pile)
            {
                SetPrompt($"{K("E")} · list all {it2.HiddenCount:N0} more {UiText.Lit(PlaceText.CategoryName(it2.Category).ToLowerInvariant())} here", "too many to stand here one by one");
            }
            else if (tree.Contains(it2.NodeId))
            {
                var n = tree[it2.NodeId];
                var sel = _s.Selection.Selected == n.Id;
                // The twirl's preview is named before you do it (PLANET-43); opening stays Enter (or a double-click).
                // AD-94: a picture is looked at in FileScape first (E, a click; R or a double-click large); Windows is the
                // marked way out (↗). In a gallery the second line teaches walking along the easels, arrows included.
                // AD-93: the prompt is markup (key caps); the name and the detail are literal text.
                var isPicture = BrowseTargetOf(n.Id, sky: false) == BrowseTarget.Picture;
                var previewing = sel && _previewPanel.Visible;
                var file = PromptName(n.Name);
                var detail = UiText.Lit($"{PlaceText.CategoryName(FileCategories.Of(n.Name))} · {SizeFormat.Short(n.Size)}");
                if (isPicture && OnGallery) detail += previewing ? GalleryWalkCue : GallerySideCue;
                SetPrompt(
                    isPicture && previewing ? $"{K("R")} or click the picture · view it large   ·   {K("Enter")} · open with Windows ↗   ·   {K("E")} · close"
                    : isPicture ? $"{K("E")} or click · look at {file}   ·   double-click · view it large"
                    : previewing ? $"{K("Enter")} · open {file} with Windows ↗   ·   {K("E")} · close"
                    : $"{K("E")} · look closer at {file}   ·   or twirl ({K("Space")}, {K("Space")}) to preview",
                    detail);
            }
        }
        else if (_focusTelescope && OnBenchWorld)
        {
            SetPrompt("{E} · read the README   ·   or spin here: {Space}, {Space}", _benchEntries.Count > 0 ? $"the workbench · {_benchEntries.Count} key places in this project" : "the workbench");
        }
        else if (_focusTelescope)
        {
            SetPrompt(TelescopeTopPrompt, "the overlook · the telescope frames the worlds around this one"); // AD-85
        }
        else if (UpdateRootMarkFocus())
        {
            // PLANET-45: within reach of a root landmark; it set its own prompt (PlanetWorld.RootMark.cs)
        }
        else if (UpdateLandmarkApproachPrompt())
        {
            // PLANET-55/56/73/74: walking up to the telescope, at the bell tower or the lighthouse (PlanetWorld.Bell.cs)
        }
        else if (UpdateSceneryPrompt())
        {
            // PLANET-75: beside a piece of scenery that answers a twirl, while its prompt is still news (PlanetWorld.Whimsy.cs)
        }
        else if (FarSelectionPrompt() is { } far)
        {
            SetPrompt(far.Prompt, far.Detail); // AD-107 (D2): a far world selected (a click, ] or [): G goes, from the pad the planner chooses
        }
        else
        {
            SetPrompt("");
        }
    }

    /// <summary>E: act on the focus (look closer at an object, list a pile, read the README at the bench, look through the
    /// telescope, select a pad's world); E again on the open preview closes it.</summary>
    private void InspectFocus()
    {
        var tree = _s.Tree;
        if (tree == null || _current == null) return;
        if (_focusItem is { Kind: PlanetItemKind.Pile } pile)
        {
            OpenContents(pile.Category);
            _audio.Inspect();
            return;
        }

        if (_focusItem is { } it && it.NodeId >= 0)
        {
            // AD-94: E looks at the file in focus, or puts its preview away when it already shows it.
            var step = GalleryBrowse.On(BrowseNow, BrowseGesture.Inspect, BrowseTargetOf(it.NodeId, sky: false), it.NodeId);
            if (step.Has(BrowseEffect.ShowPreview)) InspectNode(it.NodeId); // selects, previews, and turns you to it
            else ApplyBrowse(step, it.NodeId);
            return;
        }

        if (_focusTelescope && OnBenchWorld)
        {
            ReadReadme("E");
            return;
        }

        if (_focusTelescope)
        {
            LookThroughTelescope(); // PLANET-73: the list, with the telescope's flare and a caption (PlanetWorld.Bell.cs)
            return;
        }

        if (_focusRootMark)
        {
            ToggleRootMarkPanel(); // PLANET-45: the landmark's panel; nothing runs until a row is chosen
            return;
        }

        if (_focusTelescopeFoot)
        {
            ClimbToTelescope(); // PLANET-73: E where the telescope's sign shows lifts you up beside it (PlanetWorld.Bell.cs)
            return;
        }

        if (_focusLighthouse)
        {
            LightLighthouse(); // PLANET-74: E or a twirl at its foot (PlanetWorld.Whimsy.cs)
            return;
        }

        if (_focusLauncher is { } l)
        {
            _s.Select(l.TargetId);
            _audio.Select();
        }
    }

    /// <summary>Selects a file in the session and shows its preview; the traveller turns to it.</summary>
    private void InspectNode(int id)
    {
        var tree = _s.Tree;
        if (tree == null || !tree.Contains(id)) return;
        _s.Select(id);
        _audio.Inspect();
        var n = tree[id];
        ShowPreview(tree, n);
        if (_current?.Comp.Items.FirstOrDefault(i => i.NodeId == id) is { } item)
        {
            var to = item.Direction - _walker.Up * NVector3.Dot(item.Direction, _walker.Up);
            if (to.LengthSquared() > 1e-6f) _walker.Teleport(_current.Comp.Surface, _walker.Up, NVector3.Normalize(to));
            _heldFocusNode = id; // PLANET-198: the prompt names what the preview shows until you walk on
            _heldFocusFeet = _walker.Feet;
        }
    }

    /// <summary>From the session (Destinations, the list): go and stand by it (a hop), or face its world in the sky.</summary>
    public void Approach(int id)
    {
        var tree = _s.Tree;
        if (tree == null || _current == null || !tree.Contains(id) || Busy) return;
        if (_current.Comp.Items.FirstOrDefault(i => i.NodeId == id) is { } item)
        {
            var (stand, facing) = StandPoint(item.Direction, item.Scale);
            StartHop(stand, facing, id);
            return;
        }

        if (_current.Comp.Launchers.FirstOrDefault(l => l.TargetId == id) is { } launcher)
        {
            // Hop onto the pad itself (ready to launch), facing the way you would have approached it; only the facing of
            // the stand point is used.
            var (stand, facing) = StandPoint(launcher.Direction, 0.1f);
            StartHop(launcher.Direction, facing, -1);
            _ = stand;
            return;
        }

        var n = tree[id];
        if (!n.IsDirectory && n.ParentId == _current.FolderId)
        {
            // Not standing here one by one (it is in a pile): hop to its pile and show it.
            var cat = FileCategories.Of(n.Name);
            if (_current.Comp.Items.FirstOrDefault(i => i.Kind == PlanetItemKind.Pile && i.Category == cat) is { } pile)
            {
                var (stand, facing) = StandPoint(pile.Direction, pile.Scale);
                StartHop(stand, facing, id);
                return;
            }

            InspectNode(id);
        }
    }

    /// <summary>
    /// Where to stand to look at something on the surface: 1.5 m plus 0.6 × <paramref name="size"/> away along the
    /// ground, on the side you are coming from, facing it. (Compare <see cref="StandFacing"/>, which stands you on the
    /// arrival meadow's side with 1.6 m; the two were tuned separately.)
    /// </summary>
    private (NVector3 Up, NVector3 Facing) StandPoint(NVector3 target, float size)
    {
        var r = _current!.Comp.Shape.Radius;
        var away = _walker.Up - target * NVector3.Dot(_walker.Up, target);
        if (away.LengthSquared() < 1e-6f) away = PlanetShape.Tangents(target).A;
        away = NVector3.Normalize(away);
        var off = (1.5f + size * 0.6f) / r;
        var stand = NVector3.Normalize(target * MathF.Cos(off) + away * MathF.Sin(off));
        var facing = target - stand * NVector3.Dot(target, stand);
        return (stand, NVector3.Normalize(facing));
    }

    /// <summary>
    /// F's way back (PLANET-123, AD-84): the camera heading before the last Face, while turning back still applies (the
    /// same world and selection, not moved or looked away, within the window: <see cref="FaceToggle{TView}"/>).
    /// </summary>
    private readonly FaceToggle<Godot.Vector3> _faceToggle = new();

    /// <summary>What the last F did, for probes: "face", "restore" or "" (nothing to face).</summary>
    public string LastFaceAction { get; private set; } = "";

    /// <summary>Where things stand for F's way back: this world, the selection, the feet (metres) and the camera's heading.</summary>
    private FaceToggle<Godot.Vector3>.Where FaceWhere() =>
        new(_current?.FolderId ?? -1, _s.Selection.Selected, _walker.Feet, Nv(_camFwd), _s.Now);

    /// <summary>
    /// F and the card's "Face it (F)": turn to face the selection (an object here, or its world in the sky); a second
    /// press, while it still applies, turns back to the heading you had before (PLANET-123). False when there is nothing
    /// on this world or in its sky to face (the caller says why: PLANET-87, never a silent no-op).
    /// </summary>
    public bool FaceSelection()
    {
        LastFaceAction = "";
        if (_s.Tree == null || _current == null) return false;
        if (_faceToggle.TryRestore(FaceWhere(), out var before))
        {
            _camFwd = before;
            _sinceOrbitSeconds = 0;
            LastFaceAction = "restore";
            _s.Toast("Turned back to your earlier view (F faces it again).");
            return true;
        }

        if (FacePoint(_s.Selection.Selected) is not { } p) return false;
        var prior = _camFwd;
        var up = Gd(_walker.Up);
        var to = p - Gd(_walker.Feet);
        to -= up * to.Dot(up);
        if (to.LengthSquared() > 1e-4f) _camFwd = to.Normalized();
        _sinceOrbitSeconds = 0;
        _faceToggle.Faced(FaceWhere(), prior);
        LastFaceAction = "face";
        return true;
    }

    /// <summary>Whether <see cref="FaceSelection"/> could face <paramref name="id"/>: an object on this world, a child world, the parent world, a belt moon or a far world drawn in its sky.</summary>
    public bool CanFace(int id) => _current != null && FacePoint(id) != null;

    /// <summary>Where <paramref name="id"/> is to be faced (world space), or null when it is not on this world or in its sky.</summary>
    private Godot.Vector3? FacePoint(int id)
    {
        if (_current == null || id < 0) return null;
        if (_current.Comp.Items.FirstOrDefault(i => i.NodeId == id) is { } it) return Gd(_current.Comp.Surface.PointAt(it.Direction));
        if (_children.TryGetValue(id, out var b)) return b.Node.GlobalPosition;
        if (_parent?.FolderId == id) return _parent.Node.GlobalPosition;
        if (_current.Comp.SkyBodies.FirstOrDefault(k => k.InBelt && k.TargetId == id) is { } moon) return SkyPlaceNow(moon);
        return SkyFarCentre(id); // a far world of the discovered universe drawn in this sky (AD-107), or null
    }

    /// <summary>Esc: close the planet's own overlays first (list, preview); false when there was nothing to close.</summary>
    public bool CloseOverlay()
    {
        if (_viewer.IsOpen) { _viewer.Close(); return true; }
        if (_contentsPanel.Visible) { CloseContents(); return true; }
        if (_previewPanel.Visible) { ClosePreview(); return true; }
        if (_benchPanel.Visible) { _benchPanel.Visible = false; return true; }
        if (_rootPanel.Visible) { CloseRootMarkPanel(); return true; }
        return false;
    }

    /// <summary>
    /// Closes the list, the bench's panel and the preview (a launch, a world switch), and the session's navigation dialogs
    /// (Open Location, the drawer), so nothing covers the flight (PLANET-41). The trip panel and the walkthrough's card stay:
    /// they guide the sequence.
    /// </summary>
    private void CloseOverlays()
    {
        CloseViewerForTravel(); // PLANET-96
        CloseContents();
        _benchPanel.Visible = false;
        CloseRootMarkPanel();
        ClosePreview();
        _s.DismissNavigationDialogs();
    }

    /// <summary>
    /// A frame in which you moved with the preview open (AD-94, <see cref="GalleryBrowse.OnWalk"/>): in a gallery the
    /// preview moves on to the picture now in focus (browsing by walking along the easels); it stays while you walk up to
    /// or stand by what it shows, and closes once you walk off. Not the bench's README while you are at the bench.
    /// </summary>
    private void CloseOverlaysOnMove()
    {
        // The README the bench showed stays open while you are at the bench (a spin is a move too).
        if (_benchPreviewId >= 0 && _s.Selection.Selected == _benchPreviewId && NearBench()) return;
        if (!_previewPanel.Visible || _viewer.IsOpen) return;
        var focus = _focusItem is { Kind: not PlanetItemKind.Pile } f ? f.NodeId : -1;
        var walk = new GalleryBrowse.Walk(focus, BrowseTargetOf(focus, sky: false) == BrowseTarget.Picture, OnGallery,
            GroundDistanceTo(_previewShownId), _previewOpenedDistance, FocusReachMetres);
        var step = GalleryBrowse.OnWalk(BrowseNow, walk);
        if (step.Has(BrowseEffect.ShowPreview)) PreviewFollows = focus;
        ApplyBrowse(step, focus >= 0 && step.Has(BrowseEffect.ShowPreview) ? focus : _previewShownId, quiet: true);
    }

    /// <summary>The last picture the preview moved on to while you walked along a gallery (probes; −1 before any).</summary>
    public int PreviewFollows { get; private set; } = -1;

    /// <summary>A footstep this close to a bell flower rings it, metres along the ground.</summary>
    private const float ChimeReachMetres = 1.6f;

    /// <summary>The audio files you walk past ring softly (a bell flower each; one per footstep at most).</summary>
    private void NoteFootstepNear()
    {
        if (_current == null) return;
        var r = _current.Comp.Shape.Radius;
        foreach (var it in _current.Comp.Items)
        {
            if (it.Category != FileCategory.Audio || it.NodeId < 0) continue;
            if (PlanetShape.Angle(_walker.Up, it.Direction) * r < ChimeReachMetres)
            {
                _audio.Chime(it.NodeId);
                _current.Visual?.Ring(it.NodeId);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ destinations (the shared drawer) and the planet's list

    /// <summary>The way back's colour in the Destinations drawer: a pale, cool blue, apart from the worlds' theme colours.</summary>
    private static readonly Color WayBackListColor = new(0.75f, 0.8f, 0.95f);

    /// <summary>The HUD's Destinations drawer, filled from this planet: the way back, then every world in its sky.</summary>
    public void UpdateDestinations()
    {
        var tree = _s.Tree;
        if (tree == null || _current == null || !_active) return;
        var items = new List<(int, string, Color, string, Texture2D?)>();
        if (_current.Comp.Launchers.FirstOrDefault(l => l.IsParent) is { } up)
        {
            items.Add((up.TargetId, $"Back up to {tree.DisplayName(up.TargetId)}", WayBackListColor, "The way back: the launcher behind the arrival meadow.", FileIcons.Get(IconKind.Up)));
        }

        foreach (var c in tree[_current.FolderId].Children.Where(c => tree[c].IsDirectory || tree[c].Kind == NodeKind.Link).Where(c => _s.IsVisible(tree[c])).OrderBy(c => tree[c].Name, NaturalNameOrder.Instance))
        {
            var n = tree[c];
            var shown = _current.Comp.Launchers.Any(l => l.TargetId == c) ? "a launcher on this planet" : _current.Comp.SkyBodies.Any(k => k.TargetId == c && k.InBelt) ? "a moon in the ring (select it, then G)"
                : SkyFarCentre(c) != null ? "far in the sky (point at it to name it; select it, then G)" : "not in the sky (select it, then G)"; // AD-107: an omitted child drawn in the far layer
            items.Add((c, $"{n.Name}   ·  {_s.Summary(c)}", PlanetArt.Palette(PlanetComposer.ThemeOf(tree, c)).Accent.Lightened(0.25f), $"{shown}. {tree.FullPath(c)}", FileIcons.Get(FileIcons.For(n))));
        }

        _s.Hud.SetDestinations(items, $"Worlds from {tree.DisplayName(_current.FolderId)} · {items.Count:N0}");
    }

    // ------------------------------------------------------------------ the session's state, for probes

    /// <summary>The planets' part of the probe state, a JSON fragment (",\"planets\":{…}"). Probes parse it: add fields, but
    /// do not rename or reformat the existing ones.</summary>
    public string StateJson()
    {
        if (!_active || _current == null) return ",\"planets\":null";
        var f = _walker.Feet;
        var sb = System.FormattableString.Invariant(
            $",\"planets\":{{\"folder\":{_current.FolderId},\"theme\":\"{_current.Comp.Theme}\",\"radius\":{_current.Comp.Shape.Radius:0.##},\"phase\":\"{_phase}\",\"transfers\":{Transfers},\"grounded\":{(_walker.Grounded ? "true" : "false")},\"height\":{_walker.Height.Value:0.###},\"feet\":[{f.X:0.###},{f.Y:0.###},{f.Z:0.###}],\"r\":{f.Length():0.###},\"jumps\":{_walker.Jumps},\"airJumps\":{_walker.AirJumps},\"focus\":{FocusNodeId},\"onOverlook\":{(OnOverlook ? "true" : "false")},\"prompt\":\"{Esc(PromptText)}\",\"items\":{_current.Comp.Items.Count},\"launchers\":{_current.Comp.Launchers.Count},\"children\":{_children.Count},\"parent\":{_parent?.FolderId ?? -1},\"previewOpen\":{(_previewPanel.Visible ? "true" : "false")},\"listOpen\":{(_contentsPanel.Visible ? "true" : "false")},\"maxRollRate\":{_maxRollRateDegreesPerSecond:0.#},\"camYaw\":{CameraHeadingDegrees():0.##},\"camPitch\":{_camPitchDegrees:0.##},\"viewPitch\":{ViewPitchDegrees:0.##},\"arrivalFraming\":{_arrival01:0.###},\"overlookView\":{_overlook01:0.###},\"orbiting\":{(_orbiting ? "true" : "false")},\"overview\":{(_universe != null ? "true" : "false")},\"uniYaw\":{_uniYaw:0.###},\"uniPitch\":{_uniPitch:0.###},\"guiFocus\":\"{Esc(GetViewport().GuiGetFocusOwner()?.GetType().Name ?? "")}\",\"character\":\"{_character.Kind}\",\"band\":{_character.Band},\"depth\":{_character.Depth},\"benchWorld\":{(OnBenchWorld ? "true" : "false")},\"benchRevealed\":{(_benchRevealed ? "true" : "false")},\"benchEntries\":{_benchEntries.Count},\"benchPanel\":{(_benchPanel.Visible ? "true" : "false")},\"benchBearing\":{BenchBearing().Degrees:0.#},\"benchDistance\":{BenchBearing().Metres:0.##},\"onBench\":{(StandingOnBench() ? "true" : "false")},\"arrivals\":{Arrivals(_current.FolderId)},\"audioSkips\":{_audio.Skips},\"audioQueuedMs\":{_audio.QueuedSeconds * 1000:0},\"audio\":{_audio.DiagnosticsJson()},{RootMarkStateJson()}{HeadingStateJson()}{LandmarkStateJson()}{HazardStateJson()}{DiscoveryStateJson()}{CensusStateJson()}{MusicStateJson()}{CelestialStateJson()}{DepartureStateJson()}{GalleryStateJson()}\"worldOnScreen\":{(ClickableWorld() is { } cw ? $"[{cw.Id},{cw.Centre.X:0},{cw.Centre.Y:0}]" : "null")}}}");
        return sb;
    }

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
}
