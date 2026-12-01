using System.Runtime.CompilerServices;
using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The instruments added for performing general music (imported MIDI files, 2026-12-01): a piano, a drawbar organ, a
// plucked string, a brass voice, the orchestra's oboe as a written instrument, and the kit's clap and rim shot. FileScape's
// own instruments were voiced for its music (bells, pads, the orchestra, the kit); a General MIDI file asks most often
// for pianos, organs, guitars and brass, which had no close stand-in. They are written-score instruments like the others
// (SketchInstrument, voiced through PlaySketchVoices's default branch), built from the existing waves plus one new wave,
// Wave.Drawbar (six harmonic sines), so nothing about the older instruments changes.
// Also here: the voice footprint of every written instrument (VoicesPerNote, EstimatedSoundingSeconds), which an importer
// uses to estimate how many voices a piece needs.
// What a change must preserve: the older instruments' samples (the golden file: nothing here runs for them, and
// Wave.Drawbar renders only its own voices); VoicesPerNote equal to what PlaySketchVoices really starts
// (GeneralInstrumentTests counts them); the Drawbar loop allocates nothing and keeps every rank under 0.45 × the rate.
public partial class SynthEngine
{
    // ---- piano ---------------------------------------------------------------------------------------------------------

    /// <summary>The piano's sustained tone at middle C: T60 seconds of its long (aftersound) decay.</summary>
    private const float PianoDecayAtMiddleCSeconds = 8f;

    /// <summary>The piano's decay halves every this many semitones up (and doubles down): a low string rings far longer than a high one.</summary>
    private const float PianoDecayHalvingSemitones = 24f;

    /// <summary>The shortest and longest piano decays, T60 seconds (the top and bottom of the keyboard).</summary>
    private const float PianoShortestDecaySeconds = 1.5f, PianoLongestDecaySeconds = 20f;

    /// <summary>The piano's bright first sound decays this fraction as fast as the tone under it (the "prompt sound" before the aftersound).</summary>
    private const float PianoPromptDecayShare = 0.3f;

    /// <summary>How fast the damper silences a released key, T60 seconds (short, but not a click).</summary>
    private const float PianoDamperReleaseSeconds = 0.25f;

    /// <summary>The lowest key (MIDI) without a damper: from about G6 up a real piano's strings ring on when the key is let go.</summary>
    private const int PianoFirstUndampedKey = 91;

    /// <summary>The piano tone's second voice, a ratio above the first (1.5 cents): two strings of a unison beating slowly.</summary>
    private static readonly float PianoUnisonRatio = MathF.Pow(2f, 1.5f / 1200f);

    /// <summary>The piano's two voices' gains (linear, before velocity), set by measurement so a full-velocity note peaks about as the bell lead does.</summary>
    private const float PianoPromptGain = 0.05f, PianoToneGain = 0.045f;

    // ---- organ, guitar, brass, oboe ------------------------------------------------------------------------------------

    /// <summary>The organ's gain (linear, before velocity): the ranks are normalised to a peak of 1, a sine of this gain would be ≈ 6 dB louder.</summary>
    private const float OrganGain = 0.07f;

    /// <summary>The organ's attack and release, seconds (the attack's few milliseconds are its key click).</summary>
    private const float OrganAttackSeconds = 0.006f, OrganReleaseSeconds = 0.08f;

    /// <summary>The plucked string's decay at C3 (MIDI 48), T60 seconds; halves every <see cref="PianoDecayHalvingSemitones"/> up.</summary>
    private const float GuitarDecayAtC3Seconds = 4f;

    /// <summary>How long the plucked string's filter takes to close from its bright pluck to its body, seconds.</summary>
    private const float GuitarFilterCloseSeconds = 0.6f;

    /// <summary>The plucked string's gain (linear, before velocity): measured beside the bell and clarinet (a held C4 about 2–4 dB under them, as it decays).</summary>
    private const float GuitarGain = 0.08f;

    /// <summary>How long the brass filter takes to open (the attack's "blat"), seconds.</summary>
    private const float BrassBloomSeconds = 0.07f;

    /// <summary>The brass voice's gain (linear, before velocity).</summary>
    private const float BrassGain = 0.05f;

    /// <summary>The oboe's gain (linear, before velocity; the orchestra's level for it, as the clarinet's is 0.07).</summary>
    private const float OboeGain = 0.06f;

    /// <summary>The highest filter cutoff these instruments ask for, Hz (well under Nyquist at 44.1 kHz; the engine clamps at 0.45 × the rate).</summary>
    private const float GeneralMaxToneHz = 12000f;

