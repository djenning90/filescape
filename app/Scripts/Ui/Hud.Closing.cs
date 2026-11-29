using Godot;

namespace FileScape.App.Ui;

/// <summary>
/// The closing overlay (SHOT-12, A4 2026-11-29): when the window is closed while screenshots are still being saved,
/// FileScape keeps drawing for a bounded time (Core <c>ClosingDrain</c>) and this says why it has not gone yet — "Saving
/// 3 screenshots…" — with a "Close now" button, and, when time runs out, what was not saved. It covers the whole window
/// and takes every click (MouseFilter Stop), so nothing behind it can be used while FileScape closes. It has its own
/// canvas layer, above every other (<see cref="ClosingCanvasLayer"/>): the HUD's layer is shared with PlanetWorld's overlay
/// (the preview, the list) and the picture viewer is higher, so ordering within the HUD alone could leave it underneath
/// them (A4 review, 2026-11-29). Main's capture service decides the text (Main.Screenshot.cs); the HUD only shows it and reports <see cref="CloseNowRequested"/>.
/// Preserve: it never claims a picture was saved — the text comes from the worker's outcomes; it is not a keyboard panel
/// (Esc is not taken: a second close request, or the button, closes at once).
/// </summary>
public partial class Hud
{
    /// <summary>"Close now" on the closing overlay: Main stops waiting and quits.</summary>
    public event Action? CloseNowRequested;

    private Control? _closingOverlay;
    private Label _closingText = null!;
    private Button _closingNow = null!;

    /// <summary>The dimming behind the closing panel: the view stays visible, clearly no longer in play.</summary>
    private static readonly Color ClosingDim = new(0f, 0f, 0f, 0.55f);

    /// <summary>The closing overlay's canvas layer: above the HUD (1), PlanetWorld's overlay (1) and the picture viewer (6).</summary>
    private const int ClosingCanvasLayer = 100;

    /// <summary>The closing panel's text column, viewport units (one line for "Saving 4 screenshots… FileScape closes when they're saved").</summary>
    private const float ClosingTextWidth = 460f;

    /// <summary>Shows (or updates) the closing overlay; <paramref name="offerCloseNow"/> false once FileScape is about to quit anyway.</summary>
    public void ShowClosing(string text, bool offerCloseNow)
    {
        if (_closingOverlay == null) BuildClosingOverlay();
        _closingText.Text = text;
        _closingNow.Visible = offerCloseNow;
        _closingOverlay!.Visible = true;
    }

    /// <summary>The overlay is up (probes) and its text.</summary>
    public bool ClosingVisible => _closingOverlay?.Visible == true;

    public string ClosingText => ClosingVisible ? _closingText.Text : "";

    private void BuildClosingOverlay()
    {
        var overlay = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Theme = _root.Theme }; // its own layer: the HUD's theme does not reach it
        overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var dim = new ColorRect { Color = ClosingDim, MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        overlay.AddChild(dim);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        overlay.AddChild(center);
        var panel = new PanelContainer();
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);
        _closingText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(ClosingTextWidth, 0), HorizontalAlignment = HorizontalAlignment.Center };
        column.AddChild(_closingText);
        _closingNow = MakeButton("Close now", () => CloseNowRequested?.Invoke(), "Close without waiting: screenshots not saved yet are lost.");
        _closingNow.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        column.AddChild(_closingNow);
        var layer = new CanvasLayer { Layer = ClosingCanvasLayer, Name = "Closing" };
        layer.AddChild(overlay);
        AddChild(layer);
        _closingOverlay = overlay;
    }
}
