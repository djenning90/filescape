using FileScape.Synth.Compositions;
using FileScape.Synth.Scores;
using FileScape.Synth.Theory;

namespace FileScape.Synth;

// T2 (2026-12-01): changes to the music already playing, on its own deck, without starting a new world.
//   - Live tempo: a new TempoScale reaches a running deck at its next beat (RetimeAtBeat). The clock is re-anchored on
//     that beat, so nothing already played moves, the step numbering (bars, cycles, memory, drops, fills) is untouched
//     and every later frame is one product from one integer anchor (no drift however often it changes).
//   - In-place key change: ChangeKey moves the music playing to another palette's key at its next bar line, keeping its
//     position, arrangement, variations, random stream and tempo; SetPalette keeps FileScape's game semantics (a new world).
// The policy for hosts is docs/fileScape-bank-tempo.md. What a change here must preserve: FileScape never sets TempoScale
// and never calls ChangeKey, so neither path may run at the defaults (the golden file proves it); Render must not
// allocate (the retimed notes use a fixed per-deck buffer, the key change's profile is built when it is asked for).
public sealed partial class SkySynth
{
    /// <summary>Capacity of a deck's buffer of queued notes moved to a new tempo (<see cref="RetimeAtBeat"/>); a note beyond it keeps its frame.</summary>
    private const int MaxRetimedNotes = 128;

    /// <summary>
    /// The most bar lines a key change waits at for its deck's queued phrases to finish (<see cref="TryChangeKey"/>): a
    /// figure begun in one key ends in it, and the longest (a band motif, a gateway call) spans two bars from a phrase start.
    /// At the bar line after this many it changes anyway (anything still queued keeps the old key).
    /// </summary>
    private const int KeyChangeMostBarsWaited = 2;

    /// <summary>
    /// How close to an equal-tempered note a queued note's frequency must be to count as pitched in the key, semitones
    /// (0.02 = 2 cents): every key-pitched note is <see cref="SynthEngine.MidiHz"/> of a whole note (or an octave of it);
    /// the kit's fixed tones (the kick's 190 Hz, its 48 Hz tail, …) and detuned layers are further off.
    /// </summary>
    private const float KeyedPitchToleranceSemitones = 0.02f;

    /// <summary>
    /// A key change waiting for its bar line: the new palette, the deck's key profile in it (built when asked for, so the
    /// change allocates nothing in Render), and the deck's world key in it (its identity for memory and same-world checks).
    /// </summary>
    private sealed record KeyChange(KeyPalette Palette, Profile Profile, long WorldKey);

    /// <summary>The palette a deck is heading for: a waiting <see cref="ChangeKey"/>'s, otherwise its own.</summary>
    private static KeyPalette HeadingPalette(Deck d) => d.PendingKey?.Palette ?? d.Palette;

    /// <summary>The world key a deck is heading for: a waiting <see cref="ChangeKey"/>'s, otherwise its own.</summary>
    private static long HeadingWorldKey(Deck d) => d.PendingKey?.WorldKey ?? d.WorldKey;

    /// <summary>
    /// The key profile a world plays in on a palette: the identity's (the palette's root, and its mode unless the score has
    /// its own); the star chart's Dorian from any place (AD-79); a hub starter theme's piece in the place's root and the
    /// piece's mode (AD-95).
    /// </summary>
    private static Profile ProfileFor(MusicIdentity id, KeyPalette palette, ExperiencePiece? piece, bool hubPiece)
    {
        if (hubPiece) return HubPieceProfile(palette, piece!.Mode);
        if (piece is { Mode: DiatonicMode.Dorian }) return OverviewDorianProfiles[(int)palette];
        return KeyProfiles[(int)id][(int)palette];
    }

