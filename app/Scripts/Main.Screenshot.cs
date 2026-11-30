using System.Diagnostics;
using FileScape.Core.Capture;
using FileScape.Core.Interaction;
using FileScape.Core.Shell;
using Godot;

namespace FileScape.App;

/// <summary>
/// The screenshot capture service (SHOT-01..13, AD-100, AD-101): the one place every view's F12 and camera button come to
/// (Planets, the Overview, the telescope, Places and the two maps). It takes a clean, still frame on the main thread and
/// hands the pixels to Core's <see cref="ScreenshotWorker"/>, which encodes, saves and copies them off the main thread.
/// <para>
/// One acquisition at a time, a small state machine on the main thread:
/// <list type="number">
/// <item><see cref="RequestScreenshot"/> (a key, the button, a probe): refused with a reason while closing, minimised or a
/// modal dialog is open; else <see cref="CaptureLedger.TryAccept"/> (at most <see cref="CaptureLedger.MaxOutstandingCaptures"/>
/// unfinished), earlier feedback is hidden at once and the request is queued. If nothing is being acquired it begins now,
/// synchronously, so the very next draw is the clean one.</item>
/// <item><see cref="BeginAcquire"/>: freezes play (the game clock and the world's update are skipped in Main._Process, the
/// legacy camera rig stops), forgets a pending planets click, hides the 3D interface markers, sets the root viewport's
/// canvas cull mask to 0 (every 2D item — HUD, panels, labels, toasts, the feedback itself — is not drawn), clears the
/// floating informational 3D text's layer from the active camera (<see cref="Visual.CaptureLayers"/>) and buffers
/// input. Each change is pushed on a <see cref="CaptureRestore"/> with its undo.</item>
/// <item>The first <c>FramePostDraw</c> of a draw that began after that (<c>FramePreDraw</c> seen) reads the root viewport's
/// texture (output resolution, no window border), runs the restore — every step, even if one throws — and submits the job.
/// No frame within <see cref="FrameAcquireTimeout"/> (a minimised window draws nothing) fails the capture the same way.</item>
/// <item>The next frame replays the buffered input in order; a queued request of a burst begins only after one live
/// frame has been drawn, so a burst records successive moments, not one frame many times.</item>
/// <item>Every frame: the worker's outcomes go to the ledger, and its summary (only once nothing is outstanding) is shown.</item>
/// </list>
/// </para>
/// <para>
/// Safety for tests (SHOT-13): under <c>--test-shell=record</c> or any <c>--automate</c> run the clipboard is a
/// <see cref="RecordingImageClipboard"/> and Show in folder only records; an <c>--automate</c> run without a chosen folder saves
/// under <c>&lt;--out&gt;\screenshots</c> (Godot's user-data folder without <c>--out</c>). "Show in folder" uses this service's own shell, never the session's mock one (the
/// files are real even on sample data).
/// </para>
/// <para>
/// Closing (SHOT-12, A4 2026-11-29): the window's close with captures still being saved starts a frame-driven, bounded wait
/// (<see cref="StartClosingWait"/>, <see cref="ClosingFrame"/>, Core <see cref="ClosingDrain"/>) with a visible overlay and
/// "Close now"; requests still waiting for their frame are taken first (accepted captures are kept), then the worker
/// finishes the rest in its closing mode; the counts come from the ledger (Core <see cref="ClosingTally"/>). Other quits keep the synchronous
/// <see cref="ScreenshotWorker.ShutdownDrain"/>.
/// </para>
/// Preserve: music is never paused (nothing here touches audio; SkyAudio has its own thread); the freeze lasts one draw;
/// every accepted request ends in exactly one ledger outcome; nothing here waits on the disk or the clipboard except the
/// bounded drains when closing; nothing says a picture was saved unless the worker's outcome does.
/// </summary>
public partial class Main
{
    /// <summary>A capture whose clean frame has not been drawn after this long (Stopwatch time) fails and everything is put back.
    /// 1 s is dozens of frames at any usable rate; only a window that draws nothing (minimised, hidden) reaches it.</summary>
    private static readonly TimeSpan FrameAcquireTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Process frames between the end of one acquisition and the start of the next in a burst: 2 lets the frame in
    /// between be drawn live (the restore's frame), so each picture of a burst is its own moment and play visibly resumes.</summary>
    private const int BurstSpacingFrames = 2;

    private readonly CaptureLedger _shots = new();
    private ScreenshotWorker? _shotWorker;
    private IImageClipboard _shotClipboard = new UnsupportedImageClipboard();
    private IShellActions _shotShell = new MockShellActions();

    /// <summary>A test run's output folder (<c>--automate</c>): its captures default to &lt;out&gt;\screenshots; null for a person's run.</summary>
    private string? _shotAutomationOut;

    /// <summary>Accepted requests waiting for their frame, oldest first.</summary>
    private readonly Queue<long> _shotQueue = new();

    /// <summary>The capture holding the frame still (0: none), and whether it is frozen now.</summary>
    private long _shotAcquiring;
    private bool _shotFrozen;
    private bool _shotSawPreDraw;
    private CaptureRestore? _shotRestore;
    private readonly Stopwatch _shotSince = new();

    /// <summary>Counts Main._Process calls; with <see cref="_shotEndedAtTick"/> it spaces a burst (<see cref="BurstSpacingFrames"/>).</summary>
    private long _shotTick;
    private long _shotEndedAtTick = long.MinValue / 2;

    /// <summary>Input that arrived while frozen (replayed in order after the restore), and the batch waiting to be replayed.</summary>
    private readonly List<InputEvent> _shotBuffered = [];
    private readonly List<InputEvent> _shotReplay = [];

    /// <summary>The screenshot folder chooser is open (native or Godot's): captures are refused and the scene is modal meanwhile.</summary>
    private bool _shotChooserOpen;
    private FileDialog? _shotDialog;

