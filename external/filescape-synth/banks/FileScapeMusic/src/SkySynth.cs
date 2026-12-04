using FileScape.Synth.Scores;

namespace FileScape.Synth;

/// <summary>A planet's musical key: the root note and the scale it uses (semitones above the root).</summary>
/// <param name="RootMidiNote">The tonic as a MIDI note number (60 = middle C, 69 = A 440 Hz).</param>
/// <param name="Mode">A human name for the scale ("lydian", "major pentatonic", …).</param>
/// <param name="IntervalsSemitones">Scale steps above the root, ascending within one octave, starting at 0.</param>
public sealed record MusicalKey(int RootMidiNote, string Mode, IReadOnlyList<int> IntervalsSemitones);

/// <summary>A note of the written FileScape theme (<see cref="SkySynth.ThemeMelody"/>).</summary>
/// <param name="StartSixteenths">Onset in sixteenth notes from the theme's first downbeat (16 per bar).</param>
/// <param name="LengthSixteenths">Length in sixteenth notes.</param>
/// <param name="Degree">Scale degree in 7-note numbering (0 = tonic, 7 = the octave above); pentatonic keys map it to do/re/mi/sol/la.</param>
public readonly record struct ThemeNote(int StartSixteenths, int LengthSixteenths, int Degree);

/// <summary>How the FileScape theme is played on one return (one per 16-bar cycle).</summary>
public enum ThemeVariation
{
    /// <summary>As written (the first return in a world, then every fourth).</summary>
    Plain,

    /// <summary>Turns on the long notes, passing and neighbour notes, grace notes before upward leaps.</summary>
    Ornamented,

    /// <summary>Rhythmically displaced: beats anticipated (or delayed) by an eighth note.</summary>
    Syncopated,

    /// <summary>An octave up, over a slow counter-line of chord tones.</summary>
    OctaveCounter,

    /// <summary>The answer (bars 3–4) mirrored around its first note, so it falls where it rose.</summary>
    InvertedAnswer,

    /// <summary>The cadence (bars 7–8) in doubled note values: the theme ends a bar later.</summary>
    AugmentedEnding,
}

/// <summary>Which melodic layer a <see cref="MelodyNote"/> belongs to.</summary>
public enum MelodyPart
{
    /// <summary>A note of the theme's lead line (the world's lead instrument, with a little glide).</summary>
    Theme,

    /// <summary>A grace note just before a theme note.</summary>
    Grace,

    /// <summary>The counter-line under an <see cref="ThemeVariation.OctaveCounter"/> return, or a revisit's counter-line.</summary>
    Counter,

    /// <summary>The freer music box between returns (the hub and Windows volumes).</summary>
    MusicBox,

    /// <summary>A world's own motif between returns: the band motif, the repository's commit figure, a typed command, a gateway call.</summary>
    Motif,

    /// <summary>A folder band's second theme between returns (AD-66: the lantern song or the trail call, SkySynth.SecondThemes.cs).</summary>
    SecondTheme,
}

/// <summary>A melody note as it is scheduled (diagnostics: <see cref="SkySynth.MelodyObserver"/>).</summary>
/// <param name="Frame">The output frame at which it starts.</param>
/// <param name="MidiNote">Its pitch as a MIDI note number.</param>
/// <param name="Part">The melodic layer.</param>
/// <param name="Variation">The variation of the cycle it was played in.</param>
public readonly record struct MelodyNote(long Frame, int MidiNote, MelodyPart Part, ThemeVariation Variation);

/// <summary>
/// The musical identity of a world (AD-49): a score with its own tempo, groove, instruments and motif. The names are
/// FileScape's kinds of place (FileScape maps its world kinds, and a folder's depth band, onto them); the values are hashed
/// into the music and must not change (the ordinal tests pin them).
/// </summary>
public enum MusicIdentity
{
    /// <summary>This computer: calm, open, the theme stated simply; its phrases end on a question.</summary>
    Hub,

    /// <summary>A Windows volume: a bright, glassy arpeggiated pulse in lydian.</summary>
    WindowsRoot,

    /// <summary>A WSL distribution: warm square plucks, a typing figure, dorian.</summary>
    WslRoot,

    /// <summary>A repository: a tight clockwork groove and the "commit" call and response, mixolydian.</summary>
    Repository,

    /// <summary>Folder band 1 (the outskirts): a bouncy swung groove with marimba.</summary>
    Outskirts,

    /// <summary>
    /// Folder band 2 (the trails), the festival arrangement (AD-52): a pumping big-room drop with the theme on a supersaw,
    /// a breakdown, a build (snare roll, riser, filter opening) and the drop again; a flight out of it builds, and the
    /// arrival drops.
    /// </summary>
    Trails,

    /// <summary>
    /// Folder band 3 (the deep woods), the orchestral arrangement (AD-52): strings, horns, woodwinds, timpani and harp in
    /// dorian, the theme passed between them with dynamics that rise and fall across the cycle; a broad half-time theme
    /// over an eighth-note string ostinato (156 BPM under a 78 BPM theme since AD-66; 144 under 72 before).
    /// </summary>
    DeepWoods,

    /// <summary>
    /// Folder band 4 (the underglow), the drum-and-bass arrangement (AD-52): 172 BPM breakbeats under a half-time theme,
    /// a detuned reese bass and sub, airy strings and a glowing lead, dorian.
    /// </summary>
    Underglow,

    /// <summary>
    /// A hazard world (FileScape: a system-managed location): AD-60's frenetic "get out of here" score in the same phrygian
    /// tonality, the theme at full tempo (152 BPM) over a racing heartbeat, a ♭2 bass ostinato, ticking metal and the
    /// beating drone, with a break and a build before each return; with its own warning and fall cues
    /// (<see cref="SkySynth.HazardWarning"/>). The AD-52 score it replaced is kept as <see cref="Abyss"/>.
    /// </summary>
    Hazard,

    /// <summary>
    /// The AD-52 hazard score, kept unchanged (AD-60) for a future world type (proposed: a sealed world, a folder FileScape
    /// cannot list): ominous and unstable but still the theme, in phrygian at half time (70 over a 140 pulse) over a beating
    /// drone, a heartbeat and ticking metal. No world kind maps to it yet; it is heard through
    /// <see cref="SkySynth.SetWorld(MusicPlace)"/> with this score. Appended last, so the other
    /// identities keep their numbers (and the behaviour baseline its audio).
    /// </summary>
    Abyss,

    /// <summary>
    /// AD-79: the overlook's own music, not a world's: the Lydian overlook of the mode sketches (AD-72) as DJ heard it, then
    /// its second light, in the world's key (<see cref="ExperiencePieces.Overlook"/>). Played while you stand on the overlook
    /// (<see cref="SkySynth.SetExperience"/>). Appended after the world identities, so they keep their numbers.
    /// </summary>
    Overlook,

    /// <summary>AD-79: the overview's own music, the star chart; AD-85: Star Chart Dorian from every place (<see cref="ExperiencePieces.Overview"/>).</summary>
    Overview,
}

