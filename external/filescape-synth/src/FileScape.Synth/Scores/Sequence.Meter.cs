namespace FileScape.Synth.Scores;

// The sequence's meter (synth 0.6, VIS/LIM): the source's time signatures in quarter-note beats, the bar map they give
// and the bar/beat lines between two source times, for a display's grid.
// Why it exists: the tempo map gave beats but no bars; an imported file's time signatures stopped at the import
// (ImportedSong) and a written score had none, so a piano roll could not draw bars from the music itself.
// What a change must preserve: the meter changes no note and no sample (playback never reads it); a sequence without
// meters says so (MeterIsDefault) so a display can label "4/4 assumed"; BarLines allocates only its enumerator.
public sealed partial class Sequence
{
    private readonly MeterMap _bars = MeterMap.Default;

    /// <summary>
    /// The source's time signatures, in order of <see cref="MeterPoint.Beat"/> (quarter notes, the tempo map's beats), each
    /// later than the one before; empty (the default) when the source gave none, and 4/4 is then assumed
    /// (<see cref="MeterIsDefault"/>). Imported MIDI fills it from the file's time signatures; a written score from
    /// <see cref="SketchScore.Meters"/> (<see cref="FromScore"/>). Optional, set once; playback never reads it.
    /// </summary>
    /// <exception cref="ArgumentException">A meter starts before beat 0 or at a non-finite beat, has a numerator or
    /// denominator below 1, or does not come after the one before.</exception>
    public IReadOnlyList<MeterPoint> Meters
    {
        get => _meters;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            var meters = value.ToArray();
            if (MeterMap.Problem(meters) is { } problem) throw new ArgumentException($"{Name}: the meters {problem}", nameof(Meters));
            _meters = Array.AsReadOnly(meters);
            _bars = meters.Length == 0 ? MeterMap.Default : new MeterMap(meters);
        }
    }

    private readonly IReadOnlyList<MeterPoint> _meters = [];

    /// <summary>
    /// True when the source gave no meter, so the bars are counted in an assumed 4/4 (a display should say so): no
    /// <see cref="Meters"/>, or meters that only restart the assumed 4/4 after a written score's gaps
    /// (<see cref="MeterIsAssumed"/>).
    /// </summary>
    public bool MeterIsDefault => _bars.IsDefault || MeterIsAssumed;

    /// <summary>
    /// True when <see cref="Meters"/> are an assumed 4/4 restarted at a written score's sections
    /// (<see cref="SketchScore.MeterIsAssumed"/>, carried by <see cref="FromScore"/>), not the source's own.
    /// </summary>
    public bool MeterIsAssumed { get; init; }

    /// <summary>The bars of the piece: its meters (or the assumed 4/4) as bar numbers (<see cref="MeterMap.BarAt"/>).</summary>
    public MeterMap Bars => _bars;

    /// <summary>The bar and beat at source second <paramref name="seconds"/> (through the tempo map and the meters).</summary>
    public BarPosition BarAt(double seconds) => _bars.BarAt(BeatAt(seconds));

    /// <summary>
    /// Every beat line from <paramref name="fromSeconds"/> to <paramref name="toSeconds"/> of source time (both included),
    /// in order: its time, beat, bar, beat in the bar (the meter's beat unit: 6/8 has six) and whether it starts a bar. For
    /// a display's grid; allocates only the enumerator; each line costs a step, the first a search.
    /// </summary>
    public IEnumerable<BarLine> BarLines(double fromSeconds, double toSeconds)
    {
        if (!(toSeconds >= fromSeconds) || !double.IsFinite(fromSeconds) || !double.IsFinite(toSeconds)) yield break;
        const double epsilon = 1e-6; // as MeterMap's: a line a hair before the window's edge (floating point) counts as in it
        var meters = _bars.Meters;
        var fromBeat = BeatAt(Math.Max(0, fromSeconds));
        var toBeat = BeatAt(Math.Max(0, toSeconds));
        var i = _bars.MeterIndexAt(fromBeat);
        var k = (long)Math.Ceiling((fromBeat - meters[i].Beat) / meters[i].BeatQuarters - epsilon);
        var bar = _bars.FirstBarOfMeter(i);
        var tempo = 0; // the tempo point in force, advanced as the beats increase
        while (true)
        {
            var m = meters[i];
            var beat = m.Beat + k * m.BeatQuarters;
            if (i + 1 < meters.Count && beat >= meters[i + 1].Beat - epsilon)
            {
                i++; // the next meter starts a new bar at its own beat
                k = 0;
                bar = _bars.FirstBarOfMeter(i);
                continue;
            }

            if (beat > toBeat + epsilon) yield break;
            while (tempo + 1 < Tempo.Count && Tempo[tempo + 1].Beat <= beat) tempo++;
            var p = Tempo[tempo];
            var seconds = p.Seconds + (beat - p.Beat) * 60.0 / p.BeatsPerMinute;
            var inBar = (int)(k % m.Numerator);
            yield return new BarLine(seconds, beat, bar + k / m.Numerator, inBar + 1, inBar == 0);
            k++;
        }
    }
}