    /// <summary>The destination the last saved capture really used (it differs from the resolved one after a fallback).</summary>
    private ScreenshotDestination? _shotLastUsed;

    /// <summary>The frame-signal handlers, made once (SetupScreenshots) so the same delegates are connected and disconnected.</summary>
    private Action _shotPreDraw = () => { }, _shotPostDraw = () => { };

    // Probe state (the state file's "screenshot" object, SHOT-13).
    public string? LastScreenshotPath { get; private set; }
    public double LastScreenshotFreezeMs { get; private set; }
    public Vector2I LastScreenshotSize { get; private set; }
    public int ScreenshotRequests { get; private set; }
    public int ScreenshotDroppedInputs { get; private set; }
    public int ScreenshotReplayedInputs { get; private set; }
    private uint _shotCullMaskAtAcquire = uint.MaxValue;
    private int _shotMarkersHidden, _shotEmbeddedVisible;
    private string _shotEmbeddedNames = "";
    private int _shotRestoreFailures;

    /// <summary>The last acquisition cleared the info text layer from the camera (A3), and the camera still had it cleared when the frame was read.</summary>
    private bool _shotInfoTextHidden, _shotInfoTextHiddenAtRead;

    /// <summary>The last capture's frame was read with floating informational 3D text culled (probes, A3).</summary>
    public bool ScreenshotInfoTextHidden => _shotInfoTextHidden && _shotInfoTextHiddenAtRead;
    private string? _shotLastAcquireError;

    /// <summary>A capture holds the frame still now (Main._Process skips the world; input is buffered).</summary>
    public bool ScreenshotFrozen => _shotFrozen;

    /// <summary>Input held for the replay now (probes, SHOT-03: read at the clean frame, while still frozen).</summary>
    public int ScreenshotBufferedInputs => _shotBuffered.Count;

    /// <summary>The last replayed batch, described in order ("key W down", "mouse Right up"; probes, SHOT-03).</summary>
    public IReadOnlyList<string> ScreenshotLastReplay => _shotLastReplay;

    private readonly List<string> _shotLastReplay = [];

    /// <summary>What the last acquisition saw (probes, SHOT-02): the root viewport's canvas cull mask when its frame was
    /// read (0: no 2D drawn; <see cref="uint.MaxValue"/> before the first), the 3D markers it hid, and the embedded windows open.</summary>
    public uint ScreenshotCullMaskAtAcquire => _shotCullMaskAtAcquire;
    public int ScreenshotMarkersHidden => _shotMarkersHidden;
    public int ScreenshotEmbeddedAtAcquire => _shotEmbeddedVisible;

    /// <summary>Restore steps that threw, over the run (probes: must stay 0).</summary>
    public int ScreenshotRestoreFailures => _shotRestoreFailures;

    /// <summary>
    /// Probe hook (SHOT-03 evidence, planets-screenshot): raised on the main thread with the capture's sequence when its
    /// freeze has begun (false: the request's frame, after every hide) and when its clean frame has been read (true:
    /// still frozen, before the restore), so a probe can compare the world at the two moments. Nothing in the app listens.
    /// </summary>
    public event Action<long, bool>? ScreenshotProbePhase;

    /// <summary>The ledger's totals and state, read-only use (probes).</summary>
    public CaptureLedger ScreenshotLedger => _shots;

    /// <summary>What the recording clipboard received (probes; null with the real clipboard).</summary>
    public RecordingImageClipboard? ScreenshotClipboardRecord => _shotClipboard as RecordingImageClipboard;

    /// <summary>What Show in folder / Show folder asked the recording shell (probes; empty with the real shell).</summary>
    public IReadOnlyList<string> ScreenshotShellLog => (_shotShell as RecordingShellActions)?.Log ?? [];

    public bool ScreenshotFeedbackVisible => _hud.CaptureFeedbackVisible;
    public string ScreenshotFeedbackText => _hud.CaptureFeedbackText;

    /// <summary>Where the next capture goes, as resolved now (the preference, the OS Pictures folder, or a test run's output).</summary>
    public ScreenshotDestination ScreenshotDestination =>
        ScreenshotDestination.Resolve(_prefs.ScreenshotFolder, ScreenshotDestination.OsPictures, ScreenshotDestination.OsLocalAppData, _shotAutomationOut);

    /// <summary>Probe setup: chooses (or with null, clears) the screenshot folder, as Choose folder… or Use default would.</summary>
    public void SetScreenshotFolderForProbe(string? folder) => SetPreferences(_prefs with { ScreenshotFolder = folder });

    /// <summary>
    /// Start-up, after the scene and before the preferences (which show the destination): picks the clipboard and shell
    /// (recording under test, SHOT-13) and wires the HUD's screenshot intents.
    /// </summary>
    private void SetupScreenshots(CommandLine args)
    {
        var record = args.TestShellRecord || args.Automation != null;
        _shotAutomationOut = args.Automation != null ? args.OutputDirectory ?? OS.GetUserDataDir() : null;
        _shotClipboard = record ? new RecordingImageClipboard()
            : OperatingSystem.IsWindows() ? new WindowsImageClipboard()
            : new UnsupportedImageClipboard();
        // Its own, wider record rule (any --automate run records too); the recorder reports the OS shell's capabilities.
        var osShell = AppPlatform.Services.OsShell(ConsoleLaunch.InJob); // outside the console's job: PLANET-89
        _shotShell = record ? new RecordingShellActions(osShell.Capabilities) : osShell;
        _shotPreDraw = OnShotPreDraw;
        _shotPostDraw = OnShotPostDraw;
        _hud.ScreenshotRequested += () => RequestScreenshot("button");
        _hud.CaptureRevealRequested += path => ReportShell(_shotShell.RevealInExplorer(path));
        _hud.ScreenshotFolderChooseRequested += ChooseScreenshotFolder;
        _hud.ScreenshotFolderShowRequested += ShowScreenshotFolder;
        _hud.CloseNowRequested += () => CloseNow("Close now");
    }

