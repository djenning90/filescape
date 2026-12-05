using FileScape.Core.Model;
using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// Slice U's parts of <c>planets-living-sky</c> (AD-107): the discovered universe in the surface's sky (LSKY-11..14). The dispatch
/// (PlanetsProbe.LivingSky.cs) runs every part listed in <see cref="LivingSkyFieldParts"/> for <c>--part=all</c> and offers
/// every named part to <see cref="LivingSkyFieldPart"/>.
/// <list type="bullet">
/// <item><c>field</c>: on the Starter Sky the far layer comes up and fades in, holds the surface layout's bodies less the
/// composed ones, draws them at true angular size (within <see cref="FieldSizeTolerance"/>), offers no composed body to
/// picking, and keeps the nebula (the sky region's mean luminance with the layer at least <see cref="NebulaKeptShare"/> of it
/// without); stills of the arrival view and the view towards the world above, then the same on Constellations.</item>
/// <item><c>discovery</c>: 30 s standing still while play discovery lists and merges are forced every few seconds: no far body
/// already drawn steps more than <see cref="DiscoveryStepLimitPixels"/> in a frame, and a pinned body (as a held hover pins
/// it) is drawn and pickable in every frame.</item>
/// <item><c>stress</c> (named only; needs <c>--test-sky-population=N</c>): frame times standing and turning with N synthetic
/// far bodies, the layer's job time and counts. The numbers are the result.</item>
/// <item><c>vast</c> (named only; <c>--root=</c> the vast fixture's "Vast Reach"): waits until the visit has listed the whole
/// fixture, then the populated sky: at least <see cref="VastDrawnMinimum"/> bodies drawn one by one (LSKY-12), the nebula kept,
/// stills.</item>
/// </list>
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): <see cref="LivingSkyFieldPart"/> returns false
/// for a part it does not know, without side effects; the listed parts start and end on the Starter Sky's surface (the named
/// ones on the root they were launched with); pins and the probe's hiding are released at the end of every part.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts <c>--part=all</c> runs from this file (stress and vast need their own launch arguments).</summary>
    private static readonly string[] LivingSkyFieldParts = ["field", "discovery"];

    /// <summary>A drawn far body's radius must be its true angular radius (atan r/d) within this share (LSKY-11).</summary>
    private const float FieldSizeTolerance = 0.05f;

    /// <summary>The sky region's mean luminance with the far layer, as a share of it without (LSKY-11's provisional threshold).</summary>
    private const double NebulaKeptShare = 0.8;

    /// <summary>The upper share of the image taken as the sky region for the luminance comparison.</summary>
    private const double NebulaSkyRegionShare = 0.45;

    /// <summary>The largest step of an already drawn far body between two frames while the camera stands still, pixels (LSKY-13).</summary>
    private const float DiscoveryStepLimitPixels = 0.5f;

    /// <summary>How long the discovery part watches, seconds of game time, and how often it forces a merge.</summary>
    private const double DiscoveryWatchSeconds = 30, DiscoveryMergeEverySeconds = 6;

    /// <summary>LSKY-12 at the Vast root fully listed: bodies drawn one by one in the whole sky.</summary>
    private const int VastDrawnMinimum = 600;

    /// <summary>The far layer's job and fade-in must be done within this, seconds (the Vast root's layout is the slowest).</summary>
    private const double FarReadySeconds = 30;

    /// <summary>A drag of this many pixels turns the camera about half round (0.25°/px, PlanetsProbe.NearFar), and this many looks up.</summary>
    private const float HalfTurnPixels = 720f, LookUpPixels = -300f;

    /// <summary>A close-up of a far body: this many viewport pixels square round its centre, enlarged this many times (nearest neighbour, so its pixels are seen as drawn).</summary>
    private const int CloseUpPixels = 96, CloseUpScale = 4;

    /// <summary>Close-ups are taken only of bodies below this, viewport pixels from the top (the toolbar and the breadcrumb panel cover the sky above it).</summary>
    private const int CloseUpTopPixels = 190;

    /// <summary>How many close-ups a view gets: the largest pickable far bodies and the largest haze.</summary>
    private const int CloseUpCount = 3;

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise.</summary>
    private async Task<bool> LivingSkyFieldPart(string part)
    {
        switch (part)
        {
            case "field": await LivingSkyField(); return true;
            case "discovery": await LivingSkyDiscovery(); return true;
            case "stress": await LivingSkyStress(); return true;
            case "vast": await LivingSkyVast(); return true;
            default: return false;
        }
    }

    // ---------------------------------------------------------------- field

    private async Task LivingSkyField()
    {
        var root = App.Navigator.Current;
        await FieldOn("starter-sky");
        var constellations = Child(root, "Constellations");
        if (Check(constellations >= 0, "field: Constellations is in the Starter Sky"))
        {
            App.Selection.Select(constellations); // [direct] the selection a click makes
            await Frames(2);
            await Fly(Godot.Key.G, constellations, "Constellations");
            await WaitSettled();
            await Until(() => Tree[constellations].ScanState == DirScanState.Complete, 15);
            await FieldOn("constellations");
            await GoToPath(Tree.FullPath(root)); // back to where the parts start
            await WaitSettled();
            await Until(() => P.FarReady, FarReadySeconds);
        }
    }

    /// <summary>The field checks and stills on the world you stand on (<paramref name="name"/> names the stills).</summary>
    private async Task FieldOn(string name)
    {
        await Until(() => P.CameraSettled, 8);
        var from = ClockSeconds;
        await Until(() => P.FarReady, FarReadySeconds);
        var c = P.FarCounts;
        if (!Check(P.FarReady && c.Laid > 0, F($"field {name}: the far layer is laid out and faded in after {ClockSeconds - from:0.0} s ({c.Laid} far bodies, {P.FarAccepted} drawn one by one, {c.Folded} folded into clusters; job {P.FarLastJobMs:0} ms on a worker, {P.FarJobs} jobs)")))
            return;
        await Seconds(0.5);
        var members = P.FarExpectedMembersForProbe();
        if (members.Exact) Check(members.Expected == P.FarCounts.Laid, F($"field {name}: the far layer holds the surface layout's bodies less the composed ones ({P.FarCounts.Laid} against {members.Expected} laid out by the overview's rules here)"));
        else Log(F($"  field {name}: the tree changed since the layer was made (discovery): {P.FarCounts.Laid} far bodies, {members.Expected} in a layout made now"));

        var sample = P.FarDrawnSample().Where(s => s.TruePixels >= 2f && s.TruePixels <= 40f).ToList();
        var worst = sample.Count == 0 ? 0 : sample.Max(s => MathF.Abs(s.Pixels / s.TruePixels - 1f));
        Check(sample.Count > 0 && worst <= FieldSizeTolerance, F($"field {name}: {sample.Count} drawn far bodies in view are drawn at their true angular size atan(r/d) (worst {worst * 100:0.0} % off; {P.FarCounts.Globes} globes and {P.FarCounts.Clusters} hazes drawn in view)"));

        var candidates = P.FarCandidates(P.Camera);
        var composed = P.FarComposedIdsForProbe();
        var bad = candidates.Count(k => composed.Contains(k.Id));
        Check(bad == 0, F($"field {name}: no composed world is offered as a far candidate ({candidates.Count} candidates, {candidates.Count(k => k.Occluded)} hidden behind a nearer body, {candidates.Count(k => k.Pickable)} pickable)"));

        await NebulaKept(name, "arrival");
        await Shot($"living-sky-field-{name}-arrival");
        await FarCloseUps($"living-sky-field-{name}-arrival");
        await DragCamera(new Vector2(HalfTurnPixels, LookUpPixels), steps: 24);
        await Until(() => P.CameraSettled, 4);
        await Seconds(0.6);
        Log(F($"  field {name}: towards the world above: {P.FarCounts.Globes} globes and {P.FarCounts.Clusters} hazes drawn in view"));
        await NebulaKept(name, "world-above");
        await Shot($"living-sky-field-{name}-world-above");
        await FarCloseUps($"living-sky-field-{name}-world-above");
        await DragCamera(new Vector2(-HalfTurnPixels, -LookUpPixels), steps: 24);
        await Until(() => P.CameraSettled, 4);
    }

    /// <summary>
    /// Saves close-ups of the largest pickable far bodies and the largest cluster haze in view (NN-name-closeup-K.png, enlarged
    /// <see cref="CloseUpScale"/>× with nearest-neighbour sampling) and logs each body's name and drawn radius: the far layer's
    /// bodies are a few pixels across, too small to judge in a full still.
    /// </summary>
    private async Task FarCloseUps(string name)
    {
        var view = App.GetViewport().GetVisibleRect().Size;
        bool OnScreen(SkyCandidate k) => k.ScreenCentre.X > CloseUpPixels && k.ScreenCentre.X < view.X - CloseUpPixels && k.ScreenCentre.Y > CloseUpTopPixels && k.ScreenCentre.Y < view.Y - CloseUpPixels;
        var candidates = P.FarCandidates(P.Camera).Where(k => k.Pickable && OnScreen(k)).ToList();
        var picks = candidates.Where(k => k.Kind == SkyCandidateKind.Far).OrderByDescending(k => k.DrawnPixels).Take(CloseUpCount - 1)
            .Concat(candidates.Where(k => k.Kind == SkyCandidateKind.Cluster).OrderByDescending(k => k.DrawnPixels).Take(1)).ToList();
        if (picks.Count == 0) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = App.GetViewport().GetTexture().GetImage();
        var scale = img.GetWidth() / App.GetViewport().GetVisibleRect().Size.X; // viewport units to image pixels
        var k = 0;
        foreach (var c in picks)
        {
            var size = (int)(CloseUpPixels * scale);
            var at = new Vector2I((int)(c.ScreenCentre.X * scale) - size / 2, (int)(c.ScreenCentre.Y * scale) - size / 2);
            var region = new Rect2I(at, new Vector2I(size, size)).Intersection(new Rect2I(Vector2I.Zero, img.GetSize()));
            if (region.Size.X <= 0 || region.Size.Y <= 0) continue;
            var crop = img.GetRegion(region);
            crop.Resize(region.Size.X * CloseUpScale, region.Size.Y * CloseUpScale, Image.Interpolation.Nearest);
            var path = F($"{Out}/{name}-closeup-{++k}.png");
            crop.SavePng(path);
            Log(F($"close-up {path}: {(c.Kind == SkyCandidateKind.Cluster ? "cluster of " : "")}{Tree.FullPath(c.Id)}, drawn {c.DrawnPixels:0.0} px radius at ({c.ScreenCentre.X:0}, {c.ScreenCentre.Y:0})"));
        }
    }

    /// <summary>The sky region's mean luminance with the far layer against without it (one frame each), and a still of the latter.</summary>
    private async Task NebulaKept(string name, string view)
    {
        P.FarHiddenForProbe = true;
        await Frames(3);
        var without = await SkyLuminance();
        await Shot($"living-sky-field-{name}-{view}-without-far-layer");
        P.FarHiddenForProbe = false;
        await Frames(3);
        var with = await SkyLuminance();
        var share = without > 0 ? with / without : 1;
        Check(share >= NebulaKeptShare, F($"field {name} ({view}): the nebula is kept: the sky region's mean luminance with the far layer is {share * 100:0} % of it without ({with:0.0000} against {without:0.0000})"));
    }

    /// <summary>The mean luminance (0…1, Rec. 709 weights) of the upper <see cref="NebulaSkyRegionShare"/> of the next drawn frame.</summary>
    private async Task<double> SkyLuminance()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = App.GetViewport().GetTexture().GetImage();
        var (w, h) = (img.GetWidth(), (int)(img.GetHeight() * NebulaSkyRegionShare));
        double sum = 0;
        var n = 0;
        for (var y = 0; y < h; y += 2)
        {
            for (var x = 0; x < w; x += 2)
            {
                var c = img.GetPixel(x, y);
                sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                n++;
            }
        }

        return n > 0 ? sum / n : 0;
    }

    // ---------------------------------------------------------------- discovery

    private async Task LivingSkyDiscovery()
    {
        await Until(() => P.FarReady, FarReadySeconds);
        if (!Check(P.FarReady, "discovery: the far layer is ready")) return;
        await Until(() => P.CameraSettled, 6);
        var tracked = P.FarCandidates(P.Camera).Where(k => k.Kind == SkyCandidateKind.Far && k.Pickable).OrderByDescending(k => k.DrawnPixels).Take(10).Select(k => k.Id).ToList();
        if (!Check(tracked.Count > 0, F($"discovery: far bodies to watch in view ({tracked.Count})"))) return;
        var pin = tracked[0];
        P.FarPin([pin]);
        var laidBefore = P.FarCounts.Laid;
        var treeBefore = Tree.Count;
        var jobsBefore = P.FarJobs;
        var last = new Dictionary<int, System.Numerics.Vector2>();
        var worst = 0f;
        var worstId = -1;
        var frames = 0;
        var pinDrops = 0;
        var start = ClockSeconds;
        var nextMerge = start + DiscoveryMergeEverySeconds;
        while (ClockSeconds - start < DiscoveryWatchSeconds)
        {
            await Frames(1);
            frames++;
            if (ClockSeconds >= nextMerge)
            {
                P.FarRelayoutNowForProbe(); // [direct] a merge without waiting for the 15 s interval
                nextMerge += DiscoveryMergeEverySeconds;
            }

            var now = new Dictionary<int, SkyCandidate>();
            foreach (var k in P.FarCandidates(P.Camera)) now.TryAdd(k.Id, k);
            if (!now.TryGetValue(pin, out var pc) || !pc.Pickable) pinDrops++;
            foreach (var id in tracked)
            {
                if (!now.TryGetValue(id, out var k) || k.Kind != SkyCandidateKind.Far)
                {
                    last.Remove(id);
                    continue;
                }

                if (last.TryGetValue(id, out var was))
                {
                    var step = System.Numerics.Vector2.Distance(was, k.ScreenCentre);
                    if (step > worst) (worst, worstId) = (step, id);
                }

                last[id] = k.ScreenCentre;
            }
        }

        P.FarPin([]);
        var added = P.FarCounts.Laid - laidBefore;
        Check(worst <= DiscoveryStepLimitPixels, F($"discovery: over {frames} frames ({DiscoveryWatchSeconds:0} s) no far body already drawn steps more than {DiscoveryStepLimitPixels} px in a frame (largest {worst:0.000} px{(worstId >= 0 ? ", " + Tree[worstId].Name : "")}); {P.FarJobs - jobsBefore} jobs, the tree grew by {Tree.Count - treeBefore} entries and the far layer by {added} bodies"));
        Check(pinDrops == 0, F($"discovery: the pinned body ({Tree[pin].Name}, as a held hover pins it) is drawn and pickable in all {frames} frames ({pinDrops} drops)"));
        if (added == 0) Log("  discovery: nothing new was discovered while watching (the sample was already listed): the step check holds, the growth is not exercised here");
        await HiddenToggleReplacesFarLayer();
    }

    /// <summary>
    /// Review: the far layer is laid out under the show-hidden rule, so H must place it afresh both ways; with hidden items
    /// hidden again, no hidden or system folder off the way to you stays in the sky (named, hoverable, reachable with G).
    /// </summary>
    private async Task HiddenToggleReplacesFarLayer()
    {
        // The way to where you stand is always laid out, hidden or not (as the overview's; the sample lives under AppData).
        var onTheWay = new HashSet<int>();
        for (var a = App.Navigator.Current; a >= 0 && Tree.Contains(a); a = Tree[a].ParentId) onTheWay.Add(a);
        bool Hidden(int id) => Tree.Contains(id) && !onTheWay.Contains(id) && (Tree[id].Flags & (NodeFlags.Hidden | NodeFlags.System)) != 0;
        var replaces = P.FarRuleReplaces;
        await Key(Godot.Key.H); // show hidden items
        await Frames(2);
        await Until(() => P.FarReady, FarReadySeconds);
        var shown = P.FarMemberIds().Count(Hidden);
        await Key(Godot.Key.H); // hide them again (the default)
        await Frames(2);
        await Until(() => P.FarReady, FarReadySeconds);
        var after = P.FarMemberIds().Count(Hidden);
        Check(P.FarRuleReplaces == replaces + 2 && P.FarReady && after == 0,
            F($"discovery: the show-hidden toggle places the far layer afresh each way ({P.FarRuleReplaces - replaces} re-places); hidden or system far bodies off the way to you: {shown} while shown, {after} once hidden again"));
        if (shown == 0) Log("  discovery: this sample has no hidden or system folder in the far layer: the re-place is exercised, the filtering is not");
    }

    // ---------------------------------------------------------------- stress (diagnostic)

    private async Task LivingSkyStress()
    {
        var n = P.FarStressPopulation;
        if (n <= 0)
        {
            Log("SKIP stress: launch with --test-sky-population=N to add N synthetic far bodies");
            return;
        }

        MaybeNoVsync();
        await Until(() => P.FarReady, FarReadySeconds * 2);
        if (!Check(P.FarReady, F($"stress: the far layer with {n} synthetic bodies is ready (job {P.FarLastJobMs:0} ms on a worker)"))) return;
        await Seconds(1);
        var far = new List<double>();
        var standing = await FrameTimes(4, turn: false, far);
        var turning = await FrameTimes(4, turn: true, far);
        var c = P.FarCounts;
        Log(F($"perf stress population {n}: {c.Laid} far bodies, {P.FarAccepted} drawn one by one ({c.Globes} globes and {c.Clusters} hazes in view), {c.Folded} folded; job {P.FarLastJobMs:0} ms; standing {FrameStats(standing)}; turning {FrameStats(turning)}; far layer main thread {FrameStats(far)}; taking a layer in: last {P.FarLastApplyMs:0.00} ms, longest {P.FarLongestApplyMs:0.00} ms over {P.FarJobs} jobs"));
        await FarApplyAgain($"stress {n}");
        await Shot($"living-sky-stress-{n}");
        Check(true, "stress: measured (the numbers are the result)");
    }

    /// <summary>
    /// Forces one more append-only merge and logs how long taking it in took on the main thread: the first layer taken in
    /// includes the methods' first compilation (JIT), a later one is the steady cost (LSKY-22's ≤ 2 ms budget).
    /// </summary>
    private async Task FarApplyAgain(string what)
    {
        var jobs = P.FarJobs;
        P.FarRelayoutNowForProbe();
        await Until(() => P.FarJobs > jobs, 20);
        Log(F($"perf {what}: a later merge taken in on the main thread in {P.FarLastApplyMs:0.00} ms (job {P.FarLastJobMs:0} ms on a worker; the longest so far {P.FarLongestApplyMs:0.00} ms, the first one including compilation)"));
    }

    /// <summary>Frame times (ms) over <paramref name="seconds"/> of wall time, standing still or turning with the arrow key; the far layer's own main-thread ms per frame go into <paramref name="far"/>.</summary>
    private async Task<List<double>> FrameTimes(double seconds, bool turn, List<double>? far = null)
    {
        var frames = new List<double>();
        if (turn) Key1(Godot.Key.Left, true);
        var t0 = Time.GetTicksUsec();
        var startUs = t0;
        while ((Time.GetTicksUsec() - startUs) / 1e6 < seconds)
        {
            await Frames(1);
            var t = Time.GetTicksUsec();
            frames.Add((t - t0) / 1000.0);
            far?.Add(P.FarUpdateMs);
            t0 = t;
        }

        if (turn) Key1(Godot.Key.Left, false);
        return frames;
    }

    // ---------------------------------------------------------------- vast

    private async Task LivingSkyVast()
    {
        // The visit's background traversal lists the fixture: wait until the tree stops growing (as planets-overview-bodies).
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var last = Tree.Count;
        var still = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 300 && still.Elapsed.TotalSeconds < 6)
        {
            await Seconds(1);
            if (Tree.Count != last) still.Restart();
            last = Tree.Count;
        }

        var folders = Tree.Nodes.Count(n => n.IsDirectory);
        Log(F($"vast: tree {Tree.Count} entries, {folders} folders, after {clock.Elapsed.TotalSeconds:0} s"));
        P.FarRelayoutNowForProbe();
        await Frames(2);
        await Until(() => P.FarReady && P.FarCounts.Laid > 0, FarReadySeconds * 2);
        await Seconds(1);
        var c = P.FarCounts;
        var far = new List<double>();
        await FrameTimes(3, turn: false, far);
        Log(F($"perf vast: far layer main thread standing {FrameStats(far)} (simulated clock: costs, not frame rates); taking a layer in: longest {P.FarLongestApplyMs:0.00} ms over {P.FarJobs} jobs"));
        Check(P.FarAccepted >= VastDrawnMinimum, F($"vast: at the Vast root fully listed, {P.FarAccepted} far bodies are drawn one by one (at least {VastDrawnMinimum}); {c.Laid} laid out, {c.Folded} folded into clusters; the last job took {P.FarLastJobMs:0} ms on a worker"));
        await FarApplyAgain("vast");
        await NebulaKept("vast", "arrival");
        await Shot("living-sky-vast-arrival");
        await FarCloseUps("living-sky-vast-arrival");
        await DragCamera(new Vector2(HalfTurnPixels / 2, LookUpPixels), steps: 16);
        await Until(() => P.CameraSettled, 4);
        await Seconds(0.6);
        await Shot("living-sky-vast-turned");
        await FarCloseUps("living-sky-vast-turned");
        await DragCamera(new Vector2(-HalfTurnPixels / 2, -LookUpPixels), steps: 16);
    }
}
