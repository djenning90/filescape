namespace FileScape.Synth;

/// <summary>
/// Where the music is: what a host tells <see cref="SkySynth.SetWorld(MusicPlace)"/> on every arrival. The synth knows
/// nothing about folders, planets or levels; the host translates its own places into this record (FileScape:
/// <c>WorldMusic.PlaceOf(PlanetTheme, WorldCharacter, visits)</c>).
/// <para>
/// Why it exists: it replaces FileScape's WorldCharacter inside the synth with only what the music reads. Two places
/// with the same palette, score, alternative-figure flag and memory id share their music: they are one "world" to the
/// synth (a sibling keeps the groove, a return resumes where it was left).
/// </para>
/// <para>
/// What a change must preserve: the synth packs Score, Palette, AltFigure and MemoryId into its world key (score in bits
/// 56+, palette 48–55, alternative figure bit 47, memory id below) and hashes that key into each deck's random stream, so
/// a host must reproduce FileScape's values exactly to keep its sound; record equality decides whether a repeated
/// <see cref="SkySynth.SetWorld(MusicPlace)"/> is the same arrival (ignored) or a new one at the same music (an arrival
/// fill), so every field, <see cref="Spot"/> included, takes part in it.
/// </para>
/// </summary>
/// <param name="Palette">The key and sound.</param>
/// <param name="Score">The score (arrangement) the place plays: its identity's music.</param>
/// <param name="Visits">Arrivals at this place in the session, 1 on the first: the music develops with it (clamped to ≥ 1).</param>
/// <param name="MemoryId">
/// Which ensemble the place belongs to, 0 for none: places with different ids are remembered and keyed apart even with
/// the same score and palette (FileScape: the repository's node id + 1 for a repository and the folders inside it).
/// Only the low 47 bits are used.
/// </param>
/// <param name="Echo">
/// The place is inside an ensemble whose own music should echo in it: a depth-band score then plays the ensemble's
/// quiet echo (FileScape: a folder inside a repository). Ignored by the other scores.
/// </param>
/// <param name="AltFigure">The score's alternative figure (FileScape: a linked worktree's commit figure in the repository score); also keyed apart.</param>
/// <param name="Spot">
/// The host's opaque name for the exact spot, compared only for equality: a call naming the same music at another spot
/// counts as a new arrival there (the groove continues with a drum fill), the same spot again changes nothing. 0 when a
/// host has no such distinction (FileScape packs its world character's kind, depth, band, repository and worktree flag).
/// </param>
public readonly record struct MusicPlace(
    KeyPalette Palette,
    MusicIdentity Score,
    int Visits = 1,
    long MemoryId = 0,
    bool Echo = false,
    bool AltFigure = false,
    long Spot = 0)
{
    /// <summary>The hub's place on <paramref name="palette"/>: the calm arrival the synth starts in when no place is given.</summary>
    public static MusicPlace Hub(KeyPalette palette = KeyPalette.Hearth) => new(palette, MusicIdentity.Hub);
}
