using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Core.Units;
using FileScape.Synth;
using FileScape.Synth.Compositions;
using FileScape.Synth.Godot;
using FileScape.Synth.Scores;

namespace FileScape.App.Planets;

/// <summary>
/// The Planets experience's sound: FileScape's face of the synth's Godot playback node. <see cref="SynthPlayer"/>
/// (vendored from FileScape Synth, <c>external/filescape-synth/godot/SynthPlayer.cs</c>) owns the playback itself: an
/// <see cref="Godot.AudioStreamGenerator"/> fed from its own audio thread (FOLLOW-2, 2026-11-17), the startup headroom,
/// the instant player mute, the diagnostics and the optional output recording, with the policy constants FileScape tuned
/// (4 ms, 0.05/0.2/8 s, 0.5 s, 512 frames, +5/−80 dB, the 0.2 duck, MMCSS on Windows, the 200 ms join). This class adds
/// only FileScape's meaning: worlds named by <see cref="PlanetTheme"/> and <see cref="WorldCharacter"/> through
/// <see cref="WorldMusic"/>, the game's minimum dwell (AD-79), the instrument voicing (AD-105, <see cref="SetVoicing"/>), the
/// thread's name, the FILESCAPE_AUDIO_RECORD and FILESCAPE_MUSIC_VOICING variables, the
/// probes' snapshots (<see cref="MusicState"/>, <see cref="HubMusic"/>, <see cref="ChimeCount"/>) and the launch's
/// beat-aligned wind-up (<see cref="AlignToSixteenth"/>).
/// <para>
/// Why it exists: the API PlanetWorld, Main.Sound and the probes call (and the JSON field names the state file and the
/// probes parse) stayed what they were before the synth's extraction (FileScape 3ea5e63), while the playback adapter is
/// shared with the synth's playground. A change to playback belongs upstream in <see cref="SynthPlayer"/>.
/// </para>
/// <para>
/// Threading: every synth call goes through the base's audio lock (<see cref="SynthPlayer.Do(System.Action{SkySynth})"/>
/// and <see cref="SynthPlayer.Read{T}(System.Func{SkySynth, T})"/>); the per-frame ones pass their argument as state to a
/// static lambda, so nothing allocates per frame. Call everything from the main thread.
/// </para>
/// <para>
/// Cost: ≈ 735 frames per 60 Hz frame. The synth renders 1 s of its busiest world (the underglow inside a project, drums
/// and flight arpeggio) with six effects in ≈ 26 ms (Debug build, SkySynthTests, 2026-11-14), so ≈ 0.45 ms per frame,
/// plus one span push; each AD-52 arrangement (2026-11-15) with a flight build, a fall, the edge warning and six effects
/// in 26–27 ms.
/// </para>
/// </summary>
public partial class SkyAudio : SynthPlayer
{
    /// <summary>The shortest wind-up <see cref="AlignToSixteenth"/> returns, seconds, whatever the grid says.</summary>
    private const float ShortestAlignedWindUpSeconds = 0.1f;

    private readonly SkySynth _synth;

    /// <summary>A synth with seed 1 starting in the Hearth theme (Godot needs a parameterless constructor).</summary>
    public SkyAudio()
        : this(seed: 1, PlanetTheme.Hearth)
    {
    }

    /// <summary>A synth seeded with <paramref name="seed"/> that starts at the hub in <paramref name="theme"/>.</summary>
    public SkyAudio(int seed, PlanetTheme theme)
        // AD-79: the game holds a world change until the music playing has sounded its first phrase (quick hops hear
        // phrases, not fragments); offline renders and the synth's tests keep the immediate change unless they ask.
        // The synth's default 44 100 Hz is the generator's mix rate (SynthPlayer.MixRateHz); Godot resamples to the device.
        : this(new SkySynth(seed, WorldMusic.PaletteOf(theme), SkySynth.DefaultSampleRateHz) { MinimumDwell = WorldMusic.GameMinimumDwell })
    {
    }

