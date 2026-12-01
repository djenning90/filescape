namespace FileScape.Synth.Scores;

/// <summary>
/// A time signature from a point of the music on (<see cref="Sequence.Meters"/>, <see cref="SketchScore.Meters"/>): where
/// it starts, in quarter notes from the start (the tempo map's beats), and its numerator and denominator.
/// </summary>
/// <param name="Beat">Where it starts, quarter notes from the start (MIDI: ticks / ticks per quarter).</param>
/// <param name="Numerator">Beats in a bar (the 3 of 3/4), 1 or more.</param>
/// <param name="Denominator">The beat's note value (4: a quarter, 8: an eighth), 1 or more.</param>
public readonly record struct MeterPoint(double Beat, int Numerator, int Denominator)
{
    /// <summary>A bar's length, quarter notes (3/4: 3; 6/8: 3; 7/8: 3.5).</summary>
    public double BarQuarters => Numerator * 4.0 / Denominator;

    /// <summary>A beat's length (the denominator's note value), quarter notes (an eighth: 0.5).</summary>
    public double BeatQuarters => 4.0 / Denominator;
}

/// <summary>Where a position falls in the bars: bar and beat counted from 1, and how far into that beat (0 … 1).</summary>
/// <param name="Bar">The bar, from 1.</param>
/// <param name="Beat">The beat within the bar, from 1, in the meter's beat unit (6/8 has six).</param>
/// <param name="BeatFraction">How far into the beat, 0 (on it) … 1.</param>
public readonly record struct BarPosition(long Bar, int Beat, double BeatFraction);

/// <summary>One beat line of the bar grid in source time (<see cref="Sequence.BarLines"/>): a bar line when <see cref="IsBarStart"/>.</summary>
/// <param name="Seconds">Its source time, seconds.</param>
/// <param name="Beat">Its position in quarter notes from the start.</param>
/// <param name="Bar">The bar it is in, from 1.</param>
/// <param name="BeatInBar">Its beat within the bar, from 1 (the meter's beat unit).</param>
/// <param name="IsBarStart">Whether it is the bar's first beat (a bar line).</param>
public readonly record struct BarLine(double Seconds, double Beat, long Bar, int BeatInBar, bool IsBarStart);

/// <summary>
/// The bars and beats of a piece: its meters (<see cref="MeterPoint"/>) turned into bar numbers and beat lines. Before the
/// first meter, and in a piece with none, the music is in 4/4 (the MIDI default; <see cref="IsDefault"/> says none was
/// given). A meter change starts a new bar, even part-way through one, as a notation program counts it.
/// <para>Why it exists (synth 0.6, VIS): a piano roll draws bar and beat lines from the source's own meter and tempo maps,
/// for imported MIDI and written scores alike, and says when the meter is assumed. It was the player's own type
/// (BarBeatMap); the engine's <see cref="Sequence"/> now carries the meter, so any host can use it.</para>
/// <para>What a change must preserve: a position a hair before a line (floating point from ticks / ticks per quarter)
/// counts as on it (<see cref="Epsilon"/>); bars are numbered from 1; lookups allocate nothing.</para>
/// </summary>
public sealed class MeterMap
{
    /// <summary>How close to a bar or beat line a position counts as on it, quarter notes (far below a 1/256 note).</summary>
    private const double Epsilon = 1e-6;

    /// <summary>The meter assumed where a source gives none: 4/4 from the start.</summary>
    public static MeterPoint DefaultMeter { get; } = new(0, 4, 4);

    /// <summary>The map of a piece with no meter: 4/4 throughout (<see cref="IsDefault"/>).</summary>
    public static MeterMap Default { get; } = new([]);

    private readonly MeterPoint[] _meters;
    private readonly long[] _barAtMeter;

    /// <summary>
    /// The map of <paramref name="meters"/>: in order of <see cref="MeterPoint.Beat"/>, each later than the one before, with
    /// a numerator and denominator of 1 or more; none means 4/4 throughout. 4/4 is assumed before a first meter after 0.
    /// </summary>
    /// <exception cref="ArgumentException">A meter breaks those rules (<see cref="Problem"/>).</exception>
    public MeterMap(IReadOnlyList<MeterPoint> meters)
    {
        ArgumentNullException.ThrowIfNull(meters);
        if (Problem(meters) is { } problem) throw new ArgumentException($"the meters {problem}", nameof(meters));
        IsDefault = meters.Count == 0;
        var all = new List<MeterPoint>(meters.Count + 1);
        if (meters.Count == 0 || meters[0].Beat > 0) all.Add(DefaultMeter);
        all.AddRange(meters);
        _meters = [.. all];
        _barAtMeter = new long[_meters.Length];
        for (var i = 1; i < _meters.Length; i++)
        {
            var bars = (_meters[i].Beat - _meters[i - 1].Beat) / _meters[i - 1].BarQuarters;
            _barAtMeter[i] = _barAtMeter[i - 1] + (long)Math.Ceiling(bars - Epsilon); // a change mid-bar starts a new bar
        }
    }

    /// <summary>Why <paramref name="meters"/> cannot be a piece's meters, or null when they can.</summary>
    internal static string? Problem(IReadOnlyList<MeterPoint> meters)
    {
        for (var i = 0; i < meters.Count; i++)
        {
            var m = meters[i];
            if (!(m.Beat >= 0) || !double.IsFinite(m.Beat)) return $"have one at beat {m.Beat} (a beat 0 or later)";
            if (m.Numerator < 1 || m.Denominator < 1) return $"have {m.Numerator}/{m.Denominator} at beat {m.Beat} (1 or more each)";
            if (i > 0 && !(m.Beat > meters[i - 1].Beat)) return $"do not move forward at beat {m.Beat}";
        }

        return null;
    }

    /// <summary>True when the piece gave no meter, so 4/4 is assumed throughout (a display should say so).</summary>
    public bool IsDefault { get; }

    /// <summary>The meters in force, in order, the first at beat 0 (the assumed 4/4 included).</summary>
    public IReadOnlyList<MeterPoint> Meters => _meters;

    /// <summary>The index in <see cref="Meters"/> of the meter in force at <paramref name="beat"/> (quarter notes).</summary>
    public int MeterIndexAt(double beat)
    {
        var i = _meters.Length - 1;
        while (i > 0 && _meters[i].Beat > beat + Epsilon) i--;
        return i;
    }

    /// <summary>The bar (from 1) of the first bar that meter <paramref name="index"/> starts.</summary>
    public long FirstBarOfMeter(int index) => _barAtMeter[index] + 1;

    /// <summary>The bar, beat and fraction of the beat at <paramref name="beat"/> (quarter notes); before 0, bar 1 beat 1.</summary>
    public BarPosition BarAt(double beat)
    {
        if (!(beat > 0)) return new BarPosition(1, 1, 0);
        var i = MeterIndexAt(beat);
        var m = _meters[i];
        var inMeter = beat - m.Beat;
        var bars = (long)Math.Floor(inMeter / m.BarQuarters + Epsilon);
        var inBar = Math.Max(0, inMeter - bars * m.BarQuarters);
        var beats = inBar / m.BeatQuarters;
        var whole = Math.Clamp((int)Math.Floor(beats + Epsilon), 0, m.Numerator - 1);
        return new BarPosition(_barAtMeter[i] + bars + 1, whole + 1, Math.Clamp(beats - whole, 0, 1));
    }
}
