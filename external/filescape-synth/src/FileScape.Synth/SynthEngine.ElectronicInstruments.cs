using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The electronic selection added in synth 0.6 (slice INST, INST-5..7): a few distinct, reusable sounds for techno, trance
// and related music rather than many presets: a sub bass, an acid bass, a reese bass, a pluck, a trance lead, a saw pad
// and a drum machine's kick, clap and hats. FileScape's own electronic sounds (SuperSaw, SawBass, the aurora voices, the
// kit) were voiced for its worlds; imported dance music asks for these roles. Built from the existing waves: the analog
// voice (resonant filter with its own envelope: the acid squelch, the pluck, the lead and pad swells), detuned saws (the
// reese's beating), FM (the sub's touch of harmonics, the hats' metal) and filtered noise (the clap's bursts, chopped by the tremolo of SynthEngine.Articulation.cs; the hats).
// Voiced the same in every InstrumentVoicing, with the 0.6 hold rule (SynthEngine.ExpressiveVoicing.cs).
// What a change must preserve: nothing here runs for an older instrument (the golden file); at most
// MaxVoicesPerSketchNote voices per note, equal to VoicesPerNote; the drums end by themselves (no hold); the sub bass
// starts and ends without a click (a sine from phase 0, a few milliseconds of attack, a release floor of 10 ms).
public partial class SynthEngine
{
    // ---- basses --------------------------------------------------------------------------------------------------------

    /// <summary>The sub bass: attack and release (T60), seconds (long enough not to click, short enough to stay tight), and its gain.</summary>
    private const float SubBassAttackSeconds = 0.006f, SubBassReleaseSeconds = 0.06f, SubBassGain = 0.085f;

    /// <summary>The sub bass's FM index at velocity 0 and the extra at full velocity: a touch of upper harmonics so it is heard on small speakers.</summary>
    private const float SubBassIndexFloor = 0.25f, SubBassIndexSpan = 0.25f;

    /// <summary>The sub bass's low-pass, Hz (keeps its harmonics to the bottom of the spectrum).</summary>
    private const float SubBassToneHz = 600f;

    /// <summary>The acid bass: resonance at velocity 0 and the accent's extra at full velocity (0..0.95), and its gain.</summary>
    private const float AcidResonanceFloor = 0.78f, AcidResonanceAccent = 0.12f, AcidGain = 0.045f;

    /// <summary>The acid bass's filter envelope lift at full velocity, octaves; its fall (T60 seconds) and settled share.</summary>
    private const float AcidEnvOctaves = 3.2f, AcidFilterDecaySeconds = 0.25f, AcidFilterSustain = 0.08f;

    /// <summary>The reese bass: the outer saws' detune (cents: beating of a few per second in the bass), its gain and the sine's share under it.</summary>
    private const float ReeseDetuneCents = 16f, ReeseGain = 0.05f, ReeseSubShare = 0.5f;

    // ---- pluck, lead, pad ----------------------------------------------------------------------------------------------

    /// <summary>The pluck's amplitude decay (T60 seconds), its filter envelope lift at full velocity (octaves) and fall (T60 seconds), and its gain.</summary>
    private const float PluckDecaySeconds = 0.9f, PluckEnvOctaves = 4f, PluckFilterDecaySeconds = 0.18f, SynthPluckGain = 0.05f;

    /// <summary>The trance lead: the stack's detune (cents), its gain and the octave saw's share.</summary>
    private const float TranceDetuneCents = 18f, TranceLeadGain = 0.035f, TranceOctaveShare = 0.3f;

    /// <summary>The saw pad: the stack's detune (cents), the second stack's ratio (≈ 7 cents up, for width), how wide the pair is panned, its swell (filter rise, seconds) and gain.</summary>
    private const float SawPadDetuneCents = 12f, SawPadPairRatio = 1.004f, SawPadSpread = 0.35f, SawPadSwellSeconds = 0.6f, SawPadGain = 0.02f;

    // ---- drums ---------------------------------------------------------------------------------------------------------

    /// <summary>The techno kick's pitch: where it starts, the tuned pitch it falls to (Hz, ≈ G1), and how fast (seconds).</summary>
    private const float TechnoKickStartHz = 160f, TechnoKickHz = 48f, TechnoKickDropSeconds = 0.045f;

