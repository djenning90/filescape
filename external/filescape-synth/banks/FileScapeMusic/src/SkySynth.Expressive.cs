using FileScape.Synth.Scores;

namespace FileScape.Synth;

// FileScape's generated worlds and cues at InstrumentVoicing.Expressive (synth 0.6, slice WORLDS). The engine's expressive
// voicing re-voices the leads and the kit (SynthEngine.ExpressiveVoicing.cs, .ExpressiveWorlds.cs); the beds, grooves and
// cues here are this bank's own inline NoteSpecs, so each important one passes through one of the helpers below, which
// returns the classic spec unchanged at Classic and its expressive version at Expressive. What the measurements of the
// worlds showed (SkySynthWorldsEvidenceTests, SKYSYNTH_WORLDS_DIR, metrics.md beside the clips) and what changes:
//   - pads: three static triangles (or saw sections) held for bars, deep in the hall (send 0.5–0.75): a slow, staggered
//     drift of pitch on each voice (a chorus-like motion) and a lower send; the orchestra's sections and basses, slow to
//     speak (0.2–0.25 s), get the attack and send the expressive strings have (INST);
//   - basses: plucked triangles and squares as dark at the onset as later: a short filter bite at the onset that follows
//     the velocity, settling to the classic tone; the FM bass's index follows the velocity; the drop's saw bass bites; the
//     reese has more mid (its harmonics carry it where the sub cannot) for a little less sub;
//   - arpeggios, stabs and counter-lines: lower sends (a 16th arpeggio at send 0.45 piles its tails up), the glass
//     arpeggio's FM index follows the accent;
//   - the square and pluck leads (WSL's theme and command line, the trails' motif): a pick at the onset (the engine's
//     EnqueueOnsetTransient), as the orchestral leads (Violins, Cello, Clarinet, Oboe through PlayLead and the theme) have
//     their bow or breath; none of them on a legato glide (a slurred note is not re-articulated);
//   - the hub's music box, journeys and arrival bells: drier, the music box's strike follows its accent;
//   - cues: the bell tower's partials a little drier with a brighter clang (its 10 partials at send 0.55 had the largest
//     reverb share of any clip), the arrival chord's attack shorter (it lands on the beat) and drier. Launch, landing,
//     select and the hazard cues are unchanged: they are already short, dry and defined.
// The hazard world keeps its score and its unstable lead (never re-voiced); it changes only through the kit's snare and
// crash. Nothing here changes a note, a time, a tempo, a duck, an arrangement or a cue's timing. The helpers here add no
// voice, but the onset transients do: at Expressive each pick, bow or breath is one more voice per affected lead note
// (VoicesPerNote counts it), and every voice start draws the engine's noise seed (NextSeed, the stream Rand01 reads),
// so at Expressive every later voice's seed and drift, and Rand01's draws (a footstep's cutoff in Step), differ from
// Classic. Determinism holds within a voicing; nothing is shared between the two.
// What a change must preserve: at Classic every helper returns its argument and EnqueueOnsetTransient queues nothing (the
// golden file's /classic lines are the 0.5 lines, and the Rand01 order at Classic is unchanged); each world's loudness
// stays within about ±1 dB LUFS of Classic (metrics.md); DECKS-3 (EscapePad) is untouched. The abyss has no voicing of its
// own: it plays the Expressive kit by default (the engine's voicing), and its Classic render is the one pinned by a hash
// (The_abyss_is_the_AD52_hazard_score_unchanged), with the Expressive render hashed beside it.
public sealed partial class SkySynth
{
    /// <summary>True when the engine voices its notes expressively (<see cref="SynthEngine.Voicing"/>).</summary>
    private bool Expressive => Voicing == InstrumentVoicing.Expressive;

    // ---- pads ------------------------------------------------------------------------------------------------------------

    /// <summary>The pads' slow pitch drift: the first voice's rate (Hz), how much faster each next voice drifts (Hz), and its depth (a fraction of the pitch: ≈ 3 cents).</summary>
    private const float PadDriftHz = 0.23f, PadDriftStepHz = 0.07f, PadDriftDepth = 0.0018f;

