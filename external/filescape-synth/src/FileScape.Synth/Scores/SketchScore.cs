using FileScape.Synth.Theory;

namespace FileScape.Synth.Scores;

/// <summary>
/// A sound in a written sketch (PLANET-79/80, AD-72): one of SkySynth's own instruments (the leads of AD-49/AD-52, a
/// pad, basses, the drums and effects), played by <see cref="SkySynth.RenderSketch"/>. The names say what they sound
/// like; the voices themselves are SkySynth's (<c>LeadSpec</c>, <c>Kick</c>, …), so a sketch sounds like FileScape.
/// </summary>
public enum SketchInstrument
{
    /// <summary>The hub's FM bell lead (the theme as most people first hear it).</summary>
    Bell,

    /// <summary>The Windows volume's glassy bell.</summary>
    Glass,

    /// <summary>The outskirts' marimba (no sustain).</summary>
    Marimba,

    /// <summary>A soft square pluck.</summary>
    Pluck,

    /// <summary>The orchestra's flute (sine, breath, vibrato).</summary>
    Flute,

    /// <summary>The orchestra's clarinet.</summary>
    Clarinet,

    /// <summary>The orchestra's horns (their filter opens as the note swells).</summary>
    Horn,

    /// <summary>The orchestra's first violins.</summary>
    Violins,

    /// <summary>The orchestra's cellos.</summary>
    Cello,

    /// <summary>The festival's supersaw (two stacks spread wide and a bell an octave up).</summary>
    SuperSaw,

    /// <summary>The hazard world's twinned, wobbling bell.</summary>
    Unstable,

    /// <summary>A harp-like plucked bell with a long ring.</summary>
    Harp,

    /// <summary>A soft triangle pad voice (one note of a chord: a chord is several).</summary>
    Pad,

    /// <summary>A slow-swelling string-section pad voice.</summary>
    StringPad,

    /// <summary>A round bass: a triangle with a sine an octave below.</summary>
    Bass,

    /// <summary>A short filtered saw bass (driving eighths).</summary>
    SawBass,

    /// <summary>A sub-bass boom that falls in pitch (a launch's impact).</summary>
    SubBoom,

    /// <summary>The kit's kick.</summary>
    Kick,

    /// <summary>The kick with a long sub tail (a drop or a launch).</summary>
    BigKick,

    /// <summary>The kit's snare.</summary>
    Snare,

    /// <summary>A closed hi-hat.</summary>
    Hat,

    /// <summary>An open hi-hat.</summary>
    OpenHat,

    /// <summary>A soft crash.</summary>
    Crash,

    /// <summary>Rising filtered noise over the note's length (a wind-up), peaking at its end.</summary>
    Riser,

    /// <summary>A timpani stroke on the note's pitch.</summary>
    Timpani,

    /// <summary>The aurora pad (AD-79): three detuned saws into a resonant filter that opens over ≈ 2 s, like a sky.</summary>
    AuroraPad,

    /// <summary>The aurora lead (AD-79): a soft, brassy analog lead whose filter blooms with each note; louder is brighter.</summary>
    AuroraLead,

    /// <summary>The aurora bass (AD-79): one saw with a short resonant pluck.</summary>
    AuroraBass,
}

/// <summary>
/// What a sketch note is for: the melody (the tune whose mode is being heard), the bed under it, or the kit. On a live
/// synth (<see cref="SkySynth.PlayScore"/>, the written starter themes and experience pieces) the part chooses the
/// <see cref="MusicLayer"/> whose level the note follows: Drums → Drums; Bass → Bass; Chord, Arpeggio and Counter →
/// Harmony; Melody and Colour → Melody; Effect → no layer (a riser or crash keeps its written level).
/// </summary>
public enum SketchPart
{
    Melody,
    Counter,
    Chord,
    Bass,
    Arpeggio,

    /// <summary>A single note that states the mode's characteristic degree on its own (the reel's colour bell).</summary>
    Colour,
    Drums,
    Effect,
}

