using System.Security.Cryptography;
using FileScape.Core.Capture;
using FileScape.Core.Interaction;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App;

/// <summary>
/// <c>--automate=planets-screenshot --root=sample --vis=planets --test-shell=record --prefs=&lt;out&gt;\prefs.json</c>
/// (SHOT-01..13, AD-100, AD-101): the screenshot capture in the running app, with real key and mouse events.
/// <list type="number">
/// <item>One F12 in Planets: a new PNG in the chosen folder (a Unicode name, <see cref="ShotFolderName"/>, saved in the
/// probe's own preferences file), at the window's size; decoded, its toolbar region matches a clean frame the probe
/// draws itself (canvas cull mask 0) and not the frame with the interface; the cull mask at acquisition was 0; the
/// feedback was hidden while the capture was frozen and outstanding, then says saved and copied; the recorded clipboard
/// holds the same size and PNG hash as the file. Then the camera button.</item>
/// <item>The moving worlds (CMOT-17, LSKY-17): with a remembered route in the sky, both celestial times, the sky's orientation,
/// a crown world's seat (drift and spin), its route's end, its place in the overview, a far globe as uploaded and a belt moon
/// are bit-equal at the request and at the read, on the surface and in the overview.</item>
/// <item>Walking with W held: the feet, camera heading and camera position at the clean frame equal those at the request
/// (the freeze), the held W walks on after it, music keeps rendering (the synth's frame counter advances) with no new
/// skips and the same piece.</item>
/// <item>A burst of five F12 presses while the last feedback shows: hidden at the first accept, five distinct files, the
/// clipboard record in order ending with the last, one summary of five, no feedback pixels in any picture; then eight
/// requests in one frame [direct]: four accepted (the bound), four refused, and the summary says so.</item>
/// <item>Settings open (F4) and the Destinations list (J, its filter focused): a typed letter goes to the filter and takes
/// no picture, F12 does, the panel stays open and is not in the picture.</item>
/// <item>The overview (T), the telescope (reached [direct] as planets-lookouts does) and Places from the Legacy views
/// menu, then back with V.</item>
/// <item>A chosen folder that is a file: copied but not saved, the choice kept; Use default (null): the test run's
/// <c>&lt;out&gt;\screenshots</c>.</item>
/// <item>A confirmation open: F12 takes nothing.</item>
/// <item>Gaps closed after the audit (2026-11-29): input arriving inside the frozen frame (W, a right press and release,
/// put through the engine's real input path at that moment) is buffered, replayed in order after the restore, and W then
/// walks (and, in Places, is held); the overview's selection ring (a 3D marker) is hidden for the read, shown again after,
/// and absent from the picture (judged on the ring's own pixels); Show in folder on the feedback and Show folder in
/// Settings reach the recording shell with the file and the folder; Use default is the real Settings button; Classic from
/// the Legacy views menu; the top bar with the camera button measured at 1600×900 UI 1.0 and 1.25 (Planets and Places) and at 1280×720
/// UI 1.5; and the picture viewer, reached on the picture meadow, keeps F12 while open.</item>
/// <item>Polish (A2, A3, A7, 2026-11-29; PlanetsProbe.ScreenshotPolish.cs): District from the Legacy views menu; the quick
/// controls strip brought back from Help, left by Esc, absent from a capture, showing the overview's controls there,
/// covered by Help, hidden by its × and by Help's Hide; a grove's name label, in view, absent from a capture
/// (judged against a frame drawn without it) and the state's infoTextHidden.</item>
/// </list>
/// Why: the capture freezes play, hides all 2D and the 3D markers for one draw and puts everything back; only the
/// running app shows that the pixels are clean and that nothing is left changed. Pictures are compared by region with a
/// tolerance, because the frames compared are a few frames apart and the sky moves.
/// Preserve: the person's clipboard and Pictures folder are never touched (the recording clipboard; every folder is
/// under <c>--out</c>); input goes through the real event path except the steps marked [direct].
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The chosen screenshot folder's name under --out: non-ASCII on purpose (SHOT-06: Unicode paths work).</summary>
    private const string ShotFolderName = "Bilder ü 写真";

    /// <summary>
    /// Mean absolute RGB difference (0–255 per channel) below which two frames' region counts as the same picture, and
    /// above which it counts as different: the interface regions differ by tens (panels are opaque and bright), while
    /// the same scene a few frames apart differs by a few (the sky drifts, the 3D is upscaled at --sim-render-scale).
    /// </summary>
    private const double ShotSameRegion = 6, ShotDifferentRegion = 12;

    /// <summary>
    /// The "different" bound for a floating text label's box (A3): the text is thin strokes over a mostly unchanged
    /// background, so its box differs by single figures, not tens (a grove's name at 5 m: 9.2, while the capture matched
    /// the label-free frame at 0.0; planets-screenshot, 2026-11-29). Still above <see cref="ShotSameRegion"/>, so one
    /// region cannot count as both.
    /// </summary>
    private const double ShotDifferentLabelRegion = 8;

    /// <summary>
    /// Wall-clock milliseconds from one burst press to the next: a fast person's tapping (about ten presses a second). At 140