    /// <summary>
    /// The key profile a world plays in on <paramref name="palette"/> under the arrangement of
    /// <paramref name="arrangementPalette"/> (<paramref name="arrangement"/>, that palette's <see cref="ProfileFor"/>): a
    /// written piece as it starts in <paramref name="palette"/>; the arrangement itself in its own palette; otherwise the
    /// arrangement (progression, pad, densities) with the new key's root, scale and mode. Used by <see cref="ChangeKey"/>
    /// and by <see cref="Configure"/> for a world remembered after one (DECKS-1); built outside Render (it may allocate).
    /// </summary>
    private static Profile KeyedProfile(MusicIdentity id, KeyPalette palette, Profile arrangement, KeyPalette arrangementPalette, ExperiencePiece? piece)
    {
        if (piece != null) return ProfileFor(id, palette, piece, hubPiece: id == MusicIdentity.Hub);
        if (palette == arrangementPalette) return arrangement;
        var key = KeyProfiles[(int)id][(int)palette];
        return arrangement with { Root = key.Root, Scale = key.Scale, Mode = key.Mode };
    }

    // ---------------------------------------------------------------- live tempo

    /// <summary>
    /// Takes <see cref="SynthEngine.TempoScale"/> into a deck's clock if <paramref name="step"/>'s frame
    /// <paramref name="at"/> (the deck's next step to schedule, at or after the render cursor) is a beat: the clock is
    /// re-anchored there (that beat keeps its frame, later steps follow at the new tempo), and the deck's notes already
    /// queued after it (motif tails, stabs, the second half of a figure) are moved by the same ratio, their holds too, so
    /// the phrase in flight continues at the new tempo. Not on a deck that is ending (its successor's downbeat is fixed),
    /// nor before a drop already placed on the old clock (<see cref="Deck.TempoHoldStep"/>). Slower: the pad is struck
    /// again on this beat (its hold, in seconds, would end before its chord does); faster: the pad already sounding
    /// overhangs the next chord by what is left of its hold, as a chord change's release does.
    /// </summary>
    private void RetimeAtBeat(Deck d, long at)
    {
        var step = d.NextStep;
        if (d.StopFrame != long.MaxValue || Mod(step, d.StepsPerBeat) != 0 || d.TempoHoldStep > step) return;
        var oldFramesPerSixteenth = d.FramesPerSixteenth;
        if (step != 0)
        {
            d.AnchorFrame = at;
            d.AnchorStep = step;
        }

        ApplyTempo(d);
        if (step == 0) return; // not started: its first downbeat (the origin) stays, and nothing of it is queued yet
        var ratio = d.FramesPerSixteenth / oldFramesPerSixteenth;
        d.RetimedCount = 0;
        RemovePending((Deck: d, At: at), static (frame, note, s) =>
        {
            if (frame <= s.At || !s.Deck.Owns(note.Group) || s.Deck.RetimedCount == s.Deck.Retimed.Length) return false;
            s.Deck.Retimed[s.Deck.RetimedCount++] = (frame, note);
            return true;
        });
        for (var i = 0; i < d.RetimedCount; i++)
        {
            var (frame, note) = d.Retimed[i];
            var moved = at + (long)Math.Round((frame - at) * ratio);
            Enqueue(moved, note.Hold > 0 ? note with { Hold = (float)(note.Hold * ratio) } : note);
        }

        // Kicks already registered as the sidechain's triggers moved with their notes.
        if (d.PumpLast > at) d.PumpLast = at + (long)Math.Round((d.PumpLast - at) * ratio);
        if (d.PumpPrev > at) d.PumpPrev = at + (long)Math.Round((d.PumpPrev - at) * ratio);
        if (ratio > 1) d.NeedChord = true;
    }

    // ---------------------------------------------------------------- in-place key change

