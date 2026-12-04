using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The engine's written-score player (PLANET-79/80, AD-72; live since review SA-3, 2026-11-30; through the sequence transport,
// SynthEngine.Sequences.cs, since synth 0.5): a host's SketchScore played on the engine's own instruments. PlayScore
// schedules a score on any engine as a Sequence, and Render feeds its notes a chunk at a time with a lookahead, so a
// host's music plays through an audio adapter (SynthPlayer.Do) with the mixer controls (master volume, mute, reverb
// level, brightness, layer levels by each note's part) and the transport's. Its notes go through the effects bus (gain 1,
// no generator fade or duck), the shared reverb, the master volume, the limiter and the soft clipper. RenderScore is
// PlayScore on an engine with only the effects bus, rendered in 1024-frame chunks: the same notes queued at the same
// moments as the one-class synth's score synth (both decks stopped), so the same samples (every sketch is in the golden
// file, rendered through here by the FileScape bank's SkySynth.RenderSketch).
// What a change must preserve: Render allocates nothing for a score (the pending list is sized when the score is
// scheduled); the feed rule (FeedSequence: a chunk's notes are queued at the block where the chunk begins, up to the
// chunk's end or the score's end, whichever is first, plus the lookahead), which fixes the order voices start in and so
// the samples.
public partial class SynthEngine
{
    /// <summary>How far ahead of the render cursor a sketch's notes are queued, frames (≈ 46 ms at 44.1 kHz): enough for every note to start on its own frame, short enough to keep the pending list small.</summary>
    private const int SketchLookaheadFrames = 2048;

    /// <summary>
    /// The render chunk for a sketch, frames (≈ 23 ms at 44.1 kHz). It is a whole number of the synth's 64-frame blocks, so
    /// it gives the same samples as any other whole-block size (64, 512); a size that splits a block differs slightly
    /// (SkySynthChunkSizeTests, 2026-11-29). Keep it a multiple of 64. A live score is fed on the same chunk grid.
    /// </summary>
    private const int SketchChunkFrames = 1024;

    /// <summary>The most voices one written note starts (the supersaw's two stacks and bell; the timpani's three voices), for sizing the pending list.</summary>
    private const int MaxVoicesPerSketchNote = 3;

    /// <summary>The pending notes a score may need beyond its own, for the music and the cues scheduled beside it (the list's starting size).</summary>
    private const int PendingHeadroom = 128;

    /// <summary>
    /// How much earlier than its written end a held note is let go, seconds (20 ms): the gap that lets a repeated note
    /// re-articulate (the same rationale as the generated themes' legato gap). The hold rule of every written, sequence
    /// and auditioned note: hold = max(<see cref="MinimumHoldSeconds"/>, length − this). Named in 0.6 (ART-7), unchanged.
    /// </summary>
    private const float ArticulationGapSeconds = 0.02f;

    /// <summary>
    /// The shortest time any held note is held before its release, seconds (40 ms): a note written shorter (a 0-length hit,
    /// a 32nd at a fast tempo) still sounds this long, so it is heard. Named in 0.6 (ART-7), unchanged.
    /// </summary>
    private const float MinimumHoldSeconds = 0.04f;

    /// <summary>
    /// Plays <paramref name="score"/> from its start, <paramref name="delay"/> after the render cursor (0: from the next
    /// rendered frame), through the sequence transport (<see cref="PlaySequence"/> of <see cref="Scores.Sequence.FromScore"/>:
    /// one lane per part, the score's own tempo map as the beat grid for tempo changes and the source tempo reported, or a
    /// 120 BPM grid for a score without one: BRIEF-2), replacing whatever it was playing (whose voices are
    /// released in ≈ 60 ms). Every note starts on its own frame, transposed by nothing, on its instrument, with its
    /// <see cref="SketchNote.Shape"/>, on its part's <see cref="MusicLayer"/>, through the effects group: the master volume,
    /// <see cref="Mute"/>, <see cref="ReverbLevel"/>, <see cref="Brightness"/>, the layer levels and <see cref="TempoScale"/>
    /// apply (at 1, the samples of the score player before the transport existed); <see cref="MusicVolume"/> and a
    /// generator's own fades do not. The transport's other controls (pause, seek, lanes) work on it too. On an engine with
    /// generated music (a bank's generator) the score plays over it, its notes counted as effects when voices run short.
    /// Call it between renders (an adapter's lock: <c>player.Do(s =&gt; s.PlayScore(score))</c>); it may allocate, Render does not.
    /// </summary>
    public void PlayScore(SketchScore score, TimeSpan delay = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        PlaySequence(Scores.Sequence.FromScore(score), TimeSpan.Zero, delay);
        _seqScore = score;
    }