/// <summary>
/// One note of a sketch: when it starts and how long it is held (from the sketch's start), the instrument, its MIDI
/// pitch (ignored by unpitched drums and effects), velocity 0–1 and pan −1 (left) … +1, and optionally its
/// <see cref="Shape"/> (per-note expression; null plays the instrument as voiced).
/// </summary>
public readonly record struct SketchNote(TimeSpan Start, TimeSpan Length, SketchPart Part, SketchInstrument Instrument, int MidiNote, float Velocity, float Pan)
{
    /// <summary>
    /// How this note is played beyond its velocity and pan (review SA-3, 2026-11-30): its attack, release, brightness and
    /// reverb send, applied to every voice the instrument starts for it. Null, the default, is exactly the instrument's
    /// own sound. Set it with <c>with</c> or an object initialiser: <c>new SketchNote(…) { Shape = new() { Attack = … } }</c>.
    /// </summary>
    public NoteShape? Shape { get; init; }
}

/// <summary>
/// Per-note expression for a <see cref="SketchNote"/>: each value that is set replaces (or scales) the instrument's own on
/// every voice of the note; each left null keeps it. A long <see cref="Attack"/> on held string chords is a swell (the
/// crescendo of an adagio's build); a long <see cref="Release"/> lets a note ring on; <see cref="Brightness"/> darkens or
/// opens its filters and FM; <see cref="ReverbSend"/> moves it nearer or further away.
/// <para>Why it exists: velocity and pan were the only expression a host could give a note (review SA-3), and the
/// instruments' envelopes are fixed (the string pad's attack is 0.35 s).</para>
/// <para>What a change must preserve: a null shape, or one with every value null, leaves every sample as it was (the
/// golden baseline has no shapes); the ranges below are what <see cref="SketchScore"/> accepts.</para>
/// </summary>
public sealed record NoteShape
{
    /// <summary>The darkest <see cref="Brightness"/>: an eighth of the voice's filter cutoffs and FM depth (three octaves down).</summary>
    public const float MinBrightness = 0.125f;

    /// <summary>The brightest <see cref="Brightness"/>: four times the voice's filter cutoffs and FM depth (two octaves up; cutoffs stop just under Nyquist).</summary>
    public const float MaxBrightness = 4f;

    /// <summary>The longest <see cref="Attack"/> or <see cref="Release"/> accepted, seconds: a minute (a swell over many bars).</summary>
    public const double LongestEnvelopeSeconds = 60;

    /// <summary>
    /// Time from silence to the note's full level (the voices' attack; null: the instrument's own, e.g. 0.35 s for the
    /// string pad). The attack runs inside the note's written length: an attack longer than the note is let go part-way up
    /// and never reaches full level (a swell over a whole note: an attack of most of its length).
    /// </summary>
    public TimeSpan? Attack { get; init; }

    /// <summary>
    /// Time the note takes to die away after it is let go, to −60 dB (the voices' release; null: the instrument's own).
    /// Only held instruments are let go: the struck ones (<see cref="SketchInstrument.Harp"/>, <see cref="SketchInstrument.Timpani"/>,
    /// the kit, <see cref="SketchInstrument.SubBoom"/>) decay on their own envelope whatever their length, so a release
    /// changes nothing on them.
    /// </summary>
    public TimeSpan? Release { get; init; }

    /// <summary>A factor on the voices' filter cutoffs and FM depth, <see cref="MinBrightness"/>…<see cref="MaxBrightness"/> (1 or null: as voiced).</summary>
    public float? Brightness { get; init; }

    /// <summary>The share of each voice sent into the reverb, 0 (dry) … 1 (null: the instrument's own send).</summary>
    public float? ReverbSend { get; init; }

    /// <summary>Why this shape cannot be played, or null when it can (SketchScore refuses notes with a problem).</summary>
    internal string? Problem() =>
        Attack is { } a && !(a >= TimeSpan.Zero && a.TotalSeconds <= LongestEnvelopeSeconds) ? $"has an attack of {a} (0…{LongestEnvelopeSeconds} s)"
        : Release is { } r && !(r >= TimeSpan.Zero && r.TotalSeconds <= LongestEnvelopeSeconds) ? $"has a release of {r} (0…{LongestEnvelopeSeconds} s)"
        : Brightness is { } b && !(b is >= MinBrightness and <= MaxBrightness) ? $"has brightness {b} ({MinBrightness}–{MaxBrightness})"
        : ReverbSend is { } send && !(send is >= 0f and <= 1f) ? $"has a reverb send of {send} (0–1)"
        : null;
}

