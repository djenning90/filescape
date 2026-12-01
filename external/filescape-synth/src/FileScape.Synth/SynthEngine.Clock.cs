using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The engine's audible-clock support (synth 0.6, VIS-engine): two small fixed rings a display reads between renders.
//
// 1. The transport history. Every time the sequence transport changes how source time maps to frames (a play, resume or
//    seek; a pause or stop; a tempo segment taking effect; the multiplier changed in place before anything was fed; the
//    sequence finishing) it records an anchor: from frame At on, the transport was in State, and source time was
//    Source + ((frame − Frame) − Frac) / rate × Mult (playing) or Source (otherwise). SequenceClockAt walks the anchors
//    from the newest back, so any frame still in a host's output queue (≈ 50–200 ms behind the render cursor) maps to the
//    source time the transport had reached there, whatever happened since.
// 2. The note tap. StartVoice records each voice it starts (frame, pitch, hold, bus, gain, lane) in a ring; a display
//    copies the new entries out with a cursor, so a generator's adaptive music can be shown as it is scheduled.
//
// Why it exists: the brief (synth-expression-visualization-portability.md §2) asks for a piano roll that follows the
// audible clock through pause, seek, source tempo changes and live tempo, and that shows generated music where practical.
// SequencePosition is the render cursor (ahead of what is heard), and the tempo segments behind the cursor are pruned.
//
// What a change must preserve:
// - Nothing here changes a sample: the rings are only written (a few fields per transport change or started voice).
// - Render allocates nothing: both rings are fixed arrays made with the engine; recording is a struct write.
// - SequenceClockAt(frame) for a rendered frame is what SequencePosition, SequenceState and the multiplier in force said
//   when the render cursor was at that frame (the same arithmetic as SourceAt; SequenceClockTests holds them equal).
// - An anchor's At never decreases (lookup stops at the first anchor at or before the frame, newest first).
public partial class SynthEngine
{
    /// <summary>
    /// Transport anchors kept (<see cref="SequenceClockAt"/>): each play, seek, pause, stop, tempo segment reached or finish
    /// adds one, so 64 covers far more changes than fit in a host's output queue (≤ 0.5 s) at any human pace.
    /// </summary>
    public const int ClockHistoryCapacity = 64;

    /// <summary>
    /// Started voices the note tap keeps (<see cref="CopyStartedVoices(Span{StartedVoice}, ref long)"/>): 2048 × 32 bytes,
    /// below the runtime's large-object threshold (85,000 bytes) so every engine's ring is an ordinary allocation, and far
    /// more than a display reading once per video frame (≈ 16 ms) ever finds waiting: a dense orchestral passage starts a
    /// few hundred voices a second.
    /// </summary>
    public const int StartedVoiceCapacity = 2048;

    /// <summary>One transport anchor: from frame <see cref="At"/>, the transport's state and its source-time map.</summary>
    private struct ClockAnchor
    {
        public long At;
        public SequenceState State;
        public double Source;
        public long Frame;
        public double Frac;
        public double Mult;
    }

    private readonly ClockAnchor[] _clock = new ClockAnchor[ClockHistoryCapacity];
    private int _clockHead;
    private int _clockCount;

    private readonly StartedVoice[] _tap = new StartedVoice[StartedVoiceCapacity];
    private long _tapWritten;

    /// <summary>
    /// The source time the sequence transport had reached at rendered frame <paramref name="frame"/>, or null when no
    /// sequence is loaded or the frame predates the loaded sequence's history (rendered before its
    /// <see cref="PlaySequence"/>, or before the oldest of the last <see cref="ClockHistoryCapacity"/> transport changes).
    /// For a display that follows what is heard: give it the frame leaving the speakers (a host adapter's estimate, such as
    /// the Godot node's <c>AudibleFrame</c>). See <see cref="SequenceClockAt"/>.
    /// </summary>
    public TimeSpan? SequenceTimeAtFrame(long frame) => SequenceClockAt(frame)?.Source;

    /// <summary>
    /// The transport at rendered frame <paramref name="frame"/> (<see cref="SequenceClockSample"/>: source time, state,
    /// multiplier), mapped back across tempo-multiplier boundaries, pauses, seeks and the finish; null as for
    /// <see cref="SequenceTimeAtFrame"/>. A frame not rendered yet is answered as the latest transport change would play
    /// it (a tempo change still waiting for its beat is not foreseen). Cost: O(<see cref="ClockHistoryCapacity"/>) at
    /// worst, allocation-free. Call it between renders (an adapter's lock).
    /// </summary>
    public SequenceClockSample? SequenceClockAt(long frame)
    {
        if (_seq == null) return null;
        for (var k = 0; k < _clockCount; k++)
        {
            ref var a = ref _clock[(_clockHead - 1 - k + ClockHistoryCapacity) % ClockHistoryCapacity];
            if (a.At > frame) continue;
            var source = a.State switch
            {
                // SourceAt's arithmetic exactly, so the history agrees with SequencePosition at every frame.
                SequenceState.Playing => a.Source + ((double)(frame - a.Frame) - a.Frac) / _rate * a.Mult,
                SequenceState.Finished => _seq.Duration.TotalSeconds,
                _ => a.Source,
            };
            return new SequenceClockSample(a.State == SequenceState.Finished ? _seq.Duration : Durations.FromSeconds(source), a.State, (float)a.Mult);
        }

        return null;
    }

