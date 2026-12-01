using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The engine's instrument library: the sounds of the written-score instruments (SketchInstrument, voiced in
// SynthEngine.Scores.cs) and of a generator's own music, as NoteSpec recipes. They were written for FileScape's music
// (AD-49's kit and leads, AD-52's festival, orchestra and hazard instruments) and moved here unchanged when the engine
// and the FileScape bank were split (2026-11-30), because the written-score instruments play them.
// What a change must preserve: every number (they are the sound; the golden file renders every instrument through both
// the scores and the bank's music) and the order in which each helper schedules its voices (the order voices start in).
// A voice marked Transient (synth 0.6: the kick's click) is an onset layer that envelope shapes' decay and sustain leave
// alone (docs/envelopes.md); the mark changes no sound. At InstrumentVoicing.Expressive the kick, snare, clap, closed hat
// and crash branch to their expressive versions (SynthEngine.ExpressiveWorlds.cs) before any of this runs; the code here
// is the Classic sound and must stay exactly as it is.
public partial class SynthEngine
{
    /// <summary>The hazard lead's twin, a ratio above it (18 cents): close enough to beat slowly, far enough to sound uneasy.</summary>
    protected static readonly float UnstableTwinRatio = MathF.Pow(2f, 18f / 1200f);

    /// <summary>
    /// The engine's melodic instruments (their sound in <see cref="LeadSpec"/>; the written-score instruments use most of
    /// them). Generators name them in their own tables, so keep the members and their order (append new ones).
    /// </summary>
    protected enum Lead
    {
        Bell,
        Glass,
        Square,
        Digital,
        Marimba,
        Pluck,
        Wood,
        Glow,

        // AD-52's instruments (PlayLead stacks, doubles or echoes them; LeadSpec gives each voice).

        /// <summary>The festival's supersaw: two three-saw stacks spread left and right, with a bell an octave up for its attack.</summary>
        SuperSaw,

        /// <summary>The orchestra's flute (a sine with breath and vibrato).</summary>
        Flute,

        /// <summary>The orchestra's oboe (steady-index FM: reedy).</summary>
        Oboe,

        /// <summary>The orchestra's clarinet (odd harmonics: the soft square, filtered).</summary>
        Clarinet,

        /// <summary>The orchestra's horns (paired saws whose filter opens as the note swells).</summary>
        Horn,

        /// <summary>The orchestra's first violins (a three-saw section with vibrato).</summary>
        Violins,

        /// <summary>The orchestra's cellos (a darker, lower section).</summary>
        Cello,

        /// <summary>Drum and bass's glowing lead (a soft FM electric piano) with a dotted echo.</summary>
        Liquid,

        /// <summary>The hazard world's lead: two slightly detuned, slowly wobbling bells whose long notes sag.</summary>
        Unstable,
    }

    /// <summary>A backbeat sound (<see cref="Snare"/>); None is for a generator's table (a groove without one; <see cref="Snare"/> plays it as a snare).</summary>
    protected enum SnareKind
    {
        None,
        Snare,
        Clap,
        Rim,
    }

