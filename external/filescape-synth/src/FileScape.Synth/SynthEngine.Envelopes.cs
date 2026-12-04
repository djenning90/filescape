using FileScape.Synth.Scores;

namespace FileScape.Synth;

// The envelope overrides and the audition (synth 0.6, ART-1..8; docs/envelopes.md is the user's account): a host or a
// listener reshapes an instrument everywhere (SetInstrumentShape) or one lane of the sequence playing (SetLaneShape,
// SequenceLaneSettings.Shape), and plays single notes or chords on any instrument outside any sequence (PlayNote,
// PlayChord: a player's "try this sound" buttons), now or after a delay counted in frames (a rhythm auditioned in one call).
//
// Why it exists: the instruments' envelopes were fixed per instrument, with only a written note's own NoteShape to change
// them (attack and release); a listener could not slow a pad's attack, shorten a string section's release or hear the
// change on one note without playing the piece.
//
// How it works: the overrides are NoteShapes kept in fixed arrays (one slot per SketchInstrument, sized at construction;
// one per lane, sized at PlaySequence). When a note is voiced (PlaySketchVoices), the shapes that concern it are put in
// three fields (the instrument's, the note's own, the lane's) and Enqueue's Shaped resolves them value by value: lane over
// note over instrument over the voice as made. Nothing is merged into a new object, so voicing a note allocates nothing.
//
// What a change must preserve:
// - With no override set and no note shape, Enqueue does exactly what it did (the _shaping switch is off): every golden
//   line is unchanged. With only a note's own shape, the 0.5 arithmetic (SynthEngine.Scores.cs, Shaped).
// - The precedence (docs/envelopes.md's table): instrument preset < instrument override < the note's own shape < lane
//   override; a value left null falls through to the next one down. The one value that combines instead is
//   BrightnessScale: every shape's scale multiplies the brightness in force (NoteShape.EffectiveBrightness).
// - Struck voices (no hold: they end by themselves) never take a sustain, so no shape can make a self-ending voice sound
//   forever; transient layers (NoteSpec.Transient) never take a decay or sustain.
// - An override applies to notes queued after it is set (a sounding note keeps its envelope); the sequence's lookahead
//   (≈ 70 ms) means a lane or instrument change is heard from the next note not yet queued.
// - Nothing here allocates on the audio thread: the arrays are fixed; PlayNote/PlayChord size the pending list before they
//   queue (between renders).
// - An audition's delay is exact to the frame: a delay of d starts the voices round(d × rate) frames after the next frame
//   rendered (the pending list starts each note at its own offset into a block), bounded by LongestAuditionDelaySeconds.
// - An audition's voices (and queued notes) carry NoteSpec.Audition, and only they: StopAuditions ends them and nothing
//   else; the transport never touches them.
public partial class SynthEngine
{
    /// <summary>The longest note <see cref="PlayNote"/> and <see cref="PlayChord"/> accept, seconds (a minute, as the longest envelope time).</summary>
    public const double LongestAuditionSeconds = NoteShape.LongestEnvelopeSeconds;

    /// <summary>
    /// The longest delay <see cref="PlayNote"/> and <see cref="PlayChord"/> accept, seconds (a minute: enough for any
    /// auditioned phrase, and it bounds how long a queued audition can wait in the pending list).
    /// </summary>
    public const double LongestAuditionDelaySeconds = 60;

    /// <summary>The instruments' overrides (<see cref="SetInstrumentShape"/>), by instrument ordinal; null: the preset. Sized once, at construction.</summary>
    private readonly NoteShape?[] _instrumentShapes = new NoteShape?[InstrumentSlots()];

    /// <summary>The lanes' overrides (<see cref="SetLaneShape"/>), by lane index; null: none. Sized at <see cref="PlaySequence"/>.</summary>
    private NoteShape?[] _laneShape = [];

    /// <summary>The instrument override of the note being voiced (null otherwise), set by PlaySketchVoices for Shaped.</summary>
    private NoteShape? _instrumentShapeNow;

    /// <summary>The lane override of the sequence note being voiced (null otherwise), set by VoiceSequenceNote for Shaped.</summary>
    private NoteShape? _laneShapeNow;

    /// <summary>True while a note with any shape (its own or an override) is being voiced: Enqueue then applies Shaped.</summary>
    private bool _shaping;

    /// <summary>True while an audition note is being voiced: its voices skip the layer levels (unity), as documented on <see cref="PlayChord"/>.</summary>
    private bool _audition;

