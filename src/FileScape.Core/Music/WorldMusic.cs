using FileScape.Core.Planets;
using FileScape.Synth;

namespace FileScape.Core.Music;

/// <summary>
/// FileScape's translation from its worlds into the synth's musical places (AD-48, AD-49, AD-79): a planet's
/// <see cref="PlanetTheme"/> (what the folder holds) becomes the synth's <see cref="KeyPalette"/>, and its
/// <see cref="WorldCharacter"/> (hub, volume, distribution, repository, a folder's depth band, inside a project or not,
/// a worktree) becomes the score and the ensemble the music belongs to, packed into a <see cref="MusicPlace"/>.
/// <para>Why it exists: the synth (FileScape Synth, vendored in <c>external/filescape-synth</c>) knows nothing about
/// folders or planets. Everything FileScape means by a place lives here, on FileScape's side of the boundary, with the
/// game's own policy (<see cref="GameMinimumDwell"/>). SkyAudio, the probes and the tests name places through it.</para>
/// <para>What a change must preserve: the exact values the synth was given before the extraction (FileScape 3ea5e63),
/// because they are hashed into its music: the palette is the theme's ordinal (WorldMusicTests pins member for member and
/// the count); the identity rule of <see cref="IdentityOf"/>; the memory id (the repository's id + 1, for a repository and
/// the folders inside it, else 0); Echo = inside a repository; AltFigure = a worktree; and a <see cref="SpotOf"/> that is
/// injective over every field of the character, 0 for the hub (the synth compares it to tell a new arrival from a repeat).
/// The golden audio (SkySynthGoldenTests) runs through this mapping and must stay byte-identical to the baseline.</para>
/// </summary>
public static class WorldMusic
{
    /// <summary>
    /// AD-79: the game holds a world change until the music playing has sounded its first phrase, 3.5 s (quick hops hear
    /// phrases, not fragments). SkyAudio sets it as the synth's <see cref="SkySynth.MinimumDwell"/> (the library's default
    /// is no dwell). This is the only definition FileScape has: the synth's own tests and demo scenes name the same 3.5 s
    /// as their host value (upstream SkySynthKit.GameDwell and Scenes.GameDwell), so a change here is FileScape's alone,
    /// pinned by WorldMusicTests and this repository's golden file.
    /// </summary>
    public static readonly TimeSpan GameMinimumDwell = TimeSpan.FromSeconds(3.5);

    /// <summary>The hub's character: where the music starts when no world is named (the calm arrival).</summary>
    public static readonly WorldCharacter HubCharacter = new(WorldKind.Hub, 0, 0, -1);

    /// <summary>The synth's palette for a planet theme: the member with the same ordinal (the synth's key tables are in PlanetTheme's order).</summary>
    public static KeyPalette PaletteOf(PlanetTheme theme) => (KeyPalette)(int)theme;

    /// <summary>The musical identity of a world's character: its kind, and for a folder its depth band (1–4).</summary>
    public static MusicIdentity IdentityOf(WorldCharacter character) => character.Kind switch
    {
        WorldKind.Hub => MusicIdentity.Hub,
        WorldKind.WindowsRoot => MusicIdentity.WindowsRoot,
        WorldKind.WslRoot => MusicIdentity.WslRoot,
        WorldKind.Repository => MusicIdentity.Repository,
        WorldKind.Hazard => MusicIdentity.Hazard,
        _ => MusicIdentity.Outskirts + (Math.Clamp(character.Band, 1, WorldCharacter.MaxBand) - 1),
    };

    /// <summary>
    /// The character as one opaque spot for the synth: every field packed without overlap (kind in bits 56+, band 48–55,
    /// the worktree flag bit 47, depth 32–46, repository id + 1 below), so two spots are equal exactly when the characters
    /// are; the hub is 0. The synth only compares it (a repeated call at the same spot changes nothing; the same music at
    /// another spot is a new arrival there, with a drum fill), as it compared characters before the extraction.
    /// </summary>
    public static long SpotOf(WorldCharacter c) =>
        ((long)c.Kind << 56) | ((long)(c.Band & 0xFF) << 48) | ((c.Worktree ? 1L : 0L) << 47) | ((long)(c.Depth & 0x7FFF) << 32) | (uint)(c.RepositoryId + 1);

    /// <summary>
    /// The synth's place for a world: its theme's palette, <paramref name="score"/> or the character's own identity,
    /// <paramref name="visits"/> (arrivals this session, 1 the first), the repository it belongs to, the echo and the
    /// worktree's figure, and its spot.
    /// </summary>
    public static MusicPlace PlaceOf(PlanetTheme theme, WorldCharacter character, int visits = 1, MusicIdentity? score = null)
    {
        var id = score ?? IdentityOf(character);
        // The ensemble: a repository's music is remembered and keyed per repository, and so is the echo in its folders.
        var memory = character.RepositoryId >= 0 && (id == MusicIdentity.Repository || character.InsideRepository) ? character.RepositoryId + 1L : 0L;
        return new MusicPlace(PaletteOf(theme), id, visits, memory, Echo: character.InsideRepository, AltFigure: character.Worktree, Spot: SpotOf(character));
    }

    /// <summary>The key a world's music is heard in: its identity's key on its theme's palette.</summary>
    public static MusicalKey KeyFor(PlanetTheme theme, WorldCharacter character) => SkySynth.KeyFor(PaletteOf(theme), IdentityOf(character));

    /// <summary>A synth that starts in <paramref name="start"/> (the hub when null) on <paramref name="theme"/>, as on a first visit.</summary>
    public static SkySynth NewSynth(int seed, PlanetTheme theme, WorldCharacter? start = null, int sampleRateHz = SkySynth.DefaultSampleRateHz) =>
        new(seed, PlaceOf(theme, start ?? HubCharacter), sampleRateHz);

    /// <summary>The music of a world, on every arrival (see <see cref="SkySynth.SetWorld(MusicPlace)"/>): FileScape's names for it.</summary>
    public static void SetWorld(this SkySynth synth, PlanetTheme theme, WorldCharacter character, int visits) =>
        synth.SetWorld(PlaceOf(theme, character, visits));

    /// <summary>The same with an explicit <paramref name="score"/> in place of the character's identity (the kept abyss score, AD-60).</summary>
    public static void SetWorld(this SkySynth synth, PlanetTheme theme, WorldCharacter character, int visits, MusicIdentity score) =>
        synth.SetWorld(PlaceOf(theme, character, visits, score));
}
