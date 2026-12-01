namespace FileScape.Synth;

// The expressive voicing of the struck, plucked and synthesised leads and of the kit (synth 0.6, slice WORLDS): INST's
// voicing (SynthEngine.ExpressiveVoicing.cs) re-voiced only the held orchestral instruments, so at Expressive only a
// generator's orchestral music changed. This file extends it to what the rest of a generator's music and most written
// scores use: the bell, glass, square, digital, marimba, pluck, wood, glow, supersaw and liquid leads, and the kit's kick,
// snare, clap, hats and crash. The weaknesses addressed (measured on FileScape's worlds by the bank's
// SkySynthWorldsEvidenceTests, SKYSYNTH_WORLDS_DIR): brightness that ignored the velocity (every bell and pluck was as bright
// soft as hard), reverb sends of 0.3–0.55 on fast leads and 16th arpeggios whose ≈ 1 s tails sit under the next onset,
// releases longer than the gap to the next note, plucks and squares whose filter is as dark at the onset as later (no
// pick: a soft square has too few harmonics for a filter to bite), a kick whose click sits low (2.6 kHz) and is as loud soft as hard, a snare and clap whose noise band is the same
// at the crack as in the tail, and a crash that starts as dark as it rings. Each gets the smallest change that addresses
// its weakness, keeping its attack, its envelope's shape and its loudness: a brighter onset that settles (a filter sweep of
// a few tens of milliseconds, or for the soft-square leads a pick), brightness and click that follow the velocity, a lower
// send and a shorter release. Nothing
// here adds a voice except the pluck's and square's pick (a 25 ms transient layer, VoicesPerNote counts it).
// The velocity scaling is centred on GeneratedLeadVelocity (0.8), the velocity a generator's notes are voiced at when it
// gives none: at that velocity a lead is as bright as at Classic, softer is darker and harder brighter.
// What a change must preserve: nothing here runs at Classic (the kit helpers and VoicedLead branch here only at
// Expressive; PlayArticulatedVoices only at Expressive for an older instrument), so the golden file's Classic lines are
// unchanged; Unstable (the hazard world's lead) is never changed here; each body voice's attack, decay, sustain and release
// stay what InstrumentCatalog and ExpressiveEnvelope say (InstrumentCatalogTests); VoicesPerNote counts every voice a
// note starts (the pick is the only one added); nothing allocates.
public partial class SynthEngine
{
    // ---- velocity and brightness -----------------------------------------------------------------------------------------

    /// <summary>How much a struck or synth lead's brightness (FM index, filter cutoff) changes per unit of velocity away from <see cref="GeneratedLeadVelocity"/> (0.75 at velocity 0, 1.06 at 1).</summary>
    private const float StruckVelocitySpan = 0.3125f;

    /// <summary>The brightness factor of a struck or synth lead at <paramref name="velocity"/>: 1 at <see cref="GeneratedLeadVelocity"/>.</summary>
    private static float StruckBrightness(float velocity) => 1f + StruckVelocitySpan * (velocity - GeneratedLeadVelocity);

    /// <summary>
    /// The pick at a plucked or square lead's onset (its soft square has only the 1st, 3rd and 5th harmonics, so a brighter
    /// filter at the onset changes almost nothing: measured 2026-12-01): a short band of noise this many times the pitch
    /// (within these limits, Hz), its decay (T60 seconds), its level as a share of the note's gain at velocity 1, and the share
    /// of that kept at velocity 0 (a soft note is picked softly).
    /// </summary>
    private const float PickPitchRatio = 6f, PickMinHz = 1500f, PickMaxHz = 6000f, PickDecaySeconds = 0.025f, PickShare = 1f, PickVelocityFloor = 0.4f;

    /// <summary>The supersaw's onset brightness ratio and settle time, seconds (a gentler, longer bite: a big stack, not a pluck).</summary>
    private const float SuperSawOnsetRatio = 1.35f, SuperSawSettleSeconds = 0.1f;

    // ---- the leads' expressive envelopes and sends (seconds; decay and release T60) ---------------------------------------

    // The releases, each shorter than the classic one (bell 0.4, glass 0.5, square 0.12, digital 0.15, pluck 0.15, glow 0.5,
    // supersaw 0.25, liquid 0.6) so a note's tail clears before the next onset at the worlds' tempi (a 16th is 120–130 ms).
    private const float BellRelease = 0.3f, GlassRelease = 0.35f, SquareRelease = 0.1f, DigitalRelease = 0.12f, PluckRelease = 0.12f;
    private const float GlowRelease = 0.4f, SuperSawRelease = 0.22f, LiquidRelease = 0.45f;

