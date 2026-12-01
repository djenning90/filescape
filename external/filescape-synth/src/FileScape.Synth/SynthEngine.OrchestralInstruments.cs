using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The orchestral string family added in synth 0.6 (slice INST, INST-1..4): a solo violin, viola and cello, a double bass,
// a string ensemble that speaks, pizzicato and bowed tremolo. The older Violins, Cello and StringPad were voiced for
// FileScape's own music (a section of saws through a fixed low-pass, slow attacks); imported music asks for each string
// instrument by name (General MIDI 40–49) and expects them to differ in register, weight and attack. Each held voice is
// the analog wave (SynthEngine.Analog.cs: a saw stack into a resonant low-pass with its own envelope), used here as a
// bowed string: the filter bites open at the onset and settles, further when played harder (velocity → brightness), a
// short band of noise is the bow (the bass's is lower, the rosin), and the vibrato waits and blooms
// (SynthEngine.Articulation.cs). They are synthesised approximations: no body resonances, no bow-pressure model, no
// samples; the catalogue (InstrumentCatalog) says so.
// The 0.6 instruments are voiced the same in every InstrumentVoicing, with the 0.6 hold rule (ArticulatedHold) and short
// notes' attacks kept inside the note (SpeakingAttack), both in SynthEngine.ExpressiveVoicing.cs.
// What a change must preserve: nothing here runs for an older instrument (PlaySketchVoices branches here only for an
// instrument from FirstLibraryInstrument on), so the golden file is unchanged; VoicesPerNote equals what each note starts
// (at most MaxVoicesPerSketchNote); every voice ends by itself or by its hold (no stuck notes); LibraryEnvelope describes
// the main voice actually queued (InstrumentLibraryTests compare them).
public partial class SynthEngine
{
    /// <summary>The first instrument added in synth 0.6: it and every later one are voiced here and in SynthEngine.ElectronicInstruments.cs.</summary>
    private const SketchInstrument FirstLibraryInstrument = SketchInstrument.Violin;

    /// <summary>
    /// How one bowed instrument is voiced (all held, on the analog wave). Cutoffs: the filter's base is the larger of
    /// <paramref name="CutoffMinHz"/> and <paramref name="CutoffPitchRatio"/> × the pitch; its envelope lifts it by up to
    /// <paramref name="EnvOctaves"/> × (0.4 + 0.6 velocity) octaves, rising over <paramref name="FilterAttack"/> seconds and
    /// settling to <paramref name="FilterSustain"/> of that with T60 <paramref name="FilterDecay"/>.
    /// </summary>
    /// <param name="Unison">Saws in the stack: 1 a solo instrument, 2–3 a section.</param>
    /// <param name="DetuneCents">The outer saws' offset (a section's spread).</param>
    /// <param name="DriftCents">The most each note may sit off true (players' intonation).</param>
    /// <param name="CutoffMinHz">The filter's lowest base, Hz.</param>
    /// <param name="CutoffPitchRatio">The filter's base as a multiple of the pitch.</param>
    /// <param name="EnvOctaves">The filter envelope's lift at full velocity, octaves.</param>
    /// <param name="FilterAttack">The filter's rise (the bow's bite), seconds.</param>
    /// <param name="FilterDecay">The filter's settling, T60 seconds.</param>
    /// <param name="FilterSustain">Where the filter settles, as a share of its lift.</param>
    /// <param name="Resonance">The filter's peak (0..0.95): a hint of body.</param>
    /// <param name="Drive">The drive into the filter (1 clean): rosin and grit.</param>
    /// <param name="Attack">The amplitude's linear rise, seconds.</param>
    /// <param name="Release">The fall after the bow leaves, T60 seconds.</param>
    /// <param name="Send">The reverb send.</param>
    /// <param name="VibratoHz">The vibrato's rate, Hz.</param>
    /// <param name="VibratoDepth">The vibrato's depth (fraction of the pitch; 0.003 ≈ 5 cents).</param>
    /// <param name="VibratoDelay">Seconds before the vibrato begins.</param>
    /// <param name="VibratoRise">Seconds for it to reach its depth.</param>
    /// <param name="Gain">The voice's gain (linear, before velocity), set by measurement against the older string each
    /// replaces in the General MIDI mapping (<see cref="ViolinGain"/> and the others).</param>
    /// <param name="BowShare">The bow noise's gain as a share of the voice's.</param>
    /// <param name="TremoloHz">Bow strokes per second (0: a sustained bow).</param>
    /// <param name="TremoloDepth">How far the level dips between strokes (0..1).</param>
    private readonly record struct BowedProfile(
        int Unison, float DetuneCents, float DriftCents, float CutoffMinHz, float CutoffPitchRatio, float EnvOctaves,
        float FilterAttack, float FilterDecay, float FilterSustain, float Resonance, float Drive, float Attack, float Release,
        float Send, float VibratoHz, float VibratoDepth, float VibratoDelay, float VibratoRise, float Gain, float BowShare,
        float TremoloHz = 0f, float TremoloDepth = 0f);

