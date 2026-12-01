namespace FileScape.Synth.Scores;

/// <summary>
/// Where an engine's sequence transport is (<see cref="SynthEngine.SequenceState"/>): what <see cref="SynthEngine.PlaySequence"/>,
/// <see cref="SynthEngine.PauseSequence"/>, <see cref="SynthEngine.ResumeSequence"/>, <see cref="SynthEngine.StopSequence"/> and
/// <see cref="SynthEngine.SeekSequence"/> leave it in.
/// </summary>
public enum SequenceState
{
    /// <summary>No sequence, or stopped (the position is back at the start; <see cref="SynthEngine.ResumeSequence"/> plays from it).</summary>
    Stopped,

    /// <summary>Playing (or waiting for a delayed start).</summary>
    Playing,

    /// <summary>Paused at <see cref="SynthEngine.SequencePosition"/> (also after a seek while not playing).</summary>
    Paused,

    /// <summary>Played to its <see cref="Sequence.Duration"/>; its release tails may still sound.</summary>
    Finished,
}

/// <summary>
/// The tempo of the sequence playing (<see cref="SynthEngine.SequenceTempo"/>), keeping the source's own tempo apart
/// from the player's multiplier: the source tempo map's BPM at the position, the multiplier in force there, a multiplier
/// waiting for its beat (and the source time of that beat), and the effective BPM a listener hears.
/// </summary>
/// <param name="SourceBeatsPerMinute">The source's written tempo at the position (its tempo map), BPM: a written score's
/// own when it carries one (<see cref="SketchScore.Tempo"/>), else 120 for a score.</param>
/// <param name="Multiplier">The playback tempo multiplier in force at the position (1: as written).</param>
/// <param name="PendingMultiplier">A multiplier that takes effect at <paramref name="PendingFrom"/>, or null.</param>
/// <param name="PendingFrom">The source time (a beat of the tempo map) the pending multiplier applies from, or null.</param>
public readonly record struct SequenceTempoInfo(double SourceBeatsPerMinute, float Multiplier, float? PendingMultiplier, TimeSpan? PendingFrom)
{
    /// <summary>The tempo a listener hears at the position: the source's times the multiplier in force, BPM.</summary>
    public double EffectiveBeatsPerMinute => SourceBeatsPerMinute * Multiplier;
}

/// <summary>
/// A lane's live state on the engine playing it (<see cref="SynthEngine.LaneState"/>): the player's controls (mute, solo,
/// level, instrument override, envelope override), whether it is heard, and the source's own level and pitch bend at the
/// render cursor.
/// </summary>
/// <param name="Muted">Muted by the player.</param>
/// <param name="Solo">Soloed by the player (while any lane is soloed, only soloed lanes are heard).</param>
/// <param name="Level">The player's level, linear 0 … <see cref="SynthEngine.MaxLaneLevel"/> (1: as the source wrote it).</param>
/// <param name="Instrument">The player's instrument override, or null for the source's instruments.</param>
/// <param name="Audible">Heard now: not muted, not left out by a solo, and the level above 0.</param>
/// <param name="ControlLevel">The lane's level from the source: its latest <see cref="SequenceControlKind.Level"/> (1 before any), which every note of the lane is multiplied by.</param>
/// <param name="BendSemitones">The source's latest pitch bend on the lane, semitones (0 before any).</param>
public readonly record struct SequenceLaneState(bool Muted, bool Solo, float Level, SketchInstrument? Instrument, bool Audible, float ControlLevel, float BendSemitones)
{
    /// <summary>The player's envelope override for the lane (<see cref="SynthEngine.SetLaneShape"/>; synth 0.6), or null.</summary>
    public NoteShape? Shape { get; init; }
}

/// <summary>
/// The player's settings for one lane, from the start of a playback (<see cref="SynthEngine.PlaySequence"/>'s lanes) or of
/// an offline render (<see cref="SequenceRenderOptions.Lanes"/>): the same controls as <see cref="SynthEngine.SetLaneMuted"/>,
/// <see cref="SynthEngine.SetLaneSolo"/>, <see cref="SynthEngine.SetLaneLevel"/>,
/// <see cref="SynthEngine.SetLaneInstrument"/> and <see cref="SynthEngine.SetLaneShape"/>, set before any note is queued, so an export can be the performance a
/// listener chose (the notes held across its start included).
/// </summary>
public sealed record SequenceLaneSettings
{
    /// <summary>Muted.</summary>
    public bool Muted { get; init; }

    /// <summary>Soloed.</summary>
    public bool Solo { get; init; }

    /// <summary>The level, linear 0 … <see cref="SynthEngine.MaxLaneLevel"/> (default 1).</summary>
    public float Level { get; init; } = 1f;

    /// <summary>An instrument override (not for a percussion lane), or null.</summary>
    public SketchInstrument? Instrument { get; init; }

