namespace FileScape.Synth;

/// <summary>
/// The voice buses of a <see cref="SynthEngine"/>: how many there are and which one is the effects bus. Every voice mixes
/// into one bus; a generator fades its own buses (its music, crossfades, a sidechain) through
/// <c>SynthEngine.OnBusGains</c>, while the effects bus always plays at gain 1 and takes every note scheduled without a
/// bus. Voices on any other bus count as music for voice stealing (at most <see cref="SynthEngine.MaxMusicVoices"/>).
/// <para>Why it exists: the engine's own music (a host's scores, imported music) needs one bus; a generator such as the
/// FileScape bank needs six (two decks, the flight layer, the effects, two pumped decks).</para>
/// <para>What a change must preserve: the engine sums the buses in index order, so a layout fixes the float order of the
/// mix; a generator must keep its numbering for its output to stay the same.</para>
/// </summary>
/// <param name="BusCount">Buses, at least 1.</param>
/// <param name="EffectsBus">The effects bus's index, 0 … <paramref name="BusCount"/> − 1.</param>
public readonly record struct SynthBusLayout(int BusCount, int EffectsBus)
{
    /// <summary>One bus, the effects bus: the engine's layout for a host's own music.</summary>
    public static SynthBusLayout EffectsOnly { get; } = new(1, 0);
}
