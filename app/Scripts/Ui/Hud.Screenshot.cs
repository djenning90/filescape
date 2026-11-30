using FileScape.Core.Capture;
using Godot;

namespace FileScape.App.Ui;

/// <summary>
/// The screenshot's interface (SHOT-01, SHOT-07, SHOT-09): the toolbar's camera button, the short capture feedback with its
/// Show in folder button, and the Settings section that shows where pictures go (Choose folder…, Use default, Show folder).
/// The HUD only reports intents (<see cref="ScreenshotRequested"/>, <see cref="CaptureRevealRequested"/>,
/// <see cref="ScreenshotFolderChooseRequested"/>, <see cref="ScreenshotFolderShowRequested"/>); Main's capture service
/// (Main.Screenshot.cs) decides, and tells the HUD what to show.
/// <para>
/// The feedback is its own panel, not the toast: it carries a button, it is hidden the moment a new capture is accepted
/// (<see cref="HideCaptureFeedback"/>, before the frame is acquired), and no other message can overwrite it. It expires on
/// the HUD's own clock after <see cref="CaptureFeedbackSeconds"/> (a partial or failed result stays
/// <see cref="CaptureProblemSeconds"/>, since its reason is a sentence to read).
/// </para>
/// Preserve: the button is one icon wide (a drawn camera, Visual.HudIcons), takes no keyboard focus (a focused toolbar button blocks later shortcuts) and its
/// tooltip names F12; the folder is shown in a plain Label (a path is literal text, never markup); the feedback panel is in
/// <see cref="BlockingRects"/> while shown, so its clicks reach the GUI and not the world.
/// </summary>
public partial class Hud
{
    /// <summary>The camera button was clicked: Main takes a screenshot (the same as F12).</summary>
    public event Action? ScreenshotRequested;

    /// <summary>Show in folder on the capture feedback: Main opens Explorer with this saved picture selected.</summary>
    public event Action<string>? CaptureRevealRequested;

    /// <summary>Settings → Screenshots → Choose folder…: Main opens the folder chooser.</summary>
    public event Action? ScreenshotFolderChooseRequested;

    /// <summary>Settings → Screenshots → Show folder: Main opens the folder pictures go to.</summary>
    public event Action? ScreenshotFolderShowRequested;

    /// <summary>A successful capture's feedback stays this long, seconds of HUD game time (long enough to read the file name).</summary>
    public const double CaptureFeedbackSeconds = 6;

    /// <summary>A partial or failed capture's feedback stays this long, seconds (its reason is a sentence; like a refused shell action's toast).</summary>
    public const double CaptureProblemSeconds = 10;

    /// <summary>The camera button's tooltip (probes check it names the key).</summary>
    public const string ScreenshotTooltip = "Screenshot (F12): a clean picture of the view, without the interface, saved to your Screenshots folder and copied to the clipboard.";

    private Button _screenshotButton = null!;
    private PanelContainer _captureFeedback = null!;
    private Label _captureFeedbackText = null!;
    private Button _captureReveal = null!;
    private string? _captureRevealPath;
    private double _captureFeedbackUntil;

    private Label _screenshotFolderLabel = null!;
    private Button _screenshotChoose = null!, _screenshotUseDefault = null!, _screenshotShowFolder = null!;

    /// <summary>The feedback's colours: a calm green when everything worked, the HUD's amber for a partial result, red for a failure.</summary>
    private static readonly Color CaptureSuccessColor = new(0.6f, 1f, 0.7f), CapturePartialColor = new(1f, 0.8f, 0.5f), CaptureFailureColor = new(1f, 0.5f, 0.45f);

    public Rect2 ScreenshotButtonRect => _screenshotButton.GetGlobalRect();
    public bool ScreenshotButtonVisible => _screenshotButton.IsVisibleInTree();
    public string ScreenshotButtonTooltip => _screenshotButton.TooltipText;

    /// <summary>The capture feedback is shown now (probes).</summary>
    public bool CaptureFeedbackVisible => _captureFeedback.Visible;

