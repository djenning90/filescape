using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The engine's sequence transport (synth 0.5, T1): one player for every kind of written music a host brings (a
// SketchScore through PlayScore, an imported MIDI file, a generator's output as a Sequence), with play, pause, resume,
// stop and seek, a live tempo multiplier (TempoScale) on top of the source's own tempo map, the source's level and
// pitch-bend controls, and live per-lane mute, solo, level, instrument and shape override (the shape: synth 0.6,
// SynthEngine.Envelopes.cs). docs/playback.md is the user's
// account of the policies; this header is the maintainer's.
//
// Why it exists: the brief (synth-standard-music-import.md, sections 1 and 4) asks for a tempo control that audibly
// affects music already playing at a documented musical boundary, for pause/seek that restore controller state and
// never hang a note, and for an export that is the performance the listener chose.
//
// How it works. Source time (seconds as the source wrote them, its tempo changes included) maps to frames piecewise:
// a short list of tempo segments, each (source start S, anchor frame A + fraction F, multiplier m), so a source time s
// in a segment plays at frame A + round(F + (s - S) * rate / m). A new TempoScale adds a segment at the first whole
// beat of the tempo map at or after the feed horizon (everything already queued, at most one chunk plus the lookahead,
// ≈ 70 ms), so no queued note moves and the anchors carry the exact fraction (no drift, however many changes). Notes and
// controls are queued on the score player's feed rule (1024-frame chunks, 2048 lookahead, each chunk at the block where
// it begins). Every voice the transport starts is tagged (playback id, lane, its gain before the lane's level, unbent
// pitch, start frame), so stop, pause, seek and replacement release exactly its voices (≈ 60 ms T60, no click), the
// source's controls and the lane controls steer exactly its lane's voices, and a tempo boundary rescales the remaining
// hold of exactly its sounding notes. Seek and resume rebuild each lane's level and bend from the controls before the
// position and re-attack ("chase") the sustained notes spanning it, for sustaining instruments only.
//
// The level model (2026-12-01, review findings TRANSPORT-2/-3/-4, PERFORMER-1/-2): a lane's level comes only from its
// Level controls (1 until the first); a note's SequenceNote.Gain is a fixed multiplier of its own. A sequence voice
// sounds at spec gain × note gain (BaseGain) × the lane's current control level × the player's factor (mute, solo,
// level), from its start (chased notes included) and whenever any of them changes: no division by a level at the
// note's start, so a note that starts at level 0 starts silent and swells, and a bend control never moves a level. A
// voice waiting at level 0 is not "silent" to the voice stealing (StealLevel).
//
// What a change must preserve:
// - At TempoScale 1 with no transport call, PlayScore's samples are the one-class score player's (the golden file renders
//   every sketch through RenderScore -> PlayScore): one segment (S 0, A the origin, F 0, m 1) makes every expression
//   below reduce to the old one exactly (0.0 + x, x - 0.0, x / 1.0 and x * 1.0 are exact), notes are voiced in the
//   sequence's order (Sequence.FromScore keeps the score's), a tagged note at level 1 (control level 1 × factor 1) and
//   bend 0 starts with its spec untouched, and StealLevel gives a score's voices the number Env × Level gives. Tagging
//   never calls the generator (NextSeed) or reorders the pending list.
// - The level model above: a sounding sequence voice is always at BaseGain × control level × factor (never divided by a
//   level from its start).
// - Render allocates nothing while a sequence plays: PlayStart sizes the pending list (busiest window at the fastest
//   tempo, chased notes) and the control queue; the segments are a fixed array.
// - Nothing already queued moves when the tempo changes (the boundary is pushed past any queued note or control).
public partial class SynthEngine
{
    /// <summary>The most a <see cref="SetLaneLevel"/> allows: twice the lane's written level.</summary>
    public const float MaxLaneLevel = 2f;

    /// <summary>T60 of a sequence's voices when it stops, pauses, seeks or is replaced, or a lane is muted, seconds: quick, but a ramp (no click).</summary>
    private const float SequenceReleaseT60Seconds = 0.06f;

    /// <summary>T60 of a lane level change (a source Level control, the player's level, mute or solo) on sounding notes, seconds: smooth, not sluggish.</summary>
    private const float LaneLevelT60Seconds = 0.01f;

    /// <summary>T60 of a pitch-bend change on sounding notes, seconds: a few milliseconds, as a bend wheel's steps sound continuous.</summary>
    private const float LaneBendT60Seconds = 0.005f;

    /// <summary>The widest pitch bend the transport applies, semitones either way (MIDI's bend range tops out at 24; leave room).</summary>
    private const float MaxBendSemitones = 48f;

    /// <summary>
    /// The highest frequency a bend may carry a voice's oscillator to, as a fraction of the sample rate (PERFORMER-3): the
    /// filters' ceiling (0.45 × the rate, just under Nyquist). Above the rate the polyBLEP saw's phase step exceeds one
    /// cycle per frame and its output grows without bound (a full-scale burst at any velocity); below it, a bent note
    /// that would pass the ceiling holds there. This cap leaves an unbent note's own pitch alone; the oscillators' own cap
    /// (<see cref="MaxOscillatorCyclesPerFrame"/>, R2FIX-1) holds any voice, bent or not, under the same limit.
    /// </summary>
    private const float MaxBentFrequencyFraction = 0.45f;

    /// <summary>
    /// The shortest remaining length worth re-attacking on a chase, source seconds: a sustained note with less left would
    /// be a blip, not a held note.
    /// </summary>
    private const double ChaseMinimumSeconds = 0.05;

    /// <summary>
    /// Tempo segments kept at once: the one playing, plus changes waiting for their beat (a change lands within one beat
    /// of the ≈ 70 ms horizon, so more than two waiting is rare); when full, the last waiting change takes the newest value.
    /// </summary>
    private const int MaxTempoSegments = 8;