/// <summary>
/// The Planets experience's original procedural audio ("Lantern Cosmos"): generative music and pitched sound effects,
/// synthesised from scratch in plain C# (no engine types, no samples), so it can be rendered offline and tested.
/// <para>
/// <b>Worlds (AD-49, AD-52, AD-60, AD-66).</b> The music has a family of ten identities (<see cref="MusicIdentity"/>), nine chosen from
/// a host's place (FileScape: by its world character's kind and depth band, in FileScape's music mapping) (the tenth, the abyss, is AD-52's hazard score kept for a
/// future world type), each with its own tempo (<see cref="TempoFor"/>: the hub 94 BPM, roots 112–116, the repository 126,
/// folder bands 120 → 126 → 156 → 172 (the orchestra lifted from 144 by AD-66), the hazard world 152), groove, instruments and motif. Three folder bands are AD-52's arrangements
/// (SkySynth.Arrangements.cs, with AD-60's breaks, builds, drops and climaxes): the trails a festival drop and build, the deep
/// woods an orchestra, the underglow drum and bass; the hazard world plays AD-60's frenetic phrygian score
/// (SkySynth.Escape.cs); the orchestra, drum and bass and the abyss
/// play the theme at half their pulse (<see cref="ThemeTempoFor"/>). The key's root comes from the
/// place's <see cref="KeyPalette"/> and the mode from the palette or the identity (<see cref="KeyFor(KeyPalette, MusicIdentity)"/>).
/// <see cref="SetWorld(MusicPlace)"/> is called on every arrival. A new world starts on the next beat of the music playing (its own
/// first downbeat, then its own clock); the old deck stops there and its tails fade (equal power, <see cref="ThemeCrossfade"/>).
/// A call before that downbeat only retargets it, so hops never stack; a call for the same world and key keeps the groove
/// and answers with a drum fill. Worlds left recently (8 remembered) resume where they were, on the next half-cycle,
/// rather than starting cold; the <c>visits</c> count develops a world (a counter-line from the second visit, fuller drums
/// and later variations from the third).
/// </para>
/// <para>
/// <b>Music.</b> The music runs in 16-bar cycles (<see cref="CycleBars"/>): the original FileScape theme
/// (<see cref="ThemeMelody"/>, 8 bars: a 2-bar motif, its answer, the motif raised, a cadence; written in scale degrees so it
/// fits every key and mode) on the world's lead instrument, then 8 bars of the world's own material (the hub's music box
/// and rising "journeys", the band motif — the theme's motif made bouncy and varied per band —, the repository's commit
/// figure, a typed command and its answer, a gateway call). In the folder bands, bars 8–11 of every odd cycle (and of a
/// fresh revisit's first free section) play a second theme instead of the band motif (AD-66, SkySynth.SecondThemes.cs: the
/// lantern song in the outskirts and the deep woods, the trail call in the trails and the underglow). Each return is a <see cref="ThemeVariation"/>. In the hub the
/// theme's cadence is replaced by a rising question that stays open. Under it: a pad (a progression per mode), a bass line
/// and, outside the hub, a synthesised drum kit (kick, snare or clap, hats, toms, ticks) per identity; while
/// <see cref="SetFlight"/> is above zero, a rising arpeggio joins and the kick and snare thin out.
/// </para>
/// <para>
/// <b>Effects.</b> All are pitched in the key of the music playing. Movement sounds (<see cref="Step"/>, <see cref="Jump"/>,
/// <see cref="AirJump"/>, <see cref="Land"/>, <see cref="WindUp"/>, <see cref="Launch"/>, <see cref="Fly"/>) start at
/// the render cursor (<see cref="ImmediateLatencyBound"/>). The others (<see cref="Arrive"/>, <see cref="Select"/>,
/// <see cref="Inspect"/>, <see cref="Open"/>, <see cref="Deny"/>, <see cref="Chime"/>) wait for the next point of the
/// playing music's 32nd-note grid (79.8 ms at 94 BPM, 56.8 ms at 132), so they lock to its tempo and never wait longer than
/// <see cref="QuantisedLatencyBound"/>. <see cref="AlignToGrid"/> stretches a wind-up so the launch lands on a sixteenth.
/// The launch, landing and arrival cues duck the music briefly, so the drums never mask them. In a festival world a flight
/// (<see cref="Fly"/>) plays a build and the next <see cref="Arrive"/> releases it as a drop (AD-52). The hazard cues
/// (<see cref="HazardWarning"/>, self-throttling, every frame near an edge; <see cref="FallStart"/>, <see cref="Fall"/> every
/// frame of the fall, <see cref="FallReturn"/>) duck the music under them, deep for the fall.
/// </para>
/// <para>
/// <b>Engine.</b> Since the engine/bank split (2026-11-30) this class is the optional FileScape music bank's generator
/// on <see cref="SynthEngine"/> (banks/FileScapeMusic): the engine owns the voices, the instruments, the mix and the
/// written-score player; this class adds FileScape's decks and their clocks, worlds, cues and compositions through the
/// engine's render hooks (<see cref="OnScheduleBlock"/>, <see cref="OnNotesStarted"/>, <see cref="OnBusGains"/>) on six
/// buses (each deck plain and "pumped", the festival's sidechain, <see cref="PumpGain"/>; the flight layer; the effects).
/// A host may change the music playing in place (T2): <see cref="SynthEngine.TempoScale"/> reaches it at its next beat
/// and <see cref="ChangeKey"/> moves its key at its next bar line (SkySynth.LiveChanges.cs, docs/fileScape-bank-tempo.md);
/// FileScape does neither, so its music is unchanged.
/// Its public API is the one-class synth's before the split (a compatibility facade: <see cref="ForScores"/>,
/// <see cref="RenderSketch(Scores.SketchScore, int, int)"/>, the constructors and every cue and setting), with the same
/// samples (the golden file). Not thread-safe: call everything from one thread (or under the Godot adapter's lock).
/// </para>
/// <para>
/// What a change must preserve: the bus numbering (<see cref="GroupCount"/>: the engine sums buses in index order), the
/// order of work in the hooks, the shared generator's call order (<see cref="SynthEngine.Rand01"/> in <see cref="Step"/>;
/// one draw per started voice), and the static tables' initialisation order (scales before styles before key profiles).
/// Constant tables written inline in the render path are <c>ReadOnlySpan&lt;sbyte&gt;</c>, not <c>int</c>: an inline span of
/// a wider type goes through RuntimeHelpers.CreateSpan, which allocates a field handle (72 bytes) at every use wherever
/// the JIT does not optimise (a Debug build), and Render allocates nothing in any build.
/// </para>
/// Time is the render cursor (<see cref="FramesRendered"/>): an effect called now starts at the next frame rendered.
/// </summary>
public sealed partial class SkySynth : SynthEngine
{
    /// <summary>Bars per music cycle: the theme (<see cref="ThemeLengthBars"/>, or one more for an augmented ending), then the world's own material.</summary>
    public const int CycleBars = 16;

    /// <summary>The written theme's length in bars (4/4).</summary>
    public const int ThemeLengthBars = 8;

    /// <summary>Worlds remembered for a return (<see cref="SetWorld"/> resumes them rather than starting cold).</summary>
    public const int RememberedWorlds = 8;

    /// <summary>The FileScape theme as written: 8 bars of scale degrees and rhythm (see <see cref="ThemeNote"/>).</summary>
    public static IReadOnlyList<ThemeNote> ThemeMelody { get; } = Array.AsReadOnly(BuildTheme());

    /// <summary>How long the old world's music takes to fade after the new one's first downbeat (equal power).</summary>
    public static readonly TimeSpan ThemeCrossfade = TimeSpan.FromSeconds(1.2);

    /// <summary>
    /// The longest a tempo-locked effect waits for the grid: one 32nd note at the slowest tempo (the hub, 94 BPM: 79.8 ms),
    /// rounded up; within the ≈ 90 ms budget at every tempo.
    /// </summary>
    public static readonly TimeSpan QuantisedLatencyBound = TimeSpan.FromMilliseconds(80);

    /// <summary>The longest a movement effect waits before it sounds (it starts at the next rendered frame; attacks are ≤ 3 ms).</summary>
    public static readonly TimeSpan ImmediateLatencyBound = TimeSpan.FromMilliseconds(10);

    // Voice groups (the engine's buses, SynthBusLayout): each deck's music, the flight arpeggio and the effects mix into
    // their own buffers so each can be faded alone. Each deck has a second, "pumped" group (its index + GroupPumpOffset):
    // the voices an arrangement sidechains to its kick (the festival's pads, supersaws and bass, AD-52), so the kick and
    // the lead are not pumped with them. The engine sums the buses in index order, so this numbering fixes the float sums
    // of the mix: keep it (the golden file checks it).
    private const int GroupCount = 6; // DeckA, DeckB, Flight, Sfx, DeckA pumped, DeckB pumped
    private const int GroupFlight = 2;
    private const int GroupSfx = 3;
    private const int GroupPumpOffset = 4;

    /// <summary>The engine's bus layout for FileScape's music: <see cref="GroupCount"/> buses, the effects on <see cref="GroupSfx"/>.</summary>
    private static readonly SynthBusLayout FileScapeBuses = new(GroupCount, GroupSfx);

    /// <summary>T60 of the flight layer's level following <see cref="SetFlight"/>: the arpeggio swells in rather than switching on.</summary>
    private const float FlightLayerT60Seconds = 0.35f;

    /// <summary>
    /// How long a new world's deck takes to come up to full level (linear in the fade, equal-power in gain). Short: the
    /// new world starts on a downbeat and should be heard there; the old one's longer <see cref="ThemeCrossfade"/> covers the join.
    /// </summary>
    private const float DeckFadeInSeconds = 0.15f;

    // ---- the cue duck (DuckMusic): AD-49 "Mix"
    /// <summary>Default duck attack, seconds (time constant): quick enough that the cue is clear from its start.</summary>
    private const float DefaultDuckAttackSeconds = 0.02f;

    /// <summary>The fastest duck attack, seconds (time constant): a floor so a 4 ms landing duck is still a ramp, never a step.</summary>
    private const float MinDuckAttackSeconds = 0.005f;

    /// <summary>Time constant with which the music comes back after a cue, seconds (≈ 0.25 s recovery, AD-49).</summary>
    private const float DuckReleaseSeconds = 0.25f;

    /// <summary>The flight wind releases itself when <see cref="Fly"/> has not been called for this long, seconds (a dropped flight never drones on).</summary>
    private const float FlyTimeoutSeconds = 0.3f;

    /// <summary>Time constant of the music's return at a festival drop, seconds: much quicker than <see cref="DuckReleaseSeconds"/>, so the drop slams in.</summary>
    private const float DropDuckReleaseSeconds = 0.03f;

    /// <summary>The downward touchdown speed that gives the loudest, lowest landing, m/s (≈ a big drop); harder landings sound the same.</summary>
    private const float HardestLandingMetersPerSecond = 12f;

    private readonly int _seed;
    private readonly Deck[] _decks = new Deck[2];
    private readonly float _flightK;
    private readonly float _fadeOutStepPerFrame;
    private readonly float _fadeInStepPerFrame;