    /// <summary>The capture feedback's text while shown, else "" (probes).</summary>
    public string CaptureFeedbackText => _captureFeedback.Visible ? _captureFeedbackText.Text : "";

    /// <summary>The feedback panel's rectangle and its Show in folder button's (viewport units; probes click it, and check no feedback pixels reach a file).</summary>
    public Rect2 CaptureFeedbackRect => _captureFeedback.GetGlobalRect();
    /// <summary>
    /// What the screenshot shell can do (Milestone C, C4; Main.SetupScreenshots): the feedback's Show in folder needs
    /// <see cref="FileScape.Core.Shell.ShellCapabilities.CanReveal"/> and Settings' Show folder
    /// <see cref="FileScape.Core.Shell.ShellCapabilities.CanOpen"/>; without them they are off and say why, and the
    /// tooltips name the platform's file manager. Windows (all true, "File Explorer"): exactly as before.
    /// </summary>
    public void SetScreenshotShell(FileScape.Core.Shell.ShellCapabilities shell)
    {
        var name = shell.FileManagerName;
        const string notHere = "Not available here: FileScape cannot open a file manager on this system yet (no shell adapter).";
        _captureReveal.Disabled = !shell.CanReveal;
        _captureReveal.TooltipText = shell.CanReveal
            ? (shell.RevealSelectsItem ? $"Open the folder in {name} with this picture selected." : $"Open the folder in {name}.")
            : notHere;
        _screenshotShowFolder.Disabled = !shell.CanOpen;
        _screenshotShowFolder.TooltipText = shell.CanOpen ? $"Open the screenshot folder in {name}." : notHere;
    }

    public Rect2 CaptureRevealRect => _captureReveal.GetGlobalRect();
    public bool CaptureRevealVisible => _captureFeedback.Visible && _captureReveal.Visible;

    /// <summary>Lines the feedback's text takes now (probes: a single success fits on one line).</summary>
    public int CaptureFeedbackLines => _captureFeedbackText.GetLineCount();

    /// <summary>The Settings line naming the screenshot folder, as shown (probes).</summary>
    public string ScreenshotFolderText => _screenshotFolderLabel.Text;

    /// <summary>Settings → Screenshots' three buttons (viewport units; probes click them) and whether Use default is offered.</summary>
    public Rect2 ScreenshotChooseRect => _screenshotChoose.GetGlobalRect();
    public Rect2 ScreenshotUseDefaultRect => _screenshotUseDefault.GetGlobalRect();
    public Rect2 ScreenshotShowFolderRect => _screenshotShowFolder.GetGlobalRect();
    public bool ScreenshotUseDefaultEnabled => !_screenshotUseDefault.Disabled;

    /// <summary>The camera button's minimum width, viewport units (probes: what it adds to the top bar, with the row's separation).</summary>
    public float ScreenshotButtonMinimumWidth => _screenshotButton.GetCombinedMinimumSize().X;

