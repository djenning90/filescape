namespace FileScape.Synth.Scores;

/// <summary>
/// One part of a <see cref="Sequence"/> with its own live controls: a lane is what a player mutes, solos, levels and
/// re-voices (an imported MIDI file has one lane per track and channel that plays notes; a written score has one per
/// part). <paramref name="Instrument"/> is the lane's usual instrument (what its notes asked for most; a percussion
/// lane's notes each name their own kit instrument); <paramref name="Part"/> chooses the mixer layer its notes follow.
/// </summary>
/// <param name="Name">What a player shows (a track name, "Violin I", "Channel 10 drums").</param>
/// <param name="Instrument">The lane's usual instrument, before any override.</param>
/// <param name="Part">The part its notes play as (Drums, Bass, Chord, Melody...): the layer level they follow.</param>
/// <param name="Percussion">Whether the notes are kit hits, each naming its own instrument (an instrument override does not apply).</param>
/// <param name="Description">Where the lane came from, for a player (for MIDI: track, channel and program), or null.</param>
public sealed record SequenceLane(string Name, SketchInstrument Instrument, SketchPart Part, bool Percussion = false, string? Description = null);

/// <summary>
/// One note of a <see cref="Sequence"/>, in the source's own time (seconds from the start at the source's tempo map, as
/// written, before any playback tempo multiplier): the instrument the source chose for it, its velocity (0–1), its pan
/// (−1 left … +1 right), its own gain (linear; 1 is as written, the most is <see cref="Sequence.MaxNoteGain"/>) and an
/// optional <see cref="NoteShape"/>. A pedal or other sustain is already in its length.
/// <para>The level model (docs/playback.md, "Controls from the source"): a note sounds at its instrument's level × its
/// <paramref name="Gain"/> × its lane's current <see cref="SequenceControlKind.Level"/> × the player's lane level, from its
/// start to its end; the gain is fixed, the lane's level may change while it sounds.</para>
/// </summary>
/// <param name="StartSeconds">Source seconds from the start.</param>
/// <param name="LengthSeconds">Source seconds it is held (0 or more: a struck hit may have no length, as in a written score).</param>
/// <param name="Lane">Its lane's index in <see cref="Sequence.Lanes"/>.</param>
/// <param name="MidiNote">The pitch, a MIDI note number 0–127.</param>
/// <param name="Velocity">How hard it is played, 0–1.</param>
/// <param name="Pan">Its place in the stereo field, −1 … +1.</param>
/// <param name="Instrument">The instrument the source chose for it (a lane override replaces it at play time).</param>
/// <param name="Gain">The note's own gain, linear, fixed for the note and independent of its lane's level (the Level
/// controls): 1 for a written score; for imported MIDI, the performance gain (channel volume × expression are the lane's
/// Level controls).</param>
public readonly record struct SequenceNote(double StartSeconds, double LengthSeconds, int Lane, int MidiNote, float Velocity, float Pan, SketchInstrument Instrument, float Gain = 1f)
{
    /// <summary>The note's expression (attack, release, brightness, reverb send), or null for the instrument's own sound.</summary>
    public NoteShape? Shape { get; init; }

    /// <summary>The written part the note came from when it differs from its lane's (a written score's notes keep theirs), or null for the lane's.</summary>
    public SketchPart? Part { get; init; }
}

/// <summary>What a <see cref="SequenceControl"/> changes on a lane's sounding and later notes.</summary>
public enum SequenceControlKind
{
    /// <summary>
    /// The lane's level, linear, 0 … <see cref="Sequence.MaxNoteGain"/> (MIDI: channel volume × expression on the General
    /// MIDI curve). It is the lane's only level: 1 until the lane's first Level control, then the latest. Every note of the
    /// lane, sounding or later, plays at its own <see cref="SequenceNote.Gain"/> × this, so a note that starts at level 0
    /// is silent until the level rises (a swell), and sounding notes follow a change smoothly.
    /// </summary>
    Level,

    /// <summary>The lane's pitch offset, semitones (MIDI: pitch bend × the bend range); notes sounding glide to it within a few milliseconds.</summary>
    PitchBendSemitones,
}

