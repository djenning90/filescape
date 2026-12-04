using FileScape.Core.Interaction;
using Godot;

namespace FileScape.App.Ui;

/// <summary>
/// The 2D interface: a top bar, a scan status strip, the inspector, the legend, a help line, the stats overlay, and
/// toasts. It is built in code, so the scene file stays trivial and the layout is reviewable as source. The HUD only
/// raises intent events; Main decides what they do.
/// <para>
/// Layout (viewport units, so it scales with the UI scale): a 10-unit margin round the window; the top bar on top and
/// everything else from y = 70 below it; the inspector is the right-hand column (370 wide, from 380 left of the right
/// edge), so left-column panels stop 390 from the right edge. <see cref="_Process"/> restacks the left column every
/// frame, because the place panel's height changes with its content. <see cref="BlockingRects"/> tells 3D input,
/// labels and signs where the panels are.
/// </para>
/// <para>
/// Partial files: Hud.Places (place bar, Destinations, gate chip, notes), Hud.Project (the project card),
/// Hud.Settings (the settings panel), Hud.World (the Locations dialog and go-to-path), Hud.Sound (the sound button),
/// Hud.Screenshot (the camera button, the capture feedback and the Settings section for the screenshot folder), Hud.Closing
/// (the overlay while closing waits for screenshots being saved), Hud.QuickControls (the quick controls strip: first run and on demand).
/// </para>
/// </summary>
public partial class Hud : CanvasLayer
{
    public event Action? OpenFolderRequested;
    public event Action? OpenLocationRequested;
    public event Action? DemoRequested;
    public event Action? CancelRequested;
    /// <summary>0 = Places, 1 = Classic FSN, 2 = District (AD-15).</summary>
    public event Action<int>? ExperienceRequested;
    public event Action? ResetRequested;
    public event Action? OverviewRequested;
    public event Action? QualityToggled;
    public event Action? OpenRequested;
    public event Action? RevealRequested;
    public event Action? ParentRequested;
    public event Action? FlyToRequested;
    public event Action? CopyPathRequested;
    public event Action? HelpToggled;
    public event Action? FlightToggled;

    /// <summary>The × on the inspector: the user is done with the selection (Places hides the card).</summary>
    public event Action? InspectorClosed;

    private Control _root = null!;
    private Label _sourceBadge = null!;
    private PanelContainer _sourcePanel = null!;
    private Label _statusLabel = null!;
    private ProgressBar _progress = null!;
    private Button _cancel = null!;
    private Button _quality = null!;
    private readonly Button[] _visButtons = new Button[4];
    private Button _homeButton = null!, _overviewButton = null!, _flightButton = null!;
    private PanelContainer _inspector = null!;
    private RichTextLabel _inspectorBody = null!;
    private Label _inspectorTitle = null!;
    private ColorRect _inspectorSwatch = null!;
    private Button _openButton = null!;
    private Button _revealButton = null!;
    private Button _parentButton = null!;
    private Button _flyButton = null!, _copyButton = null!;
    private VBoxContainer _legendBox = null!;
    private Label _stats = null!;
    private Label _toast = null!;
    private PanelContainer _toastPanel = null!;
    private double _toastUntil;
    private PanelContainer _help = null!;

    /// <summary>
    /// The HUD's own game clock (AD-91): toasts, the first-run hint and the fly highlight expire by frame time, so they
    /// last as long in game time on a slow, a fast or a fixed-step (<c>--fixed-fps</c>) run. Advanced in <see cref="_Process"/>.
    /// </summary>
    private readonly FileScape.Core.Timing.FrameClock _clock = new();

    /// <summary>Seconds of game time since the HUD was created (<see cref="_clock"/>); the timers below are on it.</summary>
    private double NowSeconds => _clock.Now.TotalSeconds;

    private readonly List<Control> _extraBlocking = [];

    /// <summary>Adds a panel built elsewhere (the walkthrough's card, the welcome dialog) to <see cref="BlockingRects"/>, so clicks on it reach the GUI, not the world.</summary>
    public void AddBlocking(Control c) => _extraBlocking.Add(c);

    /// <summary>The screen rectangles occupied by the UI, so 3D input and labels can avoid them.</summary>
    public IEnumerable<Rect2> BlockingRects
    {
        get
        {
            foreach (var c in _extraBlocking)
            {
                if (c.Visible) yield return c.GetGlobalRect();
            }

            foreach (var c in new Control[] { _topBar, _legacyPanel, _inspector, _legendPanel, _statusPanel, _help, _settingsPanel, _placePanel, _destPanel, _locPanel, _problemPanel, _notePanel, _flyPanel, _ascentPanel, _hintPanel, _gateChip })
            {
                if (c.Visible)
                {
                    yield return c.GetGlobalRect();
                }
            }
        }
    }

    private PanelContainer _topBar = null!;
    private Button _keyButton = null!;

    /// <summary>The key (legend) is an on-demand panel in Places (DJ: it hid a quarter of the view); the maps show it by default.</summary>
    private bool _legendInPlaces, _legendInMaps = true;

    private bool _placesMode = true;

    /// <summary>Planets is the experience (the ☰ button opens the planet's list: <see cref="PlanetsDestinationsToggle"/>).</summary>
    private bool _planetsMode;
    private bool _scanning;
    public bool LegendVisible => _legendPanel.Visible;
    public Rect2 KeyButtonRect => _keyButton.GetGlobalRect();

    /// <summary>Shows or hides the key for the current experience (K, the Key button). Remembered per experience for this session.</summary>
    public void ToggleLegend()
    {
        if (_placesMode) _legendInPlaces = !_legendInPlaces; else _legendInMaps = !_legendInMaps;
        ApplyLegendVisibility();
    }

    private void ApplyLegendVisibility()
    {
        _legendPanel.Visible = _placesMode ? _legendInPlaces : _legendInMaps;
        _keyButton.SetPressedNoSignal(_legendPanel.Visible);
    }
    private PanelContainer _legendPanel = null!;
    private PanelContainer _statusPanel = null!;