    /// <summary>
    /// Every voice of one note of the instruments added for general music (see the file header); called by
    /// PlaySketchVoices for the instruments its own cases do not name. <paramref name="layer"/> is the note's mixer layer
    /// (null: none), <paramref name="hold"/> how long it is held, seconds. Velocity sets the brightness as well as the level.
    /// </summary>
    private void PlayGeneralVoices(SketchInstrument instrument, int midiNote, float velocity, float pan, long at, int g, MusicLayer? layer, float hz, float hold)
    {
        var v = velocity;
        switch (instrument)
        {
            case SketchInstrument.Piano:
            {
                var decay = PianoDecaySeconds(midiNote);
                var release = midiNote >= PianoFirstUndampedKey ? decay : PianoDamperReleaseSeconds;
                // The prompt sound: FM at ratio 1 (every harmonic), deeper and brighter when struck harder, the index
                // falling fast (the hammer's brightness fading), the level decaying at a third of the tone's rate.
                Q(NoteSpec.Bell(hz, ratio: 1f, index: 0.5f + 1.7f * v, indexDecay: 0.35f) with
                {
                    Attack = 0.002f, Decay = decay * PianoPromptDecayShare, Sustain = 0f, Hold = hold, Release = release,
                    Gain = PianoPromptGain * v, ToneHz = MathF.Min(hz * (4f + 10f * v), GeneralMaxToneHz), Pan = pan, Send = 0.3f, Group = g,
                    Transient = true, // the hammer's sound: a shape's decay and sustain shape the aftersound below
                });
                // The aftersound: a nearly pure tone with a little second harmonic (steady FM index), a hair sharp of the first.
                Q(NoteSpec.Bell(hz * PianoUnisonRatio, ratio: 1f, index: 0.2f + 0.25f * v, indexDecay: 0f) with
                {
                    Attack = 0.003f, Decay = decay, Sustain = 0f, Hold = hold, Release = release,
                    Gain = PianoToneGain * v, ToneHz = MathF.Min(hz * 6f, GeneralMaxToneHz), Pan = pan, Send = 0.3f, Group = g,
                });
                break;
            }

            case SketchInstrument.Organ:
                Q(NoteSpec.Tone(Wave.Drawbar, hz) with
                {
                    Attack = OrganAttackSeconds, Decay = 1f, Sustain = 1f, Hold = hold, Release = OrganReleaseSeconds,
                    Gain = OrganGain * v, ToneHz = 8000f, Pan = pan, Send = 0.4f, Group = g,
                });
                break;
            case SketchInstrument.Guitar:
                // One saw through the two-pole filter: opened by the pick (further when played hard), closing over 0.6 s.
                Q(NoteSpec.Saw(hz, 1, 0f, MathF.Min(hz * (3f + 9f * v), GeneralMaxToneHz)) with
                {
                    ToneToHz = MathF.Min(hz * 1.6f, GeneralMaxToneHz), ToneGlide = GuitarFilterCloseSeconds,
                    Attack = 0.002f, Decay = GuitarDecaySeconds(midiNote), Sustain = 0f, Hold = hold, Release = 0.15f,
                    Gain = GuitarGain * v, Pan = pan, Send = 0.3f, Group = g,
                });
                break;
            case SketchInstrument.Brass:
                // Two saws 5 cents apart; the filter opens from just above the pitch to 2.5–7.5 × it in 70 ms and stays.
                Q(NoteSpec.Saw(hz, 2, 5f, MathF.Max(300f, hz * 1.2f)) with
                {
                    ToneToHz = MathF.Min(hz * (2.5f + 5f * v), GeneralMaxToneHz), ToneGlide = BrassBloomSeconds,
                    Attack = 0.025f, Decay = 1.2f, Sustain = 0.8f, Hold = hold, Release = 0.12f,
                    Gain = BrassGain * v, Pan = pan, Send = 0.4f, VibratoHz = 5f, VibratoDepth = 0.0012f, Group = g,
                });
                break;
            case SketchInstrument.Oboe:
                Q(LeadSpec(Lead.Oboe, hz, hold) with { Gain = OboeGain * v, Pan = pan, Group = g });
                break;
            case SketchInstrument.Clap: Snare(SnareKind.Clap, at, v, pan, g); break;
            case SketchInstrument.Rim: Snare(SnareKind.Rim, at, v, pan, g); break;
        }

        // Every voice of the note: on its part's layer when layered (as PlaySketchVoices does), else untagged.
        void Q(NoteSpec spec)
        {
            if (layer is { } l) Enqueue(l, at, spec);
            else Enqueue(at, spec);
        }
    }