    private SkyAudio(SkySynth synth)
        : base(synth)
    {
        _synth = synth;
        ThreadName = "FileScape audio";
        // FOLLOW-2 diagnostics (probes only): record what the audio server mixed to this .wav, for up to
        // FILESCAPE_AUDIO_RECORD_SECONDS (the player clamps it to 1–600; 60 by default).
        var record = System.Environment.GetEnvironmentVariable("FILESCAPE_AUDIO_RECORD");
        if (!string.IsNullOrEmpty(record)) RecordPath = record;
        if (int.TryParse(System.Environment.GetEnvironmentVariable("FILESCAPE_AUDIO_RECORD_SECONDS"), out var seconds)) MaxRecordSeconds = seconds;
        // FSND-3 recordings (probes only): FILESCAPE_MUSIC_VOICING=classic|expressive plays that voicing whatever the
        // preference says, from the very first notes (set here, before _Ready primes the output). It lives only in the
        // audio: the preferences, the Settings panel and any preferences file are never touched by it.
        _voicingOverride = MusicVoicings.FromKey(System.Environment.GetEnvironmentVariable("FILESCAPE_MUSIC_VOICING"));
        if (_voicingOverride is { } forced) synth.Voicing = forced;
    }

    /// <summary>The voicing FILESCAPE_MUSIC_VOICING forces for this run (null: the preference decides).</summary>
    private readonly InstrumentVoicing? _voicingOverride;

    /// <summary>The synth itself (render cursor, key, voices), for diagnostics and probes (read without the lock: counters only).</summary>
    public SkySynth Synth => _synth;

    // Since synth 0.5 the playback node (SynthPlayer) hands out the general engine (SynthEngine); FileScape's synth is
    // the bank's SkySynth. These typed forms of the node's Do and Read keep every call below on SkySynth and still go
    // through the node's audio lock; the state travels in a value tuple and the lambdas are static, so a per-frame call
    // allocates nothing (as before). They call the base explicitly: inside this class an unqualified Do would
    // resolve to these overloads again.
    private void Do(Action<SkySynth> call) => base.Do(call, static (e, c) => c((SkySynth)e));

    private void Do<TState>(TState state, Action<SkySynth, TState> call) => base.Do((state, call), static (e, x) => x.call((SkySynth)e, x.state));

    private T Read<T>(Func<SkySynth, T> read) => base.Read(read, static (e, r) => r((SkySynth)e));

    private T Read<TState, T>(TState state, Func<SkySynth, TState, T> read) => base.Read((state, read), static (e, x) => x.read((SkySynth)e, x.state));

    /// <summary>Bell flowers rung since start (probes).</summary>
    public int ChimeCount { get; private set; }

    /// <summary>
    /// A duration near <paramref name="seconds"/> (within <paramref name="maxShiftSeconds"/>) that ends on the sixteenth-note
    /// grid of the music playing then, at its own tempo (94–132 BPM: a sixteenth is 0.16–0.11 s), so a launch released after
    /// it lands on the beat (research E6). Measured in synth time, which is the time the release sound is rendered at
    /// (<see cref="SkySynth.AlignToGrid"/>).
    /// </summary>
    public float AlignToSixteenth(float seconds, float maxShiftSeconds)
    {
        var aligned = Read((seconds, maxShiftSeconds), static (s, a) => s.AlignToGrid(Durations.FromSeconds(a.seconds), Durations.FromSeconds(a.maxShiftSeconds)));
        return MathF.Max(ShortestAlignedWindUpSeconds, aligned.ToSecondsF());
    }

    // ---------------------------------------------------------------- music

    /// <summary>
    /// The music of a world, on every arrival: its theme (key), its character (hub, Windows volume, WSL distribution,
    /// repository, or a folder's depth band) and how many times this folder has been arrived at this session (1 on the
    /// first). The new world starts on the next beat at its own tempo; hops and returns stay musical (see
    /// <see cref="SkySynth.SetWorld(MusicPlace)"/>; the place is <see cref="WorldMusic.PlaceOf"/>).
    /// </summary>
    public void SetWorld(PlanetTheme theme, WorldCharacter character, int visits) =>
        Do(WorldMusic.PlaceOf(theme, character, visits), static (s, place) => s.SetWorld(place));

    /// <summary>
    /// What the player is doing, for the music (AD-79): on a world, on the overlook (and at its telescope), or in the
    /// overview; <paramref name="visits"/> counts how often this experience has begun at this place (1 the first time).
    /// The change is heard on the next beat; back to the world, its music resumes where it was (<see cref="SkySynth.SetExperience"/>).
    /// </summary>
    public void SetExperience(MusicExperience experience, int visits) => Do((experience, visits), static (s, a) => s.SetExperience(a.experience, a.visits));