/// <summary>A labelled moment in a sketch (a section's start: "launch", "Dorian", …), for the README and the logs.</summary>
public readonly record struct SketchMarker(TimeSpan At, string Label);

/// <summary>
/// A written piece of music (PLANET-79/80, AD-72): its notes in time order, labelled moments, and the length to render
/// (the last note's ring included). Built by <see cref="SketchWriter"/> or directly from a host's own note data, rendered
/// offline by <see cref="SkySynth.RenderSketch(SketchScore, int, int)"/> or played live on a synth by
/// <see cref="SkySynth.PlayScore"/>. Immutable once built.
/// <para>What a change must preserve (review SA-4, 2026-11-30): the constructor sorts the notes by start with a stable
/// sort, so notes given in any order (an import in track order) play on time, and notes that start together keep the
/// order they were given in (the order voices are started in, which the golden baseline hashes: SketchWriter's output is
/// already in this order, so it is unchanged); it refuses notes the synth cannot play as written (a negative start or
/// length, a velocity outside 0–1, a pan outside −1…+1, a non-finite value, a start after the score's end, a
/// <see cref="NoteShape"/> outside its ranges).</para>
/// </summary>
public sealed class SketchScore
{
    /// <summary>
    /// A score from <paramref name="notes"/> in any order (they are sorted by start, stably), <paramref name="markers"/>
    /// and the length to render, <paramref name="duration"/>.
    /// </summary>
    /// <exception cref="ArgumentException">A note starts before 0 or after <paramref name="duration"/>, has a negative
    /// length, a velocity outside 0–1 or a pan outside −1…+1 (or a non-finite one), or a shape outside its ranges; or the
    /// duration is negative.</exception>
    public SketchScore(string name, IReadOnlyList<SketchNote> notes, IReadOnlyList<SketchMarker> markers, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(markers);
        if (duration < TimeSpan.Zero) throw new ArgumentException($"{name}: the duration {duration} is negative", nameof(duration));
        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            var problem =
                n.Start < TimeSpan.Zero ? "starts before 0"
                : n.Start > duration ? $"starts after the score's end ({duration})"
                : n.Length < TimeSpan.Zero ? "has a negative length"
                : !(n.Velocity is >= 0f and <= 1f) ? $"has velocity {n.Velocity} (0–1)"
                : !(n.Pan is >= -1f and <= 1f) ? $"has pan {n.Pan} (−1…+1)"
                : n.Shape?.Problem();
            if (problem != null) throw new ArgumentException($"{name}: note {i} ({n.Instrument} at {n.Start}) {problem}", nameof(notes));
        }

        Name = name;
        Notes = Array.AsReadOnly(notes.OrderBy(n => n.Start).ToArray()); // OrderBy is stable: equal starts keep their order
        Markers = markers;
        Duration = duration;
    }

    /// <summary>A short file-friendly name ("modes-reel", "launcher-major", …).</summary>
    public string Name { get; }

    /// <summary>Every note, ordered by start (notes that start together in the order they were given).</summary>
    public IReadOnlyList<SketchNote> Notes { get; }

    /// <summary>The sections' starts, in order.</summary>
    public IReadOnlyList<SketchMarker> Markers { get; }

    /// <summary>How long the render lasts: the last note's end plus its ring.</summary>
    public TimeSpan Duration { get; }
}

/// <summary>
/// Writes a <see cref="SketchScore"/> bar by bar in musical time: a cursor (the current section's first downbeat), a
/// tempo, and a key (a <see cref="DiatonicMode"/> on a tonic), so a note is placed by bar and sixteenth and pitched by
/// scale degree. Changing the mode, tempo or tonic between sections is how a theme returns in another mode. Times are
/// rounded to 100 ns ticks (<see cref="Durations.FromSeconds"/>); a sketch is deterministic.
/// </summary>
public sealed class SketchWriter
{
    /// <summary>Sixteenths in a 4/4 bar.</summary>
    public const int BarSixteenths = 16;

    private readonly List<SketchNote> _notes = [];
    private readonly List<SketchMarker> _markers = [];
    private double _cursorSeconds;