    /// <summary>
    /// Moves the music playing to <paramref name="palette"/>'s key in place, at its next bar line: the same deck, position,
    /// arrangement (progression, pad, groove, the cycle's variation), random stream and tempo, only the key's root and
    /// scale change (a written piece, an experience's or a hub starter theme's, keeps its own mode and is transposed to the
    /// new root). It waits at most <see cref="KeyChangeMostBarsWaited"/> further bar lines while a figure begun in the old
    /// key is still queued, so no phrase is split between keys. At the change the deck's sounding notes are released (their
    /// own release tails) and the pad is struck in the new key. Before the first downbeat of the music it applies there.
    /// The place (<see cref="Place"/>) takes the palette at once, so the world's music comes back in it after an experience
    /// or a return (resuming where it was, with its own arrangement: the remembered position carries it, DECKS-1);
    /// <see cref="PlayingPalette"/> and <see cref="PlayingKey"/> follow at the bar line
    /// (<see cref="PendingKeyPalette"/> until then). Asking for the key playing cancels a waiting change. The place's world
    /// is remembered in the key asked for however the call and an activity change interleave (DECKS-2): a world deck that
    /// is still ending into an experience takes the change too, so it remembers its position under the new key. FileScape's
    /// arrivals use <see cref="SetWorld(MusicPlace)"/> and <see cref="SetPalette"/> (a new world); this is the
    /// playground's and other hosts' key control. Call it between renders.
    /// </summary>
    public void ChangeKey(KeyPalette palette)
    {
        var from = _place.Palette;
        _place = _place with { Palette = palette };
        if (_experience != MusicExperience.World && from != palette)
        {
            // The world's music is remembered under its key: it is now in this one, so it resumes when the experience ends.
            Rekey(WorldKeyOf(_place.Score, from, _place, _hubTheme), WorldKeyOf(_place.Score, palette, _place, _hubTheme));
        }

        // The place's world still ending (an experience or a new deck began, it has not reached its stop frame, so it has
        // not remembered its position yet): it heads for the new key too, so it is remembered under it (DECKS-2).
        var ending = _decks[1 - _current];
        if (ending is { Live: true } && ending.StopFrame != long.MaxValue && ending.Identity == _place.Score && SameSpot(ending.Place, _place) && HeadingPalette(ending) == from)
        {
            RequestKey(ending, palette);
        }

        RequestKey(_decks[_current], palette);
    }

    /// <summary>
    /// Points a deck's waiting key change at <paramref name="palette"/>: nothing when it is heading there already; none
    /// when that is the key it plays (back before the change came); otherwise a change built now (its profile under the
    /// deck's own arrangement, <see cref="KeyedProfile"/>), so applying it allocates nothing in Render.
    /// </summary>
    private void RequestKey(Deck d, KeyPalette palette)
    {
        if (palette == HeadingPalette(d)) return;
        if (palette == d.Palette)
        {
            d.PendingKey = null; // back to the key playing before the change came: nothing to change
            return;
        }

        var profile = KeyedProfile(d.Identity, palette, d.ArrangementProfile, d.ArrangementPalette, d.Piece);
        d.PendingKey = new KeyChange(palette, profile, WorldKeyOf(d.Identity, palette, d.Place with { Palette = palette }, _hubTheme));
        d.KeyChangeBarsWaited = 0;
    }

    /// <summary>The palette a <see cref="ChangeKey"/> is waiting to move the current world's music to at its next bar line, or null.</summary>
    public KeyPalette? PendingKeyPalette => _decks[_current].PendingKey?.Palette;

    /// <summary>Moves a remembered world's position and arrangement from one key to another (most recent first), if it is remembered.</summary>
    private void Rekey(long from, long to)
    {
        var i = 0;
        while (i < _memoryCount && _memory[i].Key != from) i++;
        if (i == _memoryCount) return;
        var (_, position, arrangement) = _memory[i];
        for (; i + 1 < _memoryCount; i++) _memory[i] = _memory[i + 1];
        _memoryCount--;
        Remember(to, position, arrangement);
    }

