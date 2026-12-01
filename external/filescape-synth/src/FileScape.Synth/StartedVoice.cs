namespace FileScape.Synth;

/// <summary>
/// One voice the engine started (the note tap, <see cref="SynthEngine.CopyStartedVoices(Span{StartedVoice}, ref long)"/>):
/// the frame it started on, its pitch, how long it was to be held, the bus it plays on, its gain and its sequence lane.
/// <para>Why it exists: a display shows what is actually scheduled, including a generator's adaptive music, which has no
/// fixed score to read (synth 0.6, VIS). It is recorded on the render thread as each voice starts; a written note may start
/// several voices (an instrument's layers), and a stolen-for or dropped note is recorded only if it got a voice.</para>
/// <para>What a change must preserve: a plain value (no reference), so recording it allocates nothing.</para>
/// </summary>
/// <param name="Frame">The frame the voice starts on (the engine's render clock, <see cref="SynthEngine.FramesRendered"/>).</param>
/// <param name="Hz">Its starting pitch, Hz (after a sequence lane's bend; 0 for unpitched noise).</param>
/// <param name="HoldSeconds">How long it is held before its release, seconds (0: a struck sound that decays on its own).</param>
/// <param name="Bus">The bus it plays on (the effects bus for sequences and scores; a generator's own groups).</param>
/// <param name="Gain">Its gain at the start, linear (the instrument's level × velocity × the note's and lane's gains).</param>
/// <param name="Lane">The <see cref="Scores.Sequence"/> lane it belongs to, or −1 for a voice that is not a sequence's.</param>
public readonly record struct StartedVoice(long Frame, float Hz, float HoldSeconds, int Bus, float Gain, int Lane);