    // The reverb sends (classic: bell 0.35, glass 0.45, square 0.22, digital 0.25, marimba 0.3, pluck 0.3, wood 0.35, glow
    // 0.55, supersaw 0.35, liquid 0.5): the leads stay in the hall, a little drier, so the line is in front of its own tail.
    private const float BellSend = 0.27f, GlassSend = 0.32f, SquareSend = 0.18f, DigitalSend = 0.2f, MarimbaSend = 0.24f, PluckSend = 0.24f;
    private const float WoodSend = 0.28f, GlowSend = 0.45f, SuperSawSend = 0.28f, LiquidSend = 0.4f;

    /// <summary>The bell's FM index decay, seconds to ≈ −20 dB (classic 0.35): the strike's brightness settles sooner, so the strike stands out from the ring.</summary>
    private const float BellIndexDecaySeconds = 0.25f;

    /// <summary>The glass's FM index decay (classic 0.12), seconds.</summary>
    private const float GlassIndexDecaySeconds = 0.1f;

    /// <summary>The marimba's decay at A4 (440 Hz), T60 seconds (classic 0.6 at every pitch), how it scales with the pitch (a bar's ring is longer low), and its limits.</summary>
    private const float MarimbaDecayAtA4Seconds = 0.6f, MarimbaDecayPitchExponent = 0.35f, MarimbaShortestDecaySeconds = 0.35f, MarimbaLongestDecaySeconds = 1.1f;

    /// <summary>The liquid lead's vibrato: seconds before it begins and to reach its depth (classic: at full depth from the onset).</summary>
    private const float LiquidVibratoDelaySeconds = 0.15f, LiquidVibratoRiseSeconds = 0.25f;

    /// <summary>The expressive marimba's release when let go (T60 seconds; the damped bar; EstimatedSoundingSeconds reads it too).</summary>
    private const float ExpressiveMarimbaReleaseSeconds = 0.3f;

    /// <summary>The marimba's decay for a note at <paramref name="hz"/>, T60 seconds.</summary>
    private static float MarimbaDecay(float hz) =>
        Math.Clamp(MarimbaDecayAtA4Seconds * MathF.Pow(440f / MathF.Max(1f, hz), MarimbaDecayPitchExponent), MarimbaShortestDecaySeconds, MarimbaLongestDecaySeconds);

    /// <summary>
    /// The expressive spec of a struck, plucked or synth lead (see the file header) held <paramref name="hold"/> seconds at
    /// <paramref name="velocity"/>, or false for a lead this file does not voice (the orchestral leads are ExpressiveLeadSpec's;
    /// Unstable is never changed). Gain, pan and group are the caller's.
    /// </summary>
    private static bool TryExpressiveSynthLead(Lead lead, float hz, float hold, float velocity, out NoteSpec spec)
    {
        var b = StruckBrightness(velocity);
        switch (lead)
        {
            case Lead.Bell:
                spec = NoteSpec.Bell(hz, ratio: 2f, index: 1.5f * b, indexDecay: BellIndexDecaySeconds) with { Attack = 0.004f, Decay = 0.8f, Sustain = 0.32f, Hold = hold, Release = BellRelease, Send = BellSend, ToneHz = 5200 };
                return true;
            case Lead.Glass:
                spec = NoteSpec.Bell(hz, ratio: 3.5f, index: 1.8f * b, indexDecay: GlassIndexDecaySeconds) with { Attack = 0.002f, Decay = 0.9f, Sustain = 0.25f, Hold = hold, Release = GlassRelease, Send = GlassSend, ToneHz = 7000 };
                return true;
            case Lead.Square:
                spec = NoteSpec.Tone(Wave.SoftSquare, hz) with { Attack = 0.004f, Decay = 0.5f, Sustain = 0.45f, Hold = hold, Release = SquareRelease, Send = SquareSend, ToneHz = 2400 };
                return true;
            case Lead.Digital:
                spec = NoteSpec.Bell(hz, ratio: 1f, index: 1.3f * b, indexDecay: 0.25f) with { Attack = 0.003f, Decay = 0.6f, Sustain = 0.4f, Hold = hold, Release = DigitalRelease, Send = DigitalSend, ToneHz = 4000 };
                return true;
            case Lead.Marimba:
                spec = NoteSpec.Bell(hz, ratio: 4f, index: 0.9f * b, indexDecay: 0.04f) with { Attack = 0.002f, Decay = MarimbaDecay(hz), Sustain = 0f, Hold = hold, Release = ExpressiveMarimbaReleaseSeconds, Send = MarimbaSend, ToneHz = 6000 };
                return true;
            case Lead.Pluck:
                spec = NoteSpec.Tone(Wave.SoftSquare, hz) with { Attack = 0.003f, Decay = 0.4f, Sustain = 0.3f, Hold = hold, Release = PluckRelease, Send = PluckSend, ToneHz = 3000 };
                return true;
            case Lead.Wood:
                spec = NoteSpec.Bell(hz, ratio: 2.76f, index: 1.1f * b, indexDecay: 0.05f) with { Attack = 0.002f, Decay = 0.7f, Sustain = 0.1f, Hold = hold, Release = 0.3f, Send = WoodSend, ToneHz = 4000 };
                return true;
            case Lead.Glow:
                spec = NoteSpec.Bell(hz, ratio: 2f, index: 1.2f * b, indexDecay: 0.5f) with { Attack = 0.008f, Decay = 1.0f, Sustain = 0.3f, Hold = hold, Release = GlowRelease, Send = GlowSend, ToneHz = 6000 };
                return true;
            case Lead.SuperSaw:
                spec = NoteSpec.Saw(hz, 3, 14f, MathF.Min(4200f * b * SuperSawOnsetRatio, ExpressiveMaxToneHz)) with
                {
                    ToneToHz = 4200f * b, ToneGlide = SuperSawSettleSeconds, Attack = 0.006f, Decay = 0.6f, Sustain = 0.55f, Hold = hold, Release = SuperSawRelease, Send = SuperSawSend,
                };
                return true;
            case Lead.Liquid:
                spec = NoteSpec.Bell(hz, ratio: 1f, index: 1.6f * b, indexDecay: 0.4f) with
                {
                    Attack = 0.004f, Decay = 1.2f, Sustain = 0.35f, Hold = hold, Release = LiquidRelease, Send = LiquidSend, ToneHz = 5000,
                    VibratoHz = 4.5f, VibratoDepth = 0.002f, VibratoDelay = LiquidVibratoDelaySeconds, VibratoRise = LiquidVibratoRiseSeconds,
                };
                return true;
            default:
                spec = default;
                return false;
        }
    }

