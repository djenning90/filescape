using FileScape.Core.Model;
using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// Slice N's parts of <c>planets-living-sky</c> (AD-107; design 6.3): interaction, labels and navigation with far worlds in
/// the surface sky, in the running game on the Starter Sky.
/// <list type="bullet">
/// <item><c>pick</c> (LSKY-15): a click at the drawn centre of far worlds and clusters selects each, also after a 7-minute
/// skip of the sky's time; a click on a crown world still selects the crown world.</item>
/// <item><c>occlusion</c> (LSKY-14): a far world behind a crown world, the world above or the ground is not hovered or picked
/// with the pointer at its projected centre, not named, and never reached by <c>]</c>.</item>
/// <item><c>labels</c> (LSKY-16): with nothing hovered, selected or focused no far world is named; hovering one names exactly
/// it with a detail line (path context, G's pad); the composed names are the same with the far layer on and off;
/// namesakes get different details when the sample has any in view.</item>
/// <item><c>rings</c> (LSKY-16, D10): the hover ring only while hovering, centred within 1 px on the drawn centre; the
/// selection ring on the selection; crown worlds ringed alike; the overview's hover ring centred on its world ([direct]).</item>
/// <item><c>focus</c> (LSKY-20): <c>]</c> and <c>[</c> step nearest the centre first, select, ring and name; inert while a
/// panel owns the keyboard; Tab stays inert.</item>
/// <item><c>doubleclick</c> (LSKY-18, D2): a double-click on a far world selects and faces it without departing; the second
/// press is held on the first click's world within 0.6 s; a drag across one selects nothing.</item>
/// <item><c>travel-far</c> (LSKY-18): a click selects only; G to a world below a crown world leaves from that crown world's
/// pad (Toward) and to a world elsewhere by the way back (WayOut); the navigator's history takes the step and Backspace returns.</item>
/// </list>
/// The far layer is slice U's when it has bodies; otherwise the parts turn on the stand-in far layer ([direct],
/// <c>PlanetWorld.UseFakeFarSky</c>, as <c>--test-sky-fake-far=N</c> does) and say so, so the interaction can be checked
/// before the far layer is merged. Hover is set through <c>ProbePointer</c> ([direct]: a journey does not move the desktop's
/// cursor); clicks, keys and drags go through the real input path.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): <see cref="LivingSkyPickPart"/> returns false
/// for a part it does not know, without side effects; each part starts and ends on the Starter Sky's surface with nothing
/// selected or open and the pointer released.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts <c>--part=all</c> runs from this file.</summary>
    private static readonly string[] LivingSkyPickParts = ["pick", "occlusion", "labels", "rings", "focus", "doubleclick", "travel-far"];

    /// <summary>How many stand-in far worlds the parts ask for when the real far layer is empty.</summary>
    private const int SkyPickFakeBodies = 24;

    /// <summary>The stand-in needs at least this many known folders below the crown before it is built (the sample has ≈ 40).</summary>
    private const int SkyPickKnownFolders = 20;

    /// <summary>How far up the parts look before judging the sky, as a drag in pixels (≈ 30° up at 0.15°/px).</summary>
    private const float SkyPickLookUpPixels = 200f;

    /// <summary>A ring is "centred on" its body within this, pixels (LSKY-16).</summary>
    private const float SkyRingCentreTolerancePixels = 1f;

    /// <summary>How many far worlds and clusters <c>pick</c> clicks (LSKY-15: 10 globes and 2 clusters).</summary>
    private const int SkyPickGlobes = 10, SkyPickClusters = 2;

    /// <summary>A point off the window: the pointer "away" for <c>ProbePointer</c>.</summary>
    private static readonly Vector2 SkyPointerAway = new(-50, -50);

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise.</summary>
    private async Task<bool> LivingSkyPickPart(string part)
    {
        Func<int, Task>? run = part switch
        {
            "pick" => SkyPickPick,
            "occlusion" => SkyPickOcclusion,
            "labels" => SkyPickLabels,
            "rings" => SkyPickRings,
            "focus" => SkyPickFocus,
            "doubleclick" => SkyPickDoubleClick,
            "travel-far" => SkyPickTravelFar,
            _ => null,
        };
        if (run == null) return false;
        var root = App.Navigator.Current;
        try
        {
            if (await SkyPickSetup(part)) await run(root);
        }
        finally
        {
            await SkyPickTearDown(root);
        }

        return true;
    }

    // ------------------------------------------------------------------ set-up

    /// <summary>The far worlds drawn now that a click at their centre picks, on screen clear of the HUD and the edges.</summary>
    private List<(int Id, SkyCandidateKind Kind, Vector2 Centre, float Pixels, bool Occluded, bool Picks)> SkyPickClickable()
    {
        var size = App.GetViewport().GetVisibleRect().Size;
        return P.FarWorldsNow()
            .Where(f => !f.Occluded && f.Picks && f.Centre.X > 40 && f.Centre.Y > 150 && f.Centre.X < size.X - 40 && f.Centre.Y < size.Y - 140 && !P.OverHudAt(f.Centre))
            .ToList();
    }

    /// <summary>Whether this run's N parts use the stand-in far layer (slice U's had fewer than three clickable worlds in view).</summary>
    private bool _skyPickStandIn;

    /// <summary>
    /// Stands at the arrival with nothing selected, looks up at the sky, and makes sure far worlds are drawn: the far layer's,
    /// or the stand-in's ([direct]) when the far layer has none. False (with a failed check) when fewer than 3 are clickable.
    /// </summary>
    private async Task<bool> SkyPickSetup(string part)
    {
        P.ProbePointer = SkyPointerAway;
        await Key(Godot.Key.Home); // back to the arrival meadow by a short hop
        await Until(() => !P.Busy && !P.Hopping, 6);
        await Until(() => P.CameraSettled, 6);
        if (App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(3); }
        P.AimCameraAlong(P.Composition!.Arrival.Facing); // [direct] the arrival's view (an earlier part may have faced elsewhere)
        await Until(() => P.CameraSettled, 4);
        await DragCamera(new Vector2(0, -SkyPickLookUpPixels));
        await Seconds(0.8);
        var real = P.FarCounts.Laid > 0 && P.FakeFarBodies.Count == 0;
        if (real)
        {
            // Slice U's far layer draws the Starter Sky's far worlds at their true angular size (1.5-6 px), so few are picked
            // straight up from the arrival; the crown's family halos hold more (integration). The stand-in only when they do
            // not either (the log says which layer each part used).
            await Frames(4);
            if (SkyPickClickable().Count < 3)
            {
                await FrameCrown();
                await Seconds(0.8);
                await Frames(4);
            }

            real = SkyPickClickable().Count >= 3;
        }

        _skyPickStandIn = !real;
        if (!real)
        {
            // The stand-in hangs folders the tree knows; play discovery lists the sample's deeper folders at its own pace
            // (2 listings a second), so wait for enough of them first (the real far layer has the same source).
            var root = App.Navigator.Current;
            int Known() => Tree.Nodes.Count(n => n.IsDirectory && n.Id != root && n.ParentId != root && App.IsVisibleInPlaceForProbe(n));
            var from = ClockSeconds;
            await Until(() => Known() >= SkyPickKnownFolders, 40);
            Log(F($"  {part}: {Known()} folders below the crown are known ({ClockSeconds - from:0.0} s of play discovery waited)"));
            P.UseFakeFarSky(SkyPickFakeBodies); // [direct] the stand-in far layer (slice U's is empty or too sparse here)
        }

        await Frames(4);
        var clickable = SkyPickClickable();
        Log(F($"  {part}: far layer {(real ? "slice U's" : $"the stand-in ([direct], as --test-sky-fake-far: {P.FakeFarBodies.Count} bodies)")}, {P.FarWorldsNow().Count} drawn in view ({P.FarWorldsNow().Count(f => f.Occluded)} occluded), {clickable.Count} clickable; view {P.ViewPitchDegrees:+0;-0}°"));
        if (clickable.Count < 3)
        {
            foreach (var f in P.FarWorldsNow()) Log(F($"    #{f.Id} {f.Kind} at ({f.Centre.X:0},{f.Centre.Y:0}) {f.Pixels:0.0} px occluded {f.Occluded} picks {f.Picks} overHud {P.OverHudAt(f.Centre)}"));
            await Shot($"living-sky-{part}-setup");
        }
        return Check(clickable.Count >= 3, F($"{part}: at least 3 far worlds are drawn and clickable from the Starter Sky's arrival looking up ({clickable.Count})"));
    }

    /// <summary>Back to the Starter Sky's arrival, nothing selected, the pointer released to the desktop's cursor.</summary>
    private async Task SkyPickTearDown(int root)
    {
        P.ProbePointer = SkyPointerAway;
        await BackTo(root);
        if (App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(3); }
        await Key(Godot.Key.Home);
        await Until(() => !P.Busy && !P.Hopping, 6);
        P.ProbePointer = null;
    }

    /// <summary>The largest crown world on screen clear of the HUD (id and screen disc), or radius 0 when none is.</summary>
    private (int Id, (Vector2 Centre, float Radius) S) SkyPickCrownOnScreen() =>
        P.ChildWorldIds.Select(id => (Id: id, S: P.WorldOnScreen(id)))
            .Where(w => w.S.Radius > 4 && w.S.Centre.X > 40 && w.S.Centre.Y > 150 && w.S.Centre.X < App.GetViewport().GetVisibleRect().Size.X - 40 && !P.OverHudAt(w.S.Centre) && P.Pick(w.S.Centre).Id == w.Id)
            .OrderByDescending(w => w.S.Radius).FirstOrDefault();

    // ------------------------------------------------------------------ pick (LSKY-15)

    private async Task SkyPickPick(int root)
    {
        var all = SkyPickClickable();
        var globes = all.Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).Take(SkyPickGlobes).ToList();
        var clusters = all.Where(f => f.Kind == SkyCandidateKind.Cluster).Take(SkyPickClusters).ToList();
        var targets = globes.Concat(clusters).Select(f => f.Id).ToList();
        await ClickEach("now", targets);
        await Shot("living-sky-pick-selected");
        // After a 7-minute skip of the sky's time ([direct]): the bodies have moved with the sky (slices U and M) or stayed (the
        // stand-in); a click at their drawn centre now still selects each.
        P.AdvanceCelestial(TimeSpan.FromMinutes(7));
        await Frames(3);
        await ClickEach("after a 7-minute skip ([direct])", targets);
        // A crown world in front: a click on it selects the crown world, never a far world behind it.
        var crown = SkyPickCrownOnScreen();
        if (crown.S.Radius > 0)
        {
            await ClickWorldAt(crown.S.Centre);
            Check(App.Selection.Selected == crown.Id && !P.LastClickTrace.Contains("far", StringComparison.Ordinal), F($"pick: a click on the crown world #{crown.Id} ({crown.S.Radius:0} px) selects it (selected #{App.Selection.Selected}; {P.LastClickTrace})"));
        }
        else Log("  pick: no crown world in view to click (the no-picking-through case is in occlusion)");

        async Task ClickEach(string when, List<int> ids)
        {
            var ok = 0;
            var tried = 0;
            foreach (var id in ids)
            {
                var now = P.FarWorldsNow().FirstOrDefault(f => f.Id == id);
                if (now.Id != id || now.Occluded) { Log(F($"  pick {when}: #{id} is no longer drawn in view (skipped)")); continue; }
                if (P.OverHudAt(now.Centre) && App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(3); } // the card of the last selection covers it
                if (P.OverHudAt(now.Centre)) { Log(F($"  pick {when}: #{id} is under the HUD (skipped)")); continue; }
                tried++;
                await ClickWorldAt(now.Centre);
                if (App.Selection.Selected == id && !P.Busy) ok++;
                else Log(F($"  pick {when}: #{id} at ({now.Centre.X:0},{now.Centre.Y:0}) {now.Pixels:0.0} px → selected #{App.Selection.Selected}: {P.LastClickTrace}"));
            }

            Check(tried >= Math.Min(ids.Count, 3) && ok == tried, F($"pick {when}: a click at the drawn centre selects each far world or cluster ({ok} of {tried}; {globes.Count} globes, {clusters.Count} clusters), and none departs"));
        }
    }

    // ------------------------------------------------------------------ occlusion (LSKY-14)

    private async Task SkyPickOcclusion(int root)
    {
        var hiddenNow = P.FarWorldsNow().Where(f => f.Occluded).ToList();
        var fake = P.FakeFarHidden;
        Log(F($"  occlusion: {hiddenNow.Count} far worlds in view are occluded (the stand-in's on purpose: behind the world above #{fake.BehindAbove}, behind a crown world #{fake.BehindCrown}, below the horizon #{fake.BelowHorizon})"));
        if (!Check(hiddenNow.Count >= 1, "occlusion: at least one far world in view is hidden behind a world or the ground (to test against)")) return;
        var reached = 0;
        var named = 0;
        foreach (var h in hiddenNow)
        {
            P.ProbePointer = h.Centre;
            await Frames(3);
            if (P.HoveredNodeId == h.Id) reached++;
            if (App.Signs.ShownIds.Contains(SignIds.World(h.Id)) || P.FarSignsOffered.Any(s => s.Id == h.Id)) named++;
            await ClickWorldAt(h.Centre);
            if (App.Selection.Selected == h.Id) reached++;
            Log(F($"  occlusion: hidden #{h.Id} at ({h.Centre.X:0},{h.Centre.Y:0}): hover #{P.HoveredNodeId}, click selected #{App.Selection.Selected} ({P.LastClickTrace})"));
            if (App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(2); }
        }

        Check(reached == 0, F($"occlusion: no hidden far world is hovered or selected with the pointer at its centre ({reached} of {hiddenNow.Count * 2} hover and click tries reached one)"));
        Check(named == 0, F($"occlusion: no hidden far world is named while the pointer is on it ({named})"));
        await Shot("living-sky-occlusion");
        // ] visits every body in view once; none of them is hidden.
        P.ProbePointer = SkyPointerAway;
        var hiddenIds = hiddenNow.Select(h => h.Id).ToHashSet();
        var visited = new List<int>();
        for (var i = 0; i < 60; i++)
        {
            await Key(Godot.Key.Bracketright);
            await Frames(2);
            if (visited.Contains(App.Selection.Selected)) break;
            visited.Add(App.Selection.Selected);
        }

        Check(visited.Count > 0 && !visited.Any(hiddenIds.Contains), F($"occlusion: ] steps through {visited.Count} bodies in view and reaches no hidden far world"));
    }

    // ------------------------------------------------------------------ labels (LSKY-16)

    private async Task SkyPickLabels(int root)
    {
        static bool IsFarSign(int signId, HashSet<int> far) => SignIds.WorldOf(signId) is >= 0 and var w && far.Contains(w);
        var farIds = P.FarWorldsNow().Select(f => f.Id).ToHashSet();
        await Frames(3);
        var idle = App.Signs.ShownIds.Count(s => IsFarSign(s, farIds));
        Check(idle == 0 && P.FarSignsOffered.Count == 0, F($"labels: with nothing hovered, selected or focused, no far world is named ({idle} shown, {P.FarSignsOffered.Count} offered; {farIds.Count} drawn)"));
        var composedOn = App.Signs.ShownIds.Where(s => !IsFarSign(s, farIds)).Order().ToList();
        await Shot("living-sky-labels-idle");
        // Hover one: exactly that one is named, with a detail line.
        var target = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).First();
        P.ProbePointer = target.Centre;
        await Frames(4);
        var shownFar = App.Signs.ShownIds.Where(s => IsFarSign(s, farIds)).Select(SignIds.WorldOf).ToList();
        var offered = P.FarSignsOffered.FirstOrDefault(s => s.Id == target.Id);
        Check(shownFar.Count == 1 && shownFar[0] == target.Id && offered.Detail?.Contains("G: go", StringComparison.Ordinal) == true,
            F($"labels: hovering far world #{target.Id} names exactly it ({string.Join(",", shownFar)}): \"{offered.Name}\" — \"{offered.Detail}\""));
        await Shot("living-sky-labels-hover");
        // The name, shown only while hovered, sits above the body on a stem: with the pointer moved onto it the hover holds,
        // and a click on it selects the body (review: the hover dropped on the way and the click hit empty sky).
        if (App.Signs.ShownRectById.TryGetValue(SignIds.World(target.Id), out var nameRect))
        {
            var onName = nameRect.GetCenter();
            P.ProbePointer = onName;
            await Frames(4);
            var hoveredOnName = P.HoveredNodeId;
            var held = hoveredOnName == target.Id && App.Signs.ShownIds.Contains(SignIds.World(target.Id));
            await ClickWorldAt(onName);
            Check(held && App.Selection.Selected == target.Id && !P.Busy,
                F($"labels: with the pointer on the name ({onName.DistanceTo(target.Centre):0} px from the body) the hover holds (hovered #{hoveredOnName}) and a click there selects #{target.Id} (selected #{App.Selection.Selected}; {P.LastClickTrace})"));
            if (App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(3); }
            P.ProbePointer = target.Centre;
            await Frames(3);
        }
        else Check(false, F($"labels: the hovered far world #{target.Id}'s name has a placed rectangle"));
        // The composed names with the far layer on and off are the same (pads, crown look-at names, the way back).
        P.ProbePointer = SkyPointerAway;
        if (_skyPickStandIn)
        {
            P.UseFakeFarSky(0); // [direct]
            await Frames(3);
            var composedOff = App.Signs.ShownIds.Order().ToList();
            P.UseFakeFarSky(SkyPickFakeBodies);
            await Frames(3);
            Check(composedOff.SequenceEqual(composedOn), F($"labels: the composed names are the same with the stand-in far layer on and off ({string.Join(",", composedOn)} | {string.Join(",", composedOff)})"));
        }
        else
        {
            P.FarHiddenForProbe = true; // [probe] slice U's far layer off (drawing and picking)
            await Frames(3);
            var composedOff = App.Signs.ShownIds.Order().ToList();
            P.FarHiddenForProbe = false;
            await Frames(3);
            Check(composedOff.SequenceEqual(composedOn), F($"labels: the composed names are the same with slice U's far layer on and off ({string.Join(",", composedOn)} | {string.Join(",", composedOff)})"));
        }

        // Namesakes: two far worlds with the same name show different details.
        var tree = Tree;
        var pair = SkyPickClickable().GroupBy(f => tree.DisplayName(f.Id)).FirstOrDefault(g => g.Count() >= 2)?.Take(2).ToList();
        if (pair == null)
        {
            Log("  labels: no two far worlds in view share a name in this sample: the namesake case is unknown here (Core PathContextTests cover it)");
            return;
        }

        var details = new List<string>();
        foreach (var f in pair)
        {
            P.ProbePointer = f.Centre;
            await Frames(4);
            details.Add(P.FarSignsOffered.FirstOrDefault(s => s.Id == f.Id).Detail ?? "");
        }

        Check(details[0] != details[1] && details.All(d => d.Length > 0), F($"labels: the namesakes \"{tree.DisplayName(pair[0].Id)}\" #{pair[0].Id} and #{pair[1].Id} show different details (\"{details[0]}\" | \"{details[1]}\")"));
    }

    // ------------------------------------------------------------------ rings (LSKY-16, D10)

    private async Task SkyPickRings(int root)
    {
        await Frames(3);
        Check(!P.SkyRingsShown.Any(r => r.Kind == "hover"), F($"rings: no hover ring with nothing hovered ({P.SkyRingsShown.Count} rings)"));
        var target = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).First();
        P.ProbePointer = target.Centre + new Vector2(target.Pixels * 0.5f, 0);
        await Frames(3);
        var hover = P.SkyRingsShown.Where(r => r.Kind == "hover").ToList();
        var now = P.WorldOnScreen(target.Id);
        Check(hover.Count == 1 && hover[0].Id == target.Id && hover[0].Centre.DistanceTo(now.Centre) <= SkyRingCentreTolerancePixels,
            F($"rings: hovering far world #{target.Id} shows one hover ring on it ({hover.Count}; off centre by {(hover.Count > 0 ? hover[0].Centre.DistanceTo(now.Centre) : -1):0.00} px, radius {(hover.Count > 0 ? hover[0].Radius : 0):0.0} px for a {now.Radius:0.0} px body)"));
        await Shot("living-sky-rings-hover");
        await ClickWorldAt(target.Centre);
        await Frames(2);
        var sel = P.SkyRingsShown.Where(r => r.Kind == "select").ToList();
        Check(sel.Count == 1 && sel[0].Id == target.Id && sel[0].Centre.DistanceTo(P.WorldOnScreen(target.Id).Centre) <= SkyRingCentreTolerancePixels, F($"rings: the selected far world #{target.Id} has the selection ring ({sel.Count})"));
        P.ProbePointer = SkyPointerAway;
        await Frames(3);
        Check(!P.SkyRingsShown.Any(r => r.Kind == "hover"), "rings: the hover ring goes when the pointer leaves");
        await Shot("living-sky-rings-selected");
        // The composed crown worlds get the same rings.
        var crown = SkyPickCrownOnScreen();
        if (crown.S.Radius > 0)
        {
            P.ProbePointer = crown.S.Centre;
            await Frames(3);
            Check(P.SkyRingsShown.Any(r => r.Kind == "hover" && r.Id == crown.Id), F($"rings: a crown world (#{crown.Id}) gets the same hover ring"));
            P.ProbePointer = SkyPointerAway;
        }
        else Log("  rings: no crown world in view to ring");

        if (App.Selection.Selected >= 0) { await Key(Godot.Key.Escape); await Frames(2); }
        // The overview's hover ring ([direct]: the overview reads the desktop's cursor, which a journey does not move).
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await Seconds(2.5);
        var size = App.GetViewport().GetVisibleRect().Size;
        var world = Tree[root].Children.Where(P.UniverseKnows).Select(id => (Id: id, S: P.UniverseScreen(id))).FirstOrDefault(w => w.S is { } s && s.X > 40 && s.Y > 150 && s.X < size.X - 40 && s.Y < size.Y - 140);
        if (world.S is { } at)
        {
            var ring = P.ProbeUniverseHoverRing(world.Id);
            Check(ring is { } r && r.Centre.DistanceTo(at) <= SkyRingCentreTolerancePixels, F($"rings: the overview's hover ring is centred on the hovered world #{world.Id} ({(ring is { } q ? q.Centre.DistanceTo(at) : -1):0.00} px off, radius {(ring is { } q2 ? q2.Radius : 0):0.0} px) [direct]"));
        }
        else Check(false, "rings: an overview world is on screen to ring");

        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 12);
    }

    // ------------------------------------------------------------------ focus (LSKY-20)

    private async Task SkyPickFocus(int root)
    {
        P.ProbePointer = SkyPointerAway;
        var steps = P.SkyFocusSteps;
        await Key(Godot.Key.Bracketright);
        await Frames(3);
        var order = P.SkyFocusOrder.ToList();
        var first = App.Selection.Selected;
        Check(order.Count >= 3 && first == order[0] && P.SkyFocusSteps == steps + 1, F($"focus: ] selects the body nearest the view's centre first (#{first}; order {string.Join(",", order.Take(8))}…, {order.Count} in view)"));
        var seen = new List<int> { first };
        for (var i = 1; i < Math.Min(order.Count, 6); i++)
        {
            await Key(Godot.Key.Bracketright);
            await Frames(2);
            seen.Add(App.Selection.Selected);
        }

        Check(seen.SequenceEqual(order.Take(seen.Count)), F($"focus: ] steps in the snapshotted order ({string.Join(",", seen)})"));
        var last = App.Selection.Selected;
        await Frames(2);
        var ringed = P.SkyRingsShown.Any(r => r.Kind == "select" && r.Id == last);
        var named = App.Signs.ShownIds.Contains(SignIds.World(last)) || App.Signs.ShownIds.Contains(last);
        Check(ringed && named, F($"focus: the focused body #{last} has the selection ring ({ringed}) and its name ({named})"));
        await Shot("living-sky-focus");
        await Key(Godot.Key.Bracketleft);
        await Frames(2);
        Check(seen.Count >= 2 && App.Selection.Selected == seen[^2], F($"focus: [ steps back (#{App.Selection.Selected}, expected #{(seen.Count >= 2 ? seen[^2] : -1)})"));
        // A panel that owns the keyboard (the planet's list, J, its filter focused) has ] and [ first.
        await Key(Godot.Key.J);
        await Until(() => P.ListOpen, 3);
        await Frames(3);
        var before = P.SkyFocusSteps;
        await Key(Godot.Key.Bracketright);
        await Frames(3);
        Check(P.ListOpen && P.SkyFocusSteps == before, F($"focus: ] is inert while the list owns the keyboard (steps {before} → {P.SkyFocusSteps})"));
        await Key(Godot.Key.Escape);
        await Until(() => !P.ListOpen, 3);
        if (P.ListOpen) { await Key(Godot.Key.Escape); await Frames(3); }
        // Tab stays inert on the surface (PLANET-141).
        var experience = App.Experience;
        var selected = App.Selection.Selected;
        await Key(Godot.Key.Tab);
        await Frames(4);
        Check(App.Experience == experience && App.Selection.Selected == selected, F($"focus: Tab stays inert (experience {App.Experience}, selection #{App.Selection.Selected})"));
    }

    // ------------------------------------------------------------------ double-click (LSKY-18, D2)

    private async Task SkyPickDoubleClick(int root)
    {
        var target = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).First();
        var transfers = P.Transfers;
        var faces = P.FarDoubleClickFaces;
        await DoubleClickAt(target.Centre);
        await Frames(6);
        Check(App.Selection.Selected == target.Id && P.FarDoubleClickFaces == faces + 1 && P.LastFaceAction == "face",
            F($"doubleclick: a double-click on far world #{target.Id} selects it and faces it (selected #{App.Selection.Selected}, faces {P.FarDoubleClickFaces - faces}, {P.LastFaceAction}; {P.LastClickTrace})"));
        await Seconds(1.5);
        Check(!P.Busy && P.Transfers == transfers && App.Navigator.Current == root, F($"doubleclick: and does not depart (busy {P.Busy}, transfers {transfers} → {P.Transfers})"));
        Check(P.PromptText.Contains("go to", StringComparison.Ordinal), F($"doubleclick: the prompt offers G (\"{P.PromptText}\" / \"{P.PromptDetail}\")"));
        await Shot("living-sky-doubleclick-faced");
        await Key(Godot.Key.Escape);
        await Frames(3);
        // The hold: the second press lands off the world within 0.6 s and still acts on the world the first click chose.
        await Until(() => P.CameraSettled, 4);
        var held = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).First();
        var at = ToWindow(held.Centre);
        var off = ToWindow(held.Centre + new Vector2(0, 40 + held.Pixels));
        Inject(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await Frames(1);
        Mouse(MouseButton.Left, true, at);
        await Frames(2);
        Mouse(MouseButton.Left, false, at);
        await Frames(3);
        Inject(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = off, GlobalPosition = off, ButtonMask = MouseButtonMask.Left });
        await Frames(2);
        Mouse(MouseButton.Left, false, off);
        await Frames(4);
        Check(App.Selection.Selected == held.Id && P.LastClickTrace.Contains("held", StringComparison.Ordinal) && !P.Busy,
            F($"doubleclick: a second press off the world within the hold acts on the first click's world #{held.Id} (selected #{App.Selection.Selected}; {P.LastClickTrace})"));
        await Key(Godot.Key.Escape);
        await Frames(3);
        // A drag across a far world selects nothing (AD-47: a press that travels past the threshold is a look, not a click).
        await Until(() => P.CameraSettled, 4);
        var across = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).First();
        var from = ToWindow(across.Centre - new Vector2(30, 0));
        Inject(new InputEventMouseMotion { Position = from, GlobalPosition = from });
        await Frames(1);
        Mouse(MouseButton.Left, true, from);
        await Frames(2);
        for (var i = 1; i <= 6; i++) { Motion(new Vector2(10, 0)); await Frames(1); }
        Mouse(MouseButton.Left, false, from + new Vector2(60, 0));
        await Frames(4);
        Check(App.Selection.Selected < 0 && !P.Busy, F($"doubleclick: a drag across far world #{across.Id} selects nothing (selected #{App.Selection.Selected})"));
    }

    // ------------------------------------------------------------------ travel to far worlds (LSKY-18)

    private async Task SkyPickTravelFar(int root)
    {
        var tree = Tree;
        // From the Starter Sky: a far world below a crown world: G leaves from that crown world's pad (Toward).
        var below = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far && tree[f.Id].ParentId != root && IsUnder(tree, f.Id, root)).OrderByDescending(f => f.Pixels).FirstOrDefault();
        if (!Check(below.Id > 0, "travel-far: a far world below a crown world is clickable")) return;
        var transfers = P.Transfers;
        await ClickWorldAt(below.Centre);
        await Seconds(1.0);
        Check(App.Selection.Selected == below.Id && P.Transfers == transfers && !P.Busy, F($"travel-far: a single click on far world #{below.Id} \"{tree.DisplayName(below.Id)}\" selects it and nothing departs (transfers {transfers} → {P.Transfers})"));
        var brief = App.Hud.InspectorBrief.Replace('\n', ' ');
        Check(brief.Contains(tree.DisplayName(below.Id), StringComparison.Ordinal) || brief.Contains('…'), F($"travel-far: the card shows where it leads (\"{brief}\")"));
        var fly = App.Hud.SelectionActionButtons.FirstOrDefault(b => b.Name == "fly");
        Check(!fly.Disabled && fly.Text.Contains("Face", StringComparison.Ordinal), F($"travel-far: the card's {fly.Text} is available for a far world ({fly.Tooltip})"));
        Check(P.PromptText.Contains("go to", StringComparison.Ordinal), F($"travel-far: the prompt offers G (\"{P.PromptText}\")"));
        await Shot("living-sky-travel-far-selected");
        var history = App.Navigator.History.Count;
        await Key(Godot.Key.G);
        await Until(() => P.Busy, 4);
        Check(P.LastDepartureRole == "Toward", F($"travel-far: G to a world below a crown world leaves from that world's pad (role {P.LastDepartureRole}, entry {P.LastDepartureEntry})"));
        await Until(() => App.Navigator.Current == below.Id && !P.Busy, 40);
        Check(App.Navigator.Current == below.Id && App.Navigator.History.Count > history, F($"travel-far: and arrives there through the navigator (now #{App.Navigator.Current}, history {history} → {App.Navigator.History.Count})"));
        await Key(Godot.Key.Backspace);
        await Until(() => App.Navigator.Current == root && !P.Busy, 40);
        Check(App.Navigator.Current == root, F($"travel-far: Backspace returns to the Starter Sky (#{App.Navigator.Current})"));
        // From a crown world (Letters): a far world elsewhere in the tree leaves by the way back (WayOut).
        var letters = Child(root, "Letters");
        if (!Check(letters >= 0, "travel-far: the sample has Letters")) return;
        await GoToPath(tree.FullPath(letters));
        await Until(() => App.Navigator.Current == letters && !P.Busy && P.Composition?.FolderId == letters, 30);
        await Until(() => P.CameraSettled, 6);
        await DragCamera(new Vector2(0, -SkyPickLookUpPixels));
        await Seconds(0.8);
        if (_skyPickStandIn) P.UseFakeFarSky(SkyPickFakeBodies); // [direct] rebuilt round this view
        else if (!SkyPickClickable().Any(f => f.Kind == SkyCandidateKind.Far && !IsUnder(tree, f.Id, letters)))
        {
            await FrameCrown(); // slice U's layer: the beyond halo round the world above, or a family halo
            await Seconds(0.8);
        }
        await Frames(4);
        var elsewhere = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far && !IsUnder(tree, f.Id, letters)).OrderByDescending(f => f.Pixels).FirstOrDefault();
        if (!Check(elsewhere.Id > 0, "travel-far: from Letters, a far world elsewhere in the tree is clickable")) return;
        await ClickWorldAt(elsewhere.Centre);
        await Frames(3);
        await Key(Godot.Key.G);
        await Until(() => P.Busy, 4);
        Check(P.LastDepartureRole == "WayOut", F($"travel-far: G from Letters to #{elsewhere.Id} \"{tree.DisplayName(elsewhere.Id)}\" (not below Letters) leaves by the way back (role {P.LastDepartureRole})"));
        await Until(() => App.Navigator.Current == elsewhere.Id && !P.Busy, 40);
        Check(App.Navigator.Current == elsewhere.Id, F($"travel-far: and arrives (#{App.Navigator.Current})"));
        await Key(Godot.Key.Backspace);
        await Until(() => App.Navigator.Current == letters && !P.Busy, 40);
        Check(App.Navigator.Current == letters, F($"travel-far: Backspace returns to Letters (#{App.Navigator.Current})"));
        await GoToPath(tree.FullPath(root));
        await Until(() => App.Navigator.Current == root && !P.Busy && P.Composition?.FolderId == root, 30);
    }

    /// <summary>Whether <paramref name="id"/> is <paramref name="ancestor"/> or below it.</summary>
    private static bool IsUnder(FsTree tree, int id, int ancestor)
    {
        for (var p = id; p >= 0; p = tree[p].ParentId)
        {
            if (p == ancestor) return true;
        }

        return false;
    }
}