    /// <summary>The piano's tone decay (T60 seconds) for <paramref name="midiNote"/>: <see cref="PianoDecayAtMiddleCSeconds"/> at middle C, halving every two octaves up.</summary>
    private static float PianoDecaySeconds(int midiNote) =>
        Math.Clamp(PianoDecayAtMiddleCSeconds * MathF.Pow(2f, (60 - midiNote) / PianoDecayHalvingSemitones), PianoShortestDecaySeconds, PianoLongestDecaySeconds);

    /// <summary>The plucked string's decay (T60 seconds) for <paramref name="midiNote"/>: 4 s at C3, halving every two octaves up, 1–8 s.</summary>
    private static float GuitarDecaySeconds(int midiNote) =>
        Math.Clamp(GuitarDecayAtC3Seconds * MathF.Pow(2f, (48 - midiNote) / PianoDecayHalvingSemitones), 1f, 8f);

    // ---- the drawbar wave ----------------------------------------------------------------------------------------------

    /// <summary>
    /// The organ's registration: the levels of the 16′, 8′, 5⅓′, 4′, 2⅔′ and 2′ ranks as Hammond-style drawer settings
    /// (0 off, 8 full, each step 3 dB): 6-8-0-7-4-5, a principal chorus with a soft sub-octave, at home in hymns, Bach and pop.
    /// </summary>
    private static readonly int[] DrawbarSettings = [6, 8, 0, 7, 4, 5];

    /// <summary>The ranks' pitches as harmonics of the 16′ rank (the wave's phase runs at half the note's pitch).</summary>
    private static readonly int[] DrawbarHarmonics = [1, 2, 3, 4, 6, 8];

    /// <summary>The decibels per drawer step (Hammond's drawbars are about 3 dB apart).</summary>
    private const float DrawbarStepDb = 3f;

    /// <summary>
    /// The highest a rank may sound, as a fraction of the sample rate (cycles per frame): 0.45, just under Nyquist. A rank
    /// at or above it is left out, at the note's start (<c>StartDrawbar</c>) and whenever a bend carries it there while
    /// the note sounds (<see cref="RenderDrawbar"/>, PERFORMER-3), so the organ never aliases.
    /// </summary>
    private const float DrawbarRankLimit = 0.45f;

    /// <summary>
    /// Renders frames <paramref name="i"/>…<paramref name="end"/> (one control period) of a drawbar voice into
    /// <paramref name="mono"/>: the ranks' sines summed at their levels (phase in cycles of the 16′ rank, half the note's
    /// pitch), through the voice's one-pole tone filter. Returns the frame after the last one rendered.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int RenderDrawbar(Voice v, int i, int end, float inc, float amp, float dAmp, float[] mono, ref float phase, ref float lp, float lpA)
    {
        var table = SineTable;
        var subInc = inc * 0.5f;
        float w16 = v.Bar16, w8 = v.Bar8, w513 = v.Bar513, w4 = v.Bar4, w223 = v.Bar223, w2 = v.Bar2;
        // A rank a bend has carried to the limit is left out for this period (the harmonics are DrawbarHarmonics'). The
        // sum is not normalised again: the ranks left sound as they did, the bent-away ones fall silent.
        if (subInc * 8f >= DrawbarRankLimit)
        {
            w2 = 0f;
            if (subInc * 6f >= DrawbarRankLimit) w223 = 0f;
            if (subInc * 4f >= DrawbarRankLimit) w4 = 0f;
            if (subInc * 3f >= DrawbarRankLimit) w513 = 0f;
            if (subInc * 2f >= DrawbarRankLimit) w8 = 0f;
            if (subInc >= DrawbarRankLimit) w16 = 0f;
        }

        var p = phase;
        var y = lp;
        for (; i < end; i++)
        {
            var x = w16 * Sine(table, p) + w8 * Sine(table, 2f * p) + w513 * Sine(table, 3f * p)
                + w4 * Sine(table, 4f * p) + w223 * Sine(table, 6f * p) + w2 * Sine(table, 8f * p);
            p += subInc;
            if (p >= 1f) p -= 1f;
            y += lpA * (x - y);
            mono[i] = y * amp;
            amp += dAmp;
        }

        phase = p;
        lp = y;
        return i;
    }

    /// <summary>The sine table at <paramref name="cycles"/> (any non-negative number of cycles; the fraction is used), linearly interpolated.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Sine(float[] table, float cycles)
    {
        var t = (cycles - (int)cycles) * TableSize;
        var j = (int)t;
        return table[j] + (table[j + 1] - table[j]) * (t - j);
    }