    /// <summary>The pick at a plucked or square lead note's onset (see <see cref="PickPitchRatio"/>): a transient layer, gone in ≈ 25 ms.</summary>
    private static NoteSpec Pick(float hz, float noteGain, float velocity, float pan, int group)
    {
        var centre = Math.Clamp(hz * PickPitchRatio, PickMinHz, PickMaxHz);
        var share = PickShare * (PickVelocityFloor + (1f - PickVelocityFloor) * Math.Clamp(velocity, 0f, 1f));
        return NoteSpec.Noise(centre, centre * 0.7f, 0.01f, q: 1.2f) with
        {
            Attack = 0.0005f, Decay = PickDecaySeconds, Gain = noteGain * share, Pan = pan, Send = 0.05f, Group = group, Transient = true,
        };
    }

    // ---- the kit ---------------------------------------------------------------------------------------------------------

    /// <summary>The expressive kick's body: a sine falling from this pitch to this one in this long (Hz, Hz, seconds; classic 190 → 48 Hz in 60 ms): a quicker drop, a firmer punch.</summary>
    private const float KickStartHz = 200f, KickEndHz = 50f, KickDropSeconds = 0.045f;

    /// <summary>The expressive kick's click: a band of noise falling from this centre to this one (Hz; classic 2.6 → 1.8 kHz, where it blurred into the body), its decay (T60 seconds) and its gain at full velocity (classic 0.04).</summary>
    private const float KickClickHz = 4800f, KickClickToHz = 3200f, KickClickDecaySeconds = 0.01f, KickClickGain = 0.05f;

    /// <summary>The share of the kick's click kept at velocity 0 (it rises linearly to all of it at 1): a soft kick is a thud, a hard one clicks.</summary>
    private const float KickClickVelocityFloor = 0.5f;

    /// <summary>The expressive snare's noise band at the crack (Hz at velocity 0, more per unit of velocity) falling to the classic body band (1.5 kHz) in this long (seconds); its reverb send (classic 0.15).</summary>
    private const float SnareCrackHz = 2200f, SnareCrackVelocityHz = 2000f, SnareSettleSeconds = 0.04f, SnareSend = 0.12f;

    /// <summary>The expressive snare's and clap's noise gains (linear, before velocity; classic 0.09 and 0.1): lower, because their brighter crack measured ≈ 1.5–1.8 dB louder (LUFS) at the classic gain.</summary>
    private const float SnareNoiseGain = 0.078f, ClapGain = 0.083f;

    /// <summary>The expressive clap's band at the onset (Hz at velocity 0, more per unit of velocity), settling to the classic 1.15 kHz in this long (seconds); its reverb send (classic 0.2).</summary>
    private const float ClapCrackHz = 1700f, ClapCrackVelocityHz = 600f, ClapSettleSeconds = 0.03f, ClapSend = 0.15f;

