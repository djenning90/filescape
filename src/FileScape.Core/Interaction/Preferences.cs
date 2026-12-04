using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Core.Units;
using FileScape.Synth.Compositions;
using FileScape.Synth.Scores;

namespace FileScape.Core.Interaction;

/// <summary>
/// The user's saved preferences (CTRL-01..03): how mouse look turns in Places and how fast walking and running are, the
/// pins, the welcome dialog, whether the sound is off (PLANET-47), which music the Starter Sky plays (PLANET-170, AD-95), how
/// the instruments are voiced (synth 0.6, AD-105), whether the worlds drift round each other (CMOT-14, AD-106) and where
/// screenshots go (SHOT-07, AD-101).
/// Immutable; the app holds the current value and saves it whenever it changes. Unknown or out-of-range values in the
/// file are ignored or clamped, never fatal.
/// </summary>
public sealed record Preferences
{
    /// <summary>
    /// Reverse horizontal mouse look in Places. Off: moving the mouse right turns you right (the usual first-person
    /// convention, the behaviour before 2026-11-05 evening). On: moving the mouse right turns you left, as if dragging
    /// the scene. On by default for this iteration because DJ found the previous direction reversed (KD-20).
    /// </summary>
    public bool ReverseLookHorizontal { get; init; } = true;

    /// <summary>Reverse vertical mouse look in Places. Off: moving the mouse down looks down. On: moving it down looks up. On by default (KD-20).</summary>
    public bool ReverseLookVertical { get; init; } = true;

    /// <summary>
    /// After a mouse look ends (right button released, or a left-button drag let go), ease the view back to level so
    /// you are not left looking at the sky or the ground (CTRL-04). The heading you turned to is kept. On by default.
    /// </summary>
    public bool LevelViewOnRelease { get; init; } = true;

    /// <summary>
    /// Flight: W moves where you look (climbing when looking up, diving when looking down), as before 2026-11-06. Off by
    /// default: W/S/A/D move level and only E/Space and Q/C change height (FLY-03), so looking down from above never
    /// makes you dive.
    /// </summary>
    public bool FlyAlongGaze { get; init; }

    /// <summary>PROM-03: folders the user pinned (full paths). Pinned destinations stand out everywhere they appear.</summary>
    public IReadOnlyList<string> Pins { get; init; } = [];

    /// <summary>Value equality including the pins (a record compares lists by reference).</summary>
    public bool Equals(Preferences? other) =>
        other is not null && ReverseLookHorizontal == other.ReverseLookHorizontal && ReverseLookVertical == other.ReverseLookVertical
        && LevelViewOnRelease == other.LevelViewOnRelease && FlyAlongGaze == other.FlyAlongGaze && WalkSpeed == other.WalkSpeed
        && RunSpeed == other.RunSpeed && ShowWelcome == other.ShowWelcome && SoundMuted == other.SoundMuted && StarterMusic == other.StarterMusic
        && MusicVoicing == other.MusicVoicing && CelestialMotion == other.CelestialMotion
        && string.Equals(ScreenshotFolder, other.ScreenshotFolder, StringComparison.Ordinal) && Pins.SequenceEqual(other.Pins);

    public override int GetHashCode() => HashCode.Combine(ReverseLookHorizontal, ReverseLookVertical, LevelViewOnRelease, FlyAlongGaze, WalkSpeed, RunSpeed, Pins.Count);

    /// <summary>
    /// Returns these preferences with <paramref name="path"/> pinned or unpinned (order kept, no duplicates). Paths are
    /// matched by <see cref="PathIdentity"/>: case-sensitive for Linux and WSL paths, not for Windows paths; a WSL alias
    /// (<c>\\wsl$\</c>) is stored as <c>\\wsl.localhost\</c>.
    /// </summary>
    public Preferences WithPin(string path, bool pinned) => this with
    {
        Pins = pinned
            ? Pins.Contains(path, PathIdentity.Comparer) ? Pins : [.. Pins, PathIdentity.Normalize(path)]
            : Pins.Where(p => !PathIdentity.Same(p, path)).ToList(),
    };

