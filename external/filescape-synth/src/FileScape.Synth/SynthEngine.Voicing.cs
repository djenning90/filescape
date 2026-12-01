using FileScape.Synth.Scores;

namespace FileScape.Synth;

/// <summary>
/// The engine's instrument voicing (<see cref="InstrumentVoicing"/>): which treatment of the instrument library its
/// notes get.
/// <para>What a change must preserve: every engine starts at <see cref="DefaultVoicing"/> (Expressive since 0.6: every
/// capability on by default), and an undefined value falls back to it; <see cref="InstrumentVoicing.Classic"/> stays
/// selectable and voices notes by the original code path, untouched, so a Classic engine sounds exactly as 0.5 did. A
/// change applies to notes queued after it (a sounding note keeps its voice); nothing allocates.</para>
/// </summary>
public partial class SynthEngine
{
    /// <summary>The voicing every engine starts with, and what an undefined value falls back to: <see cref="InstrumentVoicing.Expressive"/> (synth 0.6, every capability on).</summary>
    public const InstrumentVoicing DefaultVoicing = InstrumentVoicing.Expressive;

    private InstrumentVoicing _voicing = DefaultVoicing;

    /// <summary>
    /// How the instruments are voiced: <see cref="InstrumentVoicing.Expressive"/> (the default) or
    /// <see cref="InstrumentVoicing.Classic"/> (the 0.5 sound, for comparison). An undefined value is treated as
    /// <see cref="DefaultVoicing"/>. It applies to notes queued after it is set.
    /// </summary>
    public InstrumentVoicing Voicing
    {
        get => _voicing;
        set => _voicing = Enum.IsDefined(value) ? value : DefaultVoicing;
    }
}