    /// <summary>The expressive closed hat's band (Hz at velocity 0, more per unit of velocity; classic 9.2 kHz) and its decay (T60 seconds at velocity 0, more per unit; classic 35 ms at every velocity).</summary>
    private const float HatHz = 8400f, HatVelocityHz = 1600f, HatDecaySeconds = 0.022f, HatVelocityDecaySeconds = 0.022f;

    /// <summary>The release a struck voice carries from the voice factory (NoteSpec.Tone's), T60 seconds: never used (nothing lets a struck voice go), but the catalogue reports it.</summary>
    private const float StruckFactoryReleaseSeconds = 0.3f;

    /// <summary>The expressive crash's strike: its band starting this high (Hz; classic 7 kHz) and falling to the classic 5.2 kHz over this long (seconds; classic 1.2); its send (classic 0.35).</summary>
    private const float CrashStrikeHz = 9500f, CrashFallSeconds = 0.8f, CrashSend = 0.27f;

    /// <summary>The expressive kick (see <see cref="Kick"/>): the same body envelope, a quicker drop, a higher click that follows the velocity.</summary>
    private void ExpressiveKick(long at, float vel, int g)
    {
        Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Sine, KickStartHz) with { GlideToHz = KickEndHz, Glide = KickDropSeconds, Attack = 0.001f, Decay = 0.32f, Gain = 0.2f * vel, Send = 0.02f, Group = g });
        var click = KickClickGain * vel * (KickClickVelocityFloor + (1f - KickClickVelocityFloor) * Math.Clamp(vel, 0f, 1f));
        Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(KickClickHz, KickClickToHz, 0.006f, q: 0.9f) with { Attack = 0.0005f, Decay = KickClickDecaySeconds, Gain = click, Send = 0, Group = g, Transient = true }); // the beater's click
    }

    /// <summary>The expressive backbeat (see <see cref="Snare"/>): a crack whose brightness follows the velocity, settling into the classic band; drier. The rim is as at Classic (already a 35 ms click).</summary>
    private void ExpressiveSnare(SnareKind kind, long at, float vel, float pan, int g)
    {
        var v = Math.Clamp(vel, 0f, 1f);
        switch (kind)
        {
            case SnareKind.Clap:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(ClapCrackHz + ClapCrackVelocityHz * v, 1150, ClapSettleSeconds, q: 1.1f) with { Attack = 0.003f, Decay = 0.14f, Gain = ClapGain * vel, Pan = pan, Send = ClapSend, Group = g });
                break;
            case SnareKind.Rim:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(2700, 2400, 0.02f, q: 3f) with { Attack = 0.0005f, Decay = 0.035f, Gain = 0.07f * vel, Pan = pan, Send = 0.12f, Group = g });
                Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Triangle, 820f) with { Attack = 0.0005f, Decay = 0.03f, Gain = 0.03f * vel, Pan = pan, Send = 0.05f, Group = g });
                break;
            default:
                Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(SnareCrackHz + SnareCrackVelocityHz * v, 1500, SnareSettleSeconds, q: 0.75f) with { Attack = 0.001f, Decay = 0.17f, Gain = SnareNoiseGain * vel, Pan = pan, Send = SnareSend, Group = g });
                Enqueue(MusicLayer.Drums, at, NoteSpec.Tone(Wave.Triangle, 200f) with { GlideToHz = 160f, Glide = 0.035f, Attack = 0.001f, Decay = 0.08f, Gain = 0.05f * vel, Pan = pan, Send = 0.05f, Group = g });
                break;
        }
    }

    /// <summary>The expressive closed hat (see <see cref="ClosedHat"/>): an accent is brighter and a little longer than a ghost.</summary>
    private void ExpressiveClosedHat(long at, float vel, float pan, int g)
    {
        var v = Math.Clamp(vel, 0f, 1f);
        var hz = HatHz + HatVelocityHz * v;
        Enqueue(MusicLayer.Drums, at, NoteSpec.Noise(hz, hz * 0.93f, 0.02f, q: 1.6f) with { Attack = 0.0005f, Decay = HatDecaySeconds + HatVelocityDecaySeconds * v, Gain = 0.055f * vel, Pan = pan, Send = 0.04f, Group = g });
    }

    /// <summary>The expressive crash (see <see cref="Crash"/>): a brighter strike falling to the classic band, the same ring, less of it in the hall.</summary>
    private void ExpressiveCrash(long at, float vel, int g, MusicLayer? layer)
    {
        var spec = NoteSpec.Noise(CrashStrikeHz, 5200, CrashFallSeconds, q: 0.5f) with { Attack = 0.002f, Decay = 1.5f, Gain = 0.05f * vel, Pan = 0.2f, Send = CrashSend, Group = g };
        if (layer is { } l) Enqueue(l, at, spec);
        else Enqueue(at, spec);
    }
}