    /// <summary>Whether <paramref name="path"/> is pinned (by <see cref="PathIdentity"/>).</summary>
    public bool IsPinned(string path) => Pins.Contains(path, PathIdentity.Comparer);

    /// <summary>Walking speed on foot (W). The default is <see cref="WalkParams.Default"/>'s.</summary>
    /// <summary>
    /// Offer the welcome dialog (Learn to play / Explore on my own / Don't show this again) at launch (PLANET-33). "Don't
    /// show this again" turns it off; the walkthrough stays one click away in Help.
    /// </summary>
    public bool ShowWelcome { get; init; } = true;

    public MetersPerSecond WalkSpeed { get; init; } = Places.WalkParams.Default.WalkSpeed;

    /// <summary>
    /// The sound is off (PLANET-47, AD-60): the toolbar's speaker button or N. Saved, so someone who silenced FileScape (at
    /// work, late at night) is not surprised by music at the next launch; the app makes a restored mute obvious (the
    /// toolbar's amber "Sound off" button and a toast at start). Off by default.
    /// </summary>
    public bool SoundMuted { get; init; }

    /// <summary>
    /// The music of the Starter Sky and This computer (the hub, PLANET-170, AD-95): Settings → Music. The default is the
    /// seventh pass's strongest candidate (<see cref="StarterThemes.GameDefault"/>); the classic AD-49 music stays one click
    /// away. Stored by name, so an older file (no key) gets the default and a renumbering never changes a saved choice.
    /// </summary>
    public StarterTheme StarterMusic { get; init; } = StarterThemes.GameDefault;

    /// <summary>
    /// How the music's instruments are voiced (synth 0.6, FSND-2, AD-105): Settings → Music → Instrument voicing.
    /// <see cref="InstrumentVoicing.Expressive"/> by default (<see cref="MusicVoicings.GameDefault"/>);
    /// <see cref="InstrumentVoicing.Classic"/> is the sound before synth 0.6, kept for comparison. The same notes either way;
    /// a change applies from the next notes. Stored by name (<see cref="MusicVoicings.Key"/>), so an older file (no key) or an
    /// unknown name gets the default.
    /// </summary>
    public InstrumentVoicing MusicVoicing { get; init; } = MusicVoicings.GameDefault;

    /// <summary>
    /// Whether the worlds drift round each other (CMOT-14, AD-106): Settings → Display → Celestial motion. Null means the
    /// person has not chosen, and then their system's wish for less animation counts
    /// (<see cref="CelestialMotionSettings.Effective"/>); no key is written for it, so a changed game default reaches them.
    /// Stored by name (<see cref="CelestialMotionSettings.Key"/>); an unknown name counts as not chosen.
    /// </summary>
    public CelestialMotionSetting? CelestialMotion { get; init; }

    /// <summary>
    /// The folder screenshots go to (SHOT-06, SHOT-07): Settings → Screenshots → Choose folder…; null is the default,
    /// &lt;Pictures&gt;\FileScape\Screenshots as the OS resolves it (<see cref="Capture.ScreenshotDestination"/>). Kept exactly as
    /// chosen (trimmed). Not checked here: a chosen folder that cannot be written is reported at the capture and never
    /// silently replaced by another.
    /// </summary>
    public string? ScreenshotFolder { get; init; }

    /// <summary>Running speed on foot (Shift held). Never below the walking speed.</summary>
    public MetersPerSecond RunSpeed { get; init; } = Places.WalkParams.Default.RunSpeed;