    private int _current; // index of the deck that plays the current world (or will, from its first downbeat)
    private int _switches;
    private long _lastSwitchFrame = long.MinValue / 2;
    private float _flightTarget;
    private float _flight;
    private int _arpCounter;
    private Voice? _flyVoice;
    private int _flyGeneration;
    private long _lastFlyFrame = long.MinValue / 2;
    private float _flyProgress = 1f;
    private bool _stepLeft;
    private float _duck;
    private float _duckDepth;
    private long _duckUntil;
    private float _duckAttackSeconds = DefaultDuckAttackSeconds;
    private float _duckReleaseSeconds = DuckReleaseSeconds;

    /// <summary>Creates a synth playing the hub's music on <paramref name="palette"/> from the first frame.</summary>
    /// <param name="seed">Chooses the melodies and noise; the same seed and calls give the same samples.</param>
    /// <param name="palette">The palette to start in (the key's root and, for folders and the hub, its mode).</param>
    /// <param name="sampleRateHz">Frames per second (default 44 100).</param>
    public SkySynth(int seed = 1, KeyPalette palette = KeyPalette.Hearth, int sampleRateHz = DefaultSampleRateHz)
        : this(seed, MusicPlace.Hub(palette), sampleRateHz)
    {
    }

    /// <summary>Creates a synth playing <paramref name="place"/>'s music from the first frame (as on a first visit).</summary>
    /// <param name="seed">Chooses the melodies and noise; the same seed and calls give the same samples.</param>
    /// <param name="place">The place to start in: its palette and score (<see cref="MusicPlace.Hub"/> for the calm arrival).</param>
    /// <param name="sampleRateHz">Frames per second (default 44 100).</param>
    public SkySynth(int seed, MusicPlace place, int sampleRateHz = DefaultSampleRateHz)
        : base(seed, sampleRateHz, FileScapeBuses)
    {
        // The engine (base) has set the rate, the voice pool, the buses, the reverb and the master stage; nothing here
        // touches its generator, so the samples are those of the one-class synth before the split.
        _seed = seed;
        _flightK = 1f - Coef(FlightLayerT60Seconds);
        _fadeOutStepPerFrame = 1f / (ThemeCrossfade.ToSecondsF() * sampleRateHz);
        _fadeInStepPerFrame = 1f / (DeckFadeInSeconds * sampleRateHz);
        var start = Normalised(place);
        _decks[0] = new Deck(0) { Fade = 1, FadeTarget = 1 };
        _decks[1] = new Deck(1);
        _place = start;
        Configure(_decks[0], start, start.Score, start.Visits, origin: 0, quickHop: false);
        Configure(_decks[1], start, start.Score, start.Visits, origin: 0, quickHop: false);
        _decks[1].Live = false;
    }

    /// <summary>The palette of the current world (playing, or starting on its first downbeat).</summary>
    public KeyPalette Palette => _decks[_current].Palette;

    /// <summary>The place the current world's music was started or last retargeted for (<see cref="SetWorld(MusicPlace)"/>; an experience's deck keeps the place it was started from).</summary>
    public MusicPlace CurrentPlace => _decks[_current].Place;

    /// <summary>The current world's musical identity.</summary>
    public MusicIdentity Identity => _decks[_current].Identity;

    /// <summary>How far the current world has developed: 1 on a first visit, 2 on the second, 3 from the third.</summary>
    public int Development => _decks[_current].Development;

    /// <summary>The current world's key (that of <see cref="Palette"/> and the world's score).</summary>
    public MusicalKey Key => ToKey(_decks[_current].Profile);

    /// <summary>The tempo of the music playing at the render cursor, beats (quarter notes) per minute (its score's, times <see cref="TempoScale"/>).</summary>
    public float TempoBeatsPerMinute => ClockAt(Frame).Bpm;

    /// <summary>
    /// The written tempo of the music playing at the render cursor, beats per minute: its score's own
    /// (<see cref="TempoFor"/>), before <see cref="SynthEngine.TempoScale"/>. <see cref="TempoBeatsPerMinute"/> is this
    /// times the scale the playing deck has applied, so a display can show "source × multiplier = effective".
    /// </summary>
    public float SourceTempoBeatsPerMinute => ClockAt(Frame).Style.Bpm;

    /// <summary>
    /// Applies a new <see cref="SynthEngine.TempoScale"/> to the decks at once while nothing has been rendered (the opening
    /// score starts at it). Once music is playing, nothing is computed here (the setter runs between renders): each running
    /// deck takes the scale at the first beat it schedules from then on (<see cref="RetimeAtBeat"/>, during Render), a deck
    /// waiting for its first downbeat takes it there, and a deck that is ending (its successor's downbeat is set) keeps its
    /// clock to the end. The effects' grid follows the music playing; effect lengths stay in seconds. FileScape never sets
    /// the scale, so at 1 every sample is as before. Policy: docs/fileScape-bank-tempo.md.
    /// </summary>
    protected override void OnTempoScaleChanged()
    {
        if (Frame != 0) return;
        foreach (var d in _decks) ApplyTempo(d); // before the first frame no step has been scheduled on these clocks
    }

    /// <summary>
    /// The current world's clock has not yet taken <see cref="SynthEngine.TempoScale"/>: it will at its next beat (or at a
    /// festival drop already placed on its clock). For a display of the pending change.
    /// </summary>
    public bool TempoChangePending => _decks[_current].AppliedScale != TempoScale;

    /// <summary>The variation of the current theme cycle (diagnostics and probes).</summary>
    public ThemeVariation Variation => _decks[_current].Variation;

    /// <summary>Called (on the render thread, inside <see cref="Render(Span{float})"/>) for every melody note as it is scheduled; null by default.</summary>
    public Action<MelodyNote>? MelodyObserver { get; set; }

    /// <summary>The key of a palette as a folder of band 1 plays it (the palette's own root and mode).</summary>
    public static MusicalKey KeyFor(KeyPalette palette) => ToKey(Profiles[(int)palette]);

    /// <summary>The key of a world: the palette's root, and its mode unless the score has its own (roots, repositories, deep bands).</summary>
    public static MusicalKey KeyFor(KeyPalette palette, MusicIdentity score) => ToKey(KeyProfiles[(int)score][(int)palette]);

    private static MusicalKey ToKey(Profile p) => new(p.Root, p.Mode, Array.AsReadOnly(p.Scale.ToArray()));

    /// <summary>
    /// Changes the palette (key) the game's way: <see cref="SetWorld(MusicPlace)"/> with the current world's place, score
    /// and development in the new palette (no-op if the world is already in, or heading for, that palette). A palette is
    /// part of a world's identity in FileScape, so this is a new world: it starts on the next beat (or after the
    /// <see cref="MinimumDwell"/>) on the other deck with a crossfade, its own random stream and arrival, from its
    /// remembered position (the next half-cycle) or the top; its tempo is its score's times <see cref="SynthEngine.TempoScale"/>,
    /// which is the tempo already playing, so a palette never changes the tempo. To change only the key of the music
    /// playing, keeping its place, arrangement and random stream, use <see cref="ChangeKey"/>. Before the extraction this
    /// re-derived the score from the world's FileScape character; it now keeps the score the place was named with, which
    /// is the same for every place FileScape names (it never names an explicit score).
    /// </summary>
    public void SetPalette(KeyPalette palette)
    {
        var d = _decks[_current];
        if (palette == HeadingPalette(d)) return;
        SetWorld(d.Place with { Palette = palette, Visits = d.Visits });
    }

    /// <summary>Flight intensity 0..1: above zero, a rising arpeggio layer joins the music (smoothed, so it can be set every frame).</summary>
    public void SetFlight(float intensity01) => _flightTarget = Clamp01(intensity01);

    /// <summary>
    /// A duration near <paramref name="duration"/> (within <paramref name="maxShift"/>) that ends on the sixteenth-note
    /// grid of the music that will be playing then (the current world's own clock once its first downbeat has come; the pulse's
    /// sixteenths, which in a half-time arrangement are its theme's thirty-seconds), so a
    /// launch released after it lands on the beat at any tempo. Measured from the render cursor (synth time, the time the
    /// release sound is rendered at). Returns <paramref name="duration"/> unchanged when no grid point is within the shift.
    /// A half sixteenth is at most 80 ms (94 BPM), so a shift of ≥ 0.08 s always lands.
    /// </summary>
    public TimeSpan AlignToGrid(TimeSpan duration, TimeSpan maxShift)
    {
        var frames = duration.TotalSeconds * SampleRateHz;
        if (!double.IsFinite(frames) || frames < 0) return duration;
        var end = Frame + frames;
        var d = ClockAt((long)Math.Round(end));
        var anchor = ClockAnchor(d); // the origin, or the beat where the tempo last changed: the grid counts from there
        var fps = d.GridFramesPerSixteenth;
        var k = Math.Round((end - anchor) / fps);
        var grid = anchor + Math.Ceiling(k * fps - 1e-6);
        if (grid <= Frame) grid = anchor + Math.Ceiling((k + 1) * fps - 1e-6);
        var shift = grid - end;
        if (Math.Abs(shift) > maxShift.TotalSeconds * SampleRateHz) return duration;
        return TimeSpan.FromTicks((long)Math.Round((grid - Frame) * TimeSpan.TicksPerSecond / (double)SampleRateHz));
    }