    /// <summary>The bowed instruments' amplitude decay (T60 seconds) and held level: a bow sustains, settling a little after the onset.</summary>
    private const float BowedDecaySeconds = 1.5f, BowedSustain = 0.85f;

    /// <summary>The share of the filter envelope's lift that does not depend on velocity (the rest grows with it).</summary>
    private const float BowedBrightnessFloor = 0.2f;

    /// <summary>
    /// The bowed instruments' gains (linear, before velocity), matched in loudness to the older instrument each replaces in
    /// the General MIDI mapping, so an imported string piece plays about as loud as it did before 0.6: Violin and Viola
    /// against the Violins (GM 41 with its darker shape), SoloCello against the Cello, Contrabass against the darker Cello,
    /// StringEnsemble and TremoloStrings against the StringPad. Measured on InstrumentEvidence's reference phrase, dry
    /// (2026-12-01; the first 0.6 gains were 2.0–4.4 LU louder: Violin 0.05 +2.5, Viola 0.055 +3.9, SoloCello 0.06 +2.0,
    /// Contrabass 0.075 +3.4, StringEnsemble 0.035 +4.4, TremoloStrings 0.04 +2.5); each now within ±1 LU, which
    /// InstrumentLibraryTests.A_new_string_is_as_loud_as_the_string_it_replaces holds. The pizzicato (against the Harp of GM
    /// 45) measured +0.2 LU and keeps its gain.
    /// </summary>
    private const float ViolinGain = 0.0375f, ViolaGain = 0.035f, SoloCelloGain = 0.0475f, ContrabassGain = 0.05f,
        StringEnsembleGain = 0.021f, TremoloStringsGain = 0.03f;

    private static readonly BowedProfile ViolinProfile = new(
        Unison: 1, DetuneCents: 0f, DriftCents: 2f, CutoffMinHz: 700f, CutoffPitchRatio: 3f, EnvOctaves: 1.8f, FilterAttack: 0.02f,
        FilterDecay: 0.25f, FilterSustain: 0.5f, Resonance: 0.15f, Drive: 1.3f, Attack: 0.04f, Release: 0.22f, Send: 0.35f,
        VibratoHz: 5.8f, VibratoDepth: 0.0045f, VibratoDelay: 0.2f, VibratoRise: 0.35f, Gain: ViolinGain, BowShare: 0.45f);

    private static readonly BowedProfile ViolaProfile = new(
        Unison: 1, DetuneCents: 0f, DriftCents: 2f, CutoffMinHz: 500f, CutoffPitchRatio: 2.6f, EnvOctaves: 1.5f, FilterAttack: 0.025f,
        FilterDecay: 0.3f, FilterSustain: 0.45f, Resonance: 0.22f, Drive: 1.4f, Attack: 0.05f, Release: 0.25f, Send: 0.38f,
        VibratoHz: 5.3f, VibratoDepth: 0.004f, VibratoDelay: 0.22f, VibratoRise: 0.35f, Gain: ViolaGain, BowShare: 0.45f);

    private static readonly BowedProfile SoloCelloProfile = new(
        Unison: 1, DetuneCents: 0f, DriftCents: 2f, CutoffMinHz: 300f, CutoffPitchRatio: 3f, EnvOctaves: 1.6f, FilterAttack: 0.03f,
        FilterDecay: 0.35f, FilterSustain: 0.5f, Resonance: 0.18f, Drive: 1.4f, Attack: 0.055f, Release: 0.3f, Send: 0.38f,
        VibratoHz: 5f, VibratoDepth: 0.0035f, VibratoDelay: 0.25f, VibratoRise: 0.35f, Gain: SoloCelloGain, BowShare: 0.5f);

