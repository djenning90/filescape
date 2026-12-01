using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The expressive voicing (synth 0.6, InstrumentVoicing.Expressive; slice INST, ART-9): a second treatment of the older
// held instruments (bowed strings, winds, horn and brass) aimed at the weaknesses the 0.6 investigation measured in them
// (docs: the voices-and-envelopes map, §14): slow linear attacks that short imported notes never finish, filters that are
// darkest at the onset (the horn opened 350 ms after it), brightness that ignored velocity, high reverb sends and long
// releases whose tails masked the next onset, and no bow or breath transient. Here each changed instrument gets a
// shorter attack, a filter that is brighter for a moment at the onset and settles, velocity-dependent brightness, a
// delayed vibrato, a shorter release and a lower send, and for strings and reeds a short noise transient (bow, breath).
// Short notes keep their attack inside the note (SpeakingAttack) and lose less of their length to the articulation gap
// (ArticulatedHold). The struck, plucked and synth leads and the kit have their own, smaller expressive changes (slice
// WORLDS, SynthEngine.ExpressiveWorlds.cs: velocity brightness, onset bite or pick, drier); the pads and the hazard world's
// Unstable lead are voiced exactly as at Classic. The 0.6 instruments (SynthEngine.OrchestralInstruments.cs,
// .ElectronicInstruments.cs) use the same rules in both voicings. Also here: the instance lead path for generators
// (VoicedLead, EnqueueOnsetTransient), so a generator's own music (the FileScape bank's worlds) can be voiced too.
// What a change must preserve: at Classic nothing here runs (PlaySketchVoices branches here only for a 0.6 instrument or
// a non-Classic voicing; VoicedLead returns LeadSpec unchanged; EnqueueOnsetTransient queues nothing), so the golden
// file's "/classic" lines stay the 0.5 lines (tools/golden-classic-check.py); Expressive is the default since 0.6; Unstable is never changed here (the hazard character); each changed instrument's loudness stays
// near its Classic loudness (the instrument evidence report measures it: within about ±1 dB LUFS on the reference
// phrase); at most MaxVoicesPerSketchNote voices per note.
public partial class SynthEngine
{
    // ---- the hold rule for short notes ----------------------------------------------------------------------------------

    /// <summary>The longest gap a held note leaves before its written end so a repeated note re-articulates, seconds (the classic rule's fixed 20 ms).</summary>
    private const float ExpressiveGapSeconds = 0.02f;

    /// <summary>The most of a short note's length the gap may take (a 50 ms note keeps 40 ms rather than the classic 40 ms floor of a 30 ms hold).</summary>
    private const float ExpressiveGapShare = 0.2f;

    /// <summary>The shortest a held note is held, seconds (the classic rule's floor is 40 ms, longer than a fast 32nd).</summary>
    private const float ExpressiveMinimumHoldSeconds = 0.025f;

    /// <summary>The share of a short note's hold within which its attack must finish, so the note reaches its peak and speaks.</summary>
    private const float SpeakingAttackShare = 0.4f;

    /// <summary>The shortest attack a held voice is given when a short note shortens it, seconds (still not a click).</summary>
    private const float MinimumSpeakingAttackSeconds = 0.004f;

    /// <summary>
    /// How long a held note of <paramref name="lengthSeconds"/> is held under the 0.6 rule: the written length less a gap of
    /// at most 20 ms and at most a fifth of the note, and at least 25 ms.
    /// </summary>
    private static float ArticulatedHold(float lengthSeconds) =>
        MathF.Max(ExpressiveMinimumHoldSeconds, lengthSeconds - MathF.Min(ExpressiveGapSeconds, ExpressiveGapShare * lengthSeconds));

    /// <summary><paramref name="attackSeconds"/>, shortened when needed so it ends within <see cref="SpeakingAttackShare"/> of <paramref name="holdSeconds"/> (a short note reaches its peak).</summary>
    private static float SpeakingAttack(float attackSeconds, float holdSeconds) =>
        holdSeconds <= 0f ? attackSeconds : MathF.Min(attackSeconds, MathF.Max(MinimumSpeakingAttackSeconds, SpeakingAttackShare * holdSeconds));

    // ---- shared expressive constants -----------------------------------------------------------------------------------

