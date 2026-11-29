using FileScape.Core.Audio;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// Pins the members, order and values of every enum the synth's output or its stored settings depend on (2026-11-29,
/// before the synth extraction, B2). Why: the synth hashes ordinals into its world key and its variations
/// (<c>(long)id &lt;&lt; 56</c>, <c>(long)theme &lt;&lt; 48</c>, <c>(long)hubTheme &lt;&lt; 40</c>), indexes tables by them
/// (<c>Styles[(int)id]</c>, <c>KeyProfiles[id][theme]</c>), and preferences store <see cref="StarterThemes.Key"/>. A
/// reordered, renamed or inserted member changes the music sample for sample, or loses a saved choice, without failing any
/// listening test. The extraction replaces <see cref="PlanetTheme"/> with a library palette of the same ordinals and maps
/// one onto the other; these pins are what that mapping's own pin test is checked against.
/// What a change must preserve: a failing pin here is a decision, not a test to update in passing: a new
/// <see cref="PlanetTheme"/> needs a key profile row and a library palette member at the same ordinal; a new
/// <see cref="MusicIdentity"/> needs a style and key row and moves every hash after it; <see cref="StarterTheme.Classic"/>
/// stays 0 (the synth's default).
/// </summary>
public class SkySynthOrdinalTests
{
    /// <summary>Names in declaration order: the ordinal of each is its index (every pinned enum but <see cref="AuroraFeatures"/> is 0, 1, 2…).</summary>
    public static TheoryData<Type, string[]> Sequential() => new()
    {
        { typeof(PlanetTheme), ["Hearth", "Meadow", "Workshop", "Library", "Chime", "Theatre", "Vault", "Crystal", "Wild", "Quiet", "Veiled"] },
        { typeof(WorldKind), ["Hub", "WindowsRoot", "WslRoot", "Repository", "Hazard", "Folder"] },
        { typeof(MusicIdentity), ["Hub", "WindowsRoot", "WslRoot", "Repository", "Outskirts", "Trails", "DeepWoods", "Underglow", "Hazard", "Abyss", "Overlook", "Overview"] },
        { typeof(MusicExperience), ["World", "Overlook", "Overview"] },
        { typeof(StarterTheme), ["Classic", "Revised", "AuroraDrift", "Homecoming"] },
        { typeof(SceneryVoice), ["Mushroom", "Crystal", "Lamp"] },
        { typeof(ThemeVariation), ["Plain", "Ornamented", "Syncopated", "OctaveCounter", "InvertedAnswer", "AugmentedEnding"] },
        { typeof(MelodyPart), ["Theme", "Grace", "Counter", "MusicBox", "Motif", "SecondTheme"] },
        { typeof(DiatonicMode), ["Ionian", "Dorian", "Phrygian", "Lydian", "Mixolydian", "Aeolian", "Locrian"] },
        { typeof(TriadQuality), ["Major", "Minor", "Diminished", "Augmented"] },
        {
            typeof(SketchInstrument),
            ["Bell", "Glass", "Marimba", "Pluck", "Flute", "Clarinet", "Horn", "Violins", "Cello", "SuperSaw", "Unstable", "Harp", "Pad", "StringPad", "Bass", "SawBass", "SubBoom", "Kick", "BigKick", "Snare", "Hat", "OpenHat", "Crash", "Riser", "Timpani", "AuroraPad", "AuroraLead", "AuroraBass"]
        },
        { typeof(SketchPart), ["Melody", "Counter", "Chord", "Bass", "Arpeggio", "Colour", "Drums", "Effect"] },
    };

    [Theory]
    [MemberData(nameof(Sequential))]
    public void Each_member_keeps_its_name_and_ordinal(Type type, string[] names)
    {
        Enum.GetNames(type).Should().Equal(names, $"{type.Name}'s members, in order (their ordinals are hashed, indexed or stored)");
        Enum.GetValues(type).Cast<object>().Select(Convert.ToInt32).Should().Equal(Enumerable.Range(0, names.Length), $"{type.Name} counts 0, 1, 2… in declaration order");
    }

    [Fact]
    public void The_aurora_features_keep_their_flag_values()
    {
        Enum.GetNames<AuroraFeatures>().Should().Equal("None", "Detune", "Drive", "FilterMotion", "Resonance");
        Enum.GetValues<AuroraFeatures>().Select(f => (int)f).Should().Equal(0, 1, 2, 4, 8);
    }

    [Fact]
    public void The_stored_starter_theme_keys_and_the_defaults_stay()
    {
        StarterThemes.All.Select(StarterThemes.Key).Should().Equal("Classic", "Revised", "AuroraDrift", "Homecoming");
        StarterThemes.All.Should().OnlyContain(t => StarterThemes.FromKey(StarterThemes.Key(t)) == t);
        ((int)StarterTheme.Classic).Should().Be(0, "the synth's default hub music; every existing render assumes it");
        StarterThemes.GameDefault.Should().Be(StarterTheme.Homecoming);
    }
}
