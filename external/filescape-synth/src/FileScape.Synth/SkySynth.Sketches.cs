using FileScape.Synth.Scores;

namespace FileScape.Synth;

// PLANET-79/80 (AD-72): written scores played on SkySynth's own instruments. Offline (RenderSketch) a score synth has no
// live world music (both decks are stopped before the first block), so only the score's notes sound; they go through the
// effects group (gain 1, no deck fade, no duck), the shared reverb, the master volume, the limiter and the soft clipper
// exactly as the game's sound does.
// Live (review SA-3, 2026-11-30): PlayScore schedules a host's own SketchScore on any synth, and Render feeds its notes a
// chunk at a time with the same lookahead, so a host's music plays through an audio adapter (SynthPlayer.Do) with the
// mixer controls (master volume, mute, reverb level, brightness, layer levels by each note's part). RenderSketch is
// PlayScore on a score synth rendered in 1024-frame chunks: the same notes queued at the same moments as before, so the
// same samples (every sketch is in the golden file).
// What a change must preserve: Render allocates nothing for a score (the pending list is sized when the score is
// scheduled); the feed rule below (a chunk's notes are queued at the block where the chunk begins, up to the chunk's end
// or the score's end, whichever is first, plus the lookahead), which fixes the order voices start in and so the samples.
public sealed partial class SkySynth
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

    private SketchScore? _score;
    private long _scoreOrigin;
    private long _scoreTotalFrames;
    private long _scoreNextChunk;
    private int _scoreNextNote;

    /// <summary>
    /// A synth for playing scores (<see cref="PlayScore"/>) with nothing else: its generated music is silent from the first
    /// frame (both decks stopped, as <see cref="RenderSketch(SketchScore, int, int)"/>'s synth always was). Cues and the
    /// mixer controls work as on any synth. Rates from 8 kHz; the seed chooses the noise (drums, breath) and nothing else
    /// in a score.
    /// </summary>
    public static SkySynth ForScores(int seed = 72, int sampleRateHz = DefaultSampleRateHz)
    {
        var s = new SkySynth(seed, KeyPalette.Hearth, sampleRateHz);
        foreach (var d in s._decks)
        {
            d.Live = false;
            d.Fade = d.FadeTarget = 0;
        }

        return s;
    }

    /// <summary>
    /// Plays <paramref name="score"/> from its start, <paramref name="delay"/> after the render cursor (0: from the next
    /// rendered frame), replacing any score playing (whose notes already queued, at most ≈ 70 ms ahead, still sound). Every
    /// note starts on its own frame, transposed by nothing, on its instrument, with its <see cref="SketchNote.Shape"/>, on
    /// its part's <see cref="MusicLayer"/>, through the effects group: the master volume, <see cref="Mute"/>,
    /// <see cref="ReverbLevel"/>, <see cref="Brightness"/> and the layer levels apply; <see cref="MusicVolume"/>, the cue
    /// duck and <see cref="TempoScale"/> do not (a score's times are its own, in seconds). On a synth with generated music
    /// (not <see cref="ForScores"/>) the score plays over it, its notes counted as effects when voices run short.
    /// Call it between renders (an adapter's lock: <c>player.Do(s =&gt; s.PlayScore(score))</c>); it may allocate, Render does not.
    /// </summary>
    public void PlayScore(SketchScore score, TimeSpan delay = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        _score = score;
        _scoreOrigin = _frame + (long)Math.Round(delay.TotalSeconds * _rate);
        _scoreTotalFrames = (long)Math.Ceiling(score.Duration.TotalSeconds * _rate);
        _scoreNextChunk = 0;
        _scoreNextNote = 0;
        // Sized for the voices still queued from a score this one replaces too (review of 0.4.0: replacing a score with
        // 288 voices queued made Render grow the list).
        _pending.EnsureCapacity(_pending.Count + PendingHeadroom + MaxVoicesPerSketchNote * BusiestFeed(score));
    }

    /// <summary>Stops feeding the score playing (if any): notes already queued (≈ 70 ms at most) and voices sounding finish as written.</summary>
    public void StopScore() => _score = null;

    /// <summary>The score <see cref="PlayScore"/> started, until its <see cref="SketchScore.Duration"/> has been rendered or it is stopped (null otherwise).</summary>
    public SketchScore? Score => _score;

    /// <summary>How far into <see cref="Score"/> the render cursor is (negative while a delayed start waits; zero without a score).</summary>
    public TimeSpan ScorePosition => _score == null ? TimeSpan.Zero : Durations.FromSeconds((_frame - _scoreOrigin) / (double)_rate);

    /// <summary>
    /// Queues the score's notes due by the chunk that begins in this block (called at the start of every block while a
    /// score plays; nothing allocates). A chunk's notes are those that start before the chunk's end (or the score's end, if
    /// sooner) plus the lookahead; when the score's last frame has been rendered it is done.
    /// </summary>
    private void FeedScore()
    {
        var score = _score!;
        var rel = _frame - _scoreOrigin;
        if (rel >= _scoreTotalFrames)
        {
            _score = null;
            return;
        }

        var notes = score.Notes;
        // A chunk is fed at the block in which it begins (offline the blocks fall on chunk starts; live, a little before).
        while (_scoreNextChunk < _scoreTotalFrames && rel + Block > _scoreNextChunk)
        {
            var chunkEnd = Math.Min(_scoreNextChunk + SketchChunkFrames, _scoreTotalFrames);
            while (_scoreNextNote < notes.Count && notes[_scoreNextNote].Start.TotalSeconds * _rate < chunkEnd + SketchLookaheadFrames)
            {
                var note = notes[_scoreNextNote];
                PlaySketchNote(note, _scoreOrigin + (long)Math.Round(note.Start.TotalSeconds * _rate), GroupSfx, transposeSemitones: 0, layered: true);
                _scoreNextNote++;
            }

            _scoreNextChunk += SketchChunkFrames;
        }
    }

    /// <summary>
    /// The most of <paramref name="score"/>'s notes that can wait in the pending list at once: those starting within two
    /// chunks plus the lookahead of each other (a feed queues a chunk and the lookahead; the previous feed's may not have
    /// started yet), for sizing the list.
    /// </summary>
    private int BusiestFeed(SketchScore score)
    {
        var notes = score.Notes;
        var window = (2 * SketchChunkFrames + SketchLookaheadFrames) / (double)_rate;
        int most = 0, first = 0;
        for (var i = 0; i < notes.Count; i++)
        {
            while (notes[i].Start.TotalSeconds - notes[first].Start.TotalSeconds >= window) first++;
            most = Math.Max(most, i - first + 1);
        }

        return most;
    }

    /// <summary>
    /// Renders <paramref name="score"/> as interleaved stereo at <paramref name="sampleRateHz"/>: every note on its frame,
    /// on SkySynth's instruments, through the game's mix chain. Deterministic for a score and seed. Each sample |x| &lt; 1
    /// (the synth's output contract). Not for the audio thread (it allocates the whole buffer); to play a score live, or
    /// with the mixer controls, use <see cref="ForScores"/> and <see cref="PlayScore"/>.
    /// </summary>
    public static float[] RenderSketch(SketchScore score, int sampleRateHz = DefaultSampleRateHz, int seed = 72) => RenderSketch(score, AuroraFeatures.None, sampleRateHz, seed);

    /// <summary>
    /// <see cref="RenderSketch(SketchScore, int, int)"/> with the aurora features in <paramref name="auroraOff"/> switched
    /// off on every aurora note (PLANET-173, AD-95: the demonstration of what each feature contributes); every other
    /// instrument sounds as usual.
    /// </summary>
    public static float[] RenderSketch(SketchScore score, AuroraFeatures auroraOff, int sampleRateHz = DefaultSampleRateHz, int seed = 72)
    {
        ArgumentNullException.ThrowIfNull(score);
        var s = ForScores(seed, sampleRateHz);
        s._auroraOff = auroraOff;
        var total = (long)Math.Ceiling(score.Duration.TotalSeconds * sampleRateHz);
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
    /// the effects group (gain 1, the reverb as each voice's send sets); in the game, the deck playing an experience's piece
    /// (AD-79, SkySynth.Experience.cs), <paramref name="transposeSemitones"/> into the world's key. With
    /// <paramref name="layered"/> every voice of the note is scheduled on its part's <see cref="MusicLayer"/>
    /// (<see cref="LayerOf"/>), so the layer levels act on written pieces as on generated music (review SA-1); the kit's
    /// drums are always on the drums layer (their helpers tag them, as in every score).
    /// </summary>
    private void PlaySketchNote(in SketchNote n, long at, int g, int transposeSemitones, bool layered)
    {
        // The note's shape applies to every voice it starts, the kit's helpers' too (Enqueue reads it; null: as voiced).
        _noteShape = n.Shape;
        try
        {
            PlaySketchVoices(n, at, g, transposeSemitones, layered);
        }
        finally
        {
            _noteShape = null;
        }
    }

    /// <summary>
    /// The shape of the written note whose voices are being queued (null otherwise, and for every other note): set only
    /// around <see cref="PlaySketchVoices"/>, read by <see cref="Enqueue(long, NoteSpec)"/>.
    /// </summary>
    private NoteShape? _noteShape;

    /// <summary>Every voice of one written note (see <see cref="PlaySketchNote"/>).</summary>
    private void PlaySketchVoices(in SketchNote n, long at, int g, int transposeSemitones, bool layered)
    {
        var layer = layered ? LayerOf(n.Part) : null;
        var hz = MidiHz(n.MidiNote + transposeSemitones);
        // A held note ends 20 ms before its written end, so repeated notes re-articulate (rationale as the theme's legato gap).
        var hold = MathF.Max(0.04f, n.Length.ToSecondsF() - 0.02f);
        var v = n.Velocity;
        var pan = n.Pan;
        switch (n.Instrument)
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
                Q(NoteSpec.Noise(hz * 2f, hz * 1.5f, 0.05f, q: 2f) with { Attack = 0.01f, Decay = 0.08f, Gain = 0.075f * v * 0.25f, Pan = n.Pan, Send = 0.4f, Group = g });
                break;
            case SketchInstrument.SuperSaw:
            {
                var spec = LeadSpec(Lead.SuperSaw, hz, hold) with { Gain = 0.045f * v, Group = g };
                Q(spec with { Pan = n.Pan - 0.45f });
                Q(spec with { FreqHz = hz * 1.003f, DetuneCents = 9f, Pan = n.Pan + 0.45f });
                Q(NoteSpec.Bell(hz * 2f, ratio: 2f, index: 1f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.25f, Gain = 0.075f * v * 0.3f, Pan = n.Pan, Send = 0.3f, Group = g });
                break;
            }

            case SketchInstrument.Unstable:
            {
                var spec = LeadSpec(Lead.Unstable, hz, hold) with { Group = g };
                Q(spec with { Gain = 0.07f * v * 0.75f, Pan = n.Pan - 0.2f });
                Q(spec with { FreqHz = hz * UnstableTwinRatio, VibratoHz = 0.93f, Gain = 0.07f * v * 0.6f, Pan = n.Pan + 0.25f });
                break;
            }

            case SketchInstrument.Harp:
                Q(NoteSpec.Bell(hz, ratio: 2f, index: 0.8f, indexDecay: 0.05f) with { Attack = 0.002f, Decay = 1.4f, Gain = 0.045f * v, Pan = n.Pan, Send = 0.6f, ToneHz = 5000, Group = g });
                break;
            case SketchInstrument.Pad:
                Q(NoteSpec.Tone(Wave.Triangle, hz) with { Attack = 0.25f, Decay = 2f, Sustain = 0.75f, Hold = hold, Release = 0.8f, Gain = 0.03f * v, ToneHz = 1400, Pan = n.Pan, Send = 0.5f, Group = g });
                break;
            case SketchInstrument.StringPad:
                Q(LeadSpec(Lead.Violins, hz, hold) with { Attack = 0.35f, Release = 0.7f, Gain = 0.022f * v, Pan = n.Pan, Send = 0.65f, ToneHz = 1800, Group = g });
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
            case SketchInstrument.Snare: Snare(SnareKind.Snare, at, v, n.Pan, g); break;
            case SketchInstrument.Hat: ClosedHat(at, v, n.Pan, g); break;
            case SketchInstrument.OpenHat: OpenHat(at, v, g); break;
            case SketchInstrument.Crash: Crash(at, v, g, n.Part == SketchPart.Effect && layered ? null : MusicLayer.Drums); break; // an Effect-part crash is on no layer, as documented
            case SketchInstrument.Riser:
            {
                var len = n.Length.ToSecondsF();
                Q(NoteSpec.Noise(600, 7000, len, q: 1.4f) with { Attack = len, Decay = 0.3f, Gain = 0.04f * v, Pan = n.Pan, Send = 0.5f, Group = g });
                break;
            }

            case SketchInstrument.AuroraPad: Aurora(AuroraRole.Pad, 0.02f); break;
            case SketchInstrument.AuroraLead: Aurora(AuroraRole.Lead, 0.034f); break;
            case SketchInstrument.AuroraBass: Aurora(AuroraRole.Bass, 0.05f); break;
            case SketchInstrument.Timpani:
                Q(NoteSpec.Tone(Wave.Sine, hz * 1.01f) with { GlideToHz = hz, Glide = 0.08f, Attack = 0.002f, Decay = 1.1f, Gain = 0.12f * v, Pan = 0.05f, Send = 0.35f, Group = g });
                Q(NoteSpec.Tone(Wave.Triangle, hz * 1.5f) with { Attack = 0.002f, Decay = 0.35f, Gain = 0.03f * v, ToneHz = 900, Send = 0.35f, Group = g });
                Q(NoteSpec.Noise(500, 300, 0.05f, q: 0.8f, lowpass: true) with { Attack = 0.001f, Decay = 0.06f, Gain = 0.05f * v, Send = 0.3f, Group = g });
                break;
        }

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
    /// <paramref name="voice"/> with a written note's <paramref name="shape"/> applied (review SA-3): the attack and release
    /// replaced, the filter cutoffs (tone, sweep, noise band) and the FM depth scaled by the brightness, the reverb send
    /// replaced; a value left null leaves the voice's own.
    /// </summary>
    private static NoteSpec Shaped(NoteSpec voice, NoteShape shape)
    {
        if (shape.Attack is { } attack) voice = voice with { Attack = attack.ToSecondsF() };
        if (shape.Release is { } release) voice = voice with { Release = release.ToSecondsF() };
        if (shape.ReverbSend is { } send) voice = voice with { Send = send };
        if (shape.Brightness is { } b && b != 1f)
        {
            voice = voice with
            {
                ToneHz = voice.ToneHz * b, ToneToHz = voice.ToneToHz * b, CutoffHz = voice.CutoffHz * b,
                CutoffToHz = voice.CutoffToHz * b, FmIndex = voice.FmIndex * b,
            };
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