    /// <summary>
    /// The allowed walking and running speeds: 2 m/s is a stroll; 30 m/s is faster than any human and still integrates
    /// safely (0.25 m per 120 Hz sub-step, under the walker's 0.35 m radius, so it cannot pass through a gate pillar).
    /// </summary>
    public static readonly MetersPerSecond MinSpeed = MetersPerSecond.Of(2f), MaxSpeed = MetersPerSecond.Of(30f);

    public static readonly Preferences Default = new();

    /// <summary>Clamps speeds into range (running never slower than walking), replaces non-finite values, and makes a blank
    /// screenshot folder the default (null).</summary>
    public Preferences Normalized()
    {
        static MetersPerSecond Clamp(MetersPerSecond v, MetersPerSecond fallback) =>
            !v.IsFinite ? fallback : v < MinSpeed ? MinSpeed : v > MaxSpeed ? MaxSpeed : v;

        var walk = Clamp(WalkSpeed, Default.WalkSpeed);
        var run = Clamp(RunSpeed, Default.RunSpeed);
        var shots = string.IsNullOrWhiteSpace(ScreenshotFolder) ? null : ScreenshotFolder.Trim();
        return this with { WalkSpeed = walk, RunSpeed = run < walk ? walk : run, ScreenshotFolder = shots };
    }

    /// <summary>
    /// Settings → Reset to defaults: every preference back to its default except what the person made rather than tuned —
    /// the pins and the chosen screenshot folder (SHOT-07), which a reset of the controls should not throw away.
    /// </summary>
    public Preferences ResetToDefaults() => Default with { Pins = Pins, ScreenshotFolder = ScreenshotFolder };

    /// <summary>
    /// The look change for a mouse movement of <paramref name="screenPixels"/> (physical pixels, x right, y down) at
    /// <paramref name="degreesPerPixel"/>, in the camera conventions (yaw positive = turn left, pitch positive = up;
    /// docs/units.md). Only the mouse mapping is reversed: arrow-key turning and the coordinate conventions are not.
    /// </summary>
    public (Degrees Yaw, Degrees LookPitch) LookDelta(Vector2 screenPixels, float degreesPerPixel)
    {
        var yaw = -screenPixels.X * degreesPerPixel;   // usual: right → turn right (yaw decreases)
        var pitch = -screenPixels.Y * degreesPerPixel; // usual: down → look down
        return (Degrees.Of(ReverseLookHorizontal ? -yaw : yaw), Degrees.Of(ReverseLookVertical ? -pitch : pitch));
    }

    // ------------------------------------------------------------------ persistence (JSON)