    private static readonly BowedProfile ContrabassProfile = new(
        Unison: 2, DetuneCents: 4f, DriftCents: 2f, CutoffMinHz: 180f, CutoffPitchRatio: 4f, EnvOctaves: 1.3f, FilterAttack: 0.05f,
        FilterDecay: 0.4f, FilterSustain: 0.45f, Resonance: 0.1f, Drive: 1.5f, Attack: 0.08f, Release: 0.3f, Send: 0.3f,
        VibratoHz: 4.5f, VibratoDepth: 0.003f, VibratoDelay: 0.35f, VibratoRise: 0.4f, Gain: ContrabassGain, BowShare: 0.6f);

    private static readonly BowedProfile StringEnsembleProfile = new(
        Unison: 3, DetuneCents: 9f, DriftCents: 4f, CutoffMinHz: 350f, CutoffPitchRatio: 2.2f, EnvOctaves: 1.4f, FilterAttack: 0.06f,
        FilterDecay: 0.5f, FilterSustain: 0.55f, Resonance: 0.1f, Drive: 1.2f, Attack: 0.08f, Release: 0.4f, Send: 0.5f,
        VibratoHz: 5.2f, VibratoDepth: 0.0025f, VibratoDelay: 0.15f, VibratoRise: 0.3f, Gain: StringEnsembleGain, BowShare: 0.25f);

    private static readonly BowedProfile TremoloStringsProfile = new(
        Unison: 3, DetuneCents: 9f, DriftCents: 4f, CutoffMinHz: 400f, CutoffPitchRatio: 2.4f, EnvOctaves: 1.2f, FilterAttack: 0.03f,
        FilterDecay: 0.4f, FilterSustain: 0.6f, Resonance: 0.1f, Drive: 1.25f, Attack: 0.03f, Release: 0.3f, Send: 0.45f,
        VibratoHz: 0f, VibratoDepth: 0f, VibratoDelay: 0f, VibratoRise: 0f, Gain: TremoloStringsGain, BowShare: 0.3f, TremoloHz: 12f, TremoloDepth: 0.7f);

    /// <summary>The double bass's rosin: low-passed noise at the onset, its cutoff (Hz) falling, gone in ≈ 120 ms (T60).</summary>
    private const float RosinFromHz = 1500f, RosinToHz = 600f, RosinDecaySeconds = 0.12f;

    /// <summary>The pizzicato's decay at C3 (MIDI 48), T60 seconds; halves every two octaves up, within its limits.</summary>
    private const float PizzicatoDecayAtC3Seconds = 1f, PizzicatoShortestDecaySeconds = 0.25f, PizzicatoLongestDecaySeconds = 1.8f;

    /// <summary>The pizzicato's gain (linear, before velocity).</summary>
    private const float PizzicatoGain = 0.07f;

    /// <summary>
    /// Every voice of one note of a 0.6 instrument (see the file header; the electronic ones in
    /// SynthEngine.ElectronicInstruments.cs). Returns false only for an instrument neither file voices.
    /// </summary>
    private bool PlayLibraryVoices(SketchInstrument instrument, int midiNote, float velocity, float pan, float lengthSeconds, long at, int g, MusicLayer? layer, float hz)
    {
        var v = velocity;
        var hold = ArticulatedHold(lengthSeconds);
        switch (instrument)
        {
            case SketchInstrument.Violin: Bowed(ViolinProfile, false); return true;
            case SketchInstrument.Viola: Bowed(ViolaProfile, false); return true;
            case SketchInstrument.SoloCello: Bowed(SoloCelloProfile, false); return true;
            case SketchInstrument.Contrabass: Bowed(ContrabassProfile, true); return true;
            case SketchInstrument.StringEnsemble: Bowed(StringEnsembleProfile, false); return true;
            case SketchInstrument.TremoloStrings: Bowed(TremoloStringsProfile, false); return true;
            case SketchInstrument.Pizzicato:
                // A round pluck: FM at ratio 1 whose index (the brightness of the finger's snap) falls in ≈ 60 ms, deeper
                // when plucked harder; it dies away by itself (no hold), longer in the bass.
                QueueVoice(layer, at, NoteSpec.Bell(hz, ratio: 1f, index: 0.6f + 1.4f * v, indexDecay: 0.06f) with
                {
                    Attack = 0.002f, Decay = PizzicatoDecaySeconds(midiNote), Sustain = 0f, Gain = PizzicatoGain * v,
                    ToneHz = MathF.Min(hz * 6f, 9000f), Pan = pan, Send = 0.35f, Group = g,
                });
                return true;
            default:
                return PlayElectronicVoices(instrument, midiNote, v, pan, hold, at, g, layer, hz);
        }

        void Bowed(in BowedProfile p, bool rosin)
        {
            QueueVoice(layer, at, BowedSpec(p, hz, v, hold) with { Gain = p.Gain * v, Pan = pan, Group = g });
            QueueVoice(layer, at, rosin
                ? NoteSpec.Noise(RosinFromHz, RosinToHz, 0.08f, q: 0.7f, lowpass: true) with { Attack = 0.004f, Decay = RosinDecaySeconds, Gain = p.Gain * v * p.BowShare, Pan = pan, Send = 0.1f, Group = g, Transient = true }
                : BowNoise(hz, p.Gain * v, pan, g, p.BowShare));
        }
    }