    /// <summary>The classic worlds' pad send (classic 0.5) and the festival's (classic 0.5) and drum and bass's (classic 0.75) at Expressive.</summary>
    private const float PadSend = 0.4f, FestivalPadSend = 0.4f, DrumAndBassPadSend = 0.6f;

    /// <summary>The orchestra's sections' and basses' attacks (seconds; classic 0.25 and 0.2) and sends (classic 0.65 and 0.45) at Expressive.</summary>
    private const float OrchestraSectionAttack = 0.12f, OrchestraBassAttack = 0.1f, OrchestraSectionSend = 0.45f, OrchestraBassSend = 0.35f;

    /// <summary>The orchestra's pizzicato, spiccato and harp sends at Expressive (classic 0.45, 0.45 and 0.6).</summary>
    private const float OrchestraPluckedSend = 0.35f, HarpSend = 0.45f;

    /// <summary>A classic world's pad voice <paramref name="index"/> (of its chord): at Expressive with a slow drift of its own and a lower send.</summary>
    private NoteSpec PadVoice(NoteSpec classic, int index) =>
        Expressive && classic.Hold > 0f ? classic with { VibratoHz = PadDriftHz + PadDriftStepHz * index, VibratoDepth = PadDriftDepth, Send = PadSend } : classic;

    /// <summary>The festival's pad voice: at Expressive a lower send (it is pumped by the kick already: the motion is there).</summary>
    private NoteSpec FestivalPadVoice(NoteSpec classic) => Expressive ? classic with { Send = FestivalPadSend } : classic;

    /// <summary>Drum and bass's strings: at Expressive a lower send (still airy).</summary>
    private NoteSpec DrumAndBassPadVoice(NoteSpec classic) => Expressive ? classic with { Send = DrumAndBassPadSend } : classic;

    /// <summary>An orchestra section voice (violins II, violas, cellos): at Expressive it speaks sooner and sits less deep in the hall.</summary>
    private NoteSpec OrchestraSection(NoteSpec classic) => Expressive ? classic with { Attack = OrchestraSectionAttack, Send = OrchestraSectionSend } : classic;

    /// <summary>The orchestra's basses: at Expressive they speak sooner and sit less deep in the hall.</summary>
    private NoteSpec OrchestraBass(NoteSpec classic) => Expressive ? classic with { Attack = OrchestraBassAttack, Send = OrchestraBassSend } : classic;

    /// <summary>The orchestra's pizzicato and spiccato: at Expressive drier, so each stroke is heard.</summary>
    private NoteSpec OrchestraPlucked(NoteSpec classic) => Expressive ? classic with { Send = OrchestraPluckedSend } : classic;

    /// <summary>The orchestra's harp: at Expressive drier.</summary>
    private NoteSpec HarpVoice(NoteSpec classic) => Expressive ? classic with { Send = HarpSend } : classic;

    // ---- basses ----------------------------------------------------------------------------------------------------------

    /// <summary>A plucked or square bass's onset: its filter starts this many times brighter at velocity 1 (less when softer) and settles to the classic tone in this long, seconds.</summary>
    private const float BassBiteRatio = 2.3f, BassBiteSettleSeconds = 0.045f;

    /// <summary>The share of the bass's onset bite kept at velocity 0 (all of it at 1).</summary>
    private const float BassBiteVelocityFloor = 0.5f;

    /// <summary>The basses' send at Expressive (classic 0.05–0.1): a bass in the hall only muddies the low end.</summary>
    private const float BassSend = 0.04f;

    /// <summary>The hub's sub bass's attack at Expressive, seconds (classic 0.03: the note arrived after the beat).</summary>
    private const float SubBassAttack = 0.015f;

    /// <summary>The FM bass's index at velocity 0 as a share of the classic one (all of it at 1): softer notes are rounder.</summary>
    private const float FmBassIndexFloor = 0.7f;

    /// <summary>The reese at Expressive: its saws' filter (Hz from, Hz to; classic 260 → 650) and its sub's gain (classic 0.08); the heavy reese's sub (classic 0.1).</summary>
    private const float ReeseFromHz = 360f, ReeseToHz = 820f, ReeseSubGain = 0.07f, HeavyReeseSubGain = 0.09f;

