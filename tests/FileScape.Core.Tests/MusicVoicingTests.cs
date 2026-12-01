using System.Security.Cryptography;
using FileScape.Core.Interaction;
using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Synth;
using FileScape.Synth.Scores;

namespace FileScape.Core.Tests;

/// <summary>
/// The instrument-voicing preference (synth 0.6, FSND-2, AD-105): the game's default is Expressive, the choice is saved as
/// "musicVoicing" and read back, an older file or an unknown name gets the default, and the two voicings really sound
/// different through FileScape's own synth. That Classic reproduces the sound before synth 0.6 exactly is proven by the
/// golden file's "/classic" lines and the behaviour baseline's "audio-classic" section (both opt-in captures compared with
/// the 0.5 ones), not here: those hashes differ between Linux and Windows.
/// </summary>
public class MusicVoicingTests
{
    [Fact]
    public void The_game_default_is_expressive()
    {
        MusicVoicings.GameDefault.Should().Be(InstrumentVoicing.Expressive, "David's direction (2026-12-01): every capability on");
        Preferences.Default.MusicVoicing.Should().Be(InstrumentVoicing.Expressive);
        WorldMusic.NewSynth(7, PlanetTheme.Library).Voicing.Should().Be(InstrumentVoicing.Expressive, "a synth the game makes plays the default before any preference is applied");
        MusicVoicings.All.Should().Equal([InstrumentVoicing.Expressive, InstrumentVoicing.Classic], "Settings lists the default first, then the comparison");
        (Preferences.Default with { MusicVoicing = InstrumentVoicing.Classic }).ResetToDefaults().MusicVoicing.Should().Be(InstrumentVoicing.Expressive);
    }

    [Fact]
    public void The_choice_round_trips_under_its_file_key()
    {
        // These names are in people's settings files: never rename them.
        MusicVoicings.Key(InstrumentVoicing.Expressive).Should().Be("expressive");
        MusicVoicings.Key(InstrumentVoicing.Classic).Should().Be("classic");
        foreach (var v in MusicVoicings.All) MusicVoicings.FromKey(MusicVoicings.Key(v)).Should().Be(v);

        var classic = Preferences.Default with { MusicVoicing = InstrumentVoicing.Classic };
        classic.Should().NotBe(Preferences.Default, "equality includes the voicing");
        classic.ToJson().Should().Contain("\"musicVoicing\": \"classic\"");
        Preferences.Default.ToJson().Should().Contain("\"musicVoicing\": \"expressive\"");
        var back = Preferences.FromJson(classic.ToJson(), out var problem);
        problem.Should().BeNull();
        back.MusicVoicing.Should().Be(InstrumentVoicing.Classic);
        back.Should().Be(classic);
        Preferences.FromJson(Preferences.Default.ToJson(), out _).Should().Be(Preferences.Default);
        classic.Describe().Should().Contain("; voicing classic");
        Preferences.Default.Describe().Should().NotContain("voicing", "the summary mentions only a voicing other than the default");
    }

    [Theory]
    [InlineData("{\"version\":1,\"showWelcome\":false}")] // an older file: no key
    [InlineData("{\"musicVoicing\":\"loud\"}")]
    [InlineData("{\"musicVoicing\":\"\"}")]
    [InlineData("{\"musicVoicing\":1}")] // the enum's number is not a saved form
    [InlineData("{\"musicVoicing\":null}")]
    [InlineData("{\"musicVoicing\":[\"classic\"]}")]
    public void An_unknown_or_missing_value_gives_the_default(string json)
    {
        var p = Preferences.FromJson(json, out _);
        p.MusicVoicing.Should().Be(MusicVoicings.GameDefault);
    }

    [Fact]
    public void The_names_ignore_case_and_spaces_and_nothing_else()
    {
        MusicVoicings.FromKey(" Classic ").Should().Be(InstrumentVoicing.Classic, "FILESCAPE_MUSIC_VOICING=Classic works too");
        MusicVoicings.FromKey("EXPRESSIVE").Should().Be(InstrumentVoicing.Expressive);
        MusicVoicings.FromKey(null).Should().BeNull();
        MusicVoicings.FromKey("0").Should().BeNull();
        MusicVoicings.FromKey("classical").Should().BeNull();
    }

    /// <summary>The preference is heard: the hub's first seconds through FileScape's mapping differ between the two voicings, with the same notes.</summary>
    [Fact]
    public void The_two_voicings_play_the_same_notes_differently()
    {
        // 3 s of the hub (the Bell lead, sub and pads, all re-voiced at Expressive), in 735-frame steps as the game renders.
        const int Seconds = 3, Step = 735;
        (string Audio, string Notes) Render(InstrumentVoicing voicing)
        {
            var s = WorldMusic.NewSynth(7, PlanetTheme.Library);
            s.Voicing = voicing;
            var notes = new List<string>();
            s.MelodyObserver = n => notes.Add($"{n.Frame} {n.MidiNote} {n.Part} {n.Variation}");
            var buf = new float[Step * 2];
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var done = 0; done < Seconds * SkySynth.DefaultSampleRateHz; done += Step)
            {
                s.Render(buf);
                sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(buf.AsSpan()));
            }

            return (Convert.ToHexString(sha.GetHashAndReset()), string.Join('\n', notes));
        }

        var expressive = Render(InstrumentVoicing.Expressive);
        var classic = Render(InstrumentVoicing.Classic);
        classic.Audio.Should().NotBe(expressive.Audio, "the voicing changes how the hub's instruments sound");
        classic.Notes.Should().Be(expressive.Notes, "and not which notes are played");
        classic.Notes.Should().NotBeEmpty("the hub's melody starts within its first seconds");
    }
}
