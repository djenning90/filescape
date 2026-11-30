namespace FileScape.Synth;

/// <summary>
/// Durations from computed seconds, for the synth's own arithmetic: an internal copy of FileScape.Core.Units'
/// <c>Durations.FromSeconds</c>, so the library needs nothing from FileScape.
/// <para>What a change must preserve: the arithmetic exactly (round to the nearest 100 ns tick). Sketch note times are
/// rounded through it, so a different rounding moves notes by a tick and changes the samples.</para>
/// </summary>
internal static class Durations
{
    /// <summary>
    /// A duration from seconds, rounded to the nearest tick. TimeSpan.FromSeconds truncates (1/60 s becomes 166,666
    /// ticks), and the deficit accumulates in computed values.
    /// </summary>
    public static TimeSpan FromSeconds(double seconds) => TimeSpan.FromTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond));
}

/// <summary>Explicit duration helpers at math boundaries: an internal copy of FileScape.Core.Units' <c>DurationExtensions</c> (same arithmetic).</summary>
internal static class DurationExtensions
{
    /// <summary>The duration in seconds as a float, for inner-loop arithmetic whose names then say "Seconds".</summary>
    public static float ToSecondsF(this TimeSpan duration) => (float)duration.TotalSeconds;
}