    /// <summary>The techno kick's body decay (T60 seconds) and gain, and its click's gain.</summary>
    private const float TechnoKickDecaySeconds = 0.5f, TechnoKickGain = 0.22f, TechnoKickClickGain = 0.05f;

    /// <summary>The techno clap's bursts (a drum machine's clap is a few hand claps): how many a second (Hz) and how fast they fade (T60 seconds).</summary>
    private const float ClapBurstHz = 118f, ClapBurstsDecaySeconds = 0.06f;

    /// <summary>The techno clap's tail: its rise under the bursts and its decay (seconds; the decay a T60) and its level as a share of the bursts'.</summary>
    private const float ClapTailOnsetSeconds = 0.015f, ClapTailDecaySeconds = 0.25f, ClapTailShare = 0.8f;

    /// <summary>The techno clap's band (Hz) and gain.</summary>
    private const float ClapBandHz = 1250f, TechnoClapGain = 0.09f;

    /// <summary>The hats' noise band (Hz) and metal (an FM pair at an inharmonic ratio, Hz, ratio √2, index).</summary>
    private const float HatBandHz = 10500f, HatMetalHz = 5200f, HatMetalRatio = 1.4142f, HatMetalIndex = 3f;

    /// <summary>The closed and open hats' decays (T60 seconds) and gains (noise, metal).</summary>
    private const float ClosedHatDecaySeconds = 0.045f, OpenHatDecaySeconds = 0.35f, TechnoHatGain = 0.05f, TechnoOpenHatGain = 0.04f, HatMetalShare = 0.3f;