    /// <summary>
    /// The Starter Sky's music (AD-95, PLANET-170: Settings → Music, <see cref="Core.Interaction.Preferences.StarterMusic"/>):
    /// heard on the next beat while the hub's music plays, otherwise the next time it begins (<see cref="SkySynth.SetHubTheme"/>).
    /// </summary>
    public void SetHubTheme(StarterTheme theme) => Do(theme, static (s, t) => s.SetHubTheme(t));

    /// <summary>
    /// How the instruments are voiced (AD-105, <see cref="Core.Interaction.Preferences.MusicVoicing"/>: Settings → Music):
    /// applies from the next notes queued (<see cref="SynthEngine.Voicing"/>); notes already sounding finish as they began.
    /// FILESCAPE_MUSIC_VOICING, when set for a probe, wins over <paramref name="voicing"/>.
    /// </summary>
    public void SetVoicing(InstrumentVoicing voicing) => Do(_voicingOverride ?? voicing, static (s, v) => s.Voicing = v);

    /// <summary>The voicing the synth plays now (probes and recordings log it).</summary>
    public InstrumentVoicing Voicing => Read(static s => s.Voicing);

    /// <summary>The Starter Sky's music as chosen, and the written piece sounding now (null when generated), for probes.</summary>
    public (StarterTheme Chosen, string? PlayingPiece) HubMusic() => Read(static s => (s.HubTheme, s.PlayingPieceName));

    /// <summary>The synth's minimum dwell, seconds (AD-79: the game's 3.5 s), for probes.</summary>
    public double MinimumDwellSeconds => Read(static s => s.MinimumDwell.TotalSeconds);

    /// <summary>A consistent snapshot of the music's state (AD-79 probes), taken under the audio lock.</summary>
    public (MusicExperience Experience, MusicIdentity Identity, MusicIdentity Playing, bool Held, double PlayingForSeconds, int Bar, int Variation, int Root, string Mode, int Voices, int MusicVoices) MusicState() =>
        Read(static s =>
        {
            var key = s.PlayingKey; // the key sounding, not a held change's
            return (s.Experience, s.Identity, s.PlayingIdentity, s.ChangeHeld, s.PlayingFor.TotalSeconds, s.PlayingBar, s.PieceVariation, key.RootMidiNote, key.Mode, s.ActiveVoices, s.ActiveMusicVoices);
        });

    /// <summary>
    /// Changes the key to a planet theme's palette and keeps the current place and its score (see <see cref="SetWorld"/>).
    /// Before the extraction this re-derived the score from the world's character; FileScape never names another score, so
    /// both answer the same here.
    /// </summary>
    public void SetTheme(PlanetTheme theme) => Do(WorldMusic.PaletteOf(theme), static (s, p) => s.SetPalette(p));

    /// <summary>Flight intensity 0..1 (adds the rising arpeggio layer); set it every frame during a launch arc.</summary>
    public void SetFlight(float intensity01) => Do(intensity01, static (s, x) => s.SetFlight(x));

    /// <summary>Overall level 0..1 (linear amplitude, default 0.8).</summary>
    public void SetMasterVolume(float volume01) => Do(volume01, static (s, x) => s.SetMasterVolume(x));

    // ---------------------------------------------------------------- effects (see SkySynth for each sound)

    /// <summary>A footstep, intensity 0..1 (walk ≈ 0.5, run ≈ 1). Immediate.</summary>
    public void Step(float intensity) => Do(intensity, static (s, x) => s.Step(x));

    /// <summary>A jump. Immediate.</summary>
    public void Jump() => Do(static s => s.Jump());

    /// <summary>An air jump: a sparkly upward flourish. Immediate.</summary>
    public void AirJump() => Do(static s => s.AirJump());

    /// <summary>The bell tower rung (PLANET-56): a big bell's strike and its answer in the world's key. Tempo-locked.</summary>
    public void BellToll() => Do(static s => s.BellToll());

    /// <summary>The lighthouse lit (PLANET-74): a soft horn and the lamp's two bells, in key. Tempo-locked.</summary>
    public void LighthouseCall() => Do(static s => s.LighthouseCall());

