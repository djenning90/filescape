using System.Security.Cryptography;
using FileScape.Core.Capture;
using FileScape.Core.Interaction;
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
/// holds the same size and PNG hash as the file. Then the 📷 button.</item>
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
/// <item>A confirmation open: F12 takes nothing. (The picture viewer is not reached here: on the sample it needs a flight
/// to the picture meadow; Core's <c>PanelOwnershipTests</c> pin that it keeps F12.)</item>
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
    /// Wall-clock milliseconds from one burst press to the next: a fast person's tapping (about seven presses a second).
    /// The bound itself (<see cref="CaptureLedger.MaxOutstandingCaptures"/>) is tested apart, by eight requests in one frame.
    /// </summary>
    private const double BurstTapMs = 140;

    /// <summary>How long a capture's save and copy may take in the worker, seconds (wall clock: real work).</summary>
    private const double ShotWorkTimeout = 20;

    private string _shotFolder = "";
    private readonly List<ShotPhase> _shotPhases = [];
    private int _shotFeedbackEarly;

    /// <summary>The world at one of a capture's two moments (Main.ScreenshotProbePhase).</summary>
    private sealed record ShotPhase(long Seq, bool Acquired, NVector3 Feet, float Heading, Vector3 Camera, long AudioFrames, bool FeedbackVisible, uint CullMask, ulong Frame);

    private void OnShotPhase(long seq, bool acquired)
    {
        var planets = App.Experience == Experience.Planets;
        _shotPhases.Add(new ShotPhase(seq, acquired,
            planets ? P.Walker.Feet : default, planets ? P.CameraHeadingDegrees() : 0, planets ? P.Camera.GlobalPosition : default,
            P.Audio.Synth.FramesRendered, App.ScreenshotFeedbackVisible, App.GetViewport().CanvasCullMask, Engine.GetProcessFrames()));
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

    /// <summary>The next drawn frame as an image; with <paramref name="clean"/>, drawn with the canvas culled (the probe's own clean reference).</summary>
    private async Task<Image> GrabFrame(bool clean)
    {
        var vp = App.GetViewport();
        var mask = vp.CanvasCullMask;
        if (clean) vp.CanvasCullMask = 0;
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (clean) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); // a whole draw with the mask
            var img = vp.GetTexture().GetImage();
            if (img.GetFormat() != Image.Format.Rgb8) img.Convert(Image.Format.Rgb8);
            return img;
        }
        finally
        {
            vp.CanvasCullMask = mask;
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
    private void CheckClean(string what, string file, Image withUi, Image cleanRef, params (string Name, Rect2 Ui)[] regions)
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
            Check(r.Size.X > 0 && uiVsClean > ShotDifferentRegion && toClean < ShotSameRegion && toUi > ShotDifferentRegion,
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
        await BurstCapture();
        await CaptureWithPanels();
        await CaptureInViews();
        await CaptureFailures();
        await CaptureRefusedByModal();
        Check(_shotFeedbackEarly == 0, $"the feedback never showed while a capture was frozen or unfinished ({_shotFeedbackEarly} frames did)");
        Check(App.ScreenshotRestoreFailures == 0, $"every restore step ran without failing ({App.ScreenshotRestoreFailures} failed)");
    }

    /// <summary>Check 1: one F12 in Planets, then the 📷 button.</summary>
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

        // The 📷 button: a click (pointer moved there first, as a person's would).
        Check(App.Hud.ScreenshotButtonVisible && App.Hud.ScreenshotButtonTooltip.Contains("F12", StringComparison.Ordinal), $"the 📷 button is shown and its tooltip names F12 (“{App.Hud.ScreenshotButtonTooltip}”)");
        var withUi2 = await GrabFrame(clean: false);
        var clean2 = await GrabFrame(clean: true);
        var byButton = await CaptureByKey(_shotFolder, () => Click(App.Hud.ScreenshotButtonRect.GetCenter()));
        Check(byButton.Count == 1, $"📷: one new picture ({byButton.Count}); {App.ScreenshotEmbeddedAtAcquire} embedded windows were open at the read");
        if (byButton.Count == 1)
        {
            CheckClean("📷 in Planets", byButton[0], withUi2, clean2, ("toolbar", App.Hud.TopBarRect));
            CheckClipboardHas("📷 in Planets", byButton[0]);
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
        Check(App.ScreenshotFeedbackVisible && text.StartsWith($"{accepted} screenshots saved", StringComparison.Ordinal) && text.Contains("the latest is on the clipboard", StringComparison.Ordinal), $"one summary of the burst: “{text}”");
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

            await Key(Godot.Key.Escape);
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

            await Key(Godot.Key.V);
            await Until(() => App.Experience == Experience.Planets && P.Composition != null, 10);
        }

        await WaitSettled();
        Check(App.Experience == Experience.Planets, "back in Planets");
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

        App.SetScreenshotFolderForProbe(null); // [direct] as Use default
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
        Log("not reached: the picture viewer (on the sample it needs a flight to the picture meadow; PanelOwnershipTests pin that it keeps F12)");
    }
}
