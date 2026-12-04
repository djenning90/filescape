using FileScape.Core.Places;
using FileScape.Core.Interaction;
using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// The user's preferences (CTRL-01..03): loaded at start, applied to mouse look and the walker, saved whenever they
/// change. Under --automate nothing is read or written unless --prefs names a file, so probes never alter DJ's settings.
/// </summary>
public partial class Main
{
    private Preferences _prefs = Preferences.Default;
    private string? _prefsPath;

    /// <summary>
    /// The operating system asks for less animation (Windows: Settings › Accessibility › Visual effects › Animation
    /// effects, off). It decides only for someone who has not chosen a Celestial motion (CMOT-14). Read once, at the first
    /// use; never under --automate, so a journey does not depend on the machine's settings. Null until then.
    /// </summary>
    private bool? _systemReducesMotion;

    public Preferences Preferences => _prefs;

    /// <summary>How many times faster than real the celestial clock runs: 1, or --test-celestial-rate (probes compare times with it).</summary>
    public double CelestialInstrumentRate => _testCelestial.Rate;
    public string? PreferencesPath => _prefsPath;

    /// <summary>
    /// Finds the preferences file (--prefs, else %APPDATA%\FileScape\preferences.json, else none under automation), loads
    /// it (falling back to defaults with a logged reason) and applies it without saving. Prints the <c>[prefs]</c> line.
    /// </summary>
    private void LoadPreferences(CommandLine args)
    {
        _prefsPath = args.PreferencesFile is { Length: > 0 } explicitPath
            ? explicitPath
            : args.Automation == null
                ? System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "FileScape", "preferences.json")
                : null;
        string? problem = null;
        var loaded = _prefsPath != null ? Preferences.Load(_prefsPath, out problem) : Preferences.Default;
        if (problem != null) GD.PrintErr($"[prefs] could not read {_prefsPath}: {problem} — using defaults");
        _systemReducesMotion = args.Automation == null && ReadSystemReducesMotion();
        ApplyPreferences(loaded, save: false);
        LogCelestial();
        _hud.PreferencesChanged += p => SetPreferences(p);
        _hud.SettingsToggled += () => _hud.ToggleSettings();
        GD.Print($"[prefs] {_prefs.Describe()} ({_prefsPath ?? "not saved: automation"})");
        if (_prefsPath != null && System.IO.File.Exists(_prefsPath) && _prefs.WalkSpeed.Value == WalkParams.PreviousDefaultSpeeds.Walk && _prefs.RunSpeed.Value == WalkParams.PreviousDefaultSpeeds.Run)
        {
            // KD-28: saved speeds are never overwritten; the saved pair is the old default, so say what changed, once per start
            // (a toast 3 s after start, shown for 10 s).
            GetTree().CreateTimer(3.0).Timeout += () => _hud.Toast(
                "Places are more compact now. Your saved speeds (walk 8, run 16 m/s) were the old defaults; Settings (F4) → Suggested speeds sets walk 5.5, run 11 m/s.",
                new Color(1f, 0.9f, 0.6f), 10);
        }
    }

    /// <summary>The system's answer, logged as it gives it: 1 asks for less animation, 0 does not, −1 cannot say (Godot's documented values).</summary>
    private static bool ReadSystemReducesMotion()
    {
        var answer = DisplayServer.AccessibilityShouldReduceAnimation();
        GD.Print($"[celestial] the system's wish for less animation: {answer} (1 yes, 0 no, -1 unknown)");
        return answer == 1;
    }

    /// <summary>
    /// Celestial motion (CMOT-14, AD-106): the person's choice, or the system's wish and the game's default when there is
    /// none, given to the planets and shown in Settings. <paramref name="snap"/>: at the start, when there is nothing on screen to ease.
    /// </summary>
    private void ApplyCelestialMotion(bool snap)
    {
        var effective = CelestialMotionSettings.Effective(_prefs.CelestialMotion, _systemReducesMotion == true);
        _planets.SetCelestialMotion(effective, snap);
        _hud.SetCelestialMotion(effective, bySystem: _prefs.CelestialMotion == null && _systemReducesMotion == true);
    }

    /// <summary>One line at the start: what moves, who decided, and from when.</summary>
    private void LogCelestial()
    {
        var c = _planets.CelestialTime;
        var by = _testCelestial.Setting != null ? "--test-celestial" : _prefs.CelestialMotion != null ? "chosen in Settings" : _systemReducesMotion == true ? "not chosen: the system asks for less animation" : "not chosen: the default";
        GD.Print(System.FormattableString.Invariant($"[celestial] motion {CelestialMotionSettings.Key(c.Setting)} ({by}), from {c.Seconds:0.#} s, at {_testCelestial.Rate:0.##} times real time"));
    }

    /// <summary>Preferences and the Settings checkboxes (centres in window pixels) for the OS-level probes' state file.</summary>
    private string StateJsonSettings()
    {
        var scale = GetWindow().ContentScaleFactor;
        var h = _hud.ReverseHorizontalRect.GetCenter() * scale;
        var v = _hud.ReverseVerticalRect.GetCenter() * scale;
        var lv = _hud.LevelViewRect.GetCenter() * scale;
        var row0 = _hud.DestinationsOpen && _hud.DestinationCount > 0 ? _hud.DestinationItemRect(0).GetCenter() * scale : Vector2.Zero;
        return System.FormattableString.Invariant($"\"reverseH\":{(_prefs.ReverseLookHorizontal ? "true" : "false")},\"reverseV\":{(_prefs.ReverseLookVertical ? "true" : "false")},\"levelView\":{(_prefs.LevelViewOnRelease ? "true" : "false")},\"walkSpeed\":{_prefs.WalkSpeed.Value:0.##},\"runSpeed\":{_prefs.RunSpeed.Value:0.##},") +
            System.FormattableString.Invariant($"\"settingsOpen\":{(_hud.SettingsVisible ? "true" : "false")},\"settingsH\":[{h.X:0},{h.Y:0}],\"settingsV\":[{v.X:0},{v.Y:0}],\"settingsLevel\":[{lv.X:0},{lv.Y:0}],\"uiScale\":{scale:0.##},\"gateChip\":\"{JsonEscape(_hud.GateChipText)}\",\"prefsFile\":\"{JsonEscape(_prefsPath ?? "")}\",") +
            System.FormattableString.Invariant($"\"destinationsOpen\":{(_hud.DestinationsOpen ? "true" : "false")},\"legendVisible\":{(_hud.LegendVisible ? "true" : "false")},\"aerialShown\":{(_aerialShown ? "true" : "false")},\"altitude\":{(_place != null ? CameraAltitude : 0):0.##},\"signsNamed\":{_signs.ShownIds.Count},\"islands\":{(_aerialShown ? _aerial.IslandCount : 0)},\"destRow0\":[{row0.X:0},{row0.Y:0}]");
    }

    /// <summary>Applies and saves new preferences (the Settings panel; probes use it only to set up a case).</summary>
    public void SetPreferences(Preferences p) => _ = ApplyPreferences(p, save: true);

    /// <summary>
    /// Normalises and applies preferences (walker speeds, HUD), and saves them when asked and a file is in use; a failed save
    /// is toasted, not fatal, and its reason returned (null: saved, or nothing to save) so a caller's own confirmation can
    /// say the change lasts only until FileScape closes instead of hiding the failure (Main.Screenshot.cs).
    /// </summary>
    private string? ApplyPreferences(Preferences p, bool save)
    {
        _prefs = p.Normalized();
        _walker.SetSpeeds(_prefs.WalkSpeed, _prefs.RunSpeed);
        _hud.SetPreferences(_prefs, _prefsPath);
        _hud.SetScreenshotDestination(ShownScreenshotDestination()); // SHOT-07 (Main.Screenshot.cs)
        ApplySound(loaded: !save); // Main.Sound.cs (PLANET-47)
        ApplyCelestialMotion(snap: !save);
        if (!save || _prefsPath == null) return null;
        try
        {
            _prefs.Save(_prefsPath);
            return null;
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException)
        {
            _hud.Toast($"Settings could not be saved ({e.Message}); they apply until FileScape closes.");
            return e.Message;
        }
    }
}