    /// <summary>A kick: a sine falling 190 → 48 Hz in 60 ms, with a short noise click for the beater.</summary>
    protected void Kick(long at, float vel, int g)
    {
        if (_voicing == InstrumentVoicing.Expressive)
        {
            ExpressiveKick(at, vel, g); // synth 0.6 (SynthEngine.ExpressiveWorlds.cs)
            return;
        }

        Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Sine, 190f) with { GlideToHz = 48f, Glide = 0.06f, Attack = 0.001f, Decay = 0.32f, Gain = 0.2f * vel, Send = 0.02f, Group = g });
        Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(2600, 1800, 0.01f, q: 1.2f) with { Attack = 0.0005f, Decay = 0.012f, Gain = 0.04f * vel, Send = 0, Group = g, Transient = true }); // the beater's click
    }

    /// <summary>The style's backbeat: a clap (band-passed noise), a rim (bright noise and a high click) or a snare (noise over a falling body tone).</summary>
    protected void Snare(SnareKind kind, long at, float vel, float pan, int g)
    {
        if (_voicing == InstrumentVoicing.Expressive)
        {
            ExpressiveSnare(kind, at, vel, pan, g); // synth 0.6 (SynthEngine.ExpressiveWorlds.cs)
            return;
        }

        switch (kind)
        {
            case SnareKind.Clap:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(1350, 1150, 0.05f, q: 1.1f) with { Attack = 0.003f, Decay = 0.14f, Gain = 0.1f * vel, Pan = pan, Send = 0.2f, Group = g });
                break;
            case SnareKind.Rim:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(2700, 2400, 0.02f, q: 3f) with { Attack = 0.0005f, Decay = 0.035f, Gain = 0.07f * vel, Pan = pan, Send = 0.12f, Group = g });
                Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Triangle, 820f) with { Attack = 0.0005f, Decay = 0.03f, Gain = 0.03f * vel, Pan = pan, Send = 0.05f, Group = g });
                break;
            default:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(1900, 1500, 0.1f, q: 0.75f) with { Attack = 0.001f, Decay = 0.17f, Gain = 0.09f * vel, Pan = pan, Send = 0.15f, Group = g });
                Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Triangle, 190f) with { GlideToHz = 160f, Glide = 0.05f, Attack = 0.001f, Decay = 0.08f, Gain = 0.05f * vel, Pan = pan, Send = 0.05f, Group = g });
                break;
        }
    }

    /// <summary>A closed hi-hat: very short, very high band-passed noise.</summary>
    protected void ClosedHat(long at, float vel, float pan, int g)
    {
        if (_voicing == InstrumentVoicing.Expressive)
        {
            ExpressiveClosedHat(at, vel, pan, g); // synth 0.6 (SynthEngine.ExpressiveWorlds.cs)
            return;
        }

        Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(9200, 8600, 0.02f, q: 1.6f) with { Attack = 0.0005f, Decay = 0.035f, Gain = 0.055f * vel, Pan = pan, Send = 0.04f, Group = g });
    }

    /// <summary>An open hi-hat: high noise with a longer tail.</summary>
    protected void OpenHat(long at, float vel, int g) =>
        Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(7800, 7000, 0.15f, q: 1.3f) with { Attack = 0.001f, Decay = 0.22f, Gain = 0.04f * vel, Pan = 0.3f, Send = 0.1f, Group = g });

    /// <summary>A soft crash for arrivals: wide, high noise whose cutoff falls over 1.2 s (T60 1.5 s), well into the reverb.</summary>
    protected void Crash(long at, float vel, int g, MusicLayer? layer = MusicLayer.Drums)
    {
        if (_voicing == InstrumentVoicing.Expressive)
        {
            ExpressiveCrash(at, vel, g, layer); // synth 0.6 (SynthEngine.ExpressiveWorlds.cs)
            return;
        }

        var spec = NoteSpec.Noise(7000, 5200, 1.2f, q: 0.5f) with { Attack = 0.002f, Decay = 1.5f, Gain = 0.05f * vel, Pan = 0.2f, Send = 0.35f, Group = g };
        if (layer is { } l) Enqueue(l, at, spec);
        else Enqueue(at, spec);
    }

    /// <summary>The drop's kick: the kit's kick with a longer, lower sine tail (58 → 46 Hz) under it.</summary>
    protected void BigKick(long at, float vel, int g)
    {
        Kick(at, vel, g);
        Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Sine, 58f) with { GlideToHz = 46f, Glide = 0.3f, Attack = 0.002f, Decay = 0.45f, Gain = 0.08f * vel, Send = 0f, Group = g });
    }

    /// <summary>A lead instrument's note held for <paramref name="holdSeconds"/> (gain, pan and group are the caller's).</summary>
    protected static NoteSpec LeadSpec(Lead lead, float hz, float holdSeconds) => lead switch
    {
        Lead.Glass => NoteSpec.Bell(hz, ratio: 3.5f, index: 1.8f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.9f, Sustain = 0.25f, Hold = holdSeconds, Release = 0.5f, Send = 0.45f, ToneHz = 7000 },
        Lead.Square => NoteSpec.Tone(Wave.SoftSquare, hz) with { Attack = 0.004f, Decay = 0.5f, Sustain = 0.45f, Hold = holdSeconds, Release = 0.12f, Send = 0.22f, ToneHz = 2400 },
        Lead.Digital => NoteSpec.Bell(hz, ratio: 1f, index: 1.3f, indexDecay: 0.25f) with { Attack = 0.003f, Decay = 0.6f, Sustain = 0.4f, Hold = holdSeconds, Release = 0.15f, Send = 0.25f, ToneHz = 4000 },
        Lead.Marimba => NoteSpec.Bell(hz, ratio: 4f, index: 0.9f, indexDecay: 0.04f) with { Attack = 0.002f, Decay = 0.6f, Sustain = 0f, Hold = holdSeconds, Release = 0.3f, Send = 0.3f, ToneHz = 6000 },
        Lead.Pluck => NoteSpec.Tone(Wave.SoftSquare, hz) with { Attack = 0.003f, Decay = 0.4f, Sustain = 0.3f, Hold = holdSeconds, Release = 0.15f, Send = 0.3f, ToneHz = 3000 },
        Lead.Wood => NoteSpec.Bell(hz, ratio: 2.76f, index: 1.1f, indexDecay: 0.05f) with { Attack = 0.002f, Decay = 0.7f, Sustain = 0.1f, Hold = holdSeconds, Release = 0.3f, Send = 0.35f, ToneHz = 4000 },
        Lead.Glow => NoteSpec.Bell(hz, ratio: 2f, index: 1.2f, indexDecay: 0.5f) with { Attack = 0.008f, Decay = 1.0f, Sustain = 0.3f, Hold = holdSeconds, Release = 0.5f, Send = 0.55f, ToneHz = 6000 },
        Lead.SuperSaw => NoteSpec.Saw(hz, 3, 14f, 4200f) with { Attack = 0.006f, Decay = 0.6f, Sustain = 0.55f, Hold = holdSeconds, Release = 0.25f, Send = 0.35f },
        Lead.Flute => NoteSpec.Tone(Wave.Sine, hz) with { Attack = 0.06f, Decay = 1.5f, Sustain = 0.8f, Hold = holdSeconds, Release = 0.25f, Send = 0.6f, ToneHz = 3000, VibratoHz = 5f, VibratoDepth = 0.003f },
        Lead.Oboe => NoteSpec.Bell(hz, ratio: 1f, index: 0.9f, indexDecay: 0f) with { Attack = 0.04f, Decay = 1.5f, Sustain = 0.8f, Hold = holdSeconds, Release = 0.2f, Send = 0.55f, ToneHz = 3200, VibratoHz = 5.5f, VibratoDepth = 0.0025f },
        Lead.Clarinet => NoteSpec.Tone(Wave.SoftSquare, hz) with { Attack = 0.05f, Decay = 1.5f, Sustain = 0.8f, Hold = holdSeconds, Release = 0.2f, Send = 0.55f, ToneHz = 1900, VibratoHz = 4.5f, VibratoDepth = 0.002f },
        Lead.Horn => NoteSpec.Saw(hz, 2, 4f, 380f) with { ToneToHz = 1200f, ToneGlide = 0.35f, Attack = 0.1f, Decay = 1.5f, Sustain = 0.85f, Hold = holdSeconds, Release = 0.45f, Send = 0.7f, VibratoHz = 4.5f, VibratoDepth = 0.0015f },
        Lead.Violins => NoteSpec.Saw(hz, 3, 8f, 2400f) with { Attack = 0.07f, Decay = 1.5f, Sustain = 0.85f, Hold = holdSeconds, Release = 0.4f, Send = 0.6f, VibratoHz = 5.5f, VibratoDepth = 0.003f },
        Lead.Cello => NoteSpec.Saw(hz, 3, 7f, 1700f) with { Attack = 0.08f, Decay = 1.5f, Sustain = 0.85f, Hold = holdSeconds, Release = 0.45f, Send = 0.55f, VibratoHz = 5f, VibratoDepth = 0.003f },
        Lead.Liquid => NoteSpec.Bell(hz, ratio: 1f, index: 1.6f, indexDecay: 0.4f) with { Attack = 0.004f, Decay = 1.2f, Sustain = 0.35f, Hold = holdSeconds, Release = 0.6f, Send = 0.5f, ToneHz = 5000, VibratoHz = 4.5f, VibratoDepth = 0.002f },
        Lead.Unstable => NoteSpec.Bell(hz, ratio: 1f, index: 1.1f, indexDecay: 0.8f) with { Attack = 0.02f, Decay = 1.4f, Sustain = 0.4f, Hold = holdSeconds, Release = 0.7f, Send = 0.6f, ToneHz = 3500, VibratoHz = 0.7f, VibratoDepth = 0.006f },
        _ => NoteSpec.Bell(hz, ratio: 2f, index: 1.5f, indexDecay: 0.35f) with { Attack = 0.004f, Decay = 0.8f, Sustain = 0.32f, Hold = holdSeconds, Release = 0.4f, Send = 0.35f, ToneHz = 5200 },
    };
}