    /// <summary>
    /// Lowers the music by <paramref name="depth"/> (0..1 of its level) for <paramref name="seconds"/>, so a cue stands clear of the drums.
    /// Overlapping ducks combine to the deepest depth, the latest end and the fastest attack, so a second cue never
    /// lets the music back up early. The ramp itself runs in <see cref="RenderBlock"/>.
    /// </summary>
    private void DuckMusic(float depth, float seconds, float attackSeconds = DefaultDuckAttackSeconds)
    {
        var active = Frame < _duckUntil;
        _duckDepth = active ? MathF.Max(_duckDepth, depth) : depth;
        _duckUntil = Math.Max(_duckUntil, Frame + Frames(seconds));
        _duckAttackSeconds = active ? MathF.Min(_duckAttackSeconds, attackSeconds) : attackSeconds;
        _duckReleaseSeconds = DuckReleaseSeconds;
    }

    // ---------------------------------------------------------------- movement effects (immediate)

    /// <summary>A footstep: a soft filtered-noise tap with a faint in-key pluck. <paramref name="intensity"/> 0..1 (walk ≈ 0.5, run ≈ 1).</summary>
    public void Step(float intensity)
    {
        var k = Clamp01(intensity);
        if (k <= 0) return;
        _stepLeft = !_stepLeft; // feet alternate: a little left, a little right, and a different note for each
        var pan = _stepLeft ? -0.18f : 0.18f;
        var now = Frame;
        var cut = 1000f * (0.85f + 0.4f * Rand01());
        Enqueue(now, NoteSpec.Noise(cut, cut * 0.7f, 0.05f, q: 1.3f) with { Attack = 0.001f, Decay = 0.05f, Gain = 0.05f + 0.10f * k, Pan = pan, Send = 0.05f });
        Enqueue(now, NoteSpec.Tone(Wave.Triangle, PitchHz(_stepLeft ? 0 : 2, 1)) with { Attack = 0.002f, Decay = 0.09f, Gain = 0.02f * k, Pan = pan, Send = 0.08f, ToneHz = 1800 });
    }

    /// <summary>A jump: a quick upward glide (root to the fifth above the octave) with a small air puff.</summary>
    public void Jump()
    {
        var now = Frame;
        Enqueue(now, NoteSpec.Tone(Wave.Triangle, PitchHz(0, 0)) with { GlideToHz = PitchHz(4, 1), Glide = 0.12f, Attack = 0.002f, Decay = 0.22f, Gain = 0.13f, ToneHz = 2600, Send = 0.15f });
        Enqueue(now, NoteSpec.Noise(1800, 3200, 0.1f, q: 1.2f) with { Attack = 0.002f, Decay = 0.08f, Gain = 0.04f, Send = 0.05f });
    }

    /// <summary>An air jump: a sparkly upward flourish of four quick bell notes over a high shimmer.</summary>
    public void AirJump()
    {
        var now = Frame;
        var len = CurrentScale.Length;
        int[] degrees = [2, 4, len, len + 2];
        for (var i = 0; i < degrees.Length; i++)
        {
            Enqueue(now + Frames(0.035f * i), NoteSpec.Bell(PitchHz(degrees[i], 1), ratio: 3f, index: 1.1f, indexDecay: 0.15f) with
            {
                Attack = 0.002f, Decay = 0.55f, Gain = 0.075f, Pan = -0.3f + 0.2f * i, Send = 0.35f,
            });
        }

        Enqueue(now, NoteSpec.Noise(5500, 9500, 0.25f, q: 3f) with { Attack = 0.003f, Decay = 0.3f, Gain = 0.035f, Send = 0.3f });
    }

    /// <summary>
    /// A Hazard World's recovery twirl (PLANET-62, AD-65): the twirl's bells climbing a step higher and faster than
    /// <see cref="AirJump"/> (degrees 4, 6, the octave and its third), a rising whoosh under them and a bright catch at the
    /// top: a lunge that made it. Immediate.
    /// </summary>
    public void RecoveryTwirl()
    {
        var now = Frame;
        var len = CurrentScale.Length;
        int[] degrees = [4, 6, len + 2, len + 4];
        for (var i = 0; i < degrees.Length; i++)
        {
            Enqueue(now + Frames(RecoveryNoteSpacingSeconds * i), NoteSpec.Bell(PitchHz(degrees[i], 1), ratio: 3f, index: 1.3f, indexDecay: 0.12f) with
            {
                Attack = 0.002f, Decay = 0.5f, Gain = 0.085f, Pan = 0.25f - 0.17f * i, Send = 0.4f,
            });
        }

        Enqueue(now, NoteSpec.Noise(900, 6500, 0.28f, q: 1.6f) with { Attack = 0.01f, Decay = 0.3f, Gain = 0.05f, Send = 0.25f });
        Enqueue(now + Frames(0.12f), NoteSpec.Tone(Wave.Triangle, PitchHz(len, 1)) with { GlideToHz = PitchHz(len + 4, 1), Glide = 0.06f, Attack = 0.002f, Decay = 0.25f, Gain = 0.06f, ToneHz = 3200, Send = 0.3f });
    }

    /// <summary>The recovery's bells come this far apart, seconds (the twirl's are 0.035 s: this one is quicker, urgent).</summary>
    private const float RecoveryNoteSpacingSeconds = 0.028f;

    /// <summary>
    /// A Hazard World's last effort (PLANET-62, AD-65): Space below the rim too late or too far. Two bells that start the
    /// twirl's figure and break off, out of the key and falling (the reach that does not connect), and a short strained
    /// glide down with a breathy flutter — then the fall's own sound takes over. Immediate.
    /// <para>
    /// AD-69 (2026-11-19, DJ: "pressing Space produced no visible effort", the fall's roar masked it): the music ducks by
    /// <see cref="LastEffortDuck"/> for <see cref="LastEffortDuckSeconds"/>, a strained "hup" (a soft-square tone gliding up a
    /// fifth through a vocal band) leads, and the figure is ≈ 9 dB louder than before. It may come many times in one
    /// fall (every press is answered).
    /// </para>
    /// </summary>
    public void LastEffort()
    {
        var now = Frame;
        var root = ClockAt(now).Profile.Root;
        DuckMusic(LastEffortDuck, LastEffortDuckSeconds, attackSeconds: 0.005f);
        Enqueue(now, NoteSpec.Tone(Wave.SoftSquare, MidiHz(root + 7)) with { GlideToHz = MidiHz(root + 14), Glide = 0.07f, Attack = 0.004f, Decay = 0.16f, Gain = 0.11f, ToneHz = 1400, Send = 0.15f });
        Enqueue(now, NoteSpec.Bell(PitchHz(2, 1), ratio: 3f, index: 1.0f, indexDecay: 0.2f) with { Attack = 0.002f, Decay = 0.25f, Gain = 0.16f, Pan = -0.15f, Send = 0.3f });
        Enqueue(now + Frames(0.06f), NoteSpec.Bell(MidiHz(root + 13), ratio: 2.76f, index: 1.4f, indexDecay: 0.1f) with { Attack = 0.002f, Decay = 0.22f, Gain = 0.13f, Pan = 0.15f, Send = 0.35f });
        Enqueue(now + Frames(0.08f), NoteSpec.Tone(Wave.Triangle, MidiHz(root + 19)) with { GlideToHz = MidiHz(root + 7), Glide = 0.3f, Attack = 0.01f, Decay = 0.35f, Gain = 0.19f, ToneHz = 1600, Send = 0.2f });
        Enqueue(now + Frames(0.05f), NoteSpec.Noise(2400, 900, 0.3f, q: 2.2f) with { Attack = 0.02f, Decay = 0.3f, Gain = 0.08f, Send = 0.2f });
    }

    /// <summary>Under a last effort the music is lowered by this fraction of its level for this long, seconds, so the effort is heard over the fall (AD-69).</summary>
    private const float LastEffortDuck = 0.5f, LastEffortDuckSeconds = 0.45f;

    /// <summary>A landing thump, louder and lower for harder landings. <paramref name="impactMetersPerSecond"/> is the downward speed at touchdown (≈ 12 m/s is a big drop).</summary>
    public void Land(float impactMetersPerSecond)
    {
        var k = Clamp01(impactMetersPerSecond / HardestLandingMetersPerSecond);
        if (!float.IsFinite(k)) return;
        var now = Frame;
        DuckMusic(0.55f + 0.2f * k, 0.3f, attackSeconds: 0.004f);
        var root = PitchHz(0, -1);
        Enqueue(now, NoteSpec.Tone(Wave.Sine, root * 2f) with { GlideToHz = root * 0.75f, Glide = 0.09f, Attack = 0.001f, Decay = 0.2f, Gain = 0.10f + 0.22f * k, Send = 0.06f });
        Enqueue(now, NoteSpec.Noise(700, 350, 0.08f, q: 0.8f, lowpass: true) with { Attack = 0.001f, Decay = 0.09f, Gain = 0.04f + 0.09f * k, Send = 0.05f });
    }

