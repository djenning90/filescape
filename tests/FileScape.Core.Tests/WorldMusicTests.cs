using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Synth;
using FileScape.Synth.Compositions;

namespace FileScape.Core.Tests;

/// <summary>
/// FileScape's music mapping (<see cref="WorldMusic"/>): planet themes onto the synth's palettes member for member, a
/// world's character onto its identity, ensemble, echo, figure and spot, and the game's own music policy and stored keys.
/// <para>Why it exists: the synth hashes these values into its music, so a mapping that drifts (a new PlanetTheme member,
/// a reordered enum, a changed packing) changes the sound silently. The golden audio catches the sound; these tests say
/// which rule broke. The synth's own behaviour is tested upstream (FileScape Synth's tests).</para>
/// <para>What a change must preserve: a new PlanetTheme member needs a KeyPalette member at the same ordinal upstream
/// first (with its row in every key table); the expected values here are the pre-extraction ones (FileScape 3ea5e63).</para>
/// </summary>
public class WorldMusicTests
{
    private static readonly WorldCharacter Hub = new(WorldKind.Hub, 0, 0, -1);

    private static WorldCharacter Folder(int depth, int repositoryId = -1) => new(WorldKind.Folder, depth, WorldCharacter.BandOf(depth), repositoryId);

    [Fact]
    public void Every_planet_theme_is_the_palette_with_its_ordinal_and_name()
    {
        var themes = Enum.GetValues<PlanetTheme>();
        Enum.GetValues<KeyPalette>().Should().HaveCount(themes.Length, "each planet theme has its own palette, and no palette is left without a theme");
        foreach (var t in themes)
        {
            var p = WorldMusic.PaletteOf(t);
            ((int)p).Should().Be((int)t);
            p.ToString().Should().Be(t.ToString(), "the palette is named after the theme it was written for");
        }
    }

    [Theory]
    [InlineData(WorldKind.Hub, 0, MusicIdentity.Hub)]
    [InlineData(WorldKind.WindowsRoot, 0, MusicIdentity.WindowsRoot)]
    [InlineData(WorldKind.WslRoot, 0, MusicIdentity.WslRoot)]
    [InlineData(WorldKind.Repository, 0, MusicIdentity.Repository)]
    [InlineData(WorldKind.Hazard, 0, MusicIdentity.Hazard)]
    [InlineData(WorldKind.Folder, 0, MusicIdentity.Outskirts)]
    [InlineData(WorldKind.Folder, 1, MusicIdentity.Outskirts)]
    [InlineData(WorldKind.Folder, 2, MusicIdentity.Trails)]
    [InlineData(WorldKind.Folder, 3, MusicIdentity.DeepWoods)]
    [InlineData(WorldKind.Folder, 4, MusicIdentity.Underglow)]
    [InlineData(WorldKind.Folder, 9, MusicIdentity.Underglow)]
    public void A_character_has_its_kind_or_bands_identity(WorldKind kind, int band, MusicIdentity expected) =>
        WorldMusic.IdentityOf(new WorldCharacter(kind, 3, band, -1)).Should().Be(expected);

    [Fact]
    public void The_hub_is_the_synths_own_hub_place()
    {
        WorldMusic.PlaceOf(PlanetTheme.Hearth, Hub).Should().Be(MusicPlace.Hub(KeyPalette.Hearth));
        WorldMusic.PlaceOf(PlanetTheme.Library, WorldMusic.HubCharacter).Should().Be(MusicPlace.Hub(KeyPalette.Library));
        WorldMusic.SpotOf(Hub).Should().Be(0);
    }

