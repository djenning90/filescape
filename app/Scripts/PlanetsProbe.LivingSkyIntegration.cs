using FileScape.Core.Planets;
using NVector3 = System.Numerics.Vector3;
using Godot;

namespace FileScape.App;

/// <summary>
/// Slice I's parts of <c>planets-living-sky</c> (AD-107, the integration of the living surface sky): the mode transition and
/// the six normal-speed recordings of the brief's section 6.
/// <list type="bullet">
/// <item><c>transition</c> (LSKY-6, LSKY-10's sense): on Constellations (a world with a world above, a crown, a belt and a
/// far layer), the last surface frame before the overview and the first one after a ten-minute stay there ([direct], the
/// overview's time only) are compared frame by frame: the surface's time, the sky's orientation O, every composed body's
/// transform and the belt's moons are the same, so nothing on the surface moved (0.0 px); the overview's own time went on
/// by the stay plus the time it was open, never faster. A second round trip with the clock held compares every far body's
/// direction once the camera is back where it was (the far halos are anchored as seen from the camera, and the first
/// surface frame still has the camera at the end of its glide back). Then five surface minutes ([direct])
/// turn the backdrop and the far bodies beyond your world the same way about the pole (the halo wheels with the stars).</item>
/// <item><c>clip</c> with <c>--clip=sky-backdrop|spinning-neighbours|populated-sky|far-hover-select|overview-round-trip|flight-landing</c>:
/// the six recordings (design 6.4), one scripted scene each, for <c>--write-movie X.avi --fixed-fps 30</c> at normal speed
/// (never with a rate flag). populated-sky needs <c>--root=&lt;Vast Reach&gt;</c>; the others the sample.</item>
/// </list>
/// What a change must preserve: <c>transition</c> starts and ends on the Starter Sky's surface (as every part); the tracker
/// <see cref="TrackTransitionFrame"/> costs nothing while no transition is traced; the films never use [direct] time skips,
/// so what they show is the game at normal speed.
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts this file runs as part of <c>all</c>.</summary>
    private static readonly string[] LivingSkyIntegrationParts = ["transition"];

    /// <summary>The recordings this file scripts (design 6.4), by their <c>--clip</c> name.</summary>
    private static readonly string[] LivingSkyFilms = ["sky-backdrop", "spinning-neighbours", "populated-sky", "far-hover-select", "overview-round-trip", "flight-landing"];

    /// <summary>A stay in the overview that the surface must not see, minutes ([direct], the overview's time only).</summary>
    private const double TransitionStayMinutes = 10;

    /// <summary>"0.0 px" within this, pixels at the view's centre (float rounding of equal transforms read in two frames).</summary>
    private const float TransitionSamePixels = 0.05f;

    /// <summary>The overview's time over the stay is the stay plus the time it was open within this, seconds (frame steps, the ease).</summary>
    private const double TransitionOverviewToleranceSeconds = 0.25;

    /// <summary>Far bodies compared through the transition (the design's "10 far instances").</summary>
    private const int TransitionFarBodies = 10;

    /// <summary>Surface minutes that turn the sky for the sense check ([direct]).</summary>
    private const double SenseMinutes = 5;

    /// <summary>A far body beyond your world turns about the pole by the backdrop's angle within this share (the far layer's own slow orbits add to it).</summary>
    private const double SenseShare = 0.35;

    /// <summary>One surface frame as the transition compares it.</summary>
    private sealed record TransitionSample(double Clock, bool Open, double Surface, double Overview, System.Numerics.Quaternion Orientation, Transform3D Camera,
        Dictionary<int, Transform3D> Composed, Dictionary<int, Vector3> Belt, Dictionary<int, NVector3> Far);

    /// <summary>The transition being traced: the far ids followed, the last surface frame before the overview, the first after it.</summary>
    private sealed class TransitionTrace(int[] farIds)
    {
        public int[] FarIds { get; } = farIds;
        public TransitionSample? Before { get; set; }
        public TransitionSample? After { get; set; }
        public bool Opened { get; set; }
    }

    private TransitionTrace? _transition;

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise.</summary>
    private async Task<bool> LivingSkyIntegrationPart(string part)
    {
        if (part != "transition") return false;
        await LivingSkyTransition();
        return true;
    }

    /// <summary>Called every frame (from <see cref="TrackLivingSkyFrame"/>): the transition's last surface frame before the overview and its first after.</summary>
    private void TrackTransitionFrame()
    {
        if (_transition is not { } tr || !P.Active) return;
        var open = P.UniverseOpen;
        if (!tr.Opened)
        {
            if (open) tr.Opened = true;
            else tr.Before = TransitionNow(tr.FarIds);
            return;
        }

        if (!open && tr.After == null) tr.After = TransitionNow(tr.FarIds);
    }

    private TransitionSample TransitionNow(int[] farIds)
    {
        var composed = new Dictionary<int, Transform3D>();
        var here = App.Navigator.Current;
        var parent = Tree.Contains(here) ? Tree[here].ParentId : -1;
        foreach (var id in P.ChildWorldIds.Append(parent))
        {
            if (id >= 0 && P.SkyTransform(id) is { } t) composed[id] = t;
        }

        var belt = new Dictionary<int, Vector3>();
        foreach (var m in P.Composition?.SkyBodies.Where(k => k.InBelt && k.TargetId >= 0) ?? [])
        {
            if (P.BeltMoonDrawn(here, m.TargetId) is { } at) belt[m.TargetId] = at;
        }

        var cam = P.Camera.GlobalTransform;
        var far = new Dictionary<int, NVector3>();
        foreach (var id in farIds)
        {
            if (P.FarCentre(id, out var at)) far[id] = Planets.PlanetWorld.Nv((at - cam.Origin).Normalized());
        }

        return new TransitionSample(ClockSeconds, P.UniverseOpen, P.SurfaceNow, P.CelestialNow, P.Sky.Orientation, cam, composed, belt, far);
    }

    /// <summary>
    /// The angle between two unit directions, radians, in double by atan2(|a×b|, a·b): acos of a float dot product near 1 has an
    /// error floor of about 3.5e-4 rad (0.26 px at the view's centre), which first read here as far bodies moving.
    /// </summary>
    private static double AngleBetween(NVector3 a, NVector3 b)
    {
        double ax = a.X, ay = a.Y, az = a.Z, bx = b.X, by = b.Y, bz = b.Z;
        double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
        return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz);
    }

    /// <summary>The rotation angle between two orientations, radians (in double, as <see cref="AngleBetween"/>).</summary>
    private static double AngleBetween(System.Numerics.Quaternion p, System.Numerics.Quaternion q)
    {
        var d = System.Numerics.Quaternion.Conjugate(p) * q;
        double x = d.X, y = d.Y, z = d.Z, w = Math.Abs((double)d.W);
        return 2 * Math.Atan2(Math.Sqrt(x * x + y * y + z * z), w);
    }

    /// <summary>Pixels per radian at the view's centre, for a 900 px tall window.</summary>
    private float CentrePixelsPerRadian => 900f / (2f * MathF.Tan(Mathf.DegToRad(P.Camera.Fov) / 2f));

    /// <summary>LSKY-6 and LSKY-10's sense: see the class summary.</summary>
    private async Task LivingSkyTransition()
    {
        var root = App.Navigator.Current;
        if (!await LivingSkyScene(root, "Constellations")) return;
        await FrameCrown(); // the crown and its family halos in view
        await Until(() => P.FarReady, FarReadySeconds * 2);
        await Seconds(0.5);
        var farIds = P.FarDrawnSample().Select(d => d.Id).Distinct().Take(TransitionFarBodies).ToArray();
        if (!Check(farIds.Length > 0, F($"transition: Constellations has far bodies drawn in view ({farIds.Length})"))) { await LivingSkyHome(root); return; }
        _transition = new TransitionTrace(farIds);
        await Seconds(0.5);
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 8);
        await Seconds(2);
        var openedAt = ClockSeconds;
        P.AdvanceCelestial(TimeSpan.FromMinutes(TransitionStayMinutes), surface: false); // [direct] a long stay in the overview
        await Seconds(1);
        await Key(Godot.Key.Escape);
        await Until(() => _transition.After != null, 12);
        var (before, after) = (_transition.Before, _transition.After);
        _transition = null;
        if (!Check(before != null && after != null, "transition: the last surface frame before the overview and the first after it were seen")) { await LivingSkyHome(root); return; }
        var ppr = CentrePixelsPerRadian;
        var eye = after!.Camera.Origin;
        Check(after.Surface == before!.Surface, F($"transition: the first surface frame after a {TransitionStayMinutes:0}-minute stay is at the surface time it was left at ({after.Surface:0.000000} s against {before.Surface:0.000000} s)"));
        var turned = AngleBetween(before.Orientation, after.Orientation) * ppr;
        Check(turned <= TransitionSamePixels, F($"transition: the sky's orientation (backdrop and the far beyond halo) is where it was: {turned:0.000} px at the view's centre (exactly equal: {before.Orientation == after.Orientation})"));
        float Seen(Vector3 a, Vector3 b) => a.DistanceTo(b) / MathF.Max(0.01f, eye.DistanceTo(b)) * ppr;
        var composedPx = before.Composed.Where(e => after.Composed.ContainsKey(e.Key)).Select(e => Seen(e.Value.Origin, after.Composed[e.Key].Origin)).DefaultIfEmpty(float.NaN).Max();
        var basisSame = before.Composed.Where(e => after.Composed.ContainsKey(e.Key)).All(e => e.Value.Basis == after.Composed[e.Key].Basis);
        Check(after.Composed.Count == before.Composed.Count && composedPx <= TransitionSamePixels && basisSame,
            F($"transition: all {before.Composed.Count} composed bodies (crown and the world above) are where they were, spin included: centres {composedPx:0.000} px at most, every basis equal {basisSame}"));
        var beltPx = before.Belt.Where(e => after.Belt.ContainsKey(e.Key)).Select(e => Seen(e.Value, after.Belt[e.Key])).DefaultIfEmpty(0f).Max();
        Check(beltPx <= TransitionSamePixels, F($"transition: the belt's {before.Belt.Count} moons are where they were ({beltPx:0.000} px at most)"));
        // The far bodies hang in halos round the crown worlds and the world above as seen from the camera, and the first surface
        // frame after the overview still has the camera at the end of its glide back: their directions are compared on a
        // second round trip below, with the camera back where it was.
        var cameraMoved = before.Camera.Origin.DistanceTo(after.Camera.Origin);
        Log(F($"  transition: in that first frame the camera is {cameraMoved:0.0} m from where it was (the glide back ends on the surface); the overview was open {after.Clock - before.Clock:0.00} s by the clock"));
        var overviewOn = after.Overview - before.Overview;
        var open = after.Clock - before.Clock;
        Check(Math.Abs(overviewOn - TransitionStayMinutes * 60 - open) <= TransitionOverviewToleranceSeconds,
            F($"transition: the overview's time went on by the stay and the time it was open ({overviewOn:0.00} s against {TransitionStayMinutes * 60:0} + {open:0.00} s): no fast-forward, no time lost"));
        Log(F($"  transition: the stay was skipped {ClockSeconds - openedAt:0.0} s before now"));
        await Until(() => !P.Busy && P.CameraSettled, 8);
        await Shot("living-sky-transition-back");
        await TransitionFarHeld();
        await LivingSkySense();
        await LivingSkyHome(root);
    }

    /// <summary>
    /// LSKY-6's far part: with the clock held ([direct], as in the background: the eased rate 0, both views), an overview round trip
    /// with a ten-minute stay leaves every far body the layer drew in the same direction from the camera, which is back where
    /// it was: opening and closing the overview merges what was discovered meanwhile but never moves a body (append-only).
    /// </summary>
    private async Task TransitionFarHeld()
    {
        P.CelestialHeldForProbe = true; // [direct] the background's hold, without taking the window's focus
        await Until(() => P.CelestialTime.Rate <= 0, 4);
        await Until(() => P.FarReady, FarReadySeconds);
        await Seconds(0.3);
        // Directions from the camera's place (they do not depend on where it looks): every far body the layer draws now.
        var ids = P.FarDrawnSample().Select(d => d.Id).Distinct().ToArray();
        Dictionary<int, NVector3> Directions()
        {
            var eye = P.Camera.GlobalPosition;
            var d = new Dictionary<int, NVector3>();
            foreach (var id in ids)
            {
                if (P.FarCentre(id, out var at)) d[id] = Planets.PlanetWorld.Nv((at - eye).Normalized());
            }

            return d;
        }

        var ppr = CentrePixelsPerRadian;
        float Moved(Dictionary<int, NVector3> a, Dictionary<int, NVector3> b) =>
            a.Keys.Where(b.ContainsKey).Select(id => (float)(AngleBetween(a[id], b[id]) * ppr)).DefaultIfEmpty(float.NaN).Max();
        // First a merge alone, standing (as play discovery makes every 15 s at most): existing bodies must not move either.
        var before = Directions();
        var jobsBefore = P.FarJobs;
        P.FarRelayoutNowForProbe(); // [direct] an append-only merge now
        await Until(() => P.FarJobs > jobsBefore && P.FarReady, FarReadySeconds);
        await Frames(2);
        var merged = Moved(before, Directions());
        Check(merged <= TransitionSamePixels, F($"transition: with the clock held, a merge while standing leaves the {before.Count} far bodies the layer drew in the same direction ({merged:0.000} px at most)"));
        var cam0 = P.Camera.GlobalPosition;
        var at0 = Directions();
        var jobs0 = P.FarJobs;
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 8);
        P.AdvanceCelestial(TimeSpan.FromMinutes(TransitionStayMinutes), surface: false); // [direct] a long stay in the overview
        await Seconds(1.5);
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen && !P.Busy && P.CameraSettled, 12);
        await Until(() => P.FarReady, FarReadySeconds);
        await Seconds(0.3);
        var cam1 = P.Camera.GlobalPosition;
        var at1 = Directions();
        P.CelestialHeldForProbe = false;
        var common = at0.Keys.Where(at1.ContainsKey).ToList();
        var px = Moved(at0, at1);
        var here = App.Navigator.Current;
        Log(F($"  transition (held): {P.FarJobs - jobs0} far jobs ran meanwhile; per body: {string.Join(", ", common.Select(id => F($"#{id}{(IsUnder(Tree, id, here) ? "" : " beyond")} {AngleBetween(at0[id], at1[id]) * ppr:0.000}")))}"));
        Check(cam0.DistanceTo(cam1) < 1e-3f && common.Count == at0.Count && common.Count >= 3 && px <= TransitionSamePixels,
            F($"transition: with the clock held, after an overview round trip with a ten-minute stay the camera stands where it stood ({cam0.DistanceTo(cam1) * 1000:0.00} mm) and all {common.Count} of {at0.Count} far bodies the layer drew are in the same direction ({px:0.000} px at most at the view's centre)"));
        await Until(() => P.CelestialTime.Rate >= 0.999, 4);
    }

    /// <summary>LSKY-10: the backdrop and the far bodies beyond your world turn the same way, by about the same angle, about the pole.</summary>
    private async Task LivingSkySense()
    {
        var here = App.Navigator.Current;
        var beyond = P.FarDrawnSample().Where(d => !IsUnder(Tree, d.Id, here)).Select(d => d.Id).Distinct().Take(5).ToArray();
        if (!Check(beyond.Length > 0, F($"sense: far bodies beyond {Tree.DisplayName(here)} are drawn in view ({beyond.Length})"))) return;
        var pole = NVector3.Normalize(P.Sky.Pole);
        var star = NVector3.Normalize(System.Numerics.Vector3.Cross(pole, System.Numerics.Vector3.UnitX) + 0.3f * pole);
        var starSky = NVector3.Transform(star, System.Numerics.Quaternion.Conjugate(P.Sky.Orientation));
        Dictionary<int, NVector3> Dirs()
        {
            var cam = P.Camera.GlobalPosition;
            var d = new Dictionary<int, NVector3>();
            foreach (var id in beyond)
            {
                if (P.FarCentre(id, out var at)) d[id] = Planets.PlanetWorld.Nv((at - cam).Normalized());
            }

            return d;
        }

        double Azimuth(NVector3 v)
        {
            var x = NVector3.Normalize(NVector3.Cross(pole, NVector3.Cross(System.Numerics.Vector3.UnitY, pole)).LengthSquared() > 1e-6f ? NVector3.Cross(System.Numerics.Vector3.UnitY, pole) : System.Numerics.Vector3.UnitX);
            var y = NVector3.Cross(pole, x);
            return Math.Atan2(NVector3.Dot(v, y), NVector3.Dot(v, x));
        }

        static double Wrap(double a) => Math.IEEERemainder(a, 2 * Math.PI);
        var a0 = Dirs();
        var s0 = Azimuth(star);
        P.AdvanceCelestial(TimeSpan.FromMinutes(SenseMinutes)); // [direct] five surface minutes
        await Frames(3);
        var a1 = Dirs();
        var s1 = Azimuth(P.Sky.ToPlanet(starSky));
        var starTurn = Wrap(s1 - s0);
        var turns = a0.Keys.Where(a1.ContainsKey).Select(id => Wrap(Azimuth(a1[id]) - Azimuth(a0[id]))).ToList();
        var expected = P.CelestialTuning.Surface.Motion.DayDegreesPerMinute * SenseMinutes * Math.PI / 180;
        Check(Math.Abs(Math.Abs(starTurn) - expected) < 1e-3, F($"sense: the backdrop turned {starTurn * 180 / Math.PI:+0.00;-0.00}° about the pole in {SenseMinutes:0} surface minutes ({expected * 180 / Math.PI:0.00}° asked)"));
        Check(turns.Count > 0 && turns.All(t => Math.Sign(t) == Math.Sign(starTurn) && Math.Abs(t - starTurn) <= SenseShare * Math.Abs(starTurn)),
            F($"sense: {turns.Count} far bodies beyond your world turned the same way, {string.Join(", ", turns.Select(t => F($"{t * 180 / Math.PI:+0.0;-0.0}°")))} (within {SenseShare:P0} of the backdrop's)"));
    }

    // ------------------------------------------------------------------ the six recordings (design 6.4)

    /// <summary>Plays the recording <paramref name="name"/> if it is one of this file's and returns true; false otherwise.</summary>
    private async Task<bool> LivingSkyFilm(string name)
    {
        if (!LivingSkyFilms.Contains(name)) return false;
        var root = App.Navigator.Current;
        var m = P.CelestialTuning.Surface.Motion;
        Log(F($"film {name}: day {m.DayDegreesPerMinute}°/min, drift {m.DriftAzimuth.Value}° over {m.FastestDrift.TotalMinutes:0.#}–{m.SlowestDrift.TotalMinutes:0.#} min, spin {m.FastestSpin.TotalMinutes:0.#}–{m.SlowestSpin.TotalMinutes:0.#} min, belt {m.BeltDegreesPerMinute}°/min; instrument rate {App.CelestialInstrumentRate} (1: normal speed)"));
        switch (name)
        {
            case "sky-backdrop": await FilmSkyBackdrop(root); break;
            case "spinning-neighbours": await FilmSpinningNeighbours(root); break;
            case "populated-sky": await FilmPopulatedSky(); break;
            case "far-hover-select": await FilmFarHoverSelect(root); break;
            case "overview-round-trip": await FilmOverviewRoundTrip(root); break;
            case "flight-landing": await FilmFlightLanding(root); break;
        }

        Log($"film {name}: done");
        return true;
    }

    /// <summary>A slow look round (a right-drag spread over <paramref name="seconds"/> of frames at 30 frames a second).</summary>
    private Task SlowLook(Vector2 pixels, double seconds) => DragCamera(pixels, steps: Math.Max(8, (int)(seconds * 30)));

    /// <summary>Starter Sky: 12 s at the forward horizon from the arrival, a slow turn towards the pole, 9 s there.</summary>
    private async Task FilmSkyBackdrop(int root)
    {
        if (!await LivingSkyScene(root, "")) return;
        await Seconds(12);
        await SlowLook(new Vector2(HalfTurnPixels, LookUpPixels), 4);
        await Seconds(9);
    }

    /// <summary>Constellations' crown, then Lantern Workshop's (a repository), each framed a little up for 11 s.</summary>
    private async Task FilmSpinningNeighbours(int root)
    {
        foreach (var path in new[] { "Constellations", "Lantern Workshop" })
        {
            if (!await LivingSkyScene(root, path)) continue;
            _ = await FrameCrown();
            await Seconds(11);
        }
    }

    /// <summary>Faces the middle of the two or three crown worlds nearest the forward view, a little up (as the clip part's crown view).</summary>
    private async Task<NVector3?> FrameCrown()
    {
        var ids = P.ChildWorldIds.Where(id => P.SkyTransform(id) is not null).OrderBy(id => Mathf.Abs(P.CameraTurnTo(Planets.PlanetWorld.Nv(P.SkyTransform(id)!.Value.Origin.Normalized())))).Take(3).ToList();
        if (ids.Count == 0) return null;
        var mid = ids.Aggregate(Vector3.Zero, (s, id) => s + P.SkyTransform(id)!.Value.Origin) / ids.Count;
        var along = FlatTowards(mid);
        await FaceAndLookUp(along);
        return along;
    }

    /// <summary>Faces along <paramref name="along"/> ([direct], the view a player turns to) and looks a little up by a real drag.</summary>
    private async Task FaceAndLookUp(NVector3 along)
    {
        P.AimCameraAlong(along);
        await Until(() => P.CameraSettled, 4);
        await DragCamera(new Vector2(0, -120));
    }

    /// <summary>The Vast root once listed: the far layer at its fullest, a slow pan across the families and round towards the beyond.</summary>
    private async Task FilmPopulatedSky()
    {
        var last = Tree.Count;
        var still = ClockSeconds;
        var start = ClockSeconds;
        while (ClockSeconds - start < 120 && ClockSeconds - still < 4)
        {
            await Seconds(1);
            if (Tree.Count != last) (last, still) = (Tree.Count, ClockSeconds);
        }

        Log(F($"film populated-sky: tree {Tree.Count} entries"));
        P.FarRelayoutNowForProbe(); // [direct] take in what was listed now (the game does so within 15 s)
        await Until(() => P.FarReady && P.FarCounts.Laid > 0, FarReadySeconds * 2);
        await Seconds(1);
        Log(F($"film populated-sky: {P.FarAccepted} far bodies drawn one by one, {P.FarCounts.Laid} laid out, {P.FarCounts.Folded} folded"));
        await DragCamera(new Vector2(0, LookUpPixels / 2));
        await Seconds(8);
        await SlowLook(new Vector2(HalfTurnPixels / 2, 0), 8);
        await Seconds(6);
        await SlowLook(new Vector2(HalfTurnPixels / 2, LookUpPixels / 2), 6);
        await Seconds(6);
    }

    /// <summary>Starter Sky, towards a family halo: the pointer glides onto a far world (hover ring and name), a click (card), then ] three times.</summary>
    private async Task FilmFarHoverSelect(int root)
    {
        if (!await LivingSkyScene(root, "")) return;
        await FrameCrown();
        await Until(() => P.FarReady, FarReadySeconds);
        await Seconds(3);
        var target = SkyPickClickable().Where(f => f.Kind == SkyCandidateKind.Far).OrderByDescending(f => f.Pixels).FirstOrDefault();
        if (target.Id <= 0) { Log("film far-hover-select: no far world clickable in this view"); return; }
        var size = App.GetViewport().GetVisibleRect().Size;
        var from = new Vector2(size.X * 0.5f, size.Y * 0.75f);
        for (var i = 0; i <= 45; i++)
        {
            // Follows the body while gliding to it: the sky moves under the pointer.
            var now = P.FarWorldsNow().FirstOrDefault(f => f.Id == target.Id);
            var to = now.Id == target.Id ? now.Centre : target.Centre;
            var at = ToWindow(from.Lerp(to, i / 45f));
            Inject(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Frames(1);
        }

        await Seconds(3);
        var on = P.FarWorldsNow().FirstOrDefault(f => f.Id == target.Id);
        await ClickWorldAt(on.Id == target.Id ? on.Centre : target.Centre);
        await Seconds(4);
        for (var i = 0; i < 3; i++)
        {
            await Key(Godot.Key.Bracketright);
            await Seconds(2.5);
        }

        await Key(Godot.Key.Escape);
        await Seconds(2);
    }

    /// <summary>Constellations' crown for 6 s, the overview (T) for 12 s, back (Esc) and 10 s more: the surface comes back as it was left.</summary>
    private async Task FilmOverviewRoundTrip(int root)
    {
        if (!await LivingSkyScene(root, "Constellations")) return;
        await FrameCrown();
        await Seconds(6);
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 6);
        await Seconds(12);
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen && !P.Busy, 12);
        await Seconds(10);
    }

    /// <summary>From the Starter Sky down to Constellations (a spinning crown world) by G, 5 s there, back up by Backspace, 5 s.</summary>
    private async Task FilmFlightLanding(int root)
    {
        if (!await LivingSkyScene(root, "")) return;
        var target = Child(root, "Constellations");
        if (target < 0) return;
        P.AimCameraAlong(FlatTowards(P.SkyTransform(target)?.Origin ?? Vector3.Forward)); // [direct] facing it, as a player would
        await Until(() => P.CameraSettled, 4);
        await Seconds(3);
        App.Selection.Select(target); // [direct] the selection a click makes
        await Seconds(1);
        await Key(Godot.Key.G);
        await Until(() => P.Busy, 3);
        await Until(() => !P.Busy, 12);
        await Seconds(5);
        await Key(Godot.Key.Backspace);
        await Until(() => P.Busy, 3);
        await Until(() => !P.Busy, 12);
        await Seconds(5);
    }
}