    /// <summary>
    /// The preferences file's text. The keys and <c>version</c> are the file format: renaming one silently resets that
    /// preference for everyone (<see cref="FromJson"/> ignores unknown keys). Speeds are rounded to centimetres per second.
    /// </summary>
    public string ToJson()
    {
        var o = new JsonObject
        {
            ["version"] = 1,
            ["reverseLookHorizontal"] = ReverseLookHorizontal,
            ["reverseLookVertical"] = ReverseLookVertical,
            ["levelViewOnRelease"] = LevelViewOnRelease,
            ["flyAlongGaze"] = FlyAlongGaze,
            ["showWelcome"] = ShowWelcome,
            ["soundMuted"] = SoundMuted,
            ["starterMusic"] = StarterThemes.Key(StarterMusic),
            ["musicVoicing"] = MusicVoicings.Key(MusicVoicing),
            ["walkSpeedMetersPerSecond"] = Math.Round(WalkSpeed.Value, 2),
            ["runSpeedMetersPerSecond"] = Math.Round(RunSpeed.Value, 2),
            ["pins"] = new JsonArray([.. Pins.Select(x => (JsonNode)JsonValue.Create(x)!)]),
        };
        if (CelestialMotion is { } cm) o["celestialMotion"] = CelestialMotionSettings.Key(cm); // not chosen writes no key
        if (ScreenshotFolder != null) o["screenshotFolder"] = ScreenshotFolder; // the default writes no key
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Reads preferences; missing fields keep their defaults, malformed text gives the defaults (and <paramref name="problem"/>).</summary>
    public static Preferences FromJson(string json, out string? problem)
    {
        problem = null;
        var p = Default;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o)
            {
                problem = "not a JSON object";
                return p;
            }

            bool? Bool(string k) => o[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
            float? Num(string k) => o[k] is JsonValue v && v.TryGetValue<double>(out var d) ? (float)d : null;
            if (Bool("reverseLookHorizontal") is { } h) p = p with { ReverseLookHorizontal = h };
            if (Bool("reverseLookVertical") is { } vv) p = p with { ReverseLookVertical = vv };
            if (Bool("levelViewOnRelease") is { } lv) p = p with { LevelViewOnRelease = lv };
            if (Bool("flyAlongGaze") is { } fg) p = p with { FlyAlongGaze = fg };
            if (Bool("showWelcome") is { } sw) p = p with { ShowWelcome = sw };
            if (Bool("soundMuted") is { } sm) p = p with { SoundMuted = sm };
            if (o["starterMusic"] is JsonValue smv && smv.TryGetValue<string>(out var smk) && StarterThemes.FromKey(smk) is { } st) p = p with { StarterMusic = st };
            if (o["musicVoicing"] is JsonValue mvv && mvv.TryGetValue<string>(out var mvk) && MusicVoicings.FromKey(mvk) is { } mv) p = p with { MusicVoicing = mv };
            if (o["celestialMotion"] is JsonValue cmv && cmv.TryGetValue<string>(out var cmk) && CelestialMotionSettings.FromKey(cmk) is { } cm) p = p with { CelestialMotion = cm };
            if (o["screenshotFolder"] is JsonValue sfv && sfv.TryGetValue<string>(out var sf) && !string.IsNullOrWhiteSpace(sf)) p = p with { ScreenshotFolder = sf.Trim() };
            if (Num("walkSpeedMetersPerSecond") is { } w) p = p with { WalkSpeed = MetersPerSecond.Of(w) };
            if (Num("runSpeedMetersPerSecond") is { } r) p = p with { RunSpeed = MetersPerSecond.Of(r) };
            if (o["pins"] is JsonArray pins)
            {
                p = p with { Pins = pins.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var t) ? t : null).OfType<string>().Where(t => t.Length > 0).Select(PathIdentity.Normalize).Distinct(PathIdentity.Comparer).ToList() };
            }
        }
        catch (JsonException e)
        {
            problem = e.Message;
        }

        return p.Normalized();
    }

    /// <summary>Loads from <paramref name="path"/>; a missing file is the defaults without a problem.</summary>
    public static Preferences Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            return File.Exists(path) ? FromJson(File.ReadAllText(path), out problem) : Default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
            return Default;
        }
    }

    /// <summary>Writes atomically (temporary file, then replace), creating the folder if needed.</summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, ToJson());
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>A one-line summary for the log and probes (keep its wording: probes may read it).</summary>
    public string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"look H {(ReverseLookHorizontal ? "reversed" : "usual")}, V {(ReverseLookVertical ? "reversed" : "usual")}, level on release {(LevelViewOnRelease ? "on" : "off")}, fly {(FlyAlongGaze ? "along gaze" : "level")}; walk {WalkSpeed.Value:0.#} m/s, run {RunSpeed.Value:0.#} m/s; {Pins.Count} pinned{(SoundMuted ? "; sound off" : "")}{(StarterMusic != StarterThemes.GameDefault ? $"; starter music {StarterThemes.Key(StarterMusic)}" : "")}{(MusicVoicing != MusicVoicings.GameDefault ? $"; voicing {MusicVoicings.Key(MusicVoicing)}" : "")}{(CelestialMotion is { } cm ? $"; celestial motion {CelestialMotionSettings.Key(cm)}" : "")}{(ScreenshotFolder != null ? "; screenshots to a chosen folder" : "")}");
}