    /// <summary>A piece of scenery answers a twirl (PLANET-75): <paramref name="voice"/>'s short figure, varied by <paramref name="variant"/>. Tempo-locked.</summary>
    public void SceneryReply(SceneryVoice voice, int variant) => Do((voice, variant), static (s, a) => s.SceneryReply(a.voice, a.variant));

    /// <summary>A Hazard World's recovery twirl: the twirl's bells, higher and quicker, with a rising whoosh (PLANET-62). Immediate.</summary>
    public void RecoveryTwirl() => Do(static s => s.RecoveryTwirl());

    /// <summary>A Hazard World's last effort: a broken-off twirl and a strained glide down, before the fall (PLANET-62). Immediate.</summary>
    public void LastEffort() => Do(static s => s.LastEffort());

    /// <summary>A landing; <paramref name="impactMetersPerSecond"/> is the downward speed at touchdown. Immediate.</summary>
    public void Land(float impactMetersPerSecond) => Do(impactMetersPerSecond, static (s, x) => s.Land(x));

    /// <summary>A launcher wind-up that peaks exactly <paramref name="duration"/> from now (call <see cref="Launch"/> then). Immediate.</summary>
    public void WindUp(TimeSpan duration) => Do(duration, static (s, d) => s.WindUp(d));

    /// <summary>The same, for a wind-up length in float seconds (as <see cref="AlignToSixteenth"/> returns it).</summary>
    public void WindUp(float seconds) => Do(seconds, static (s, x) => s.WindUp(Durations.FromSeconds(x)));

    /// <summary>The launch whoosh and glissando. Immediate.</summary>
    public void Launch() => Do(static s => s.Launch());

    /// <summary>The flight wind for arc progress 0..1; call every frame while flying. Immediate.</summary>
    public void Fly(float progress01) => Do(progress01, static (s, x) => s.Fly(x));

    /// <summary>
    /// Arrival: a warm chord and a softer chime ≈ 120 ms later. Tempo-locked (≤ 80 ms at every tempo). After a flight out of
    /// a festival world (the trails, AD-52), it also releases the build the flight played: the drop lands on the first beat
    /// at least 0.15 s later. Call it after <see cref="SetWorld"/>, as now; nothing else is needed for the drop.
    /// </summary>
    public void Arrive() => Do(static s => s.Arrive());

    // ---------------------------------------------------------------- hazard cues (AD-52)

    /// <summary>
    /// The edge warning: call every frame while near an edge of a hazard world, <paramref name="nearness01"/> 0 (far) … 1 (at
    /// the edge). Self-throttling (a pulse every 1 s … 0.25 s on the beat grid, a rumble that follows the nearness) and cheap;
    /// silent below 0.05 and within 0.3 s of the last call.
    /// </summary>
    public void HazardWarning(float nearness01) => Do(nearness01, static (s, x) => s.HazardWarning(x));

    /// <summary>The ground gives way: a crack, falling shards, a drop; the music ducks deep for the fall. Immediate.</summary>
    public void FallStart() => Do(static s => s.FallStart());

    /// <summary>The fall or spiral for progress 0..1 (a whoosh falling three octaves, circling left and right ever faster); call every frame while falling. Immediate.</summary>
    public void Fall(float progress01) => Do(progress01, static (s, x) => s.Fall(x));

    /// <summary>Back at the parent after a fall: an upward pop and a bright chord, and the music returns. Immediate; <see cref="Arrive"/> may follow as usual.</summary>
    public void FallReturn() => Do(static s => s.FallReturn());

    /// <summary>Selection tick. Tempo-locked.</summary>
    public void Select() => Do(static s => s.Select());

    /// <summary>Inspection (E). Tempo-locked.</summary>
    public void Inspect() => Do(static s => s.Inspect());

    /// <summary>Opening a file or folder. Tempo-locked.</summary>
    public void Open() => Do(static s => s.Open());

    /// <summary>A gentle refusal. Tempo-locked.</summary>
    public void Deny() => Do(static s => s.Deny());

    /// <summary>A bell-flower note at scale degree <paramref name="index"/>. Tempo-locked.</summary>
    public void Chime(int index)
    {
        ChimeCount++;
        Do(index, static (s, i) => s.Chime(i));
    }
}
