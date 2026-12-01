using FileScape.Synth.Compositions;
using FileScape.Synth.Scores;
using FileScape.Synth.Theory;

namespace FileScape.Synth;

/// <summary>
/// What the player is doing, for the music (AD-79): on a world (walking, jumping, flying between worlds), standing on the
/// overlook (or looking out from it, B, and through its telescope), or in the overview. The world's own music plays for
/// <see cref="World"/>; the others have their own pieces (<see cref="ExperiencePieces"/>), in the world's key.
/// </summary>
public enum MusicExperience
{
    /// <summary>The world's own music (its character's arrangement, AD-49/52/60/66): unchanged by AD-79.</summary>
    World,

    /// <summary>The overlook and its telescope: the Lydian overlook.</summary>
    Overlook,

    /// <summary>The overview (T): the star chart.</summary>
    Overview,
}

// AD-79 (PLANET-97, PLANET-98): the variation scheme's three questions, asked in order, and the minimum dwell.
//   1. Activity picks the piece: MusicExperience (World → the place's arrangement as before; Overlook → the Lydian overlook;
//      Overview → the star chart). A change of activity is heard at once (the next beat), never held by the dwell.
//   2. Place picks the key: the world's theme gives the root (the pieces are transposed into it); the overlook is always
//      Lydian; the overview always Dorian (AD-85; AD-79 had Ionian, or Dorian where the place's own key was Dorian already).
//   3. Visits pick the variation: as for the worlds (AD-49), the visits count starts a forgotten place on a later cycle and
//      a remembered one resumes where it was (for a piece, at its next section), and the pieces' variations take turns by cycle.
//   Minimum dwell: a world's music, once begun, keeps playing for at least MinimumDwell and then to its next two-bar
//   phrase boundary before another world replaces it, so quick hops between folders hear phrases, not fragments. Hazard
//   worlds and changes of activity are never held.
// The experience pieces play on a deck like any world (cross-fades, memory, the effects' grid in their tempo); their notes
// are the sketches' (SkySynth.Sketches.cs), scheduled a sixteenth at a time like every score.
public sealed partial class SkySynth
{
    /// <summary>
    /// The phrase the dwell completes, bars of the music playing (its own bars: in a half-time arrangement the theme's): two
    /// bars, the FileScape theme's motif.
    /// </summary>
    public const int DwellPhraseBars = 2;

    /// <summary>
    /// How long a world's music plays, at least, before another world replaces it (AD-79): a change requested sooner waits
    /// until this much has played and then for the music's next <see cref="DwellPhraseBars"/>-bar boundary (until then a
    /// further change only retargets it, and a change back cancels it). Zero (the default, as before AD-79) changes on the
    /// next beat. Never applies to a hazard world (either way), to a change of activity (<see cref="SetExperience"/>), or to
    /// the first change after the synth starts. A game host chooses it: FileScape uses 3.5 s, so every world's music plays
    /// at least its first two-bar phrase whatever its tempo (two bars last 3.8 s at 126 BPM, 5.1 s at the hub's 94, 6.2 s
    /// for the orchestra's half-time theme), and a quick hop waits at most ≈ 6 s for the new world's music.
    /// </summary>
    public TimeSpan MinimumDwell { get; set; } = TimeSpan.Zero;

    /// <summary>The current activity (<see cref="SetExperience"/>).</summary>
    public MusicExperience Experience => _experience;

    /// <summary>The place the last <see cref="SetWorld(MusicPlace)"/> named (visits clamped to ≥ 1): its music plays for <see cref="MusicExperience.World"/>.</summary>
    public MusicPlace Place => _place;

    /// <summary>A world change is waiting for the dwell (the music playing now is the previous world's; the next starts at its phrase boundary).</summary>
    public bool ChangeHeld => _decks[_current] is { Deferred: true } d && d.Origin > Frame;

    /// <summary>How long the music playing now has played since its first downbeat (0 before any), for probes and tests.</summary>
    public TimeSpan PlayingFor
    {
        get
        {
            var d = ClockAt(Frame);
            return Frame <= d.Origin ? TimeSpan.Zero : TimeSpan.FromSeconds((Frame - d.Origin) / (double)SampleRateHz);
        }
    }

    /// <summary>The identity of the music sounding now (the previous world's while a change waits for its downbeat).</summary>
    public MusicIdentity PlayingIdentity => ClockAt(Frame).Identity;