    /// <summary>Stops the score <see cref="PlayScore"/> started (if it is still the transport's): its voices are released in ≈ 60 ms and its queued notes dropped.</summary>
    public void StopScore()
    {
        if (_seqScore != null) StopSequence();
    }

    /// <summary>The score <see cref="PlayScore"/> started, while it plays or is paused (null once its <see cref="SketchScore.Duration"/> has been rendered, it is stopped or replaced).</summary>
    public SketchScore? Score => _seqState is SequenceState.Playing or SequenceState.Paused ? _seqScore : null;

    /// <summary>How far into <see cref="Score"/> the transport is (negative while a delayed start waits; zero without a score).</summary>
    public TimeSpan ScorePosition => Score == null ? TimeSpan.Zero : SequencePosition;

    /// <summary>
    /// The longest offline render (<see cref="RenderScore(SketchScore, int, int)"/>, <see cref="RenderSequence(Sequence, SequenceRenderOptions?)"/>),
    /// frames: the whole render is one interleaved float array, and an array holds at most <see cref="Array.MaxLength"/>
    /// elements (≈ 1.07 billion frames: ≈ 6.76 h at 44.1 kHz, ≈ 8 GB of memory). Longer music is refused with an
    /// <see cref="ArgumentException"/> before anything is allocated; render it in parts with a live engine
    /// (<see cref="PlaySequence"/>, <see cref="Render(Span{float})"/> into a buffer of your own), which has no length limit.
    /// </summary>
    public static long MaxOfflineRenderFrames => Array.MaxLength / 2;

