namespace FileScape.Synth.Scores;

/// <summary>
/// How the engine voices its instruments (<see cref="SynthEngine.Voicing"/>, synth 0.6): the expressive treatment with
/// articulate onsets (the default, <see cref="SynthEngine.DefaultVoicing"/>), or the original one, kept selectable for
/// comparison.
/// <para>Why it exists: the 0.5 instruments sound muted at the attack in imported music (slow linear attacks, filters
/// that open late, notes let go before their attack ends). Since 0.6 every capability is on by default (David's direction,
/// 2026-12-01: no library users yet, no backward compatibility), so the improvement is the default and the original
/// sound is a choice a host makes, for comparison.</para>
/// <para>What a change must preserve: <see cref="Classic"/> is ordinal 0 (ordinals are stored and hashed; the default is
/// <see cref="SynthEngine.DefaultVoicing"/>, not the zero value) and renders exactly the samples the instruments gave up
/// to 0.5 (the golden file's "/classic" lines, checked by tools/golden-classic-check.py). Members are appended, never
/// reordered.</para>
/// </summary>
public enum InstrumentVoicing
{
    /// <summary>The instruments as they were up to 0.5: FileScape's original sound, kept for comparison.</summary>
    Classic,

    /// <summary>The instruments with articulate attacks, velocity-dependent brightness and shorter masking tails (0.6; the default).</summary>
    Expressive,
}