    /// <summary>The key of the music sounding now (<see cref="Key"/> is the current world's, which a held change has not started yet).</summary>
    public MusicalKey PlayingKey => ToKey(ClockAt(Frame).Profile);

    /// <summary>The palette (key) of the music sounding now.</summary>
    public KeyPalette PlayingPalette => ClockAt(Frame).Palette;

    /// <summary>The last <see cref="Arrive"/>: the frame its chord sounds and the key's root it sounds in (−1, −1 before any), for tests.</summary>
    public (long Frame, int RootMidi) LastArrival { get; private set; } = (-1, -1);

    private MusicExperience _experience = MusicExperience.World;
    private MusicPlace _place;

    /// <summary>
    /// Changes the activity (AD-79): the overlook and the overview play their pieces in the key of the place (the last
    /// <see cref="SetWorld(MusicPlace)"/>); back to <see cref="MusicExperience.World"/> the place's music
    /// returns, resuming where it was. <paramref name="visits"/> counts how often this experience has begun at this place (1
    /// the first time): a later visit starts the piece's next variation. Heard on the next beat (never held by the dwell).
    /// The same experience again does nothing.
    /// </summary>
    public void SetExperience(MusicExperience experience, int visits = 1)
    {
        if (experience == _experience) return;
        _experience = experience;
        var place = _place;
        var id = experience switch
        {
            MusicExperience.Overlook => MusicIdentity.Overlook,
            MusicExperience.Overview => MusicIdentity.Overview,
            _ => place.Score,
        };
        ChangeMusic(place, experience == MusicExperience.World ? place.Visits : visits, id, experienceChange: true);
    }

    /// <summary>The identities a place can have (every one but the experiences' pieces): the worlds' own music, AD-49 to AD-66.</summary>
    public static IReadOnlyList<MusicIdentity> WorldIdentities { get; } = [.. Enum.GetValues<MusicIdentity>().Where(i => !IsExperience(i))];

    /// <summary>The identities that play an experience's piece rather than a place's music.</summary>
    public static bool IsExperience(MusicIdentity id) => id is MusicIdentity.Overlook or MusicIdentity.Overview;

    /// <summary>
    /// The mode an identity is heard in at any place: the overlook Lydian (AD-79); the overview Dorian from every place
    /// (AD-85: DJ chose Star Chart Dorian as the overview's identity; AD-79 had given it Ionian except where the place was
    /// Dorian already). Locrian and Phrygian are never chosen. For a world identity, Ionian (unused). The place's palette
    /// gives the key's root elsewhere, never the mode.
    /// </summary>
    public static DiatonicMode ExperienceModeFor(MusicIdentity id) => id switch
    {
        MusicIdentity.Overlook => DiatonicMode.Lydian,
        MusicIdentity.Overview => DiatonicMode.Dorian,
        _ => DiatonicMode.Ionian,
    };

    /// <summary>The piece an experience identity plays at any place (null for a world identity).</summary>
    public static ExperiencePiece? PieceFor(MusicIdentity id) => id switch
    {
        MusicIdentity.Overlook => ExperiencePieces.Overlook,
        MusicIdentity.Overview => ExperiencePieces.Overview, // AD-85: Star Chart Dorian from every place
        _ => null,
    };