    /// <summary>Control-queue slots beyond the sequence's busiest window (chased controls do not exist; this is slack).</summary>
    private const int ControlQueueHeadroom = 16;

    /// <summary>One piece of the source-time → frame map: from source second <see cref="Source"/> the music plays at <see cref="Mult"/> from frame <see cref="Frame"/> + <see cref="Frac"/>.</summary>
    private struct TempoSegment
    {
        public double Source;
        public long Frame;
        public double Frac;
        public double Mult;
    }

    private readonly TempoSegment[] _segs = new TempoSegment[MaxTempoSegments];
    private int _segCount;

    private Sequence? _seq;
    private SequenceState _seqState;
    private SketchScore? _seqScore;
    private int _playId;
    private int _playCounter;
    private long _feedOrigin;
    private long _feedTotal;
    private long _feedNextChunk;
    private int _nextNote;
    private int _nextControl;
    private double _resumeAt;

    private bool[] _laneMuted = [];
    private bool[] _laneSolo = [];
    private float[] _laneLevel = [];
    private SketchInstrument?[] _laneInstrument = [];
    private float[] _laneCtl = [];
    private float[] _laneBend = [];
    private bool _anySolo;

    private long[] _ctlFrame = [];
    private int[] _ctlIndex = [];
    private int _ctlHead;
    private int _ctlCount;

    // The tag Enqueue gives every voice of the sequence note being voiced (0: not a sequence note), and its gain.
    private int _tagPlayback;
    private int _tagLane;
    private float _tagGain = 1f;

    /// <summary>The sequence loaded by <see cref="PlaySequence"/> (or <see cref="PlayScore"/>), whatever its state; null before any.</summary>
    public Sequence? Sequence => _seq;

    /// <summary>Where the transport is (<see cref="Scores.SequenceState"/>).</summary>
    public SequenceState SequenceState => _seqState;

    /// <summary>
    /// The source time at the render cursor: while playing, where the music is (negative while a delayed start waits);
    /// paused or stopped, where <see cref="ResumeSequence"/> plays from; finished, the duration. Source time is the
    /// source's own (its tempo map), not the time it has taken to play at a multiplier.
    /// </summary>
    public TimeSpan SequencePosition => _seq == null ? TimeSpan.Zero : _seqState switch
    {
        SequenceState.Playing => Durations.FromSeconds(SourceAt(_frame)),
        SequenceState.Finished => _seq.Duration,
        _ => Durations.FromSeconds(_resumeAt),
    };

    /// <summary>The tempo at <see cref="SequencePosition"/>: the source's, the multiplier in force, a pending one (see <see cref="SequenceTempoInfo"/>).</summary>
    public SequenceTempoInfo SequenceTempo
    {
        get
        {
            if (_seq == null) return new SequenceTempoInfo(Scores.Sequence.DefaultBeatsPerMinute, _tempoScale, null, null);
            var position = Math.Clamp(SequencePosition.TotalSeconds, 0, _seq.Duration.TotalSeconds);
            var source = _seq.BeatsPerMinuteAt(position);
            if (_seqState != SequenceState.Playing) return new SequenceTempoInfo(source, _tempoScale, null, null);
            var applied = (float)_segs[SegmentOfFrame(_frame)].Mult;
            ref var last = ref _segs[_segCount - 1];
            var waiting = _segCount > 1 && (double)(_frame - last.Frame) < last.Frac;
            return new SequenceTempoInfo(source, applied, waiting ? (float)last.Mult : null, waiting ? Durations.FromSeconds(last.Source) : null);
        }
    }

    /// <summary>
    /// Plays <paramref name="sequence"/> from source time <paramref name="from"/> (0 … its duration), <paramref name="delay"/>
    /// after the render cursor, at <see cref="TempoScale"/>, replacing whatever the transport was playing (its voices are
    /// released in ≈ 60 ms and its queued notes dropped). Every lane starts unmuted, unsoloed, at level 1, without
    /// override, or as <paramref name="lanes"/> says (by lane index; fewer than the lanes: the rest as written), set before
    /// anything is queued so the notes chased at <paramref name="from"/> follow them too; the source's controls before
    /// <paramref name="from"/> set each lane's level and bend, and sustained notes spanning it are re-attacked (see
    /// <see cref="IsSustainingInstrument"/>). Notes play through the effects bus on their part's <see cref="MusicLayer"/>, as
    /// a score's. Call it between renders; it may allocate, Render does not.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="lanes"/> has more entries than the sequence has lanes, a null entry, an instrument override on a percussion lane, or a shape outside its ranges (nothing changes).</exception>
    public void PlaySequence(Sequence sequence, TimeSpan from = default, TimeSpan delay = default, IReadOnlyList<SequenceLaneSettings>? lanes = null)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentOutOfRangeException.ThrowIfLessThan(from, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from, sequence.Duration);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        if (lanes != null) CheckLaneSettings(sequence, lanes, nameof(lanes));
        ReleaseSequence();
        _seq = sequence;
        _seqScore = null;
        ClockReset(); // the audible clock's history (SynthEngine.Clock.cs) starts again with this sequence
        var laneCount = sequence.Lanes.Count;
        _laneMuted = new bool[laneCount];
        _laneSolo = new bool[laneCount];
        _laneLevel = new float[laneCount];
        Array.Fill(_laneLevel, 1f);
        _laneInstrument = new SketchInstrument?[laneCount];
        _laneShape = new NoteShape?[laneCount];
        _laneCtl = new float[laneCount];
        _laneBend = new float[laneCount];
        _anySolo = false;
        if (lanes != null)
        {
            // The listener's lane settings, before PlayStart chases (TRANSPORT-6): what the Set… calls would leave.
            for (var i = 0; i < lanes.Count; i++)
            {
                var l = lanes[i];
                _laneMuted[i] = l.Muted;
                _laneSolo[i] = l.Solo;
                _laneLevel[i] = ClampLaneLevel(l.Level);
                _laneInstrument[i] = l.Instrument;
                _laneShape[i] = l.Shape is { IsEmpty: true } ? null : l.Shape;
            }

            _anySolo = Array.IndexOf(_laneSolo, true) >= 0;
        }