    /// <summary>
    /// Copies the voices started since <paramref name="cursor"/> (a running count: start at 0, pass the same variable back
    /// each time) into <paramref name="into"/>, oldest first, and advances the cursor past them. Returns how many were
    /// copied (fewer than waiting when <paramref name="into"/> is short: call again). Voices older than the last
    /// <see cref="StartedVoiceCapacity"/> are gone; the cursor skips them (see the overload's <c>missed</c>).
    /// Allocation-free; call it between renders (an adapter's lock).
    /// </summary>
    public int CopyStartedVoices(Span<StartedVoice> into, ref long cursor) => CopyStartedVoices(into, ref cursor, out _);

    /// <summary>
    /// <see cref="CopyStartedVoices(Span{StartedVoice}, ref long)"/>, also saying how many voices were overwritten before
    /// they were read (<paramref name="missed"/>: the reader fell more than <see cref="StartedVoiceCapacity"/> behind).
    /// </summary>
    public int CopyStartedVoices(Span<StartedVoice> into, ref long cursor, out long missed)
    {
        var oldest = Math.Max(0, _tapWritten - StartedVoiceCapacity);
        var from = Math.Clamp(cursor, 0, _tapWritten);
        missed = Math.Max(0, oldest - from);
        from = Math.Max(from, oldest);
        var n = (int)Math.Min(into.Length, _tapWritten - from);
        for (var i = 0; i < n; i++) into[i] = _tap[(int)((from + i) % StartedVoiceCapacity)];
        cursor = from + n;
        return n;
    }

    /// <summary>Voices started since the engine was made (the note tap's running count; the next voice's cursor value).</summary>
    public long StartedVoiceCount => _tapWritten;

    /// <summary>Records a voice StartVoice has just started (the note tap): a struct write, no allocation.</summary>
    private void TapStartedVoice(in NoteSpec note, Voice voice, int delay)
    {
        _tap[(int)(_tapWritten % StartedVoiceCapacity)] = new StartedVoice(_frame + delay, note.FreqHz, note.Hold, voice.Group, note.Gain, note.Playback != 0 ? note.Lane : -1);
        _tapWritten++;
    }

    /// <summary>Forgets the transport history (a new sequence is loaded: frames before it belong to another piece).</summary>
    private void ClockReset()
    {
        _clockHead = 0;
        _clockCount = 0;
    }

    /// <summary>Records that from frame <paramref name="at"/> the transport plays segment <paramref name="segment"/>.</summary>
    private void ClockPlaying(long at, in TempoSegment segment) =>
        ClockAdd(new ClockAnchor { At = at, State = SequenceState.Playing, Source = segment.Source, Frame = segment.Frame, Frac = segment.Frac, Mult = segment.Mult });

    /// <summary>
    /// Records that from frame <paramref name="at"/> (default: the render cursor) the transport holds still in
    /// <paramref name="state"/> at source second <paramref name="source"/>.
    /// </summary>
    private void ClockHeld(SequenceState state, double source, long at = -1) =>
        ClockAdd(new ClockAnchor { At = at < 0 ? _frame : at, State = state, Source = source, Mult = _tempoScale });

    /// <summary>Records a new <see cref="TempoScale"/> while the transport holds still (paused, stopped, finished), so the clock reports the multiplier in force.</summary>
    private void ClockHeldMultiplier()
    {
        if (_clockCount == 0) return;
        var a = _clock[(_clockHead - 1 + ClockHistoryCapacity) % ClockHistoryCapacity];
        if (a.State == SequenceState.Playing) return;
        a.At = _frame;
        a.Mult = _tempoScale;
        ClockAdd(a);
    }

    private void ClockAdd(in ClockAnchor anchor)
    {
        var a = anchor;
        if (_clockCount > 0)
        {
            ref var last = ref _clock[(_clockHead - 1 + ClockHistoryCapacity) % ClockHistoryCapacity];
            if (a.At < last.At) a.At = last.At; // never before the newest: lookup relies on At not decreasing
        }

        _clock[_clockHead] = a;
        _clockHead = (_clockHead + 1) % ClockHistoryCapacity;
        if (_clockCount < ClockHistoryCapacity) _clockCount++;
    }
}