    /// <summary>
    /// Builds the written pieces the synth plays on demand (the experiences' pieces, the hub's starter themes and the mode
    /// sketches they are made from) now, so the first <see cref="SetExperience"/> or <see cref="SetHubTheme"/> does not
    /// build them. Their static initialisers took ≈ 65 ms (review SR-5, 2026-11-30), which a real-time host would otherwise
    /// spend inside its audio lock while the audio thread waits. Call it once at start-up from any thread, outside the
    /// audio lock (the Godot adapter does, in <c>_Ready</c>). It changes no sample: the pieces are the same whenever built.
    /// </summary>
    public static void WarmUp()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(ModeSketches).TypeHandle);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(StarterThemeScores).TypeHandle);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(ExperiencePieces).TypeHandle);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(StarterThemes).TypeHandle);
    }

    /// <summary>A change between these two is heard at once: a hazard world (danger, and the way out of it) or an experience's piece.</summary>
    private static bool BypassesDwell(MusicIdentity from, MusicIdentity to) =>
        IsExperience(from) || IsExperience(to) || from is MusicIdentity.Hazard or MusicIdentity.Abyss || to is MusicIdentity.Hazard or MusicIdentity.Abyss;

    /// <summary>
    /// The step of <paramref name="playing"/> at which a held change starts (AD-79): the first boundary of a
    /// <see cref="DwellPhraseBars"/>-bar phrase of its music at least <see cref="MinimumDwell"/> after its first downbeat; −1
    /// when it has already played that long (the change takes the next beat, as before).
    /// </summary>
    private long DwellEndStep(Deck playing)
    {
        if (MinimumDwell <= TimeSpan.Zero || !playing.Live) return -1;
        var dwellEnd = playing.Origin + (long)Math.Round(MinimumDwell.TotalSeconds * SampleRateHz);
        if (Frame >= dwellEnd) return -1;
        const int phrase = DwellPhraseBars * 16;
        var k = Math.Max(playing.NextStep, playing.IntroSteps);
        // Bounded: the phrase boundary is at most one phrase after the dwell's end.
        while (StepFrame(playing, k) < dwellEnd || Mod(k - playing.IntroSteps + playing.StepOffset, phrase) != 0) k++;
        return k;
    }

    /// <summary>Starts a held change on <paramref name="playing"/>'s next beat instead (a hazard world or an experience came in while it waited).</summary>
    private void PullIn(Deck pending, Deck playing)
    {
        var k = playing.NextStep;
        while (Mod(k, playing.StepsPerBeat) != 0) k++;
        var origin = StepFrame(playing, k);
        if (origin >= pending.Origin) return;
        playing.StopFrame = origin;
        pending.Origin = origin;
        pending.Deferred = false;
        _lastSwitchFrame = origin;
    }

    /// <summary>Semitones that bring a piece written on <see cref="ModeSketches.TonicMidi"/> to <paramref name="rootMidi"/>'s pitch class, within −6…+5 (the nearest).</summary>
    private static int TransposeTo(int rootMidi)
    {
        var shift = (int)Mod(rootMidi - ModeSketches.TonicMidi, 12);
        return shift > 5 ? shift - 12 : shift;
    }

    /// <summary>
    /// One sixteenth of an experience's piece (AD-79): every note of the cycle's variation that starts on it, transposed into
    /// the deck's key, into the deck's group. The deck's cycle and position come from its step and resume offset, as for every score.
    /// </summary>
    private void ScoreStep(Deck d, long step, long frame)
    {
        var piece = d.Piece!;
        var abs = step + d.StepOffset;
        var pos = (int)Mod(abs, CycleSixteenths);
        var cycle = (abs - pos) / CycleSixteenths;
        var variation = piece.VariationOf(cycle);
        if (pos == 0 || !d.CycleReady)
        {
            d.ScoreVariation = variation;
            var notes = piece.Steps(variation);
            d.NextNote = 0;
            while (d.NextNote < notes.Length && notes[d.NextNote].Step < pos) d.NextNote++; // resumed mid-cycle
            d.CycleReady = true;
        }

        var steps = piece.Steps(d.ScoreVariation);
        while (d.NextNote < steps.Length && steps[d.NextNote].Step == pos)
        {
            var note = steps[d.NextNote].Note;
            // Away from the written tempo (TempoScale) a written length follows the steps, so legato stays legato; at the
            // written tempo the note is passed on untouched.
            if (d.Bpm != d.Style.Bpm) note = note with { Length = note.Length * (d.Style.Bpm / (double)d.Bpm) };
            PlayWrittenNote(note, frame, d.Group, d.ScoreTranspose, layered: true);
            d.NextNote++;
        }

        d.Bar = pos / 16;
        d.InBar = pos % 16;
    }

    /// <summary>The name of the written piece sounding now (an experience's, or the hub's starter theme, AD-95), or null when the music is generated, for probes and tests.</summary>
    public string? PlayingPieceName => ClockAt(Frame).Piece?.Name;

    /// <summary>The variation of the piece playing now (−1 when the music is a world's), for probes and tests.</summary>
    public int PieceVariation => ClockAt(Frame) is { Piece: { } piece } d ? d.NextStep == 0 ? piece.VariationOf(d.StepOffset / CycleSixteenths) : d.ScoreVariation : -1;

    /// <summary>
    /// The bar of the music playing now (its cycle's bar, 0–15; −1 in an intro), for probes and tests; on the first downbeat,
    /// before its first step is played, the bar it starts in.
    /// </summary>
    public int PlayingBar => ClockAt(Frame) is var d && d.NextStep == 0 ? (d.IntroSteps > 0 ? -1 : (int)(Mod(d.StepOffset, CycleSixteenths) / 16)) : d.Bar;
}