    /// <summary>
    /// Every voice of one note of a 0.6 electronic instrument (see the file header): <paramref name="hold"/> is the 0.6
    /// hold (ArticulatedHold). Returns false for an instrument this file does not voice.
    /// </summary>
    private bool PlayElectronicVoices(SketchInstrument instrument, int midiNote, float velocity, float pan, float hold, long at, int g, MusicLayer? layer, float hz)
    {
        _ = midiNote;
        var v = velocity;
        switch (instrument)
        {
            case SketchInstrument.SubBass:
                // FM at ratio 1, a small steady index: a sine with a little second and third harmonic, low-passed.
                Q(NoteSpec.Bell(hz, ratio: 1f, index: SubBassIndexFloor + SubBassIndexSpan * v, indexDecay: 0f) with
                {
                    Attack = SubBassAttackSeconds, Decay = 1f, Sustain = 1f, Hold = hold, Release = SubBassReleaseSeconds,
                    Gain = SubBassGain * v, ToneHz = SubBassToneHz, Pan = 0f, Send = 0f, Group = g,
                });
                return true;
            case SketchInstrument.AcidBass:
                Q(AcidSpec(hz, v, hold) with { Gain = AcidGain * v, Pan = 0f, Group = g });
                return true;
            case SketchInstrument.ReeseBass:
            {
                var body = new NoteSpec
                {
                    Wave = Wave.Analog, FreqHz = hz, Unison = 3, DetuneCents = ReeseDetuneCents, ToneHz = MathF.Max(150f, hz * 3f),
                    Resonance = 0.2f, FilterEnvOctaves = 0.8f * (0.5f + 0.5f * v), FilterAttack = 0.04f, FilterDecay = 1f, FilterSustain = 0.5f,
                    Drive = 1.8f, Attack = SpeakingAttack(0.01f, hold), Decay = 1.5f, Sustain = 0.9f, Hold = hold, Release = 0.12f,
                    Gain = ReeseGain * v, Pan = 0f, Send = 0.08f, Group = g,
                };
                Q(body);
                Q(NoteSpec.Tone(Wave.Sine, hz) with { Attack = SpeakingAttack(0.01f, hold), Decay = 1.5f, Sustain = 0.9f, Hold = hold, Release = 0.12f, Gain = ReeseGain * v * ReeseSubShare, Pan = 0f, Send = 0f, Group = g });
                return true;
            }

            case SketchInstrument.SynthPluck:
                Q(new NoteSpec
                {
                    Wave = Wave.Analog, FreqHz = hz, Unison = 2, DetuneCents = 7f, ToneHz = MathF.Max(200f, hz), Resonance = 0.6f,
                    FilterEnvOctaves = PluckEnvOctaves * (0.4f + 0.6f * v), FilterAttack = 0.002f, FilterDecay = PluckFilterDecaySeconds, FilterSustain = 0f,
                    Drive = 1.5f, Attack = 0.002f, Decay = PluckDecaySeconds, Sustain = 0f, Hold = hold, Release = 0.15f,
                    Gain = SynthPluckGain * v, Pan = pan, Send = 0.3f, Group = g,
                });
                return true;
            case SketchInstrument.TranceLead:
                Q(new NoteSpec
                {
                    Wave = Wave.Analog, FreqHz = hz, Unison = 3, DetuneCents = TranceDetuneCents, ToneHz = MathF.Min(MathF.Max(400f, hz * 2f), ExpressiveMaxToneHz),
                    Resonance = 0.3f, FilterEnvOctaves = 1.5f * (0.5f + 0.5f * v), FilterAttack = 0.01f, FilterDecay = 0.3f, FilterSustain = 0.6f,
                    Drive = 1.8f, Attack = SpeakingAttack(0.005f, hold), Decay = 1f, Sustain = 0.85f, Hold = hold, Release = 0.2f,
                    VibratoHz = 5.5f, VibratoDepth = 0.002f, VibratoDelay = 0.3f, VibratoRise = 0.3f,
                    Gain = TranceLeadGain * v, Pan = pan, Send = 0.35f, Group = g,
                });
                Q(NoteSpec.Saw(hz * 2f, 1, 0f, 6000f) with
                {
                    Attack = SpeakingAttack(0.005f, hold), Decay = 1f, Sustain = 0.7f, Hold = hold, Release = 0.2f,
                    Gain = TranceLeadGain * v * TranceOctaveShare, Pan = pan, Send = 0.35f, Group = g,
                });
                return true;
            case SketchInstrument.SawPad:
            {
                var pad = new NoteSpec
                {
                    Wave = Wave.Analog, FreqHz = hz, Unison = 3, DetuneCents = SawPadDetuneCents, ToneHz = MathF.Max(250f, hz * 1.2f),
                    Resonance = 0.25f, FilterEnvOctaves = 2.5f * (0.5f + 0.5f * v), FilterAttack = SawPadSwellSeconds, FilterDecay = 2.5f, FilterSustain = 0.6f,
                    Drive = 1.3f, Attack = SpeakingAttack(0.18f, hold), Decay = 2f, Sustain = 0.85f, Hold = hold, Release = 0.9f,
                    Gain = SawPadGain * v, Pan = pan - SawPadSpread, Send = 0.55f, Group = g,
                };
                Q(pad);
                Q(pad with { FreqHz = hz * SawPadPairRatio, Pan = pan + SawPadSpread });
                return true;
            }

            case SketchInstrument.TechnoKick:
                Drum(at, NoteSpec.Tone(Wave.Sine, TechnoKickStartHz) with { GlideToHz = TechnoKickHz, Glide = TechnoKickDropSeconds, Attack = 0.001f, Decay = TechnoKickDecaySeconds, Gain = TechnoKickGain * v, Pan = 0f, Send = 0f, Group = g });
                Drum(at, NoteSpec.Noise(4000, 2500, 0.005f, q: 0.8f) with { Attack = 0.0005f, Decay = 0.01f, Gain = TechnoKickClickGain * v, Pan = 0f, Send = 0f, Group = g, Transient = true });
                return true;
            case SketchInstrument.TechnoClap:
                // The bursts: band-passed noise chopped by a full-depth tremolo (one burst every ≈ 8.5 ms), fading over ≈ 20 ms;
                // the tail: the same band rising under them over the bursts' span, then decaying. Both start at once.
                Drum(at, NoteSpec.Noise(ClapBandHz, ClapBandHz * 0.88f, 0.02f, q: 1.3f) with
                {
                    Attack = 0.0005f, Decay = ClapBurstsDecaySeconds, TremoloHz = ClapBurstHz, TremoloDepth = 1f, Gain = TechnoClapGain * v, Pan = pan, Send = 0.1f, Group = g,
                });
                Drum(at, NoteSpec.Noise(ClapBandHz, ClapBandHz * 0.88f, 0.05f, q: 1.1f) with
                {
                    Attack = ClapTailOnsetSeconds, Decay = ClapTailDecaySeconds, Gain = TechnoClapGain * v * ClapTailShare, Pan = pan, Send = 0.25f, Group = g,
                });
                return true;
            case SketchInstrument.TechnoHat:
                Hat(ClosedHatDecaySeconds, TechnoHatGain);
                return true;
            case SketchInstrument.TechnoOpenHat:
                Hat(OpenHatDecaySeconds, TechnoOpenHatGain);
                return true;
            default:
                return false;
        }

        void Q(NoteSpec spec) => QueueVoice(layer, at, spec);

        // A drum voice: always on the drums layer, as the kit's helpers put theirs.
        void Drum(long frame, NoteSpec spec) => Enqueue(MusicLayer.Drums, frame, spec);

        // A hat: high band-passed noise and an inharmonic FM pair (the metal), both ending by themselves.
        void Hat(float decay, float gain)
        {
            Drum(at, NoteSpec.Noise(HatBandHz, HatBandHz * 0.9f, 0.02f, q: 0.9f) with { Attack = 0.0005f, Decay = decay, Gain = gain * v, Pan = pan + 0.15f, Send = 0.05f, Group = g });
            Drum(at, NoteSpec.Bell(HatMetalHz, ratio: HatMetalRatio, index: HatMetalIndex, indexDecay: decay) with { Attack = 0.0005f, Decay = decay * 0.8f, Gain = gain * v * HatMetalShare, Pan = pan + 0.15f, Send = 0.05f, Group = g });
        }
    }

