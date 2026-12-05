using FileScape.Core.Planets;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App;

/// <summary>
/// Slice M's parts of <c>planets-living-sky</c> (AD-107): the surface sky's motion and spin, measured on what is drawn.
/// <list type="bullet">
/// <item><c>pace</c> (LSKY-1): on seven kinds of world at surface minute 0, 7 and 23, standing at the arrival and looking at
/// the forward horizon, the backdrop at the view's centre moves at least <see cref="PaceBackdropPxPerSecond"/> and in every
/// 2 s window something in the middle half of the view moves at least <see cref="PaceWindowPixels"/>;</item>
/// <item><c>calm</c> (LSKY-2): the caps, from the arrival and towards the world above: backdrop, crown centres, spin rims,
/// belt moons, the world above;</item>
/// <item><c>rest</c> (LSKY-3): 30 minutes sampled each second, no 10 s window in which everything tracked is still;</item>
/// <item><c>pads</c> (LSKY-4): after 10 minutes each crown world is still over its pad (the crown check of planets-celestial);</item>
/// <item><c>tidal</c> (LSKY-7): an approached world's decorative time stops within a second of the departure; standing below
/// it for 10 minutes the world above moves 0 px; after the landing it is within its drift's reach of its composed direction;</item>
/// <item><c>landing</c> (LSKY-9, LSKY-10): a flight down and back: no extra step of the backdrop in the landing frame, exact
/// landings, and 5 minutes of surface time turn the sky by exactly 5 × the day rate;</item>
/// <item><c>off</c> (LSKY-19): Off (or, under <c>--test-celestial</c>, which overrides the preference, the window held in the
/// background, which eases the same shared rate) slows everything, the stars included, to a stop in its ease with no step
/// growing, holds it still, and Subtle takes it up again; a flight out and back works meanwhile;</item>
/// <item><c>clip</c> (not in <c>all</c>): a recording at normal speed for the rate ladders (design §3): <c>--clip=horizon</c>
/// (the forward horizon from the arrival), <c>above</c> (turned to the world above), <c>crown</c> (two or three crown worlds),
/// <c>overview</c> (the overview with one world selected and zoomed in); <c>--clip-world=</c> a path under the Starter Sky.
/// It holds still for <see cref="ClipSeconds"/> and logs the measured px/s of the backdrop, crown centres, spin features and
/// belt moons after the first <see cref="ClipSettleSeconds"/>.</item>
/// </list>
/// Speeds are in pixels per second at a 900 px tall window (docs/units.md). Minutes pass by [direct] skips of the clock
/// (<c>AdvanceCelestial</c>), labelled so; <c>pace</c> and the clip use frames at the game's own rate (no skips).
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): <see cref="LivingSkyMotionPart"/> returns false
/// for a part it does not know, without side effects; each part starts and ends on the Starter Sky's surface.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts <c>--part=all</c> runs from this file (the recording clip is handled but not listed).</summary>
    private static readonly string[] LivingSkyMotionParts = ["pace", "calm", "rest", "pads", "tidal", "landing", "off"];

    /// <summary>LSKY-1: the backdrop at the view's centre moves at least this fast standing at the arrival, px/s.</summary>
    private const float PaceBackdropPxPerSecond = 1.0f;

    /// <summary>LSKY-1: in every 2 s window something in the middle half of the view moves at least this far, px.</summary>
    private const float PaceWindowPixels = 2f, PaceWindowSeconds = 2f;

    /// <summary>How long <c>pace</c> watches each scene, seconds of game time (two windows).</summary>
    private const float PaceWatchSeconds = 4f;

    /// <summary>LSKY-2 caps, px/s: the backdrop at the view's centre, crown centres, spin rims, belt moons; the world above is still.</summary>
    private const float CalmBackdropPxPerSecond = 3.5f, CalmCrownPxPerSecond = 2f, CalmRimPxPerSecond = 4f, CalmBeltPxPerSecond = 2f, CalmAbovePxPerSecond = 0.01f;

    /// <summary>LSKY-3: no window this long, seconds, in which every tracked element moves less than <see cref="RestStillPixels"/>.</summary>
    private const int RestWindowSeconds = 10, RestMinutes = 30;

    private const float RestStillPixels = 1f;

    /// <summary>LSKY-7: an approached world's decorative time must have stopped within this long of the departure's start, seconds (SurfaceMotionTuning.ApproachSettle and a frame).</summary>
    private const float TidalSettleSeconds = 1.05f;

    /// <summary>LSKY-10: in the landing frame the backdrop may step at most this much more than in the flight's frames before it, px.</summary>
    private const float LandingBackdropExtraPixels = 0.5f;

    /// <summary>A frame's step smaller than this is no motion, px (float rounding of a still projection).</summary>
    private const float StillStepPixels = 1e-3f;

    /// <summary>A recording clip: how long it holds still, and the settling margin left out of its measurements, seconds.</summary>
    private const float ClipSeconds = 20f, ClipSettleSeconds = 3f;

    /// <summary>The scenes of brief §1 (small, crowded, nested, repository, hazard), paths under the Starter Sky ("" is the root).</summary>
    private static readonly string[] LivingSkyScenes =
    [
        "",
        "Constellations",
        "Lantern Workshop",
        "Event Horizon",
        @"Event Horizon\Debris Field",
        @"Long Way Down\Meadow Gate",
        @"Long Way Down\Meadow Gate\Fern Trail\Old Bridge\Deep Woods\Hollow Oak\Glowing Spring",
    ];

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise.</summary>
    private async Task<bool> LivingSkyMotionPart(string part)
    {
        switch (part)
        {
            case "pace": await LivingSkyPace(); return true;
            case "calm": await LivingSkyCalm(); return true;
            case "rest": await LivingSkyRest(); return true;
            case "pads": await LivingSkyPads(); return true;
            case "tidal": await LivingSkyTidal(); return true;
            case "landing": await LivingSkyLanding(); return true;
            case "off": await LivingSkyOff(); return true;
            case "clip": await LivingSkyClip(); return true;
            default: return false;
        }
    }

    // ------------------------------------------------------------------ what is tracked on screen

    /// <summary>Viewport units to pixels of a 900 px tall window.</summary>
    private float To900 => 900f / App.GetViewport().GetVisibleRect().Size.Y;

    /// <summary>Whether a direction from the camera is open sky: neither the ground nor the world above in front of it.</summary>
    private bool OpenSky(Vector3 direction) => !P.HiddenByWorlds(P.Camera.GlobalPosition + direction * 1500f);

    /// <summary>
    /// Reference stars: sky directions (in the sky's own frame, so they turn with the backdrop) under up to
    /// <paramref name="count"/> screen points spread round the view's middle, each moved up until it is open sky. The first
    /// is the one nearest the view's centre.
    /// </summary>
    private List<NVector3> ReferenceStars(int count = 5)
    {
        var size = App.GetViewport().GetVisibleRect().Size;
        Vector2[] spots = [new(0.5f, 0.5f), new(0.3f, 0.35f), new(0.7f, 0.35f), new(0.3f, 0.6f), new(0.7f, 0.6f)];
        var inverse = System.Numerics.Quaternion.Conjugate(P.Sky.Orientation);
        var stars = new List<NVector3>();
        foreach (var f in spots.Take(count))
        {
            for (var y = f.Y; y > 0.02f; y -= 0.02f)
            {
                var ray = P.Camera.ProjectRayNormal(new Vector2(f.X, y) * size);
                if (!OpenSky(ray)) continue;
                stars.Add(NVector3.Transform(Planets.PlanetWorld.Nv(ray), inverse));
                break;
            }
        }

        return stars;
    }

    /// <summary>Where a reference star is drawn now (viewport units), or null behind the camera.</summary>
    private Vector2? StarOnScreen(NVector3 skyDirection)
    {
        var at = P.Camera.GlobalPosition + Planets.PlanetWorld.Gd(P.Sky.ToPlanet(skyDirection)) * 1500f;
        return P.Camera.IsPositionBehind(at) ? null : P.Camera.UnprojectPosition(at);
    }

    /// <summary>
    /// Every tracked thing on screen now, by a key: reference stars ("star i"), crown centres ("world id"), points on each
    /// crown world's spinning body seen relative to its centre ("rim id/k", only those on its near side), belt moons of the
    /// world you stand on ("moon id") and the world above ("above").
    /// </summary>
    private Dictionary<string, Vector2> SkySample(List<NVector3> stars)
    {
        var at = new Dictionary<string, Vector2>();
        for (var i = 0; i < stars.Count; i++)
        {
            if (StarOnScreen(stars[i]) is { } s) at[$"star {i}"] = s;
        }

        var cam = P.Camera.GlobalPosition;
        foreach (var id in P.WorldsInView())
        {
            var (c, r) = P.WorldOnScreen(id);
            if (r < 1) continue;
            at[$"world {id}"] = c;
            var centre = P.SkyTransform(id)!.Value.Origin;
            var points = P.SkyBodyPoints(id, 8);
            for (var k = 0; k < points.Count; k++)
            {
                if ((points[k] - centre).Dot(cam - centre) > 0) at[$"rim {id}/{k}"] = P.Camera.UnprojectPosition(points[k]) - c;
            }
        }

        var here = App.Navigator.Current;
        foreach (var m in P.Composition?.SkyBodies.Where(k => k.InBelt) ?? [])
        {
            if (P.BeltMoonDrawn(here, m.TargetId) is { } p && !P.Camera.IsPositionBehind(p) && !P.HiddenByWorlds(p) && App.GetViewport().GetVisibleRect().HasPoint(P.Camera.UnprojectPosition(p)))
                at[$"moon {m.TargetId}"] = P.Camera.UnprojectPosition(p);
        }

        var parent = Tree[here].ParentId;
        if (parent >= 0 && P.WorldOnScreen(parent) is { Radius: > 0 } above && App.GetViewport().GetVisibleRect().HasPoint(above.Centre)) at["above"] = above.Centre;
        return at;
    }

    /// <summary>The fastest of each kind between two samples <paramref name="seconds"/> apart, px/s at 900 px tall.</summary>
    private Dictionary<string, float> Speeds(Dictionary<string, Vector2> a, Dictionary<string, Vector2> b, float seconds)
    {
        var kinds = new Dictionary<string, float>();
        foreach (var (key, from) in a)
        {
            if (!b.TryGetValue(key, out var to)) continue;
            var kind = key.Split(' ')[0];
            var v = from.DistanceTo(to) * To900 / seconds;
            kinds[kind] = MathF.Max(kinds.GetValueOrDefault(kind), v);
        }

        return kinds;
    }

    private static string Describe(Dictionary<string, float> speeds) => string.Join(", ", speeds.OrderBy(k => k.Key).Select(k => F($"{k.Key} {k.Value:0.00}")));

    /// <summary>Goes to a scene under the Starter Sky (by the real Go-to-path) and stands at the arrival facing as you arrive ([direct] the stand).</summary>
    private async Task<bool> LivingSkyScene(int root, string path)
    {
        var want = path.Length == 0 ? Tree.FullPath(root) : Tree.FullPath(root) + @"\" + path;
        if (!string.Equals(Tree.FullPath(App.Navigator.Current), want, StringComparison.OrdinalIgnoreCase))
        {
            await GoToPath(want);
            await Until(() => string.Equals(Tree.FullPath(App.Navigator.Current), want, StringComparison.OrdinalIgnoreCase) && !P.Busy, 15);
        }

        if (!Check(string.Equals(Tree.FullPath(App.Navigator.Current), want, StringComparison.OrdinalIgnoreCase), $"went to {SceneName(path)}")) return false;
        await WaitOwnListing(SceneName(path), "its sky is measured");
        await CelestialStand();
        return true;
    }

    private async Task LivingSkyHome(int root)
    {
        if (App.Navigator.Current == root) return;
        await GoToPath(Tree.FullPath(root));
        await Until(() => App.Navigator.Current == root && !P.Busy, 15);
        await Until(() => P.CameraSettled, 8);
    }

    private static string SceneName(string path) => path.Length == 0 ? "the Starter Sky" : path.Split('\\')[^1];

    private static string Slug(string path) => path.Length == 0 ? "starter-sky" : path.Split('\\')[^1].ToLowerInvariant().Replace(' ', '-');

    // ------------------------------------------------------------------ pace (LSKY-1)

    private async Task LivingSkyPace()
    {
        var root = App.Navigator.Current;
        var start = P.CelestialTime.SurfaceSeconds;
        foreach (var path in LivingSkyScenes)
        {
            if (!await LivingSkyScene(root, path)) continue;
            foreach (var minutes in new[] { 0, 7, 23 })
            {
                P.AdvanceCelestial(TimeSpan.FromSeconds(start + minutes * 60 - P.CelestialTime.SurfaceSeconds)); // [direct] to that minute of this run
                await Frames(3);
                var stars = ReferenceStars();
                if (!Check(stars.Count > 0, $"{SceneName(path)}: open sky in view")) continue;
                var size = App.GetViewport().GetVisibleRect().Size;
                var middle = new Rect2(size / 4, size / 2);
                var samples = new List<(double T, Dictionary<string, Vector2> At)>();
                var t0 = ClockSeconds;
                while (ClockSeconds - t0 < PaceWatchSeconds)
                {
                    samples.Add((ClockSeconds - t0, SkySample(stars)));
                    await Frames(1);
                }

                samples.Add((ClockSeconds - t0, SkySample(stars)));
                var span = (float)(samples[^1].T - samples[0].T);
                var backdrop = samples[0].At.TryGetValue("star 0", out var a) && samples[^1].At.TryGetValue("star 0", out var b) ? a.DistanceTo(b) * To900 / span : 0;
                var upper = Enumerable.Range(1, stars.Count - 1).Select(i => samples[0].At.TryGetValue($"star {i}", out var p) && samples[^1].At.TryGetValue($"star {i}", out var q) ? p.DistanceTo(q) * To900 / span : 0).DefaultIfEmpty(0).Max();
                // Each 2 s window: the largest move of anything in the middle half at the window's start (a rim point counts by its
                // motion round its own world's centre, a lower bound of what is seen).
                var windows = new List<float>();
                for (var w = 0f; w + PaceWindowSeconds <= span + 1e-3f; w += PaceWindowSeconds)
                {
                    var from = samples.First(s => s.T >= w).At;
                    var to = samples.First(s => s.T >= w + PaceWindowSeconds - 1e-3).At;
                    bool InMiddle(KeyValuePair<string, Vector2> e) => middle.HasPoint(e.Key.StartsWith("rim", StringComparison.Ordinal) ? from.GetValueOrDefault("world " + e.Key[4..e.Key.IndexOf('/')]) + e.Value : e.Value);
                    windows.Add(from.Where(e => InMiddle(e) && to.ContainsKey(e.Key)).Select(e => e.Value.DistanceTo(to[e.Key]) * To900).DefaultIfEmpty(0).Max());
                }

                Check(backdrop >= PaceBackdropPxPerSecond && windows.Count > 0 && windows.Min() >= PaceWindowPixels,
                    F($"{SceneName(path)}, surface minute {minutes}: the backdrop at the view's centre moves {backdrop:0.00} px/s (at least {PaceBackdropPxPerSecond}; the fastest reference star higher in the view {upper:0.00}); in each 2 s window something in the middle of the view moves {string.Join(", ", windows.Select(x => F($"{x:0.0}")))} px (at least {PaceWindowPixels})"));
                if (minutes == 0) await Shot($"living-sky-pace-{Slug(path)}");
            }
        }

        await LivingSkyHome(root);
    }

    // ------------------------------------------------------------------ calm (LSKY-2)

    private async Task LivingSkyCalm()
    {
        var root = App.Navigator.Current;
        foreach (var path in new[] { "", "Constellations", @"Event Horizon\Debris Field", @"Long Way Down\Meadow Gate" })
        {
            if (!await LivingSkyScene(root, path)) continue;
            foreach (var view in new[] { "forward", "towards the world above" })
            {
                if (view != "forward")
                {
                    var parent = Tree[App.Navigator.Current].ParentId;
                    var towards = parent >= 0 && P.SkyTransform(parent) is { } above ? above.Origin : Planets.PlanetWorld.Gd(P.Sky.Pole) * 100f;
                    P.AimCameraAlong(FlatTowards(towards));
                    await Until(() => P.CameraSettled, 4);
                    await DragCamera(new Vector2(0, -300)); // look up towards it
                    await Seconds(1.0);
                }

                // The camera must hold still across the measurement (a hazard world's ground, a camera still settling): else again.
                Dictionary<string, float> speeds = [];
                var steady = false;
                for (var attempt = 0; attempt < 4 && !steady; attempt++)
                {
                    await Until(() => P.CameraSettled && P.Walker.Grounded, 4);
                    var stars = ReferenceStars();
                    var cam = P.Camera.GlobalTransform;
                    var a = SkySample(stars);
                    P.AdvanceCelestial(TimeSpan.FromSeconds(10)); // [direct] ten seconds of surface time
                    await Frames(2);
                    speeds = Speeds(a, SkySample(stars), 10);
                    var now = P.Camera.GlobalTransform;
                    steady = cam.Origin.DistanceTo(now.Origin) < 1e-3f && (-cam.Basis.Z).AngleTo(-now.Basis.Z) < Mathf.DegToRad(0.01f);
                    if (!steady) await Seconds(1);
                }

                if (!Check(steady, $"{SceneName(path)}, looking {view}: the camera holds still for the measurement")) continue;
                foreach (var id in P.WorldsInView())
                {
                    var (r, d) = (P.NeighbourComposition(id)!.Shape.Radius * P.SkyTransform(id)!.Value.Basis.Scale.X, P.Camera.GlobalPosition.DistanceTo(P.SkyTransform(id)!.Value.Origin));
                    Log(F($"  {Tree.DisplayName(id)}: {r:0.0} m at {d:0.0} m, near side {SurfaceSkyMotion.DrawnRadiusPixels(r, d):0} px per radian at 900 px; spin period {P.SkyCrownMotion(id).SpinPeriodSeconds / 60:0.0} min, factor {P.SkyDecorative(id).Factor:0.00}"));
                }
                var ok = speeds.GetValueOrDefault("star") <= CalmBackdropPxPerSecond && speeds.GetValueOrDefault("world") <= CalmCrownPxPerSecond
                    && speeds.GetValueOrDefault("rim") <= CalmRimPxPerSecond && speeds.GetValueOrDefault("moon") <= CalmBeltPxPerSecond && speeds.GetValueOrDefault("above") <= CalmAbovePxPerSecond;
                Check(ok, F($"{SceneName(path)}, looking {view}: the fastest of each, px/s: {Describe(speeds)} (caps: star {CalmBackdropPxPerSecond}, world {CalmCrownPxPerSecond}, rim {CalmRimPxPerSecond}, moon {CalmBeltPxPerSecond}, above {CalmAbovePxPerSecond})"));
                await Shot($"living-sky-calm-{Slug(path)}-{(view == "forward" ? "forward" : "above")}");
            }
        }

        await LivingSkyHome(root);
    }

    // ------------------------------------------------------------------ rest (LSKY-3)

    private async Task LivingSkyRest()
    {
        var root = App.Navigator.Current;
        if (!await LivingSkyScene(root, "")) return;
        var stars = ReferenceStars();
        var track = new List<Dictionary<string, Vector2>> { SkySample(stars) };
        for (var s = 1; s <= RestMinutes * 60; s++)
        {
            P.AdvanceCelestial(TimeSpan.FromSeconds(1)); // [direct] one second of surface time per frame
            await Frames(1);
            track.Add(SkySample(stars));
        }

        var (still, slowest) = (0, float.MaxValue);
        for (var i = 0; i + RestWindowSeconds < track.Count; i++)
        {
            var (from, to) = (track[i], track[i + RestWindowSeconds]);
            var largest = from.Where(e => to.ContainsKey(e.Key)).Select(e => e.Value.DistanceTo(to[e.Key]) * To900).DefaultIfEmpty(0).Max();
            if (largest < RestStillPixels) still++;
            slowest = MathF.Min(slowest, largest);
        }

        Check(still == 0, F($"over {RestMinutes} minutes sampled each second ([direct]), no {RestWindowSeconds} s window is still: the least that moved in one is {slowest:0.0} px ({still} still windows)"));
    }

    // ------------------------------------------------------------------ pads (LSKY-4)

    private async Task LivingSkyPads()
    {
        var root = App.Navigator.Current;
        foreach (var path in new[] { "", "Constellations", @"Event Horizon\Debris Field" })
        {
            if (!await LivingSkyScene(root, path)) continue;
            CelestialCrownCheck($"{SceneName(path)}, now");
            P.AdvanceCelestial(TimeSpan.FromMinutes(10)); // [direct]
            await Frames(3);
            await Seconds(0.5); // the names' fades
            CelestialCrownCheck($"{SceneName(path)}, ten minutes on");
            CelestialNamesAndPicks($"{SceneName(path)}, ten minutes on");
        }

        await LivingSkyHome(root);
    }

    // ------------------------------------------------------------------ tidal (LSKY-7)

    private async Task LivingSkyTidal()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        await CelestialStand();
        Check(P.SkyDecorative(target).Factor == 1 && P.SkyDecorative(root).Factor == 0, F($"before: Garden Photos' decorative time runs (factor {P.SkyDecorative(target).Factor:0.00}), the Starter Sky's is frozen ({P.SkyDecorative(root).Factor:0.00}): it is the ground"));
        App.Selection.Select(target); // [direct] the selection a click makes
        await Frames(2);
        var resettles = P.SkyResettles;
        await Key(Godot.Key.G);
        double began = -1, stopped = -1;
        Transform3D? frozenAt = null;
        var moved = 0f;
        var t0 = ClockSeconds;
        while (ClockSeconds - t0 < 8 && (P.Busy || began < 0))
        {
            if (began < 0 && P.SkyApproachTarget == target) began = ClockSeconds;
            if (began >= 0 && stopped < 0 && P.SkyDecorative(target).Factor == 0) stopped = ClockSeconds;
            if (stopped >= 0 && P.Composition?.FolderId == root && P.SkyTransform(target) is { } now)
            {
                frozenAt ??= now;
                var turn = Mathf.RadToDeg(now.Basis.Orthonormalized().GetRotationQuaternion().AngleTo(frozenAt.Value.Basis.Orthonormalized().GetRotationQuaternion()));
                moved = MathF.Max(moved, now.Origin.DistanceTo(frozenAt.Value.Origin) + turn * 0.01f);
            }

            await Frames(1);
        }

        await Until(() => !P.Busy, 6);
        await Frames(3);
        Check(began >= 0 && stopped >= began && stopped - began <= TidalSettleSeconds, F($"approached: Garden Photos' decorative time stopped {stopped - began:0.00} s after the departure began (at most {TidalSettleSeconds} s, before the flight's release)"));
        if (P.SkyResettles > resettles) Log(F($"  a listing re-seated a world during the approach ({P.LastSkyResettle}): its ease, not its decorative time, moved it {moved * 1000:0.000} mm"));
        else Check(frozenAt != null && moved < 1e-4f, F($"from then until touchdown it held still ({moved * 1000:0.000} mm, turns counted 1 mm per 0.1°)"));
        if (!Check(App.Navigator.Current == target, "landed on Garden Photos")) return;
        await CelestialStand();
        // The world above against where its composition puts it (no drift, no spin): within its drift's reach.
        var parentComp = P.NeighbourComposition(root);
        var mine = parentComp?.SkyBodies.FirstOrDefault(k => k.TargetId == target && !k.InBelt && !k.IsParent);
        if (Check(mine != null && P.SkyTransform(root) is not null, "the Starter Sky hangs above, and lists Garden Photos in its crown"))
        {
            var composed = Planets.PlanetWorld.ChildPlacement(parentComp!, mine!, P.Composition!).AffineInverse().Origin.Normalized();
            var drawn = P.SkyTransform(root)!.Value.Origin.Normalized();
            var reach = Mathf.RadToDeg((float)(P.SkyMotionModel.Crown(parentComp!).Of(target).DriftRadians * P.SkyMotionModel.DriftReachFactor));
            var off = Mathf.RadToDeg(composed.AngleTo(drawn));
            Check(off <= reach + 0.01f, F($"after landing the world above is {off:0.00}° from its composed direction (its drift reaches {reach:0.00}°)"));
        }

        var view = SkySample(ReferenceStars());
        var aboveAt = P.SkyTransform(root)!.Value;
        P.AdvanceCelestial(TimeSpan.FromMinutes(10)); // [direct] ten minutes standing below it
        await Frames(3);
        var after = SkySample(ReferenceStars());
        var abovePx = view.TryGetValue("above", out var a0) && after.TryGetValue("above", out var a1) ? a0.DistanceTo(a1) * To900 : 0;
        var aboveMoved = P.SkyTransform(root)!.Value.Origin.DistanceTo(aboveAt.Origin);
        Check(aboveMoved < 1e-5f && abovePx < 0.01f && P.GroundTransform == Transform3D.Identity, F($"standing ten minutes below it ([direct]) the world above moved {aboveMoved * 1000:0.000} mm, {abovePx:0.000} px on screen; the ground is the identity"));
        await Shot("living-sky-tidal-world-above");
        await Fly(Godot.Key.Backspace, root, "the Starter Sky");
        await Until(() => P.CameraSettled, 8);
    }

    // ------------------------------------------------------------------ landing (LSKY-9, LSKY-10)

    private async Task LivingSkyLanding()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        await CelestialStand();
        P.AdvanceCelestial(TimeSpan.FromMinutes(7)); // [direct] the sky well away from its start
        await Frames(3);
        App.Selection.Select(target); // [direct]
        await Frames(2);
        foreach (var (key, to, name) in new[] { (Godot.Key.G, target, "Garden Photos"), (Godot.Key.Backspace, root, "the Starter Sky") })
        {
            var (landings, transfers, from) = (P.LandingResettles, P.Transfers, App.Navigator.Current);
            var stars = ReferenceStars();
            // Each star's angle from the world being left, seen from the camera: the camera's own turning does not enter it,
            // and a landing re-expresses the camera, the worlds and the sky by one rotation, so it must not step then.
            Vector3? Left() => P.Composition?.FolderId == from ? P.GroundTransform.Origin : P.SkyTransform(from)?.Origin;
            List<float> Angles() => Left() is { } w ? stars.Select(st => Mathf.RadToDeg(Planets.PlanetWorld.Gd(P.Sky.ToPlanet(st)).AngleTo(w - P.Camera.GlobalPosition))).ToList() : [];
            await Key(key);
            var steps = new List<(string Phase, float Step)>();
            var last = Angles();
            // The re-expression itself: O after the landing must be the target's inverse rotation times O before it (and at most
            // a frame or two of the day's turn).
            System.Numerics.Quaternion? oBefore = null;
            Transform3D? toTarget = null;
            var reexpressed = float.NaN;
            double? drawnAtLanding = null; // the shader's sky_turn against O in the first landed frame, degrees
            var t0 = ClockSeconds;
            while (ClockSeconds - t0 < 10 && (P.Busy || P.Transfers == transfers))
            {
                var phase = P.PhaseName;
                if (P.Composition?.FolderId == from && P.SkyTransform(to) is { } tt) (oBefore, toTarget) = (P.Sky.Orientation, tt);
                await Frames(1);
                if (float.IsNaN(reexpressed) && P.Composition?.FolderId == to && oBefore is { } ob && toTarget is { } t)
                {
                    var q = t.AffineInverse().Basis.Orthonormalized().GetRotationQuaternion();
                    var predicted = System.Numerics.Quaternion.Normalize(new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W) * ob);
                    var dot = MathF.Min(1, MathF.Abs(System.Numerics.Quaternion.Dot(predicted, P.Sky.Orientation)));
                    reexpressed = Mathf.RadToDeg(2 * MathF.Acos(dot)) * 900f / P.Camera.Fov;
                    drawnAtLanding = P.DrawnSkyTurnErrorDegrees() ?? double.NaN;
                }

                var now = Angles();
                // Degrees, reported as pixels at the view's centre (13.07 px per degree at 900 px tall).
                var step = now.Count == last.Count && now.Count > 0 ? Enumerable.Range(0, now.Count).Max(i => Mathf.Abs(now[i] - last[i])) * 900f / P.Camera.Fov : 0;
                steps.Add((phase == "Flying" && P.PhaseName != "Flying" ? "landing" : phase, step));
                last = now;
            }

            await Frames(3);
            var landingFrame = steps.FindIndex(s => s.Phase == "landing");
            var before = landingFrame > 0 ? steps.Skip(Math.Max(0, landingFrame - 5)).Take(Math.Min(5, landingFrame)).Max(s => s.Step) : float.NaN;
            var atLanding = landingFrame >= 0 ? steps[landingFrame].Step : float.NaN;
            Check(App.Navigator.Current == to, $"{key}: flew to {name}");
            var turnPx = (float)(P.SkyMotionModel.DayRadiansPerSecond * 2 / 60 * App.CelestialInstrumentRate) * (180 / MathF.PI) * 900f / P.Camera.Fov; // two frames of the day's turn, px
            Check(!float.IsNaN(reexpressed) && reexpressed <= turnPx + LandingBackdropExtraPixels,
                F($"  the backdrop does not jump at touchdown: the sky's orientation after it is the target's inverse rotation times the one before, within {reexpressed:0.000} px at the view's centre (two frames' turn {turnPx:0.000} px)"));
            // What the shader draws in that same frame (review: the model was right while the drawn backdrop was a frame stale).
            var drawnPx = (drawnAtLanding ?? double.NaN) * 900 / P.Camera.Fov;
            Check(drawnAtLanding is { } dl && !double.IsNaN(dl) && drawnPx <= turnPx + LandingBackdropExtraPixels,
                F($"  the backdrop as drawn in the landing frame (the sky material's sky_turn) is the re-expressed orientation, within {drawnPx:0.000} px at the view's centre"));
            Log(F($"  the stars' angles from the world left step {atLanding:0.00} px in the landing frame, up to {before:0.00} px in the five flight frames before it (the camera's own travel moves these)"));
            Check(P.LandingResettles == landings && P.LastLandingUpError < 2f && P.LargestRouteEndGapMetres is >= 0 and < CelestialRouteEndMetres,
                F($"  the landing is exact: the world left hangs where it was drawn ({P.LandingResettles - landings} eases), feet first ({P.LastLandingUpError:0.00}°), the route's end {P.LargestRouteEndGapMetres * 100:0.0} cm from the touchdown point"));
            await Until(() => P.CameraSettled, 8);
            await Seconds(1.0);
        }

        // Five minutes of surface time turn the sky by exactly five minutes of the day, about the pole.
        var (turned, pole) = (P.Sky.TurnedRadians, P.Sky.Pole);
        P.AdvanceCelestial(TimeSpan.FromMinutes(5)); // [direct]
        await Frames(1);
        var frames = P.CelestialTime.Rate * 2.0 / 60 * App.CelestialInstrumentRate; // the frames' own time, seconds at most
        var asked = 5 * 60 * P.SkyMotionModel.DayRadiansPerSecond;
        var got = P.Sky.TurnedRadians - turned;
        Check(Math.Abs(got - asked) <= frames * P.SkyMotionModel.DayRadiansPerSecond + 1e-9 && NVector3.Distance(pole, P.Sky.Pole) < 1e-5f,
            F($"[direct] five minutes turn the sky {got * 180 / Math.PI:0.0000}° about an unchanged pole ({asked * 180 / Math.PI:0.0000}° asked, five minutes at {P.SkyDayDegreesPerMinute}°/min)"));
    }

    // ------------------------------------------------------------------ off (LSKY-19)

    private async Task LivingSkyOff()
    {
        var root = App.Navigator.Current;
        await CelestialStand();
        var overridden = Arg("test-celestial") != null;
        void Stop(bool stop)
        {
            if (overridden)
            {
                // [direct] the window in the background, as planets-celestial's focus checks send it: the same eased shared rate.
                App.HonourFocusLoss = true;
                GetTree().Root.PropagateNotification((int)(stop ? NotificationApplicationFocusOut : NotificationApplicationFocusIn));
                if (!stop) App.HonourFocusLoss = false;
            }
            else App.SetPreferences(App.Preferences with { CelestialMotion = stop ? CelestialMotionSetting.Off : CelestialMotionSetting.Subtle }); // [direct] what the Settings row does
        }

        var how = overridden ? "held in the background (--test-celestial overrides the setting; the same eased rate as Off)" : "Off";
        var stars = ReferenceStars();
        var last = SkySample(stars);
        await Frames(1);
        var full = Speeds(last, SkySample(stars), 1).Values.DefaultIfEmpty(0).Max(); // one frame's step at full rate, px
        Stop(true);
        var (grew, steps, stoppedAt) = (0, new List<float>(), -1.0);
        var t0 = ClockSeconds;
        last = SkySample(stars);
        while (ClockSeconds - t0 < CelestialEaseWaitSeconds + 0.5)
        {
            await Frames(1);
            var now = SkySample(stars);
            var step = now.Where(e => last.ContainsKey(e.Key)).Select(e => e.Value.DistanceTo(last[e.Key]) * To900).DefaultIfEmpty(0).Max();
            if (steps.Count > 0 && step > steps[^1] + 1e-3f) grew++;
            if (stoppedAt < 0 && step < StillStepPixels && P.CelestialTime.Rate == 0) stoppedAt = ClockSeconds - t0;
            steps.Add(step);
            last = now;
        }

        var turned = P.SkyTurnDegrees;
        await Seconds(1.0);
        Check(stoppedAt > 0 && grew == 0 && steps[^1] < StillStepPixels && P.SkyTurnDegrees == turned,
            F($"{how}: everything, the stars included, slows from {full:0.000} px a frame to a stop in {stoppedAt:0.00} s; no frame's step grew ({grew}); a second later the stars have not turned"));
        // Navigation works while stopped: out and back.
        var target = Child(root, "Garden Photos");
        App.Selection.Select(target); // [direct]
        await Frames(2);
        await Fly(Godot.Key.G, target, "Garden Photos");
        await Seconds(1);
        await Fly(Godot.Key.Backspace, root, "the Starter Sky");
        await Until(() => P.CameraSettled, 8);
        Check(P.SkyTurnDegrees == turned, F($"{how}: after a flight out and back the stars still have not turned"));
        Stop(false);
        await Until(() => P.CelestialTime.Rate == 1, 4);
        await Frames(2);
        Check(P.CelestialTime.Rate == 1 && P.SkyTurnDegrees > turned, F($"and it takes up again: the stars turn on ({P.SkyTurnDegrees - turned:0.000}°)"));
    }

    // ------------------------------------------------------------------ clip (recordings for the ladders)

    private async Task LivingSkyClip()
    {
        var root = App.Navigator.Current;
        var name = Arg("clip") ?? "horizon";
        var path = Arg("clip-world") ?? "";
        if (await LivingSkyFilm(name)) return; // slice I's six recordings (PlanetsProbe.LivingSkyIntegration.cs)
        if (!Check(name is "horizon" or "above" or "crown" or "overview", $"--clip={name} is horizon, above, crown or overview (or one of the six recordings: {string.Join(", ", LivingSkyFilms)})")) return;
        if (!await LivingSkyScene(root, path)) return;
        var m = P.CelestialTuning.Surface.Motion;
        Log(F($"clip {name} on {SceneName(path)}: day {m.DayDegreesPerMinute}°/min, drift {m.DriftAzimuth.Value}° over {m.FastestDrift.TotalMinutes:0.#}–{m.SlowestDrift.TotalMinutes:0.#} min, spin {m.FastestSpin.TotalMinutes:0.#}–{m.SlowestSpin.TotalMinutes:0.#} min, belt {m.BeltDegreesPerMinute}°/min, overview spin {P.CelestialTuning.FastestSpin.TotalMinutes:0.#}–{P.CelestialTuning.SlowestSpin.TotalMinutes:0.#} min; instrument rate {App.CelestialInstrumentRate} (1: normal speed)"));
        if (name == "above")
        {
            var parent = Tree[App.Navigator.Current].ParentId;
            var towards = parent >= 0 && P.SkyTransform(parent) is { } above ? above.Origin : Planets.PlanetWorld.Gd(P.Sky.Pole) * 100f;
            P.AimCameraAlong(FlatTowards(towards));
            await Until(() => P.CameraSettled, 4);
            await DragCamera(new Vector2(0, -200)); // look up towards it
        }
        else if (name == "crown")
        {
            // Towards the middle of the two or three crown worlds nearest the forward view, a little up.
            var ids = P.ChildWorldIds.Where(id => P.SkyTransform(id) is not null).OrderBy(id => Mathf.Abs(P.CameraTurnTo(Planets.PlanetWorld.Nv(P.SkyTransform(id)!.Value.Origin.Normalized())))).Take(3).ToList();
            if (ids.Count > 0)
            {
                var mid = ids.Aggregate(Vector3.Zero, (s, id) => s + P.SkyTransform(id)!.Value.Origin) / ids.Count;
                P.AimCameraAlong(FlatTowards(mid));
                await Until(() => P.CameraSettled, 4);
                await DragCamera(new Vector2(0, -120));
            }
        }
        else if (name == "overview")
        {
            await Key(Godot.Key.T);
            await Until(() => P.UniverseOpen && !P.Busy, 6);
            await Seconds(3);
            // A listed world with a pattern and a ring of its own near home: Constellations (36 child worlds).
            var pick = Child(App.Navigator.Current, "Constellations");
            if (pick >= 0) P.SelectInUniverse(pick); // [direct] one world selected
            await Seconds(1.5);
            await Wheel(up: true, notches: 4); // and zoomed towards it
            await Seconds(2);
        }

        await Seconds(ClipSettleSeconds);
        var stars = ReferenceStars();
        var a = name == "overview" ? P.UniverseOnScreen().ToDictionary(w => $"globe {w.Id}", w => w.At) : SkySample(stars);
        var t0 = ClockSeconds;
        await Seconds(ClipSeconds - ClipSettleSeconds);
        var b = name == "overview" ? P.UniverseOnScreen().ToDictionary(w => $"globe {w.Id}", w => w.At) : SkySample(stars);
        var span = (float)(ClockSeconds - t0);
        var means = a.Where(e => b.ContainsKey(e.Key)).GroupBy(e => e.Key.Split(' ')[0]).Select(g => F($"{g.Key} {g.Average(e => e.Value.DistanceTo(b[e.Key])) * To900 / span:0.00} ({g.Count()})"));
        // Where the reference stars are predicted to go (the sky's orientation through the camera), to compare with the
        // backdrop's own features in the clip's frames: this pins the shader's sense of the turn against SkyFrame's.
        foreach (var (key, from) in a.Where(e => e.Key.StartsWith("star", StringComparison.Ordinal)))
        {
            if (b.TryGetValue(key, out var to)) Log(F($"  {key}: ({from.X:0},{from.Y:0}) → ({to.X:0},{to.Y:0}) in viewport units over {span:0.0} s"));
        }

        Log(F($"clip {name}: over {span:0.0} s the fastest of each, px/s: {Describe(Speeds(a, b, span))}; the mean of each: {string.Join(", ", means)}"));
        await Shot($"living-sky-clip-{name}");
        if (name == "overview")
        {
            await Key(Godot.Key.Escape);
            await Until(() => !P.UniverseOpen, 6);
        }
    }
}