    /// <summary>A launcher wind-up: a rising shimmer that swells for exactly <paramref name="duration"/> and peaks at launch.</summary>
    public void WindUp(TimeSpan duration)
    {
        var t = Math.Clamp(duration.ToSecondsF(), 0.05f, 5f);
        var now = Frame;
        DuckMusic(0.45f, t + 0.1f, attackSeconds: t * 0.5f); // the music leans back as the wind-up swells
        Enqueue(now, NoteSpec.Noise(500, 4200, t, q: 2.2f) with { Attack = t, Decay = 0.12f, Gain = 0.09f, Send = 0.25f });
        Enqueue(now, NoteSpec.Tone(Wave.Triangle, PitchHz(0, 1)) with { GlideToHz = PitchHz(0, 2), Glide = t, Attack = t, Decay = 0.15f, Gain = 0.055f, ToneHz = 3200, Pan = -0.15f, Send = 0.3f });
        Enqueue(now, NoteSpec.Tone(Wave.Sine, PitchHz(4, 1)) with { GlideToHz = PitchHz(4, 2), Glide = t, Attack = t, Decay = 0.15f, Gain = 0.04f, Pan = 0.15f, Send = 0.3f });
    }

    /// <summary>The launch: a whoosh with an upward harp-like glissando through the scale.</summary>
    public void Launch()
    {
        var now = Frame;
        DuckMusic(0.6f, 0.6f, attackSeconds: 0.004f);
        Enqueue(now, NoteSpec.Noise(450, 3400, 0.55f, q: 1.1f) with { Attack = 0.03f, Decay = 1.0f, Gain = 0.15f, Send = 0.25f });
        for (var i = 0; i < 7; i++)
        {
            Enqueue(now + Frames(0.04f * i), NoteSpec.Tone(Wave.Triangle, PitchHz(i, 1)) with
            {
                Attack = 0.002f, Decay = 0.7f, Gain = 0.06f, ToneHz = 3600, Pan = -0.5f + i / 6f, Send = 0.4f,
            });
        }
    }

    /// <summary>
    /// The flight's wind, following <paramref name="progress01"/> (0 at launch, 1 at arrival): it brightens and swells
    /// mid-flight. Call it every frame while flying; it fades by itself at 1 or ≈ 0.3 s after the last call.
    /// </summary>
    public void Fly(float progress01)
    {
        var p = Clamp01(progress01);
        _lastFlyFrame = Frame;
        _flyProgress = p;
        var v = _flyVoice != null && _flyVoice.Active && _flyVoice.Generation == _flyGeneration && !_flyVoice.Released ? _flyVoice : null;
        if (p >= 1f)
        {
            v?.Release();
            _flyVoice = null;
            return;
        }

        var level = 0.03f + 0.09f * MathF.Sin(MathF.PI * p);
        var cutoff = 500f + 2600f * MathF.Sin(MathF.PI * MathF.Min(1f, p * 1.2f));
        if (v == null)
        {
            v = StartVoice(NoteSpec.Noise(cutoff, cutoff, 0, q: 0.9f) with { Attack = 0.06f, Sustain = 1f, Decay = 0.1f, Hold = 3600f, Release = 0.35f, Gain = level, Send = 0.2f, Group = GroupSfx }, 0);
            if (v == null) return;
            // One long-held noise voice, steered every frame: level and cutoff glide to each new target (T60 60 ms and
            // 80 ms) so per-frame calls sound continuous rather than stepped.
            v.LevelK = 1f - Coef(0.06f);
            _flyVoice = v;
            _flyGeneration = v.Generation;
        }

        v.LevelTarget = level;
        v.SetCutoffTarget(cutoff, 1f - Coef(0.08f));
    }

    // ---------------------------------------------------------------- hazard cues (AD-52)

    /// <summary>Nearness (0..1) below which <see cref="HazardWarning"/> is silent: the edge is not yet a concern.</summary>
    private const float WarningFromNearness = 0.05f;

    /// <summary>Seconds between warning pulses just past <see cref="WarningFromNearness"/>: a slow, patient reminder.</summary>
    private const float WarningSlowestIntervalSeconds = 1.0f;

    /// <summary>Seconds between warning pulses at the very edge (nearness 1): urgent, but never a buzz.</summary>
    private const float WarningFastestIntervalSeconds = 0.25f;

    /// <summary>How deep the music ducks at the edge (nearness 1), 0..1 (≈ −7 dB): the warning is heard over any world, the music does not stop.</summary>
    private const float WarningDuckDepth = 0.6f;

    /// <summary>How deep the music ducks while falling, 0..1 (≈ −14 dB): the fall is the event; the music waits under it.</summary>
    private const float FallDuckDepth = 0.8f;

    /// <summary>The warning rumble and the fall's voices release when their method has not been called for this long, seconds.</summary>
    private const float SteeredCueTimeoutSeconds = 0.3f;

    /// <summary>The fall's pitch: it starts this many semitones above the key's root …</summary>
    private const float FallFromSemitones = 24f;

    /// <summary>… and falls this far by the end (three octaves: from two above the root to one below).</summary>
    private const float FallSpanSemitones = 36f;

    /// <summary>The spiral's rotation (the fall's two voices trading places left and right): turns per second at the start, and added by the end.</summary>
    private const float FallSpinStartHz = 0.6f, FallSpinAddedHz = 4.4f;

    private Voice? _warnVoice, _fallNoise, _fallLeft, _fallRight;
    private int _warnGeneration, _fallNoiseGeneration, _fallLeftGeneration, _fallRightGeneration;
    private long _lastWarnFrame = long.MinValue / 2, _nextWarningFrame = long.MinValue / 2, _lastFallFrame = long.MinValue / 2;
    private float _fallSpin;

    /// <summary>Warning pulses scheduled so far (diagnostics: the throttle's test).</summary>
    public int WarningPulses { get; private set; }

    /// <summary>
    /// The edge warning, for a hazard world: call it every frame while the player is near an edge, with
    /// <paramref name="nearness01"/> 0 (far) … 1 (at the edge). A low rumble follows the nearness, and a falling tritone pulse
    /// (a warning, deliberately outside the key) repeats faster the nearer you are (every 1 s at the threshold, 0.25 s at
    /// the edge), on the music's 32nd grid; the music ducks a little with it. Self-throttling and O(1) per call: calling
    /// it every frame never stacks pulses, and when the calls stop (or nearness falls to ≈ 0) it falls silent within 0.3 s.
    /// </summary>
    public void HazardWarning(float nearness01)
    {
        var k = Clamp01(nearness01);
        if (k < WarningFromNearness)
        {
            ReleaseSteered(ref _warnVoice, _warnGeneration);
            return;
        }

        _lastWarnFrame = Frame;
        DuckMusic(WarningDuckDepth * k, 0.2f, attackSeconds: 0.03f);
        var level = 0.04f + 0.08f * k * k;
        var cutoff = 90f + 260f * k;
        var v = Steered(_warnVoice, _warnGeneration);
        if (v == null)
        {
            v = StartVoice(NoteSpec.Noise(cutoff, cutoff, 0, q: 1.1f, lowpass: true) with
            {
                Attack = 0.15f, Sustain = 1f, Decay = 0.1f, Hold = 3600f, Release = 0.4f, Gain = level, Send = 0.3f, Group = GroupSfx,
            }, 0);
            if (v != null)
            {
                v.LevelK = 1f - Coef(0.12f);
                _warnVoice = v;
                _warnGeneration = v.Generation;
            }
        }

        if (v != null)
        {
            v.LevelTarget = level;
            v.SetCutoffTarget(cutoff, 1f - Coef(0.12f));
        }

        if (Frame < _nextWarningFrame) return;
        var at = NextGridFrame();
        var root = ClockAt(Frame).Profile.Root;
        // The falling tritone, in two registers: "careful".
        Enqueue(at, NoteSpec.Bell(MidiHz(root + 30), ratio: 2f, index: 1.3f, indexDecay: 0.1f) with { Attack = 0.002f, Decay = 0.35f, Gain = 0.06f + 0.05f * k, Pan = -0.1f, Send = 0.25f });
        Enqueue(at, NoteSpec.Tone(Wave.Triangle, MidiHz(root + 18)) with { Attack = 0.004f, Decay = 0.3f, Gain = 0.07f + 0.05f * k, ToneHz = 1600, Send = 0.1f });
        var second = at + GridStepFrames(at) * 2;
        Enqueue(second, NoteSpec.Bell(MidiHz(root + 24), ratio: 2f, index: 1.3f, indexDecay: 0.1f) with { Attack = 0.002f, Decay = 0.45f, Gain = 0.055f + 0.045f * k, Pan = 0.1f, Send = 0.3f });
        Enqueue(second, NoteSpec.Tone(Wave.Triangle, MidiHz(root + 12)) with { Attack = 0.004f, Decay = 0.35f, Gain = 0.065f + 0.045f * k, ToneHz = 1400, Send = 0.1f });
        var interval = WarningSlowestIntervalSeconds + (WarningFastestIntervalSeconds - WarningSlowestIntervalSeconds) * k;
        _nextWarningFrame = at + Frames(interval);
        WarningPulses++;
    }

