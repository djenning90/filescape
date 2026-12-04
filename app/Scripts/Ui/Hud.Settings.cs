using System.Globalization;
using FileScape.Synth.Compositions;
using FileScape.Core.Interaction;
using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Core.Units;
using Godot;

namespace FileScape.App.Ui;

/// <summary>
/// Settings (CTRL-01..04): mouse-look direction and levelling and walking speeds, saved for next time. Opened from the ⚙ Settings
/// button in the top bar or F4; Esc closes it. Music (AD-95, PLANET-170): which music the Starter Sky and This computer play,
/// a drop-down of <see cref="StarterThemes.All"/> whose choice is heard on the next beat, so it can be judged by ear in place,
/// and the instrument voicing (AD-105), a drop-down of <see cref="MusicVoicings.All"/> heard from the next notes.
/// Display: the quality button and Celestial motion (CMOT-14, AD-106), a drop-down of <see cref="CelestialMotionSettings.All"/>.
/// Screenshots (SHOT-07): where pictures are saved, with Choose folder…, Use default and Show folder (built in Hud.Screenshot.cs).
/// The title and the buttons stay; the settings between them scroll where the window is too short for them all
/// (<see cref="FitSettings"/>; the keyboard's focus is scrolled into view).
/// Reset to defaults keeps the pins and the screenshot folder (<see cref="Preferences.ResetToDefaults"/>).
/// </summary>
public partial class Hud
{
    public event Action<Preferences>? PreferencesChanged;
    public event Action? SettingsToggled;

    private PanelContainer _settingsPanel = null!;
    private VBoxContainer _settingsFrame = null!, _settingsRows = null!;
    private ScrollContainer _settingsScroll = null!;
    private Button _settingsClose = null!;
    private CheckBox _reverseH = null!, _reverseV = null!, _levelView = null!, _flyGaze = null!;
    private HSlider _walkSlider = null!, _runSlider = null!;
    private Label _walkValue = null!, _runValue = null!, _settingsNote = null!;
    private Button _settingsButton = null!;
    private OptionButton _starterMusic = null!, _musicVoicing = null!, _celestialMotion = null!;
    /// <summary>The preferences as last shown: edits start from them, so fields this panel does not show (pins) are kept.</summary>
    private Preferences _shownPrefs = Preferences.Default;

    /// <summary>True while <see cref="SetPreferences"/> fills the controls, so their change events do not echo back as edits.</summary>
    private bool _settingsSync;

    /// <summary>The speed sliders move in steps of 0.5 m/s (within Preferences.MinSpeed…MaxSpeed).</summary>
    private const double SpeedStepMetresPerSecond = 0.5;

    /// <summary>The Music and Celestial motion rows' label column, UI units: wide enough for "Starter Sky and This computer" (≈ 198 at 1.0), so both drop-downs line up.</summary>
    private const float MusicLabelWidth = 205;

    /// <summary>The least room kept above and below Settings, viewport units: as Help's, so neither touches the window's edge.</summary>
    private const float SettingsMargin = 16f;

    /// <summary>Room between the settings and their scroll bar, viewport units.</summary>
    private const int SettingsBarGap = 6;

    /// <summary>The settings' small print colour (notes under the choices, where the preferences are saved).</summary>
    private static readonly Color SettingsNoteColor = new(0.7f, 0.78f, 0.92f);

    public bool SettingsVisible => _settingsPanel.Visible;

    /// <summary>The Settings panel's rectangle, viewport units (probes: no Settings pixels reach a screenshot).</summary>
    public Rect2 SettingsPanelRect => _settingsPanel.GetGlobalRect();
    /// <summary>The part of the panel the settings are seen through and its Close button, viewport units (probes: what is in reach in a short window).</summary>
    public Rect2 SettingsScrollRect => _settingsScroll.GetGlobalRect();

    /// <summary>The settings do not all fit the window, so they scroll.</summary>
    public bool SettingsScrolls => _settingsScroll.GetVScrollBar() is { Visible: true };
    public Rect2 SettingsCloseRect => _settingsClose.GetGlobalRect();
    public Rect2 SettingsButtonRect => _settingsButton.GetGlobalRect();
    public Rect2 ReverseHorizontalRect => _reverseH.GetGlobalRect();
    public Rect2 ReverseVerticalRect => _reverseV.GetGlobalRect();
    public bool ReverseHorizontalChecked => _reverseH.ButtonPressed;
    public bool ReverseVerticalChecked => _reverseV.ButtonPressed;
    public Rect2 LevelViewRect => _levelView.GetGlobalRect();
    public Rect2 FlyGazeRect => _flyGaze.GetGlobalRect();
    public string WalkSpeedText => _walkValue.Text;
    public Rect2 StarterMusicRect => _starterMusic.GetGlobalRect();
    public string StarterMusicText => _starterMusic.Text;
    public string MusicVoicingText => _musicVoicing.Text;