    /// <summary>Adds the camera button to the top bar (after the sound button) and builds the hidden feedback panel.</summary>
    private void BuildScreenshot(HBoxContainer topRow)
    {
        // An icon alone: the top bar is already full at 125 % UI scale (the sound button's note), and a camera reads at a glance.
        // A drawn camera (Visual.HudIcons, A1), not the 📷 emoji, which rendered as a small ambiguous glyph through the font fallback.
        _screenshotButton = MakeButton("", () => ScreenshotRequested?.Invoke(), ScreenshotTooltip);
        _screenshotButton.Icon = Visual.HudIcons.Camera;
        _screenshotButton.ExpandIcon = false;
        _screenshotButton.IconAlignment = HorizontalAlignment.Center;
        _screenshotButton.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps; // a 72 px texture drawn at ~20 units
        _screenshotButton.AddThemeConstantOverride("icon_max_width", CameraIconUnits);
        // The white silhouette takes the button's text colours, as a text button's label would.
        _screenshotButton.AddThemeColorOverride("icon_normal_color", CameraIconColor);
        _screenshotButton.AddThemeColorOverride("icon_focus_color", CameraIconColor);
        _screenshotButton.AddThemeColorOverride("icon_hover_color", Colors.White);
        _screenshotButton.AddThemeColorOverride("icon_pressed_color", Colors.White);
        _screenshotButton.AddThemeColorOverride("icon_hover_pressed_color", Colors.White);
        _screenshotButton.AccessibilityName = "Screenshot (F12)";
        topRow.AddChild(_screenshotButton);

        _captureFeedback = new PanelContainer { Visible = false };
        _captureFeedback.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _captureFeedback.GrowHorizontal = Control.GrowDirection.Begin;
        _captureFeedback.GrowVertical = Control.GrowDirection.Begin;
        _captureFeedback.OffsetRight = -10;
        _captureFeedback.OffsetBottom = -10;
        _root.AddChild(_captureFeedback);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        _captureFeedback.AddChild(row);
        _captureFeedbackText = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(CaptureFeedbackTextWidth, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.AddChild(_captureFeedbackText);
        _captureReveal = MakeButton("Show in folder", () => { if (_captureRevealPath != null) CaptureRevealRequested?.Invoke(_captureRevealPath); }, "Open the folder in File Explorer with this picture selected.");
        _captureReveal.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(_captureReveal);
        AddBlocking(_captureFeedback);
    }

    /// <summary>
    /// The camera icon's drawn width, viewport units: 20 is a little taller than the toolbar's 15 px text, so it reads as
    /// clearly as the labels beside it, and with the button's 8-unit padding the button is ≈ 36 units wide — narrower than
    /// the emoji it replaces (≈ 45), so the top bar gains room (the fit at 1600×900 UI 1.25 had 5 px spare).
    /// </summary>
    private const int CameraIconUnits = 20;

    /// <summary>The camera icon's resting colour: the buttons' text colour (BuildTheme), so it sits with the labels.</summary>
    private static readonly Color CameraIconColor = new(0.86f, 0.9f, 1f);

    /// <summary>
    /// The feedback's text column, viewport units: room for "Screenshot saved and copied · FileScape 2026-11-29 14-03-07.123.png"
    /// on one line in the HUD font. 420 wrapped the file name onto a second line (seen in planets-screenshot, 2026-11-29: the
    /// line is ≈ 470 units at UI scale 1); 520 leaves a margin for wider digits. A narrow window still narrows it (see below).
    /// </summary>
    private const float CaptureFeedbackTextWidth = 520f;

    /// <summary>Shows a capture's result (Core <see cref="CaptureLedger.TakeFeedback"/> decides when and what).</summary>
    public void ShowCaptureFeedback(CaptureFeedback f)
    {
        _captureFeedbackText.Text = f.Text;
        _captureFeedbackText.AddThemeColorOverride("font_color", f.Tone switch
        {
            FeedbackTone.Success => CaptureSuccessColor,
            FeedbackTone.Partial => CapturePartialColor,
            _ => CaptureFailureColor,
        });
        _captureRevealPath = f.RevealPath;
        _captureReveal.Visible = f.RevealPath != null;
        _captureFeedback.Visible = true;
        _captureFeedback.MoveToFront();
        _captureFeedbackUntil = NowSeconds + (f.Tone == FeedbackTone.Success ? CaptureFeedbackSeconds : CaptureProblemSeconds);
        PlaceCaptureFeedback();
    }

    /// <summary>Hides the capture feedback at once (a new capture was accepted: SHOT-09).</summary>
    public void HideCaptureFeedback() => _captureFeedback.Visible = false;

    /// <summary>Per frame from <see cref="_Process"/>: expiry, and staying clear of the inspector column.</summary>
    private void UpdateCaptureFeedback(double nowS)
    {
        if (!_captureFeedback.Visible) return;
        if (nowS > _captureFeedbackUntil)
        {
            _captureFeedback.Visible = false;
            return;
        }

        PlaceCaptureFeedback();
    }

    /// <summary>The feedback's gaps, viewport units: from the window's edges and from the panels it stays clear of.</summary>
    private const float CaptureFeedbackMargin = 10f;

    /// <summary>The narrowest the text column becomes on a narrow window before the panel may reach the left edge, viewport units.</summary>
    private const float CaptureFeedbackMinTextWidth = 160f;

    /// <summary>
    /// Bottom right, left of the inspector when its column reaches the bottom (the legacy views' full-height card), and above
    /// the bottom-centre first-run hint and Places' ascent chip where it would cover them. Every offset is set from the
    /// panel's minimum size each frame: a one-line message after a three-line one keeps its bottom edge on the margin (a
    /// size change alone would keep the top edge and push the text off the window). On a narrow window the text column
    /// narrows (and wraps) rather than run off the left edge.
    /// </summary>
    private void PlaceCaptureFeedback()
    {
        var area = _root.Size;
        var right = _inspector.Visible && !_inspectorCompact ? _inspector.OffsetLeft - CaptureFeedbackMargin : -CaptureFeedbackMargin;
        // Autowrapped, the label's minimum width is its custom minimum, so the rest of the panel's is the button and padding.
        var overhead = _captureFeedback.GetCombinedMinimumSize().X - _captureFeedbackText.CustomMinimumSize.X;
        var room = area.X + right - CaptureFeedbackMargin - overhead;
        var textWidth = Mathf.Clamp(room, CaptureFeedbackMinTextWidth, CaptureFeedbackTextWidth);
        if (_captureFeedbackText.CustomMinimumSize.X != textWidth) _captureFeedbackText.CustomMinimumSize = new Vector2(textWidth, 0);

        var size = _captureFeedback.GetCombinedMinimumSize();
        var rightX = area.X + right;
        var leftX = rightX - size.X;
        var bottom = CaptureFeedbackMargin;
        foreach (var other in new Control[] { _hintPanel, _ascentPanel })
        {
            if (!other.Visible) continue;
            var r = other.GetGlobalRect();
            if (r.End.X > leftX && r.Position.X < rightX) bottom = Mathf.Max(bottom, area.Y - r.Position.Y + CaptureFeedbackMargin);
        }

        _captureFeedback.OffsetRight = right;
        _captureFeedback.OffsetLeft = right - size.X;
        _captureFeedback.OffsetBottom = -bottom;
        _captureFeedback.OffsetTop = -bottom - size.Y;
    }

    /// <summary>Adds the Screenshots section to Settings (after Music): the folder line and its three buttons.</summary>
    private void BuildScreenshotSettings(VBoxContainer v, Func<string, Label> section)
    {
        section("Screenshots (F12 or the camera button: a clean picture of the view, saved and copied)");
        // A plain Label: it shows a path, which must render literally (markup would eat a backslash or a brace).
        _screenshotFolderLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _screenshotFolderLabel.AddThemeFontSizeOverride("font_size", NoteStyle.BodyPixels);
        _screenshotFolderLabel.AddThemeColorOverride("font_color", SettingsNoteColor);
        v.AddChild(_screenshotFolderLabel);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        _screenshotChoose = MakeButton("Choose folder…", () => ScreenshotFolderChooseRequested?.Invoke(), "Pick the folder screenshots are saved in. Saved for next time.");
        row.AddChild(_screenshotChoose);
        _screenshotUseDefault = MakeButton("Use default", () => PreferencesChanged?.Invoke(_shownPrefs with { ScreenshotFolder = null }), "Save screenshots in Pictures › FileScape › Screenshots again.");
        row.AddChild(_screenshotUseDefault);
        _screenshotShowFolder = MakeButton("Show folder", () => ScreenshotFolderShowRequested?.Invoke(), "Open the screenshot folder in File Explorer.");
        row.AddChild(_screenshotShowFolder);
        foreach (var b in row.GetChildren().OfType<Button>()) b.FocusMode = Control.FocusModeEnum.All; // Tab reaches them (AD-83)
        v.AddChild(row);
    }

    /// <summary>Shows where screenshots go (<see cref="ScreenshotDestination.SettingsLine"/>); Use default is offered only for a chosen folder.</summary>
    public void SetScreenshotDestination(ScreenshotDestination d)
    {
        _screenshotFolderLabel.Text = d.SettingsLine();
        _screenshotUseDefault.Disabled = d.Source != DestinationSource.Configured;
    }
}
