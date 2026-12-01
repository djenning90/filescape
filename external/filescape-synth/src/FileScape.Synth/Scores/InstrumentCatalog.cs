namespace FileScape.Synth.Scores;

/// <summary>The broad kind of an instrument in the catalogue (<see cref="InstrumentInfo.Family"/>), for grouping in a UI or a table.</summary>
public enum InstrumentFamily
{
    /// <summary>Piano, organ and other keyboards.</summary>
    Keys,

    /// <summary>Bowed strings: solo instruments, sections and ensembles.</summary>
    Strings,

    /// <summary>Plucked strings: harp, guitar, pizzicato.</summary>
    PluckedStrings,

    /// <summary>Flutes, reeds.</summary>
    Woodwinds,

    /// <summary>Horns, trumpets, brass sections.</summary>
    Brass,

    /// <summary>Bells, mallets and other struck pitched sounds.</summary>
    Bells,

    /// <summary>Sustained pad voices.</summary>
    Pads,

    /// <summary>Synthesiser leads and plucks.</summary>
    SynthLeads,

    /// <summary>Basses, acoustic and synthesised.</summary>
    Basses,

    /// <summary>Drums and other unpitched or fixed-pitch percussion.</summary>
    Percussion,

    /// <summary>Risers, impacts and other effects.</summary>
    Effects,
}

/// <summary>
/// The amplitude envelope of an instrument's main voice, in the engine's own terms (docs/envelopes.md): attack a linear
/// rise to the peak; decay an exponential approach to the sustain level, given as a T60 (the time to close 60 dB of the
/// gap); sustain a level as a fraction of the peak; release an exponential fall to silence from wherever the note is, as
/// a T60.
/// </summary>
/// <param name="Attack">The linear rise from silence to the peak.</param>
/// <param name="Decay">The T60 of the fall from the peak towards <paramref name="Sustain"/>.</param>
/// <param name="Sustain">The held level, a fraction of the peak (0: the note dies away by itself).</param>
/// <param name="Release">The T60 of the fall to silence after the note is let go (meaningless when the voice is struck).</param>
public readonly record struct EnvelopeInfo(TimeSpan Attack, TimeSpan Decay, float Sustain, TimeSpan Release);

/// <summary>
/// One instrument as the catalogue describes it (<see cref="InstrumentCatalog"/>): what it is for, its useful range and
/// its main voice's envelope under a voicing.
/// </summary>
/// <param name="Instrument">The instrument.</param>
/// <param name="Name">A short display name.</param>
/// <param name="Family">Its family.</param>
/// <param name="Struck">True when the note's length does not matter: the sound dies away by itself (a struck or plucked
/// voice, a drum); its sustain and release cannot be overridden.</param>
/// <param name="Envelope">The main voice's envelope (other layers, such as a breath or a bow transient, have their own).</param>
/// <param name="LowestMidi">The lowest note it is voiced for (MIDI).</param>
/// <param name="HighestMidi">The highest note it is voiced for (MIDI).</param>
/// <param name="IntendedUse">One sentence: what it is meant for.</param>
/// <param name="Character">One sentence: how it is made and what it honestly is (a synthesised approximation, not a sample).</param>
public sealed record InstrumentInfo(
    SketchInstrument Instrument,
    string Name,
    InstrumentFamily Family,
    bool Struck,
    EnvelopeInfo Envelope,
    int LowestMidi,
    int HighestMidi,
    string IntendedUse,
    string Character);

/// <summary>
/// The engine's instrument catalogue: every <see cref="SketchInstrument"/>, its family, useful range, intended use and
/// main envelope, under each <see cref="InstrumentVoicing"/>. A player draws its envelope graph from it; docs/instruments.md
/// is checked against it.
/// <para>What a change must preserve: every instrument has exactly one entry per voicing; the envelope described is the
/// one the engine actually voices (tests compare it with the rendered note). Entries are contributed by the partial
/// methods below, one per instrument source file, so the description sits next to the voice it describes.</para>
/// </summary>
public static partial class InstrumentCatalog
{
    private static readonly InstrumentInfo[][] ByVoicing = Build();

    /// <summary>The description of <paramref name="instrument"/> under <paramref name="voicing"/> (default: the engine's, <see cref="SynthEngine.DefaultVoicing"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The instrument or voicing is not defined.</exception>
    public static InstrumentInfo Describe(SketchInstrument instrument, InstrumentVoicing voicing = SynthEngine.DefaultVoicing)
    {
        var table = Table(voicing);
        var i = (int)instrument;
        if (i < 0 || i >= table.Length || table[i] is null) throw new ArgumentOutOfRangeException(nameof(instrument), instrument, "Not an instrument in the catalogue.");
        return table[i];
    }

    /// <summary>Every instrument's description under <paramref name="voicing"/> (default: <see cref="SynthEngine.DefaultVoicing"/>), in instrument order.</summary>
    public static IReadOnlyList<InstrumentInfo> All(InstrumentVoicing voicing = SynthEngine.DefaultVoicing) => Array.AsReadOnly(Table(voicing));

    private static InstrumentInfo[] Table(InstrumentVoicing voicing)
    {
        var v = (int)voicing;
        if (v < 0 || v >= ByVoicing.Length) throw new ArgumentOutOfRangeException(nameof(voicing), voicing, "Not a voicing.");
        return ByVoicing[v];
    }

    private static InstrumentInfo[][] Build()
    {
        var voicings = Enum.GetValues<InstrumentVoicing>();
        var count = Enum.GetValues<SketchInstrument>().Length;
        var tables = new InstrumentInfo[voicings.Length][];
        foreach (var voicing in voicings)
        {
            var entries = new List<InstrumentInfo>(count);
            AddExisting(voicing, entries);
            AddOrchestral(voicing, entries);
            AddElectronic(voicing, entries);
            var table = new InstrumentInfo[count];
            foreach (var e in entries) table[(int)e.Instrument] = e;
            // Instruments not yet described stay null until their source file contributes (Describe then refuses them).
            tables[(int)voicing] = table;
        }

        return tables;
    }

    /// <summary>The instruments up to 0.5 (SynthEngine.Scores.cs, .GeneralInstruments.cs).</summary>
    static partial void AddExisting(InstrumentVoicing voicing, List<InstrumentInfo> into);

    /// <summary>The orchestral instruments added in 0.6.</summary>
    static partial void AddOrchestral(InstrumentVoicing voicing, List<InstrumentInfo> into);

    /// <summary>The electronic instruments added in 0.6.</summary>
    static partial void AddElectronic(InstrumentVoicing voicing, List<InstrumentInfo> into);
}