    /// <summary>
    /// The start of a fall (the ground gave way at an edge): a crack, falling glass shards and a dropping thud, and the music
    /// ducks deep (≈ −14 dB) for the fall. Immediate. Then call <see cref="Fall"/> every frame, and <see cref="FallReturn"/>
    /// when the player reappears.
    /// </summary>
    public void FallStart()
    {
        var now = Frame;
        _fallSpin = 0;
        _lastFallFrame = now;
        ReleaseSteered(ref _warnVoice, _warnGeneration);
        _nextWarningFrame = now + Frames(1f); // no warning pulse on top of the fall
        DuckMusic(FallDuckDepth, 0.6f, attackSeconds: 0.01f);
        var root = ClockAt(now).Profile.Root;
        Enqueue(now, NoteSpec.Noise(5200, 1400, 0.18f, q: 1.4f) with { Attack = 0.001f, Decay = 0.25f, Gain = 0.12f, Send = 0.3f });
        // Shards: inharmonic, out of the key (the shell is broken), scattered across the field.
        ReadOnlySpan<(int Semitones, float Delay, float Pan)> shards = [(42, 0f, -0.5f), (37, 0.025f, 0.45f), (46, 0.055f, -0.1f)];
        foreach (var (semis, delay, pan) in shards)
        {
            Enqueue(now + Frames(delay), NoteSpec.Bell(MidiHz(root + semis), ratio: 2.76f, index: 1.6f, indexDecay: 0.08f) with { Attack = 0.001f, Decay = 0.5f, Gain = 0.045f, Pan = pan, Send = 0.45f });
        }

        Enqueue(now, NoteSpec.Tone(Wave.Sine, MidiHz(root)) with { GlideToHz = MidiHz(root - 24), Glide = 0.45f, Attack = 0.002f, Decay = 0.7f, Gain = 0.13f, Send = 0.15f });
    }

    /// <summary>
    /// The fall (or the spiral into the black hole), following <paramref name="progress01"/> 0 (the start) … 1 (the end):
    /// a whoosh whose pitch falls three octaves in the key (two above the root to one below, faster towards the end), its
    /// two voices circling left and right ever faster, over wind that darkens. Call it every frame while falling; it keeps
    /// the music ducked, and fades by itself at 1 or ≈ 0.3 s after the last call.
    /// </summary>
    public void Fall(float progress01)
    {
        var p = Clamp01(progress01);
        var dt = Math.Clamp((Frame - _lastFallFrame) * SecondsPerFrame, 0f, 0.1f);
        _lastFallFrame = Frame;
        if (p >= 1f)
        {
            ReleaseFall();
            return;
        }

        DuckMusic(FallDuckDepth, 0.3f, attackSeconds: 0.03f);
        var root = ClockAt(Frame).Profile.Root;
        var semis = FallFromSemitones - FallSpanSemitones * MathF.Pow(p, 1.3f);
        var hz = 440f * MathF.Pow(2f, (root + semis - 69) / 12f);
        _fallSpin += dt * (FallSpinStartHz + FallSpinAddedHz * p);
        _fallSpin -= MathF.Floor(_fallSpin);
        var c = MathF.Cos(2f * MathF.PI * _fallSpin);
        var level = 0.03f + 0.03f * p;
        var wind = 0.04f + 0.04f * MathF.Sin(MathF.PI * p);
        var cutoff = 160f + 4000f * MathF.Pow(1f - p, 1.6f);
        var left = SteerFallVoice(ref _fallLeft, ref _fallLeftGeneration, NoteSpec.Saw(hz, 2, 18f, 1600f) with { Pan = -0.85f, Send = 0.4f }, level * (0.55f + 0.45f * c));
        left?.SetFreqTarget(hz, 1f - Coef(0.08f));
        var right = SteerFallVoice(ref _fallRight, ref _fallRightGeneration, NoteSpec.Saw(hz * 1.004f, 2, 18f, 1600f) with { Pan = 0.85f, Send = 0.4f }, level * (0.55f - 0.45f * c));
        right?.SetFreqTarget(hz * 1.004f, 1f - Coef(0.08f));
        var noise = SteerFallVoice(ref _fallNoise, ref _fallNoiseGeneration, NoteSpec.Noise(cutoff, cutoff, 0, q: 0.9f) with { Send = 0.35f }, wind);
        noise?.SetCutoffTarget(cutoff, 1f - Coef(0.08f));
    }

    /// <summary>
    /// Back from a fall: the player reappears at the parent world. The fall's voices stop, an upward pop and a bright
    /// tonic chord in the key of the world arrived at sound at once, and the music comes back up: a short duck (0.7 for 0.4 s,
    /// room for the pop) replaces the fall's deep one. Immediate; <see cref="Arrive"/> may follow as usual.
    /// </summary>
    public void FallReturn()
    {
        var now = Frame;
        ReleaseFall();
        _lastFallFrame = long.MinValue / 2;
        _duckDepth = 0.7f;
        _duckUntil = now + Frames(0.4f);
        _duckReleaseSeconds = DuckReleaseSeconds;
        var arriving = _decks[_current].Profile;
        var len = arriving.Scale.Length;
        Enqueue(now, NoteSpec.Tone(Wave.Sine, PitchHz(arriving, 0, -1)) with { GlideToHz = PitchHz(arriving, len == 5 ? 3 : 4, 1), Glide = 0.12f, Attack = 0.002f, Decay = 0.3f, Gain = 0.12f, Send = 0.2f });
        Enqueue(now, NoteSpec.Noise(300, 6000, 0.2f, q: 1.2f) with { Attack = 0.12f, Decay = 0.15f, Gain = 0.07f, Send = 0.3f });
        // The tonic, its fifth and the octave in any scale (the fifth is degree 4 of seven, 3 of a pentatonic).
        ReadOnlySpan<(int Degree, float Pan)> chord = [(0, -0.3f), (len == 5 ? 3 : 4, 0.3f), (len, 0f)];
        foreach (var (degree, pan) in chord)
        {
            Enqueue(now + Frames(0.08f), NoteSpec.Bell(PitchHz(arriving, degree, 1), ratio: 2f, index: 1.1f, indexDecay: 0.25f) with { Attack = 0.003f, Decay = 1.1f, Gain = 0.07f, Pan = pan, Send = 0.45f });
        }
    }

    /// <summary>A steered cue voice if it is still the one we started (not stolen, not released), else null.</summary>
    private static Voice? Steered(Voice? v, int generation) => v != null && v.Active && v.Generation == generation && !v.Released ? v : null;

    /// <summary>Releases a steered cue voice (if it is still ours) and forgets it.</summary>
    private static void ReleaseSteered(ref Voice? v, int generation)
    {
        Steered(v, generation)?.Release();
        v = null;
    }

    private void ReleaseFall()
    {
        ReleaseSteered(ref _fallLeft, _fallLeftGeneration);
        ReleaseSteered(ref _fallRight, _fallRightGeneration);
        ReleaseSteered(ref _fallNoise, _fallNoiseGeneration);
    }

    /// <summary>Starts (held, its level smoothed over T60 60 ms) or steers one of the fall's voices to <paramref name="level"/>.</summary>
    private Voice? SteerFallVoice(ref Voice? slot, ref int generation, NoteSpec spec, float level)
    {
        var v = Steered(slot, generation);
        if (v == null)
        {
            v = StartVoice(spec with { Attack = 0.06f, Sustain = 1f, Decay = 0.1f, Hold = 3600f, Release = 0.25f, Gain = level, Group = GroupSfx }, 0);
            if (v == null) return null;
            v.LevelK = 1f - Coef(0.06f);
            slot = v;
            generation = v.Generation;
        }

        v.LevelTarget = level;
        return v;
    }

    /// <summary>The warning rumble and the fall's voices release themselves when their methods stop being called (a dropped cue never drones on).</summary>
    private void ReleaseStaleHazardVoices()
    {
        var timeout = (long)(SteeredCueTimeoutSeconds * SampleRateHz);
        if (_warnVoice != null && Frame - _lastWarnFrame > timeout) ReleaseSteered(ref _warnVoice, _warnGeneration);
        if ((_fallLeft != null || _fallRight != null || _fallNoise != null) && Frame - _lastFallFrame > timeout) ReleaseFall();
    }

    // ---------------------------------------------------------------- interface effects (tempo-locked)