        var window = BusiestWindow(sequence);
        if (_ctlFrame.Length < window.Controls + ControlQueueHeadroom)
        {
            _ctlFrame = new long[window.Controls + ControlQueueHeadroom];
            _ctlIndex = new int[_ctlFrame.Length];
        }

        PlayStart(from.TotalSeconds, _frame + (long)Math.Round(delay.TotalSeconds * _rate), window.Notes);
    }

    /// <summary>Refuses lane settings a sequence cannot take: more than its lanes, a null entry, an instrument override on a percussion lane, a shape outside its ranges.</summary>
    private static void CheckLaneSettings(Sequence sequence, IReadOnlyList<SequenceLaneSettings> lanes, string paramName)
    {
        if (lanes.Count > sequence.Lanes.Count) throw new ArgumentException($"{lanes.Count} lane settings for {sequence.Lanes.Count} lanes", paramName);
        for (var i = 0; i < lanes.Count; i++)
        {
            var l = lanes[i] ?? throw new ArgumentException($"lane setting {i} is null", paramName);
            if (l.Instrument != null && sequence.Lanes[i].Percussion) throw new ArgumentException($"lane {i} ({sequence.Lanes[i].Name}) is percussion: its notes name their own kit sounds", paramName);
            if (l.Shape?.Problem() is { } problem) throw new ArgumentException($"lane {i} ({sequence.Lanes[i].Name}): the shape {problem}", paramName);
        }
    }

    /// <summary>Pauses the sequence playing at the render cursor (its voices released in ≈ 60 ms); nothing if it is not playing.</summary>
    public void PauseSequence()
    {
        if (_seqState != SequenceState.Playing) return;
        _resumeAt = _frame < _feedOrigin ? _segs[0].Source : Math.Clamp(SourceAt(_frame), 0, _seq!.Duration.TotalSeconds);
        ReleaseSequence();
        _seqState = SequenceState.Paused;
        ClockHeld(SequenceState.Paused, _resumeAt);
    }

    /// <summary>
    /// Plays the loaded sequence from the render cursor: paused or stopped, from <see cref="SequencePosition"/> (lane
    /// state rebuilt, sustained notes chased); finished, from the start; playing, nothing. Lane settings are kept.
    /// </summary>
    public void ResumeSequence()
    {
        if (_seq == null) throw new InvalidOperationException("no sequence is loaded (PlaySequence first)");
        if (_seqState == SequenceState.Playing) return;
        PlayStart(_seqState == SequenceState.Finished ? 0 : _resumeAt, _frame, BusiestWindow(_seq).Notes);
    }

    /// <summary>Stops the sequence (its voices released in ≈ 60 ms, queued notes dropped) and returns the position to the start; the sequence stays loaded.</summary>
    public void StopSequence()
    {
        ReleaseSequence();
        if (_seq != null) _seqState = SequenceState.Stopped;
        _resumeAt = 0;
        _seqScore = null;
        if (_seq != null) ClockHeld(SequenceState.Stopped, 0);
    }

    /// <summary>
    /// Moves to source time <paramref name="position"/> (clamped to 0 … the duration). Playing, it plays on from there at
    /// the render cursor (sounding notes released, lane state rebuilt, sustained notes chased); otherwise the transport is
    /// <see cref="SequenceState.Paused"/> there and <see cref="ResumeSequence"/> plays from it.
    /// </summary>
    public void SeekSequence(TimeSpan position)
    {
        if (_seq == null) throw new InvalidOperationException("no sequence is loaded (PlaySequence first)");
        var at = Math.Clamp(position.TotalSeconds, 0, _seq.Duration.TotalSeconds);
        if (_seqState == SequenceState.Playing)
        {
            ReleaseSequence();
            PlayStart(at, _frame, BusiestWindow(_seq).Notes);
            return;
        }

        _resumeAt = at;
        _seqState = SequenceState.Paused;
        ClockHeld(SequenceState.Paused, at);
    }

    /// <summary>Mutes or unmutes a lane: its sounding notes fade (≈ 60 ms) or, unmuted while playing, its sustained notes are chased in.</summary>
    public void SetLaneMuted(int lane, bool muted) => ChangeLanes(lane, () => _laneMuted[lane] = muted);

    /// <summary>Solos or unsolos a lane: while any lane is soloed only soloed lanes are heard (the others fade, and come back as on unmute).</summary>
    public void SetLaneSolo(int lane, bool solo) => ChangeLanes(lane, () =>
    {
        _laneSolo[lane] = solo;
        _anySolo = Array.IndexOf(_laneSolo, true) >= 0;
    });

    /// <summary>A lane's level, linear 0 … <see cref="MaxLaneLevel"/> (non-finite: 1); sounding notes follow it smoothly (≈ 10 ms).</summary>
    public void SetLaneLevel(int lane, float level) =>
        ChangeLanes(lane, () => _laneLevel[lane] = ClampLaneLevel(level));

    /// <summary>A player's lane level as the transport keeps it: 0 … <see cref="MaxLaneLevel"/>, non-finite → 1.</summary>
    private static float ClampLaneLevel(float level) => float.IsFinite(level) ? Math.Clamp(level, 0f, MaxLaneLevel) : 1f;

    /// <summary>
    /// Plays a lane's notes on <paramref name="instrument"/> instead of the source's (null: the source's), from its next
    /// note not yet queued (notes queued ≈ 70 ms ahead keep theirs). A percussion lane's notes each name their kit sound, so
    /// it refuses an override there.
    /// </summary>
    public void SetLaneInstrument(int lane, SketchInstrument? instrument)
    {
        RequireLane(lane);
        if (instrument != null && _seq!.Lanes[lane].Percussion) throw new ArgumentException($"lane {lane} ({_seq.Lanes[lane].Name}) is percussion: its notes name their own kit sounds", nameof(instrument));
        _laneInstrument[lane] = instrument;
    }

    /// <summary>A lane's live state (see <see cref="SequenceLaneState"/>).</summary>
    public SequenceLaneState LaneState(int lane)
    {
        RequireLane(lane);
        return new SequenceLaneState(_laneMuted[lane], _laneSolo[lane], _laneLevel[lane], _laneInstrument[lane], LaneFactor(lane) > 0f, _laneCtl[lane], _laneBend[lane]) { Shape = _laneShape[lane] };
    }

    /// <summary>
    /// Whether a note on <paramref name="instrument"/> is held (a pad, strings, a wind, a brass, the organ, an organ-like
    /// lead), so a seek or resume into its middle re-attacks it; struck and plucked sounds (the kit, bells, harp, marimba,
    /// pluck, piano, guitar, the basses, timpani) and risers are not, because re-striking them mid-note would sound like a
    /// new note. docs/playback.md lists both sets by name (PlaybackDocumentationTests holds the list to this one).
    /// </summary>
    public static bool IsSustainingInstrument(SketchInstrument instrument) => instrument is SketchInstrument.Flute or SketchInstrument.Clarinet
        or SketchInstrument.Horn or SketchInstrument.Violins or SketchInstrument.Cello or SketchInstrument.SuperSaw or SketchInstrument.Pad
        or SketchInstrument.StringPad or SketchInstrument.AuroraPad or SketchInstrument.AuroraLead
        or SketchInstrument.Organ or SketchInstrument.Brass or SketchInstrument.Oboe // the general instruments that hold (Piano and Guitar are struck)
        or SketchInstrument.Violin or SketchInstrument.Viola or SketchInstrument.SoloCello or SketchInstrument.Contrabass
        or SketchInstrument.StringEnsemble or SketchInstrument.TremoloStrings or SketchInstrument.SubBass or SketchInstrument.ReeseBass
        or SketchInstrument.TranceLead or SketchInstrument.SawPad; // the 0.6 instruments that hold (pizzicato, the pluck, the acid bass and the drums are struck)

    /// <summary>
    /// Renders <paramref name="sequence"/> offline with <paramref name="options"/> (the export): a new engine with the
    /// options' seed, rate, voices, mixer levels, aurora features and instrument shapes (<see cref="SetInstrumentShape"/>),
    /// <see cref="TempoScale"/> set, then
    /// <see cref="PlaySequence"/>(sequence, <see cref="SequenceRenderOptions.From"/>, lanes: the options' lane settings),
    /// so the notes held across <see cref="SequenceRenderOptions.From"/> are chased with the listener's lanes (overrides,
    /// mutes), rendered in whole 1024-frame chunks. A live engine given the same calls in the same order and rendered in
    /// whole 64-frame blocks gives the same samples (as does one that loads the sequence, sets the lanes while stopped,
    /// seeks to From and resumes). Not for the audio thread (it allocates the whole buffer).
    /// </summary>
    /// <exception cref="ArgumentException">The render is longer than <see cref="MaxOfflineRenderFrames"/> (≈ 6.76 h at 44.1 kHz; nothing is allocated).</exception>
    public static float[] RenderSequence(Sequence sequence, SequenceRenderOptions? options = null) => RenderSequence(sequence, options, out _);

    /// <summary>
    /// <see cref="RenderSequence(Sequence, SequenceRenderOptions?)"/>, also reporting what the voice pool lost during the
    /// render (<paramref name="diagnostics"/>: <see cref="VoicesStolen"/> and <see cref="NotesDropped"/> of the render's
    /// engine), so an export can say whether its pool was big enough. The samples are the same.
    /// </summary>
    public static float[] RenderSequence(Sequence sequence, SequenceRenderOptions? options, out SequenceRenderDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var o = options ?? new SequenceRenderOptions();
        if (o.Lanes != null) CheckLaneSettings(sequence, o.Lanes, nameof(options));
        var s = new SynthEngine(o.Seed, o.SampleRateHz, o.MaxVoices) { TempoScale = o.TempoScale, ReverbLevel = o.ReverbLevel, Brightness = o.Brightness, AuroraFeaturesOff = o.AuroraFeaturesOff, Voicing = o.Voicing };
        s.SetMasterVolume(o.MasterVolume);
        if (o.InstrumentShapes != null)
        {
            foreach (var (instrument, shape) in o.InstrumentShapes) s.SetInstrumentShape(instrument, shape);
        }

        if (o.LayerLevels != null)
        {
            foreach (var (layer, level) in o.LayerLevels) s.SetLayerLevel(layer, level);
        }

        s.PlaySequence(sequence, o.From, lanes: o.Lanes); // the lanes before the chase (TRANSPORT-6)
        var total = o.Length is { } length ? (long)Math.Round(length.TotalSeconds * s._rate) : s._feedTotal;
        ArgumentOutOfRangeException.ThrowIfNegative(total, nameof(options));
        CheckOfflineLength(total, o.SampleRateHz, nameof(options)); // one float array: SynthEngine.MaxOfflineRenderFrames
        var output = new float[total * 2];
        for (long done = 0; done < total;)
        {
            var n = (int)Math.Min(SketchChunkFrames, total - done);
            s.Render(output.AsSpan((int)(done * 2), n * 2));
            done += n;
        }

        diagnostics = new SequenceRenderDiagnostics(s.VoiceCount, s.VoicesStolen, s.NotesDropped);
        return output;
    }

    // ---------------------------------------------------------------- the transport's own steps

    /// <summary>
    /// Starts playback of the loaded sequence at source second <paramref name="from"/>, its first frame at
    /// <paramref name="origin"/>: a new playback id, one tempo segment at <see cref="TempoScale"/>, the feed rewound to the
    /// first note and control at or after <paramref name="from"/>, each lane's level and bend from the controls before it,
    /// the sustained notes spanning it chased, and the pending list sized (no allocation in Render after this).
    /// </summary>
    private void PlayStart(double from, long origin, int busiestNotes)
    {
        var seq = _seq!;
        _playId = ++_playCounter;
        if (_playId == 0) _playId = _playCounter = 1; // 0 means "not a sequence note"
        _segs[0] = new TempoSegment { Source = from, Frame = origin, Frac = 0, Mult = _tempoScale };
        _segCount = 1;
        ClockPlaying(_frame, _segs[0]); // the audible clock: from the render cursor (a delayed start counts up to 0)
        _feedOrigin = origin;
        _feedNextChunk = 0;
        _nextNote = FirstNoteAtOrAfter(seq, from);
        var controls = seq.Controls;
        _nextControl = 0;
        Array.Fill(_laneCtl, 1f);
        Array.Fill(_laneBend, 0f);
        while (_nextControl < controls.Count && controls[_nextControl].TimeSeconds < from) SetControlState(controls[_nextControl++]);
        _ctlHead = 0;
        _ctlCount = 0;
        _feedTotal = (long)Math.Ceiling(FramePosition(seq.Duration.TotalSeconds));
        _seqState = SequenceState.Playing;
        var chased = from > 0 ? Chase(from, origin, -1, dryRun: true) : 0;
        _pending.EnsureCapacity(_pending.Count + PendingHeadroom + MaxVoicesPerSketchNote * (busiestNotes + chased));
        if (chased > 0) Chase(from, origin, -1, dryRun: false);
    }

    /// <summary>
    /// Queues the sequence's notes and controls due by the chunk that begins in this block (the score player's feed rule:
    /// <see cref="SketchChunkFrames"/> chunks, <see cref="SketchLookaheadFrames"/> lookahead), and marks it finished once its
    /// last frame has been rendered. Called at the start of every block while playing; allocates nothing.
    /// </summary>
    private void FeedSequence()
    {
        var seq = _seq!;
        var rel = _frame - _feedOrigin;
        if (rel >= _feedTotal)
        {
            _seqState = SequenceState.Finished;
            _seqScore = null;
            ClockHeld(SequenceState.Finished, seq.Duration.TotalSeconds, _feedOrigin + _feedTotal); // from its last frame, not this block's
            return;
        }

        var notes = seq.Notes;
        var controls = seq.Controls;
        // A chunk is fed at the block in which it begins (offline the blocks fall on chunk starts; live, a little before).
        while (_feedNextChunk < _feedTotal && rel + Block > _feedNextChunk)
        {
            var chunkEnd = Math.Min(_feedNextChunk + SketchChunkFrames, _feedTotal);
            var horizon = chunkEnd + SketchLookaheadFrames;
            while (_nextNote < notes.Count && FramePosition(notes[_nextNote].StartSeconds) < horizon)
            {
                var note = notes[_nextNote];
                VoiceSequenceNote(note, NoteFrame(note.StartSeconds), note.LengthSeconds);
                _nextNote++;
            }

            while (_nextControl < controls.Count && FramePosition(controls[_nextControl].TimeSeconds) < horizon && _ctlCount < _ctlFrame.Length)
            {
                var slot = (_ctlHead + _ctlCount) % _ctlFrame.Length;
                _ctlFrame[slot] = NoteFrame(controls[_nextControl].TimeSeconds);
                _ctlIndex[slot] = _nextControl;
                _ctlCount++;
                _nextControl++;
            }

            _feedNextChunk += SketchChunkFrames;
        }
    }

    /// <summary>Queues every voice of one sequence note at frame <paramref name="at"/>, held <paramref name="lengthSeconds"/> of source time (scaled by the tempo there), tagged for its lane.</summary>
    private void VoiceSequenceNote(in SequenceNote n, long at, double lengthSeconds)
    {
        var lane = _seq!.Lanes[n.Lane];
        var instrument = lane.Percussion ? n.Instrument : _laneInstrument[n.Lane] ?? n.Instrument;
        var mult = _segs[SegmentOfSource(n.StartSeconds)].Mult;
        _noteShape = n.Shape;
        _laneShapeNow = _laneShape[n.Lane]; // the listener's override for the lane (SynthEngine.Envelopes.cs), over the note's shape
        _tagPlayback = _playId;
        _tagLane = n.Lane;
        _tagGain = n.Gain;
        try
        {
            PlaySketchVoices(instrument, n.Part ?? lane.Part, n.MidiNote, n.Velocity, n.Pan, (float)(lengthSeconds / mult), at, _effectsBus, transposeSemitones: 0, layered: true);
        }
        finally
        {
            _noteShape = null;
            ClearShapes();
            _tagPlayback = 0;
            _tagGain = 1f;
        }
    }

    /// <summary>A voice of the sequence note being voiced (<see cref="VoiceSequenceNote"/>), tagged and at the note's own gain; called by Enqueue.</summary>
    private NoteSpec TagSequenceVoice(NoteSpec note) =>
        note with { Playback = _tagPlayback, Lane = _tagLane, Gain = _tagGain == 1f ? note.Gain : note.Gain * _tagGain };

    /// <summary>
    /// Starts a tagged voice that is due (from StartDueNotes): at its lane's current control level × the player's factor
    /// (mute, solo, level) and at the lane's bend, or not at all if the player has silenced the lane or the playback was
    /// replaced; at level 1 and no bend the spec is untouched. A note whose lane's control level is 0 starts silent and
    /// swells when the level rises. Records what later steering needs on the voice.
    /// </summary>
    private void StartSequenceVoice(long frame, NoteSpec note)
    {
        if (note.Playback != _playId) return;
        var lane = note.Lane;
        var factor = LaneFactor(lane);
        if (factor == 0f) return;
        var baseGain = note.Gain; // the spec's gain × the note's own gain
        var level = _laneCtl[lane] * factor;
        if (level != 1f) note = note with { Gain = baseGain * level };
        var bend = _laneBend[lane];
        var ratio = 1f;
        var unbentHz = note.FreqHz;
        if (bend != 0f)
        {
            ratio = BendRatio(bend);
            note = note with { FreqHz = BentHz(note.FreqHz, ratio), GlideToHz = BentHz(note.GlideToHz, ratio) };
        }

        var v = StartVoice(note, (int)(frame - _frame));
        if (v == null) return;
        v.BaseGain = baseGain;
        v.SeqStartFrame = frame;
        // The pitch before bend (an analog voice's drift included); a bend held at the ceiling divides out by what was used.
        var capped = note.FreqHz != unbentHz * ratio;
        v.BaseHz = note.FreqHz > 0 && v.GlideRemaining == 0 ? (capped ? unbentHz * (v.FreqHz / note.FreqHz) : v.FreqHz / ratio) : 0f;
    }

    /// <summary>Applies the queued source controls due before <paramref name="blockEnd"/> (before the block's notes start, so they hear them).</summary>
    private void ApplyDueControls(long blockEnd)
    {
        var controls = _seq!.Controls;
        while (_ctlCount > 0 && _ctlFrame[_ctlHead] < blockEnd)
        {
            var c = controls[_ctlIndex[_ctlHead]];
            _ctlHead = (_ctlHead + 1) % _ctlFrame.Length;
            _ctlCount--;
            SetControlState(c);
            SteerLane(c.Lane);
        }
    }

    /// <summary>
    /// Crosses the tempo boundaries that fall in this block (after its notes started): each sounding note of the sequence
    /// that started before the boundary keeps its hold up to it and has the rest scaled by old multiplier / new, so it
    /// ends where the music now says; the boundary's segment becomes the one playing.
    /// </summary>
    private void CrossTempoBoundaries(long blockEnd)
    {
        while (_segCount > 1)
        {
            var boundary = _segs[1].Frame + (long)Math.Round(_segs[1].Frac);
            if (boundary >= blockEnd) return;
            var ratio = _segs[0].Mult / _segs[1].Mult;
            foreach (var v in _voices)
            {
                if (!v.Active || v.Released || v.Playback == 0 || v.Playback != _playId || v.HoldRemaining <= 0 || v.SeqStartFrame >= boundary) continue;
                var elapsed = boundary - Math.Max(_frame, v.SeqStartFrame); // hold counted down in this block before the boundary
                var remaining = v.HoldRemaining - elapsed;
                if (remaining <= 0) continue;
                v.HoldRemaining = (int)(elapsed + Math.Max(1, (long)Math.Round(remaining * ratio)));
            }

            // The audible clock: the new segment plays from the first frame SegmentOfFrame gives it (its fraction rounds up).
            ClockPlaying(_segs[1].Frame + (_segs[1].Frac > 0 ? 1 : 0), _segs[1]);
            Array.Copy(_segs, 1, _segs, 0, _segCount - 1);
            _segCount--;
        }
    }

    /// <summary>
    /// A new <see cref="TempoScale"/> while the sequence plays: from the first whole beat of its tempo map at or after the
    /// feed horizon (and after every note and control already queued), a segment at the new multiplier; a change before
    /// that beat is reached replaces the waiting one (and removes it when it returns to the multiplier playing).
    /// </summary>
    private void SequenceTempoChanged()
    {
        if (_seqState != SequenceState.Playing)
        {
            ClockHeldMultiplier(); // the audible clock reports the multiplier now in force while held
            return;
        }

        var seq = _seq!;
        var mult = (double)_tempoScale;
        var horizonRel = _feedNextChunk == 0 ? 0 : Math.Min(_feedNextChunk, _feedTotal) + SketchLookaheadFrames;
        var horizon = Math.Max(_frame, _feedOrigin + horizonRel);
        var beat = seq.NextBeatSeconds(Math.Max(SourceAt(horizon), _segs[0].Source));
        while ((_nextNote > 0 && seq.Notes[_nextNote - 1].StartSeconds >= beat) || (_nextControl > 0 && seq.Controls[_nextControl - 1].TimeSeconds >= beat))
        {
            beat = seq.SecondsAtBeat(Math.Round(seq.BeatAt(beat)) + 1); // nothing already queued moves
        }

        ref var last = ref _segs[_segCount - 1];
        if (beat <= last.Source || _segCount == MaxTempoSegments)
        {
            var playingSegment = _segCount == 1;
            last.Mult = mult;
            if (playingSegment) ClockPlaying(_frame, _segs[0]); // changed in place before anything played: the clock follows
            if (_segCount > 1 && _segs[_segCount - 2].Mult == mult) _segCount--;
            if (_segCount == 1 && _feedNextChunk == 0) RechaseAtNewTempo(); // TRANSPORT-5: nothing fed yet, so the change applies from the start
        }
        else if (mult != last.Mult)
        {
            var offset = last.Frac + (beat - last.Source) * _rate / last.Mult;
            var whole = Math.Floor(offset);
            _segs[_segCount++] = new TempoSegment { Source = beat, Frame = last.Frame + (long)whole, Frac = offset - whole, Mult = mult };
        }

        _feedTotal = (long)Math.Ceiling(FramePosition(seq.Duration.TotalSeconds));
    }

    /// <summary>
    /// The playing segment's multiplier was changed in place before anything was fed (a play, resume or seek from a whole
    /// beat, then a new <see cref="TempoScale"/> before the next render): the only notes of this playback already queued are
    /// the ones the play chased (and any an unmute chased since), with holds at the old multiplier. They are dropped and
    /// chased again at the new one, so they end where the new tempo puts their end, exactly as if the multiplier had been
    /// set before the play (review finding TRANSPORT-5). Not called while playing on (something has been fed then).
    /// </summary>
    private void RechaseAtNewTempo()
    {
        var queued = 0;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].Note.Playback != _playId) continue;
            _pending[i] = _pending[^1];
            _pending.RemoveAt(_pending.Count - 1);
            queued++;
        }

        if (queued > 0 && _segs[0].Source > 0) Chase(_segs[0].Source, _feedOrigin, -1, dryRun: false);
    }

    /// <summary>Releases the current playback's sounding voices (≈ 60 ms) and drops its queued notes and controls.</summary>
    private void ReleaseSequence()
    {
        if (_playId == 0) return;
        foreach (var v in _voices)
        {
            if (v.Active && !v.Released && v.Playback == _playId) v.Kill(SequenceReleaseT60Seconds);
        }

        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].Note.Playback != _playId) continue;
            _pending[i] = _pending[^1];
            _pending.RemoveAt(_pending.Count - 1);
        }

        _ctlCount = 0;
        _playId = 0;
        if (_seqState == SequenceState.Playing) _seqState = SequenceState.Stopped;
    }

    /// <summary>
    /// Re-attacks (or with <paramref name="dryRun"/> counts) the sustained notes sounding at source second
    /// <paramref name="position"/>, at frame <paramref name="at"/>, with their remaining length: notes already passed to the
    /// feed (before <see cref="_nextNote"/>) that started before it, end at least <see cref="ChaseMinimumSeconds"/> after
    /// it, are on an audible, non-percussion lane (all lanes, or <paramref name="onlyLane"/>) and on a sustaining instrument.
    /// </summary>
    private int Chase(double position, long at, int onlyLane, bool dryRun)
    {
        var seq = _seq!;
        var notes = seq.Notes;
        var count = 0;
        for (var i = 0; i < _nextNote; i++)
        {
            var n = notes[i];
            if (n.StartSeconds >= position || (onlyLane >= 0 && n.Lane != onlyLane)) continue;
            var remaining = n.StartSeconds + n.LengthSeconds - position;
            if (remaining < ChaseMinimumSeconds) continue;
            var lane = seq.Lanes[n.Lane];
            if (lane.Percussion || LaneFactor(n.Lane) == 0f) continue;
            if (!IsSustainingInstrument(_laneInstrument[n.Lane] ?? n.Instrument)) continue;
            count++;
            if (!dryRun) VoiceSequenceNote(n, at, remaining);
        }

        return count;
    }

    /// <summary>Runs a change to the lane controls and applies its effect on every lane whose factor changed (steer or fade; chase a lane that became audible while playing).</summary>
    private void ChangeLanes(int lane, Action change)
    {
        RequireLane(lane);
        var before = new float[_laneLevel.Length];
        for (var i = 0; i < before.Length; i++) before[i] = LaneFactor(i);
        change();
        for (var i = 0; i < before.Length; i++)
        {
            var now = LaneFactor(i);
            if (now == before[i]) continue;
            SteerLane(i);
            if (before[i] == 0f && _seqState == SequenceState.Playing && _frame >= _feedOrigin)
            {
                var position = SourceAt(_frame);
                var chased = Chase(position, _frame, i, dryRun: true);
                if (chased == 0) continue;
                _pending.EnsureCapacity(_pending.Count + MaxVoicesPerSketchNote * chased);
                Chase(position, _frame, i, dryRun: false);
            }
        }
    }

    /// <summary>
    /// Moves the lane's sounding voices of this playback to its current factor, source level and bend (a silent lane's fade
    /// out). Nothing while no playback is active (paused, stopped, finished, or before any): playback id 0 is also the tag
    /// of every voice that is not a sequence note (a generator's music, effects), which must never be steered (TRANSPORT-1).
    /// </summary>
    private void SteerLane(int lane)
    {
        if (_playId == 0) return;
        var factor = LaneFactor(lane);
        var level = _laneCtl[lane] * factor; // as StartSequenceVoice computes it
        var ratio = BendRatio(_laneBend[lane]);
        foreach (var v in _voices)
        {
            if (!v.Active || v.Released || v.Playback != _playId || v.Lane != lane) continue;
            if (factor == 0f)
            {
                v.Kill(SequenceReleaseT60Seconds);
                continue;
            }

            v.LevelTarget = v.BaseGain * level;
            v.LevelK = _laneLevelK;
            if (v.BaseHz > 0f) v.SetFreqTarget(BentHz(v.BaseHz, ratio), _laneBendK);
        }
    }

    /// <summary>
    /// Records a source control in its lane's state (level clamped to 0 … <see cref="Scores.Sequence.MaxNoteGain"/>, bend to
    /// ±<see cref="MaxBendSemitones"/>), counting a value the clamp changed (<see cref="ControlsClamped"/>).
    /// </summary>
    private void SetControlState(in SequenceControl c)
    {
        var clamped = c.Kind == SequenceControlKind.Level ? Math.Clamp(c.Value, 0f, Scores.Sequence.MaxNoteGain) : Math.Clamp(c.Value, -MaxBendSemitones, MaxBendSemitones);
        if (clamped != c.Value) _controlsClamped++;
        if (c.Kind == SequenceControlKind.Level) _laneCtl[c.Lane] = clamped;
        else _laneBend[c.Lane] = clamped;
    }

    private long _controlsClamped;

    /// <summary>
    /// Source controls applied with a value outside what the transport plays (a Level above
    /// <see cref="Scores.Sequence.MaxNoteGain"/> or below 0, a bend beyond ±48 semitones), held at the limit, since the
    /// engine was made: a limit made observable (docs/timing-and-limits.md). A control applied again by a seek or resume
    /// counts again.
    /// </summary>
    public long ControlsClamped => _controlsClamped;

    /// <summary>
    /// The loudness voice stealing compares (StartVoice takes the quietest): a sounding voice of the playing sequence
    /// counts at its envelope × its own gain × the player's factor, as if its lane's control level were 1, so a note held
    /// at control level 0 (waiting for a swell) or faded by the source is a held note, not a finished tail; any other voice
    /// (a released one, a generator's, an effect) at its envelope × its level now. For a score's voices (gain 1, no
    /// controls, factor 1) the two are the same number, so the steals a score makes are unchanged.
    /// </summary>
    private float StealLevel(Voice v) =>
        v.Playback != 0 && v.Playback == _playId && !v.Released ? v.Env * v.BaseGain * LaneFactor(v.Lane) : v.Env * v.Level;

    /// <summary>The player's factor on a lane: 0 when muted or left out by a solo, else its level.</summary>
    private float LaneFactor(int lane) => _laneMuted[lane] || (_anySolo && !_laneSolo[lane]) ? 0f : _laneLevel[lane];

    private static float BendRatio(float semitones) => semitones == 0f ? 1f : MathF.Pow(2f, semitones / 12f);

    /// <summary>
    /// <paramref name="hz"/> bent by <paramref name="ratio"/>, held at <see cref="MaxBentFrequencyFraction"/> of the rate when
    /// a bend up would pass it (never below the unbent pitch); 0 stays 0 (no glide).
    /// </summary>
    private float BentHz(float hz, float ratio)
    {
        var bent = hz * ratio;
        var ceiling = MaxBentFrequencyFraction * _rate;
        return ratio > 1f && bent > ceiling ? MathF.Max(ceiling, hz) : bent;
    }

    private void RequireLane(int lane)
    {
        if (_seq == null) throw new InvalidOperationException("no sequence is loaded (PlaySequence first)");
        ArgumentOutOfRangeException.ThrowIfNegative(lane);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lane, _seq.Lanes.Count);
    }

    // ---------------------------------------------------------------- the time map

    /// <summary>The segment a source time plays in (the last that starts at or before it; the first for earlier times).</summary>
    private int SegmentOfSource(double seconds)
    {
        var i = _segCount - 1;
        while (i > 0 && _segs[i].Source > seconds) i--;
        return i;
    }

    /// <summary>The segment playing at a frame (the last that starts at or before it).</summary>
    private int SegmentOfFrame(long frame)
    {
        var i = _segCount - 1;
        while (i > 0 && (double)(frame - _segs[i].Frame) < _segs[i].Frac) i--;
        return i;
    }

    /// <summary>Where source second <paramref name="seconds"/> falls, frames after the feed origin, unrounded (the feed compares it with its horizon).</summary>
    private double FramePosition(double seconds)
    {
        ref var g = ref _segs[SegmentOfSource(seconds)];
        return (double)(g.Frame - _feedOrigin) + (g.Frac + (seconds - g.Source) * _rate / g.Mult);
    }

    /// <summary>The frame a note or control at source second <paramref name="seconds"/> starts on.</summary>
    private long NoteFrame(double seconds)
    {
        ref var g = ref _segs[SegmentOfSource(seconds)];
        return g.Frame + (long)Math.Round(g.Frac + (seconds - g.Source) * _rate / g.Mult);
    }

    /// <summary>The source time playing at <paramref name="frame"/>, seconds.</summary>
    private double SourceAt(long frame)
    {
        ref var g = ref _segs[SegmentOfFrame(frame)];
        return g.Source + ((double)(frame - g.Frame) - g.Frac) / _rate * g.Mult;
    }

    /// <summary>The index of the first note starting at or after <paramref name="seconds"/> (notes are sorted by start).</summary>
    private static int FirstNoteAtOrAfter(Sequence seq, double seconds)
    {
        var notes = seq.Notes;
        int lo = 0, hi = notes.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (notes[mid].StartSeconds < seconds) lo = mid + 1;
            else hi = mid;
        }

        return lo;
    }

    /// <summary>
    /// The most notes and controls of <paramref name="seq"/> that can wait in their queues at once: those within two chunks
    /// plus the lookahead of each other at the fastest tempo (<see cref="MaxTempoScale"/>), for sizing the queues.
    /// </summary>
    private (int Notes, int Controls) BusiestWindow(Sequence seq)
    {
        var window = (2 * SketchChunkFrames + SketchLookaheadFrames) / (double)_rate * MaxTempoScale;
        return (Busiest(seq.Notes, static n => n.StartSeconds, window), Busiest(seq.Controls, static c => c.TimeSeconds, window));

        static int Busiest<T>(IReadOnlyList<T> items, Func<T, double> time, double window)
        {
            int most = 0, first = 0;
            for (var i = 0; i < items.Count; i++)
            {
                while (time(items[i]) - time(items[first]) >= window) first++;
                most = Math.Max(most, i - first + 1);
            }

            return most;
        }
    }
}