    /// <summary>
    /// The shared UI theme: a system font list with fallbacks for every script, dark translucent panels and the button
    /// states. Static, because PlaceWorld uses its font for in-world signs too.
    /// </summary>
    public static Theme BuildTheme()
    {
        var font = new SystemFont
        {
            // Segoe UI covers Latin/Greek/Cyrillic/Hebrew. The others supply CJK, Korean, Indic and emoji, so
            // Unicode names render rather than as tofu (FS-06).
            FontNames = ["Segoe UI", "Segoe UI Emoji", "Segoe UI Symbol", "Yu Gothic UI", "Microsoft YaHei UI", "Malgun Gothic", "Nirmala UI", "Ebrima"],
            Antialiasing = TextServer.FontAntialiasing.Lcd,
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
            AllowSystemFallback = true,
        };
        var theme = new Theme { DefaultFont = font, DefaultFontSize = 15 };
        // Opaque enough that bright in-world signs behind a panel do not read through it (VISI-01, 2026-11-05: 0.86 → 0.93).
        var panel = Panel(new Color(0.035f, 0.045f, 0.075f, 0.93f), new Color(0.35f, 0.5f, 0.85f, 0.35f));
        theme.SetStylebox("panel", "PanelContainer", panel);
        var btn = Panel(new Color(0.1f, 0.13f, 0.2f, 0.95f), new Color(0.4f, 0.55f, 0.9f, 0.45f), 4, 8, 5);
        var btnHover = Panel(new Color(0.16f, 0.21f, 0.33f, 1f), new Color(0.55f, 0.75f, 1f, 0.8f), 4, 8, 5);
        var btnPressed = Panel(new Color(0.22f, 0.32f, 0.55f, 1f), new Color(0.7f, 0.85f, 1f, 0.9f), 4, 8, 5);
        var btnDisabled = Panel(new Color(0.07f, 0.08f, 0.11f, 0.8f), new Color(0.25f, 0.3f, 0.4f, 0.3f), 4, 8, 5);
        theme.SetStylebox("normal", "Button", btn);
        theme.SetStylebox("hover", "Button", btnHover);
        theme.SetStylebox("pressed", "Button", btnPressed);
        theme.SetStylebox("hover_pressed", "Button", btnPressed);
        theme.SetStylebox("disabled", "Button", btnDisabled);
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetColor("font_color", "Button", new Color(0.86f, 0.9f, 1f));
        theme.SetColor("font_disabled_color", "Button", new Color(0.45f, 0.5f, 0.6f));
        theme.SetColor("font_color", "Label", new Color(0.86f, 0.9f, 1f));
        theme.SetColor("default_color", "RichTextLabel", new Color(0.86f, 0.9f, 1f));
        // Tooltips (A1, 2026-11-29): Godot's default TooltipPanel is a translucent dark box that bright scenery read through;
        // the popup is a child of the hovered control, so it takes this theme. Opaque, bordered like a panel, a little larger text.
        theme.SetStylebox("panel", "TooltipPanel", Panel(new Color(0.035f, 0.045f, 0.075f, 0.97f), new Color(0.4f, 0.55f, 0.9f, 0.6f), 5, 10, 6));
        theme.SetColor("font_color", "TooltipLabel", new Color(0.92f, 0.95f, 1f));
        theme.SetFontSize("font_size", "TooltipLabel", TooltipFontPixels);
        theme.SetStylebox("background", "ProgressBar", Panel(new Color(0.08f, 0.1f, 0.16f, 1f), new Color(0, 0, 0, 0), 3, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Panel(new Color(0.3f, 0.6f, 1f, 1f), new Color(0, 0, 0, 0), 3, 0, 0));
        return theme;
    }

    /// <summary>Tooltip text size, pixels (viewport units): one step over the 15 px body (the theme's DefaultFontSize), so a
    /// tooltip reads at least as easily as the toolbar it explains (A1: "make its tooltip legible"; with the opaque panel and
    /// the light text). The longest tooltips grow about 7 % wider than at 15 px. 14 px was briefly used and was smaller
    /// than the 15 px tooltips inherited before (A4 review, 2026-11-29).</summary>
    private const int TooltipFontPixels = 16;

    /// <summary>A flat rounded panel style: 1 px border when <paramref name="border"/> is visible; corner radius and padding in viewport units.</summary>
    private static StyleBoxFlat Panel(Color bg, Color border, int radius = 7, int padX = 12, int padY = 9)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY,
        };
        sb.SetBorderWidthAll(border.A > 0 ? 1 : 0);
        sb.SetCornerRadiusAll(radius);
        return sb;
    }

    public override void _Ready()
    {
        _root = new Control { Theme = BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        BuildTopBar();
        BuildStatus();
        BuildInspector();
        BuildLegend();
        BuildHelp();
        BuildStatsAndToast();
        BuildHintAndFlyChip();
        BuildPlaces();
        BuildGateChip();
    }

    /// <summary>The source badge's narrowest width, viewport units: room for "LIVE · C…" (the full source is its tooltip).
    /// Was 90 until the camera button joined the bar; 70 keeps the bar inside a 1600 × 900 window at UI 1.25 with
    /// "Sound off" shown (planets-sound's top-bar check, 2026-11-30).</summary>
    private const float SourceBadgeMinUnits = 70f;

    private void BuildTopBar()
    {
        _topBar = new PanelContainer();
        _topBar.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _topBar.OffsetLeft = 10; _topBar.OffsetRight = -10; _topBar.OffsetTop = 10;
        _root.AddChild(_topBar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", TopRowSeparation);
        _topBar.AddChild(row);

        var title = new Label { Text = "FileScape", VerticalAlignment = VerticalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(0.75f, 0.88f, 1f));
        row.AddChild(title);
        row.AddChild(new VSeparator());
        row.AddChild(_openLocationButton = MakeButton("Open…", () => OpenLocationRequested?.Invoke(), "Open a location (Ctrl+O): This computer (all drives and WSL distributions), a drive, a path, or browse for a folder."));
        row.AddChild(MakeButton("Sample world", () => DemoRequested?.Invoke(), "Open the Starter Sky: a small bundled world of sample files (not yours), where the walkthrough happens."));
        _cancel = MakeButton("Cancel scan", () => CancelRequested?.Invoke(), "Stop scanning. The part scanned so far stays explorable.");
        _cancel.Disabled = true;
        _cancel.Visible = false; // shown only while a scan runs: the top bar must fit at 125 % UI scale
        row.AddChild(_cancel);
        row.AddChild(new VSeparator());
        var group = new ButtonGroup();
        // Planets is FileScape (AD-51): it has the toolbar's place of honour. The older experiences — the flat Places world
        // and the two whole-tree maps — stay launchable from the Legacy views menu next to it, so they keep working and can
        // be revisited, without competing for a newcomer's attention.
        _visButtons[3] = new Button
        {
            Text = "✦ Planets",
            ToggleMode = true,
            ButtonGroup = group,
            TooltipText = "Planets: each folder is a small world you can run round. Its folders hang in the sky above launchers; files stand in groves.",
            FocusMode = Control.FocusModeEnum.None,
        };
        _visButtons[3].AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.55f));
        _visButtons[3].AddThemeColorOverride("font_pressed_color", new Color(1f, 0.93f, 0.7f));
        _visButtons[3].Pressed += () => ExperienceRequested?.Invoke(3);
        row.AddChild(_visButtons[3]);
        _legacyButton = MakeButton("Legacy views ▾", ToggleLegacyMenu, "The earlier ways of seeing your files: the flat Places world (folders as doors you walk through) and two whole-tree maps. Same folder, selection and history.");
        row.AddChild(_legacyButton);
        BuildLegacyMenu(group);
        row.AddChild(new VSeparator());
        _homeButton = MakeButton("Home", () => ResetRequested?.Invoke(), "Back to the arrival point (Home).");
        row.AddChild(_homeButton);
        _overviewButton = MakeButton("Overview", () => OverviewRequested?.Invoke(), "Bird's-eye view of the whole tree (B).");
        row.AddChild(_overviewButton);
        _flightButton = MakeButton("✈ Flight (T)", () => FlightToggled?.Invoke(), FlightTooltip);
        _flightButton.ToggleMode = true;
        row.AddChild(_flightButton);
        // Quality lives in Settings (F2 still toggles it): the top bar must fit at 125 % UI scale with the Key button.
        _quality = MakeButton("Quality: High", () => QualityToggled?.Invoke(), "Toggle effects (F2). Low disables volumetric fog, SSR and SSAO.");
        _keyButton = MakeButton("Key (K)", () => ToggleLegend(), "What colours, heights and gate looks mean. Hidden by default in Places so the world stays in view.");
        _keyButton.ToggleMode = true;
        row.AddChild(_keyButton);
        BuildSettings(row);
        var help = MakeButton("Help (F1)", () => HelpToggled?.Invoke(), "Show or hide the controls (F1).");
        help.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.6f));
        row.AddChild(help);
        BuildSound(row); // Hud.Sound.cs: the speaker button (PLANET-47)
        BuildScreenshot(row); // Hud.Screenshot.cs: the camera button and the capture feedback (SHOT-01, SHOT-09)

        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _sourcePanel = new PanelContainer();
        // The badge may be cut short (full text in its tooltip) so the top bar never grows past the window at 125 % UI scale.
        _sourceBadge = new Label { Text = "No data", VerticalAlignment = VerticalAlignment.Center, ClipText = true, CustomMinimumSize = new Vector2(SourceBadgeMinUnits, 0), TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _sourceBadge.AddThemeFontSizeOverride("font_size", 14);
        _sourcePanel.AddChild(_sourceBadge);
        row.AddChild(_sourcePanel);
    }

    private void BuildStatus()
    {
        _statusPanel = new PanelContainer();
        _statusPanel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _statusPanel.OffsetLeft = 10; _statusPanel.OffsetRight = -390; _statusPanel.OffsetTop = 70; // left of the inspector column, below the top bar
        _root.AddChild(_statusPanel);
        var v = new VBoxContainer();
        _statusPanel.AddChild(v);
        _statusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.Off, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _statusLabel.AddThemeFontSizeOverride("font_size", 13);
        v.AddChild(_statusLabel);
        _progress = new ProgressBar { CustomMinimumSize = new Vector2(0, 6), ShowPercentage = false, MaxValue = 1 };
        v.AddChild(_progress);
    }

    private void BuildInspector()
    {
        _inspector = new PanelContainer { CustomMinimumSize = new Vector2(370, 0) };
        _inspector.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        _inspector.OffsetLeft = -380; _inspector.OffsetRight = -10; _inspector.OffsetTop = 70; _inspector.OffsetBottom = -10;
        _root.AddChild(_inspector);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 8);
        _inspector.AddChild(v);

        var head = new HBoxContainer();
        _inspectorIcon = new TextureRect { CustomMinimumSize = new Vector2(26, 26), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Visible = false };
        head.AddChild(_inspectorIcon);
        _inspectorSwatch = new ColorRect { CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        head.AddChild(_inspectorSwatch);
        _inspectorTitle = new Label { Text = "Nothing selected", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _inspectorTitle.AddThemeFontSizeOverride("font_size", 19);
        head.AddChild(_inspectorTitle);
        _inspectorClose = MakeButton("×", () => InspectorClosed?.Invoke(), "Close (Esc). Nothing moves; click something to inspect it again.");
        _inspectorClose.Flat = true;
        _inspectorClose.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(_inspectorClose);
        v.AddChild(head);

        // Places: a compact card (a one-line brief and the actions); the full details open on demand (DJ: panels on demand).
        _inspectorBrief = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
        _inspectorBrief.AddThemeFontSizeOverride("font_size", 14);
        _inspectorBrief.AddThemeColorOverride("font_color", new Color(0.78f, 0.85f, 0.97f));
        v.AddChild(_inspectorBrief);
        _inspectorDetails = MakeButton("Details ▸", () => { _inspectorExpanded = !_inspectorExpanded; ApplyInspectorMode(); }, "Show or hide the full details: sizes, dates, flags, link target, why a folder could not be listed.");
        _inspectorDetails.Flat = true;
        _inspectorDetails.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _inspectorDetails.Visible = false;
        v.AddChild(_inspectorDetails);
        BuildProjectCard(v, _inspectorBrief.GetIndex());

        _inspectorBody = new RichTextLabel
        {
            BbcodeEnabled = true,
            SelectionEnabled = true,
            ScrollActive = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Text = "Click a pedestal or block to inspect it.",
        };
        _inspectorBody.AddThemeFontSizeOverride("normal_font_size", 14);
        _inspectorBody.AddThemeFontSizeOverride("bold_font_size", 14);
        _inspectorBody.AddThemeFontSizeOverride("mono_font_size", 13);
        v.AddChild(_inspectorBody);

        var buttons = new GridContainer { Columns = 2 };
        buttons.AddThemeConstantOverride("h_separation", 6);
        buttons.AddThemeConstantOverride("v_separation", 6);
        _openButton = MakeButton("Open (Enter)", () => OpenRequested?.Invoke(), "Open with the Windows-associated application. Asks first for programs and scripts.");
        _revealButton = MakeButton("Show in folder", () => RevealRequested?.Invoke(), "Open the folder that contains it in File Explorer, with it selected.");
        _parentButton = MakeButton("Parent (Esc)", () => ParentRequested?.Invoke(), "Select the containing directory.");
        _flyButton = MakeButton("Fly to (F)", () => FlyToRequested?.Invoke(), "Bring the selection into view.");
        _copyButton = MakeButton("Copy path", () => CopyPathRequested?.Invoke(), "Copy the full path to the clipboard.");
        foreach (var b in new[] { _openButton, _revealButton, _parentButton, _flyButton, _copyButton })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            buttons.AddChild(b);
        }

        v.AddChild(buttons);
        SetSelectionActions(false, false, false);
    }

    private TextureRect _inspectorIcon = null!;
    private Label _inspectorBrief = null!;
    private Button _inspectorDetails = null!, _inspectorClose = null!;
    private bool _inspectorCompact, _inspectorExpanded, _inspectorWanted = true;

    public bool InspectorVisible => _inspector.Visible;
    public Rect2 InspectorRect => _inspector.GetGlobalRect();
    public Rect2 InspectorDetailsRect => _inspectorDetails.GetGlobalRect();
    public bool InspectorExpanded => _inspectorExpanded;
    public string InspectorTitle => _inspectorTitle.Text;
    public string InspectorBrief => _inspectorBrief.Text;

    /// <summary>
    /// Places: the inspector is a card shown only while something is selected, sized to its content, with the full
    /// details behind "Details ▸" (VIEW-02). The maps keep the full-height panel.
    /// </summary>
    public void SetInspectorCard(bool compact, bool visible, string brief, Texture2D? icon)
    {
        _inspectorCompact = compact;
        _inspectorWanted = visible;
        _inspectorBrief.Text = brief;
        _inspectorIcon.Texture = icon;
        _inspectorIcon.Visible = icon != null;
        _inspectorSwatch.Visible = icon == null;
        ApplyInspectorMode();
    }

    /// <summary>Applies the card (Places) or full-height panel (maps) layout; the offsets match <see cref="BuildInspector"/>.</summary>
    private void ApplyInspectorMode()
    {
        _inspector.Visible = _inspectorWanted;
        _inspectorClose.Visible = _inspectorCompact;
        _inspectorBrief.Visible = _inspectorCompact && _inspectorBrief.Text.Length > 0;
        _inspectorDetails.Visible = _inspectorCompact;
        _inspectorDetails.Text = _inspectorExpanded ? "Details ▾" : "Details ▸";
        _inspectorBody.Visible = !_inspectorCompact || _inspectorExpanded;
        _inspectorBody.FitContent = _inspectorCompact;
        _inspectorBody.SizeFlagsVertical = _inspectorCompact ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill;
        _inspector.SetAnchorsPreset(_inspectorCompact ? Control.LayoutPreset.TopRight : Control.LayoutPreset.RightWide, keepOffsets: false);
        _inspector.GrowHorizontal = Control.GrowDirection.Begin;
        _inspector.OffsetLeft = -380; _inspector.OffsetRight = -10; _inspector.OffsetTop = 70;
        if (!_inspectorCompact) _inspector.OffsetBottom = -10;
        else _inspector.Size = _inspector.Size with { Y = 0 }; // shrink to content (recomputed in _Process)
    }

    private void BuildLegend()
    {
        _legendPanel = new PanelContainer();
        _legendPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _legendPanel.GrowVertical = Control.GrowDirection.Begin;
        _legendPanel.OffsetLeft = 10; _legendPanel.OffsetBottom = -10;
        _root.AddChild(_legendPanel);
        _legendBox = new VBoxContainer();
        _legendBox.AddThemeConstantOverride("separation", 2);
        _legendPanel.AddChild(_legendBox);
    }

    private Button _legacyButton = null!;
    private PanelContainer _legacyPanel = null!;

    /// <summary>The Legacy views drop-down: Places and the two maps, as ordinary buttons (probes click them by rectangle).</summary>
    private void BuildLegacyMenu(ButtonGroup group)
    {
        _legacyPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _root.AddChild(_legacyPanel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _legacyPanel.AddChild(col);
        // AD-92: chosen here, deliberately. V, Tab and M do nothing in the planets; inside a legacy view V returns to
        // Planets and Tab / M move between the legacy views.
        string[] names = ["Places — walk through folder doors", "Classic FSN map", "District map"];
        string[] tips =
        [
            "Places: be inside a folder — files around you, child folders as gates you can walk through. In Places, V returns to Planets (where you stood).",
            "Classic FSN: whole-tree reference map, FSN-inspired (in the legacy views Tab cycles them). The selection is preserved; V returns to Planets.",
            "District: whole-tree reference map, futuristic city (in the legacy views Tab cycles them). The selection is preserved; V returns to Planets.",
        ];
        for (var i = 0; i < 3; i++)
        {
            var index = i;
            _visButtons[index] = new Button { Text = names[i], ToggleMode = true, ButtonGroup = group, TooltipText = tips[i], FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left };
            _visButtons[index].Pressed += () =>
            {
                _legacyPanel.Visible = false;
                ExperienceRequested?.Invoke(index);
            };
            col.AddChild(_visButtons[index]);
        }
    }

    private void ToggleLegacyMenu()
    {
        _legacyPanel.Visible = !_legacyPanel.Visible;
        if (!_legacyPanel.Visible) return;
        var r = _legacyButton.GetGlobalRect();
        _legacyPanel.Position = new Vector2(r.Position.X, r.End.Y + 4);
        _legacyPanel.ResetSize();
        // Drawn above the place bar it overlaps (2026-11-15: it opened underneath, and a click on "Places" landed on "Up").
        _legacyPanel.MoveToFront();
    }

    /// <summary>The Legacy views button (probes open the menu with it before clicking a view).</summary>
    public Rect2 LegacyMenuButtonRect => _legacyButton.GetGlobalRect();

    public bool LegacyMenuOpen => _legacyPanel.Visible;

    private void BuildHelp()
    {
        _help = new PanelContainer { Visible = false };
        _help.SetAnchorsPreset(Control.LayoutPreset.Center);
        _help.GrowHorizontal = Control.GrowDirection.Both;
        _help.GrowVertical = Control.GrowDirection.Both;
        _root.AddChild(_help);
        // The sheet's content is Core's HelpSheet (PLANET-154): headings, key caps and notes in the shared UiText style.
        var text = new RichTextLabel
        {
            BbcodeEnabled = true,
            // A fixed, scrolling area (2026-11-15): the sheet is taller than a 720-pixel window, and with the Learn to play
            // button above it, a self-sizing label pushed the button off the top of the screen. Its size follows the
            // window (FitHelp, PLANET-155).
            FitContent = false,
            ScrollActive = true,
            SelectionEnabled = true,
            CustomMinimumSize = new Vector2(HelpWidth, HelpTextHeight),
            Text = HelpSheet.Bbcode(null),
        };
        text.AddThemeFontSizeOverride("normal_font_size", UiTextStyle.Panel.BodyPixels);
        text.AddThemeFontSizeOverride("bold_font_size", UiTextStyle.Panel.BodyPixels);
        text.AddThemeConstantOverride("line_separation", HelpLineSeparation);
        // The walkthrough is one click away from Help (PLANET-33), above the control sheet nobody has to read.
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        var learn = new Button { Text = "▶ Learn to play (a few minutes of guided play in the sample world)", FocusMode = Control.FocusModeEnum.None };
        learn.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        learn.Pressed += () =>
        {
            _help.Visible = false;
            LearnToPlayRequested?.Invoke();
        };
        // The quick controls strip, on demand (A2): beside Learn to play, the other "show me" in Help.
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        actions.AddChild(learn);
        _quickControlsButton = new Button { Text = ShowQuickControlsText, FocusMode = Control.FocusModeEnum.None, TooltipText = QuickControlsButtonTooltip };
        _quickControlsButton.Pressed += ToggleQuickControlsFromHelp;
        actions.AddChild(_quickControlsButton);
        column.AddChild(actions);
        column.AddChild(text);
        _help.AddChild(column);
        _helpText = text;
        _learnButton = learn;
    }

    private RichTextLabel _helpText = null!;
    private Button _learnButton = null!;

    /// <summary>Help's Learn to play button (starts the walkthrough).</summary>
    public event Action? LearnToPlayRequested;

    /// <summary>Help's Learn to play button (probes click it).</summary>
    public Rect2 LearnToPlayButtonRect => _learnButton.GetGlobalRect();

    /// <summary>Shows which build is running at the end of Help (delivery traceability).</summary>
    public void SetBuildIdentifier(string id) => _helpText.Text = HelpSheet.Bbcode(id);

    // ---- Help's size (viewport units): designed for 1600 × 900 at UI 1.0, fitted to smaller windows and larger scales
    /// <summary>Help's text area as designed: 1100 × 540 (the sheet scrolls inside it).</summary>
    private const float HelpWidth = 1100f, HelpTextHeight = 540f;

    /// <summary>The least room kept round Help, viewport units: the panel never runs off a window's edge.</summary>
    private const float HelpMargin = 16f;

    /// <summary>Extra space between Help's lines, pixels: room for the key caps' backgrounds.</summary>
    private const int HelpLineSeparation = 3;

    /// <summary>The text area's share of the window when it must shrink: what is left after the panel's padding, the
    /// Learn to play button and the gap under it (measured from the live controls, so it holds at any UI scale).</summary>
    private void FitHelp()
    {
        var vp = GetViewport().GetVisibleRect().Size;
        var chrome = _help.GetCombinedMinimumSize() - _helpText.CustomMinimumSize; // padding and the button row
        var (w, h) = PanelFit.Size(HelpWidth + chrome.X, HelpTextHeight + chrome.Y, vp.X, vp.Y, HelpMargin);
        var size = new Vector2(Mathf.Max(0, w - chrome.X), Mathf.Max(0, h - chrome.Y));
        if (size != _helpText.CustomMinimumSize) _helpText.CustomMinimumSize = size;
        // Sized and centred explicitly: a panel under a plain Control does not shrink back when its minimum does.
        _help.Size = _help.GetCombinedMinimumSize();
        _help.Position = ((vp - _help.Size) / 2).Floor();
    }

    /// <summary>Help's panel and text rectangles, viewport units (probes check they fit the window).</summary>
    public Rect2 HelpRect => _help.GetGlobalRect();

    /// <summary>Help's text as shown, plain (probes).</summary>
    public string HelpShownText => _helpText.GetParsedText();

    private void BuildStatsAndToast()
    {
        _stats = new Label { Visible = false };
        _stats.AddThemeFontSizeOverride("font_size", 12);
        _stats.AddThemeColorOverride("font_color", new Color(0.6f, 1f, 0.75f));
        _stats.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0));
        _stats.AddThemeConstantOverride("outline_size", 4);
        _stats.Position = new Vector2(14, 120);
        _root.AddChild(_stats);

        _toastPanel = new PanelContainer { Visible = false };
        _toastPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _toastPanel.GrowHorizontal = Control.GrowDirection.Both;
        _toastPanel.GrowVertical = Control.GrowDirection.Begin;
        _toastPanel.OffsetBottom = -60;
        _root.AddChild(_toastPanel);
        _toast = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(520, 0), HorizontalAlignment = HorizontalAlignment.Center };
        _toastPanel.AddChild(_toast);
    }

    private static Button MakeButton(string text, Action onPress, string tooltip)
    {
        var b = new Button { Text = text, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += onPress;
        return b;
    }

    /// <summary>The first-run hint goes after this long on screen, seconds, whatever the user has done.</summary>
    private const double HintTimeoutSeconds = 60;

    /// <summary>The flight chip turns gold for this long, seconds, after a speed change (wheel), so the new speed is noticed.</summary>
    private const double FlyHighlightSeconds = 1.2;

    /// <summary>The Places card may take at most this fraction of the window height; beyond it the details scroll.</summary>
    private const float InspectorCardMaxViewportFraction = 0.55f;

    /// <summary>The Destinations drawer: at least 160 tall (a few entries), at most 520, and never over the legend.</summary>
    private const float DestinationsMinHeight = 160f, DestinationsMaxHeight = 520f;

    /// <summary>The place bar grows to at most 1000 wide, as long as it stays left of the inspector column.</summary>
    private const float PlaceBarMaxWidth = 1000f;

    /// <summary>Timers (hint, toast, fly highlight) and the per-frame restacking of the left column and the hint.</summary>
    public override void _Process(double delta)
    {
        _clock.Advance(delta);
        var nowS = NowSeconds;
        UpdateQuickControls(nowS); // Hud.QuickControls.cs: the strip's state, its text for the view, and whether it shows
        _flyLabel.AddThemeColorOverride("font_color", nowS < _flyHighlightUntil ? new Color(1f, 0.92f, 0.5f) : new Color(0.75f, 0.95f, 1f));
        if (_toastPanel.Visible && nowS > _toastUntil)
        {
            _toastPanel.Visible = false;
        }

        UpdateCaptureFeedback(nowS); // Hud.Screenshot: expiry and placement
        UpdateReader(); // Hud.Reader: a heading to scroll to once the text is laid out
        if (_help.Visible) FitHelp();
        if (_settingsPanel.Visible) FitSettings(); // Hud.Settings.cs

        // The left column stacks: the place panel grows (connection, problems), Destinations and chips follow it, and
        // Destinations stops above the legend; the hint sits between the legend and the inspector (VISI-01). All in
        // viewport units, so it holds at any UI scale (checked at 1.0 and 1.25).
        // Places: the status strip shows only while something is being scanned; its text is the place bar's tooltip.
        _statusPanel.Visible = !_placesMode || _scanning;
        _placePanel.OffsetTop = _statusPanel.Visible ? 112 : 70; // below the status strip, or straight below the top bar
        if (_inspector.Visible && _inspectorCompact)
        {
            // The card is as tall as its content, never taller than the window allows (it scrolls then).
            var vpH = GetViewport().GetVisibleRect().Size.Y;
            var body = _inspectorBody.Visible ? _inspectorBody.GetContentHeight() : 0;
            _inspectorBody.CustomMinimumSize = new Vector2(0, Mathf.Min(body, vpH * InspectorCardMaxViewportFraction));
            _inspectorBody.ScrollActive = body > vpH * InspectorCardMaxViewportFraction;
            _inspector.Size = _inspector.Size with { Y = 0 };
        }

        if (_placePanel.Visible)
        {
            _crumbScroll.ScrollHorizontal = 1 << 30; // clamped to the end: the current folder stays visible
            var bottom = _placePanel.Position.Y + _placePanel.Size.Y;
            _destPanel.OffsetTop = bottom + 8;
            var legendTop = _legendPanel.Visible ? _legendPanel.Position.Y : GetViewport().GetVisibleRect().Size.Y - 10;
            // The drawer is on demand, so when open it may use most of the column (wide folders have hundreds of entries).
            _destPanel.OffsetBottom = Mathf.Max(_destPanel.OffsetTop + DestinationsMinHeight, Mathf.Min(_destPanel.OffsetTop + DestinationsMaxHeight, legendTop - 8));
            // The place bar is only as wide as it needs, up to the inspector's column.
            var vpW = GetViewport().GetVisibleRect().Size.X;
            _placePanel.OffsetRight = -Mathf.Max(390, vpW - 10 - PlaceBarMaxWidth);
            _flyPanel.OffsetTop = bottom + 8;
            _notePanel.OffsetTop = bottom + 96; // below the fly chip's or problem panel's slot (rationale for 96 not recorded)
            _problemPanel.OffsetTop = bottom + 8;
        }

        if (_hintPanel.Visible)
        {
            var vp = GetViewport().GetVisibleRect().Size;
            var left = _legendPanel.Visible ? _legendPanel.Position.X + _legendPanel.Size.X + 10 : 10;
            var right = _inspector.Visible ? _inspector.Position.X - 10 : vp.X - 10;
            var room = Mathf.Max(200, right - left);
            // As wide as its plain text and the caps' padding, never wider than the room (then it wraps).
            // The widest line (the overview's text has three), plus the caps' padding; the × and the row's gap come off the room.
            var font = _hintLabel.GetThemeFont("normal_font");
            var natural = _hintMarkup.Split('\n').Max(line => font.GetStringSize(UiText.Plain(line), HorizontalAlignment.Left, -1, HintStyle.BodyPixels).X
                + UiText.Keys(line).Count * HintCapExtraPixels) + 4;
            var close = _hintClose.GetCombinedMinimumSize().X + QuickControlsCloseGap;
            _hintLabel.CustomMinimumSize = new Vector2(Mathf.Min(room - 24 - close, natural), 0);
            _hintPanel.Size = _hintPanel.GetCombinedMinimumSize();
            _hintPanel.Position = new Vector2(left + (room - _hintPanel.Size.X) / 2, vp.Y - _hintPanel.Size.Y - 14);        }
    }

    public void SetSource(string text, bool live, string tooltip)
    {
        _sourceBadge.Text = text;
        _sourcePanel.TooltipText = tooltip;
        var sb = (StyleBoxFlat)_root.Theme.GetStylebox("panel", "PanelContainer").Duplicate();
        sb.BgColor = live ? new Color(0.03f, 0.22f, 0.12f, 0.92f) : new Color(0.3f, 0.2f, 0.02f, 0.92f);
        sb.BorderColor = live ? new Color(0.3f, 1f, 0.55f, 0.8f) : new Color(1f, 0.75f, 0.2f, 0.8f);
        sb.ContentMarginTop = 4; sb.ContentMarginBottom = 4;
        _sourcePanel.AddThemeStyleboxOverride("panel", sb);
        _sourceBadge.AddThemeColorOverride("font_color", live ? new Color(0.7f, 1f, 0.8f) : new Color(1f, 0.88f, 0.55f));
    }

    public void SetStatus(string text, double progress01, bool scanning, Color? tint = null)
    {
        _statusLabel.Text = text;
        _statusLabel.AddThemeColorOverride("font_color", tint ?? new Color(0.8f, 0.86f, 0.95f));
        _progress.Value = progress01;
        _progress.Visible = scanning;
        _cancel.Disabled = !scanning;
        _cancel.Visible = scanning;
        _scanning = scanning;
        _placePanel.TooltipText = text;
    }

    /// <summary>Shows which experience is active and adapts the toolbar wording (AD-15).</summary>
    public void SetExperience(int experience)
    {
        for (var i = 0; i < _visButtons.Length; i++) _visButtons[i].SetPressedNoSignal(i == experience);
        var planets = experience == 3;
        var places = experience == 0 || planets;
        _homeButton.TooltipText = places ? "Back to this folder's arrival point (Home). Ctrl+Home: back to the chosen root." : "Recover the home view: root and its first row of children (Home).";
        _overviewButton.Text = places ? "Ascend (B)" : "Overview (B)";
        _overviewButton.TooltipText = places ? "Rise above this place to see its neighbourhood. The whole filesystem is on the maps (M)." : "Bird's-eye view of the whole tree (B).";
        _placePanel.Visible = places;
        _placesMode = places;
        _planetsMode = planets;
        _destPanel.Visible = places && _destOpen;
        ApplyLegendVisibility();
        if (!places) SetInspectorCard(false, true, "", null);
        if (!places) SetAscentChip(null);
        _viewHintMarkup = planets ? PlanetsHintText : places ? PlacesHintText : HintText; // shown by UpdateQuickControls
        _homeButton.Visible = true;
        _overviewButton.Visible = !planets;
        _flightButton.Visible = true;
        _soundButton.Visible = planets; // Hud.Sound.cs: the legacy views make no sound (AD-60)
        if (planets) SetPlanetsOverview(open: false);
        SetPlanetsTelescope(false);
    }

    public void SetQuality(string text) => _quality.Text = "Quality: " + text;

    public void SetInspector(string title, string bbcode, Color swatch)
    {
        _inspectorTitle.Text = title;
        _inspectorBody.Text = bbcode;
        _inspectorSwatch.Color = swatch;
    }

    /// <summary>Nothing selected: every action off (labels and tooltips stay as the last selection left them).</summary>
    public void SetSelectionActions(bool canOpen, bool canReveal, bool canParent)
    {
        _openButton.Disabled = !canOpen;
        _revealButton.Disabled = !canReveal;
        _parentButton.Disabled = !canParent;
    }

    /// <summary>
    /// The card's five actions for the selection, from <see cref="FileScape.Core.Interaction.SelectionActions.For"/>
    /// (PLANET-87, AD-76): each label shows a shortcut only where that key does the same, and a disabled action's tooltip
    /// says why.
    /// </summary>
    public void SetCardActions(FileScape.Core.Interaction.CardActions a)
    {
        foreach (var (button, action) in new[] { (_openButton, a.Open), (_revealButton, a.Reveal), (_parentButton, a.Parent), (_flyButton, a.Fly), (_copyButton, a.Copy) })
        {
            button.Disabled = !action.Enabled;
            button.Text = action.Label;
            button.TooltipText = action.Tooltip;
        }
    }

    /// <summary>
    /// Probes (PLANET-87): the selection card's action buttons as drawn — a stable name, the label (with the shortcut it
    /// shows), whether it is disabled, its tooltip, whether it is visible, and its rectangle (viewport units). Read-only.
    /// </summary>
    public IEnumerable<(string Name, string Text, bool Disabled, string Tooltip, bool Visible, Rect2 Rect)> SelectionActionButtons =>
        new[] { ("open", _openButton), ("reveal", _revealButton), ("parent", _parentButton), ("fly", _flyButton), ("copy", _copyButton), ("enter", _enterButton) }
            .Select(p => (p.Item1, p.Item2.Text, p.Item2.Disabled, p.Item2.TooltipText, p.Item2.IsVisibleInTree(), p.Item2.GetGlobalRect()));

    public void SetLegend(string colorMeaning, IReadOnlyList<(Color Color, string Label)> entries, string heightMeaning, bool markers = true)
    {
        foreach (var c in _legendBox.GetChildren())
        {
            c.QueueFree();
        }

        var title = new Label { Text = colorMeaning };
        title.AddThemeFontSizeOverride("font_size", 13);
        _legendBox.AddChild(title);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        foreach (var (color, label) in entries)
        {
            grid.AddChild(Swatch(color, label));
        }

        _legendBox.AddChild(grid);
        var h = new Label { Text = heightMeaning, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(330, 0) };
        h.AddThemeFontSizeOverride("font_size", 12);
        h.AddThemeColorOverride("font_color", new Color(0.7f, 0.76f, 0.88f));
        _legendBox.AddChild(h);
        if (!markers)
        {
            return; // Places states its gate colours in the entries themselves
        }

        var markerGrid = new GridContainer { Columns = 2 };
        markerGrid.AddThemeConstantOverride("h_separation", 14);
        markerGrid.AddChild(Swatch(Visual.Palette.Problem, "access denied / error"));
        markerGrid.AddChild(Swatch(Visual.Palette.Vanished, "vanished during scan"));
        markerGrid.AddChild(Swatch(Visual.Palette.LinkCyan, "link (not followed)"));
        markerGrid.AddChild(Swatch(Visual.Palette.Cloud, "cloud placeholder"));
        markerGrid.AddChild(Swatch(Visual.Palette.Incomplete, "not scanned / partial"));
        markerGrid.AddChild(Swatch(new Color(0.35f, 0.35f, 0.4f), "hidden / system (dimmed)"));
        _legendBox.AddChild(markerGrid);
    }

    private static Control Swatch(Color color, string label)
    {
        var row = new HBoxContainer();
        row.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(11, 11), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var l = new Label { Text = label };
        l.AddThemeFontSizeOverride("font_size", 12);
        row.AddChild(l);
        return row;
    }

    public void SetStats(string text, bool visible)
    {
        _stats.Visible = visible;
        _stats.Text = text;
    }

    public bool StatsVisible => _stats.Visible;

    public void ToggleHelp()
    {
        _help.Visible = !_help.Visible;
        if (_help.Visible) EndFirstRunHint(); // an on-demand strip only hides while Help is up
        UpdateQuickControlsButton();
    }

    public bool HelpVisible => _help.Visible;

    private Button _openLocationButton = null!;

    /// <summary>The top bar's Open… button on screen (probes open the Locations chooser with it, PLANET-69).</summary>
    public Rect2 OpenLocationButtonRect => _openLocationButton.GetGlobalRect();

    /// <summary>The on-screen rectangle of a visualization button (for input automation that clicks the real toolbar).</summary>
    public Rect2 VisualizationButtonRect(int mapIndex) => _visButtons[mapIndex + 1].GetGlobalRect();

    public Rect2 ExperienceButtonRect(int experience) => _visButtons[experience].GetGlobalRect();

    // ------------------------------------------------------------ hint and flight status

    private PanelContainer _hintPanel = null!;
    /// <summary>The first-run hint (PLANET-153): <see cref="UiText"/> markup, keys as caps; its markup is kept for probes.</summary>
    private RichTextLabel _hintLabel = null!;
    private string _hintMarkup = HintText;
    private PanelContainer _flyPanel = null!;
    private Label _flyLabel = null!;
    private double _hintShownAt;
    private bool _movedOnce, _flewOnce;
    private double _flyHighlightUntil;

    /// <summary>The Planets quick controls on foot (the overview has its own and the telescope its caption's, Hud.QuickControls.cs).</summary>
    public const string PlanetsHintText = "{W A S D} run · drag or {←} {→} look · {Space} jump (again: twirl) · on a launcher: {Space} to fly · {E} look closer · {Enter} open · {Backspace} back · {T} overview · {J} list · {N} sound · {F12} picture · {F1} help";

    /// <summary>The maps' quick controls (<see cref="UiText"/> markup, as the others).</summary>
    public const string HintText = "{W} / {↑} walk  ·  {Shift} run  ·  {Space} jump  ·  hold right mouse to look  ·  {F4} settings (look direction, speed)  ·  {F12} picture  ·  {F1} help";

    /// <summary>The hint's style: 14 px with 12 px caps (<see cref="UiTextStyle.Small"/>).</summary>
    private static UiTextStyle HintStyle => UiTextStyle.Small;

    /// <summary>Room a key cap adds to a line beyond its letters, pixels at 14 px (its two no-break spaces, by measure).</summary>
    private const float HintCapExtraPixels = 8f;

    private void SetHintMarkup(string markup)
    {
        _hintMarkup = markup;
        _hintLabel.Text = UiText.ToBbcode(markup, HintStyle);
    }

    /// <summary>
    /// A note under a setting or a panel's instructions (PLANET-153): a wrapping RichTextLabel for <see cref="UiText"/>
    /// markup in 12 px small print, as tall as its text. Authored text only; a name or path goes through UiText.Lit.
    /// </summary>
    private static RichTextLabel MakeNote(string markup, Color color)
    {
        var l = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Text = UiText.ToBbcode(markup, NoteStyle),
        };
        l.AddThemeFontSizeOverride("normal_font_size", NoteStyle.BodyPixels);
        l.AddThemeFontSizeOverride("bold_font_size", NoteStyle.BodyPixels);
        l.AddThemeColorOverride("default_color", color);
        return l;
    }

    /// <summary>Small print: 12 px with 11 px caps.</summary>
    private static readonly UiTextStyle NoteStyle = new(12, 11, 14, 13);

    private void BuildHintAndFlyChip()
    {
        _hintPanel = new PanelContainer();
        _hintPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _hintPanel.GrowHorizontal = Control.GrowDirection.Both;
        _hintPanel.GrowVertical = Control.GrowDirection.Begin;
        _hintPanel.OffsetBottom = -14;
        _hintPanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hintLabel = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _hintLabel.AddThemeFontSizeOverride("normal_font_size", HintStyle.BodyPixels);
        _hintLabel.AddThemeFontSizeOverride("bold_font_size", HintStyle.BodyPixels);
        _hintLabel.AddThemeColorOverride("default_color", new Color(0.9f, 0.94f, 1f));
        _hintLabel.AddThemeConstantOverride("line_separation", 3); // room for the caps' backgrounds when it wraps
        SetHintMarkup(HintText);
        var hintRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hintRow.AddThemeConstantOverride("separation", (int)QuickControlsCloseGap);
        hintRow.AddChild(_hintLabel);
        // The × (A2): the strip's own dismissal, by mouse only — Esc keeps its layering (popups, Help, the selection).
        _hintClose = MakeButton("×", DismissHint, "Hide the quick controls (Help › Show quick controls brings them back).");
        _hintClose.Flat = true;
        _hintClose.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _hintClose.MouseFilter = Control.MouseFilterEnum.Stop;
        hintRow.AddChild(_hintClose);
        _hintPanel.AddChild(hintRow);
        _root.AddChild(_hintPanel);
        _hintShownAt = NowSeconds;

        _flyPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _flyPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _flyPanel.GrowHorizontal = Control.GrowDirection.Both;
        _flyPanel.OffsetTop = 196; // below the Places breadcrumb panel
        _flyLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _flyLabel.AddThemeFontSizeOverride("font_size", 14);
        _flyPanel.AddChild(_flyLabel);
        _root.AddChild(_flyPanel);
    }

    public bool HintVisible => _hintPanel.Visible;
    public bool FlyChipVisible => _flyPanel.Visible;
    public string FlyChipText => _flyLabel.Text;

    /// <summary>Records that the user moved or flew. The first-run strip goes once they have done both (an on-demand one stays).</summary>
    public void NoteInteraction(bool flew)
    {
        if (flew) _flewOnce = true; else _movedOnce = true;
        if (_movedOnce && _flewOnce) EndFirstRunHint();
    }

    /// <summary>
    /// The flight chip: in Places, height (metres), speed (m/s) and the flight keys; in the maps, speed in world units per
    /// second. <paramref name="highlight"/> flashes it gold briefly (a speed change).
    /// </summary>
    public void SetFlyStatus(bool flying, float speed, bool highlight, bool places = false, bool landing = false, float? altitude = null, bool alongGaze = false)
    {
        _flyPanel.Visible = flying;
        // The flight reminder (FLY-03): what moves you level, what moves you up and down, how to land.
        var move = alongGaze ? "W where you look" : "W A S D level";
        _flyLabel.Text = places
            ? landing ? "LANDING…" : $"✈ {(altitude is { } h ? $"{h:0} m up · " : "")}{speed:0} m/s  ·  {move}  ·  E/Space up · Q/C down  ·  B aerial view  ·  T land"
            : $"FLYING  ·  speed {speed:0.#} u/s (wheel to change, Shift ×3)  ·  release right mouse or Esc to stop";
        if (highlight) _flyHighlightUntil = NowSeconds + FlyHighlightSeconds;
    }

    /// <summary>The Flight toggle: shown in Places only, pressed while flying.</summary>
    public void SetFlightMode(bool places, bool flying, bool landing)
    {
        _flightButton.Visible = places;
        _flightButton.SetPressedNoSignal(flying);
        _flightButton.Text = flying ? (landing ? "✈ Landing…" : "✈ Land (T)") : "✈ Flight (T)";
        _flightButton.TooltipText = FlightTooltip; // the planets reuse this button for the overview
    }

    private const string FlightTooltip = "Equip flight: rise out of the place and fly freely (T). Press again to land safely on foot.";

    /// <summary>On the planets the flight button is the overview (2026-11-11).</summary>
    public void SetPlanetsOverview(bool open)
    {
        _overviewOpen = open; // the quick controls show the overview's own (Hud.QuickControls.cs)
        _flightButton.Visible = true;
        _flightButton.SetPressedNoSignal(open);
        _flightButton.Text = open ? "✧ Back down (T)" : "✧ Overview (T)";
        _flightButton.TooltipText = "The overview: zoom out to every folder FileScape knows, in 3D. Click a world, Enter to land there; T or Esc to come back down.";
    }

    public bool FlightButtonPressed => _flightButton.ButtonPressed;
    public Rect2 FlightButtonRect => _flightButton.GetGlobalRect();

    /// <summary>The toast shown now, or "" (probes: an accepted travel command that does not complete must say why, PLANET-83).</summary>
    public string ToastText => _toastPanel.Visible ? _toast.Text : "";

    /// <summary>A short message above the bottom edge for <paramref name="seconds"/> (default 4.5 s); a new toast replaces the current one.</summary>
    public void Toast(string text, Color? color = null, double seconds = 4.5)
    {
        _toast.Text = text;
        _toast.AddThemeColorOverride("font_color", color ?? new Color(0.9f, 0.95f, 1f));
        _toastPanel.Visible = true;
        _toastUntil = NowSeconds + seconds;
    }

    public Theme UiTheme => _root.Theme;
    public Control UiRoot => _root;
}
