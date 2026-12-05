using FileScape.Core.Capture;
using FileScape.Core.Planets;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App;

/// <summary>
/// planets-screenshot's polish steps (A2, A3, 2026-11-29), after the capture checks in PlanetsProbe.Screenshot.cs: the quick
/// controls strip on demand (Help's Show / Hide quick controls, its ×, Esc left alone, per-view text in the overview, absent
/// from a clean capture) and a grove's floating name label absent from a clean capture while shown on screen. Real key and
/// mouse events except the grove step's placement [direct] (a teleport beside a grove, as the telescope step does).
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>A2 (2026-11-29 desktop finding): the world's prompt box, or the overview's status line, ends above the
    /// on-demand strip instead of under it. A frame-old strip rectangle is allowed for by the 1-unit slack.</summary>
    private void CheckPromptAboveStrip(string where)
    {
        var prompt = P.PromptBoxRect;
        var strip = App.Hud.HintRect;
        Check(prompt.End.Y <= strip.Position.Y + 1, $"{where}: the prompt box ends above the quick controls strip (box bottom {prompt.End.Y:F0}, strip top {strip.Position.Y:F0})");
        var chip = P.DiscoveryPanelRect;
        if (chip.Size != Vector2.Zero)
            Check(chip.End.Y <= prompt.Position.Y + 1, $"{where}: the discovery chip stays above the prompt box (chip bottom {chip.End.Y:F0}, box top {prompt.Position.Y:F0})");
    }

    /// <summary>A2: the quick controls strip, from Help, through a capture and the overview, then hidden again two ways.</summary>
    private async Task QuickControlsStrip()
    {
        var hud = App.Hud;
        if (hud.HintVisible)
        {
            await Click(hud.HintCloseRect.GetCenter());
            await Frames(3);
            Check(!hud.HintVisible && hud.QuickControlsState == Ui.Hud.QuickControls.Off, $"the first-run strip's × hides it ({hud.QuickControlsState})");
        }

        await Key(Godot.Key.F1);
        await Frames(3);
        if (!Check(hud.HelpVisible && hud.QuickControlsButtonText == Ui.Hud.ShowQuickControlsText, $"F1: Help offers “{hud.QuickControlsButtonText}”")) return;
        await Shot("screenshot-help-quick-controls");
        await Click(hud.QuickControlsButtonRect.GetCenter());
        await Frames(4);
        Check(!hud.HelpVisible && hud.HintVisible && hud.QuickControlsState == Ui.Hud.QuickControls.OnDemand && hud.HintLabelText == Ui.Hud.PlanetsHintText,
            $"Show quick controls: Help closes and the Planets strip shows ({hud.QuickControlsState}: “{hud.HintLabelText}”)");
        await Shot("screenshot-quick-controls");

        await Key(Godot.Key.Escape);
        await Frames(3);
        Check(hud.HintVisible && hud.QuickControlsState == Ui.Hud.QuickControls.OnDemand, "Esc leaves the strip as it is (it is not a keyboard panel)");
        CheckPromptAboveStrip("on foot");

        var withUi = await GrabFrame(clean: false);
        var cleanRef = await GrabFrame(clean: true);
        var strip = hud.HintRect;
        var files = await CaptureByKey(CurrentShotFolder);
        Check(files.Count == 1 && hud.HintVisible, $"F12 with the quick controls shown: a picture ({files.Count}); the strip is back after it ({hud.HintVisible})");
        if (files.Count == 1) CheckClean("F12 with the quick controls", files[0], withUi, cleanRef, ("quick controls strip", strip));

        // The overview: the on-demand strip shows the overview's controls; its own top hint steps aside.
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen && !P.Busy, 10);
        await Seconds(1.0);
        if (Check(P.UniverseOpen, "T opens the overview"))
        {
            Check(hud.HintVisible && hud.HintLabelText == Planets.PlanetWorld.UniverseHintMarkup && !P.UniverseHintShown,
                $"in the overview the strip shows the overview's controls, and the overview's own hint does not show twice (top hint shown {P.UniverseHintShown})");
            CheckPromptAboveStrip("in the overview");
            await Shot("screenshot-quick-controls-overview");
            for (var i = 0; i < 3 && P.UniverseOpen; i++)
            {
                await Key(Godot.Key.Escape);
                await Until(() => !P.UniverseOpen && !P.Busy, 5);
            }

            await Until(() => !P.UniverseOpen && !P.Busy, 15);
            await Seconds(0.5);
        }

        Check(hud.HintVisible && hud.HintLabelText == Ui.Hud.PlanetsHintText, $"back on foot, the Planets strip again (“{hud.HintLabelText}”)");

        // Help covers it while up; Hide quick controls hides it.
        await Key(Godot.Key.F1);
        await Frames(3);
        Check(hud.HelpVisible && !hud.HintVisible && hud.QuickControlsButtonText == Ui.Hud.HideQuickControlsText, $"F1: Help covers the strip and offers “{hud.QuickControlsButtonText}”");
        await Click(hud.QuickControlsButtonRect.GetCenter());
        await Frames(4);
        Check(!hud.HelpVisible && !hud.HintVisible && hud.QuickControlsState == Ui.Hud.QuickControls.Off, $"Hide quick controls: Help closes, the strip stays hidden ({hud.QuickControlsState})");

        // Back once more, then the ×.
        await Key(Godot.Key.F1);
        await Frames(3);
        await Click(hud.QuickControlsButtonRect.GetCenter());
        await Frames(4);
        Check(hud.HintVisible, "Show quick controls brings it back again");
        await Click(hud.HintCloseRect.GetCenter());
        await Frames(3);
        Check(!hud.HintVisible && hud.QuickControlsState == Ui.Hud.QuickControls.Off, $"its × hides it ({hud.QuickControlsState})");
    }

    /// <summary>How far from a grove's sign the traveller is put, metres: inside the labels' visible range (2.5–16 m from the camera) with room for the camera behind.</summary>
    private const float GroveSignStandMetres = 5f;

    /// <summary>A3: a grove's name label in view is in the frame, and absent from the capture (against a frame drawn without it).</summary>
    private async Task GroveLabelCapture()
    {
        var c = P.Composition;
        var visual = P.CurrentVisual;
        if (!Check(c != null && visual != null && visual.InfoLabels.Count > 0, $"this world has grove name labels ({visual?.InfoLabels.Count ?? 0})")) return;
        var sign = c!.Signs.First(s => s.TargetId < 0);
        var r = c.Shape.Radius;
        var side = MathF.Abs(NVector3.Dot(sign.Direction, NVector3.UnitY)) > 0.9f ? NVector3.UnitX : NVector3.UnitY;
        var first = NVector3.Normalize(side - sign.Direction * NVector3.Dot(side, sign.Direction));
        var cam = App.GetViewport().GetCamera3D();
        var view = App.GetViewport().GetVisibleRect();
        // The label is told from what is behind it by its region's difference with and without the info text. The sky behind
        // it turns (AD-107: 12°/min), so a pale nebula can stand behind the white text: the sign is approached from up to four
        // sides and the first view where the label stands out is used (an instrument choice; the capture's own check is the same).
        Rect2? best = null;
        Image? withLabel = null, withoutLabel = null;
        var tried = new List<string>();
        for (var k = 0; k < 4; k++)
        {
            var away = NVector3.Transform(first, System.Numerics.Quaternion.CreateFromAxisAngle(sign.Direction, k * MathF.PI / 2));
            var start = PlanetFrame.Move(sign.Direction, away, GroveSignStandMetres, r);
            P.Walker.Teleport(c.Surface, start, sign.Direction - start); // [direct] beside the grove, facing its sign
            P.FaceCameraAlong(NVector3.Normalize(sign.Direction - start * NVector3.Dot(sign.Direction, start)));
            await Seconds(1.2);
            Rect2? here = null;
            var bestDistance = float.MaxValue;
            foreach (var label in visual!.InfoLabels)
            {
                if (!IsInstanceValid(label) || !label.IsVisibleInTree()) continue;
                var d = cam.GlobalPosition.DistanceTo(label.GlobalPosition);
                if (d < 4f || d > 14f || cam.IsPositionBehind(label.GlobalPosition)) continue; // fully faded in (begin 2.5 + 1.5 m fade; end 16 m)
                if (LabelRect(label, cam) is not { } rect || !view.Encloses(rect) || d >= bestDistance) continue;
                (here, bestDistance) = (rect, d);
            }

            if (here == null) { tried.Add("none in view"); continue; }
            var on = await GrabFrame(clean: true);
            var off = await GrabFrame(clean: true, noInfoText: true);
            var stands = RegionDiff(on, off, PixelRect(here.Value, on));
            tried.Add(F($"{stands:0.0}"));
            (best, withLabel, withoutLabel) = (here, on, off);
            if (stands > ShotDifferentLabelRegion) break;
        }

        Log($"grove label: views tried from the sign's sides, the label's difference from its background: {string.Join(", ", tried)}");
        if (!Check(best != null, F($"a grove's name label is in view, 4–14 m away ({visual!.InfoLabels.Count} labels)"))) return;
        await Shot("screenshot-grove-label-with-interface");
        withLabel = await GrabFrame(clean: true); // again, just before the capture (as before: the sky moves on meanwhile)
        withoutLabel = await GrabFrame(clean: true, noInfoText: true);
        var files = await CaptureByKey(CurrentShotFolder);
        Check(files.Count == 1 && App.ScreenshotInfoTextHidden, $"F12 beside a grove: a picture ({files.Count}), read with the info text layer culled (infoTextHidden {App.ScreenshotInfoTextHidden})");
        Check(IsInstanceValid(cam) && (cam.CullMask & Visual.CaptureLayers.InfoText) != 0, "the camera draws the labels again after the capture");
        if (files.Count == 1)
        {
            Log($"grove label capture: {files[0]}");
            CheckClean("F12 beside a grove", files[0], withLabel!, withoutLabel!, ShotDifferentLabelRegion, ("grove name label", best!.Value));
        }
    }

    /// <summary>
    /// A4: the window's close in the same frame as a burst of four captures [direct: four requests in one frame, then the
    /// close request as the window manager sends it], so three of them are still waiting for their frame and none has been
    /// saved: the close must wait (the check fails if nothing was pending, A4 review 2026-11-29), visibly ("Saving 4
    /// screenshots…"), take the waiting ones, and quit once all are saved; every accepted capture is a file, nothing
    /// partial is left, the quit is asked for once with exit code 0 and the exit reported. The app's quit is replaced by a
    /// probe hook so the log is written; this is the run's last step (FileScape is closing afterwards). Not covered here:
    /// "Close now", a second close, the timeout or stall message (one close per run; the policy is Core's ClosingDrain).
    /// </summary>
    private async Task CloseDuringBurst()
    {
        var l = App.ScreenshotLedger;
        var before = ShotFiles(CurrentShotFolder).Count;
        var (accepted0, saved0) = (l.Accepted, l.Saved);
        var quits = new List<int>();
        App.ProbeQuitInstead = quits.Add;
        var taken = Enumerable.Range(0, CaptureLedger.MaxOutstandingCaptures).Count(_ => App.RequestScreenshot("probe"));
        var queuedAtClose = App.ScreenshotQueued; // still waiting for their frame (the first is being acquired)
        App.Notification((int)NotificationWMCloseRequest); // [direct] what the window's × sends, in the same frame
        var waited = App.ClosingWaitActive;
        var pendingAtClose = App.ClosingPendingAtClose;
        var overlay = App.Hud.ClosingVisible ? App.Hud.ClosingText : "";
        await Until(() => quits.Count > 0, 20);
        await Frames(3);
        var files = ShotFiles(CurrentShotFolder).Count - before;
        Log($"close during a burst: {taken} taken, {queuedAtClose} still waiting for their frame and {pendingAtClose} unfinished at the close, waited {waited} (“{overlay}”), quit asked {quits.Count}× with {string.Join(",", quits)}");
        Check(taken == CaptureLedger.MaxOutstandingCaptures && l.Accepted - accepted0 == taken, $"four requests in one frame, all accepted ({taken})");
        Check(queuedAtClose > 0 && pendingAtClose == taken && waited && overlay.StartsWith(F($"Saving {taken} "), StringComparison.Ordinal),
            $"the close came with {queuedAtClose} capture(s) still waiting for their frame and {pendingAtClose} unfinished: it waited with the overlay up (“{overlay}”)");
        Check(quits.SequenceEqual([0]) && App.ExitReported && !App.ClosingWaitActive, $"then it quit once, exit code 0, the exit reported ({string.Join(",", quits)}; reported {App.ExitReported})");
        Check(files == taken && l.Saved - saved0 == taken && !System.IO.Directory.GetFiles(CurrentShotFolder).Any(f => f.EndsWith(".partial", StringComparison.Ordinal)),
            $"every accepted capture was saved before the quit ({files} files, {l.Saved - saved0} saved of {taken}), no partial file");
    }

    /// <summary>
    /// Where captures go now: after CaptureFailures' Use default that is the run's own folder, no longer the chosen
    /// <see cref="_shotFolder"/> (instrument: the polish steps counted files in the chosen folder and saw none, A4 review
    /// 2026-11-29).
    /// </summary>
    private string CurrentShotFolder => Norm(App.ScreenshotDestination.Folder);

    /// <summary>
    /// A billboarded label's rectangle on screen (viewport units), from its text box in the camera's plane, padded for the
    /// outline; null when part of it is behind the camera.
    /// </summary>
    private static Rect2? LabelRect(Label3D label, Camera3D cam)
    {
        var box = label.GetAabb();
        var basis = cam.GlobalTransform.Basis;
        var (right, up) = (basis.X.Normalized(), basis.Y.Normalized());
        Rect2? rect = null;
        foreach (var x in new[] { box.Position.X, box.End.X })
        foreach (var y in new[] { box.Position.Y, box.End.Y })
        {
            var world = label.GlobalPosition + right * x + up * y;
            if (cam.IsPositionBehind(world)) return null;
            var p = cam.UnprojectPosition(world);
            rect = rect is { } q ? q.Expand(p) : new Rect2(p, Vector2.Zero);
        }

        return rect?.Grow(LabelPadUnits);
    }

    /// <summary>Margin round a label's text box, viewport units: its 12 px outline at the label's pixel size, and the fade's softness.</summary>
    private const float LabelPadUnits = 4f;
}
