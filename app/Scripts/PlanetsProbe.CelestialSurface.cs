using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App;

/// <summary>
/// The surface's and the flights' part of <c>planets-celestial</c> (CMOT-2, CMOT-6, CMOT-9, CMOT-11..13; since AD-107 the
/// living surface sky's LSKY-2, LSKY-4, LSKY-7 caps and bounds): what the worlds in the sky do, seen from the arrival meadow,
/// through the telescope and on a flight. It measures what is drawn (nodes, names, picks, route beads) against the model's
/// bounds (each crown world within its drift's reach of its pad's bearing, never below its composed height, clear of the
/// others; the world above still while you stand there), and takes the stills the look is judged by: one camera at 0, 2, 5
/// and 10 minutes on the Starter Sky, and 0 and 5 minutes on its other kinds of world.
/// <para>
/// Minutes pass by [direct] skips of the clock, which move the stars as well, so a still is what a player would see then.
/// Each part starts and ends on the Starter Sky's surface, with the clock where a player's would be (never behind).
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>Standing still, a crown world's centre may move at most this fast on screen, pixels per second at a 900 px tall window (LSKY-2; CMOT-4's 0.45 superseded by AD-107).</summary>
    private const float CelestialSurfaceLimitPxPerSecond = 2f;

    /// <summary>A belt moon may move at most this fast from any vantage, pixels per second at 900 px (LSKY-2).</summary>
    private const float CelestialBeltLimitPxPerSecond = 2f;

    /// <summary>Standing still, the world above moves no more than this, pixels per second (LSKY-7: still; a rounding allowance).</summary>
    private const float CelestialAboveStillPxPerSecond = 0.01f;

    /// <summary>After three minutes something in view (a world or the backdrop) has moved at least this far on screen, pixels at 900 px.</summary>
    private const float CelestialNoticeablePixels = 25f;

    /// <summary>A name may stand this far from where its world is, pixels, and a trail's end this far from the touchdown point, metres (CMOT-9).</summary>
    private const float CelestialNamePixels = 1f, CelestialRouteEndMetres = 0.03f;

    /// <summary>A drawn crown world may stray beyond its drift's reach (bearing) or below its composed height by this much, degrees (float rounding).</summary>
    private const float CelestialAngleDegrees = 0.01f;

    private async Task CelestialSurfaceSteps()
    {
        var root = App.Navigator.Current;
        _recording = true; // the landing's step on screen is followed frame by frame (PlanetsProbe.cs)
        await CelestialSurfaceFlight(root);
        await CelestialStills();
        await CelestialTelescope();
        await CelestialOtherWorlds(root);
        _recording = false;
    }

    /// <summary>
    /// [direct] Moves the time of the view shown to <paramref name="minutes"/> after the start: on the surface its own time
    /// (the overview's moves by as much), in the overview the overview's alone (a stay there, which the surface does not see:
    /// AD-107). The worlds and the sky follow in the next frame.
    /// </summary>
    private async Task CelestialTo(double minutes)
    {
        if (P.UniverseOpen) P.AdvanceCelestial(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(P.CelestialTime.Seconds), surface: false);
        else P.AdvanceCelestial(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(P.CelestialTime.SurfaceSeconds));
        await Frames(3);
    }

    /// <summary>Stands on the arrival meadow with the arrival's camera, everything at rest.</summary>
    private async Task CelestialStand()
    {
        var c = P.Composition!;
        App.Selection.Select(-1, recordHistory: false); // [direct] no card in the stills
        P.Walker.Teleport(c.Surface, c.Arrival.Up, c.Arrival.Facing); // [direct] the meadow, facing as you arrive
        P.FaceCameraAlong(c.Arrival.Facing);
        await Until(() => P.CameraSettled, 8);
        await Seconds(1.5);
    }

    /// <summary>
    /// The drawn places of the world's crown against its composition (LSKY-4): each world at its composed distance from the
    /// planet's centre, off its pad's bearing by no more than its drift's reach, never below its composed height (unless it
    /// sits within that reach of the pole, where the loop goes over), and clear of every other crown world by the drift margin.
    /// </summary>
    private void CelestialCrownCheck(string when)
    {
        var comp = P.Composition!;
        var (worlds, beyond, lower, radial, closest, slack) = (0, 0f, 0f, 0f, float.MaxValue, float.MaxValue);
        var margin = P.CelestialTuning.Surface.Motion.DriftClearanceMargin.Value;
        var ids = P.ChildWorldIds.ToList();
        float Radius(int id) => comp.SkyBodies.FirstOrDefault(k => k.TargetId == id && !k.InBelt && !k.IsParent)?.Radius ?? 0;
        foreach (var id in ids)
        {
            if (P.SkyPlaces(id) is not { } at) continue;
            worlds++;
            var reach = Mathf.RadToDeg((float)P.SkyCrownMotion(id).DriftRadians);
            var (c, n) = (at.Composed.Normalized(), at.Now.Normalized());
            var east = Vector3.Up.Cross(c);
            if (east.LengthSquared() > 1e-4f) beyond = Mathf.Max(beyond, Mathf.RadToDeg(Mathf.Asin(Mathf.Abs(east.Normalized().Dot(n)))) - reach);
            if (Mathf.RadToDeg(c.AngleTo(Vector3.Up)) > 2 * reach * (float)P.SkyMotionModel.DriftReachFactor) lower = Mathf.Max(lower, Mathf.RadToDeg(Mathf.Asin(c.Y) - Mathf.Asin(n.Y)));
            radial = Mathf.Max(radial, Mathf.Abs(at.Now.Length() - at.Composed.Length()));
            foreach (var other in ids)
            {
                if (other == id || P.SkyPlaces(other) is not { } o) continue;
                // Against the composed gap too: a crowded world may compose two worlds closer than the margin (or touching); the drift must not bring them closer.
                var (now, composed) = (at.Now.DistanceTo(o.Now) - Radius(id) - Radius(other), at.Composed.DistanceTo(o.Composed) - Radius(id) - Radius(other));
                closest = Mathf.Min(closest, now);
                slack = Mathf.Min(slack, now - Mathf.Min(composed, margin));
            }
        }

        Check(P.GroundTransform == Transform3D.Identity, $"{when}: the world you stand on has not moved");
        var (ground, sky) = P.ShadowCasters;
        Check(sky == 0 && ground > 0, $"  its {ground} parts with shadows are the only ones: nothing in the sky casts one ({sky})");
        if (worlds == 0)
        {
            Log($"  {when}: it has no worlds of its own in its sky");
            return;
        }

        Check(beyond < CelestialAngleDegrees && lower < CelestialAngleDegrees && radial < 0.01f && (worlds < 2 || slack >= -1e-3f),
            F($"{when}: at surface t {P.SurfaceNow / 60:0.00} min the crown's {worlds} worlds keep their pads (beyond their drift's reach by {beyond:+0.000;-0.000}° at most), none below its composed height ({lower:+0.000;-0.000}°), distances from the planet within {radial * 1000:0.0} mm; the closest two {(worlds < 2 ? "-" : F($"{closest:0.00}"))} m apart, no pair closer than the lesser of its composed gap and {margin} m (slack {(worlds < 2 ? "-" : F($"{slack:+0.00;-0.00}"))} m)"));
    }

    /// <summary>The names over worlds stand on them, and a click at each world's centre would pick that world.</summary>
    private void CelestialNamesAndPicks(string when, bool namesExpected = false)
    {
        var (names, offName, picks, missed) = (0, 0f, 0, new List<string>());
        var view = App.GetViewport().GetVisibleRect();
        foreach (var id in P.WorldsInView())
        {
            if (App.Signs.ShownAnchors.TryGetValue(WorldSignOffset - id, out var shown) && P.WorldAnchor(id) is { } top)
            {
                names++;
                var at = P.Camera.UnprojectPosition(top);
                if (at.Y < 60) at = P.WorldOnScreen(id).Centre; // a world high in the view is named on itself (PlanetWorld.Overlay)
                offName = Mathf.Max(offName, shown.DistanceTo(at));
            }

            var (c, r) = P.WorldOnScreen(id);
            if (r < 2 || !view.HasPoint(c)) continue;
            picks++;
            // Something nearer (a pad, an object, a nearer world) may rightly take the click: only another world behind would be a miss.
            var hit = P.Pick(c);
            if (hit.Id != id && (hit.Id < 0 || hit.Sky)) missed.Add($"{Tree.DisplayName(id)} → {(hit.Id < 0 ? "nothing" : Tree.DisplayName(hit.Id))}");
        }

        if (names > 0 || namesExpected) Check(names > 0 && offName <= CelestialNamePixels, F($"{when}: {names} worlds are named, the names within {offName:0.00} px of their worlds"));
        if (picks == 0) Log($"  {when}: no world in view to click");
        else Check(missed.Count == 0, $"{when}: a click at the centre of each of {picks} worlds in view picks it{(missed.Count > 0 ? " — not: " + string.Join(", ", missed) : "")}");
    }

    // ------------------------------------------------------------------ flights

    /// <summary>CMOT-11, CMOT-12: out and back after the sky has moved on; each landing stays in place, feet first, and its trail stays on the worlds.</summary>
    private async Task CelestialSurfaceFlight(int root)
    {
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        await CelestialTo(7);
        foreach (var (key, to, name) in new[] { (Godot.Key.G, target, "Garden Photos"), (Godot.Key.Backspace, root, "the Starter Sky") })
        {
            if (key == Godot.Key.G) App.Selection.Select(target); // [direct] the selection a click makes
            await Frames(2);
            var (landings, resettles) = (P.LandingResettles, P.SkyResettles);
            await Fly(key, to, name);
            Check(P.LandingResettles == landings, "  the world you left hangs exactly where it was drawn in the landing frame");
            if (P.SkyResettles > resettles) Log($"  a listing that came during the flight now eases {P.LastSkyResettle}");
            Check(P.LastLandingUpError < 2f, F($"  feet first: the flight's up is {P.LastLandingUpError:0.00}° from the ground's at touchdown"));
            await Seconds(1.5);
            CelestialCrownCheck($"after landing on {name}");
            Check(P.LargestRouteEndGapMetres is >= 0 and < CelestialRouteEndMetres, F($"  the remembered route ends {P.LargestRouteEndGapMetres * 100:0.0} cm from the touchdown point, at t {P.CelestialNow / 60:0.00} min"));
            if (to == target)
            {
                // The world above is still in full here, large and close: its trees' shadows crossed this meadow once.
                await Until(() => P.CameraSettled, 8);
                await Seconds(5); // the arrival's title has gone
                foreach (var minutes in new[] { 0, 3 })
                {
                    P.AdvanceCelestial(TimeSpan.FromMinutes(minutes)); // [direct]
                    await Frames(30);
                    await Shot($"celestial-after-a-flight-{minutes}min");
                }
            }

            var before = P.LargestRouteEndGapMetres;
            P.AdvanceCelestial(TimeSpan.FromMinutes(7)); // [direct]
            await Frames(2);
            Check(P.LargestRouteEndGapMetres < CelestialRouteEndMetres && before >= 0, F($"  and {P.LargestRouteEndGapMetres * 100:0.0} cm from it seven minutes on, with the same {P.RouteBeadCount} beads"));
        }
    }

    // ------------------------------------------------------------------ the stills

    /// <summary>CMOT-4, CMOT-6, CMOT-9: one camera on the meadow at 0, 2, 5 and 10 minutes; what moved, and what did not.</summary>
    private async Task CelestialStills()
    {
        await CelestialStand();
        await CelestialTo(0);
        await Frames(30);
        var feet = P.Walker.Feet;
        var cam = P.Camera.GlobalTransform;
        var scale = 900f / App.GetViewport().GetVisibleRect().Size.Y; // from viewport units to pixels of a 900 px tall window

        var at0 = P.WorldsInView().ToDictionary(id => id, id => P.WorldOnScreen(id).Centre);
        P.AdvanceCelestial(TimeSpan.FromSeconds(10));
        await Frames(2);
        var rates = at0.Select(w => (World: w.Key, At: w.Value, Rate: P.WorldOnScreen(w.Key).Centre.DistanceTo(w.Value) / 10 * scale)).OrderByDescending(w => w.Rate).ToList();
        var fastest = rates[0].Rate;
        Log(F($"the Starter Sky's crown drifts on loops of {P.CelestialTuning.Surface.Motion.FastestDrift.TotalMinutes:0}–{P.CelestialTuning.Surface.Motion.SlowestDrift.TotalMinutes:0} min: {string.Join(", ", rates.Select(w => F($"{Tree.DisplayName(w.World)} at ({w.At.X:0},{w.At.Y:0}) {w.Rate:0.00} px/s")))}"));
        Check(fastest <= CelestialSurfaceLimitPxPerSecond, F($"standing on the Starter Sky the fastest of {at0.Count} worlds in view moves {fastest:0.00} px/s (LSKY-2: at most {CelestialSurfaceLimitPxPerSecond} px/s)"));
        await CelestialTo(3);
        var shift = at0.Select(w => P.WorldOnScreen(w.Key).Centre.DistanceTo(w.Value) * scale).Order().ToList();
        Check(shift[^1] >= CelestialNoticeablePixels, F($"after three minutes they have moved {shift[0]:0}–{shift[^1]:0} px (median {shift[shift.Count / 2]:0})"));

        // No rest (LSKY-3, the crown's part): over 45 minutes in steps of one, the farthest any world moves in three.
        var track = new List<Dictionary<int, Vector2>>();
        for (var minute = 0; minute <= 45; minute++)
        {
            await CelestialTo(minute);
            track.Add(at0.Keys.ToDictionary(id => id, id => P.WorldOnScreen(id).Centre));
        }

        var threes = Enumerable.Range(0, track.Count - 3).Select(m => (From: m, Pixels: at0.Keys.Max(id => track[m + 3][id].DistanceTo(track[m][id]) * scale))).ToList();
        var (fast, slow) = (threes.MaxBy(w => w.Pixels), threes.MinBy(w => w.Pixels));
        Check(slow.Pixels >= CelestialNoticeablePixels, F($"over 45 minutes the farthest a crown world moves in three of them is {fast.Pixels:0} px (from minute {fast.From}) and never less than {slow.Pixels:0} px (from minute {slow.From}): no rest"));

        foreach (var minutes in new[] { 0, 2, 5, 10 })
        {
            await CelestialTo(minutes);
            await Seconds(0.5); // the names' fades
            CelestialCrownCheck($"{minutes} min");
            CelestialNamesAndPicks($"{minutes} min");
            await Shot($"celestial-surface-{minutes:00}min");
        }

        var moved = NVector3.Distance(feet, P.Walker.Feet);
        var camMoved = cam.Origin.DistanceTo(P.Camera.GlobalPosition);
        var camTurned = Mathf.RadToDeg((-cam.Basis.Z).AngleTo(-P.Camera.GlobalBasis.Z));
        Check(moved < 1e-4f && camMoved < 1e-3f && camTurned < 0.05f, F($"ten minutes moved the feet {moved * 1000:0.000} mm, the camera {camMoved * 1000:0.000} mm and {camTurned:0.000}°"));

    }

    // ------------------------------------------------------------------ the telescope

    /// <summary>CMOT-12: the telescope stays on its world while ten minutes pass with the view open.</summary>
    private async Task CelestialTelescope()
    {
        if (!await ClimbToTelescope()) return;
        await CelestialTo(7);
        // Towards the world nearest to the overlook, so worlds whose pads are out of view carry their own names.
        var near = P.ChildWorldIds.MinBy(id => P.SkyTransform(id)!.Value.Origin.DistanceTo(Planets.PlanetWorld.Gd(P.Walker.Feet)));
        P.AimCameraAlong(FlatTowards(P.SkyTransform(near)!.Value.Origin));
        await Until(() => P.CameraSettled, 4);
        await Seconds(2.5); // the overlook's view rises again
        CelestialNamesAndPicks("from the overlook, 7 min", namesExpected: true);
        await Shot("celestial-overlook-07min");
        App.Selection.Select(-1, recordHistory: false); // [direct]
        await Key(Godot.Key.E);
        await Until(() => P.TelescopeViewOpen, 2);
        await Seconds(1.6); // the rise and the swing
        var target = P.TelescopeTargetId;
        var before = P.TelescopeAimErrorDegrees;
        var pixels = P.WorldOnScreen(target).Centre;
        var seen = P.WorldsInView().Contains(target);
        await Shot("celestial-telescope-open");
        // AD-107 review: the telescope's survey owns clicks and G, so far bodies are drawn in it but offered for no hover,
        // name or pick (a far name saying "G: go" that G would not reach).
        var drawnFar = P.FarDrawnInView();
        var hoveredFar = 0;
        foreach (var (_, at) in drawnFar.Take(6))
        {
            P.ProbePointer = at;
            await Frames(3);
            if (P.IsFarWorld(P.HoveredNodeId) || P.FarSignsOffered.Count > 0) hoveredFar++;
        }

        P.ProbePointer = null;
        await Frames(2);
        Check(P.FarWorldsNow().Count == 0 && hoveredFar == 0,
            F($"in the telescope far bodies are drawn ({drawnFar.Count} in view) but none is a pick candidate ({P.FarWorldsNow().Count}) or hovered and named with the pointer on it ({hoveredFar} of {Math.Min(6, drawnFar.Count)})"));
        P.AdvanceCelestial(TimeSpan.FromMinutes(10)); // [direct]
        await Seconds(1.0);
        Check(target >= 0 && P.TelescopeTargetId == target && P.TelescopeAimErrorDegrees is >= 0 and < 4f,
            F($"the telescope keeps {Tree.DisplayName(target)} framed over ten minutes: {before:0.0}° off before, {P.TelescopeAimErrorDegrees:0.0}° after; on screen it stands {pixels.DistanceTo(P.WorldOnScreen(target).Centre):0} px from where it was"));
        // The overlook is away from the pole the worlds turn about, so a world low over its horizon can rise or set while you look.
        Log($"  the planet {(seen ? "does not hide" : "hides")} the middle of {Tree.DisplayName(target)} as the view opens, and {(P.WorldsInView().Contains(target) ? "does not hide" : "hides")} it ten minutes on");
        await Shot("celestial-telescope-10min-on");
        await Key(Godot.Key.Escape);
        await Until(() => !P.TelescopeViewOpen, 2);
        await Until(() => P.CameraSettled, 3);
    }

    // ------------------------------------------------------------------ the other kinds of world

    /// <summary>CMOT-9, CMOT-13, CMOT-18: a crowded world with a belt, a repository, hazard worlds (one nested) and an ordinary nested one, at 0 and 5 minutes.</summary>
    private async Task CelestialOtherWorlds(int root)
    {
        (string Path, Func<Task>? Then)[] worlds =
        [
            ("Constellations", CelestialBelt),
            ("Lantern Workshop", CelestialRearranged),
            ("Event Horizon", null),
            (@"Event Horizon\Debris Field", null),
            (@"Long Way Down\Meadow Gate", null),
        ];
        foreach (var (path, then) in worlds)
        {
            await GoToPath(Tree.FullPath(root) + @"\" + path);
            await Until(() => Tree.FullPath(App.Navigator.Current).EndsWith(path, StringComparison.OrdinalIgnoreCase) && !P.Busy, 15);
            if (!Check(Tree.FullPath(App.Navigator.Current).EndsWith(path, StringComparison.OrdinalIgnoreCase), $"went to {path}")) continue;
            await WaitOwnListing(path, "its sky is measured");
            await Seconds(1.0);
            await CelestialStand();
            var name = path.Split('\\')[^1].ToLowerInvariant().Replace(' ', '-');
            foreach (var minutes in new[] { 0, 5 })
            {
                await CelestialTo(minutes);
                await Seconds(0.5);
                CelestialCrownCheck($"{path}, {minutes} min");
                CelestialNamesAndPicks($"{path}, {minutes} min");
                await Shot($"celestial-{name}-{minutes}min");
            }

            await CelestialParentLook(path, name);
            if (then != null) await then();
        }

        await GoToPath(Tree.FullPath(root));
        await Until(() => App.Navigator.Current == root && !P.Busy, 15);
        await Until(() => P.CameraSettled, 8);
        Check(App.Navigator.Current == root, "back on the Starter Sky");
    }

    /// <summary>The world above, turned to: the largest thing in the sky holds still while you stand below it (LSKY-7), and a still of it at 0 and 5 minutes.</summary>
    private async Task CelestialParentLook(string path, string name)
    {
        var parent = Tree[App.Navigator.Current].ParentId;
        if (P.SkyTransform(parent) is not { } rest) return;
        await CelestialTo(0);
        P.AimCameraAlong(FlatTowards(rest.Origin));
        await Until(() => P.CameraSettled, 4);
        var pitch = P.ChosenPitchDegrees;
        await DragCamera(new Vector2(0, -400)); // look up at it, as far as the camera goes
        await Seconds(1.0);
        // Its centre is far off screen and it fills much of the view, so what is followed is its ground: points of it under a
        // grid over the window, ten seconds on. Its near side passes faster than its centre turns.
        var view = App.GetViewport().GetVisibleRect().Size;
        var spots = new List<(Vector3 Local, Vector2 From)>();
        for (var i = 1; i < 16; i++)
        {
            for (var j = 1; j < 9; j++)
            {
                var at = new Vector2(view.X * i / 16, view.Y * j / 9);
                if (P.Pick(at).Id == parent && P.WorldPointAt(parent, at) is { } local) spots.Add((local, at));
            }
        }

        P.AdvanceCelestial(TimeSpan.FromSeconds(10));
        await Frames(2);
        var now = P.SkyTransform(parent)!.Value;
        var rates = spots.Select(q => P.Camera.UnprojectPosition(now * q.Local).DistanceTo(q.From) / 10 * 900 / view.Y).Order().ToList();
        if (rates.Count > 0) Check(rates[^1] <= CelestialAboveStillPxPerSecond, F($"{path}: the world above covers {spots.Count} of 120 spots of the view; standing here its ground moves {rates[0]:0.000}–{rates[^1]:0.000} px/s (LSKY-7: still); view {P.ViewPitchDegrees:+0;-0}°"));
        else Log(F($"{path}: the world above is not in this view ({P.ViewPitchDegrees:+0;-0}°)"));
        foreach (var minutes in new[] { 0, 5 })
        {
            await CelestialTo(minutes);
            await Shot($"celestial-{name}-parent-{minutes}min");
        }

        for (var i = 0; i < 4 && Mathf.Abs(P.ChosenPitchDegrees - pitch) > 0.5f; i++)
        {
            await DragCamera(new Vector2(0, (pitch - P.ChosenPitchDegrees) / DragDegreesPerPixel)); // back down
            await Frames(10);
        }
    }

    /// <summary>The level direction from the traveller towards a point.</summary>
    private NVector3 FlatTowards(Vector3 point)
    {
        var up = P.Walker.Up;
        var to = Planets.PlanetWorld.Nv(point) - P.Walker.Feet;
        return NVector3.Normalize(to - up * NVector3.Dot(to, up));
    }

    /// <summary>
    /// The belt of small moons, eight minutes on: each moon in view is picked where it is drawn, by a click too, and named
    /// there. Where it is drawn is read back from the drawn belt (<c>BeltMoonDrawn</c>), not from the model picking uses. Then
    /// the same belt from a world below, where it hangs large and close: how fast its moons pass (CMOT-4).
    /// </summary>
    private async Task CelestialBelt()
    {
        var c = P.Composition!;
        var moons = c.SkyBodies.Where(k => k.InBelt).ToList();
        if (!Check(moons.Count > 0, $"Constellations has a belt ({moons.Count} moons)")) return;
        await CelestialTo(8); // 12° along its ring at 1.5°/min
        var here = App.Navigator.Current;
        Vector3 Drawn(int id) => P.BeltMoonDrawn(here, id) ?? default;
        var apart = moons.Max(m => Drawn(m.TargetId).DistanceTo(P.SkyPlaces(m.TargetId)!.Value.Now));
        var carried = moons.Min(m => Drawn(m.TargetId).DistanceTo(P.SkyPlaces(m.TargetId)!.Value.Composed));
        var (turns, belt) = P.CurrentBelt;
        Check(apart < 0.01f && (turns ? carried > 0.5f : carried < 0.01f), F($"the {moons.Count} moons are drawn where they are picked and named (within {apart * 1000:0.0} mm); the belt {(turns ? "turns" : "holds still: it would meet a world")}, {Mathf.RadToDeg((float)belt):0.0}° along its ring, every moon {carried:0.0} m or more from its usual place"));
        // Look at the moon that stands highest, where the planet and the pads are out of the way.
        var high = moons.MaxBy(m => Drawn(m.TargetId).Y)!;
        P.AimCameraAlong(FlatTowards(Drawn(high.TargetId)));
        await Until(() => P.CameraSettled, 4);
        await Seconds(1.0);
        var view = App.GetViewport().GetVisibleRect().Grow(-60);
        var (seen, missed, clicked, covered) = (0, 0, -1, 0);
        var crown = P.ChildWorldIds.ToHashSet();
        var misses = new List<string>();
        foreach (var m in moons)
        {
            var now = Drawn(m.TargetId);
            if (P.Camera.IsPositionBehind(now)) continue;
            var at = P.Camera.UnprojectPosition(now);
            if (!view.HasPoint(at)) continue;
            var hit = P.Pick(at);
            if (hit.Id < 0) continue; // behind the ground
            // A crown world nearer the camera than the moon covers it there: picking that world is right (AD-107: the crown
            // drifts, so which moon a world covers changes with time).
            if (hit.Id != m.TargetId && crown.Contains(hit.Id) && P.SkyTransform(hit.Id) is { } w && P.Camera.GlobalPosition.DistanceTo(w.Origin) < P.Camera.GlobalPosition.DistanceTo(now))
            {
                covered++;
                continue;
            }

            seen++;
            if (hit.Id != m.TargetId) { missed++; misses.Add(F($"moon #{m.TargetId} at ({at.X:0},{at.Y:0}) picked #{hit.Id}")); }
            else if (clicked < 0 && at.Y > 200 && at.X < view.Size.X * 0.7f) clicked = m.TargetId; // clear of the bars and the card, where its name has room
        }

        Check(missed == 0 && seen > 0, F($"{seen} belt moons are in view eight minutes on ({covered} more behind a nearer crown world); {missed} are not picked where they are drawn{(misses.Count > 0 ? ": " + string.Join("; ", misses) : "")}"));
        await Shot("celestial-constellations-belt-08min");
        if (clicked < 0)
        {
            Log("SKIP the click on a moon: none in view");
            await CelestialBeltFromBelow(here, moons.Select(m => m.TargetId).ToList());
            return;
        }

        await ClickWorldAt(P.Camera.UnprojectPosition(Drawn(clicked)));
        P.ProbePointer = P.Camera.UnprojectPosition(Drawn(clicked)); // [direct] the pointer rests on it
        await Frames(3);
        var drawn = P.Camera.UnprojectPosition(Drawn(clicked));
        var named = App.Signs.ShownAnchors.TryGetValue(clicked, out var name);
        await Shot("celestial-constellations-moon-named");
        Check(App.Selection.Selected == clicked && named && name.DistanceTo(drawn) < 40, F($"a click selects {Tree.DisplayName(clicked)}, and its name stands {(named ? name.DistanceTo(drawn) : -1):0} px from it (over its rim)"));
        P.ProbePointer = null;
        App.Selection.Select(-1, recordHistory: false); // [direct]
        await CelestialBeltFromBelow(here, moons.Select(m => m.TargetId).ToList());
    }

    /// <summary>Down to The Teacup by a flight, which keeps the world you left in full with its belt: how fast the moons in view move there, then home again.</summary>
    private async Task CelestialBeltFromBelow(int belted, List<int> moons)
    {
        var child = Child(belted, "The Teacup");
        if (!Check(child >= 0, "Constellations has The Teacup")) return;
        App.Selection.Select(child); // [direct] the selection a click makes
        await Frames(2);
        await Fly(Godot.Key.G, child, "The Teacup");
        await CelestialStand();
        await CelestialTo(0);
        CelestialCrownCheck("The Teacup, reached by a flight");
        var (fastest, seen, where, best) = (0f, new HashSet<int>(), default(Vector2), (Facing: default(NVector3), Moons: 0));
        var view = App.GetViewport().GetVisibleRect();
        var around = P.Walker.Facing;
        for (var quarter = 0; quarter < 4; quarter++, around = NVector3.Cross(P.Walker.Up, around))
        {
            P.AimCameraAlong(around);
            await Until(() => P.CameraSettled, 4);
            await Frames(10);
            // Seen: in the view, with neither this world nor the one above in front, nor a thing on this one.
            var before = new Dictionary<int, Vector3>();
            foreach (var moon in moons)
            {
                if (P.BeltMoonDrawn(belted, moon) is { } at && !P.Camera.IsPositionBehind(at) && view.HasPoint(P.Camera.UnprojectPosition(at)) && P.Pick(P.Camera.UnprojectPosition(at)) is { Id: < 0 } or { Sky: true } && !P.HiddenByWorlds(at)) before[moon] = at;
            }

            P.AdvanceCelestial(TimeSpan.FromSeconds(10)); // [direct]
            await Frames(2);
            foreach (var (moon, from) in before)
            {
                var at = P.Camera.UnprojectPosition(from); // both places through one camera: it may still be settling
                var rate = P.Camera.UnprojectPosition(P.BeltMoonDrawn(belted, moon)!.Value).DistanceTo(at) / 10 * 900 / view.Size.Y;
                if (rate > fastest) (fastest, where) = (rate, at);
                seen.Add(moon);
            }

            if (before.Count > best.Moons) best = (around, before.Count);
            await CelestialTo(0);
        }

        if (seen.Count == 0)
        {
            Log("SKIP the moons seen from below: none in view");
        }
        else
        {
            Check(fastest <= CelestialBeltLimitPxPerSecond, F($"from a world below, {seen.Count} moons of the world above are in view round the traveller: the fastest moves {fastest:0.00} px/s along its ring (LSKY-2: at most {CelestialBeltLimitPxPerSecond} px/s), at ({where.X:0},{where.Y:0})"));
            P.AimCameraAlong(best.Facing);
            await Until(() => P.CameraSettled, 4);
            await Seconds(5); // the arrival's title has gone
            foreach (var minutes in new[] { 0, 5 })
            {
                await CelestialTo(minutes);
                await Shot($"celestial-teacup-moons-{minutes}min");
            }
        }

        await Fly(Godot.Key.Backspace, belted, "Constellations");
    }

    /// <summary>
    /// CMOT-13: a listing that takes a world out of Lantern Workshop's sky and then brings it back gives the others other
    /// places: they go there without a step, while they drift. [direct] The listing marks src as hidden, in memory only.
    /// </summary>
    private async Task CelestialRearranged()
    {
        var src = Child(App.Navigator.Current, "src");
        if (!Check(src >= 0, "Lantern Workshop has src")) return;
        await CelestialStand();
        foreach (var hide in new[] { true, false })
        {
            var (before, folders) = (P.SkyResettles, P.ChildWorldIds.Count());
            var last = P.ChildWorldIds.ToDictionary(id => id, id => P.SkyTransform(id)!.Value.Origin);
            var start = new Dictionary<int, Vector3>(last);
            await Until(() => Tree.BackgroundReaders == 0, 5);
            var batch = new ScanBatch();
            batch.DirectoryUpdates.Add(new DirectoryUpdate(src, Tree[src].ScanState, hide ? NodeFlags.Hidden : NodeFlags.None, null, hide ? NodeFlags.None : NodeFlags.Hidden));
            Tree.Apply(batch);
            var (largest, shot, from) = (0f, false, ClockSeconds);
            while (ClockSeconds - from < 4)
            {
                await Frames(1);
                foreach (var id in P.ChildWorldIds.ToList())
                {
                    var at = P.SkyTransform(id)!.Value.Origin;
                    if (last.TryGetValue(id, out var was)) largest = Mathf.Max(largest, at.DistanceTo(was));
                    last[id] = at;
                }

                if (!shot && hide && largest > 0.3f)
                {
                    shot = true;
                    await Shot("celestial-rearranging"); // on the way
                }
            }

            var farthest = start.Where(w => P.SkyTransform(w.Key) != null).Max(w => w.Value.DistanceTo(last[w.Key]));
            // A smoothstep of 1.2 s covers at most 1/48 of the way in a frame at 60 a second; the way round is at most π/2 times the straight one here.
            Check(P.ChildWorldIds.Count() == folders + (hide ? -1 : 1) && P.SkyResettles > before && largest < farthest * 1.6f / 48 + 0.02f && farthest > 1,
                F($"src {(hide ? "leaves" : "comes back to")} the sky ({folders} → {P.ChildWorldIds.Count()} worlds): {P.SkyResettles - before} went to other places, up to {farthest:0.0} m away, the largest step in a frame {largest:0.00} m"));
            CelestialCrownCheck("after the rearrangement");
        }
    }

    // ------------------------------------------------------------------ clips

    /// <summary>A clip of the Starter Sky's surface, standing still: the sky wheels about the world above, the ground and camera hold still.</summary>
    private async Task CelestialSurfaceClip() => await Seconds(CelestialClipSeconds);

    /// <summary>
    /// A clip of a flight to Garden Photos and back, with a moment on the ground before, between and after. Each landing is
    /// checked as in the surface part; with <c>--test-celestial-rate=60</c> the destinations move sixty times as fast (CMOT-11).
    /// </summary>
    private async Task CelestialFlightClip()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        _recording = true; // the landing's step on screen (PlanetsProbe.cs)
        await Seconds(2);
        App.Selection.Select(target); // [direct] the selection a click makes
        await Frames(2);
        foreach (var (key, to, name) in new[] { (Godot.Key.G, target, "Garden Photos"), (Godot.Key.Backspace, root, "the Starter Sky") })
        {
            var from = P.CelestialNow;
            await Fly(key, to, name);
            Check(P.LastLandingUpError < 2f && P.LargestRouteEndGapMetres < CelestialRouteEndMetres,
                F($"  over {P.CelestialNow - from:0} s of celestial time: feet first ({P.LastLandingUpError:0.00}°), the route's end {P.LargestRouteEndGapMetres * 100:0.0} cm from the touchdown point"));
            await Seconds(4);
        }

        _recording = false;
    }
}