    /// <summary>
    /// At a bar line of the deck's music (or its first downbeat), applies its waiting key change, unless a pitched note of
    /// the deck is still queued from before it and the change has not yet waited <see cref="KeyChangeMostBarsWaited"/> bar
    /// lines. Called at the top of each step, before anything of the step is scheduled.
    /// </summary>
    private void TryChangeKey(Deck d, long step)
    {
        var abs = step - d.IntroSteps + d.StepOffset;
        if (step != 0 && (step < d.IntroSteps || Mod(abs, 16) != 0)) return;
        var at = StepFrame(d, step);
        d.TonalQueued = false;
        // A scan, not a removal: the engine's pending list is reached through RemovePending only, and nothing matches.
        RemovePending((Deck: d, At: at), static (frame, note, s) =>
        {
            if (frame >= s.At && s.Deck.Owns(note.Group) && IsKeyedPitch(note)) s.Deck.TonalQueued = true;
            return false;
        });
        if (d.TonalQueued && d.KeyChangeBarsWaited++ < KeyChangeMostBarsWaited) return;
        ApplyKeyChange(d, step);
    }

    /// <summary>Whether a note is pitched in a key (a whole equal-tempered note, within <see cref="KeyedPitchToleranceSemitones"/>), not a drum's fixed tone or noise.</summary>
    private static bool IsKeyedPitch(NoteSpec note)
    {
        if (note.Wave == Wave.Noise || !(note.FreqHz > 0)) return false;
        var semitones = 12f * MathF.Log2(note.FreqHz / 440f);
        return MathF.Abs(semitones - MathF.Round(semitones)) < KeyedPitchToleranceSemitones;
    }

    /// <summary>
    /// The key change itself, on <paramref name="step"/> (a bar line, before its notes): the deck's palette, key profile,
    /// world key and a piece's transposition; its sounding notes released (not its build riser) and its pad struck again;
    /// no glide from an old-key note. It resets the hazard drone's timer as Configure does, but the drone never sounds
    /// (DECKS-3, an open pre-existing defect awaiting David's decision), so nothing is restruck. Into a scale of another length the
    /// melodic state is folded into the new scale and the cycle's theme notes are rebuilt with the variation they have.
    /// Position, arrangement, random stream, development and clock are untouched.
    /// </summary>
    private void ApplyKeyChange(Deck d, long step)
    {
        var change = d.PendingKey!;
        d.PendingKey = null;
        var oldLength = d.Profile.Scale.Length;
        d.Palette = change.Palette;
        d.Place = d.Place with { Palette = change.Palette };
        d.Profile = change.Profile;
        d.WorldKey = change.WorldKey;
        d.ScoreTranspose = TransposeTo(d.Profile.Root);
        foreach (var v in Voices)
        {
            if (v.Active && !v.Released && d.Owns(v.Group) && v != d.Riser) v.Release();
        }

        d.NeedChord = true;
        d.DroneUntil = long.MinValue; // as Configure; the drone is never struck (DECKS-3, open), so this changes nothing heard
        d.LastLeadEnd = long.MinValue;
        var length = d.Profile.Scale.Length;
        if (length == oldLength) return;
        d.MelodyDegree = Math.Clamp(d.MelodyDegree, 0, 2 * length);
        d.CounterDegree = Math.Clamp(d.CounterDegree, 0, length + 3);
        d.SecondDegree = Math.Clamp(d.SecondDegree, -length, 2 * length);
        if (d.Piece != null || !d.CycleReady || step < d.IntroSteps) return;
        var abs = step - d.IntroSteps + d.StepOffset;
        var pos = (int)Mod(abs, CycleSixteenths);
        if (pos == 0) return; // OnStep builds the new cycle on this step anyway
        BuildCycle(d, (abs - pos) / CycleSixteenths, keep: d.Variation);
        while (d.NextNote < d.NoteCount && d.Notes[d.NextNote].Start < pos) d.NextNote++; // as a resume mid-cycle does
    }
}