    /// <summary>
    /// Reshapes <paramref name="instrument"/> wherever the engine voices it (a sequence's or score's notes, an audition, a
    /// generator's written notes): each value of <paramref name="shape"/> that is set replaces the instrument's own;
    /// null (or a shape with every value null) restores the preset. A note's own shape and a lane's override take
    /// precedence over it, value by value (docs/envelopes.md). It applies to notes queued after the call (a sounding note
    /// keeps its envelope; a sequence's next ≈ 70 ms are already queued). Call it between renders; it allocates nothing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="instrument"/> is not an instrument.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is outside its ranges (<see cref="NoteShape.Problem"/>).</exception>
    public void SetInstrumentShape(SketchInstrument instrument, NoteShape? shape)
    {
        RequireInstrument(instrument, nameof(instrument));
        if (shape?.Problem() is { } problem) throw new ArgumentException($"the shape {problem}", nameof(shape));
        _instrumentShapes[(int)instrument] = shape is { IsEmpty: true } ? null : shape;
    }

    /// <summary>The override <see cref="SetInstrumentShape"/> gave <paramref name="instrument"/>, or null for its preset.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="instrument"/> is not an instrument.</exception>
    public NoteShape? InstrumentShape(SketchInstrument instrument)
    {
        RequireInstrument(instrument, nameof(instrument));
        return _instrumentShapes[(int)instrument];
    }

    /// <summary>
    /// Reshapes every note of a lane of the loaded sequence (the listener's live choice: it wins over the note's own shape
    /// and the instrument's override, value by value; docs/envelopes.md); null (or every value null) removes it. It applies
    /// to the lane's notes not yet queued (≈ 70 ms ahead; sounding notes keep theirs) and is kept through pause, seek and
    /// resume, like the other lane settings. A percussion lane takes one too (its kit sounds' attack, decay, brightness…).
    /// Call it between renders; it allocates nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">No sequence is loaded.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lane"/> is not a lane of it.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is outside its ranges (<see cref="NoteShape.Problem"/>).</exception>
    public void SetLaneShape(int lane, NoteShape? shape)
    {
        RequireLane(lane);
        if (shape?.Problem() is { } problem) throw new ArgumentException($"the shape {problem}", nameof(shape));
        _laneShape[lane] = shape is { IsEmpty: true } ? null : shape;
    }

    /// <summary>
    /// Plays one note of <paramref name="instrument"/> now, or <paramref name="delay"/> after the next rendered frame (an
    /// audition: a player's "try this sound"): see <see cref="PlayChord"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its range (see <see cref="PlayChord"/>).</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is outside its ranges.</exception>
    public void PlayNote(SketchInstrument instrument, int midiNote, float velocity, TimeSpan length, NoteShape? shape = null, float pan = 0f, TimeSpan delay = default)
    {
        Span<int> one = stackalloc int[1];
        one[0] = midiNote;
        PlayChord(instrument, one, velocity, length, shape, pan, delay);
    }

