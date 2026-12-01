namespace FileScape.Synth.Scores;

/// <summary>
/// Note values in sixteenths, the unit <see cref="SketchWriter"/> places notes in: plain values (<see cref="Whole"/> 16 …
/// <see cref="SixtyFourth"/> 0.25), dotted and double-dotted values, and tuplets. A sixteenth is a convenience unit, not
/// a grid: any fraction works, so these only name the common ones.
/// <para>Examples: <c>w.Note(part, inst, NoteValue.Dotted(NoteValue.Quarter), NoteValue.Eighth, …)</c> starts a note
/// after a dotted quarter; an eighth-note triplet is <c>NoteValue.Tuplet(NoteValue.Eighth, 3, 2)</c> (three in the time
/// of two: 4/3 sixteenths each); a quintuplet of sixteenths in a quarter is <c>Tuplet(Sixteenth, 5, 4)</c>.</para>
/// <para>Why it exists (synth 0.6, LIM): the brief asks for 32nd notes, tuplets and dotted notes through a clear public
/// API; the writer always accepted fractional sixteenths, but nothing said so. What a change must preserve: the values
/// are exact binary fractions where the note value is (a 32nd is exactly 0.5), so positions add up without drift.</para>
/// </summary>
public static class NoteValue
{
    /// <summary>A whole note (semibreve), sixteenths.</summary>
    public const double Whole = 16;

    /// <summary>A half note (minim), sixteenths.</summary>
    public const double Half = 8;

    /// <summary>A quarter note (crotchet), sixteenths: one beat of the tempo.</summary>
    public const double Quarter = 4;

    /// <summary>An eighth note (quaver), sixteenths.</summary>
    public const double Eighth = 2;

    /// <summary>A sixteenth note (semiquaver).</summary>
    public const double Sixteenth = 1;

    /// <summary>A 32nd note (demisemiquaver), sixteenths.</summary>
    public const double ThirtySecond = 0.5;

    /// <summary>A 64th note (hemidemisemiquaver), sixteenths.</summary>
    public const double SixtyFourth = 0.25;

    /// <summary><paramref name="value"/> dotted: half as long again (a dotted quarter is 6 sixteenths).</summary>
    public static double Dotted(double value) => value * 1.5;

    /// <summary><paramref name="value"/> double-dotted: three quarters as long again (a double-dotted quarter is 7 sixteenths).</summary>
    public static double DoubleDotted(double value) => value * 1.75;

    /// <summary>
    /// One note of a tuplet: <paramref name="count"/> notes of <paramref name="value"/> played in the time of
    /// <paramref name="inTimeOf"/> (an eighth triplet: <c>Tuplet(Eighth, 3, 2)</c>, 4/3 sixteenths; a quintuplet of
    /// sixteenths: <c>Tuplet(Sixteenth, 5, 4)</c>, 0.8).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> or <paramref name="inTimeOf"/> is below 1.</exception>
    public static double Tuplet(double value, int count, int inTimeOf)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(inTimeOf, 1);
        return value * inTimeOf / count;
    }
}
