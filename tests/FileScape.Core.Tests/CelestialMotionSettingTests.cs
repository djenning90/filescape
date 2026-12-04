using FileScape.Core.Interaction;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// The Celestial motion setting (CMOT-14, CMOT-15; AD-106): a choice is saved as "celestialMotion" and read back, someone
/// who has not chosen writes no key and gets the game's default or, if their system asks for less animation, Off; a
/// choice wins over the system; changing another setting or resetting never counts as choosing.
/// </summary>
public class CelestialMotionSettingTests
{
    [Fact]
    public void Not_chosen_is_the_default_and_writes_no_key()
    {
        Preferences.Default.CelestialMotion.Should().BeNull();
        Preferences.Default.ToJson().Should().NotContain("celestialMotion");
        Preferences.FromJson(Preferences.Default.ToJson(), out _).CelestialMotion.Should().BeNull();
        (Preferences.Default with { SoundMuted = true }).ToJson().Should().NotContain("celestialMotion", "saving another setting does not choose this one");
        Preferences.Default.Describe().Should().NotContain("celestial");
        (Preferences.Default with { CelestialMotion = CelestialMotionSetting.Off }).ResetToDefaults().CelestialMotion.Should().BeNull("a reset forgets the choice");
    }

    [Fact]
    public void A_choice_round_trips_under_its_file_key()
    {
        // These names are in people's settings files: never rename them.
        CelestialMotionSettings.Key(CelestialMotionSetting.Subtle).Should().Be("subtle");
        CelestialMotionSettings.Key(CelestialMotionSetting.Off).Should().Be("off");
        foreach (var setting in CelestialMotionSettings.All)
        {
            CelestialMotionSettings.FromKey(CelestialMotionSettings.Key(setting)).Should().Be(setting);
            var chosen = Preferences.Default with { CelestialMotion = setting };
            chosen.Should().NotBe(Preferences.Default, "equality includes it, also for a choice equal to the default");
            chosen.ToJson().Should().Contain($"\"celestialMotion\": \"{CelestialMotionSettings.Key(setting)}\"");
            var back = Preferences.FromJson(chosen.ToJson(), out var problem);
            problem.Should().BeNull();
            back.Should().Be(chosen);
            back.Describe().Should().Contain($"; celestial motion {CelestialMotionSettings.Key(setting)}");
        }
    }

    [Theory]
    [InlineData("{\"version\":1,\"showWelcome\":false}")] // an older file: no key
    [InlineData("{\"celestialMotion\":\"wild\"}")]
    [InlineData("{\"celestialMotion\":\"\"}")]
    [InlineData("{\"celestialMotion\":0}")] // the enum's number is not a saved form
    [InlineData("{\"celestialMotion\":false}")]
    [InlineData("{\"celestialMotion\":null}")]
    public void An_unknown_or_missing_value_is_not_a_choice(string json) =>
        Preferences.FromJson(json, out _).CelestialMotion.Should().BeNull();

    [Fact]
    public void A_choice_wins_over_the_system_and_the_system_over_the_default()
    {
        CelestialMotionSettings.Effective(null, systemReducesMotion: false).Should().Be(CelestialMotionSettings.GameDefault);
        CelestialMotionSettings.Effective(null, systemReducesMotion: true).Should().Be(CelestialMotionSetting.Off);
        foreach (var reduces in new[] { false, true })
        {
            CelestialMotionSettings.Effective(CelestialMotionSetting.Subtle, reduces).Should().Be(CelestialMotionSetting.Subtle);
            CelestialMotionSettings.Effective(CelestialMotionSetting.Off, reduces).Should().Be(CelestialMotionSetting.Off);
        }
    }

    [Fact]
    public void The_drop_down_offers_both_with_their_words()
    {
        CelestialMotionSettings.All.Should().BeEquivalentTo([CelestialMotionSetting.Subtle, CelestialMotionSetting.Off], o => o.WithStrictOrdering());
        CelestialMotionSettings.All.Select(CelestialMotionSettings.Title).Should().Equal("Subtle", "Off");
        CelestialMotionSettings.All.Select(CelestialMotionSettings.Description).Should().OnlyContain(d => d.Length > 40).And.OnlyHaveUniqueItems();
    }
}