/// <summary>A change of a lane's level or pitch at a source time (see <see cref="SequenceControlKind"/>).</summary>
/// <param name="TimeSeconds">Source seconds from the start.</param>
/// <param name="Lane">The lane it acts on.</param>
/// <param name="Kind">What it changes.</param>
/// <param name="Value">The new value (linear level, or semitones).</param>
public readonly record struct SequenceControl(double TimeSeconds, int Lane, SequenceControlKind Kind, float Value);

/// <summary>
/// A point of a <see cref="Sequence"/>'s tempo map: from <paramref name="Seconds"/> (source time) the music runs at
/// <paramref name="BeatsPerMinute"/>; <paramref name="Beat"/> is the beat number there (quarter notes from the start, as
/// MIDI counts them). The map is what makes the beat grid a tempo change waits for.
/// </summary>
public readonly record struct TempoPoint(double Seconds, double Beat, double BeatsPerMinute);

/// <summary>
/// Music for the synth to perform, independent of where it came from (an imported MIDI file, a written
/// <see cref="SketchScore"/>, a generator): notes and level/pitch controls in source time, the lanes they belong to, the
/// source's tempo map and markers. The synth plays it with a transport (<see cref="SynthEngine.PlaySequence"/>): a
/// playback tempo multiplier on top of the source's own tempo changes, pause, seek, and live lane controls.
/// <para>Why it exists: the brief asks for one playback path for supplied scores and imported music, keeping the
/// source's timing and tempo map apart from the player's choices (tempo multiplier, mutes, instrument overrides).</para>
/// <para>What a change must preserve: the notes are sorted by start (stably: equal starts keep their order) and the
/// controls by time, because playback feeds them in that order; a written score becomes a sequence note for note
/// (<see cref="FromScore"/>) so it plays exactly as before.</para>
/// </summary>
public sealed partial class Sequence
{
    /// <summary>The largest <see cref="SequenceNote.Gain"/> a note may carry (+12 dB), so a wrong control cannot blast.</summary>
    public const float MaxNoteGain = 4f;

    /// <summary>The tempo assumed where a source gives none, BPM (the MIDI default).</summary>
    public const double DefaultBeatsPerMinute = 120;