    /// <summary>The filter cutoff at velocity 0, as a share of the instrument's own (velocity 1 gives floor + span): softer is darker, harder brighter.</summary>
    private const float VelocityBrightnessFloor = 0.6f, VelocityBrightnessSpan = 0.8f;

    /// <summary>How much brighter than its settled cutoff a held voice starts (the onset's bite), as a ratio.</summary>
    private const float OnsetBrightnessRatio = 1.6f;

    /// <summary>How long the onset's brightness takes to settle, seconds (an exponential sweep of the tone filter).</summary>
    private const float OnsetSettleSeconds = 0.12f;

    /// <summary>The velocity a generator's lead note is voiced at for brightness when it gives none (its gain carries its dynamics).</summary>
    protected const float GeneratedLeadVelocity = 0.8f;

    /// <summary>The highest cutoff the expressive voices ask for, Hz (the engine clamps at 0.45 × the rate).</summary>
    private const float ExpressiveMaxToneHz = 12000f;

    /// <summary>A bow's noise at the onset of a string note: its level as a share of the note's gain, its band's centre as a multiple of the pitch (capped), seconds of decay (T60).</summary>
    private const float BowNoiseShare = 0.5f, BowNoisePitchRatio = 4f, BowNoiseMaxHz = 6000f, BowNoiseMinHz = 1200f, BowNoiseDecaySeconds = 0.09f;

    /// <summary>A reed's breath at the onset (clarinet, oboe): its level as a share of the note's gain, its band's centre as a multiple of the pitch, seconds of decay (T60).</summary>
    private const float ReedBreathShare = 0.18f, ReedBreathPitchRatio = 3f, ReedBreathDecaySeconds = 0.06f;

    /// <summary>The cutoff of the expressive brightness for <paramref name="baseHz"/> at <paramref name="velocity"/>.</summary>
    private static float VelocityTone(float baseHz, float velocity) => MathF.Min(baseHz * (VelocityBrightnessFloor + VelocityBrightnessSpan * velocity), ExpressiveMaxToneHz);

    // ---- the expressive envelopes (for the catalogue) -------------------------------------------------------------------

    /// <summary>
    /// The expressive envelope of an older instrument's main voice (before a short note shortens its attack), or null for an
    /// instrument the expressive voicing leaves as at Classic. For <see cref="InstrumentCatalog"/>'s Expressive entries.
    /// </summary>
    internal static EnvelopeInfo? ExpressiveEnvelope(SketchInstrument instrument)
    {
        static EnvelopeInfo E(float a, float d, float s, float r) => new(Durations.FromSeconds(a), Durations.FromSeconds(d), s, Durations.FromSeconds(r));
        return instrument switch
        {
            SketchInstrument.Violins => E(ViolinsAttack, HeldDecay, HeldSustain, ViolinsRelease),
            SketchInstrument.Cello => E(CelloAttack, HeldDecay, HeldSustain, CelloRelease),
            SketchInstrument.StringPad => E(StringPadAttack, HeldDecay, HeldSustain, StringPadRelease),
            SketchInstrument.Horn => E(HornAttack, HeldDecay, HeldSustain, HornRelease),
            SketchInstrument.Flute => E(FluteAttack, HeldDecay, WindSustain, FluteRelease),
            SketchInstrument.Clarinet => E(ClarinetAttack, HeldDecay, WindSustain, ClarinetRelease),
            SketchInstrument.Oboe => E(OboeAttack, HeldDecay, WindSustain, OboeRelease),
            SketchInstrument.Brass => E(BrassExpressiveAttack, BrassDecay, BrassSustain, BrassRelease),
            // Slice WORLDS (SynthEngine.ExpressiveWorlds.cs): the struck and synth leads' shorter releases, the marimba's
            // pitch-dependent ring at middle C, and the closed hat's velocity-dependent decay at full velocity.
            SketchInstrument.Bell => E(0.004f, 0.8f, 0.32f, BellRelease),
            SketchInstrument.Glass => E(0.002f, 0.9f, 0.25f, GlassRelease),
            SketchInstrument.Marimba => E(0.002f, MarimbaDecay(MidiHz(InstrumentCatalog.DescribedMidiNote)), 0f, 0.3f),
            SketchInstrument.Pluck => E(0.003f, 0.4f, 0.3f, PluckRelease),
            SketchInstrument.SuperSaw => E(0.006f, 0.6f, 0.55f, SuperSawRelease),
            SketchInstrument.Hat => E(0.0005f, HatDecaySeconds + HatVelocityDecaySeconds, 0f, StruckFactoryReleaseSeconds),
            _ => null,
        };
    }