    /// <summary>Refuses an offline render longer than <see cref="MaxOfflineRenderFrames"/>, saying the limit.</summary>
    private static void CheckOfflineLength(long frames, int sampleRateHz, string paramName)
    {
        if (frames <= MaxOfflineRenderFrames) return;
        throw new ArgumentException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{frames} frames is longer than one offline render holds ({MaxOfflineRenderFrames} frames, {MaxOfflineRenderFrames / (double)sampleRateHz / 3600:0.##} h at {sampleRateHz} Hz): render it in parts on a live engine"), paramName);
    }

    /// <summary>
    /// Renders <paramref name="score"/> as interleaved stereo at <paramref name="sampleRateHz"/>: every note on its frame,
    /// on the engine's instruments, through the mix chain. Deterministic for a score and seed. Each sample |x| &lt; 1 (the
    /// engine's output contract). Not for the audio thread (it allocates the whole buffer); to play a score live, or with
    /// the mixer controls, make a <see cref="SynthEngine"/> and call <see cref="PlayScore"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The score is longer than <see cref="MaxOfflineRenderFrames"/> (≈ 6.76 h at 44.1 kHz).</exception>
    public static float[] RenderScore(SketchScore score, int sampleRateHz = DefaultSampleRateHz, int seed = 72) => RenderScore(score, AuroraFeatures.None, sampleRateHz, seed);

    /// <summary>
    /// <see cref="RenderScore(SketchScore, int, int)"/> with the aurora features in <paramref name="auroraOff"/> switched
    /// off on every aurora note (PLANET-173, AD-95: the demonstration of what each feature contributes); every other
    /// instrument sounds as usual.
    /// </summary>
    public static float[] RenderScore(SketchScore score, AuroraFeatures auroraOff, int sampleRateHz = DefaultSampleRateHz, int seed = 72) =>
        RenderScore(score, DefaultVoicing, auroraOff, sampleRateHz, seed);

    /// <summary>
    /// <see cref="RenderScore(SketchScore, AuroraFeatures, int, int)"/> with the instruments voiced as
    /// <paramref name="voicing"/> (<see cref="Voicing"/>): <see cref="InstrumentVoicing.Classic"/> renders a score as up to
    /// synth 0.5, for comparison; the other overloads use <see cref="DefaultVoicing"/>.
    /// </summary>
    public static float[] RenderScore(SketchScore score, InstrumentVoicing voicing, AuroraFeatures auroraOff = AuroraFeatures.None, int sampleRateHz = DefaultSampleRateHz, int seed = 72)
    {
        ArgumentNullException.ThrowIfNull(score);
        // An engine with only the effects bus: what the one-class synth's score synth (both decks stopped) played, sample
        // for sample (its other buses were silent and skipped; the golden file renders every sketch through here).
        var s = new SynthEngine(seed, sampleRateHz) { _auroraOff = auroraOff, Voicing = voicing };
        var total = (long)Math.Ceiling(score.Duration.TotalSeconds * sampleRateHz);
        CheckOfflineLength(total, sampleRateHz, nameof(score));
        var output = new float[total * 2];
        s.PlayScore(score);
        // Whole 1024-frame chunks, so every chunk is fed at the first block of its chunk (FeedScore).
        for (long done = 0; done < total;)
        {
            var n = (int)Math.Min(SketchChunkFrames, total - done);
            s.Render(output.AsSpan((int)(done * 2), n * 2));
            done += n;
        }

        return output;
    }

    /// <summary>
    /// Queues one sketch note on its instrument at frame <paramref name="at"/> into voice group <paramref name="g"/>: offline,
    /// the effects bus (gain 1, the reverb as each voice's send sets) for a host's score; a generator's own bus for a piece
    /// it plays (the FileScape bank's decks, AD-79), <paramref name="transposeSemitones"/> into its key. With
    /// <paramref name="layered"/> every voice of the note is scheduled on its part's <see cref="MusicLayer"/>
    /// (<see cref="LayerOf"/>), so the layer levels act on written pieces as on generated music (review SA-1); the kit's
    /// drums are always on the drums layer (their helpers tag them, as in every score).
    /// </summary>
    protected void PlayWrittenNote(in SketchNote n, long at, int g, int transposeSemitones, bool layered)
    {
        // The note's shape applies to every voice it starts, the kit's helpers' too (Enqueue reads it; null: as voiced).
        _noteShape = n.Shape;
        try
        {
            PlaySketchVoices(n.Instrument, n.Part, n.MidiNote, n.Velocity, n.Pan, n.Length.ToSecondsF(), at, g, transposeSemitones, layered);
        }
        finally
        {
            _noteShape = null;
            ClearShapes();
        }
    }

    /// <summary>
    /// The shape of the written note whose voices are being queued (null otherwise, and for every other note): set only
    /// around <see cref="PlaySketchVoices"/>, read by <see cref="Enqueue(long, NoteSpec)"/>.
    /// </summary>
    private NoteShape? _noteShape;

    /// <summary>
    /// Every voice of one written note (see <see cref="PlayWrittenNote"/>): <paramref name="instrument"/> playing
    /// <paramref name="midiNote"/> at <paramref name="velocity"/> and <paramref name="pan"/>, held
    /// <paramref name="lengthSeconds"/> of real time (a written score's length; a sequence's at its playback tempo), on
    /// <paramref name="part"/>'s layer when <paramref name="layered"/>. Taking the note's fields rather than a
    /// <see cref="SketchNote"/> lets the sequence transport voice a note with a scaled length and an overridden
    /// instrument; the arithmetic is the one written notes always had.
    /// </summary>
    private void PlaySketchVoices(SketchInstrument instrument, SketchPart part, int midiNote, float velocity, float pan, float lengthSeconds, long at, int g, int transposeSemitones, bool layered)
    {
        var layer = layered ? LayerOf(part) : null;
        var hz = MidiHz(midiNote + transposeSemitones);
        // A held note ends ArticulationGapSeconds before its written end, so repeated notes re-articulate; never shorter than MinimumHoldSeconds.
        var hold = MathF.Max(MinimumHoldSeconds, lengthSeconds - ArticulationGapSeconds);
        var v = velocity;
        // The instrument's override (SetInstrumentShape; null: none), resolved with the note's shape and the lane's in Shaped.
        _instrumentShapeNow = (uint)instrument < (uint)_instrumentShapes.Length ? _instrumentShapes[(int)instrument] : null;
        _shaping = _noteShape != null || _instrumentShapeNow != null || _laneShapeNow != null;
        // Synth 0.6: the instruments added in 0.6, and the older ones the expressive voicing changes, are voiced in
        // SynthEngine.ExpressiveVoicing.cs (at Classic an older instrument never goes there: its samples are unchanged).
        if ((instrument >= FirstLibraryInstrument || _voicing != InstrumentVoicing.Classic) && PlayArticulatedVoices(instrument, midiNote, v, pan, lengthSeconds, at, g, layer, hz))
        {
            _instrumentShapeNow = null; // as at the end of this method
            _shaping = false;
            return;
        }

        switch (instrument)
        {
            case SketchInstrument.Bell: Lead1(Lead.Bell, 0.075f); break;
            case SketchInstrument.Glass: Lead1(Lead.Glass, 0.065f); break;
            case SketchInstrument.Marimba: Lead1(Lead.Marimba, 0.08f); break;
            case SketchInstrument.Pluck: Lead1(Lead.Pluck, 0.06f); break;
            case SketchInstrument.Clarinet: Lead1(Lead.Clarinet, 0.07f); break;
            case SketchInstrument.Horn: Lead1(Lead.Horn, 0.06f); break;
            case SketchInstrument.Violins: Lead1(Lead.Violins, 0.05f); break;
            case SketchInstrument.Cello: Lead1(Lead.Cello, 0.06f); break;
            case SketchInstrument.Flute:
                Lead1(Lead.Flute, 0.075f);
                Q(NoteSpec.Noise(hz * 2f, hz * 1.5f, 0.05f, q: 2f) with { Attack = 0.01f, Decay = 0.08f, Gain = 0.075f * v * 0.25f, Pan = pan, Send = 0.4f, Group = g, Transient = true }); // the breath
                break;
            case SketchInstrument.SuperSaw:
            {
                var spec = LeadSpec(Lead.SuperSaw, hz, hold) with { Gain = 0.045f * v, Group = g };
                Q(spec with { Pan = pan - 0.45f });
                Q(spec with { FreqHz = hz * 1.003f, DetuneCents = 9f, Pan = pan + 0.45f });
                Q(NoteSpec.Bell(hz * 2f, ratio: 2f, index: 1f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.25f, Gain = 0.075f * v * 0.3f, Pan = pan, Send = 0.3f, Group = g, Transient = true }); // the attack bell
                break;
            }

            case SketchInstrument.Unstable:
            {
                var spec = LeadSpec(Lead.Unstable, hz, hold) with { Group = g };
                Q(spec with { Gain = 0.07f * v * 0.75f, Pan = pan - 0.2f });
                Q(spec with { FreqHz = hz * UnstableTwinRatio, VibratoHz = 0.93f, Gain = 0.07f * v * 0.6f, Pan = pan + 0.25f });
                break;
            }

            case SketchInstrument.Harp:
                Q(NoteSpec.Bell(hz, ratio: 2f, index: 0.8f, indexDecay: 0.05f) with { Attack = 0.002f, Decay = 1.4f, Gain = 0.045f * v, Pan = pan, Send = 0.6f, ToneHz = 5000, Group = g });
                break;
            case SketchInstrument.Pad:
                Q(NoteSpec.Tone(Wave.Triangle, hz) with { Attack = 0.25f, Decay = 2f, Sustain = 0.75f, Hold = hold, Release = 0.8f, Gain = 0.03f * v, ToneHz = 1400, Pan = pan, Send = 0.5f, Group = g });
                break;
            case SketchInstrument.StringPad:
                Q(LeadSpec(Lead.Violins, hz, hold) with { Attack = 0.35f, Release = 0.7f, Gain = 0.022f * v, Pan = pan, Send = 0.65f, ToneHz = 1800, Group = g });
                break;
            case SketchInstrument.Bass:
                Q(NoteSpec.Tone(Wave.Triangle, hz) with { Attack = 0.004f, Decay = 0.9f, Sustain = 0.5f, Hold = hold, Release = 0.12f, Gain = 0.07f * v, ToneHz = 900, Pan = 0f, Send = 0.05f, Group = g });
                Q(NoteSpec.Tone(Wave.Sine, hz * 0.5f) with { Attack = 0.006f, Decay = 1.2f, Sustain = 0.6f, Hold = hold, Release = 0.12f, Gain = 0.06f * v, Pan = 0f, Send = 0f, Group = g });
                break;
            case SketchInstrument.SawBass:
                Q(NoteSpec.Saw(hz, 2, 6f, 700f) with { ToneToHz = 380f, ToneGlide = 0.12f, Attack = 0.003f, Decay = 0.35f, Sustain = 0.4f, Hold = hold, Release = 0.06f, Gain = 0.05f * v, Pan = 0f, Send = 0.04f, Group = g });
                Q(NoteSpec.Tone(Wave.Sine, hz * 0.5f) with { Attack = 0.004f, Decay = 0.5f, Sustain = 0.5f, Hold = hold, Release = 0.06f, Gain = 0.05f * v, Send = 0f, Group = g });
                break;
            case SketchInstrument.SubBoom:
                Q(NoteSpec.Tone(Wave.Sine, 70f) with { GlideToHz = 34f, Glide = 1.2f, Attack = 0.003f, Decay = 2.0f, Gain = 0.14f * v, Send = 0.05f, Group = g });
                break;
            case SketchInstrument.Kick: Kick(at, v, g); break;
            case SketchInstrument.BigKick: BigKick(at, v, g); break;
            case SketchInstrument.Snare: Snare(SnareKind.Snare, at, v, pan, g); break;
            case SketchInstrument.Hat: ClosedHat(at, v, pan, g); break;
            case SketchInstrument.OpenHat: OpenHat(at, v, g); break;
            case SketchInstrument.Crash: Crash(at, v, g, part == SketchPart.Effect && layered ? null : MusicLayer.Drums); break; // an Effect-part crash is on no layer, as documented
            case SketchInstrument.Riser:
            {
                var len = lengthSeconds;
                Q(NoteSpec.Noise(600, 7000, len, q: 1.4f) with { Attack = len, Decay = 0.3f, Gain = 0.04f * v, Pan = pan, Send = 0.5f, Group = g });
                break;
            }

            case SketchInstrument.AuroraPad: Aurora(AuroraRole.Pad, 0.02f); break;
            case SketchInstrument.AuroraLead: Aurora(AuroraRole.Lead, 0.034f); break;
            case SketchInstrument.AuroraBass: Aurora(AuroraRole.Bass, 0.05f); break;
            case SketchInstrument.Timpani:
                Q(NoteSpec.Tone(Wave.Sine, hz * 1.01f) with { GlideToHz = hz, Glide = 0.08f, Attack = 0.002f, Decay = 1.1f, Gain = 0.12f * v, Pan = 0.05f, Send = 0.35f, Group = g });
                Q(NoteSpec.Tone(Wave.Triangle, hz * 1.5f) with { Attack = 0.002f, Decay = 0.35f, Gain = 0.03f * v, ToneHz = 900, Send = 0.35f, Group = g });
                Q(NoteSpec.Noise(500, 300, 0.05f, q: 0.8f, lowpass: true) with { Attack = 0.001f, Decay = 0.06f, Gain = 0.05f * v, Send = 0.3f, Group = g, Transient = true }); // the mallet
                break;
            default: PlayGeneralVoices(instrument, midiNote, v, pan, at, g, layer, hz, hold); break; // the instruments added for general music (SynthEngine.GeneralInstruments.cs)
        }

        _instrumentShapeNow = null; // the callers clear these too, should a voice throw (a generator's bad bus)
        _shaping = false;

        // Every voice of the note: on its part's layer when layered (at a level of 1 the note passes untouched), else untagged.
        void Q(NoteSpec spec)
        {
            if (layer is { } l) Enqueue(l, at, spec);
            else Enqueue(at, spec);
        }

        // One lead voice at a base gain (linear, before velocity; levels set by ear against the bed, rationale not recorded).
        void Lead1(Lead lead, float baseGain) => Q(LeadSpec(lead, hz, hold) with { Gain = baseGain * v, Pan = pan, Group = g });

        // An aurora note (AD-79) at a base gain (linear, before velocity; set by measurement so it is about as loud as the
        // instrument it stands in for in the before/after comparison); velocity also opens its filter (AuroraSpec).
        void Aurora(AuroraRole role, float baseGain) => Q(WithoutFeatures(AuroraSpec(role, hz, hold, v), _auroraOff) with { Gain = baseGain * v, Pan = pan, Group = g });
    }

    /// <summary>
    /// <paramref name="voice"/> with the shapes of the note being voiced applied (review SA-3; synth 0.6, ART-4), value by
    /// value: the lane's override (<see cref="SetLaneShape"/>) over the note's own <see cref="NoteShape"/> over the
    /// instrument's override (<see cref="SetInstrumentShape"/>) over the voice as the instrument made it. The attack and
    /// release replaced on every voice; the filter cutoffs (tone, sweep, noise band) and the FM depth scaled by the
    /// brightness in force times every shape's <see cref="NoteShape.BrightnessScale"/>; the reverb send replaced; the decay replaced on body voices only (not a <see cref="NoteSpec.Transient"/>
    /// layer); the sustain replaced on held body voices only (a voice with no hold ends by itself and must keep doing so).
    /// <para>What a change must preserve: with only a note shape (the 0.5 case) the attack, release, send and brightness
    /// arithmetic is exactly 0.5's (the same conversions, the same products), so shaped scores keep their samples; nothing
    /// allocates (it runs on the audio thread while a sequence is fed).</para>
    /// </summary>
    private NoteSpec Shaped(NoteSpec voice)
    {
        NoteShape? lane = _laneShapeNow, note = _noteShape, instrument = _instrumentShapeNow;
        if ((lane?.Attack ?? note?.Attack ?? instrument?.Attack) is { } attack) voice = voice with { Attack = attack.ToSecondsF() };
        if ((lane?.Release ?? note?.Release ?? instrument?.Release) is { } release) voice = voice with { Release = release.ToSecondsF() };
        if ((lane?.ReverbSend ?? note?.ReverbSend ?? instrument?.ReverbSend) is { } send) voice = voice with { Send = send };
        if (NoteShape.EffectiveBrightness(lane, note, instrument) is var b && b != 1f)
        {
            voice = voice with
            {
                ToneHz = voice.ToneHz * b, ToneToHz = voice.ToneToHz * b, CutoffHz = voice.CutoffHz * b,
                CutoffToHz = voice.CutoffToHz * b, FmIndex = voice.FmIndex * b,
            };
        }

        if (!voice.Transient)
        {
            if ((lane?.Decay ?? note?.Decay ?? instrument?.Decay) is { } decay) voice = voice with { Decay = decay.ToSecondsF() };
            if (voice.Hold > 0f && (lane?.Sustain ?? note?.Sustain ?? instrument?.Sustain) is { } sustain) voice = voice with { Sustain = sustain };
        }

        return voice;
    }

    /// <summary>
    /// The layer a written note's part plays on (review SA-1): drums on the drums, the bass on the bass, chords, arpeggios
    /// and counter-lines on the harmony, the melody and its colour notes on the melody; an effect (a riser, a crash) on
    /// none, at its written level, like the generated scores' transition effects.
    /// </summary>
    private static MusicLayer? LayerOf(SketchPart part) => part switch
    {
        SketchPart.Drums => MusicLayer.Drums,
        SketchPart.Bass => MusicLayer.Bass,
        SketchPart.Chord or SketchPart.Arpeggio or SketchPart.Counter => MusicLayer.Harmony,
        SketchPart.Melody or SketchPart.Colour => MusicLayer.Melody,
        _ => null,
    };
}