    /// <summary>
    /// An envelope override for the lane's notes (<see cref="SynthEngine.SetLaneShape"/>; synth 0.6): over each note's own
    /// shape and the instrument's override, value by value (docs/envelopes.md). Null: none. Refused when outside its ranges.
    /// </summary>
    public NoteShape? Shape { get; init; }
}

/// <summary>
/// What <see cref="SynthEngine.RenderSequence"/> renders: the export of a performance. Every value is what a live engine
/// would be given (in the order documented there), so the export is the live playback's samples.
/// <para>What a change must preserve: the defaults are an engine's defaults (seed 72, 44.1 kHz, 40 voices, master 0.8,
/// reverb 1, brightness 1, every layer 1, tempo 1, every aurora feature on, no envelope override, the engine's default
/// voicing: <see cref="SynthEngine.DefaultVoicing"/>, Expressive; Classic renders the 0.5 sound), so an export with no
/// options is the music as a live engine plays it.</para>
/// </summary>
public sealed record SequenceRenderOptions
{
    /// <summary>The playback tempo multiplier (<see cref="SynthEngine.TempoScale"/>), applied from the start.</summary>
    public float TempoScale { get; init; } = 1f;

    /// <summary>Per-lane settings, by lane index (fewer than the lanes: the rest as written), or null; in place before the notes held across <see cref="From"/> are chased.</summary>
    public IReadOnlyList<SequenceLaneSettings>? Lanes { get; init; }

    /// <summary>Where in the source to start (source time).</summary>
    public TimeSpan From { get; init; }

    /// <summary>How much output to render, real time; null renders to the sequence's end (its tails included) at the tempo.</summary>
    public TimeSpan? Length { get; init; }

    /// <summary>The engine's seed (the noise of drums and breath).</summary>
    public int Seed { get; init; } = 72;

    /// <summary>The output rate, frames per second.</summary>
    public int SampleRateHz { get; init; } = SynthEngine.DefaultSampleRateHz;

    /// <summary>The voice pool (<see cref="SynthEngine.VoiceCount"/>), 1 … <see cref="SynthEngine.MaxVoiceLimit"/>.</summary>
    public int MaxVoices { get; init; } = SynthEngine.MaxVoices;

    /// <summary>The master volume, 0..1 (<see cref="SynthEngine.SetMasterVolume"/>).</summary>
    public float MasterVolume { get; init; } = 0.8f;

    /// <summary>The reverb's return (<see cref="SynthEngine.ReverbLevel"/>).</summary>
    public float ReverbLevel { get; init; } = 1f;

    /// <summary>The output's brightness (<see cref="SynthEngine.Brightness"/>).</summary>
    public float Brightness { get; init; } = 1f;

    /// <summary>Layer levels (<see cref="SynthEngine.SetLayerLevel"/>); a layer not named stays at 1. Null: all at 1.</summary>
    public IReadOnlyDictionary<MusicLayer, float>? LayerLevels { get; init; }

    /// <summary>The aurora features switched off (<see cref="SynthEngine.AuroraFeaturesOff"/>); default none (the sound as written).</summary>
    public AuroraFeatures AuroraFeaturesOff { get; init; }

    /// <summary>
    /// Instrument envelope overrides (<see cref="SynthEngine.SetInstrumentShape"/>; synth 0.6), set before the play, so an
    /// export has the instruments a listener reshaped. Null or an instrument not named: its preset.
    /// </summary>
    public IReadOnlyDictionary<SketchInstrument, NoteShape>? InstrumentShapes { get; init; }

    /// <summary>How the instruments are voiced (<see cref="SynthEngine.Voicing"/>); default <see cref="SynthEngine.DefaultVoicing"/> (Expressive); <see cref="InstrumentVoicing.Classic"/> renders the 0.5 sound.</summary>
    public InstrumentVoicing Voicing { get; init; } = SynthEngine.DefaultVoicing;
}

/// <summary>
/// What the voice pool lost during an offline render (<see cref="SynthEngine.RenderSequence(Sequence, SequenceRenderOptions?, out SequenceRenderDiagnostics)"/>):
/// the pool's size, the notes that took over a sounding voice (a cut tail) and the notes that found no voice at all (not
/// heard). Both counts at 0 mean the pool held the music.
/// What a change must preserve: the counts are the render engine's own <see cref="SynthEngine.VoicesStolen"/> and
/// <see cref="SynthEngine.NotesDropped"/> at the end of the render; reporting them never changes a sample.
/// </summary>
/// <param name="Voices">The voice pool the render used.</param>
/// <param name="VoicesStolen">Notes that took over a sounding voice (its tail cut, ≈ 3 ms fade).</param>
/// <param name="NotesDropped">Notes that found no voice and were not played.</param>
public readonly record struct SequenceRenderDiagnostics(int Voices, long VoicesStolen, long NotesDropped);