    // The expressive envelopes, seconds (attack linear; decay and release T60), and the held levels.
    private const float HeldDecay = 1.5f, HeldSustain = 0.85f, WindSustain = 0.8f;
    private const float ViolinsAttack = 0.03f, ViolinsRelease = 0.25f, CelloAttack = 0.035f, CelloRelease = 0.3f;
    private const float StringPadAttack = 0.12f, StringPadRelease = 0.45f;
    private const float HornAttack = 0.035f, HornRelease = 0.3f;
    private const float FluteAttack = 0.03f, FluteRelease = 0.2f, ClarinetAttack = 0.025f, ClarinetRelease = 0.15f, OboeAttack = 0.02f, OboeRelease = 0.15f;
    private const float BrassExpressiveAttack = 0.018f, BrassDecay = 1.2f, BrassSustain = 0.8f, BrassRelease = 0.12f;

    /// <summary>Where the expressive horn's filter starts (a multiple of the pitch) and how long it takes to open, seconds.</summary>
    private const float HornOnsetPitchRatio = 1.8f, HornOpenSeconds = 0.04f;

    // The expressive reverb sends (the classic ones were 0.55–0.7; their ≈ 1 s tails masked the next onset).
    private const float StringsSend = 0.42f, StringPadSend = 0.45f, HornSend = 0.45f, WindSend = 0.42f, BrassExpressiveSend = 0.35f;

    // The delayed vibratos: seconds before they begin, seconds to reach depth.
    private const float StringVibratoDelay = 0.18f, WindVibratoDelay = 0.22f, HornVibratoDelay = 0.25f, VibratoRiseSeconds = 0.3f;