    /// <summary>
    /// Builds a sequence, sorting <paramref name="notes"/> by start and <paramref name="controls"/> by time (both stably),
    /// and refuses values it cannot play: a lane index out of range, a negative start or time, a negative length, a pitch outside 0–127, a velocity outside 0–1, a pan outside ±1, a gain outside 0–<see cref="MaxNoteGain"/>,
    /// a <see cref="NoteShape"/> outside its ranges (<see cref="NoteShape.Problem"/>; synth 0.6), non-finite numbers, or a
    /// tempo map that does not start at 0 or does not move forward.
    /// </summary>
    public Sequence(string name, IReadOnlyList<SequenceLane> lanes, IEnumerable<SequenceNote> notes, IEnumerable<SequenceControl> controls, IEnumerable<TempoPoint> tempo, TimeSpan duration, IEnumerable<SketchMarker>? markers = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(lanes);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(controls);
        ArgumentNullException.ThrowIfNull(tempo);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        Name = name;
        Lanes = Array.AsReadOnly(lanes.ToArray());
        var laneCount = Lanes.Count;
        var sorted = notes.Select((n, i) => (n, i)).OrderBy(x => x.n.StartSeconds).ThenBy(x => x.i).Select(x => x.n).ToArray();
        foreach (var n in sorted)
        {
            if ((uint)n.Lane >= (uint)laneCount) throw new ArgumentException($"note at {n.StartSeconds:0.###} s names lane {n.Lane}; there are {laneCount}", nameof(notes));
            if (!(n.StartSeconds >= 0) || !double.IsFinite(n.StartSeconds)) throw new ArgumentException($"note start {n.StartSeconds} is not a time", nameof(notes));
            if (!(n.LengthSeconds >= 0) || !double.IsFinite(n.LengthSeconds)) throw new ArgumentException($"note at {n.StartSeconds:0.###} s has length {n.LengthSeconds}", nameof(notes));
            if (n.MidiNote is < 0 or > 127) throw new ArgumentException($"note at {n.StartSeconds:0.###} s has pitch {n.MidiNote}", nameof(notes));
            if (!(n.Velocity is >= 0f and <= 1f)) throw new ArgumentException($"note at {n.StartSeconds:0.###} s has velocity {n.Velocity}", nameof(notes));
            if (!(n.Pan is >= -1f and <= 1f)) throw new ArgumentException($"note at {n.StartSeconds:0.###} s has pan {n.Pan}", nameof(notes));
            if (!(n.Gain is >= 0f and <= MaxNoteGain)) throw new ArgumentException($"note at {n.StartSeconds:0.###} s has gain {n.Gain}", nameof(notes));
            if (n.Shape?.Problem() is { } shapeProblem) throw new ArgumentException($"note at {n.StartSeconds:0.###} s {shapeProblem}", nameof(notes));
        }

        Notes = Array.AsReadOnly(sorted);
        var sortedControls = controls.Select((c, i) => (c, i)).OrderBy(x => x.c.TimeSeconds).ThenBy(x => x.i).Select(x => x.c).ToArray();
        foreach (var c in sortedControls)
        {
            if ((uint)c.Lane >= (uint)laneCount) throw new ArgumentException($"control at {c.TimeSeconds:0.###} s names lane {c.Lane}", nameof(controls));
            if (!(c.TimeSeconds >= 0) || !double.IsFinite(c.TimeSeconds) || !float.IsFinite(c.Value)) throw new ArgumentException($"control at {c.TimeSeconds} has value {c.Value}", nameof(controls));
        }

        Controls = Array.AsReadOnly(sortedControls);
        var map = tempo.ToArray();
        if (map.Length == 0) map = [new TempoPoint(0, 0, DefaultBeatsPerMinute)];
        if (map[0].Seconds != 0 || map[0].Beat != 0) throw new ArgumentException("the tempo map must start at 0 s, beat 0", nameof(tempo));
        for (var i = 0; i < map.Length; i++)
        {
            if (!(map[i].BeatsPerMinute > 0) || !double.IsFinite(map[i].BeatsPerMinute)) throw new ArgumentException($"tempo {map[i].BeatsPerMinute} BPM", nameof(tempo));
            if (i > 0 && !(map[i].Seconds > map[i - 1].Seconds && map[i].Beat > map[i - 1].Beat)) throw new ArgumentException("the tempo map must move forward", nameof(tempo));
        }

        Tempo = Array.AsReadOnly(map);
        Duration = duration;
        Markers = Array.AsReadOnly((markers ?? []).OrderBy(m => m.At).ToArray());
    }

    /// <summary>What a player shows (a title, a file name).</summary>
    public string Name { get; }

    /// <summary>The lanes, indexed by <see cref="SequenceNote.Lane"/>.</summary>
    public IReadOnlyList<SequenceLane> Lanes { get; }

    /// <summary>The notes, sorted by start (stably).</summary>
    public IReadOnlyList<SequenceNote> Notes { get; }

    /// <summary>The level and pitch controls, sorted by time (stably).</summary>
    public IReadOnlyList<SequenceControl> Controls { get; }

    /// <summary>The source's tempo map (at least one point, at 0 s and beat 0).</summary>
    public IReadOnlyList<TempoPoint> Tempo { get; }

    /// <summary>How long the music lasts at its own tempo, release tails included.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Named points (sections, rehearsal marks), sorted.</summary>
    public IReadOnlyList<SketchMarker> Markers { get; }

    /// <summary>The source tempo at <paramref name="seconds"/> (source time), BPM.</summary>
    public double BeatsPerMinuteAt(double seconds) => Tempo[PointAt(seconds)].BeatsPerMinute;

    /// <summary>The beat (quarter notes from the start, fractional) at <paramref name="seconds"/> of source time.</summary>
    public double BeatAt(double seconds)
    {
        var p = Tempo[PointAt(seconds)];
        return p.Beat + (seconds - p.Seconds) * p.BeatsPerMinute / 60.0;
    }