    [Fact]
    public void A_repository_and_its_folders_share_an_ensemble_and_the_folders_echo_it()
    {
        var root = new WorldCharacter(WorldKind.Repository, 3, 0, 42);
        WorldMusic.PlaceOf(PlanetTheme.Workshop, root, visits: 2).Should().Be(new MusicPlace(KeyPalette.Workshop, MusicIdentity.Repository, 2, 43, Echo: false, AltFigure: false, Spot: WorldMusic.SpotOf(root)));
        var inside = WorldMusic.PlaceOf(PlanetTheme.Library, Folder(4, repositoryId: 42));
        (inside.Score, inside.MemoryId, inside.Echo).Should().Be((MusicIdentity.DeepWoods, 43L, true));
        var outside = WorldMusic.PlaceOf(PlanetTheme.Library, Folder(4));
        (outside.MemoryId, outside.Echo).Should().Be((0L, false));
        var worktree = WorldMusic.PlaceOf(PlanetTheme.Workshop, new WorldCharacter(WorldKind.Repository, 3, 0, 43, Worktree: true));
        (worktree.AltFigure, worktree.MemoryId).Should().Be((true, 44L));
        // An explicit score keeps the place's own fields; a non-repository score outside a project has no ensemble.
        var abyss = WorldMusic.PlaceOf(PlanetTheme.Vault, new WorldCharacter(WorldKind.Hazard, 2, 0, -1), 1, MusicIdentity.Abyss);
        (abyss.Score, abyss.MemoryId).Should().Be((MusicIdentity.Abyss, 0L));
    }

    [Fact]
    public void Spots_are_equal_exactly_when_characters_are()
    {
        var all = new List<WorldCharacter>();
        foreach (var kind in Enum.GetValues<WorldKind>())
            foreach (var depth in new[] { 0, 1, 3, 7, 40 })
                foreach (var band in new[] { 0, 1, 2, 4 })
                    foreach (var repo in new[] { -1, 0, 5, 42, 100_000 })
                        foreach (var wt in new[] { false, true })
                            all.Add(new WorldCharacter(kind, depth, band, repo, wt));
        all.Select(WorldMusic.SpotOf).Distinct().Should().HaveCount(all.Count);
        WorldMusic.SpotOf(new WorldCharacter(WorldKind.Folder, 3, 2, 5)).Should().Be(WorldMusic.SpotOf(new WorldCharacter(WorldKind.Folder, 3, 2, 5)));
    }

    [Fact]
    public void A_place_names_the_key_its_identity_has_on_its_palette() =>
        WorldMusic.KeyFor(PlanetTheme.Chime, Folder(2)).Should().BeEquivalentTo(SkySynth.KeyFor(KeyPalette.Chime, MusicIdentity.Trails));

    [Fact]
    public void The_game_holds_a_change_for_its_first_phrase() =>
        WorldMusic.GameMinimumDwell.Should().Be(TimeSpan.FromSeconds(3.5), "AD-79's 3.5 s");

    [Fact]
    public void Stored_starter_music_keys_are_unchanged()
    {
        // Preferences save StarterThemes.Key (settings.json "starterMusic"); these strings are in people's settings files.
        Enum.GetValues<StarterTheme>().Select(StarterThemes.Key).Should().Equal("Classic", "Revised", "AuroraDrift", "Homecoming");
        foreach (var t in Enum.GetValues<StarterTheme>()) StarterThemes.FromKey(StarterThemes.Key(t)).Should().Be(t);
        StarterThemes.GameDefault.Should().Be(StarterTheme.Homecoming);
    }

    [Fact]
    public void The_new_synth_starts_where_the_mapping_says()
    {
        var a = WorldMusic.NewSynth(5, PlanetTheme.Meadow, Folder(2));
        a.Place.Should().Be(WorldMusic.PlaceOf(PlanetTheme.Meadow, Folder(2)));
        WorldMusic.NewSynth(5, PlanetTheme.Meadow).Place.Should().Be(MusicPlace.Hub(KeyPalette.Meadow));
        a.SetWorld(PlanetTheme.Vault, Folder(1), 3);
        a.Place.Should().Be(WorldMusic.PlaceOf(PlanetTheme.Vault, Folder(1), 3));
    }
}