    /// <summary>A bowed instrument's main voice for <paramref name="hz"/> at <paramref name="velocity"/>, held <paramref name="hold"/> seconds (gain, pan and group are the caller's).</summary>
    private static NoteSpec BowedSpec(in BowedProfile p, float hz, float velocity, float hold) => new()
    {
        Wave = Wave.Analog, FreqHz = hz, Unison = p.Unison, DetuneCents = p.DetuneCents, DriftCents = p.DriftCents,
        ToneHz = MathF.Min(MathF.Max(p.CutoffMinHz, hz * p.CutoffPitchRatio), ExpressiveMaxToneHz), Resonance = p.Resonance,
        FilterEnvOctaves = p.EnvOctaves * (BowedBrightnessFloor + (1f - BowedBrightnessFloor) * velocity), FilterAttack = p.FilterAttack,
        FilterDecay = p.FilterDecay, FilterSustain = p.FilterSustain, Drive = p.Drive,
        Attack = SpeakingAttack(p.Attack, hold), Decay = BowedDecaySeconds, Sustain = BowedSustain, Hold = hold, Release = p.Release, Send = p.Send,
        VibratoHz = p.VibratoHz, VibratoDepth = p.VibratoDepth, VibratoDelay = p.VibratoDelay, VibratoRise = p.VibratoRise,
        TremoloHz = p.TremoloHz, TremoloDepth = p.TremoloDepth, Group = -1,
    };

    /// <summary>The pizzicato's decay (T60 seconds) for <paramref name="midiNote"/>: 1 s at C3, halving every two octaves up, 0.25–1.8 s.</summary>
    private static float PizzicatoDecaySeconds(int midiNote) =>
        Math.Clamp(PizzicatoDecayAtC3Seconds * MathF.Pow(2f, (48 - midiNote) / PianoDecayHalvingSemitones), PizzicatoShortestDecaySeconds, PizzicatoLongestDecaySeconds);

    /// <summary>
    /// The main voice's envelope of a 0.6 instrument (the same in every voicing), at middle C where it depends on the pitch
    /// (before a short note shortens its attack); for <see cref="InstrumentCatalog"/>.
    /// </summary>
    internal static EnvelopeInfo LibraryEnvelope(SketchInstrument instrument)
    {
        static EnvelopeInfo E(float a, float d, float s, float r) => new(Durations.FromSeconds(a), Durations.FromSeconds(d), s, Durations.FromSeconds(r));
        static EnvelopeInfo B(in BowedProfile p) => E(p.Attack, BowedDecaySeconds, BowedSustain, p.Release);
        return instrument switch
        {
            SketchInstrument.Violin => B(ViolinProfile),
            SketchInstrument.Viola => B(ViolaProfile),
            SketchInstrument.SoloCello => B(SoloCelloProfile),
            SketchInstrument.Contrabass => B(ContrabassProfile),
            SketchInstrument.StringEnsemble => B(StringEnsembleProfile),
            SketchInstrument.TremoloStrings => B(TremoloStringsProfile),
            SketchInstrument.Pizzicato => E(0.002f, PizzicatoDecaySeconds(60), 0f, 0f),
            _ => ElectronicEnvelope(instrument),
        };
    }
}