/// ms a save and copy (127–138 ms on 2026-11-29) could finish before the next press, so each press got its own feedback
/// and no summary was due; the summary check below follows the ledger's rule whatever the overlap.
    /// The bound itself (<see cref="CaptureLedger.MaxOutstandingCaptures"/>) is tested apart, by eight requests in one frame.
    /// </summary>
    private const double BurstTapMs = 100;

    /// <summary>How long a capture's save and copy may take in the worker, seconds (wall clock: real work).</summary>
    private const double ShotWorkTimeout = 20;

    private string _shotFolder = "";
    private readonly List<ShotPhase> _shotPhases = [];
    private int _shotFeedbackEarly;

    /// <summary>Input to put through the engine inside the next capture's frozen frame (input replay, SHOT-03), then cleared.</summary>
    private Action? _shotDuringFreeze;

    /// <summary>The world at one of a capture's two moments (Main.ScreenshotProbePhase); Buffered: input held for the replay then.</summary>
    private sealed record ShotPhase(long Seq, bool Acquired, NVector3 Feet, float Heading, Vector3 Camera, long AudioFrames, bool FeedbackVisible, uint CullMask, ulong Frame, int Buffered, ShotSky? Sky);

    /// <summary>
    /// The moving worlds at that moment (CMOT-17, extended by LSKY-17 for AD-107): the overview's celestial time and the
    /// surface's own, the sky's carried orientation O (backdrop and the far beyond halo), the followed crown world's seat in
    /// the surface's sky (rest × drift × tidal spin), a route's last bead, that world's place in the overview, the first far
    /// globe's instance transform as uploaded for drawing, and one belt moon of the world you stand on as drawn; null where
    /// there is none.
    /// </summary>
    private sealed record ShotSky(double Seconds, double SurfaceSeconds, System.Numerics.Quaternion Orientation, Transform3D? World, Transform3D? Bead, Vector3? InOverview, Transform3D? Far, Vector3? Belt);

    /// <summary>The folder whose world <see cref="ShotSky"/> follows; −1: none is followed.</summary>
    private int _shotWorld = -1;

    private void OnShotPhase(long seq, bool acquired)
    {
        var planets = App.Experience == Experience.Planets;
        _shotPhases.Add(new ShotPhase(seq, acquired,
            planets ? P.Walker.Feet : default, planets ? P.CameraHeadingDegrees() : 0, planets ? P.Camera.GlobalPosition : default,
            P.Audio.Synth.FramesRendered, App.ScreenshotFeedbackVisible, App.GetViewport().CanvasCullMask, Engine.GetProcessFrames(), App.ScreenshotBufferedInputs, planets && _shotWorld >= 0 ? ShotSkyNow() : null));
        // The freeze began (this may be inside the engine's own input dispatch): the probe's input goes in after it, still in
        // this frame (a deferred call runs in this frame's process step, before the draw that ends the freeze).
        if (!acquired && _shotDuringFreeze is { } act)
        {
            _shotDuringFreeze = null;
            Callable.From(act).CallDeferred();
        }
    }

    private ShotSky ShotSkyNow()
    {
        var here = App.Navigator.Current;
        var moon = P.Composition?.SkyBodies.FirstOrDefault(k => k.InBelt && k.TargetId >= 0);
        var belt = moon != null ? P.BeltMoonDrawn(here, moon.TargetId) : null;
        return new(P.CelestialNow, P.SurfaceNow, P.Sky.Orientation, P.SkyTransform(_shotWorld), P.LastBeadDrawn, P.UniverseOpen ? P.UniverseLocal(_shotWorld) : null, P.FarGlobeInstanceForProbe(), belt);
    }

    /// <summary>
    /// CMOT-17: a picture of the moving worlds is one instant. With a remembered route in the sky, on the surface and then in
    /// the overview: the time, the world, its route's last bead and its place in the overview are the same bits at the request
    /// and at the read, and have moved on soon after (so the equality says something). Ends where it began.
    /// </summary>
    private async Task CaptureMovingWorlds()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0 && P.CelestialTime.Rate >= 1, F($"the worlds move (rate {P.CelestialTime.Rate:0.00}) and the sample has Garden Photos"))) return;
        App.Selection.Select(target); // [direct] the selection a click makes
        await Frames(2);
        await Fly(Godot.Key.G, target, "Garden Photos");
        await Seconds(1);
        await Fly(Godot.Key.Backspace, root, "the Starter Sky");
        await CelestialStand(); // PlanetsProbe.CelestialSurface.cs: the meadow again, for the checks after this one
        _shotWorld = target;
        await MovingWorldsPicture("on the surface", s => s is { World: not null, Bead: not null, Far: not null }, "the surface time, the sky's orientation, the crown world's seat (drift and spin), its route's last bead, a far globe as drawn and a belt moon");
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 10);
        await Seconds(2);
        await MovingWorldsPicture("in the overview", s => s is { World: not null, InOverview: not null }, "both times, the sky's orientation and the world's places in the sky and in the overview");
        _shotWorld = -1;
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen && !P.Busy, 10);
        await Until(() => P.CameraSettled, 8);
    }

    private async Task MovingWorldsPicture(string where, Func<ShotSky, bool> complete, string what)
    {
        var files = await CaptureByKey(_shotFolder);
        var seq = App.ScreenshotLedger.LatestAccepted;
        var (begin, read) = (PhaseOf(seq, false)?.Sky, PhaseOf(seq, true)?.Sky);
        await Seconds(1);
        var later = ShotSkyNow();
        // Records compare their members for equality, and those compare every component exactly.
        Check(files.Count == 1 && begin != null && complete(begin) && begin == read, F($"F12 {where} while the worlds move: celestial time {begin?.Seconds:0.000000} s at the request and {read?.Seconds:0.000000} s at the read; {what} are the same bits"));
        Check(begin != null && later.Seconds > begin.Seconds && (begin.InOverview == null || later.InOverview != begin.InOverview), F($"…and {later.Seconds - begin?.Seconds:0.00} s later the overview's time has moved on"));
        // On the surface the surface's time, the sky and the crown world's seat move on too; in the overview the surface's
        // time holds (AD-107: it pauses while the overview is open), so its sky has nothing to move on.
        if (begin is { InOverview: null })
            Check(later.SurfaceSeconds > begin.SurfaceSeconds && later.World != begin.World && later.Orientation != begin.Orientation,
                F($"…and on the surface its own time ({later.SurfaceSeconds - begin.SurfaceSeconds:0.00} s), the sky's orientation and the crown world's seat have moved on"));
        else if (begin != null)
            Check(later.SurfaceSeconds == begin.SurfaceSeconds && later.Orientation == begin.Orientation, F($"…and in the overview the surface's time holds ({later.SurfaceSeconds - begin.SurfaceSeconds:0.000} s) with its sky"));
    }

    private ShotPhase? PhaseOf(long seq, bool acquired) => _shotPhases.LastOrDefault(p => p.Seq == seq && p.Acquired == acquired);

    private List<string> ShotFiles(string folder) =>
        System.IO.Directory.Exists(folder) ? [.. System.IO.Directory.GetFiles(folder, "*.png").OrderBy(f => f, StringComparer.Ordinal)] : [];

    /// <summary>Waits until every accepted capture is finished and its feedback is shown; counts feedback seen too early.</summary>
    private async Task AwaitCaptures(double timeout = ShotWorkTimeout)
    {
        var l = App.ScreenshotLedger;
        await Until(() =>
        {
            if (App.ScreenshotFeedbackVisible && (App.ScreenshotFrozen || l.Outstanding > 0)) _shotFeedbackEarly++;
            return !App.ScreenshotFrozen && l.Outstanding == 0 && l.Acquiring == null && App.ScreenshotFeedbackVisible;
        }, timeout);
    }

    /// <summary>One F12 tap (real key events) and its result: the new files in <paramref name="folder"/>.</summary>
    private async Task<List<string>> CaptureByKey(string folder, Func<Task>? press = null)
    {
        var before = ShotFiles(folder);
        if (press != null) await press();
        else await Key(Godot.Key.F12);
        await AwaitCaptures();
        await Frames(2);
        return [.. ShotFiles(folder).Except(before)];
    }

    /// <summary>
    /// The next drawn frame as an image; with <paramref name="clean"/>, drawn with the canvas culled (the probe's own clean
    /// reference); with <paramref name="noInfoText"/> also without the floating informational 3D text (A3's reference).
    /// </summary>
    private async Task<Image> GrabFrame(bool clean, bool noInfoText = false)
    {
        var vp = App.GetViewport();
        var mask = vp.CanvasCullMask;
        var cam = vp.GetCamera3D();
        var cull = cam?.CullMask ?? 0;
        if (clean) vp.CanvasCullMask = 0;
        if (noInfoText && cam != null) cam.CullMask = cull & ~Visual.CaptureLayers.InfoText;
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (clean || noInfoText) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); // a whole draw with the mask
            var img = vp.GetTexture().GetImage();
            if (img.GetFormat() != Image.Format.Rgb8) img.Convert(Image.Format.Rgb8);
            return img;
        }
        finally
        {
            vp.CanvasCullMask = mask;
            if (noInfoText && cam != null && IsInstanceValid(cam)) cam.CullMask = cull;
        }
    }

    /// <summary>A saved PNG decoded by Godot (null if it does not decode), as 8-bit RGB.</summary>
    private static Image? DecodePng(string path)
    {
        var img = new Image();
        if (img.LoadPngFromBuffer(System.IO.File.ReadAllBytes(path)) != Error.Ok) return null;
        if (img.GetFormat() != Image.Format.Rgb8) img.Convert(Image.Format.Rgb8);
        return img;
    }

    /// <summary>A UI rectangle (viewport units) as window pixels, clamped to the image.</summary>
    private Rect2I PixelRect(Rect2 ui, Image img)
    {
        var s = GetWindow().ContentScaleFactor;
        var r = new Rect2I((int)(ui.Position.X * s), (int)(ui.Position.Y * s), (int)(ui.Size.X * s), (int)(ui.Size.Y * s));
        return r.Intersection(new Rect2I(0, 0, img.GetWidth(), img.GetHeight()));
    }

    /// <summary>Mean absolute RGB difference of two same-sized images over <paramref name="r"/> (every second pixel), 0–255.</summary>
    private static double RegionDiff(Image a, Image b, Rect2I r)
    {
        if (a.GetWidth() != b.GetWidth() || a.GetHeight() != b.GetHeight() || r.Size.X <= 0 || r.Size.Y <= 0) return double.NaN;
        var da = a.GetData();
        var db = b.GetData();
        var w = a.GetWidth();
        long sum = 0, n = 0;
        for (var y = r.Position.Y; y < r.End.Y; y += 2)
        for (var x = r.Position.X; x < r.End.X; x += 2)
        {
            var i = (y * w + x) * 3;
            sum += Math.Abs(da[i] - db[i]) + Math.Abs(da[i + 1] - db[i + 1]) + Math.Abs(da[i + 2] - db[i + 2]);
            n += 3;
        }

        return n == 0 ? double.NaN : (double)sum / n;
    }

    /// <summary>
    /// Checks one capture's picture against the interface: <paramref name="regions"/> (UI rectangles shown in
    /// <paramref name="withUi"/>) must match the clean reference and differ from the frame with the interface.
    /// </summary>
    private void CheckClean(string what, string file, Image withUi, Image cleanRef, params (string Name, Rect2 Ui)[] regions) =>
        CheckClean(what, file, withUi, cleanRef, ShotDifferentRegion, regions);

    /// <summary><see cref="CheckClean(string, string, Image, Image, ValueTuple{string, Rect2}[])"/> with its own "different" bound (a text label's box: <see cref="ShotDifferentLabelRegion"/>).</summary>
    private void CheckClean(string what, string file, Image withUi, Image cleanRef, double differentAbove, params (string Name, Rect2 Ui)[] regions)
    {
        var img = DecodePng(file);
        if (!Check(img != null, $"{what}: the PNG decodes ({System.IO.Path.GetFileName(file)})")) return;
        var win = DisplayServer.WindowGetSize();
        Check(img!.GetWidth() == win.X && img.GetHeight() == win.Y && img.GetWidth() == withUi.GetWidth() && img.GetHeight() == withUi.GetHeight(),
            $"{what}: the picture is the window's size ({img.GetWidth()}×{img.GetHeight()}; window {win.X}×{win.Y}; viewport frame {withUi.GetWidth()}×{withUi.GetHeight()})");
        foreach (var (name, ui) in regions)
        {
            var r = PixelRect(ui, img);
            var uiVsClean = RegionDiff(withUi, cleanRef, r);
            var toClean = RegionDiff(img, cleanRef, r);
            var toUi = RegionDiff(img, withUi, r);
            Check(r.Size.X > 0 && uiVsClean > differentAbove && toClean < ShotSameRegion && toUi > differentAbove,
                F($"{what}: no {name} in the picture (region {r.Position.X},{r.Position.Y} {r.Size.X}×{r.Size.Y} px: to the clean frame {toClean:0.0}, to the frame with the interface {toUi:0.0}; the interface itself differs by {uiVsClean:0.0})"));
        }
    }

    /// <summary>The recorded clipboard's last copy is this file's picture: its size and the first bytes of its PNG's SHA-256.</summary>
    private void CheckClipboardHas(string what, string file)
    {
        var rec = App.ScreenshotClipboardRecord?.Records;
        if (!Check(rec is { Count: > 0 }, $"{what}: the recording clipboard received a copy")) return;
        var last = rec![^1];
        var bytes = System.IO.File.ReadAllBytes(file);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
        var img = DecodePng(file);
        Check(last.PngSha256 == hash && last.PngBytes == bytes.Length && img != null && last.Width == img.GetWidth() && last.Height == img.GetHeight() && last.Sequence == App.ScreenshotLedger.LatestAccepted,
            $"{what}: the clipboard holds the same picture as the file (#{last.Sequence} {last.Width}×{last.Height}, {last.PngBytes} bytes, sha256 {last.PngSha256}; file {bytes.Length} bytes, sha256 {hash})");
    }

    private static string Norm(string path) => System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');

    private async Task ScreenshotRun()
    {
        await Until(() => App.Tree is { Count: > 1 } && App.Experience == Experience.Planets && P.Composition != null, 30);
        await WaitSettled();
        await Seconds(3.5);
        App.ScreenshotProbePhase += OnShotPhase;
        try
        {
            await ScreenshotSteps();
        }
        finally
        {
            App.ScreenshotProbePhase -= OnShotPhase;
        }

        var l = App.ScreenshotLedger;
        Log($"screenshot totals: {App.ScreenshotRequests} requests, {l.Accepted} accepted, {l.Refused} refused, {l.Saved} saved, {l.Copied} copied, {l.Failed} failed; restore failures {App.ScreenshotRestoreFailures}; inputs replayed {App.ScreenshotReplayedInputs}, dropped {App.ScreenshotDroppedInputs}");
    }

    private async Task ScreenshotSteps()
    {
        // ---- set-up: the chosen folder, saved in this run's own preferences file (never DJ's, never Pictures).
        _shotFolder = Norm(System.IO.Path.Combine(Out, ShotFolderName));
        App.SetScreenshotFolderForProbe(_shotFolder); // [direct] as Choose folder… would
        var d = App.ScreenshotDestination;
        Check(d.Source == DestinationSource.Configured && Norm(d.Folder) == _shotFolder, $"the screenshot folder is the chosen one: {d.Describe()}");
        var prefsPath = App.PreferencesPath;
        var saved = prefsPath != null && System.IO.File.Exists(prefsPath) ? Preferences.Load(prefsPath, out _) : null;
        Check(saved?.ScreenshotFolder is { } sf && Norm(sf) == _shotFolder, $"the choice is saved in the run's preferences file ({prefsPath ?? "no --prefs"}: {saved?.ScreenshotFolder ?? "-"})");
        Check(!System.IO.Directory.Exists(_shotFolder), "the folder does not exist before the first capture (created then)");

        await SingleCapture();
        await FrozenWhileWalking();
        await InputReplay();
        await BurstCapture();
        await CaptureWithPanels();
        await CaptureInViews();
        await CaptureMovingWorlds(); // after the walk's check that the music plays on: the overview has music of its own
        await CaptureFailures();
        await CaptureRefusedByModal();
        await CaptureRefusedByViewer();
        await QuickControlsStrip(); // PlanetsProbe.ScreenshotPolish.cs (A2)
        await GroveLabelCapture(); // PlanetsProbe.ScreenshotPolish.cs (A3)
        Check(_shotFeedbackEarly == 0, $"the feedback never showed while a capture was frozen or unfinished ({_shotFeedbackEarly} frames did)");
        Check(App.ScreenshotRestoreFailures == 0, $"every restore step ran without failing ({App.ScreenshotRestoreFailures} failed)");
        await CloseDuringBurst(); // PlanetsProbe.ScreenshotPolish.cs (A4): last, FileScape is closing after it
    }

    /// <summary>Check 1: one F12 in Planets, then the camera button.</summary>
    private async Task SingleCapture()
    {
        var l = App.ScreenshotLedger;
        await Shot("screenshot-before-with-interface");
        var withUi = await GrabFrame(clean: false);
        var cleanRef = await GrabFrame(clean: true);
        var accepted = l.Accepted;
        var files = await CaptureByKey(_shotFolder);
        Check(files.Count == 1 && l.Accepted == accepted + 1, $"F12: one new picture in “{ShotFolderName}” ({files.Count}: {string.Join(", ", files.Select(System.IO.Path.GetFileName))})");
        if (files.Count != 1) return;
        var file = files[0];
        Log($"single capture: {file}");
        var seq = l.LatestAccepted;
        var acq = PhaseOf(seq, true);
        Check(App.ScreenshotCullMaskAtAcquire == 0 && acq?.CullMask == 0, $"the frame was read with the canvas cull mask 0 (state {App.ScreenshotCullMaskAtAcquire}, seen at the read {acq?.CullMask.ToString() ?? "-"}); {App.ScreenshotMarkersHidden} 3D markers hidden, {App.ScreenshotEmbeddedAtAcquire} embedded windows open");
        Check(acq is { FeedbackVisible: false } && PhaseOf(seq, false) is { FeedbackVisible: false }, "the feedback was hidden while the frame was frozen and read");
        var text = App.ScreenshotFeedbackText;
        Check(App.ScreenshotFeedbackVisible && text.StartsWith("Screenshot saved and copied", StringComparison.Ordinal) && text.Contains(System.IO.Path.GetFileName(file), StringComparison.Ordinal),
            $"then the feedback says saved and copied, with the name: “{text}”");
        Check(App.Hud.CaptureFeedbackLines == 1, F($"and it fits on one line ({App.Hud.CaptureFeedbackLines} lines, {App.Hud.CaptureFeedbackRect.Size.X:0}×{App.Hud.CaptureFeedbackRect.Size.Y:0} units)"));
        Check(App.LastScreenshotSize == DisplayServer.WindowGetSize(), $"the acquired size is the window's ({App.LastScreenshotSize}; window {DisplayServer.WindowGetSize()}; frozen {App.LastScreenshotFreezeMs:0.0} ms)");
        CheckClean("F12 in Planets", file, withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
        CheckClipboardHas("F12 in Planets", file);
        Check(System.IO.Path.GetFileName(file).StartsWith("FileScape ", StringComparison.Ordinal) && !System.IO.Directory.GetFiles(_shotFolder).Any(f => f.EndsWith(".partial", StringComparison.Ordinal)),
            "the file is named “FileScape <date> <time>.png” and no partial file is left");

        // The camera button: a click (pointer moved there first, as a person's would).
        Check(App.Hud.ScreenshotButtonVisible && App.Hud.ScreenshotButtonTooltip.Contains("F12", StringComparison.Ordinal), $"the camera button is shown and its tooltip names F12 (“{App.Hud.ScreenshotButtonTooltip}”)");
        var withUi2 = await GrabFrame(clean: false);
        var clean2 = await GrabFrame(clean: true);
        var byButton = await CaptureByKey(_shotFolder, () => Click(App.Hud.ScreenshotButtonRect.GetCenter()));
        Check(byButton.Count == 1, $"the camera button: one new picture ({byButton.Count}); {App.ScreenshotEmbeddedAtAcquire} embedded windows were open at the read");
        if (byButton.Count == 1)
        {
            CheckClean("the camera button in Planets", byButton[0], withUi2, clean2, ("toolbar", App.Hud.TopBarRect));
            CheckClipboardHas("the camera button in Planets", byButton[0]);

            // Show in folder on the feedback: a real click; the recording shell is asked to show this file (SHOT-09).
            var shell = App.ScreenshotShellLog.Count;
            if (Check(App.Hud.CaptureRevealVisible, $"the feedback offers Show in folder (“{App.ScreenshotFeedbackText}”)"))
            {
                await Click(App.Hud.CaptureRevealRect.GetCenter());
                var asked = App.ScreenshotShellLog.Skip(shell).ToList();
                Check(asked.Count == 1 && asked[0].StartsWith("reveal ", StringComparison.Ordinal) && Norm(asked[0]["reveal ".Length..]) == Norm(byButton[0]),
                    $"Show in folder: the shell is asked to show the saved file in Explorer ({string.Join(" | ", asked)}; file {byButton[0]})");
            }
        }
    }

    /// <summary>Check 2: a capture while W is held: the world is the same at the request and at the read; W walks on; music plays on.</summary>
    private async Task FrozenWhileWalking()
    {
        var l = App.ScreenshotLedger;
        await Until(() => !P.Busy && P.CameraSettled, 10);
        var skips = P.Audio.Skips;
        var music = P.Audio.MusicState();
        HoldKey(Godot.Key.W, true);
        await Seconds(1.0);
        var walkStart = P.Walker.Feet;
        await Seconds(0.3);
        Check((P.Walker.Feet - walkStart).Length() > 0.2f, F($"holding W walks ({(P.Walker.Feet - walkStart).Length():0.00} m in 0.3 s)"));
        var files = await CaptureByKey(_shotFolder);
        var seq = l.LatestAccepted;
        var begin = PhaseOf(seq, false);
        var read = PhaseOf(seq, true);
        if (Check(files.Count == 1 && begin != null && read != null, $"F12 while walking: one picture ({files.Count}), both moments recorded"))
        {
            var moved = (read!.Feet - begin!.Feet).Length();
            var turned = MathF.Abs(Mathf.Wrap(read.Heading - begin.Heading, -180f, 180f));
            var camMoved = read.Camera.DistanceTo(begin.Camera);
            Log(F($"freeze: request at process frame {begin.Frame}, read at {read.Frame}; feet moved {moved:0.0000} m, heading {turned:0.000}°, camera {camMoved:0.0000} m; music frames {begin.AudioFrames} → {read.AudioFrames} (+{read.AudioFrames - begin.AudioFrames}); frozen {App.LastScreenshotFreezeMs:0.0} ms"));
            Check(moved == 0 && turned == 0 && camMoved == 0, F($"frozen: the feet, heading and camera at the read equal those at the request (moved {moved:0.0000} m, turned {turned:0.000}°, camera {camMoved:0.0000} m)"));
        }

        var after = P.Walker.Feet;
        await Seconds(0.5);
        var walked = (P.Walker.Feet - after).Length();
        Check(walked > 0.3f && P.PhaseName == "Walking", F($"after the capture the held W still walks ({walked:0.00} m in 0.5 s, {P.PhaseName})"));
        var framesAfter = P.Audio.Synth.FramesRendered;
        HoldKey(Godot.Key.W, false);
        await Frames(2);
        Check(begin != null && framesAfter > begin.AudioFrames && P.Audio.Skips == skips, $"music kept rendering through the capture (synth frames {begin?.AudioFrames} → {framesAfter}) with no new skips ({skips} → {P.Audio.Skips})");
        var musicNow = P.Audio.MusicState();
        Check(musicNow.Playing == music.Playing && musicNow.Experience == music.Experience, $"the same music plays ({music.Playing} / {music.Experience} → {musicNow.Playing} / {musicNow.Experience})");
    }

    /// <summary>Check 3: five F12 presses while the last feedback shows, then eight requests in one frame (the bound).</summary>
    private async Task BurstCapture()
    {
        var l = App.ScreenshotLedger;
        await Until(() => !P.Busy && P.CameraSettled, 10);
        await Frames(10);
        if (!App.ScreenshotFeedbackVisible) await CaptureByKey(_shotFolder); // a feedback to start from
        Check(App.ScreenshotFeedbackVisible, $"a capture's feedback is showing before the burst (“{App.ScreenshotFeedbackText}”)");
        var feedbackRect = App.Hud.CaptureFeedbackRect;
        var withFeedback = await GrabFrame(clean: false);
        var cleanRef = await GrabFrame(clean: true);
        await Shot("screenshot-burst-before-feedback-showing");
        var before = ShotFiles(_shotFolder);
        var clipBefore = App.ScreenshotClipboardRecord?.Records.Count ?? 0;
        var seq0 = l.LatestAccepted;
        var (acc0, ref0) = (l.Accepted, l.Refused);
        var hiddenAtFirst = false;
        // The ledger shows feedback only when nothing is outstanding, covering every capture finished since the last shown;
        // so each time a feedback appears, note how many were accepted by then (the next feedback covers the ones after).
        var shownAt = new List<int>();
        var wasShown = true;
        void WatchFeedback()
        {
            var shown = App.ScreenshotFeedbackVisible;
            if (shown && !wasShown) shownAt.Add(l.Accepted);
            wasShown = shown;
        }

        GetTree().ProcessFrame += WatchFeedback;
        for (var i = 0; i < 5; i++)
        {
            var tap = System.Diagnostics.Stopwatch.StartNew();
            Key1(Godot.Key.F12, true);
            await Frames(1);
            if (i == 0) hiddenAtFirst = !App.ScreenshotFeedbackVisible;
            Key1(Godot.Key.F12, false);
            await Frames(2);
            // Wall clock: the worker's save and copy are real work (≈ 150–220 ms each at 1600×900), so presses spaced in
            // simulated frames alone (≈ 8 ms of wall time at 6× real time) outrun any person and meet the bound.
            while (tap.Elapsed.TotalMilliseconds < BurstTapMs) await Frames(1);
        }

        Check(hiddenAtFirst, "the feedback was hidden at the first accepted press");
        await AwaitCaptures();
        await Frames(2);
        GetTree().ProcessFrame -= WatchFeedback;
        var files = ShotFiles(_shotFolder).Except(before).ToList();
        var accepted = l.Accepted - acc0;
        var refused = l.Refused - ref0;
        Log($"burst: {accepted} accepted, {refused} refused; files: {string.Join(", ", files.Select(System.IO.Path.GetFileName))}");
        Check(accepted == 5 && refused == 0 && files.Count == 5 && files.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5, $"five presses: five accepted ({accepted}, {refused} refused), five distinct files ({files.Count})");
        var phases = Enumerable.Range(1, accepted).Select(k => PhaseOf(seq0 + k, false)).ToList();
        Check(phases.All(p => p is { FeedbackVisible: false }), "no capture of the burst began with a feedback showing");
        var clip = App.ScreenshotClipboardRecord?.Records.Skip(clipBefore).Select(r => r.Sequence).ToList() ?? [];
        Check(clip.Count == accepted && clip.SequenceEqual(clip.Order()) && clip.Count > 0 && clip[^1] == l.LatestAccepted, $"the clipboard record took them in order and ends with the last (#{string.Join(", #", clip)}; latest #{l.LatestAccepted})");
        var text = App.ScreenshotFeedbackText;
        // The last feedback covers the captures since the one shown before it (all five when the presses overlapped).
        var covered = shownAt.Count >= 2 ? shownAt[^1] - shownAt[^2] : accepted;
        Log($"burst: feedback shown {shownAt.Count} time(s) during it (accepted by then: {string.Join(", ", shownAt.Select(a => a - acc0))}); the last covers {covered}");
        Check(covered >= 2, $"the presses overlapped (a capture still unfinished at the next press), so the last feedback is a summary of {covered}");
        Check(App.ScreenshotFeedbackVisible && text.StartsWith($"{covered} screenshots saved", StringComparison.Ordinal) && text.Contains("the latest is on the clipboard", StringComparison.Ordinal), $"one summary for the overlapping presses: “{text}”");
        foreach (var (f, k) in files.Select((f, k) => (f, k)))
            CheckClean($"burst picture {k + 1}", f, withFeedback, cleanRef, ("capture feedback", feedbackRect));
        if (files.Count > 0) CheckClipboardHas("burst", files[^1]);

        // The bound: eight requests in one frame [direct]: the first four are accepted (MaxOutstandingCaptures), the rest refused.
        await Frames(5);
        (acc0, ref0) = (l.Accepted, l.Refused);
        before = ShotFiles(_shotFolder);
        var answers = Enumerable.Range(0, 8).Select(_ => App.RequestScreenshot("probe")).ToList();
        await AwaitCaptures();
        await Frames(2);
        var newFiles = ShotFiles(_shotFolder).Except(before).Count();
        Check(l.Accepted - acc0 == CaptureLedger.MaxOutstandingCaptures && l.Refused - ref0 == 8 - CaptureLedger.MaxOutstandingCaptures && newFiles == CaptureLedger.MaxOutstandingCaptures && answers.Count(a => a) == CaptureLedger.MaxOutstandingCaptures,
            $"eight requests in one frame: {l.Accepted - acc0} accepted, {l.Refused - ref0} refused (bound {CaptureLedger.MaxOutstandingCaptures}), {newFiles} files");
        text = App.ScreenshotFeedbackText;
        Check(text.Contains($"{8 - CaptureLedger.MaxOutstandingCaptures} not taken: {CaptureLedger.BusyReason}", StringComparison.Ordinal), $"the summary reports the refused ones: “{text}”");
    }

    /// <summary>Check 4: Settings and the Destinations list open: F12 takes a picture without them and leaves them open.</summary>
    private async Task CaptureWithPanels()
    {
        var l = App.ScreenshotLedger;
        await Key(Godot.Key.F4);
        await Until(() => App.Hud.SettingsVisible, 2);
        await Frames(5);
        if (Check(App.Hud.SettingsVisible, "F4 opens Settings"))
        {
            Check(App.Hud.ScreenshotFolderText.Contains(ShotFolderName, StringComparison.Ordinal), $"Settings names the chosen screenshot folder: “{App.Hud.ScreenshotFolderText}”");
            var rect = App.Hud.SettingsPanelRect;
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            await Shot("screenshot-settings-open");
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && App.Hud.SettingsVisible, $"F12 with Settings open: a picture ({files.Count}), Settings still open ({App.Hud.SettingsVisible})");
            if (files.Count == 1)
            {
                Log($"settings capture: {files[0]}");
                CheckClean("F12 with Settings open", files[0], withUi, cleanRef, ("Settings panel", rect));
            }

            // Show folder: a real click; the recording shell is asked to open the chosen folder (SHOT-07).
            var shell = App.ScreenshotShellLog.Count;
            await Click(App.Hud.ScreenshotShowFolderRect.GetCenter());
            var asked = App.ScreenshotShellLog.Skip(shell).ToList();
            Check(asked.Count == 1 && asked[0].StartsWith("open ", StringComparison.Ordinal) && Norm(asked[0]["open ".Length..]) == _shotFolder && App.Hud.SettingsVisible,
                $"Settings › Show folder: the shell is asked to open the screenshot folder ({string.Join(" | ", asked)}); Settings stays open ({App.Hud.SettingsVisible})");

            await Key(Godot.Key.Escape);
            await Until(() => !App.Hud.SettingsVisible, 2);
        }

        Key1(Godot.Key.J, true);
        await Frames(1);
        Key1(Godot.Key.J, false);
        await Until(() => P.ListOpen, 2);
        await Frames(5);
        if (Check(P.ListOpen && P.DestinationFilterFocused, "J opens Destinations with the filter focused"))
        {
            var acc = l.Accepted;
            await TypeKeys("l");
            await Frames(3);
            Check(l.Accepted == acc && P.DestinationFilterText == "l", $"a letter typed into the filter takes no picture ({l.Accepted - acc}) and lands in it (“{P.DestinationFilterText}”)");
            var rect = P.ListPanelRect;
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && P.ListOpen && P.DestinationFilterFocused && P.DestinationFilterText == "l",
                $"F12 in the filter: a picture ({files.Count}); the list still open ({P.ListOpen}), its filter focused ({P.DestinationFilterFocused}) and unchanged (“{P.DestinationFilterText}”)");
            if (files.Count == 1) CheckClean("F12 in Destinations", files[0], withUi, cleanRef, ("Destinations list", rect));
            await Key(Godot.Key.Escape);
            await Until(() => !P.ListOpen, 2);
        }

        await Until(() => !P.Busy, 10);
    }

    /// <summary>Check 5: the overview, the telescope and Places (a retained legacy view, from the menu).</summary>
    private async Task CaptureInViews()
    {
        await ToolbarFit("Planets");

        // ---- the overview.
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 10);
        await Seconds(1.5);
        if (Check(P.UniverseOpen, "T opens the overview"))
        {
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && P.UniverseOpen, $"F12 in the overview: a picture ({files.Count}), still in the overview");
            if (files.Count == 1)
            {
                Log($"overview capture: {files[0]}");
                CheckClean("F12 in the overview", files[0], withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
            }

            await MarkerCapture();
            for (var i = 0; i < 3 && P.UniverseOpen; i++) // a selection's Esc may clear it first; the next leaves
            {
                await Key(Godot.Key.Escape);
                await Until(() => !P.UniverseOpen && !P.Busy, 5);
            }

            await Until(() => !P.UniverseOpen && !P.Busy, 15);
            await Seconds(0.5);
        }

        // ---- the telescope: [direct] beside the overlook, as planets-lookouts starts; E climbs, E looks.
        await TelescopeCapture();

        // ---- Places, from the Legacy views menu, and back with V.
        await Until(() => !P.Busy && !P.UniverseOpen, 10);
        await OpenLegacyView(0);
        await Until(() => App.Experience == Experience.Places, 5);
        await Seconds(1.5);
        if (Check(App.Experience == Experience.Places, $"the Legacy views menu opens Places ({App.Experience})"))
        {
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && App.Experience == Experience.Places, $"F12 in Places: a picture ({files.Count}), still in Places; {App.ScreenshotMarkersHidden} markers hidden");
            if (files.Count == 1)
            {
                Log($"places capture: {files[0]}");
                CheckClean("F12 in Places", files[0], withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
            }

            await ToolbarFit("Places");
            await PlacesHeldKeyReplay();
            await Key(Godot.Key.V);
            await Until(() => App.Experience == Experience.Planets && P.Composition != null, 10);
        }

        await WaitSettled();
        Check(App.Experience == Experience.Planets, "back in Planets");

        // ---- Classic, the second legacy view, from the menu; back with V.
        await Until(() => !P.Busy && !P.UniverseOpen, 10);
        await OpenLegacyView(1);
        await Until(() => App.Experience == Experience.Classic, 5);
        await Seconds(1.5);
        if (Check(App.Experience == Experience.Classic, $"the Legacy views menu opens Classic ({App.Experience})"))
        {
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            await Shot("screenshot-classic-with-interface");
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && App.Experience == Experience.Classic, $"F12 in Classic: a picture ({files.Count}), still in Classic; {App.ScreenshotMarkersHidden} markers hidden, cull mask {App.ScreenshotCullMaskAtAcquire} at the read");
            if (files.Count == 1)
            {
                Log($"classic capture: {files[0]}");
                CheckClean("F12 in Classic", files[0], withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
            }

            await Key(Godot.Key.V);
            await Until(() => App.Experience == Experience.Planets && P.Composition != null, 10);
        }

        await WaitSettled();
        Check(App.Experience == Experience.Planets, "back in Planets from Classic");

        // ---- District, the third legacy view (A7: it was "unknown"), from the menu; back with V.
        await Until(() => !P.Busy && !P.UniverseOpen, 10);
        await OpenLegacyView(2);
        await Until(() => App.Experience == Experience.District, 5);
        await Seconds(1.5);
        if (Check(App.Experience == Experience.District, $"the Legacy views menu opens District ({App.Experience})"))
        {
            var withUi = await GrabFrame(clean: false);
            var cleanRef = await GrabFrame(clean: true);
            await Shot("screenshot-district-with-interface");
            var files = await CaptureByKey(_shotFolder);
            Check(files.Count == 1 && App.Experience == Experience.District && App.ScreenshotCullMaskAtAcquire == 0,
                $"F12 in District: a picture ({files.Count}), still in District; {App.ScreenshotMarkersHidden} markers hidden, cull mask {App.ScreenshotCullMaskAtAcquire} at the read");
            if (files.Count == 1)
            {
                Log($"district capture: {files[0]}");
                CheckClean("F12 in District", files[0], withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
            }

            await Key(Godot.Key.V);
            await Until(() => App.Experience == Experience.Planets && P.Composition != null, 10);
        }

        await WaitSettled();
        Check(App.Experience == Experience.Planets, "back in Planets from District");
    }

    private async Task TelescopeCapture()
    {
        var c = P.Composition;
        if (c?.Overlook is not { } ov)
        {
            Log("SKIP the telescope: this world has no overlook");
            return;
        }

        var r = c.Shape.Radius;
        var away = NVector3.UnitY - ov.Direction * NVector3.Dot(NVector3.UnitY, ov.Direction);
        var start = PlanetFrame.Move(ov.Direction, NVector3.Normalize(away), ov.Radius + 14f, r);
        P.Walker.Teleport(c.Surface, start, ov.Direction - start); // [direct] 14 m out, facing the overlook, as planets-lookouts
        P.FaceCameraAlong(NVector3.Normalize(ov.Direction - start * NVector3.Dot(ov.Direction, start)));
        await Seconds(1.0);
        await WalkToward(ov.StepFoot, ov.Steps[0].Radius + 0.9f, 15); // real keys, to the foot of the stones
        await Seconds(0.6);
        await Key(Godot.Key.E);
        await Until(() => P.OnOverlook && P.Walker.Grounded, 4);
        await Seconds(0.8);
        await Key(Godot.Key.E);
        await Until(() => P.TelescopeViewOpen, 2);
        await Seconds(1.8);
        if (!Check(P.TelescopeViewOpen, $"walk up, E, E: looking through the telescope (on the overlook {P.OnOverlook}, prompt “{P.PromptText}”)")) return;
        var withUi = await GrabFrame(clean: false);
        var cleanRef = await GrabFrame(clean: true);
        var target = P.TelescopeTargetId;
        var files = await CaptureByKey(_shotFolder);
        Check(files.Count == 1 && P.TelescopeViewOpen && P.TelescopeTargetId == target, $"F12 at the telescope: a picture ({files.Count}), still looking at the same world ({P.TelescopeTargetId})");
        if (files.Count == 1)
        {
            Log($"telescope capture: {files[0]}");
            CheckClean("F12 at the telescope", files[0], withUi, cleanRef, ("toolbar", App.Hud.TopBarRect));
        }

        await Key(Godot.Key.Escape);
        await Until(() => !P.TelescopeViewOpen && !P.Busy, 6);
        await Seconds(0.5);
    }

    /// <summary>Check 6: a chosen folder that is a file (copied, not saved, the choice kept); then Use default (the run's folder).</summary>
    private async Task CaptureFailures()
    {
        var notAFolder = Norm(System.IO.Path.Combine(Out, "not-a-folder.txt"));
        System.IO.File.WriteAllText(notAFolder, "planets-screenshot: a file where a folder is expected\n");
        App.SetScreenshotFolderForProbe(notAFolder); // [direct]
        var saved = App.ScreenshotLedger.Saved;
        var copied = App.ScreenshotLedger.Copied;
        await Key(Godot.Key.F12);
        await AwaitCaptures();
        await Frames(2);
        var text = App.ScreenshotFeedbackText;
        Check(App.ScreenshotLedger.Saved == saved && App.ScreenshotLedger.Copied == copied + 1 && text.StartsWith("Screenshot copied · not saved", StringComparison.Ordinal),
            $"a chosen folder that is a file: copied, not saved, said so: “{text}”");
        var d = App.ScreenshotDestination;
        Check(d.Source == DestinationSource.Configured && Norm(d.Folder) == notAFolder && App.Preferences.ScreenshotFolder is { } kept && Norm(kept) == notAFolder,
            $"the choice is kept, not redirected ({d.Describe()})");
        Check(System.IO.File.Exists(notAFolder) && !System.IO.Directory.Exists(notAFolder), "the file is left as it was");

        // Use default: the real Settings button (a click), offered because a folder is chosen.
        await Key(Godot.Key.F4);
        await Until(() => App.Hud.SettingsVisible, 2);
        await Frames(5);
        Check(App.Hud.SettingsVisible && App.Hud.ScreenshotUseDefaultEnabled, $"Settings is open and offers Use default for the chosen folder (enabled {App.Hud.ScreenshotUseDefaultEnabled})");
        await Click(App.Hud.ScreenshotUseDefaultRect.GetCenter());
        await Frames(3);
        Check(!App.Hud.ScreenshotUseDefaultEnabled && !App.Hud.ScreenshotFolderText.Contains("not-a-folder", StringComparison.Ordinal), $"after the click Use default is no longer offered and Settings says: “{App.Hud.ScreenshotFolderText}”");
        await Key(Godot.Key.Escape);
        await Until(() => !App.Hud.SettingsVisible, 2);
        var prefsPath = App.PreferencesPath;
        var savedPrefs = prefsPath != null && System.IO.File.Exists(prefsPath) ? Preferences.Load(prefsPath, out _) : null;
        Check(savedPrefs != null && savedPrefs.ScreenshotFolder == null, $"and the preferences file no longer names a folder ({prefsPath}: {savedPrefs?.ScreenshotFolder ?? "none"})");
        d = App.ScreenshotDestination;
        var runFolder = Norm(System.IO.Path.Combine(Out, "screenshots"));
        Check(d.Source == DestinationSource.Default && d.ForTestRun && Norm(d.Folder).Equals(runFolder, StringComparison.OrdinalIgnoreCase) && App.Preferences.ScreenshotFolder == null,
            $"Use default: this test run's folder ({d.Describe()})");
        var files = await CaptureByKey(d.Folder);
        Check(files.Count == 1 && App.ScreenshotFeedbackText.StartsWith("Screenshot saved and copied", StringComparison.Ordinal), $"and a capture is saved there ({files.Count}): “{App.ScreenshotFeedbackText}”");
    }

    /// <summary>Check 7: F12 with a confirmation open takes no picture.</summary>
    private async Task CaptureRefusedByModal()
    {
        var l = App.ScreenshotLedger;
        var acc = l.Accepted;
        App.Confirm("planets-screenshot: F12 must not take a picture while this asks.", () => { }); // [direct] as a consequential action would
        await Frames(3);
        await Key(Godot.Key.F12);
        await Frames(5);
        Check(App.ConfirmShowing && l.Accepted == acc && !App.ScreenshotFrozen, $"F12 with a confirmation open takes no picture ({l.Accepted - acc} accepted); the question stays");
        App.ProbeCancelConfirm();
        await Frames(3);
    }
    /// <summary>
    /// The probe's input the engine would deliver next frame is dispatched now, through the real path (Input's state, the
    /// window, Main._Input), so it lands inside the frozen frame as a person's input arriving then would.
    /// </summary>
    private static void FlushInputNow() => Input.FlushBufferedEvents();

    /// <summary>The replay's key and button events, in order (motion from the real pointer, if any, is left out).</summary>
    private List<string> ReplayedPresses() => [.. App.ScreenshotLastReplay.Where(e => e.StartsWith("key ", StringComparison.Ordinal) || e.StartsWith("mouse ", StringComparison.Ordinal))];

    /// <summary>
    /// SHOT-03 replay in Planets: W pressed and a right button pressed and released inside the frozen frame are buffered
    /// (not acted on while frozen), replayed after the restore in their order, and the W then walks.
    /// </summary>
    private async Task InputReplay()
    {
        var l = App.ScreenshotLedger;
        await Until(() => !P.Busy && P.CameraSettled, 10);
        await Frames(10);
        var replayed0 = App.ScreenshotReplayedInputs;
        var centre = ToWindow(App.GetViewport().GetVisibleRect().Size / 2);
        var feet0 = P.Walker.Feet;
        bool? injectedFrozen = null;
        var feetAtInject = feet0;
        _shotDuringFreeze = () =>
        {
            injectedFrozen = App.ScreenshotFrozen;
            feetAtInject = P.Walker.Feet;
            Key1(Godot.Key.W, true);
            Mouse(MouseButton.Right, true, centre);
            Mouse(MouseButton.Right, false, centre);
            FlushInputNow();
        };
        var files = await CaptureByKey(_shotFolder);
        _shotDuringFreeze = null;
        var seq = l.LatestAccepted;
        var read = PhaseOf(seq, true);
        var replay = ReplayedPresses();
        string[] expected = ["key W down", "mouse Right down", "mouse Right up"];
        Log($"input replay: injected while frozen {injectedFrozen?.ToString() ?? "never"}; buffered at the read {read?.Buffered.ToString() ?? "-"}; replayed {App.ScreenshotReplayedInputs - replayed0}: {string.Join(", ", App.ScreenshotLastReplay)}");
        Check(files.Count == 1 && injectedFrozen == true, $"input replay: a picture ({files.Count}); W and a right press and release were put in while the frame was frozen ({injectedFrozen?.ToString() ?? "never"})");
        Check(read is { Buffered: >= 3 } && read.Feet == feetAtInject, F($"they were held, not acted on, while frozen: {read?.Buffered ?? -1} buffered at the read; the feet did not move ({(read != null ? (read.Feet - feetAtInject).Length() : -1):0.0000} m)"));
        Check(App.ScreenshotReplayedInputs - replayed0 >= 3 && replay.SequenceEqual(expected), $"after the restore they were replayed in order ({App.ScreenshotReplayedInputs - replayed0} replayed: {string.Join(", ", replay)})");
        var at = P.Walker.Feet;
        await Seconds(0.5);
        var walked = (P.Walker.Feet - at).Length();
        Check(walked > 0.3f && (at - feet0).Length() > 0f, F($"and the replayed W walks ({walked:0.00} m in 0.5 s after, {(at - feet0).Length():0.00} m since the press)"));
        HoldKey(Godot.Key.W, false);
        await Seconds(0.5); // the traveller slows to a stop
        var stopAt = P.Walker.Feet;
        await Seconds(0.5);
        var drift = (P.Walker.Feet - stopAt).Length();
        Check(drift < 0.05f, F($"W released: the traveller stops ({drift:0.000} m in the next 0.5 s)"));
    }

    /// <summary>SHOT-03 in a legacy view (Places): W pressed inside the frozen frame is replayed and then held; its release ends it.</summary>
    private async Task PlacesHeldKeyReplay()
    {
        var replayed0 = App.ScreenshotReplayedInputs;
        bool? injectedFrozen = null;
        _shotDuringFreeze = () =>
        {
            injectedFrozen = App.ScreenshotFrozen;
            Key1(Godot.Key.W, true);
            FlushInputNow();
        };
        var files = await CaptureByKey(_shotFolder);
        _shotDuringFreeze = null;
        var held = App.HeldActionNames.ToList();
        var replay = ReplayedPresses();
        Check(files.Count == 1 && injectedFrozen == true && replay.SequenceEqual(["key W down"]) && held.Contains(InputBindings.Forward),
            $"Places: W pressed inside the frozen frame ({injectedFrozen?.ToString() ?? "never"}) is replayed ({App.ScreenshotReplayedInputs - replayed0}: {string.Join(", ", replay)}) and held after it ({string.Join(", ", held)})");
        HoldKey(Godot.Key.W, false);
        await Frames(3);
        Check(!App.HeldActionNames.Any(), $"Places: W released, nothing held ({string.Join(", ", App.HeldActionNames)})");
    }

    /// <summary>A pixel counts as the ring's when the frames with and without it differ by more than this (mean of R, G, B; 0–255).</summary>
    private const double RingPixelDifference = 40;

    /// <summary>
    /// SHOT-02 3D markers: the overview's selection ring (a world selected [direct], as a click on it would) is hidden for
    /// the read (markersHidden), shown again after, and absent from the picture. Judged on the ring's own pixels: those
    /// where the clean scene with the ring and the clean scene without it (the overview's own rule leaving it out,
    /// <see cref="PlanetWorld.ProbeHideUniverseRing"/>) differ; there the picture must match the scene without it.
    /// </summary>
    private async Task MarkerCapture()
    {
        var garden = Child(App.Navigator.Current, "Garden Photos");
        if (!Check(garden >= 0 && P.UniverseKnows(garden), "the overview shows Garden Photos (a world to select)")) return;
        P.SelectInUniverse(garden); // [direct] as a click on the world
        await Seconds(3.0); // the view glides to the selection
        await Until(() => P.UniverseSelectRingVisible, 3);
        if (!Check(P.UniverseSelectRingVisible, $"a world selected in the overview shows its selection ring (selected {P.UniverseSelected})")) return;
        var withRing = await GrabFrame(clean: true);
        P.ProbeHideUniverseRing = true;
        await Frames(2);
        var noRing = await GrabFrame(clean: true);
        P.ProbeHideUniverseRing = false;
        await Frames(2);
        await Shot("screenshot-overview-ring-with-interface");
        var files = await CaptureByKey(_shotFolder);
        var hidden = App.ScreenshotMarkersHidden;
        await Frames(2);
        Check(files.Count == 1 && hidden >= 1, $"F12 with the ring showing: a picture ({files.Count}); {hidden} 3D marker(s) hidden at the read");
        Check(P.UniverseSelectRingVisible, "the ring shows again after the capture");
        if (files.Count != 1) return;
        Log($"marker capture: {files[0]}");
        var img = DecodePng(files[0]);
        if (img == null || img.GetWidth() != withRing.GetWidth() || img.GetHeight() != withRing.GetHeight())
        {
            Check(false, "the ring picture decodes at the frame's size");
            return;
        }

        var (pixels, toNoRing, toRing, box) = RingDiff(withRing, noRing, img);
        Check(pixels >= 50 && toRing > ShotDifferentRegion && toNoRing < toRing / 4,
            F($"the ring is not in the picture: over its {pixels} pixels (within {box}) the picture is {toNoRing:0.0} from the scene without it and {toRing:0.0} from the scene with it"));
    }

    /// <summary>Mean absolute RGB difference of <paramref name="shot"/> to each reference over the pixels where they differ (the ring's).</summary>
    private static (int Pixels, double ToWithout, double ToWith, string Box) RingDiff(Image with, Image without, Image shot)
    {
        var a = with.GetData();
        var b = without.GetData();
        var c = shot.GetData();
        long n = 0, sumWithout = 0, sumWith = 0;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        var w = with.GetWidth();
        for (var i = 0; i + 2 < a.Length; i += 3)
        {
            var d = (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2])) / 3.0;
            if (d <= RingPixelDifference) continue;
            n++;
            sumWithout += Math.Abs(c[i] - b[i]) + Math.Abs(c[i + 1] - b[i + 1]) + Math.Abs(c[i + 2] - b[i + 2]);
            sumWith += Math.Abs(c[i] - a[i]) + Math.Abs(c[i + 1] - a[i + 1]) + Math.Abs(c[i + 2] - a[i + 2]);
            var p = i / 3;
            x0 = Math.Min(x0, p % w); x1 = Math.Max(x1, p % w); y0 = Math.Min(y0, p / w); y1 = Math.Max(y1, p / w);
        }

        return n == 0 ? (0, double.NaN, double.NaN, "-") : ((int)n, sumWithout / (3.0 * n), sumWith / (3.0 * n), $"{x0},{y0}–{x1},{y1} px");
    }

    /// <summary>The window sizes and UI scales the top bar is measured at: the usual two, and the small window at 150 % (a known gap).</summary>
    private static readonly (int W, int H, float Scale, bool KnownGap)[] ToolbarFitCases = [(1600, 900, 1.0f, false), (1600, 900, 1.25f, false), (1280, 720, 1.5f, true)];

    /// <summary>
    /// The top bar with the camera button (SHOT-01): its minimum width against the room the window gives it, at each case, with the width
    /// it would need without it. The button must never make it overflow where it fitted without; at the usual sizes it must fit.
    /// </summary>
    private async Task ToolbarFit(string where)
    {
        var window = GetWindow();
        var size0 = window.Size;
        var scale0 = window.ContentScaleFactor;
        try
        {
            foreach (var (w, h, scale, knownGap) in ToolbarFitCases)
            {
                window.Size = new Vector2I(w, h);
                window.ContentScaleFactor = scale;
                await Frames(8);
                var view = App.GetViewport().GetVisibleRect().Size.X;
                var room = view - Ui.Hud.TopBarSideMargins;
                var need = App.Hud.TopBarMinimumWidth;
                var camera = App.Hud.ScreenshotButtonVisible ? App.Hud.ScreenshotButtonMinimumWidth + Ui.Hud.TopRowSeparation : 0;
                var without = need - camera;
                var bar = App.Hud.TopBarRect;
                string Verdict(float over) => over <= 0.5f ? F($"fits, {-over * scale:0} px spare") : F($"overflows by {over * scale:0} px");
                var line = F($"{where} at {window.Size.X}×{window.Size.Y} UI {scale:0.00}: the top bar needs {need * scale:0} px of {room * scale:0} ({Verdict(need - room)}); the camera button adds {camera * scale:0} px, without it {without * scale:0} px ({Verdict(without - room)}); drawn to x {bar.End.X * scale:0} of {view * scale:0}");
                Check(!(without <= room + 0.5f && need > room + 0.5f), "the camera button does not make the top bar overflow where it fitted without it — " + line);
                if (knownGap) Log("known gap (not a pass): " + line);
                else Check(need <= room + 0.5f && bar.End.X <= view + 0.5f, "the top bar fits — " + line);
                await Shot(F($"screenshot-toolbar-{where}-{w}x{h}-{scale:0.00}"));
            }
        }
        finally
        {
            window.ContentScaleFactor = scale0;
            window.Size = size0;
            await Frames(8);
        }
    }

    /// <summary>
    /// SHOT-01: the picture viewer keeps F12 while open (no request, no picture, still open), and after it is closed F12
    /// takes one. Reached on the sample's picture meadow (Go to path, the preview by the list's hop [direct], R).
    /// </summary>
    private async Task CaptureRefusedByViewer()
    {
        var l = App.ScreenshotLedger;
        var folder = App.ScreenshotDestination.Folder;
        await Until(() => !P.Busy && App.Experience == Experience.Planets, 10);
        var garden = Child(App.Navigator.Current, "Garden Photos");
        if (!Check(garden >= 0, "Garden Photos is a child of this world")) return;
        await GoToPath(Tree.FullPath(garden));
        await Until(() => App.Navigator.Current == garden && !P.Busy && P.Composition?.FolderId == garden, 15);
        await Seconds(1.0);
        var pic = P.Composition?.Items.Where(i => i.Category == FileCategory.Image && i.NodeId >= 0).OrderBy(i => PlanetShape.Angle(i.Direction, P.Walker.Up)).FirstOrDefault();
        if (!Check(App.Navigator.Current == garden && pic != null, $"on the picture meadow, pictures stand ({(App.Navigator.Current >= 0 ? Tree[App.Navigator.Current].Name : "-")})")) return;
        P.Approach(pic!.NodeId); // [direct] as a click in the list: hop beside it and look closer
        await Until(() => P.PreviewOpen && P.PreviewHasImage, 8);
        await Key(Godot.Key.R);
        await Until(() => P.ViewerOpen, 3);
        await Frames(5);
        if (!Check(P.ViewerOpen && App.KeyboardPanel == Main.KeyPanel.Viewer, $"R: the picture viewer is open on {Tree[pic.NodeId].Name}, owning the keyboard ({App.KeyboardPanel})")) return;
        var requests = App.ScreenshotRequests;
        var accepted = l.Accepted;
        var before = ShotFiles(folder);
        await Shot("screenshot-viewer-open");
        await Key(Godot.Key.F12);
        await Frames(10);
        Check(App.ScreenshotRequests == requests && l.Accepted == accepted && ShotFiles(folder).Count == before.Count && P.ViewerOpen && !App.ScreenshotFrozen,
            $"F12 in the picture viewer takes no picture ({App.ScreenshotRequests - requests} requests, {l.Accepted - accepted} accepted, {ShotFiles(folder).Count - before.Count} files); the viewer stays open ({P.ViewerOpen})");
        await Key(Godot.Key.Escape);
        await Until(() => !P.ViewerOpen, 3);
        if (P.PreviewOpen)
        {
            await Key(Godot.Key.Escape);
            await Until(() => !P.PreviewOpen, 3);
        }

        await Frames(5);
        var files = await CaptureByKey(folder);
        Check(!P.ViewerOpen && files.Count == 1, $"the viewer closed, F12 takes a picture again ({files.Count}): “{App.ScreenshotFeedbackText}”");
        if (files.Count == 1) Log($"after-viewer capture: {files[0]}");
    }
}