    /// <summary>
    /// The expressive spec of a lead instrument's main voice held <paramref name="hold"/> seconds at
    /// <paramref name="velocity"/> (gain, pan and group are the caller's), or <see cref="LeadSpec"/>'s for a lead the
    /// expressive voicing does not change (the bells, the supersaw, the liquid and unstable leads…).
    /// </summary>
    private static NoteSpec ExpressiveLeadSpec(Lead lead, float hz, float hold, float velocity)
    {
        switch (lead)
        {
            case Lead.Violins:
            {
                var tone = VelocityTone(2400f, velocity);
                return NoteSpec.Saw(hz, 3, 8f, MathF.Min(tone * OnsetBrightnessRatio, ExpressiveMaxToneHz)) with
                {
                    ToneToHz = tone, ToneGlide = OnsetSettleSeconds, Attack = SpeakingAttack(ViolinsAttack, hold), Decay = HeldDecay, Sustain = HeldSustain,
                    Hold = hold, Release = ViolinsRelease, Send = StringsSend, VibratoHz = 5.5f, VibratoDepth = 0.003f, VibratoDelay = StringVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            }

            case Lead.Cello:
            {
                var tone = VelocityTone(1700f, velocity);
                return NoteSpec.Saw(hz, 3, 7f, MathF.Min(tone * OnsetBrightnessRatio, ExpressiveMaxToneHz)) with
                {
                    ToneToHz = tone, ToneGlide = OnsetSettleSeconds, Attack = SpeakingAttack(CelloAttack, hold), Decay = HeldDecay, Sustain = HeldSustain,
                    Hold = hold, Release = CelloRelease, Send = StringsSend, VibratoHz = 5f, VibratoDepth = 0.003f, VibratoDelay = StringVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            }

            case Lead.Horn:
            {
                // The filter opens at the onset (from 1.8 × the pitch, in 40 ms) to a cutoff that rises with the pitch and the
                // velocity, instead of from 380 Hz to 1200 Hz over 350 ms; the horn stays mellower than the brass.
                var open = Math.Clamp(hz * (2.2f + 2.8f * velocity), 900f, 3200f);
                return NoteSpec.Saw(hz, 2, 4f, MathF.Min(MathF.Max(380f, hz * HornOnsetPitchRatio), open)) with
                {
                    ToneToHz = open, ToneGlide = HornOpenSeconds, Attack = SpeakingAttack(HornAttack, hold), Decay = HeldDecay, Sustain = HeldSustain, Hold = hold,
                    Release = HornRelease, Send = HornSend, VibratoHz = 4.5f, VibratoDepth = 0.0015f, VibratoDelay = HornVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            }

            case Lead.Flute:
                return NoteSpec.Tone(Wave.Sine, hz) with
                {
                    Attack = SpeakingAttack(FluteAttack, hold), Decay = HeldDecay, Sustain = WindSustain, Hold = hold, Release = FluteRelease, Send = WindSend,
                    ToneHz = 3000, VibratoHz = 5f, VibratoDepth = 0.003f, VibratoDelay = WindVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            case Lead.Clarinet:
            {
                var tone = VelocityTone(1900f, velocity);
                return NoteSpec.Tone(Wave.SoftSquare, hz) with
                {
                    ToneHz = MathF.Min(tone * OnsetBrightnessRatio, ExpressiveMaxToneHz), ToneToHz = tone, ToneGlide = OnsetSettleSeconds,
                    Attack = SpeakingAttack(ClarinetAttack, hold), Decay = HeldDecay, Sustain = WindSustain, Hold = hold, Release = ClarinetRelease, Send = WindSend,
                    VibratoHz = 4.5f, VibratoDepth = 0.002f, VibratoDelay = WindVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            }

            case Lead.Oboe:
                // Velocity deepens the FM (a brighter, reedier tone when played harder).
                return NoteSpec.Bell(hz, ratio: 1f, index: 0.9f * (VelocityBrightnessFloor + VelocityBrightnessSpan * velocity), indexDecay: 0f) with
                {
                    Attack = SpeakingAttack(OboeAttack, hold), Decay = HeldDecay, Sustain = WindSustain, Hold = hold, Release = OboeRelease, Send = WindSend,
                    ToneHz = 3200, VibratoHz = 5.5f, VibratoDepth = 0.0025f, VibratoDelay = WindVibratoDelay, VibratoRise = VibratoRiseSeconds,
                };
            default:
                // The struck, plucked and synth leads (slice WORLDS, SynthEngine.ExpressiveWorlds.cs); Unstable as at Classic.
                return TryExpressiveSynthLead(lead, hz, hold, velocity, out var synth) ? synth : LeadSpec(lead, hz, hold);
        }
    }

    /// <summary>
    /// A lead instrument's note held for <paramref name="holdSeconds"/> as the engine's <see cref="Voicing"/> voices it: at
    /// <see cref="InstrumentVoicing.Classic"/> exactly <see cref="LeadSpec"/>; at <see cref="InstrumentVoicing.Expressive"/>
    /// the expressive spec of the orchestral leads (strings, winds, horn), brighter when <paramref name="velocity"/> is higher,
    /// and <see cref="LeadSpec"/> for the others. Gain, pan and group are the caller's. For a generator's own music.
    /// </summary>
    protected NoteSpec VoicedLead(Lead lead, float hz, float holdSeconds, float velocity = GeneratedLeadVelocity) =>
        _voicing == InstrumentVoicing.Expressive ? ExpressiveLeadSpec(lead, hz, holdSeconds, velocity) : LeadSpec(lead, hz, holdSeconds);

    /// <summary>
    /// At <see cref="InstrumentVoicing.Expressive"/>, queues the onset transient a lead note of <paramref name="lead"/> gets
    /// beside its <see cref="VoicedLead"/> voice (a bow's noise for the strings, a breath for the clarinet and oboe; the
    /// flute's breath is the caller's, as at Classic; a pick for the pluck and square leads, slice WORLDS), at
    /// <paramref name="gain"/> (the note's), on <paramref name="layer"/>. At Classic, and for the other leads, it queues
    /// nothing (one more voice per string, reed, pluck or square note when it does). <paramref name="velocity"/> sets how
    /// hard the pick is (the others ignore it).
    /// </summary>
    protected void EnqueueOnsetTransient(MusicLayer layer, long at, Lead lead, float hz, float gain, float pan, int group, float velocity = GeneratedLeadVelocity)
    {
        if (_voicing != InstrumentVoicing.Expressive) return;
        switch (lead)
        {
            case Lead.Violins or Lead.Cello:
                Enqueue(layer, at, BowNoise(hz, gain, pan, group));
                break;
            case Lead.Clarinet or Lead.Oboe:
                Enqueue(layer, at, ReedBreath(hz, gain, pan, group));
                break;
            case Lead.Pluck or Lead.Square:
                Enqueue(layer, at, Pick(hz, gain, velocity, pan, group)); // slice WORLDS (SynthEngine.ExpressiveWorlds.cs)
                break;
        }
    }

    /// <summary>A bow's noise at a string note's onset: band-passed noise around a few times the pitch, falling a little, gone in ≈ 90 ms.</summary>
    private static NoteSpec BowNoise(float hz, float noteGain, float pan, int group, float share = BowNoiseShare)
    {
        var centre = Math.Clamp(hz * BowNoisePitchRatio, BowNoiseMinHz, BowNoiseMaxHz);
        return NoteSpec.Noise(centre, centre * 0.7f, 0.05f, q: 0.9f) with
        {
            Attack = 0.002f, Decay = BowNoiseDecaySeconds, Gain = noteGain * share, Pan = pan, Send = 0.15f, Group = group, Transient = true,
        };
    }

    /// <summary>A reed's breath at a clarinet or oboe note's onset: a narrower band of noise above the pitch, gone in ≈ 60 ms.</summary>
    private static NoteSpec ReedBreath(float hz, float noteGain, float pan, int group)
    {
        var centre = MathF.Min(hz * ReedBreathPitchRatio, BowNoiseMaxHz);
        return NoteSpec.Noise(centre, centre * 0.8f, 0.04f, q: 1.5f) with
        {
            Attack = 0.003f, Decay = ReedBreathDecaySeconds, Gain = noteGain * ReedBreathShare, Pan = pan, Send = 0.2f, Group = group, Transient = true,
        };
    }

    // ---- the written notes ----------------------------------------------------------------------------------------------

    // The expressive base gains (linear, before velocity), set by measurement so each instrument's reference phrase is
    // within about ±1 dB LUFS of its Classic one (the instrument evidence report).
    private const float ViolinsExpressiveGain = 0.05f, CelloExpressiveGain = 0.06f, StringPadExpressiveGain = 0.022f, HornExpressiveGain = 0.06f;
    private const float FluteExpressiveGain = 0.075f, ClarinetExpressiveGain = 0.07f, OboeExpressiveGain = 0.06f, BrassExpressiveGain = 0.05f;

    /// <summary>
    /// Every voice of one written note when it is not voiced the classic way: a 0.6 instrument (any voicing), or an older
    /// instrument the expressive voicing changes. Returns false, queuing nothing, for an older instrument the voicing leaves
    /// as at Classic (PlaySketchVoices then voices it as always).
    /// </summary>
    private bool PlayArticulatedVoices(SketchInstrument instrument, int midiNote, float velocity, float pan, float lengthSeconds, long at, int g, MusicLayer? layer, float hz)
    {
        if (instrument >= FirstLibraryInstrument) return PlayLibraryVoices(instrument, midiNote, velocity, pan, lengthSeconds, at, g, layer, hz);
        if (_voicing != InstrumentVoicing.Expressive) return false;
        var v = velocity;
        var hold = ArticulatedHold(lengthSeconds);
        switch (instrument)
        {
            case SketchInstrument.Violins:
                Main(Lead.Violins, ViolinsExpressiveGain);
                QueueVoice(layer, at, BowNoise(hz, ViolinsExpressiveGain * v, pan, g));
                return true;
            case SketchInstrument.Cello:
                Main(Lead.Cello, CelloExpressiveGain);
                QueueVoice(layer, at, BowNoise(hz, CelloExpressiveGain * v, pan, g));
                return true;
            case SketchInstrument.StringPad:
            {
                // The section that speaks: the violins' stack, its attack 120 ms rather than 350 ms, a softer onset bite and bow.
                var tone = VelocityTone(1800f, v);
                QueueVoice(layer, at, NoteSpec.Saw(hz, 3, 8f, tone * 1.4f) with
                {
                    ToneToHz = tone, ToneGlide = 0.2f, Attack = SpeakingAttack(StringPadAttack, hold), Decay = HeldDecay, Sustain = HeldSustain, Hold = hold,
                    Release = StringPadRelease, Send = StringPadSend, VibratoHz = 5.5f, VibratoDepth = 0.003f, VibratoDelay = StringVibratoDelay, VibratoRise = VibratoRiseSeconds,
                    Gain = StringPadExpressiveGain * v, Pan = pan, Group = g,
                });
                QueueVoice(layer, at, BowNoise(hz, StringPadExpressiveGain * v, pan, g, share: 0.3f));
                return true;
            }

            case SketchInstrument.Horn:
                Main(Lead.Horn, HornExpressiveGain);
                return true;
            case SketchInstrument.Flute:
                Main(Lead.Flute, FluteExpressiveGain);
                // The breath (as at Classic), its chiff shorter and stronger when played harder.
                QueueVoice(layer, at, NoteSpec.Noise(hz * 2f, hz * 1.5f, 0.04f, q: 2f) with { Attack = 0.004f, Decay = 0.06f, Gain = FluteExpressiveGain * v * (0.15f + 0.2f * v), Pan = pan, Send = 0.3f, Group = g, Transient = true }); // the breath
                return true;
            case SketchInstrument.Clarinet:
                Main(Lead.Clarinet, ClarinetExpressiveGain);
                QueueVoice(layer, at, ReedBreath(hz, ClarinetExpressiveGain * v, pan, g));
                return true;
            case SketchInstrument.Oboe:
                Main(Lead.Oboe, OboeExpressiveGain);
                QueueVoice(layer, at, ReedBreath(hz, OboeExpressiveGain * v, pan, g));
                return true;
            // Slice WORLDS (SynthEngine.ExpressiveWorlds.cs): the struck and synth leads, at their classic base gains.
            case SketchInstrument.Bell:
                Main(Lead.Bell, 0.075f);
                return true;
            case SketchInstrument.Glass:
                Main(Lead.Glass, 0.065f);
                return true;
            case SketchInstrument.Marimba:
                Main(Lead.Marimba, 0.08f);
                return true;
            case SketchInstrument.Pluck:
                Main(Lead.Pluck, 0.06f);
                QueueVoice(layer, at, Pick(hz, 0.06f * v, v, pan, g));
                return true;
            case SketchInstrument.SuperSaw:
            {
                // As at Classic (two stacks spread wide and the attack bell an octave up), the stacks voiced expressively.
                var spec = ExpressiveLeadSpec(Lead.SuperSaw, hz, hold, v) with { Gain = 0.045f * v, Group = g };
                QueueVoice(layer, at, spec with { Pan = pan - 0.45f });
                QueueVoice(layer, at, spec with { FreqHz = hz * 1.003f, DetuneCents = 9f, Pan = pan + 0.45f });
                QueueVoice(layer, at, NoteSpec.Bell(hz * 2f, ratio: 2f, index: 1f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.25f, Gain = 0.075f * v * 0.3f, Pan = pan, Send = 0.3f, Group = g, Transient = true }); // the attack bell
                return true;
            }

            case SketchInstrument.Brass:
                // As at Classic, but brighter when played softly too (the classic 2.5–7.5 × the pitch fed a squared velocity),
                // a quicker attack and a lower send.
                QueueVoice(layer, at, NoteSpec.Saw(hz, 2, 5f, MathF.Max(300f, hz * 1.2f)) with
                {
                    ToneToHz = MathF.Min(hz * (3.5f + 5f * v), ExpressiveMaxToneHz), ToneGlide = 0.06f,
                    Attack = SpeakingAttack(BrassExpressiveAttack, hold), Decay = BrassDecay, Sustain = BrassSustain, Hold = hold, Release = BrassRelease,
                    Gain = BrassExpressiveGain * v, Pan = pan, Send = BrassExpressiveSend, VibratoHz = 5f, VibratoDepth = 0.0012f, VibratoDelay = HornVibratoDelay, VibratoRise = VibratoRiseSeconds, Group = g,
                });
                return true;
            default:
                return false;
        }

        void Main(Lead lead, float baseGain) => QueueVoice(layer, at, ExpressiveLeadSpec(lead, hz, hold, v) with { Gain = baseGain * v, Pan = pan, Group = g });
    }

    /// <summary>Queues one voice of a written note: on <paramref name="layer"/> when it has one (as PlaySketchVoices does), else untagged.</summary>
    private void QueueVoice(MusicLayer? layer, long at, NoteSpec spec)
    {
        if (layer is { } l) Enqueue(l, at, spec);
        else Enqueue(at, spec);
    }
}