    /// <summary>A world's bass note (<see cref="Bass"/>): at Expressive with an onset that bites (the filter, or the FM index, following <paramref name="vel"/>) and almost dry.</summary>
    private NoteSpec BassVoice(BassKind kind, NoteSpec classic, float vel)
    {
        if (!Expressive) return classic;
        var v = Math.Clamp(vel, 0f, 1f);
        switch (kind)
        {
            case BassKind.Sub:
                return classic with { Attack = SubBassAttack, Send = BassSend };
            case BassKind.Fm:
                return classic with { FmIndex = classic.FmIndex * (FmBassIndexFloor + (1f - FmBassIndexFloor) * v), Send = BassSend };
            default:
            {
                var bite = 1f + (BassBiteRatio - 1f) * (BassBiteVelocityFloor + (1f - BassBiteVelocityFloor) * v);
                return classic with { ToneHz = classic.ToneHz * bite, ToneToHz = classic.ToneHz, ToneGlide = BassBiteSettleSeconds, Send = BassSend };
            }
        }
    }

    /// <summary>The festival drop's saw bass (<see cref="SawBass"/>): at Expressive its filter bites at the onset and settles to the classic tone.</summary>
    private NoteSpec SawBassVoice(NoteSpec classic) =>
        Expressive ? classic with { ToneHz = classic.ToneHz * BassBiteRatio, ToneToHz = classic.ToneHz, ToneGlide = BassBiteSettleSeconds } : classic;

    /// <summary>
    /// The reese at Expressive (see <see cref="Reese"/>; <paramref name="held"/> is its hold): the same voices and envelopes,
    /// the saws' filter higher (more of the growl's mid, which carries on speakers that cannot play the sub) and the sub a
    /// little lower, so the bass is defined rather than a wall of sub. The heavy reese keeps its filter and loses a little sub.
    /// </summary>
    private void ExpressiveReese(Deck d, long at, float hz, float held, bool heavy)
    {
        if (!heavy)
        {
            Enqueue(MusicLayer.Bass, at, NoteSpec.Saw(hz, 2, 14f, ReeseFromHz) with { ToneToHz = ReeseToHz, ToneGlide = held, Attack = 0.01f, Decay = 2f, Sustain = 0.9f, Hold = held, Release = 0.08f, Gain = 0.055f, Send = BassSend, Group = d.Group });
            Enqueue(MusicLayer.Bass, at, NoteSpec.Tone(Wave.Sine, hz * 0.5f) with { Attack = 0.01f, Decay = 2f, Sustain = 0.9f, Hold = held, Release = 0.08f, Gain = ReeseSubGain, Send = 0f, Group = d.Group });
            return;
        }

        Enqueue(MusicLayer.Bass, at, NoteSpec.Saw(hz, 2, 18f, 400f) with { ToneToHz = 1600f, ToneGlide = held, Attack = 0.008f, Decay = 2f, Sustain = 0.9f, Hold = held, Release = 0.08f, Gain = 0.06f, Send = BassSend, Group = d.Group });
        Enqueue(MusicLayer.Bass, at, NoteSpec.Saw(hz * 2f, 1, 0f, 900f) with { ToneToHz = 2200f, ToneGlide = held, Attack = 0.01f, Decay = 2f, Sustain = 0.8f, Hold = held, Release = 0.08f, Gain = 0.03f, Pan = 0.2f, Send = 0.1f, Group = d.Group });
        Enqueue(MusicLayer.Bass, at, NoteSpec.Tone(Wave.Sine, hz * 0.5f) with { Attack = 0.01f, Decay = 2f, Sustain = 0.9f, Hold = held, Release = 0.08f, Gain = HeavyReeseSubGain, Send = 0f, Group = d.Group });
    }

    // ---- arpeggios, stabs, counter-lines ---------------------------------------------------------------------------------

    /// <summary>The glass arpeggio's send at Expressive (classic 0.45) and its FM index at an unaccented note as a share of an accented one's.</summary>
    private const float ArpSend = 0.3f, ArpIndexFloor = 0.8f;