    /// <summary>
    /// Arrival: a warm chord, then a second, softer chime ≈ 120 ms later. On the playing music's grid, but in the key of the
    /// world being arrived at (after <see cref="SetWorld"/>, the old world plays on, ducked, for at most a beat).
    /// </summary>
    public void Arrive()
    {
        var at = NextGridFrame();
        var drop = ArrivalDrop();
        DuckMusic(0.35f, 0.45f);
        if (drop >= 0)
        {
            // A festival build is being released (AD-52): the cue duck (this one and the landing's) ends at the drop and lets
            // the music straight back in, so the drop lands at full level instead of swelling up out of the duck.
            _duckUntil = Math.Min(_duckUntil, drop);
            _duckReleaseSeconds = DropDuckReleaseSeconds;
        }

        // In the arriving world's key, unless the minimum dwell holds its music back (AD-79): then in the key still playing.
        var target = _decks[_current];
        var arriving = target.Deferred && target.Origin > at ? ClockAt(at).Profile : target.Profile;
        LastArrival = (at, arriving.Root);
        int[] chord = [0, 2, 4];
        for (var i = 0; i < chord.Length; i++)
        {
            Enqueue(at, ArriveTone(NoteSpec.Tone(Wave.Triangle, PitchHz(arriving, chord[i], 0)) with
            {
                Attack = 0.012f, Decay = 1.6f, Gain = 0.075f, ToneHz = 1900, Pan = -0.35f + 0.35f * i, Send = 0.4f,
            }));
        }

        Enqueue(at, NoteSpec.Tone(Wave.Sine, PitchHz(arriving, 0, -1)) with { Attack = 0.012f, Decay = 1.2f, Gain = 0.07f, Send = 0.2f });
        Enqueue(at + Frames(0.12f), Drier(NoteSpec.Bell(PitchHz(arriving, arriving.Scale.Length, 1), ratio: 3.5f, index: 1.4f, indexDecay: 0.3f) with
        {
            Attack = 0.003f, Decay = 1.4f, Gain = 0.05f, Pan = 0.2f, Send = 0.5f,
        }, ArriveBellSend));
    }

    /// <summary>Selection: a small high bell tick.</summary>
    public void Select()
    {
        Enqueue(NextGridFrame(), NoteSpec.Bell(PitchHz(4, 2), ratio: 2f, index: 0.9f, indexDecay: 0.08f) with { Attack = 0.002f, Decay = 0.4f, Gain = 0.06f, Send = 0.25f });
    }

    /// <summary>Inspection: two bell notes rising a third, a 32nd note apart.</summary>
    public void Inspect()
    {
        var at = NextGridFrame();
        Enqueue(at, NoteSpec.Bell(PitchHz(2, 1), ratio: 2f, index: 1f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.5f, Gain = 0.06f, Pan = -0.15f, Send = 0.3f });
        Enqueue(at + GridStepFrames(at), NoteSpec.Bell(PitchHz(4, 1), ratio: 2f, index: 1f, indexDecay: 0.12f) with { Attack = 0.002f, Decay = 0.6f, Gain = 0.06f, Pan = 0.15f, Send = 0.3f });
    }

    /// <summary>Opening: a rising three-note figure over a soft whoosh.</summary>
    public void Open()
    {
        var at = NextGridFrame();
        var step = GridStepFrames(at);
        int[] degrees = [0, 2, 4];
        for (var i = 0; i < degrees.Length; i++)
        {
            Enqueue(at + step * i, NoteSpec.Tone(Wave.SoftSquare, PitchHz(degrees[i], 1)) with
            {
                Attack = 0.003f, Decay = 0.45f, Gain = 0.045f, ToneHz = 2200, Pan = -0.2f + 0.2f * i, Send = 0.3f,
            });
        }

        Enqueue(at, NoteSpec.Noise(800, 2600, 0.3f, q: 1.4f) with { Attack = 0.05f, Decay = 0.35f, Gain = 0.05f, Send = 0.25f });
    }

    /// <summary>Refusal: two gentle, muffled notes stepping down (never harsh).</summary>
    public void Deny()
    {
        var at = NextGridFrame();
        Enqueue(at, NoteSpec.Tone(Wave.SoftSquare, PitchHz(2, 0)) with { Attack = 0.004f, Decay = 0.22f, Gain = 0.07f, ToneHz = 900, Send = 0.12f });
        Enqueue(at + GridStepFrames(at), NoteSpec.Tone(Wave.SoftSquare, PitchHz(0, 0)) with { Attack = 0.004f, Decay = 0.3f, Gain = 0.07f, ToneHz = 800, Send = 0.12f });
    }

    /// <summary>A bell-flower note (e.g. walking past an audio file): scale degree <paramref name="index"/> (wraps through two octaves).</summary>
    public void Chime(int index)
    {
        var len = CurrentScale.Length;
        var degree = ((index % (2 * len)) + 2 * len) % (2 * len); // a true modulo, so negative indices wrap too
        // A scattered but repeatable place: one of 7 pan positions −0.5…+0.5 (37 is coprime with 7, so neighbouring
        // indices land in different positions).
        var pan = (((index * 37) % 7 + 7) % 7 - 3) / 6f;
        Enqueue(NextGridFrame(), NoteSpec.Bell(PitchHz(degree, 1), ratio: 1.4f, index: 2f, indexDecay: 0.4f) with { Attack = 0.003f, Decay = 1.8f, Gain = 0.06f, Pan = pan, Send = 0.45f });
    }

    // ---------------------------------------------------------------- the bell tower (PLANET-56)

    /// <summary>The bell tower's partials as (scale degree, octave, gain, decay seconds) of its strike: a hum an octave below
    /// the tonic, the tonic, the third and fifth of the scale above it, and the octave (a church bell's hum, prime, tierce,
    /// quint and nominal, in the world's own scale). Gains and decays by ear, 2026-11-17.</summary>
    private static readonly (int Degree, int Octave, float Gain, float Decay)[] BellPartials =
    [
        (0, -1, 0.075f, 5.5f), (0, 0, 0.085f, 4.5f), (2, 0, 0.035f, 2.6f), (4, 0, 0.03f, 2.2f), (0, 1, 0.045f, 1.6f),
    ];

    /// <summary>The answering strike (the bell swinging back) is this much quieter than the first.</summary>
    private const float BellAnswerGain = 0.55f;

    /// <summary>The music ducks this deep (fraction kept) for this long under the toll, seconds: the bell is the event.</summary>
    private const float BellDuckDepth = 0.5f, BellDuckSeconds = 1.4f;

    /// <summary>The last toll's first strike (frame) and every note it struck (MIDI), for tests; (−1, empty) before any.</summary>
    public (long Frame, IReadOnlyList<int> MidiNotes) LastBellToll { get; private set; } = (-1, []);

    /// <summary>
    /// The bell tower rung (PLANET-56, a jump and twirl under the bell): a big bell's strike on the music's next 32nd note,
    /// in the world's key, and its answer a beat later a fifth up as the bell swings back — then both ring on for seconds
    /// while the music ducks a little. Each partial is an FM bell (inharmonic, so it sounds struck, not played) with a
    /// short bright clang at the strike. Call it once per ring; a ring while the last still sounds simply strikes again.
    /// </summary>
    public void BellToll()
    {
        var at = NextGridFrame();
        var beat = GridStepFrames(at) * 8; // a beat: eight 32nd notes
        DuckMusic(BellDuckDepth, BellDuckSeconds);
        var profile = ClockAt(at).Profile;
        var notes = new List<int>();
        void Strike(long frame, int shift, float level, float pan)
        {
            foreach (var (degree, octave, gain, decay) in BellPartials)
            {
                var midi = profile.Root + 12 * octave + ScaleNote(profile.Scale, degree + shift);
                notes.Add(midi);
                Enqueue(frame, BellTollPartial(NoteSpec.Bell(MidiHz(midi), ratio: 1.41f, index: 1.4f, indexDecay: 0.5f) with
                {
                    Attack = 0.002f, Decay = decay, Gain = gain * level, Pan = pan, Send = 0.55f, ToneHz = 6000,
                }));
            }

            // The clang: a short bright burst at the strike.
            Enqueue(frame, BellTollClang(NoteSpec.Noise(2500, 5000, 0.04f, q: 2.5f) with { Attack = 0.0005f, Decay = 0.06f, Gain = 0.05f * level, Pan = pan, Send = 0.3f }));
        }

        Strike(at, 0, 1f, -0.1f);
        Strike(at + beat, 4, BellAnswerGain, 0.15f);
        LastBellToll = (at, notes);
    }

    // ---------------------------------------------------------------- the compatibility facade (before the split, 2026-11-30)

    /// <summary>
    /// A synth for playing scores (<see cref="SynthEngine.PlayScore"/>) with nothing else: its generated music is silent
    /// from the first frame (both decks stopped). Cues and the mixer controls work as on any SkySynth; for a host's own
    /// music alone, a plain <see cref="SynthEngine"/> is the same sound without FileScape's repertoire. Rates from 8 kHz;
    /// the seed chooses the noise (drums, breath) and nothing else in a score.
    /// </summary>
    public static SkySynth ForScores(int seed = 72, int sampleRateHz = DefaultSampleRateHz)
    {
        var s = new SkySynth(seed, KeyPalette.Hearth, sampleRateHz);
        foreach (var d in s._decks)
        {
            d.Live = false;
            d.Fade = d.FadeTarget = 0;
        }

        return s;
    }