    /// <summary>
    /// The F12 press, from <see cref="_Input"/> before the GUI (true when it was F12: done with). A press that reaches the GUI
    /// while a tooltip is up — the camera button's own, say — is spent dismissing it (AD-68, as for Esc), so the key is taken here;
    /// the ownership table still decides first (<see cref="PanelOwnsKey"/>: the viewer, a confirmation and the welcome keep
    /// it), exactly as it would in <see cref="_UnhandledInput"/>. A probe's inert shortcuts are left for _UnhandledInput to log.
    /// </summary>
    private bool ScreenshotKeyBeforeGui(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k || !k.IsAction(InputBindings.Screenshot, exactMatch: true)) return false;
        if (_experience == Experience.Planets && ProbeShortcutsInert) return false; // instrument (PLANET-69): log, do not act
        if (PanelOwnsKey(e)) return true;
        if (_experience == Experience.Planets) NoteUnhandledKey(k); // it reached the game's shortcuts, as before
        return ScreenshotKey(e);
    }

    /// <summary>The F12 press after panel ownership (true when it was F12: consumed); also <see cref="_UnhandledInput"/>'s fallback.</summary>
    private bool ScreenshotKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k || !k.IsAction(InputBindings.Screenshot, exactMatch: true)) return false;
        GetViewport().SetInputAsHandled();
        if (k.Echo) return true; // holding F12 takes one picture; a burst is repeated presses
        ShortcutCommandCount++;
        if (CommandActs(PlayContextNow, GameCommand.Screenshot)) RequestScreenshot("key");
        return true;
    }

    /// <summary>Why a capture cannot be taken now (said in the feedback), or null.</summary>
    private string? ScreenshotRefusal()
    {
        if (_closing) return "FileScape is closing";
        if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized) return "the window is minimised";
        if (_welcomeOpen) return "the welcome is open";
        if (_confirm?.Visible == true) return "a question is waiting for an answer";
        if (_shotChooserOpen || _shotDialog?.Visible == true || _folderDialog?.Visible == true) return "a folder chooser is open";
        if (_experience == Experience.Planets && _planets.ViewerOpen) return "the picture viewer is open";
        return null;
    }

    /// <summary>
    /// A capture request (F12, the camera button, a probe; main thread). True when accepted. Accepted: earlier feedback is hidden
    /// now and, if no capture holds the frame, this one begins at once so the next draw is its clean frame.
    /// </summary>
    public bool RequestScreenshot(string via)
    {
        ScreenshotRequests++;
        if (ScreenshotRefusal() is { } why)
        {
            _shots.NotTaken(why);
            GD.Print($"[screenshot] not taken ({via}): {why}");
            return false;
        }

        if (_shots.TryAccept(out var seq) != AcceptResult.Accepted)
        {
            GD.Print($"[screenshot] not taken ({via}): {CaptureLedger.BusyReason} ({_shots.Outstanding} unfinished)");
            return false;
        }

        if (_shots.TakeHide()) _hud.HideCaptureFeedback(); // SHOT-09: before this capture's frame
        _shotQueue.Enqueue(seq);
        if (!_shotFrozen && _shotTick - _shotEndedAtTick >= BurstSpacingFrames) BeginAcquire();
        return true;
    }

    /// <summary>Per frame, first in Main._Process (main thread): replay, the frame timeout, outcomes and feedback, the next of a burst.</summary>
    private void ScreenshotFrame()
    {
        _shotTick++;
        if (!_shotFrozen && _shotReplay.Count > 0) ReplayCaptureInput();
        if (_shotFrozen && _shotSince.Elapsed > FrameAcquireTimeout) EndAcquire(null, 0, 0, "the window wasn't drawn (is it minimised or hidden?)");
        while (_shotWorker != null && _shotWorker.TryTakeOutcome(out var o)) Completed(o);
        if (_shots.TakeFeedback() is { } f) _hud.ShowCaptureFeedback(f);
        if (!_shotFrozen && _shotQueue.Count > 0 && _shotTick - _shotEndedAtTick >= BurstSpacingFrames) BeginAcquire();
    }

    /// <summary>A finished save and copy: counted by the ledger; the Settings line follows a fallback that was really used.</summary>
    private void Completed(CaptureOutcome o)
    {
        _shots.Completed(o);
        if (o.SavedPath != null)
        {
            LastScreenshotPath = o.SavedPath;
            _shotLastUsed = o.UsedDestination;
            _hud.SetScreenshotDestination(ShownScreenshotDestination());
        }

        GD.Print($"[screenshot] #{o.Sequence} {o.Width}x{o.Height} {(o.SavedPath != null ? "saved " + o.SavedPath : "not saved: " + o.SaveError)}; {(o.Copied ? "copied" : "not copied: " + o.CopyError)} ({o.Work.TotalMilliseconds:0} ms off the main thread)");
    }

    /// <summary>The destination for Settings: the resolved one, or the fallback the default really used last time.</summary>
    private ScreenshotDestination ShownScreenshotDestination()
    {
        var d = ScreenshotDestination;
        return _shotLastUsed is { Source: DestinationSource.Fallback } used && d.Source == DestinationSource.Default && !d.ForTestRun ? used : d;
    }

    /// <summary>The 3D nodes that are interface, not scenery (AD-100): the maps' highlights, Places' "you are here", the planets' markers.</summary>
    private IEnumerable<Node3D> CaptureMarkers()
    {
        yield return _selectionBox;
        yield return _hoverBox;
        yield return _beam; // the selection's light column (its spot light stays: it is lighting)
        yield return _hereRing;
        yield return _hereLabel;
        if (_experience != Experience.Planets) yield break;
        foreach (var m in _planets.CaptureHiddenMarkers()) yield return m;
    }

    /// <summary>Freezes play and hides the interface for the oldest queued capture (see the class summary, step 2).</summary>
    private void BeginAcquire()
    {
        var seq = _shotQueue.Dequeue();
        _shotAcquiring = seq;
        _shots.AcquireStarted(seq);
        _shotSince.Restart();
        _shotSawPreDraw = false;
        _shotMarkersHidden = 0;
        var r = _shotRestore = new CaptureRestore();
        try
        {
            _shotFrozen = true;
            r.Push("freeze", () => _shotFrozen = false);
            r.Push("input", () =>
            {
                _shotReplay.AddRange(_shotBuffered);
                _shotBuffered.Clear();
            });
            if (_rig.IsProcessing())
            {
                _rig.SetProcess(false);
                r.Push("camera rig", () => _rig.SetProcess(true));
            }

            if (_experience == Experience.Planets) _planets.CancelPendingClick();
            foreach (var m in CaptureMarkers())
            {
                if (!IsInstanceValid(m) || !m.Visible) continue;
                m.Visible = false;
                _shotMarkersHidden++;
                var node = m;
                r.Push("marker " + node.Name, () => { if (IsInstanceValid(node)) node.Visible = true; });
            }

            var vp = GetViewport();
            var mask = vp.CanvasCullMask;
            vp.CanvasCullMask = 0; // AD-100: every CanvasItem is interface; one switch, no visibility or focus side effects
            r.Push("canvas cull mask", () => vp.CanvasCullMask = mask);
            // A3: floating informational 3D text (grove names, Places' annotations) is on its own render layer; the active
            // camera skips it for this frame. One switch, as for the canvas: the labels' own visibility is never touched.
            _shotInfoTextHidden = false;
            if (vp.GetCamera3D() is { } cam && IsInstanceValid(cam))
            {
                var cull = cam.CullMask;
                cam.CullMask = cull & ~Visual.CaptureLayers.InfoText;
                _shotInfoTextHidden = true;
                r.Push("info text layer", () => { if (IsInstanceValid(cam)) cam.CullMask = cull; });
            }
            RenderingServer.FramePreDraw += _shotPreDraw;
            RenderingServer.FramePostDraw += _shotPostDraw;
            r.Push("frame signals", () =>
            {
                RenderingServer.FramePreDraw -= _shotPreDraw;
                RenderingServer.FramePostDraw -= _shotPostDraw;
            });
        }
        catch (Exception e)
        {
            EndAcquire(null, 0, 0, "the view couldn't be prepared (" + e.Message + ")");
            return;
        }

        ScreenshotProbePhase?.Invoke(seq, false);
    }

    private void OnShotPreDraw()
    {
        if (_shotFrozen) _shotSawPreDraw = true;
    }

    /// <summary>After a draw (step 3): the first draw that began after the hide is the clean frame; read it on the main thread.</summary>
    private void OnShotPostDraw()
    {
        if (!_shotFrozen || !_shotSawPreDraw) return;
        if (OS.GetThreadCallerId() != OS.GetMainThreadId())
        {
            // A threaded renderer would emit this off the main thread; read on the main thread after it instead.
            Callable.From(OnShotPostDraw).CallDeferred();
            return;
        }

        byte[]? rgba = null;
        int w = 0, h = 0;
        string? error = null;
        try
        {
            var vp = GetViewport();
            _shotCullMaskAtAcquire = vp.CanvasCullMask;
            _shotInfoTextHiddenAtRead = vp.GetCamera3D() is { } cam && (cam.CullMask & Visual.CaptureLayers.InfoText) == 0;
            _shotEmbeddedVisible = 0;
            var names = new List<string>();
            foreach (var win in vp.GetEmbeddedSubwindows())
            {
                if (!win.Visible) continue;
                _shotEmbeddedVisible++;
                names.Add(win.GetClass());
            }

            _shotEmbeddedNames = string.Join(" ", names);
            using var img = vp.GetTexture().GetImage(); // disposed at once: a 4K frame's native copy is 33 MB the GC cannot see
            if (img == null || img.IsEmpty())
            {
                error = "the frame couldn't be read";
            }
            else
            {
                if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
                rgba = img.GetData();
                w = img.GetWidth();
                h = img.GetHeight();
            }
        }
        catch (Exception e)
        {
            error = "the frame couldn't be read (" + e.Message + ")";
        }

        ScreenshotProbePhase?.Invoke(_shotAcquiring, true);
        EndAcquire(rgba, w, h, error);
    }

    /// <summary>Puts everything back (every step, whatever fails), then hands the pixels to the worker or records the failure.</summary>
    private void EndAcquire(byte[]? rgba, int width, int height, string? error)
    {
        var seq = _shotAcquiring;
        if (seq == 0) return;
        _shotAcquiring = 0;
        var failures = _shotRestore?.Run() ?? [];
        _shotRestore = null;
        _shotFrozen = false; // the restore's first push did this; again in case the push itself never happened
        _shotEndedAtTick = _shotTick;
        LastScreenshotFreezeMs = _shotSince.Elapsed.TotalMilliseconds;
        _shotRestoreFailures += failures.Count;
        foreach (var f in failures) GD.PrintErr($"[screenshot] restore step failed: {f}");
        _shotLastAcquireError = error;
        if (rgba == null)
        {
            _shots.AcquireFailed(seq, error ?? "the frame couldn't be read");
            GD.PrintErr($"[screenshot] #{seq} not taken: {error}");
            return;
        }

        LastScreenshotSize = new Vector2I(width, height);
        _shotWorker ??= new ScreenshotWorker(_shotClipboard, ScreenshotDestination.OsLocalAppData);
        var job = new CaptureJob(seq, rgba, width, height, DateTime.Now, ScreenshotDestination);
        if (_shotWorker.Submit(job)) _shots.AcquireSucceeded(seq);
        else _shots.AcquireFailed(seq, "FileScape is closing");
        GD.Print($"[screenshot] #{seq} {width}x{height} acquired, frozen {LastScreenshotFreezeMs:0.0} ms, {_shotMarkersHidden} markers hidden, {_shotEmbeddedVisible} embedded windows open{(_shotEmbeddedVisible > 0 ? " (" + _shotEmbeddedNames + ")" : "")}");
    }

    /// <summary>
    /// Main._Input's first step while frozen (step 5): F12 is a new request (queued), repeats are dropped, everything else is
    /// buffered (Core <see cref="CaptureInputPolicy"/>: releases always) and kept from the GUI and the world until the replay.
    /// After the freeze and before the replay has run (the next frame's events are dispatched before its _Process), a live
    /// event queues behind the buffered ones, so the order is kept: a W released in the next frame must not reach the
    /// walker before the replayed W press, or W would stay held (review, 2026-11-29).
    /// </summary>
    private bool FrozenInput(InputEvent e)
    {
        if (!_shotFrozen)
        {
            if (_shotReplay.Count == 0) return false;
            GetViewport().SetInputAsHandled();
            if (CaptureInputPolicy.Keep(KindOf(e), _shotReplay.Count)) _shotReplay.Add(e);
            else ScreenshotDroppedInputs++;
            return true;
        }

        GetViewport().SetInputAsHandled();
        if (e is InputEventKey { Pressed: true } k && k.IsAction(InputBindings.Screenshot, exactMatch: true))
        {
            if (!k.Echo) RequestScreenshot("key");
            return true;
        }

        if (CaptureInputPolicy.Keep(KindOf(e), _shotBuffered.Count)) _shotBuffered.Add(e);
        else ScreenshotDroppedInputs++;
        return true;
    }

    private static BufferedInputKind KindOf(InputEvent e) => e switch
    {
        InputEventKey { Echo: true } => BufferedInputKind.KeyEcho,
        InputEventKey { Pressed: true } => BufferedInputKind.KeyPress,
        InputEventKey => BufferedInputKind.KeyRelease,
        InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight } => BufferedInputKind.Wheel,
        InputEventMouseButton { Pressed: true } => BufferedInputKind.MouseButton,
        InputEventMouseButton => BufferedInputKind.MouseRelease,
        InputEventMouseMotion => BufferedInputKind.MouseMotion,
        _ => BufferedInputKind.Other,
    };

    /// <summary>
    /// Focus left the window (Main._Notification, beside ReleaseAllInput): the presses and motion held for the replay are
    /// dropped, or the replay would press a key whose release went to another window and it would stay held. Releases stay:
    /// they end drags and are harmless for keys already released.
    /// </summary>
    private void ForgetCaptureInputPresses()
    {
        static bool Forget(InputEvent e) => e is InputEventMouseMotion || e is InputEventKey { Pressed: true } || e is InputEventMouseButton { Pressed: true };
        ScreenshotDroppedInputs += _shotBuffered.RemoveAll(Forget) + _shotReplay.RemoveAll(Forget);
    }

    /// <summary>The input held during the freeze, in its order, through the whole pipeline again (_Input, the GUI, _UnhandledInput).</summary>
    private void ReplayCaptureInput()
    {
        var batch = _shotReplay.ToArray();
        _shotReplay.Clear();
        _shotLastReplay.Clear();
        var vp = GetViewport();
        foreach (var e in batch)
        {
            if (_closing) break;
            vp.PushInput(e, inLocalCoords: true); // the events were already in the root viewport's coordinates
            ScreenshotReplayedInputs++;
            _shotLastReplay.Add(Describe(e));
        }

        static string Describe(InputEvent e) => e switch
        {
            InputEventKey k => $"key {k.Keycode} {(k.Pressed ? "down" : "up")}",
            InputEventMouseButton b => $"mouse {b.ButtonIndex} {(b.Pressed ? "down" : "up")}",
            _ => e.GetType().Name,
        };
    }

    /// <summary>
    /// SHOT-12, for every quit but the window's close (<see cref="ShutdownScreenshots"/>), and when the closing wait stops:
    /// a capture holding the frame is put back, queued requests end as not taken (they have no pixels yet) and no buffered
    /// input is replayed. Whatever the worker already holds is accepted work, finished by the closing wait or the bounded drain.
    /// </summary>
    private void StopCapturing()
    {
        if (_shotAcquiring != 0) EndAcquire(null, 0, 0, "FileScape is closing");
        while (_shotQueue.TryDequeue(out var seq)) _shots.AcquireFailed(seq, "FileScape is closing");
        _shotReplay.Clear();
    }

    /// <summary>
    /// SHOT-12 for every quit but the window's close (a probe's or automation's quit, the tree going away): the worker gets
    /// <see cref="ScreenshotWorker.ShutdownDrain"/> to finish, synchronously; after that the process exits anyway (at most a
    /// .partial is left).
    /// </summary>
    private void ShutdownScreenshots()
    {
        StopCapturing();
        if (_shotWorker == null) return;
        var pending = _shotWorker.Pending;
        var sw = Stopwatch.StartNew();
        var drained = _shotWorker.Drain(ScreenshotWorker.ShutdownDrain);
        if (pending > 0 || !drained) GD.Print($"[exit] screenshots: {pending} pending, {(drained ? "all finished" : "not all finished")} in {sw.Elapsed.TotalMilliseconds:0} ms");
    }

    // ---------------------------------------------------------------- closing while captures are saved (A4)

    /// <summary>The closing wait (null: none): its policy, its counts (from the ledger, Core <see cref="ClosingTally"/>) and its clock.</summary>
    private ClosingDrain? _closingWait;
    private ClosingTally? _closingTally;
    private readonly Stopwatch _closingClock = new();

    /// <summary>When the wait ran out: the moment the overlay's last message has been up long enough to read, then FileScape quits.</summary>
    private TimeSpan? _closingQuitAt;
    private string _closingEndReason = "";

    /// <summary>How long the "not saved in time" message stays before FileScape quits, seconds (1 s: long enough to see, short
    /// enough not to read as a second wait).</summary>
    private static readonly TimeSpan ClosingMessageTime = TimeSpan.FromSeconds(1);

    /// <summary>After the wait stops (Close now, a second close, the deadline), how long a save already writing gets to finish
    /// before the process exits under it (0.25 s: a flush in progress usually completes; a stalled one is abandoned).</summary>
    private static readonly TimeSpan ClosingFinalDrain = TimeSpan.FromMilliseconds(250);

    /// <summary>The closing wait is running (probes, the state file).</summary>
    public bool ClosingWaitActive => _closingWait != null;

    /// <summary>The captures the closing wait was for, counted at the close (probes; 0 before a wait).</summary>
    public int ClosingPendingAtClose { get; private set; }

    /// <summary>
    /// The window's close request with captures accepted and unfinished (from BeginShutdown, main thread): instead of a
    /// blocking drain, the frame loop keeps drawing an overlay until they are finished, the deadline or a stall (Core
    /// <see cref="ClosingDrain"/>), "Close now" or a second close. Requests still waiting for their frame are taken during
    /// the wait (<see cref="ClosingCaptures"/>: they were accepted, so they are kept), then the worker switches to its
    /// closing mode. False when nothing is unfinished (the caller quits at once).
    /// <para>
    /// The counts come from the ledger (<see cref="ClosingTally"/>), after the outcomes already queued have been read: the
    /// worker's Pending drops before its outcome is queued, so counting from it once mixed up captures finished before
    /// the close with those finished during the wait (A4 review, 2026-11-29).
    /// </para>
    /// </summary>
    private bool StartClosingWait()
    {
        TakeQueuedOutcomes();
        if (_shots.Outstanding == 0) return false;
        _closingClock.Restart();
        _closingTally = new ClosingTally(_shots);
        ClosingPendingAtClose = _closingTally.PendingAtClose;
        _closingWait = new ClosingDrain(_closingTally.PendingAtClose, TimeSpan.Zero);
        var toTake = _shotQueue.Count + (_shotAcquiring != 0 ? 1 : 0);
        BeginWorkerClosingOnceTaken();
        _hud.HideCaptureFeedback();
        _hud.ShowClosing(ClosingWaitText(_closingTally.PendingAtClose), offerCloseNow: true);
        GD.Print($"[exit] waiting for {_closingTally.PendingAtClose} screenshot(s) being saved{(toTake > 0 ? $", {toTake} of them still to be taken" : "")} (at most {_closingWait.Deadline.TotalSeconds:0.#} s)");
        return true;
    }

    private static string ClosingWaitText(int pending) =>
        $"Saving {pending} screenshot{(pending == 1 ? "" : "s")}… FileScape closes when {(pending == 1 ? "it's" : "they're")} saved.";

    /// <summary>One frame of the closing wait (Main._Process while closing): outcomes, the captures still to take, the overlay, and the quit when it is time.</summary>
    private void ClosingFrame()
    {
        if (_closingWait == null || _closingTally == null) return;
        TakeQueuedOutcomes();
        var now = _closingClock.Elapsed;
        if (_closingQuitAt is { } at)
        {
            _hud.ShowClosing(ClosingTimedOutText(), offerCloseNow: false); // a save still writing may have finished meanwhile
            if (now >= at) FinishClose(_closingEndReason);
            return;
        }

        ClosingCaptures();
        var step = _closingWait.Step(now, _closingTally.Pending, _closingTally.Finished);
        switch (step)
        {
            case ClosingStep.AllFinished:
                FinishClose("all finished");
                return;
            case ClosingStep.TimedOut or ClosingStep.Stalled:
                _closingEndReason = step == ClosingStep.Stalled
                    ? $"no progress for {ClosingDrain.StallBound.TotalSeconds:0} s"
                    : $"closing timed out after {now.TotalSeconds:0.0} s";
                StopCapturing(); // requests still waiting for their frame end as not taken
                _shotWorker?.CancelUnstarted(); // what has not begun saving now ends without a file
                _closingQuitAt = now + ClosingMessageTime;
                _hud.ShowClosing(ClosingTimedOutText(), offerCloseNow: false);
                return;
            default:
                _hud.ShowClosing(ClosingWaitText(_closingTally.Pending), offerCloseNow: true);
                return;
        }
    }

    /// <summary>
    /// The closing wait's share of <see cref="ScreenshotFrame"/>: accepted requests still waiting for their frame are taken
    /// as during play (one at a time, <see cref="BurstSpacingFrames"/> apart, the same frame timeout), from the world as
    /// it stands (closing has stopped its updates); the canvas cull mask leaves the overlay out of them. No input is
    /// replayed: nothing acts once closing has begun.
    /// </summary>
    private void ClosingCaptures()
    {
        _shotTick++;
        _shotReplay.Clear();
        if (_shotFrozen && _shotSince.Elapsed > FrameAcquireTimeout) EndAcquire(null, 0, 0, "the window wasn't drawn (is it minimised or hidden?)");
        if (!_shotFrozen && _shotQueue.Count > 0 && _shotTick - _shotEndedAtTick >= BurstSpacingFrames) BeginAcquire();
        BeginWorkerClosingOnceTaken();
    }

    /// <summary>Once every accepted request has its frame, the worker stops accepting and finishes the rest in its closing mode.</summary>
    private void BeginWorkerClosingOnceTaken()
    {
        if (_shotAcquiring == 0 && _shotQueue.Count == 0 && _shotWorker is { Closing: false } worker) worker.BeginClosing();
    }

    /// <summary>The message once the wait has run out: counts from the outcomes only, so it never claims a file was saved.</summary>
    private string ClosingTimedOutText()
    {
        var saved = _closingTally?.Saved ?? 0;
        var notSaved = _closingTally?.NotSaved() ?? 0;
        return $"{saved} saved. {notSaved} screenshot{(notSaved == 1 ? "" : "s")} couldn't be saved before closing.";
    }

    /// <summary>The worker's finished captures, to the ledger (the closing counts read them there).</summary>
    private void TakeQueuedOutcomes()
    {
        while (_shotWorker != null && _shotWorker.TryTakeOutcome(out var o)) Completed(o);
    }

    /// <summary>"Close now" on the overlay, or the window's close requested again: stop waiting and quit.</summary>
    private void CloseNow(string why) => FinishClose(why);

    /// <summary>
    /// Ends the closing wait: requests still without a frame end as not taken, a save already writing gets
    /// <see cref="ClosingFinalDrain"/> (or, with <paramref name="drain"/>, the full <see cref="ScreenshotWorker.ShutdownDrain"/>),
    /// then whatever has not begun saving is cancelled, so the log is truthful — saved, not saved, and at most one still
    /// being written (<see cref="ScreenshotWorker.SaveInProgress"/>; the rest will end without a file) — then the exit is
    /// reported once and the tree quits.
    /// </summary>
    private void FinishClose(string how, TimeSpan? drain = null, bool quit = true)
    {
        if (_closingWait == null || _closingTally == null) return;
        StopCapturing();
        var worker = _shotWorker;
        if (worker is { Pending: > 0 }) worker.Drain(drain ?? ClosingFinalDrain);
        worker?.CancelUnstarted(); // the process exits next: nothing may begin a file it cannot finish
        TakeQueuedOutcomes();
        var t = _closingTally;
        var writing = t.Pending > 0 && worker?.SaveInProgress == true ? 1 : 0;
        GD.Print($"[exit] screenshots: {t.Saved} saved, {t.NotSaved(writing)} not saved{(writing > 0 ? ", 1 still being written (at most a .partial is left)" : "")} ({how}, {_closingClock.Elapsed.TotalMilliseconds:0} ms)");
        _closingWait = null;
        ReportExitOnce();
        if (!quit) return;
        if (ProbeQuitInstead is { } probe) probe(_exitCode); // planets-screenshot: the probe checks the close, then ends the run itself
        else GetTree().Quit(_exitCode);
    }

    /// <summary>
    /// Probe hook (planets-screenshot, A4): when set, the closing wait's quit calls this with the exit code instead of
    /// quitting, so the probe can check the close and write its log; the probe then quits as usual (the exit is already
    /// reported, so not twice). Nothing in the app sets it.
    /// </summary>
    public Action<int>? ProbeQuitInstead { get; set; }

    /// <summary>Requests waiting for their frame, and the worker's unfinished jobs (probes).</summary>
    public int ScreenshotQueued => _shotQueue.Count;

    public int ScreenshotWorkerPending => _shotWorker?.Pending ?? 0;

    /// <summary>The tree is going away during the closing wait (another quit): the ordinary synchronous bound, no second quit.</summary>
    private void FinishCloseOnPredelete() => FinishClose("quit during the closing wait", ScreenshotWorker.ShutdownDrain, quit: false);
    // ---------------------------------------------------------------- folder (Settings → Screenshots)

    private const string ShotChooserTitle = "Choose the folder for FileScape's screenshots";

    /// <summary>Choose folder…: the OS folder chooser where the display server has one, else Godot's; the pick is saved.</summary>
    private void ChooseScreenshotFolder()
    {
        if (_shotChooserOpen || _shotDialog?.Visible == true) return;
        ReleaseAllInput();
        var start = ShownScreenshotDestination().Folder;
        if (DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile))
        {
            _shotChooserOpen = true;
            var err = DisplayServer.FileDialogShow(ShotChooserTitle, start, "", false, DisplayServer.FileDialogMode.OpenDir, Array.Empty<string>(),
                Callable.From<bool, string[], int>((ok, paths, _) => Callable.From(() => ScreenshotFolderPicked(ok, paths)).CallDeferred()));
            if (err == Error.Ok) return;
            _shotChooserOpen = false;
            GD.PrintErr($"[screenshot] the native folder chooser did not open ({err}); using Godot's");
        }

        if (_shotDialog == null)
        {
            _shotDialog = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = false, Title = ShotChooserTitle, Exclusive = true };
            _shotDialog.DirSelected += p => ScreenshotFolderPicked(true, [p]);
            _shotDialog.Canceled += () => ScreenshotFolderPicked(false, []);
            _hud.UiRoot.AddChild(_shotDialog);
        }

        // Opens at the current folder, the chosen one included; only a folder on a share is not looked up first (an
        // unreachable share can hold Directory.Exists for many seconds on the main thread).
        if (start.Length > 0 && !OnNetwork(start) && System.IO.Directory.Exists(start)) _shotDialog.CurrentDir = start;
        _shotDialog.PopupFileDialog();
    }

    /// <summary>A UNC path or one on a mapped network drive (looking it up may wait on the network).</summary>
    private static bool OnNetwork(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return true;
        try
        {
            var root = System.IO.Path.GetPathRoot(path);
            return string.IsNullOrEmpty(root) || new System.IO.DriveInfo(root).DriveType == System.IO.DriveType.Network;
        }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException or UnauthorizedAccessException)
        {
            return true; // unknown: do not risk the wait
        }
    }

    /// <summary>The chooser closed (main thread): a picked folder becomes the saved preference; a cancel changes nothing.</summary>
    private void ScreenshotFolderPicked(bool ok, string[] paths)
    {
        _shotChooserOpen = false;
        if (ok && paths.Length > 0 && !string.IsNullOrWhiteSpace(paths[0]))
        {
            var folder = ScreenshotDestination.ChosenFolder(paths[0], System.IO.Path.DirectorySeparatorChar); // Godot answers C:/… on Windows
            // A failed save of the preferences must not hide behind a success: the choice then lasts only this session (SHOT-07).
            if (ApplyPreferences(_prefs with { ScreenshotFolder = folder }, save: true) is { } notSaved)
                _hud.Toast($"Screenshots will be saved in {folder} until FileScape closes: the choice could not be saved ({notSaved}).", new Color(1f, 0.8f, 0.5f), 10);
            else
                _hud.Toast($"Screenshots will be saved in {folder}", new Color(0.6f, 1f, 0.7f));
        }

        if (_hud.SettingsVisible) _hud.FocusSettings();
    }

    /// <summary>Show folder: opens where pictures go; the default folder is only made at the first capture, so say so if it is not there yet.</summary>
    private void ShowScreenshotFolder()
    {
        var d = ShownScreenshotDestination();
        if (d.Folder.Length == 0)
        {
            _hud.Toast("There is no folder for screenshots: " + d.Note, new Color(1f, 0.8f, 0.5f));
            return;
        }

        // Only the default and fallback (local folders) are checked here: a chosen folder may be a slow share, and the shell says if it is missing.
        if (d.Source != DestinationSource.Configured && !System.IO.Directory.Exists(d.Folder))
        {
            _hud.Toast($"{d.Folder} doesn't exist yet: FileScape creates it at your first screenshot.");
            return;
        }

        ReportShell(_shotShell.Open(d.Folder));
    }

    /// <summary>The state file's "screenshot" object (probes, SHOT-13): totals, the last capture, what the frame hid, the feedback,
    /// and where the feedback's and Settings' buttons are (window pixels: os-planets-probe.ps1 clicks them).</summary>
    private string StateJsonScreenshot()
    {
        var scale = GetWindow().ContentScaleFactor;
        string Px(Vector2 v) => FormattableString.Invariant($"[{v.X * scale:0},{v.Y * scale:0}]");
        string B(bool b) => b ? "true" : "false";
        var d = ShownScreenshotDestination();
        var win = DisplayServer.WindowGetSize();
        var vp = GetViewport().GetVisibleRect().Size;
        return FormattableString.Invariant(
            $"\"screenshot\":{{\"requests\":{ScreenshotRequests},\"accepted\":{_shots.Accepted},\"refused\":{_shots.Refused},\"saved\":{_shots.Saved},\"copied\":{_shots.Copied},\"failed\":{_shots.Failed},\"outstanding\":{_shots.Outstanding},\"queued\":{_shotQueue.Count},\"acquiring\":{_shotAcquiring},\"frozen\":{B(_shotFrozen)},\"workerPending\":{_shotWorker?.Pending ?? 0},") + FormattableString.Invariant(
            $"\"lastPath\":\"{JsonEscape(LastScreenshotPath ?? "")}\",\"lastFreezeMs\":{LastScreenshotFreezeMs:0.0},\"lastSize\":\"{LastScreenshotSize.X}x{LastScreenshotSize.Y}\",\"windowSize\":\"{win.X}x{win.Y}\",\"viewportSize\":\"{vp.X * scale:0}x{vp.Y * scale:0}\",\"lastError\":\"{JsonEscape(_shotLastAcquireError ?? "")}\",") + FormattableString.Invariant(
            $"\"cullMaskAtAcquire\":{(_shotCullMaskAtAcquire == uint.MaxValue ? -1 : _shotCullMaskAtAcquire)},\"markersHidden\":{_shotMarkersHidden},\"infoTextHidden\":{B(ScreenshotInfoTextHidden)},\"embeddedAtAcquire\":{_shotEmbeddedVisible},\"embeddedNames\":\"{JsonEscape(_shotEmbeddedNames)}\",\"restoreFailures\":{_shotRestoreFailures},\"droppedInputs\":{ScreenshotDroppedInputs},\"replayedInputs\":{ScreenshotReplayedInputs},") + FormattableString.Invariant(
            $"\"feedbackVisible\":{B(_hud.CaptureFeedbackVisible)},\"feedbackText\":\"{JsonEscape(_hud.CaptureFeedbackText)}\",\"feedbackRect\":[{_hud.CaptureFeedbackRect.Position.X * scale:0},{_hud.CaptureFeedbackRect.Position.Y * scale:0},{_hud.CaptureFeedbackRect.Size.X * scale:0},{_hud.CaptureFeedbackRect.Size.Y * scale:0}],\"reveal\":{Px(_hud.CaptureRevealRect.GetCenter())},\"button\":{Px(_hud.ScreenshotButtonRect.GetCenter())},\"buttonVisible\":{B(_hud.ScreenshotButtonVisible)},") + FormattableString.Invariant(
            $"\"destination\":\"{JsonEscape(d.Folder)}\",\"source\":\"{d.Source}{(d.ForTestRun ? "/test" : "")}\",\"destinationLine\":\"{JsonEscape(_hud.ScreenshotFolderText)}\",\"chooserOpen\":{B(_shotChooserOpen || _shotDialog?.Visible == true)},\"settingsOpen\":{B(_hud.SettingsVisible)},\"chooseButton\":{Px(_hud.ScreenshotChooseRect.GetCenter())},\"showFolderButton\":{Px(_hud.ScreenshotShowFolderRect.GetCenter())},\"clipboardLog\":\"{JsonEscape(ScreenshotClipboardRecord?.Describe() ?? "")}\",\"shellLog\":{ScreenshotShellLog.Count}}},");
    }
}
