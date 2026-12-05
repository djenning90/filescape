using FileScape.App.Planets;
using FileScape.Core.Interaction;
using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// The overview's part of <c>planets-celestial</c> (CMOT-2..4, CMOT-6, CMOT-8..10, CMOT-15): what the rings do with the view
/// at rest (stills at 0, 2, 5, 10 and 40 minutes from one camera), that everything drawn agrees with the worlds and the worlds
/// with the model, that a selection, a pan and the setting move nothing by a jump, and that a long stay ends where you
/// stood. A world that comes close to the still camera shrinks out of its way. Minutes pass by <c>AdvanceCelestial</c> ([direct]); what happens between two frames is checked at real speed. Each
/// part starts and ends on the Starter Sky's surface.
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>Celestial speed on screen with the view at rest, pixels a second at 900 px of height (CMOT-4): the median and the fastest world.</summary>
    private const float OverviewMedianSpeedPixels = 1.5f, OverviewFastestSpeedPixels = 3f;

    /// <summary>How far a world's ring must have carried it after five minutes to be noticed, pixels (CMOT-4).</summary>
    private const float OverviewNoticedPixels = 20f;

    /// <summary>How far a world held still, a name's leader or a mark may be from where it belongs, pixels (CMOT-9).</summary>
    private const float OverviewStillPixels = 1f;

    private async Task CelestialOverviewSteps()
    {
        var home = App.Navigator.Current;
        var feet = P.Walker.Feet;
        P.AdvanceCelestial(TimeSpan.FromSeconds(-P.CelestialTime.Seconds)); // [direct] the stills count from the layout's own arrangement
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await OverviewGrown();
        await OverviewStills(home);
        await OverviewAgreement("after 40 min");
        await OverviewSpeeds();
        await OverviewNames();
        await OverviewPick();
        await OverviewClose(home);
        await OverviewPan(home);
        P.SelectInUniverse(home); // [direct] the sample's worlds in view again after the pan
        await Seconds(2);
        await OverviewSetting();

        // CMOT-10: a long stay, then down again: where you stood, and the surface's first frames without a step.
        P.SelectInUniverse(home); // [direct]
        await Seconds(1.5);
        var surfaceHeld = P.SurfaceNow;
        P.AdvanceCelestial(TimeSpan.FromMinutes(10), surface: false); // [direct] a stay in the overview, which the surface does not see (AD-107)
        await Frames(2);
        var t = P.CelestialTime.Seconds;
        if (P.DiscoveryScheduler.Paused) await Key(Godot.Key.X); // as OverviewGrown found it
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 10);
        var first = P.WorldsInView().ToDictionary(id => id, id => P.WorldOnScreen(id).Centre);
        var surfaceBack = P.SurfaceNow;
        await Frames(1);
        var height = App.GetViewport().GetVisibleRect().Size.Y;
        var step = first.Count == 0 ? 0 : first.Max(w => P.WorldOnScreen(w.Key).Centre.DistanceTo(w.Value)) / height;
        await Until(() => !P.Busy && P.CameraSettled, 8);
        var moved = (P.Walker.Feet - feet).Length();
        Check(App.Navigator.Current == home && moved < 1e-3f && P.CelestialTime.Seconds >= t, F($"back from a ten-minute stay: you stand where you stood ({moved * 1000:0.00} mm away) and the time went on"));
        Check(step < 0.01f, F($"the first two surface frames differ by {step * 100:0.00} % of the height at most ({first.Count} worlds in view)"));
        // At most the one frame's step the surface may already have taken when the probe looks (the frame-exact return is
        // planets-living-sky's clock and transition parts).
        Check(surfaceBack >= surfaceHeld && surfaceBack - surfaceHeld <= P.CelestialTuning.LongestStep.TotalSeconds, F($"LSKY-6: the surface comes back at the time it was left ({surfaceBack - surfaceHeld:0.000000} s on): the ten minutes passed in the overview only"));
    }

    /// <summary>Waits until discovery has nothing left to grow and the opening's pull-back and the last glide are over.</summary>
    private async Task OverviewGrown()
    {
        var (count, since) = (-1, ClockSeconds);
        await Until(() =>
        {
            if (P.UniverseBodyCount != count || !P.UniverseSettled) (count, since) = (P.UniverseBodyCount, ClockSeconds);
            return ClockSeconds - since > 3;
        }, 40);
        if (!P.DiscoveryScheduler.Paused) await Key(Godot.Key.X); // nothing grows while the motion is measured
        await Seconds(1);
        Log(F($"  the overview: {P.UniverseBodyCount} worlds, {P.UniverseOnScreen().Count} drawn in view, {P.UniverseExtentMetres:0} m from its root at most"));
    }

    /// <summary>CMOT-2, 4, 6: 0, 2, 5, 10 and 40 minutes from one camera, without a touch (40: most of a turn, to see whether the rings stay orderly).</summary>
    private async Task OverviewStills(int home)
    {
        await Until(() => MathF.Abs(P.UniverseZoom.Now - P.UniverseZoom.Target) < 1e-3f, 10); // the pull-back eases to its end without ever quite reaching it
        var (aim, camera) = (P.UniverseCameraAim, P.Camera.GlobalTransform);
        var gaps = P.UniverseRingGaps();
        Dictionary<int, Vector2> Siblings() => P.UniverseOnScreen().Where(w => w.Id != P.UniverseAnchor).ToDictionary(w => w.Id, w => w.At);
        var start = Siblings();
        var anchor = P.UniverseScreen(P.UniverseAnchor) ?? default;
        Check(P.UniverseAnchor == home, "the overview opens riding on the world you stand on");
        var minutes = 0;
        foreach (var at in new[] { 0, 2, 5, 10, 40 })
        {
            P.AdvanceCelestial(TimeSpan.FromMinutes(at - minutes)); // [direct]
            minutes = at;
            await Seconds(0.7); // a system that opens or folds at the new places finishes its fade
            await Shot(F($"celestial-overview-{at:00}min"));
            var now = Siblings();
            var both = now.Keys.Intersect(start.Keys).ToList();
            var shifts = both.Select(id => now[id].DistanceTo(start[id])).Order().ToList();
            var still = P.UniverseScreen(P.UniverseAnchor)?.DistanceTo(anchor) ?? 999;
            Log(F($"  {at} min: {now.Count} worlds in view, {both.Count} of them since the start, moved {(shifts.Count > 0 ? shifts[shifts.Count / 2] : 0):0} px (median), {(shifts.Count > 0 ? shifts[^1] : 0):0} px (most); your world {still:0.00} px"));
            var moved = P.Camera.GlobalPosition.DistanceTo(camera.Origin);
            Check(still < OverviewStillPixels && moved < 0.01f && P.Camera.GlobalBasis == camera.Basis && P.UniverseCameraAim == aim, F($"{at} min: the camera ({moved * 1000:0.0} mm, not turned) and your world have not moved"));
            if (at == 5) Check(shifts.Count > 0 && shifts[shifts.Count / 2] > OverviewNoticedPixels, "…and after five minutes the other worlds noticeably have");
            var after = P.UniverseRingGaps();
            // In pixels: the rings above the sample are hundreds of kilometres across, and their places have steps of centimetres.
            var off = after.Where(g => gaps.ContainsKey(g.Key)).Select(g => P.UniversePixels(g.Key, MathF.Abs(g.Value - gaps[g.Key]))).DefaultIfEmpty(999).Max();
            Check(off < 0.1f, F($"{at} min: the drawn rings run through their worlds as at rest (off by {off:0.000} px more at most, {after.Count} worlds on rings)"));
        }
    }

    /// <summary>CMOT-8, CMOT-9: the drawn places against the model at this frame's time, and the marks and names against the drawn places.</summary>
    private async Task OverviewAgreement(string when)
    {
        await Frames(2);
        var worst = 0.0;
        var measured = 0;
        foreach (var id in P.UniverseIds)
        {
            if (P.UniverseTurnedDegrees(id) is not { } turned) continue;
            var model = P.Celestial.OrbitRadians(Tree[id].ParentId, P.CelestialNow) * 180 / Math.PI;
            worst = Math.Max(worst, Math.Abs(Math.IEEERemainder(turned - model, 360)));
            measured++;
        }

        Check(measured > 0 && worst < 0.1, F($"{when} (t {P.CelestialNow:0.0} s): {measured} worlds stand round their parents where the model says (off by {worst:0.0000}° at most)"));
        Check(P.UniverseMarksOff() < 0.01f, F($"{when}: the selection ring, the beacon and the visited rings are on their worlds (off by {P.UniverseMarksOff() * 1000:0.00} mm)"));
        var radii = P.UniverseOnScreen().ToDictionary(w => w.Id, w => (w.At, w.Pixels));
        var names = App.Signs.AroundPlaced.Where(n => radii.ContainsKey(n.Id)).ToList();
        var leaders = names.Select(n => MathF.Abs(radii[n.Id].At.DistanceTo(new Vector2(n.LeaderFrom.X, n.LeaderFrom.Y)) - radii[n.Id].Pixels / 2)).DefaultIfEmpty(999).Max();
        Check(leaders < OverviewStillPixels, F($"{when}: {names.Count} names start at the edge of the world they name (off by {leaders:0.00} px at most)"));
    }

    /// <summary>CMOT-4: how fast the worlds move on screen with the view at rest, over two seconds of celestial time.</summary>
    private async Task OverviewSpeeds()
    {
        const double Span = 2; // seconds: long enough to read, short enough that a turn is a straight line
        var from = (P.CelestialNow, P.UniverseOnScreen().ToDictionary(w => w.Id, w => w.At));
        P.AdvanceCelestial(TimeSpan.FromSeconds(Span)); // [direct]
        await Frames(1);
        var passed = P.CelestialNow - from.CelestialNow;
        var scale = 900 / App.GetViewport().GetVisibleRect().Size.Y;
        var speeds = P.UniverseOnScreen().Where(w => from.Item2.ContainsKey(w.Id)).Select(w => w.At.DistanceTo(from.Item2[w.Id]) * scale / passed).Order().ToList();
        Check(speeds.Count > 0 && speeds[speeds.Count / 2] <= OverviewMedianSpeedPixels && speeds[^1] <= OverviewFastestSpeedPixels,
            F($"with the view at rest the worlds move {speeds[speeds.Count / 2]:0.00} px/s (median), {speeds[^1]:0.00} px/s (fastest of {speeds.Count}) at 900 px of height"));
    }

    /// <summary>
    /// How restless the picture is with the view at rest (design risk 4): ten minutes in two-second steps, one a frame, counting
    /// the worlds newly named and newly drawn on the way. A measurement to read, not a limit.
    /// </summary>
    private async Task OverviewNames()
    {
        var (named, drawn) = (App.Signs.AroundPlaced.Select(n => n.Id).ToHashSet(), P.UniverseIds.Where(P.UniverseDrawn).ToHashSet());
        var (newNames, newWorlds) = (0, 0);
        for (var i = 0; i < 300; i++)
        {
            P.AdvanceCelestial(TimeSpan.FromSeconds(2)); // [direct]
            await Frames(1);
            var (n, d) = (App.Signs.AroundPlaced.Select(x => x.Id).ToHashSet(), P.UniverseIds.Where(P.UniverseDrawn).ToHashSet());
            newNames += n.Count(id => !named.Contains(id));
            newWorlds += d.Count(id => !drawn.Contains(id));
            (named, drawn) = (n, d);
        }

        Log(F($"  ten minutes with the view at rest: {newNames} worlds newly named ({named.Count} named at once), {newWorlds} newly drawn ({drawn.Count} drawn)"));
    }

    /// <summary>CMOT-9, CMOT-12: a click at a moved world's centre selects it; then it is the one that holds still.</summary>
    private async Task OverviewPick()
    {
        var (home, view) = (App.Navigator.Current, App.GetViewport().GetVisibleRect().Size);
        // One of the sample's own worlds (the folders above it fill the view with nothing but themselves), clear of the panels.
        var (id, centre, _) = P.UniverseOnScreen().Where(w => Tree[w.Id].ParentId == home && w.At.Y > 240 && w.At.Y < view.Y - 240 && !P.OverHudAt(w.At) && P.UniverseAtForProbe(w.At) == w.Id)
            .OrderByDescending(w => Tree[w.Id].SubtreeDirCount).FirstOrDefault((-1, default, 0));
        if (!Check(id >= 0, "one of the sample's worlds is clear to click, where it is drawn now")) return;
        await Click(centre);
        await Frames(3);
        Check(P.UniverseSelected == id && P.UniverseAnchor == id, "a click at its centre selects it, and the view rides on it");
        await Seconds(2.5); // the camera has gone over
        await Shot("celestial-overview-selected-00min");
        var (at, others) = (P.UniverseScreen(id) ?? default, P.UniverseOnScreen().Where(w => w.Id != id).ToDictionary(w => w.Id, w => w.At));
        P.AdvanceCelestial(TimeSpan.FromMinutes(5)); // [direct]
        await Frames(2);
        var moved = P.UniverseOnScreen().Where(w => others.ContainsKey(w.Id)).Select(w => w.At.DistanceTo(others[w.Id])).DefaultIfEmpty(0).Max();
        var still = P.UniverseScreen(id)?.DistanceTo(at) ?? 999;
        Check(still < OverviewStillPixels && moved > OverviewNoticedPixels, F($"five minutes on, the selected world has moved {still:0.00} px and the others up to {moved:0} px"));
        await OverviewAgreement("on the selected world");
        await Shot("celestial-overview-selected-05min");
    }

    /// <summary>How large a world may be drawn as it passes the still camera, as its radius over its distance: 10.5° from middle to edge, the rule's 9.8° and its ease (<see cref="OverviewFraming.NearScale"/>).</summary>
    private const float OverviewPassingShare = 0.185f;

    /// <summary>
    /// CMOT-4: the closest pass of all. Of every world of the sample selected in turn and left alone for an hour, the one where
    /// another comes nearest to the camera: followed for ten minutes on either side, it grows to a limit and shrinks away.
    /// </summary>
    private async Task OverviewClose(int home)
    {
        bool Under(int id)
        {
            for (; id >= 0; id = Tree[id].ParentId) if (id == home) return true;
            return false;
        }

        var ours = P.UniverseIds.Where(Under).ToList();
        var pass = P.UniverseClosestPass(ours, minutes: 60);
        var name = $"{Tree.DisplayName(pass.Passing)} past the camera at {Tree.DisplayName(pass.Selected)}";
        Log(F($"  of {ours.Count} worlds looked at for an hour the closest pass is {name}, {pass.Seconds / 60:0.0} min on, {pass.Radii:0.00} of its radii from the camera (under 1: the camera is inside it)"));
        P.SelectInUniverse(pass.Selected); // [direct]
        await CelestialTo(pass.Seconds / 60 - 10);
        await Seconds(3); // the camera has gone over
        var (largest, at, nearest, step, last) = (0f, 0.0, float.PositiveInfinity, 0f, float.NaN);
        for (var t = pass.Seconds - 600; t <= pass.Seconds + 600; t += 4)
        {
            P.AdvanceCelestial(TimeSpan.FromSeconds(t - P.CelestialTime.Seconds)); // [direct]
            await Frames(4); // the shrinking is eased over real time (a tenth of a second behind); here four seconds pass in a few frames
            if (P.UniverseNear(pass.Passing) is not { } near) continue;
            var share = near.DrawnShare / near.CameraRadii;
            if (share > largest) (largest, at) = (share, t);
            nearest = MathF.Min(nearest, near.CameraRadii);
            if (!float.IsNaN(last)) step = MathF.Max(step, MathF.Abs(share - last));
            last = share;
        }

        Check(largest > 0 && largest < OverviewPassingShare && step < 0.01f, F($"{name}: as near as {nearest:0.0} of its radii, drawn at most {Mathf.RadToDeg(MathF.Atan(largest)):0.0}° from middle to edge and never with a jump (the largest step in 4 s of motion is {Mathf.RadToDeg(step):0.00}°)"));
        await CelestialTo(at / 60);
        await Seconds(0.7);
        await Shot("celestial-overview-passing-largest");
        await CelestialTo(pass.Seconds / 60);
        await Seconds(0.7);
        await Shot("celestial-overview-passing-closest");
        await CelestialTo(40); // as the stills left it
    }

    /// <summary>CMOT-6, CMOT-9: panning away changes the world the view rides on, and no world takes a step for it.</summary>
    private async Task OverviewPan(int home)
    {
        P.SelectInUniverse(home); // [direct] its ring of worlds lies round it, whatever was clicked before
        await Seconds(2);
        var anchors = new List<int> { P.UniverseAnchor };
        var last = P.UniverseIds.ToDictionary(id => id, id => P.UniverseLocal(id) ?? default);
        var (t, worst, limit, steps) = (P.CelestialNow, 0f, float.PositiveInfinity, 0);
        Key1(Godot.Key.D, true);
        var from = ClockSeconds;
        while (ClockSeconds - from < 3)
        {
            await Frames(1);
            var turned = (float)(Math.Tau / P.Celestial.Tuning.FastestOrbit.TotalSeconds * (P.CelestialNow - t));
            t = P.CelestialNow;
            var before = anchors[^1];
            if (P.UniverseAnchor != before) anchors.Add(P.UniverseAnchor);
            foreach (var (id, _, _) in P.UniverseOnScreen())
            {
                var now = P.UniverseLocal(id) ?? default;
                var moved = now.DistanceTo(last[id]);
                // What its orbits allow against the world held still, a float's steps at its distance, and a millimetre.
                var most = MathF.Max(P.UniversePathMetres(id, before), P.UniversePathMetres(id, P.UniverseAnchor)) * turned + now.Length() * 2.5e-7f + 0.001f;
                if (moved / most > worst / limit || steps == 0) (worst, limit) = (moved, most);
                steps++;
            }

            foreach (var id in last.Keys.ToList()) last[id] = P.UniverseLocal(id) ?? default;
        }

        Key1(Godot.Key.D, false);
        await Seconds(1);
        Check(anchors.Count > 1, F($"panning away (D, 3 s) changes the world the view rides on ({anchors.Count - 1} times)"));
        Check(steps > 0 && worst <= limit, F($"…and no world takes a step for it: nearest to the limit {worst * 1000:0.0} mm in a frame, where its orbits allow {limit * 1000:0.0} mm ({steps} steps of worlds in view)"));
    }

    /// <summary>CMOT-15: Off and Subtle chosen while the overview is open: the rings ease to a stop and on again without a jump.</summary>
    private async Task OverviewSetting()
    {
        if (Arg("test-celestial") is { } fixedSetting)
        {
            Log($"SKIP Off and Subtle in the overview: --test-celestial={fixedSetting} decides");
            return;
        }

        foreach (var (setting, rate) in new[] { (CelestialMotionSetting.Off, 0.0), (CelestialMotionSetting.Subtle, 1.0) })
        {
            var last = P.UniverseOnScreen().ToDictionary(w => w.Id, w => w.At);
            App.SetPreferences(App.Preferences with { CelestialMotion = setting }); // [direct] what the Settings row does (its own checks are in the shared part)
            var (worst, from) = (0f, ClockSeconds);
            while (ClockSeconds - from < CelestialEaseWaitSeconds)
            {
                await Frames(1);
                foreach (var w in P.UniverseOnScreen())
                {
                    if (last.TryGetValue(w.Id, out var was)) worst = MathF.Max(worst, was.DistanceTo(w.At));
                    last[w.Id] = w.At;
                }
            }

            Check(last.Count > 0 && P.CelestialTime.Rate == rate && worst < CelestialJumpLimitPixels, F($"{CelestialMotionSettings.Title(setting)} in the overview: the rate is {P.CelestialTime.Rate:0.00} and none of {last.Count} worlds in view moved more than {worst:0.000} px in a frame"));
        }

        App.SetPreferences(App.Preferences.ResetToDefaults());
    }

    /// <summary>A clip of the overview framed on the Starter Sky, with the camera left alone.</summary>
    private async Task CelestialOverviewClip()
    {
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await Seconds(CelestialClipSeconds);
        Check(P.UniverseOpen, "the overview stayed open");
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 4);
    }
}