    /// <summary>
    /// Plays <paramref name="midiNotes"/> together on <paramref name="instrument"/> now (an audition): every note held
    /// <paramref name="length"/> (under the written notes' hold rule, which depends on the instrument and the voicing: the
    /// 0.6 instruments and those the expressive voicing re-voices let go min(20 ms, 20 %) before the end and hold at least
    /// 25 ms; the others 20 ms before, at least 40 ms; docs/envelopes.md lists them) at
    /// <paramref name="velocity"/> (0–1) and <paramref name="pan"/> (−1 … +1), with <paramref name="shape"/> as the notes'
    /// own shape (over the instrument's override, <see cref="SetInstrumentShape"/>) and the engine's
    /// <see cref="Voicing"/>. Its voices start at the next rendered frame, or <paramref name="delay"/> after it (exact to
    /// the frame: round(delay × sample rate) frames later, wherever that falls in a block; so a rhythm is auditioned by
    /// several calls between two renders, each with its own delay), on the effects bus at unity layer level,
    /// independent of any sequence or generator: a stop, pause or seek of the transport does not cut them; they end by
    /// their own envelopes, or at <see cref="StopAuditions"/>. The master volume, mute, reverb level and brightness apply. Call it between renders. It
    /// allocates nothing unless the pending list must grow for an unusually large chord (it is sized for the scheduled
    /// music plus 128 voices); it never allocates in Render.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The instrument is not one, a note is outside 0–127, the velocity
    /// outside 0–1, the pan outside −1…+1, the length negative or longer than <see cref="LongestAuditionSeconds"/>, or the
    /// delay negative or longer than <see cref="LongestAuditionDelaySeconds"/> (nothing is queued).</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is outside its ranges (nothing is queued).</exception>
    public void PlayChord(SketchInstrument instrument, ReadOnlySpan<int> midiNotes, float velocity, TimeSpan length, NoteShape? shape = null, float pan = 0f, TimeSpan delay = default)
    {
        RequireInstrument(instrument, nameof(instrument));
        foreach (var midiNote in midiNotes)
        {
            if (midiNote is < 0 or > 127) throw new ArgumentOutOfRangeException(nameof(midiNotes), midiNote, "a MIDI note is 0–127");
        }

        if (!(velocity is >= 0f and <= 1f)) throw new ArgumentOutOfRangeException(nameof(velocity), velocity, "the velocity is 0–1");
        if (length < TimeSpan.Zero || length.TotalSeconds > LongestAuditionSeconds) throw new ArgumentOutOfRangeException(nameof(length), length, $"the length is 0…{LongestAuditionSeconds} s");
        if (!(pan is >= -1f and <= 1f)) throw new ArgumentOutOfRangeException(nameof(pan), pan, "the pan is −1…+1");
        if (delay < TimeSpan.Zero || delay.TotalSeconds > LongestAuditionDelaySeconds) throw new ArgumentOutOfRangeException(nameof(delay), delay, $"the delay is 0…{LongestAuditionDelaySeconds} s");
        if (shape?.Problem() is { } problem) throw new ArgumentException($"the shape {problem}", nameof(shape));
        if (midiNotes.IsEmpty) return;

        _pending.EnsureCapacity(_pending.Count + MaxVoicesPerSketchNote * midiNotes.Length);
        var at = _frame + (long)Math.Round(delay.TotalSeconds * _rate); // exact to the frame (the pending list starts it at its offset into the block)
        _noteShape = shape;
        _audition = true;
        try
        {
            foreach (var midiNote in midiNotes)
            {
                PlaySketchVoices(instrument, SketchPart.Melody, midiNote, velocity, pan, length.ToSecondsF(), at, _effectsBus, transposeSemitones: 0, layered: false);
            }
        }
        finally
        {
            _noteShape = null;
            _audition = false;
            ClearShapes();
        }
    }

    /// <summary>
    /// Ends every audition (<see cref="PlayNote"/>, <see cref="PlayChord"/>): their sounding voices release quickly (a
    /// 60 ms T60, as a sequence's stop, so nothing clicks) and the ones still waiting for their delay are dropped. Nothing
    /// else is touched: a sequence, a score or a generator's music plays on. A player calls it when the listener stops,
    /// restarts, opens another piece or resets a sound, because an audition may last minutes (a 60 s note with a 60 s
    /// release) and holds voices the music may need. Call it between renders; it allocates nothing. Returns how many voices
    /// and queued notes it ended.
    /// </summary>
    public int StopAuditions()
    {
        var ended = 0;
        foreach (var v in _voices)
        {
            if (!v.Active || v.Released || !v.Audition) continue;
            v.Kill(SequenceReleaseT60Seconds);
            ended++;
        }

        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            if (!_pending[i].Note.Audition) continue;
            _pending[i] = _pending[^1];
            _pending.RemoveAt(_pending.Count - 1);
            ended++;
        }

        return ended;
    }

    /// <summary>The notes waiting to start (queued, not yet due), for a generator's or a test's inspection; the order changes as notes start (swap removal).</summary>
    protected int PendingCount => _pending.Count;

    /// <summary>The <paramref name="index"/>-th note waiting to start (0 … <see cref="PendingCount"/> − 1): its start frame and spec, as it will start (shapes applied, untagged by a lane's live level).</summary>
    protected (long Frame, NoteSpec Note) Pending(int index) => _pending[index];

    /// <summary>Forgets the shapes of the note being voiced (the callers' finally, so a throwing voice leaves nothing shaped).</summary>
    private void ClearShapes()
    {
        _instrumentShapeNow = null;
        _laneShapeNow = null;
        _shaping = false;
    }

    private void RequireInstrument(SketchInstrument instrument, string paramName)
    {
        if ((uint)instrument >= (uint)_instrumentShapes.Length) throw new ArgumentOutOfRangeException(paramName, instrument, "not an instrument");
    }

    /// <summary>One slot per <see cref="SketchInstrument"/> member (the largest ordinal + 1; members are appended, never skipped).</summary>
    private static int InstrumentSlots()
    {
        var most = 0;
        foreach (var i in Enum.GetValues<SketchInstrument>()) most = Math.Max(most, (int)i);
        return most + 1;
    }
}