    /// <summary>The commit stab's send (classic 0.15; its click is its onset).</summary>
    private const float StabSend = 0.1f;

    /// <summary>The counter-lines' attack (seconds; classic 0.03) and send (classic 0.4).</summary>
    private const float CounterAttack = 0.015f, CounterSend = 0.3f;

    /// <summary>An arpeggio note (<see cref="ArpSpec"/>) at accent <paramref name="vel"/> (1 on the beat): at Expressive drier, the glass's strike following the accent.</summary>
    private NoteSpec ArpVoice(ArpKind kind, float hz, float vel)
    {
        var classic = ArpSpec(kind, hz);
        if (!Expressive) return classic;
        var v = Math.Clamp(vel, 0f, 1f);
        return classic with { FmIndex = classic.FmIndex * (ArpIndexFloor + (1f - ArpIndexFloor) * v), Send = ArpSend };
    }

    /// <summary>A commit stab's chord tone: at Expressive drier.</summary>
    private NoteSpec StabVoice(NoteSpec classic) => Expressive ? classic with { Send = StabSend } : classic;

    /// <summary>A counter-line note (a soft triangle): at Expressive it speaks sooner and is drier.</summary>
    private NoteSpec CounterVoice(NoteSpec classic) => Expressive ? classic with { Attack = CounterAttack, Send = CounterSend } : classic;

    // ---- the hub's bells -------------------------------------------------------------------------------------------------

    /// <summary>The hub's music box at Expressive: its send (classic 0.45), its FM index decay (seconds; classic 0.25) and its index at an unaccented note as a share of an accented one's.</summary>
    private const float MusicBoxSend = 0.33f, MusicBoxIndexDecaySeconds = 0.2f, MusicBoxIndexFloor = 0.8f;

    /// <summary>The hub's journeys' and the arrival bells' sends at Expressive (classic 0.55 and 0.5).</summary>
    private const float JourneySend = 0.4f, ArrivalBellSend = 0.4f;

    /// <summary>A music-box bell at accent <paramref name="accent"/>: at Expressive drier, a strike that settles sooner and follows the accent.</summary>
    private NoteSpec MusicBoxBell(NoteSpec classic, float accent) =>
        Expressive
            ? classic with { FmIndex = classic.FmIndex * (MusicBoxIndexFloor + (1f - MusicBoxIndexFloor) * Math.Clamp(accent, 0f, 1f)), FmIndexDecay = MusicBoxIndexDecaySeconds, Send = MusicBoxSend }
            : classic;

    /// <summary>A bell given a lower send at Expressive (<paramref name="send"/>).</summary>
    private NoteSpec Drier(NoteSpec classic, float send) => Expressive ? classic with { Send = send } : classic;

    // ---- cues ------------------------------------------------------------------------------------------------------------

    /// <summary>The bell tower's partials' send at Expressive (classic 0.55) and its clang's band (Hz from, Hz to; classic 2.5 → 5 kHz).</summary>
    private const float BellTollSend = 0.45f, BellClangHz = 3500f, BellClangToHz = 6000f;

    /// <summary>The arrival chord's attack (seconds; classic 0.012) and send (classic 0.4), and its bell's send (classic 0.5), at Expressive.</summary>
    private const float ArriveAttack = 0.006f, ArriveSend = 0.32f, ArriveBellSend = 0.4f;

    /// <summary>A bell-tower partial: at Expressive a little drier, so the answer is not under the first strike's hall.</summary>
    private NoteSpec BellTollPartial(NoteSpec classic) => Expressive ? classic with { Send = BellTollSend } : classic;

    /// <summary>The bell tower's clang: at Expressive a brighter band, so the strike is defined.</summary>
    private NoteSpec BellTollClang(NoteSpec classic) => Expressive ? classic with { CutoffHz = BellClangHz, CutoffToHz = BellClangToHz } : classic;

    /// <summary>An arrival chord tone: at Expressive it speaks on the beat and is drier.</summary>
    private NoteSpec ArriveTone(NoteSpec classic) => Expressive ? classic with { Attack = ArriveAttack, Send = ArriveSend } : classic;
}
