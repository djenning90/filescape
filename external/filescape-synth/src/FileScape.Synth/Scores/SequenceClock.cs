namespace FileScape.Synth.Scores;

/// <summary>
/// What the sequence transport was doing at one rendered frame (<see cref="SynthEngine.SequenceClockAt"/>): the source
/// time it was at, its state and the playback tempo multiplier in force.
/// <para>Why it exists: a display (a piano roll's playhead) follows what is heard, which is frames already rendered and
/// queued in a host's output, not the render cursor. Each frame maps back to the source time the transport had reached
/// there, across tempo changes, pauses and seeks (synth 0.6, VIS).</para>
/// <para>What a change must preserve: it is the value <see cref="SynthEngine.SequencePosition"/>,
/// <see cref="SynthEngine.SequenceState"/> and the multiplier in force gave when the render cursor was at that frame.</para>
/// </summary>
/// <param name="Source">The source time at the frame (its own tempo map; negative while a delayed start waits; the
/// duration once finished; the resume point while paused or stopped).</param>
/// <param name="State">The transport's state at the frame.</param>
/// <param name="Multiplier">The playback tempo multiplier in force at the frame (1: as written).</param>
public readonly record struct SequenceClockSample(TimeSpan Source, SequenceState State, float Multiplier);
