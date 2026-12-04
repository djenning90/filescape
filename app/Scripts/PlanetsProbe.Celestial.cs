using System.Text.Json;
using FileScape.App.Planets;
using FileScape.Core.Interaction;
using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// <c>--automate=planets-celestial --root=sample</c> (CMOT-1..21, AD-106): the worlds' slow motion in the running game. It
/// owns the shared part: the Settings row with a real mouse and keyboard, the clock through Off, Subtle, a background
/// window, the overview and a skip. The surface's and the overview's own checks are in
/// <c>PlanetsProbe.CelestialSurface.cs</c> and <c>PlanetsProbe.CelestialOverview.cs</c>.
/// <para>
/// <c>--celestial-part=</c> chooses what runs: <c>all</c> (the default: settings, surface, overview, views), <c>settings</c>,
/// <c>surface</c>, <c>overview</c>, <c>views</c> (both views of six worlds in one frame), or one clip for <c>--write-movie … --fixed-fps 30</c>: <c>clip-surface</c>,
/// <c>clip-overview</c>, <c>clip-flight</c>. A clip never skips time: what it shows is what a player would see, with
/// the worlds, the stars and the overview's globes at <c>--test-celestial-rate=K</c> times their speed and everything else (the
/// traveller, a flight, the scenery's and the overview's own animation) at its real one.
/// </para>
/// <para>
/// What a change must preserve: each part leaves the game as it found it (the Starter Sky's surface, Settings closed,
/// Subtle, the window's focus honoured as under any journey), so the parts run in any combination; the settings checks
/// need the preferences to decide, so they are skipped under <c>--test-celestial</c>, which overrides them.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The most a world may move on screen in one frame when the setting or the focus changes, pixels: more would be a visible jump (CMOT-15).</summary>
    private const float CelestialJumpLimitPixels = 1f;

    /// <summary>How long after a change the rate must have arrived, seconds: <see cref="CelestialTuning.RateEase"/> (2 s) and a margin.</summary>
    private const double CelestialEaseWaitSeconds = 2.6;

    /// <summary>Each recorded stay, seconds of film: long enough to see whether anything reads as drift.</summary>
    private const double CelestialClipSeconds = 25;

    private async Task CelestialRun()
    {
        var part = Arg("celestial-part") ?? "all";
        await Until(() => App.Tree is { Count: > 1 } && App.Experience == Experience.Planets && P.Composition != null, 30);
        await WaitSettled();
        await WaitOwnListing("the Starter Sky", "the celestial checks");
        P.PauseMeteors(true);
        await Until(() => P.CameraSettled, 8);
        await Seconds(1.0);
        var c = P.CelestialTime;
        Log(F($"celestial motion: {CelestialMotionSettings.Key(c.Setting)}, t {c.Seconds:0.00} s, rate {c.Rate:0.00}, held {c.Held}; part {part}"));
        switch (part)
        {
            case "clip-surface": await CelestialSurfaceClip(); return;
            case "clip-overview": await CelestialOverviewClip(); return;
            case "clip-flight": await CelestialFlightClip(); return;
        }

        if (!Check(part is "all" or "settings" or "surface" or "overview" or "views", $"--celestial-part={part} is a part of this journey")) return;
        if (part is "all" or "settings") await CelestialSharedSteps();
        if (part is "all" or "surface") await CelestialSurfaceSteps();
        if (part is "all" or "overview") await CelestialOverviewSteps();
        if (part is "all" or "views") await CelestialBothViews();
    }

    // ------------------------------------------------------------------ the two views against each other

    /// <summary>The surface's turn may differ from the one worked out from the overview's ring by this much, degrees (CMOT-8).</summary>
    private const double CelestialViewsDegrees = 0.1;

    /// <summary>
    /// CMOT-8, CMOT-18: the same systems at the same time in both views, on six worlds (two of them nested). The sky is placed also while the
    /// overview is open, so both are measured in one frame: the angle by which the overview's ring has carried the folder's
    /// worlds gives the swing their places in the folder's own sky must have, and the angle of the parent's ring the one the
    /// world above must have. The stills are of each world's overview at 0 and 5 minutes.
    /// </summary>
    private async Task CelestialBothViews()
    {
        var root = App.Navigator.Current;
        foreach (var path in new[] { "", "Constellations", "Lantern Workshop", "Event Horizon", @"Event Horizon\Debris Field", @"Long Way Down\Meadow Gate" })
        {
            if (path.Length > 0)
            {
                await GoToPath(Tree.FullPath(root) + @"\" + path);
                await Until(() => Tree.FullPath(App.Navigator.Current).EndsWith(path, StringComparison.OrdinalIgnoreCase) && !P.Busy, 15);
                if (!Check(Tree.FullPath(App.Navigator.Current).EndsWith(path, StringComparison.OrdinalIgnoreCase), $"went to {path}")) continue;
                await WaitOwnListing(path, "both views of it are compared");
                await Seconds(1.0);
            }

            var here = App.Navigator.Current;
            var name = path.Length == 0 ? "the Starter Sky" : path;
            await CelestialTo(0);
            await Key(Godot.Key.T);
            await Until(() => P.UniverseOpen && !P.Busy, 10);
            await Seconds(4); // the pull-back, and the systems that open round you
            await CelestialTo(0);
            var parent = Tree[here].ParentId;
            var above = P.SkyTransform(parent)?.AffineInverse().Origin; // this world's place in the frame of the world above, at time 0
            foreach (var minutes in new[] { 0, 5, 23 })
            {
                await CelestialTo(minutes);
                CelestialViewsAgree($"{name}, {minutes} min", here, parent, above);
                if (minutes > 5) continue;
                await Seconds(0.7); // a system that opens or folds at the new places finishes its fade
                await Shot($"celestial-both-{(path.Length == 0 ? "starter-sky" : path.Split('\\')[^1].ToLowerInvariant().Replace(' ', '-'))}-overview-{minutes}min");
            }

            await Key(Godot.Key.Escape);
            await Until(() => !P.UniverseOpen && !P.Busy, 10);
        }

        await GoToPath(Tree.FullPath(root));
        await Until(() => App.Navigator.Current == root && !P.Busy, 15);
    }

    /// <summary>One frame's comparison: from each ring's angle in the overview, the swing that the surface's sky must show.</summary>
    private void CelestialViewsAgree(string when, int here, int parent, Vector3? aboveAtZero)
    {
        var t = P.CelestialNow;
        static double TurnAboutPole(Vector3 from, Vector3 to) => Mathf.RadToDeg(new Vector2(from.Z, from.X).AngleTo(new Vector2(to.Z, to.X))); // about +Y, right-handed
        double SwingFor(double ringDegrees, double limitDegrees) => limitDegrees * Math.Sin(P.Celestial.Tuning.SkySwingsPerOrbit * ringDegrees * Math.PI / 180);

        var (worlds, worst, ring, swing) = (0, 0.0, double.NaN, double.NaN);
        var limit = P.Celestial.SkySwingOf(CelestialSky.ChildPads(P.Composition!)).Value;
        foreach (var id in P.ChildWorldIds.ToList())
        {
            if (P.SkyPlaces(id) is not { } sky || P.UniverseTurnedDegrees(id) is not { } turned) continue;
            (ring, swing) = (turned, TurnAboutPole(sky.Composed, sky.Now));
            worst = Math.Max(worst, Math.Abs(swing - SwingFor(ring, limit)));
            worlds++;
        }

        if (worlds == 0) Log($"  {when}: it has no worlds of its own to compare");
        else Check(worst < CelestialViewsDegrees, F($"{when} (t {t:0.0} s): in one frame the overview's ring has turned {ring:0.00}° and the {worlds} worlds in this sky {swing:+0.00;-0.00;0.00}°: what that ring's angle asks for, within {worst:0.000}°"));

        // The world above: how far it has swung is read from where it hangs, as this world's place seen from there.
        if (aboveAtZero is not { } rest || P.SkyTransform(parent) is not { } now || P.UniverseTurnedDegrees(here) is not { } parentRing) return;
        var seen = TurnAboutPole(rest, now.AffineInverse().Origin);
        // What it should be is worked out from the folder above itself: whether its sky hangs this world at all (not in its
        // belt), and how crowded that sky is.
        var theirs = P.NeighbourComposition(parent)!;
        var hangs = theirs.SkyBodies.Any(k => k.TargetId == here && !k.InBelt && !k.IsParent);
        var asked = hangs ? SwingFor(parentRing, P.Celestial.SkySwingOf(CelestialSky.ChildPads(theirs)).Value) : 0;
        Check(Math.Abs(seen - asked) < CelestialViewsDegrees, F($"{when}: the ring of the world above has turned {parentRing:0.00}° and that world has swung {seen:+0.00;-0.00;0.00}° in this sky, within {Math.Abs(seen - asked):0.000}°{(hangs ? "" : " (its sky does not hang this world, so it stands still)")}"));
    }

    // ------------------------------------------------------------------ the setting, the focus, the clock

    private async Task CelestialSharedSteps()
    {
        if (Arg("test-celestial") is { } fixedSetting)
        {
            Log($"SKIP the Settings checks: --test-celestial={fixedSetting} decides, not the preferences");
        }
        else
        {
            await CelestialSettingSteps();
        }

        await CelestialFocusSteps();
        await CelestialClockSteps();
        if (Arg("test-celestial") == null) await CelestialOffTravel();
    }

    /// <summary>
    /// CMOT-15: Off chosen in the middle of a session, with the worlds away from their usual places: a flight out, the way
    /// back and the overview work as ever, and nothing in the sky has moved meanwhile.
    /// </summary>
    private async Task CelestialOffTravel()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        P.AdvanceCelestial(TimeSpan.FromMinutes(7)); // [direct]
        App.SetPreferences(App.Preferences with { CelestialMotion = CelestialMotionSetting.Off }); // [direct] what the Settings row does
        await Until(() => P.CelestialTime.Rate == 0, 4);
        await Frames(2);
        var t = P.CelestialTime.Seconds;
        var sky = P.ChildWorldIds.ToDictionary(id => id, id => P.SkyTransform(id)!.Value);
        var away = sky.Max(w => P.SkyPlaces(w.Key) is { } at ? at.Composed.DistanceTo(at.Now) : 0);
        Check(P.CelestialTime.Rate == 0 && away > 1, F($"Off in the middle of a session: stopped at {t / 60:0.0} min, the worlds up to {away:0.0} m from their usual places"));
        _recording = true; // the landing's step on screen (PlanetsProbe.cs)
        App.Selection.Select(target); // [direct] the selection a click makes
        await Frames(2);
        foreach (var (key, to, name) in new[] { (Godot.Key.G, target, "Garden Photos"), (Godot.Key.Backspace, root, "the Starter Sky") })
        {
            await Fly(key, to, name);
            Check(P.LastLandingUpError < 2f && P.LargestRouteEndGapMetres is >= 0 and < CelestialRouteEndMetres, F($"  with Off: feet first ({P.LastLandingUpError:0.00}°), the route's end {P.LargestRouteEndGapMetres * 100:0.0} cm from the touchdown point"));
            await Seconds(1.5);
        }

        _recording = false;
        var feet = P.Walker.Feet;
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 4);
        await Seconds(2);
        var (at0, anchor) = (P.UniverseOnScreen().Select(w => w.Id).ToDictionary(id => id, id => P.UniverseLocal(id) ?? default), P.UniverseAnchor);
        await Seconds(1);
        var still = at0.Max(w => (P.UniverseLocal(w.Key) ?? default).DistanceTo(w.Value));
        Check(P.UniverseAnchor != anchor || still < 1e-4f, F($"with Off: the overview's {at0.Count} worlds in view stand still ({still * 1000:0.00} mm in a second)"));
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 10);
        await Until(() => !P.Busy && P.CameraSettled, 8);
        var moved = System.Numerics.Vector3.Distance(feet, P.Walker.Feet);
        var skyMoved = sky.Max(w => P.SkyTransform(w.Key) is { } now ? now.Origin.DistanceTo(w.Value.Origin) : 999);
        Check(App.Navigator.Current == root && moved < 1e-3f && P.CelestialTime.Seconds == t && skyMoved < 0.001f,
            F($"with Off: back from the overview you stand where you stood ({moved * 1000:0.00} mm away), the time is the same and the {sky.Count} worlds hang where they were ({skyMoved * 1000:0.00} mm)"));
        App.SetPreferences(App.Preferences.ResetToDefaults());
        await Until(() => P.CelestialTime.Rate == 1, 4);
        Check(P.CelestialTime.Rate == 1 && P.CelestialTime.Seconds >= t, "…and Subtle goes on from there");
        P.AdvanceCelestial(TimeSpan.FromMinutes(-7));
        await Frames(2);
    }

    /// <summary>CMOT-14, CMOT-15: the row fits, works by mouse and by keys, is saved as a choice only when chosen, and eases the motion without a jump.</summary>
    private async Task CelestialSettingSteps()
    {
        Check(App.Preferences.CelestialMotion == null && P.CelestialTime.Setting == CelestialMotionSettings.GameDefault, $"not chosen: the game's default is in force ({P.CelestialTime.Setting})");
        await Key(Godot.Key.F4);
        await Until(() => App.Hud.SettingsVisible, 4);
        await Frames(3);
        var panel = App.Hud.SettingsPanelRect;
        var view = App.GetViewport().GetVisibleRect();
        var scale = App.GetWindow().ContentScaleFactor;
        var row = App.Hud.CelestialMotionRect;
        Log(F($"Settings: the panel is {panel.Size.X:0}×{panel.Size.Y:0} units at UI {scale:0.##} = {panel.Size.X * scale:0}×{panel.Size.Y * scale:0} px; the Celestial motion row at ({row.Position.X:0},{row.Position.Y:0}) {row.Size.X:0}×{row.Size.Y:0}"));
        Check(view.Encloses(panel) && App.Hud.SettingsScrollRect.Encloses(row) && panel.Encloses(App.Hud.SettingsCloseRect), F($"Settings fits the window ({view.Size.X:0}×{view.Size.Y:0} units), with the row and Close in view"));
        await SettingsHeightSettled(F($"{App.GetWindow().Size.X}×{App.GetWindow().Size.Y} at UI {scale:0.##}"));
        await Shot("settings-celestial-motion");

        // Another setting is changed by a click: the motion stays unchosen.
        await Click(App.Hud.ReverseHorizontalRect.GetCenter());
        var other = App.Preferences;
        await Click(App.Hud.ReverseHorizontalRect.GetCenter());
        Check(other != Preferences.Default && other.CelestialMotion == null && App.Preferences.CelestialMotion == null, "changing another setting does not choose a celestial motion");

        // Off, with the mouse: the drop-down, then its row.
        await Click(App.Hud.CelestialMotionRect.GetCenter());
        await Until(() => App.Hud.CelestialMotionListOpen, 2);
        Check(App.Hud.CelestialMotionListOpen, "a click opens the Celestial motion list");
        await Shot("settings-celestial-motion-list");
        await Click(App.Hud.CelestialMotionListRow(CelestialIndex(CelestialMotionSetting.Off)).GetCenter());
        await Frames(2);
        Check(App.Preferences.CelestialMotion == CelestialMotionSetting.Off && P.CelestialTime.Setting == CelestialMotionSetting.Off && App.Hud.CelestialMotionText == "Off" && App.Hud.SettingsVisible,
            $"the mouse chooses Off: saved as {App.Preferences.CelestialMotion}, in force {P.CelestialTime.Setting}, shown “{App.Hud.CelestialMotionText}”, Settings still open");
        await CelestialEase("Off, with Settings open", 0);
        await Shot("settings-celestial-motion-off");

        // Subtle, with the keys alone, from Settings opened afresh: Tab to the row, Enter opens the list, the arrow moves, Enter chooses.
        await Key(Godot.Key.Escape);
        await Until(() => !App.Hud.SettingsVisible, 2);
        await Key(Godot.Key.F4);
        await Until(() => App.Hud.SettingsVisible, 2);
        await Frames(3);
        var tabs = 0;
        while (!App.Hud.CelestialMotionFocused && tabs < 30)
        {
            await Key(Godot.Key.Tab);
            tabs++;
        }

        Check(App.Hud.CelestialMotionFocused && tabs > 0, $"Tab reaches the Celestial motion row ({tabs} presses from the first setting)");
        await Key(Godot.Key.Enter);
        await Until(() => App.Hud.CelestialMotionListOpen, 2);
        Check(App.Hud.CelestialMotionListOpen, "Enter opens its list");
        await Key(Godot.Key.Up);
        await Key(Godot.Key.Enter);
        await Frames(3);
        Check(App.Preferences.CelestialMotion == CelestialMotionSetting.Subtle && P.CelestialTime.Setting == CelestialMotionSetting.Subtle && App.Hud.CelestialMotionText.StartsWith("Subtle", StringComparison.Ordinal) && !App.Hud.CelestialMotionListOpen,
            $"the keys choose Subtle: saved as {App.Preferences.CelestialMotion}, in force {P.CelestialTime.Setting}, shown “{App.Hud.CelestialMotionText}”");
        await CelestialEase("Subtle, with Settings open", 1);
        await Key(Godot.Key.Escape);
        await Until(() => !App.Hud.SettingsVisible, 2);
        Check(!App.Hud.SettingsVisible && P.CelestialTime.Rate >= 1, F($"Settings is closed; the motion goes on (rate {P.CelestialTime.Rate:0.00})"));
        App.SetPreferences(App.Preferences.ResetToDefaults()); // as Reset to defaults does
        Check(App.Preferences.CelestialMotion == null && P.CelestialTime.Setting == CelestialMotionSettings.GameDefault, "Reset to defaults forgets the choice");
        await Frames(2);
        await CelestialSettingsInShortWindows();
    }

    /// <summary>A 1280 × 720 window at UI 1.0 and 1.25: Settings is taller than it, so its rows scroll; Tab brings the row into view and Close stays in reach.</summary>
    private async Task CelestialSettingsInShortWindows()
    {
        var window = App.GetWindow();
        var (size0, scale0) = (window.Size, window.ContentScaleFactor);
        window.Size = new Vector2I(1280, 720);
        foreach (var scale in new[] { 1f, 1.25f })
        {
            window.ContentScaleFactor = scale;
            await Frames(8);
            await Key(Godot.Key.F4);
            await Until(() => App.Hud.SettingsVisible, 2);
            await Frames(3);
            for (var tabs = 0; !App.Hud.CelestialMotionFocused && tabs < 30; tabs++) await Key(Godot.Key.Tab);
            await Frames(3);
            var (view, panel) = (App.GetViewport().GetVisibleRect(), App.Hud.SettingsPanelRect);
            Check(view.Encloses(panel) && App.Hud.SettingsScrollRect.Encloses(App.Hud.CelestialMotionRect) && panel.Encloses(App.Hud.SettingsCloseRect) && view.Encloses(App.Hud.SettingsCloseRect),
                F($"1280×720 at UI {scale:0.##}: Settings ({panel.Size.X:0}×{panel.Size.Y:0} units at {panel.Position.X:0},{panel.Position.Y:0}) fits the window ({view.Size.X:0}×{view.Size.Y:0}); Tab brings the Celestial motion row into view; Close is in reach"));
            await SettingsHeightSettled(F($"1280×720 at UI {scale:0.##}"));
            await Shot(F($"settings-celestial-motion-1280x720-ui{scale:0.00}"));
            await Click(App.Hud.SettingsCloseRect.GetCenter());
            await Until(() => !App.Hud.SettingsVisible, 2);
            Check(!App.Hud.SettingsVisible, "a click on Close closes it");
        }

        window.ContentScaleFactor = scale0;
        window.Size = size0;
        await Frames(8);
    }

    /// <summary>The panel keeps one size (its texts wrap by its width, and its width depends on the scroll bar), and scrolls only where the window is shorter than it needs.</summary>
    private async Task SettingsHeightSettled(string where)
    {
        var sizes = new HashSet<Vector2>();
        for (var i = 0; i < 20; i++)
        {
            sizes.Add(App.Hud.SettingsPanelRect.Size);
            await Frames(1);
        }

        var (panel, view) = (App.Hud.SettingsPanelRect, App.GetViewport().GetVisibleRect());
        var full = panel.Size.Y >= view.Size.Y - 2 * 16 - 1; // all the room there is: 16 units are kept above and below (Hud.Settings)
        Check(sizes.Count == 1 && App.Hud.SettingsScrolls == full, F($"{where}: Settings keeps its size for 20 frames ({string.Join(", ", sizes)}) and scrolls only in a window too short for it (scrolls {App.Hud.SettingsScrolls}, window {view.Size.Y:0} units high)"));
    }

    /// <summary>The drop-down's row of a setting.</summary>
    private static int CelestialIndex(CelestialMotionSetting s) => CelestialMotionSettings.All.ToList().IndexOf(s);

    /// <summary>CMOT-16: a window in the background eases the motion to a stop, and its return lets it go on from there.</summary>
    private async Task CelestialFocusSteps()
    {
        if (P.CelestialTime.Setting == CelestialMotionSetting.Off)
        {
            Log("SKIP the focus checks: nothing moves under --test-celestial=off");
            return;
        }

        App.HonourFocusLoss = true; // under --automate the app ignores focus loss unless told otherwise (KD-31)
        GetTree().Root.PropagateNotification((int)NotificationApplicationFocusOut); // [direct] what the engine sends; the real window keeps its focus
        await Frames(2);
        Check(P.CelestialTime.Held, "the window in the background holds the motion");
        await CelestialEase("in the background", 0);
        GetTree().Root.PropagateNotification((int)NotificationApplicationFocusIn);
        App.HonourFocusLoss = false;
        await Frames(2);
        Check(!P.CelestialTime.Held && P.CelestialTime.Setting != CelestialMotionSetting.Off, "back in front it is let go, with the setting as it was");
        await CelestialEase("back in front", 1);
    }

    /// <summary>CMOT-10, CMOT-17 (the clock's part): the overview does not touch the time, a skip moves the time and the stars together, and the state file tells the time.</summary>
    private async Task CelestialClockSteps()
    {
        var t0 = P.CelestialTime.Seconds;
        var stars = P.SkyTurnDegrees;
        var from = ClockSeconds;
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await Seconds(1.0);
        var inside = P.CelestialTime.Seconds;
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen && !P.Busy, 10);
        await Frames(2);
        var t1 = P.CelestialTime.Seconds;
        var moved = (t1 - t0) / App.CelestialInstrumentRate;
        var passed = ClockSeconds - from;
        // Real frames longer than the long-frame limit are not caught up, so it may be behind the clock, never ahead (a frame's slack).
        Check(P.CelestialTime.Setting == CelestialMotionSetting.Off ? moved == 0 : inside > t0 && moved > passed * 0.5 && moved < passed + 0.05,
            F($"the overview opened and closed in {passed:0.00} s: celestial time went on by {moved:0.00} s, with no reset"));

        // A time-lapse must show the worlds and the stars as they go together in the game.
        var starMinutes = Mathf.PosMod(P.SkyTurnDegrees - stars, 360f) / PlanetWorld.SkyTurnDegreesPerMinute / App.CelestialInstrumentRate;
        Check(Math.Abs(starMinutes * 60 - passed) < passed * 0.1 + 0.05, F($"the stars turned {starMinutes * 60:0.00} s' worth in the same time{(App.CelestialInstrumentRate == 1 ? "" : F($", both at {App.CelestialInstrumentRate:0} times the speed"))}"));

        var before = (P.CelestialTime.Seconds, P.SkyTurnDegrees);
        P.AdvanceCelestial(TimeSpan.FromMinutes(5)); // [direct]
        var after = (P.CelestialTime.Seconds, P.SkyTurnDegrees);
        var sky = Mathf.PosMod(after.SkyTurnDegrees - before.SkyTurnDegrees, 360f);
        Check(Math.Abs(after.Seconds - before.Seconds - 300) < 1e-6 && Mathf.Abs(sky - 5 * PlanetWorld.SkyTurnDegreesPerMinute) < 0.01f, F($"[direct] five minutes on: celestial time +{after.Seconds - before.Seconds:0.0} s, the stars +{sky:0.00}°"));
        await Frames(2);
        using var state = JsonDocument.Parse("{\"x\":0" + P.StateJson() + "}");
        var json = state.RootElement.GetProperty("planets").GetProperty("celestial");
        Check(Math.Abs(json.GetProperty("seconds").GetDouble() - P.CelestialNow) < 0.002 && json.GetProperty("setting").GetString() == CelestialMotionSettings.Key(P.CelestialTime.Setting), $"the state file tells the celestial time: {json.GetRawText()}");
        P.AdvanceCelestial(TimeSpan.FromMinutes(-5));
        await Frames(2);
    }

    /// <summary>
    /// Follows the clock and the worlds in view while the rate eases to <paramref name="rate"/>: the time never jumps or
    /// goes back, the rate only moves towards its goal and takes about two seconds, and no world steps on screen.
    /// </summary>
    private async Task CelestialEase(string when, double rate)
    {
        var watched = P.WorldsInView();
        var places = watched.ToDictionary(id => id, id => P.WorldOnScreen(id).Centre);
        var (start, last) = (P.CelestialTime, P.CelestialTime);
        var (largestStep, largestPixels, wrongWay, arrivedAt, from) = (0.0, 0f, 0, -1.0, ClockSeconds);
        while (ClockSeconds - from < CelestialEaseWaitSeconds)
        {
            await Frames(1);
            var now = P.CelestialTime;
            largestStep = Math.Max(largestStep, now.Seconds - last.Seconds);
            if (now.Seconds < last.Seconds || Math.Abs(now.Rate - rate) > Math.Abs(last.Rate - rate) + 1e-9) wrongWay++;
            if (arrivedAt < 0 && now.Rate == rate) arrivedAt = ClockSeconds - from;
            last = now;
            foreach (var id in watched)
            {
                var at = P.WorldOnScreen(id).Centre;
                largestPixels = Mathf.Max(largestPixels, at.DistanceTo(places[id]));
                places[id] = at;
            }
        }

        var limit = CelestialTuning.Default.LongestStep.TotalSeconds * App.CelestialInstrumentRate + 1e-9;
        Check(last.Rate == rate && wrongWay == 0 && largestStep <= limit, F($"{when}: the rate eased from {start.Rate:0.00} to {last.Rate:0.00} in {arrivedAt:0.00} s; celestial time {start.Seconds:0.00} → {last.Seconds:0.00} s, its largest step {largestStep * 1000:0.0} ms, {wrongWay} backward steps"));
        Check(watched.Count > 0 && largestPixels <= CelestialJumpLimitPixels, F($"{when}: {watched.Count} worlds in view, none moved more than {largestPixels:0.000} px in a frame"));
    }
}