    /// <content>The drawbar voice's start.</content>
    protected sealed partial class Voice
    {
        /// <summary>
        /// The drawbar ranks' levels for this note (reset for every note, whatever its wave): each rank at its drawer
        /// setting, a rank at or above 0.45 × the rate left out (no aliasing), the sum normalised to 1 so the wave's peak
        /// is at most 1.
        /// </summary>
        private void StartDrawbar(int rate)
        {
            Bar16 = Bar8 = Bar513 = Bar4 = Bar223 = Bar2 = 0f;
            if (Wave != Wave.Drawbar) return;
            Span<float> w = stackalloc float[6];
            var sum = 0f;
            for (var k = 0; k < 6; k++)
            {
                var setting = DrawbarSettings[k];
                var rankHz = FreqHz * 0.5f * DrawbarHarmonics[k];
                w[k] = setting == 0 || rankHz >= DrawbarRankLimit * rate ? 0f : MathF.Pow(10f, -(8 - setting) * DrawbarStepDb / 20f);
                sum += w[k];
            }

            var norm = sum > 0 ? 1f / sum : 0f;
            Bar16 = w[0] * norm;
            Bar8 = w[1] * norm;
            Bar513 = w[2] * norm;
            Bar4 = w[3] * norm;
            Bar223 = w[4] * norm;
            Bar2 = w[5] * norm;
        }
    }

    // ---- footprint -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// How many voices of the pool one note of <paramref name="instrument"/> starts under <paramref name="voicing"/> (the
    /// supersaw three, the piano two, a bell one…; the expressive voicing, the default, adds a bow or breath to the violins,
    /// cello, string pad, clarinet and oboe and a pick to the pluck, and the flute's breath is there in both): with
    /// <see cref="EstimatedSoundingSeconds"/>, what an importer uses to estimate the voices a piece needs.
    /// </summary>
    public static int VoicesPerNote(SketchInstrument instrument, InstrumentVoicing voicing = DefaultVoicing) =>
        voicing == InstrumentVoicing.Expressive && instrument is SketchInstrument.Violins or SketchInstrument.Cello or SketchInstrument.StringPad
            or SketchInstrument.Clarinet or SketchInstrument.Oboe or SketchInstrument.Pluck
            ? ClassicVoicesPerNote(instrument) + 1
            : ClassicVoicesPerNote(instrument);

    /// <summary>The voices one note starts at <see cref="InstrumentVoicing.Classic"/> (the 0.6 instruments: in every voicing).</summary>
    private static int ClassicVoicesPerNote(SketchInstrument instrument) => instrument switch
    {
        SketchInstrument.SuperSaw or SketchInstrument.Timpani or SketchInstrument.BigKick => 3,
        SketchInstrument.Flute or SketchInstrument.Unstable or SketchInstrument.Bass or SketchInstrument.SawBass
            or SketchInstrument.Kick or SketchInstrument.Snare or SketchInstrument.Piano or SketchInstrument.Rim
            or SketchInstrument.Violin or SketchInstrument.Viola or SketchInstrument.SoloCello or SketchInstrument.Contrabass
            or SketchInstrument.StringEnsemble or SketchInstrument.TremoloStrings or SketchInstrument.ReeseBass
            or SketchInstrument.TranceLead or SketchInstrument.SawPad or SketchInstrument.TechnoKick
            or SketchInstrument.TechnoClap or SketchInstrument.TechnoHat or SketchInstrument.TechnoOpenHat => 2, // two voices: the older ones' second layer; the 0.6 strings' bow (the bass's rosin), the reese's sub, the trance lead's octave saw, the saw pad's second stack, the techno kick's click, the clap's tail, the hats' metal
        _ => 1,
    };