    /// <summary>The acid bass's voice for <paramref name="hz"/> at <paramref name="velocity"/>: a harder note (an accent) opens the filter further and rings it more.</summary>
    private static NoteSpec AcidSpec(float hz, float velocity, float hold) => new()
    {
        Wave = Wave.Analog, FreqHz = hz, Unison = 1, ToneHz = MathF.Max(90f, hz * 1.2f),
        Resonance = AcidResonanceFloor + AcidResonanceAccent * velocity, FilterEnvOctaves = AcidEnvOctaves * (0.35f + 0.65f * velocity),
        FilterAttack = 0.003f, FilterDecay = AcidFilterDecaySeconds, FilterSustain = AcidFilterSustain, Drive = 2f + velocity,
        Attack = 0.003f, Decay = 0.6f, Sustain = 0.75f, Hold = hold, Release = 0.05f, Send = 0.05f, Group = -1,
    };

    /// <summary>The main voice's envelope of a 0.6 electronic instrument; for <see cref="InstrumentCatalog"/> (through <see cref="LibraryEnvelope"/>).</summary>
    private static EnvelopeInfo ElectronicEnvelope(SketchInstrument instrument)
    {
        static EnvelopeInfo E(float a, float d, float s, float r) => new(Durations.FromSeconds(a), Durations.FromSeconds(d), s, Durations.FromSeconds(r));
        return instrument switch
        {
            SketchInstrument.SubBass => E(SubBassAttackSeconds, 1f, 1f, SubBassReleaseSeconds),
            SketchInstrument.AcidBass => E(0.003f, 0.6f, 0.75f, 0.05f),
            SketchInstrument.ReeseBass => E(0.01f, 1.5f, 0.9f, 0.12f),
            SketchInstrument.SynthPluck => E(0.002f, PluckDecaySeconds, 0f, 0.15f),
            SketchInstrument.TranceLead => E(0.005f, 1f, 0.85f, 0.2f),
            SketchInstrument.SawPad => E(0.18f, 2f, 0.85f, 0.9f),
            SketchInstrument.TechnoKick => E(0.001f, TechnoKickDecaySeconds, 0f, 0f),
            SketchInstrument.TechnoClap => E(0.0005f, ClapBurstsDecaySeconds, 0f, 0f), // the bursts (the tail rises under them and lasts 0.25 s)
            SketchInstrument.TechnoHat => E(0.0005f, ClosedHatDecaySeconds, 0f, 0f),
            SketchInstrument.TechnoOpenHat => E(0.0005f, OpenHatDecaySeconds, 0f, 0f),
            _ => throw new ArgumentOutOfRangeException(nameof(instrument), instrument, "Not a 0.6 instrument."),
        };
    }
}