    /// <summary>The Celestial motion drop-down, viewport units, and the choice it shows (probes).</summary>
    public Rect2 CelestialMotionRect => _celestialMotion.GetGlobalRect();
    public string CelestialMotionText => _celestialMotion.Text;

    /// <summary>Whether the Celestial motion drop-down has the keyboard, and whether its list is open (probes).</summary>
    public bool CelestialMotionFocused => _celestialMotion.HasFocus();
    public bool CelestialMotionListOpen => _celestialMotion.GetPopup().Visible;

    /// <summary>Row <paramref name="index"/> of the open Celestial motion list, viewport units (probes click it): the list's height shared evenly by its rows.</summary>
    public Rect2 CelestialMotionListRow(int index)
    {
        var list = _celestialMotion.GetPopup();
        var row = list.Size.Y / (float)CelestialMotionSettings.All.Count;
        return new Rect2(list.Position.X, list.Position.Y + index * row, list.Size.X, row);
    }

    /// <summary>Adds the ⚙ button to the top bar (after Key) and builds the centred, initially hidden panel; it also adopts the Quality button.</summary>
    private void BuildSettings(HBoxContainer topRow)
    {
        _settingsButton = MakeButton("⚙ Settings", () => SettingsToggled?.Invoke(), "Mouse-look direction and walking speed (F4). Saved for next time.");
        topRow.AddChild(_settingsButton);
        topRow.MoveChild(_settingsButton, _keyButton.GetIndex() + 1);

        _settingsPanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(560, 0) };
        _settingsPanel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _settingsPanel.GrowHorizontal = Control.GrowDirection.Both;
        _settingsPanel.GrowVertical = Control.GrowDirection.Both;
        _root.AddChild(_settingsPanel);
        _settingsFrame = new VBoxContainer();
        _settingsFrame.AddThemeConstantOverride("separation", 8);
        _settingsPanel.AddChild(_settingsFrame);
        var title = new Label { Text = "Settings" };
        title.AddThemeFontSizeOverride("font_size", 18);
        _settingsFrame.AddChild(title);
        // Reserve: the scroll bar's room is kept also while there is none. Otherwise the rows get wider without it, a path wraps
        // to fewer lines, the panel shrinks, the bar comes back, and the panel's height never settles.
        _settingsScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Reserve, FollowFocus = true };
        _settingsFrame.AddChild(_settingsScroll);
        var rowsPad = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rowsPad.AddThemeConstantOverride("margin_right", SettingsBarGap);
        _settingsScroll.AddChild(rowsPad);
        var v = _settingsRows = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 8);
        rowsPad.AddChild(v);

        Label Section(string text)
        {
            var l = new Label { Text = text };
            l.AddThemeFontSizeOverride("font_size", 14);
            l.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.6f));
            v.AddChild(l);
            return l;
        }

        Section("Mouse look in Places (hold right mouse, or drag with the left button)");
        _reverseH = new CheckBox { Text = "Reverse left / right — moving the mouse right turns you left", FocusMode = Control.FocusModeEnum.All };
        _reverseV = new CheckBox { Text = "Reverse up / down — moving the mouse down looks up", FocusMode = Control.FocusModeEnum.All };
        _reverseH.TooltipText = "Off: the usual first-person direction (mouse right turns right). On: as if dragging the scene.";
        _reverseV.TooltipText = "Off: the usual direction (mouse down looks down). On: mouse down looks up.";
        _reverseH.Toggled += _ => EmitPreferences();
        _reverseV.Toggled += _ => EmitPreferences();
        _levelView = new CheckBox { Text = "On foot: level the view when you let go (in flight your view stays where you leave it)", FocusMode = Control.FocusModeEnum.All };
        _levelView.TooltipText = "On: releasing the mouse button eases your view back to level in about a third of a second; the direction you turned to is kept. Off: the view stays where you left it.";
        _levelView.Toggled += _ => EmitPreferences();
        v.AddChild(_reverseH);
        v.AddChild(_reverseV);
        v.AddChild(_levelView);
        _flyGaze = new CheckBox { Text = "Flight: W flies where you look (off: W/S/A/D stay level; E/Space up, Q/C down)", FocusMode = Control.FocusModeEnum.All };
        _flyGaze.TooltipText = "Off (default): looking down from above never makes you dive; height changes only with E/Space and Q/C. On: forward follows your gaze, as before.";
        _flyGaze.Toggled += _ => EmitPreferences();
        v.AddChild(_flyGaze);
        var mapNote = MakeNote("The arrow keys always turn the way they point. The maps keep their own mouse controls (orbit, fly), unchanged.", SettingsNoteColor);
        v.AddChild(mapNote);

        Section("Speed on foot in Places (metres per second)");
        (HSlider, Label) SpeedRow(string label, string tooltip)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            var name = new Label { Text = label, CustomMinimumSize = new Vector2(150, 0), TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Pass };
            row.AddChild(name);
            var slider = new HSlider
            {
                MinValue = Preferences.MinSpeed.Value,
                MaxValue = Preferences.MaxSpeed.Value,
                Step = SpeedStepMetresPerSecond,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                FocusMode = Control.FocusModeEnum.All,
                TooltipText = tooltip,
                Scrollable = false, // the wheel scrolls the settings; it must not change a speed on the way past
            };
            row.AddChild(slider);
            var value = new Label { CustomMinimumSize = new Vector2(80, 0), HorizontalAlignment = HorizontalAlignment.Right };
            row.AddChild(value);
            v.AddChild(row);
            slider.ValueChanged += _ => EmitPreferences();
            return (slider, value);
        }

        (_walkSlider, _walkValue) = SpeedRow("Walk (W)", "Walking speed. Default 8 m/s (before 2026-11-05 evening: 4.2 m/s).");
        (_runSlider, _runValue) = SpeedRow("Run (hold Shift)", "Running speed, never below walking. Default 16 m/s (before: 8.4 m/s).");

        Section("Display");
        var qrow = new HBoxContainer();
        qrow.AddThemeConstantOverride("separation", 10);
        qrow.AddChild(_quality);
        var qnote = MakeNote("{F2} toggles it anywhere. Low turns off volumetric fog, reflections and ambient occlusion.", SettingsNoteColor);
        qrow.AddChild(qnote);
        v.AddChild(qrow);
        var crow = new HBoxContainer();
        crow.AddThemeConstantOverride("separation", 10);
        crow.AddChild(new Label { Text = "Celestial motion", CustomMinimumSize = new Vector2(MusicLabelWidth, 0), TooltipText = "Whether the worlds move slowly round each other in the planets' sky and in the overview.", MouseFilter = Control.MouseFilterEnum.Stop });
        // AllowReselect: picking the choice already shown also counts as choosing it, so it no longer follows the default or the system.
        _celestialMotion = new OptionButton { FocusMode = Control.FocusModeEnum.All, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AllowReselect = true };
        foreach (var cm in CelestialMotionSettings.All) _celestialMotion.AddItem(CelestialMotionSettings.Title(cm) + (cm == CelestialMotionSettings.GameDefault ? " (default)" : ""));
        for (var i = 0; i < CelestialMotionSettings.All.Count; i++) _celestialMotion.SetItemTooltip(i, CelestialMotionSettings.Description(CelestialMotionSettings.All[i]));
        // Not through EmitPreferences: that writes every control's value, and changing a speed must not count as choosing this one.
        _celestialMotion.ItemSelected += i => PreferencesChanged?.Invoke(_shownPrefs with { CelestialMotion = CelestialMotionSettings.All[(int)i] });
        crow.AddChild(_celestialMotion);
        v.AddChild(crow);

        Section("Music");
        var mrow = new HBoxContainer();
        mrow.AddThemeConstantOverride("separation", 10);
        mrow.AddChild(new Label { Text = "Starter Sky and This computer", CustomMinimumSize = new Vector2(MusicLabelWidth, 0) });
        _starterMusic = new OptionButton { FocusMode = Control.FocusModeEnum.All, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var t in StarterThemes.All) _starterMusic.AddItem(StarterThemes.Title(t) + (t == StarterThemes.GameDefault ? " (default)" : ""));
        for (var i = 0; i < StarterThemes.All.Count; i++) _starterMusic.SetItemTooltip(i, StarterThemes.Description(StarterThemes.All[i]));
        _starterMusic.ItemSelected += _ => EmitPreferences();
        mrow.AddChild(_starterMusic);
        v.AddChild(mrow);
        var vrow = new HBoxContainer();
        vrow.AddThemeConstantOverride("separation", 10);
        vrow.AddChild(new Label { Text = "Instrument voicing", CustomMinimumSize = new Vector2(MusicLabelWidth, 0), TooltipText = "How the instruments of every world's music and the cues are voiced. The notes are the same either way.", MouseFilter = Control.MouseFilterEnum.Stop });
        _musicVoicing = new OptionButton { FocusMode = Control.FocusModeEnum.All, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var mv in MusicVoicings.All) _musicVoicing.AddItem(MusicVoicings.Title(mv) + (mv == MusicVoicings.GameDefault ? " (default)" : ""));
        for (var i = 0; i < MusicVoicings.All.Count; i++) _musicVoicing.SetItemTooltip(i, MusicVoicings.Description(MusicVoicings.All[i]));
        _musicVoicing.ItemSelected += _ => EmitPreferences();
        vrow.AddChild(_musicVoicing);
        v.AddChild(vrow);
        var mnote = new Label { Text = "A change of music is heard on the next beat while the Starter Sky's music plays; a change of voicing from the next notes. The overview keeps Star Chart Dorian.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        mnote.AddThemeFontSizeOverride("font_size", NoteStyle.BodyPixels); // the settings notes' one style (AD-93)
        mnote.AddThemeColorOverride("font_color", SettingsNoteColor);
        v.AddChild(mnote);

        BuildScreenshotSettings(v, Section); // Hud.Screenshot.cs (SHOT-07)

        // A plain Label: it shows a path (the preferences file), which must render literally.
        _settingsNote = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _settingsNote.AddThemeFontSizeOverride("font_size", NoteStyle.BodyPixels);
        _settingsNote.AddThemeColorOverride("font_color", SettingsNoteColor);
        v.AddChild(_settingsNote);
        var buttons = new HBoxContainer();
        buttons.AddChild(MakeButton("Reset to defaults", () => PreferencesChanged?.Invoke(_shownPrefs.ResetToDefaults()), "Reverse both look directions, level the view on release; walk 5.5 m/s, run 11 m/s. Pins and the screenshot folder are kept."));
        buttons.AddChild(MakeButton("Suggested speeds", () => PreferencesChanged?.Invoke(_shownPrefs with { WalkSpeed = Preferences.Default.WalkSpeed, RunSpeed = Preferences.Default.RunSpeed }), "Walk 5.5 m/s, run 11 m/s: comfortable in the compact places (the old defaults, 8 / 16 m/s, suited the larger places)."));
        buttons.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _settingsClose = MakeButton("Close (Esc)", () => _settingsPanel.Visible = false, "Close. Changes are already saved.");
        buttons.AddChild(_settingsClose);
        _settingsFrame.AddChild(buttons);
        foreach (var b in buttons.GetChildren().OfType<Button>()) b.FocusMode = Control.FocusModeEnum.All; // Tab reaches them (AD-83)
    }

    /// <summary>Shows the current preferences without raising <see cref="PreferencesChanged"/>; <paramref name="savedTo"/> null = not saved (automation).</summary>
    public void SetPreferences(Preferences p, string? savedTo)
    {
        _settingsSync = true;
        _shownPrefs = p;
        _reverseH.ButtonPressed = p.ReverseLookHorizontal;
        _reverseV.ButtonPressed = p.ReverseLookVertical;
        _levelView.ButtonPressed = p.LevelViewOnRelease;
        _flyGaze.ButtonPressed = p.FlyAlongGaze;
        _walkSlider.Value = p.WalkSpeed.Value;
        _runSlider.Value = p.RunSpeed.Value;
        _walkValue.Text = string.Create(CultureInfo.InvariantCulture, $"{p.WalkSpeed.Value:0.0} m/s");
        _runValue.Text = string.Create(CultureInfo.InvariantCulture, $"{p.RunSpeed.Value:0.0} m/s");
        _starterMusic.Selected = Math.Max(0, StarterThemes.All.ToList().IndexOf(p.StarterMusic));
        _starterMusic.TooltipText = StarterThemes.Description(p.StarterMusic);
        _musicVoicing.Selected = Math.Max(0, MusicVoicings.All.ToList().IndexOf(p.MusicVoicing));
        _musicVoicing.TooltipText = MusicVoicings.Description(p.MusicVoicing);
        _settingsNote.Text = savedTo != null ? $"Saved automatically to {savedTo}" : "Not saved: this is a test run (--prefs not given).";
        _settingsSync = false;
    }

    /// <summary>
    /// Shows the Celestial motion in force (Main decides it: a person who has not chosen gets the default or what the
    /// system asks for), without counting as a choice. <paramref name="bySystem"/>: it is Off because the system asks for
    /// less animation, and the tooltip says so.
    /// </summary>
    public void SetCelestialMotion(CelestialMotionSetting setting, bool bySystem)
    {
        _celestialMotion.Selected = Math.Max(0, CelestialMotionSettings.All.ToList().IndexOf(setting));
        _celestialMotion.TooltipText = CelestialMotionSettings.Description(setting)
            + (bySystem ? " It is off because your system asks for less animation; choose Subtle here to have it anyway." : "");
    }

    /// <summary>Raises <see cref="PreferencesChanged"/> with every control's current value except Celestial motion's (its own event); Main saves and applies them (the panel never saves itself).</summary>
    private void EmitPreferences()
    {
        if (_settingsSync) return;
        PreferencesChanged?.Invoke(_shownPrefs with
        {
            ReverseLookHorizontal = _reverseH.ButtonPressed,
            ReverseLookVertical = _reverseV.ButtonPressed,
            LevelViewOnRelease = _levelView.ButtonPressed,
            FlyAlongGaze = _flyGaze.ButtonPressed,
            WalkSpeed = MetersPerSecond.Of((float)_walkSlider.Value),
            RunSpeed = MetersPerSecond.Of((float)_runSlider.Value),
            StarterMusic = StarterThemes.All[Math.Clamp(_starterMusic.Selected, 0, StarterThemes.All.Count - 1)],
            MusicVoicing = MusicVoicings.All[Math.Clamp(_musicVoicing.Selected, 0, MusicVoicings.All.Count - 1)],
        });
    }

    /// <summary>Opens or closes the panel (F4, the ⚙ button); opening brings it to the front, nearly opaque, and dismisses the first-run hint.</summary>
    public void ToggleSettings()
    {
        _settingsPanel.Visible = !_settingsPanel.Visible;
        if (!_settingsPanel.Visible) return;
        // Drawn above every other HUD panel (it was added before them, so they used to cover parts of it), and opaque.
        _settingsPanel.MoveToFront();
        var sb = (StyleBoxFlat)_root.Theme.GetStylebox("panel", "PanelContainer").Duplicate();
        sb.BgColor = new Color(sb.BgColor, 0.98f);
        sb.ContentMarginLeft = sb.ContentMarginRight = 18;
        sb.ContentMarginTop = sb.ContentMarginBottom = 14;
        _settingsPanel.AddThemeStyleboxOverride("panel", sb);
        EndFirstRunHint();
        FitSettings();
        FocusSettings();
    }

    /// <summary>
    /// Gives the settings the height they need, or what the window leaves beside the title, the buttons and the padding,
    /// and centres the panel (each frame while it is open: the window, the UI scale and the wrapped texts change it). At UI
    /// 1.25 in a 1600 × 900 window the title and the Close button used to be outside the window (found 2026-12-03).
    /// </summary>
    private void FitSettings()
    {
        var vp = GetViewport().GetVisibleRect().Size;
        var chrome = _settingsPanel.GetCombinedMinimumSize().Y - _settingsScroll.CustomMinimumSize.Y;
        var rows = _settingsRows.GetCombinedMinimumSize().Y;
        var height = Mathf.Max(0, PanelFit.Width(rows + chrome, vp.Y, SettingsMargin) - chrome);
        if (!Mathf.IsEqualApprox(height, _settingsScroll.CustomMinimumSize.Y)) _settingsScroll.CustomMinimumSize = new Vector2(0, height);
        // Sized and centred explicitly, as Help: a panel under a plain Control does not shrink back when its minimum does.
        _settingsPanel.Size = _settingsPanel.GetCombinedMinimumSize();
        _settingsPanel.Position = ((vp - _settingsPanel.Size) / 2).Floor();
    }

    public void HideSettings() => _settingsPanel.Visible = false;

    /// <summary>
    /// AD-83 (PLANET-116): the open panel's first setting takes the keyboard, so Tab, Shift+Tab and ↑ ↓ move through the
    /// settings, Space or Enter toggles a box or presses a button and ← → move a slider; a panel closing over it gives the
    /// keyboard back here. Its controls take the focus for this (they were mouse-only, so keys reached nothing in it).
    /// </summary>
    public void FocusSettings()
    {
        if (!_settingsPanel.Visible || GetViewport().GuiGetFocusOwner() is { } f && _settingsPanel.IsAncestorOf(f)) return;
        _reverseH.GrabFocus();
    }
}