    /// <summary>Starts a sketch at <paramref name="beatsPerMinute"/> in <paramref name="mode"/> on <paramref name="tonicMidi"/>.</summary>
    public SketchWriter(double beatsPerMinute, DiatonicMode mode, int tonicMidi)
    {
        BeatsPerMinute = beatsPerMinute;
        Mode = mode;
        TonicMidi = tonicMidi;
    }

    /// <summary>Quarter notes per minute from the cursor on.</summary>
    public double BeatsPerMinute { get; set; }

    /// <summary>The mode degrees are pitched in.</summary>
    public DiatonicMode Mode { get; set; }

    /// <summary>The tonic (degree 0) as a MIDI note.</summary>
    public int TonicMidi { get; set; }

    /// <summary>One sixteenth at the current tempo, seconds.</summary>
    public double SixteenthSeconds => 60.0 / (BeatsPerMinute * 4.0);

    /// <summary>The cursor: where bar 0 of the current section starts.</summary>
    public TimeSpan Cursor => Durations.FromSeconds(_cursorSeconds);

    /// <summary>The MIDI note of <paramref name="degree"/> in the current key, <paramref name="octaves"/> octaves from the tonic's.</summary>
    public int Pitch(int degree, int octaves = 0) => Modes.Midi(Mode, TonicMidi, degree) + 12 * octaves;

    /// <summary>
    /// Adds a note at MIDI <paramref name="midi"/>, <paramref name="startSixteenths"/> after the cursor, held
    /// <paramref name="lengthSixteenths"/>, with an optional <paramref name="shape"/> (per-note expression; null: as voiced).
    /// </summary>
    public void Note(SketchPart part, SketchInstrument instrument, double startSixteenths, double lengthSixteenths, int midi, float velocity, float pan = 0f, NoteShape? shape = null)
    {
        var start = Durations.FromSeconds(_cursorSeconds + startSixteenths * SixteenthSeconds);
        var length = Durations.FromSeconds(lengthSixteenths * SixteenthSeconds);
        _notes.Add(new SketchNote(start, length, part, instrument, midi, velocity, pan) { Shape = shape });
    }

    /// <summary>Adds a note on scale degree <paramref name="degree"/> (0-based, any octave) of the current key.</summary>
    public void Degree(SketchPart part, SketchInstrument instrument, double startSixteenths, double lengthSixteenths, int degree, int octaves, float velocity, float pan = 0f, NoteShape? shape = null) =>
        Note(part, instrument, startSixteenths, lengthSixteenths, Pitch(degree, octaves), velocity, pan, shape);

    /// <summary>Adds an unpitched hit (a drum or an effect).</summary>
    public void Hit(SketchInstrument instrument, double startSixteenths, float velocity, double lengthSixteenths = 1, float pan = 0f, NoteShape? shape = null) =>
        Note(instrument is SketchInstrument.Riser or SketchInstrument.Crash ? SketchPart.Effect : SketchPart.Drums, instrument, startSixteenths, lengthSixteenths, 0, velocity, pan, shape);

    /// <summary>Labels the moment <paramref name="startSixteenths"/> after the cursor.</summary>
    public void Mark(string label, double startSixteenths = 0) => _markers.Add(new SketchMarker(Durations.FromSeconds(_cursorSeconds + startSixteenths * SixteenthSeconds), label));

    /// <summary>Moves the cursor on by <paramref name="bars"/> bars at the current tempo.</summary>
    public void AdvanceBars(double bars) => _cursorSeconds += bars * BarSixteenths * SixteenthSeconds;

    /// <summary>Moves the cursor on by <paramref name="seconds"/> (a gap between pieces).</summary>
    public void AdvanceSeconds(double seconds) => _cursorSeconds += seconds;

    /// <summary>The score so far; it lasts until the cursor plus <paramref name="ringSeconds"/>, or the last note's end plus that ring if later.</summary>
    public SketchScore Build(string name, double ringSeconds)
    {
        var notes = _notes.OrderBy(n => n.Start).ToArray();
        var end = notes.Length == 0 ? TimeSpan.Zero : notes.Max(n => n.Start + n.Length);
        var duration = Durations.FromSeconds(Math.Max(end.TotalSeconds, _cursorSeconds) + ringSeconds);
        return new SketchScore(name, notes, _markers.ToArray(), duration);
    }
}
