using FileScape.Synth;
using FileScape.Synth.Scores;

namespace FileScape.Core.Music;

/// <summary>
/// FileScape's choice of instrument voicing (synth 0.6, FSND-2, AD-105): the game's default, the names saved in the
/// preferences file (<see cref="Interaction.Preferences.MusicVoicing"/>, key <c>musicVoicing</c>) and in the probes'
/// <c>FILESCAPE_MUSIC_VOICING</c> variable, and the Settings → Music row's titles and tooltips.
/// <para>Why it exists: the synth's <see cref="SynthEngine.Voicing"/> decides how every instrument is voiced (the same notes
/// either way). FileScape plays <see cref="InstrumentVoicing.Expressive"/> by default and keeps
/// <see cref="InstrumentVoicing.Classic"/> (the sound before synth 0.6) one click away, so the change is reversible and can
/// be compared by ear in place.</para>
/// <para>What a change must preserve: the keys are a file format ("expressive", "classic"; people's settings files hold
/// them), so never rename one; an unknown or missing key gives <see cref="GameDefault"/>; the descriptions say only what the
/// voicing changes, not that it sounds better (nobody had listened when this was written, 2026-12-01).</para>
/// </summary>
public static class MusicVoicings
{
    /// <summary>The game's voicing when nothing is chosen: Expressive (David's direction, 2026-12-01: every capability on).</summary>
    public const InstrumentVoicing GameDefault = InstrumentVoicing.Expressive;

    /// <summary>The choices, in the Settings drop-down's order (the default first).</summary>
    public static IReadOnlyList<InstrumentVoicing> All { get; } = [InstrumentVoicing.Expressive, InstrumentVoicing.Classic];

    /// <summary>The saved name of <paramref name="voicing"/>: "expressive" or "classic" (anything else saves as the default's).</summary>
    public static string Key(InstrumentVoicing voicing) => voicing == InstrumentVoicing.Classic ? "classic" : "expressive";

    /// <summary>The voicing a saved name or the probes' variable names (case ignored, spaces trimmed); null when it names none.</summary>
    public static InstrumentVoicing? FromKey(string? key) => key?.Trim().ToLowerInvariant() switch
    {
        "expressive" => InstrumentVoicing.Expressive,
        "classic" => InstrumentVoicing.Classic,
        _ => null,
    };

    /// <summary>The Settings drop-down's title.</summary>
    public static string Title(InstrumentVoicing voicing) => voicing == InstrumentVoicing.Classic ? "Classic" : "Expressive";

    /// <summary>The Settings tooltip: what the voicing does to the sound, plainly.</summary>
    public static string Description(InstrumentVoicing voicing) => voicing == InstrumentVoicing.Classic
        ? "The instruments as FileScape played them before December 2026 (synth 0.5): the same music and cues, voiced as before. Kept so you can compare, or go back if you prefer it."
        : "The default. The same music and cues; the instruments are voiced to speak more clearly: strings, winds and brass start sooner, bells, plucks and drums are brighter when played harder, and shorter, drier tails leave room for the next note. The hazard's lead and the abyss are unchanged.";
}