    /// <summary>The engine's offline score render (<see cref="SynthEngine.RenderScore(SketchScore, int, int)"/>), under its name before the split.</summary>
    public static float[] RenderSketch(SketchScore score, int sampleRateHz = DefaultSampleRateHz, int seed = 72) => RenderScore(score, sampleRateHz, seed);

    /// <summary>The engine's offline score render with aurora features off (<see cref="SynthEngine.RenderScore(SketchScore, AuroraFeatures, int, int)"/>), under its name before the split.</summary>
    public static float[] RenderSketch(SketchScore score, AuroraFeatures auroraOff, int sampleRateHz = DefaultSampleRateHz, int seed = 72) =>
        RenderScore(score, auroraOff, sampleRateHz, seed);

    /// <summary>Builds the written pieces ahead (<see cref="WarmUp"/>), outside a host's audio lock (the Godot adapter calls it in <c>_Ready</c>).</summary>
    public override void Prepare() => WarmUp();

    /// <summary>
    /// The music's state as a JSON object (AD-79; the Godot adapter's <c>MusicStateJson</c>): the activity, the identity
    /// chosen for the place (and its key: root, mode) and the one sounding (playing, playingRoot), whether a change waits
    /// for the dwell, how long the sounding music has played, its bar, the piece's variation, the tempo, the voices, the
    /// hub's theme and the written piece sounding. The field names and their order are FileScape's probes' contract.
    /// </summary>
    public override string DescribeStateJson()
    {
        var key = Key;
        return FormattableString.Invariant($"{{\"experience\":\"{Experience}\",\"identity\":\"{Identity}\",\"playing\":\"{PlayingIdentity}\",\"placeScore\":\"{Place.Score}\",\"held\":{(ChangeHeld ? "true" : "false")},\"playingFor\":{PlayingFor.TotalSeconds:0.000},\"bar\":{PlayingBar},\"variation\":{PieceVariation},\"root\":{key.RootMidiNote},\"mode\":\"{key.Mode}\",\"playingRoot\":{PlayingKey.RootMidiNote},\"bpm\":{TempoBeatsPerMinute:0.#},\"voices\":{ActiveVoices},\"musicVoices\":{ActiveMusicVoices},\"frames\":{FramesRendered},\"hubTheme\":\"{HubTheme}\",\"piece\":\"{PlayingPieceName ?? ""}\"}}");
    }

    // ---------------------------------------------------------------- the engine's render hooks (RenderBlock's order)

    /// <summary>The decks' notes due in this block (after a host score's, before the engine starts due notes).</summary>
    protected override void OnScheduleBlock(long blockEnd) => ScheduleMusic(blockEnd);

    /// <summary>
    /// After this block's notes have started and before any voice renders: the flight wind and the hazard cues' steered
    /// voices release themselves when their methods stopped being called (a release earlier would let a just-started
    /// voice be stolen).
    /// </summary>
    protected override void OnNotesStarted(long blockEnd)
    {
        if (_flyVoice != null && Frame - _lastFlyFrame > (long)(FlyTimeoutSeconds * SampleRateHz))
        {
            if (_flyVoice.Active && _flyVoice.Generation == _flyGeneration) _flyVoice.Release();
            _flyVoice = null;
        }

        ReleaseStaleHazardVoices();
    }

    /// <summary>
    /// The music buses' gains at the block's start and end (the engine has set the effects bus to 1 and the others to 0):
    /// the cue duck, each deck's equal-power crossfade and level, the decks' sidechain pump and the flight layer. The
    /// expressions and their order are those of the one-class synth (they fix the floats).
    /// </summary>
    protected override void OnBusGains(Span<float> atStart, Span<float> atEnd, int frames)
    {
        var g0 = atStart;
        var g1 = atEnd;
        var n = frames;
        var blockEnd = Frame + n;

        // The cue duck: towards its depth while a cue sounds, back up over ≈ 0.25 s after it.
        var music0 = Clamp01(MusicVolume) * (1f - _duck);
        var duckTarget = Frame < _duckUntil ? _duckDepth : 0f;
        var duckTau = duckTarget > _duck ? MathF.Max(MinDuckAttackSeconds, _duckAttackSeconds) : _duckReleaseSeconds;
        // Exponential smoothing over the block's n frames with time constant duckTau (closes 63 % per tau, whatever the block size).
        _duck += (duckTarget - _duck) * (1f - MathF.Exp(-n / (duckTau * SampleRateHz)));
        var music1 = Clamp01(MusicVolume) * (1f - _duck);
        // Each deck's fade moves linearly (in over DeckFadeInSeconds, out over ThemeCrossfade); its gain follows the
        // equal-power law sin(fade · π/2), so a fade sounds even rather than dipping in the middle.
        for (var d = 0; d < 2; d++)
        {
            var deck = _decks[d];
            g0[d] = MathF.Sin(deck.Fade * MathF.PI * 0.5f) * music0 * deck.Level;
            var step = deck.FadeTarget > deck.Fade ? _fadeInStepPerFrame : _fadeOutStepPerFrame;
            deck.Fade = MoveTowards(deck.Fade, deck.FadeTarget, step * n);
            g1[d] = MathF.Sin(deck.Fade * MathF.PI * 0.5f) * music1 * deck.Level;
            // The deck's pumped voices follow its sidechain (1 when the arrangement does not pump).
            g0[d + GroupPumpOffset] = g0[d] * PumpGain(deck, Frame);
            g1[d + GroupPumpOffset] = g1[d] * PumpGain(deck, blockEnd);
        }

        g0[GroupFlight] = _flight * music0;
        _flight += (_flightTarget - _flight) * (1f - MathF.Pow(1f - _flightK, n)); // n frames of the per-frame smoothing at once
        g1[GroupFlight] = _flight * music1;
    }


    /// <summary>
    /// The frame of a deck's sixteenth <paramref name="step"/> (counted from its origin, its first downbeat), at the deck's
    /// tempo from its clock's anchor (the origin, or the beat where a tempo change took effect: <see cref="Deck.AnchorStep"/>).
    /// Rounded up, less a hair (1e-6 frames) so a product that lands a rounding error above a whole frame does not slip a
    /// frame late. Every frame is one product from one integer anchor, so the clock never drifts however often it changes.
    /// </summary>
    private static long StepFrame(Deck d, long step) => d.AnchorStep == 0
        ? d.Origin + (long)Math.Ceiling(step * d.FramesPerSixteenth - 1e-6)
        : d.AnchorFrame + (long)Math.Ceiling((step - d.AnchorStep) * d.FramesPerSixteenth - 1e-6);

    /// <summary>The frame a deck's clock counts from: its origin, or the beat of its latest tempo change (always a point of its grid).</summary>
    private static long ClockAnchor(Deck d) => d.AnchorStep == 0 ? d.Origin : d.AnchorFrame;

    /// <summary>
    /// The deck whose clock is the music's at <paramref name="frame"/>: the current deck once its first downbeat has come,
    /// otherwise the deck it is taking over from (which plays up to that downbeat).
    /// </summary>
    private Deck ClockAt(long frame)
    {
        var current = _decks[_current];
        return frame >= current.Origin ? current : _decks[1 - _current];
    }

    /// <summary>The next point of the playing music's 32nd-note grid at or after the render cursor.</summary>
    private long NextGridFrame()
    {
        var d = ClockAt(Frame);
        var anchor = ClockAnchor(d);
        var half = d.GridFramesPerSixteenth / 2;
        var k = (long)Math.Ceiling((Frame - anchor) / half - 1e-9);
        var at = Math.Max(Frame, anchor + (long)Math.Ceiling(k * half - 1e-6));
        // A takeover's first downbeat is itself a point of the old grid; never wait past it onto the old grid.
        var next = _decks[_current];
        return next.Origin > Frame && at > next.Origin ? next.Origin : at;
    }

    /// <summary>One 32nd note of the music playing at <paramref name="frame"/>, in frames.</summary>
    private long GridStepFrames(long frame) => (long)Math.Round(ClockAt(frame).GridFramesPerSixteenth / 2);

    /// <summary>The scale of the music playing now: every effect is pitched in it.</summary>
    private int[] CurrentScale => ClockAt(Frame).Profile.Scale;

    private float PitchHz(int degree, int octave) => PitchHz(ClockAt(Frame).Profile, degree, octave);

    private static float PitchHz(Profile p, int degree, int octave) => MidiHz(p.Root + 12 * octave + ScaleNote(p.Scale, degree));

    /// <summary>Semitones above the root of scale degree <paramref name="degree"/>; degrees beyond the scale (or negative) wrap into other octaves.</summary>
    private static int ScaleNote(int[] scale, int degree)
    {
        var len = scale.Length;
        var oct = (int)Math.Floor(degree / (double)len);
        return scale[degree - oct * len] + 12 * oct;
    }

    private static float MoveTowards(float x, float target, float step) => x < target ? MathF.Min(target, x + step) : MathF.Max(target, x - step);
}