    /// <summary>
    /// About how long a note of <paramref name="instrument"/> held for <paramref name="lengthSeconds"/> keeps its voices,
    /// seconds from its start: until it is ≈ 40 dB down (two thirds of a T60), where losing it to a newer note is not heard.
    /// Held instruments: the length plus the release; struck ones that ring on their own (harp, kit, timpani): their decay;
    /// struck ones that are damped when let go (piano, marimba, guitar): whichever ends first. Under
    /// <paramref name="voicing"/> (as <see cref="VoicesPerNote"/>): the expressive marimba rings longer in the low register
    /// and the expressive closed hat lasts longer when played hard, so their estimates follow the voicing; every other
    /// expressive change shortens a sound, and the classic figure is kept (an overestimate, the safe side). An estimate for
    /// planning voices, not a promise about the samples.
    /// </summary>
    public static double EstimatedSoundingSeconds(SketchInstrument instrument, int midiNote, double lengthSeconds, InstrumentVoicing voicing = DefaultVoicing)
    {
        const double Audible = 2.0 / 3.0; // ≈ −40 dB of a T60
        var length = Math.Max(0, lengthSeconds);
        double Held(double release) => length + Audible * release;
        double Free(double decay) => Audible * decay;
        double Damped(double decay, double release) => Math.Min(Held(release), Free(decay));
        if (voicing == InstrumentVoicing.Expressive)
        {
            // The expressive marimba's decay follows the pitch, the hat's the velocity (taken at its longest, full velocity);
            // both as voiced in SynthEngine.ExpressiveWorlds.cs.
            if (instrument == SketchInstrument.Marimba) return Damped(MarimbaDecay(MidiHz(midiNote)), ExpressiveMarimbaReleaseSeconds);
            if (instrument == SketchInstrument.Hat) return Free(HatDecaySeconds + HatVelocityDecaySeconds);
        }

        return instrument switch
        {
            SketchInstrument.Bell => Held(0.4),
            SketchInstrument.Glass => Held(0.5),
            SketchInstrument.Marimba => Damped(0.6, 0.3),
            SketchInstrument.Pluck or SketchInstrument.Clarinet or SketchInstrument.Oboe => Held(0.2),
            SketchInstrument.Flute or SketchInstrument.SuperSaw => Held(0.25),
            SketchInstrument.Horn or SketchInstrument.Cello => Held(0.45),
            SketchInstrument.Violins => Held(0.4),
            SketchInstrument.Unstable or SketchInstrument.StringPad => Held(0.7),
            SketchInstrument.Harp => Free(1.4),
            SketchInstrument.Pad => Held(0.8),
            SketchInstrument.Bass or SketchInstrument.AuroraBass or SketchInstrument.Brass => Held(0.12),
            SketchInstrument.SawBass => Held(0.06),
            SketchInstrument.SubBoom => Free(2.0),
            SketchInstrument.Kick => Free(0.32),
            SketchInstrument.BigKick => Free(0.45),
            SketchInstrument.Snare or SketchInstrument.Clap => Free(0.17),
            SketchInstrument.Hat or SketchInstrument.Rim => Free(0.035),
            SketchInstrument.OpenHat => Free(0.22),
            SketchInstrument.Crash => Free(1.5),
            SketchInstrument.Riser => length + Free(0.3),
            SketchInstrument.Timpani => Free(1.1),
            SketchInstrument.AuroraPad => Held(1.4),
            SketchInstrument.AuroraLead => Held(0.35),
            SketchInstrument.Piano => midiNote >= PianoFirstUndampedKey ? Free(PianoDecaySeconds(midiNote)) : Damped(PianoDecaySeconds(midiNote), PianoDamperReleaseSeconds),
            SketchInstrument.Organ => Held(OrganReleaseSeconds),
            SketchInstrument.Guitar => Damped(GuitarDecaySeconds(midiNote), 0.15),
            SketchInstrument.Violin => Held(ViolinProfile.Release),
            SketchInstrument.Viola => Held(ViolaProfile.Release),
            SketchInstrument.SoloCello => Held(SoloCelloProfile.Release),
            SketchInstrument.Contrabass => Held(ContrabassProfile.Release),
            SketchInstrument.StringEnsemble => Held(StringEnsembleProfile.Release),
            SketchInstrument.TremoloStrings => Held(TremoloStringsProfile.Release),
            SketchInstrument.Pizzicato => Free(PizzicatoDecaySeconds(midiNote)),
            SketchInstrument.SubBass => Held(SubBassReleaseSeconds),
            SketchInstrument.AcidBass => Held(0.05),
            SketchInstrument.ReeseBass => Held(0.12),
            SketchInstrument.SynthPluck => Damped(PluckDecaySeconds, 0.15),
            SketchInstrument.TranceLead => Held(0.2),
            SketchInstrument.SawPad => Held(0.9),
            SketchInstrument.TechnoKick => Free(TechnoKickDecaySeconds),
            SketchInstrument.TechnoClap => ClapTailOnsetSeconds + Free(ClapTailDecaySeconds),
            SketchInstrument.TechnoHat => Free(ClosedHatDecaySeconds),
            SketchInstrument.TechnoOpenHat => Free(OpenHatDecaySeconds),
            _ => Held(0.5),
        };
    }
}