    /// <summary>The source time of <paramref name="beat"/>, seconds.</summary>
    public double SecondsAtBeat(double beat)
    {
        var i = Tempo.Count - 1;
        while (i > 0 && Tempo[i].Beat > beat) i--;
        var p = Tempo[i];
        return p.Seconds + (beat - p.Beat) * 60.0 / p.BeatsPerMinute;
    }

    /// <summary>The source time of the first whole beat at or after <paramref name="seconds"/>.</summary>
    public double NextBeatSeconds(double seconds)
    {
        var beat = Math.Ceiling(BeatAt(seconds) - 1e-9);
        return SecondsAtBeat(beat);
    }

    private int PointAt(double seconds)
    {
        var i = Tempo.Count - 1;
        while (i > 0 && Tempo[i].Seconds > seconds) i--;
        return i;
    }

    /// <summary>
    /// A written score as a sequence, note for note: one lane per part used (named after the part, on the instrument its
    /// first note uses), every note keeping its part, instrument, velocity, pan and shape, gain 1, no controls. The tempo
    /// map (the beat grid tempo changes land on, and the source tempo reported) is <paramref name="beatsPerMinute"/> as a
    /// constant tempo when given; else the score's own (<see cref="SketchScore.Tempo"/>, which SketchWriter records;
    /// BRIEF-2); else the default 120 BPM, which is only a grid. The map changes no note's time. The score's meters
    /// (<see cref="SketchScore.Meters"/>) become the sequence's (none: 4/4 assumed), with whether they are assumed; with
    /// <paramref name="beatsPerMinute"/> each meter is moved to the beat of that constant tempo at the same second as in the
    /// score's own map (the meters were written in the score's beats), so a bar change stays where the music has it.
    /// </summary>
    public static Sequence FromScore(SketchScore score, double? beatsPerMinute = null)
    {
        ArgumentNullException.ThrowIfNull(score);
        var parts = new List<SketchPart>();
        var instruments = new List<SketchInstrument>();
        var notes = new SequenceNote[score.Notes.Count];
        for (var i = 0; i < notes.Length; i++)
        {
            var n = score.Notes[i];
            var lane = parts.IndexOf(n.Part);
            if (lane < 0)
            {
                lane = parts.Count;
                parts.Add(n.Part);
                instruments.Add(n.Instrument);
            }

            notes[i] = new SequenceNote(n.Start.TotalSeconds, n.Length.TotalSeconds, lane, n.MidiNote, n.Velocity, n.Pan, n.Instrument) { Shape = n.Shape, Part = n.Part };
        }

        var lanes = parts.Select((p, i) => new SequenceLane(p.ToString(), instruments[i], p, Percussion: p == SketchPart.Drums)).ToArray();
        IReadOnlyList<TempoPoint> written = score.Tempo ?? [new TempoPoint(0, 0, DefaultBeatsPerMinute)];
        IReadOnlyList<TempoPoint> tempo = beatsPerMinute is { } bpm ? [new TempoPoint(0, 0, bpm)] : written;
        IReadOnlyList<MeterPoint> meters = score.Meters ?? [];
        if (beatsPerMinute is { } constant && meters.Count > 0)
        {
            // A meter's beat is in the score's own map: its second there, in the constant tempo's beats (rounded to a
            // micro-beat, so a meter written on a beat stays on one).
            meters = [.. meters.Select(m => m with { Beat = Math.Round(SecondsAtBeat(written, m.Beat) * constant / 60.0, 6) })];
        }

        return new Sequence(score.Name, lanes, notes, [], tempo, score.Duration, score.Markers) { Meters = meters, MeterIsAssumed = score.MeterIsAssumed };
    }

    /// <summary>The second at quarter-note <paramref name="beat"/> of the tempo map <paramref name="tempo"/> (points in order, the first at 0).</summary>
    private static double SecondsAtBeat(IReadOnlyList<TempoPoint> tempo, double beat)
    {
        var i = 0;
        while (i + 1 < tempo.Count && tempo[i + 1].Beat <= beat) i++;
        return tempo[i].Seconds + (beat - tempo[i].Beat) * 60.0 / tempo[i].BeatsPerMinute;
    }
}
