using FileScape.Core.Planets;
using FileScape.Synth;

namespace FileScape.Core.Tests;

/// <summary>
/// What FileScape's golden audio fact (<see cref="SkySynthGoldenTests"/>) shares with the scripts it was written from:
/// the sample rate and frame arithmetic, the representative world characters per music identity, the frame of every
/// effect, and the theme's sixteenth at an identity's tempo. It is what remains here of the synth tests' kit (FileScape
/// 3ea5e63, SkySynthTests.Kit.cs) after the synth's own tests moved upstream with their full kit.
/// <para>What a change must preserve: the characters and helpers exactly as they were, because the golden scenarios are
/// built from them and compared byte for byte with the file captured before the extraction; everything is a pure
/// function or an immutable value (the golden scenarios run in parallel).</para>
/// </summary>
internal static class SkySynthKit
{
    internal const int Rate = SkySynth.DefaultSampleRateHz;

    /// <summary>A low sample rate the synth still accepts, frames per second (its constructor's floor).</summary>
    internal const int LowRate = 8000;

    internal static readonly WorldCharacter Hub = new(WorldKind.Hub, 0, 0, -1);
    internal static readonly WorldCharacter Windows = new(WorldKind.WindowsRoot, 0, 0, -1);
    internal static readonly WorldCharacter Wsl = new(WorldKind.WslRoot, 0, 0, -1);
    internal static readonly WorldCharacter Repo = new(WorldKind.Repository, 3, 0, 42);
    internal static readonly WorldCharacter Worktree = new(WorldKind.Repository, 3, 0, 43, Worktree: true);
    internal static readonly WorldCharacter HazardWorld = new(WorldKind.Hazard, 2, 0, -1);

    internal static int Frames(double seconds) => (int)Math.Round(seconds * Rate);

    /// <summary>Every effect once, one after another (no time between them).</summary>
    internal static void FireEverything(SkySynth s)
    {
        s.Step(1);
        s.Jump();
        s.AirJump();
        s.Land(30);
        s.WindUp(TimeSpan.FromSeconds(0.6));
        s.Launch();
        s.Fly(0.5f);
        s.Arrive();
        s.Select();
        s.Inspect();
        s.Open();
        s.Deny();
        for (var i = 0; i < 6; i++) s.Chime(i);
    }

    /// <summary>A folder in depth band <paramref name="band"/> (at a depth inside it), inside repository <paramref name="repositoryId"/> or none.</summary>
    internal static WorldCharacter Band(int band, int repositoryId = -1) =>
        new(WorldKind.Folder, band switch { 1 => 1, 2 => 2, 3 => 4, _ => 6 }, band, repositoryId);

    /// <summary>One representative character per identity (the abyss, a score with no world kind of its own, on the hazard world).</summary>
    internal static WorldCharacter CharacterOf(MusicIdentity id) => id switch
    {
        MusicIdentity.Hub => Hub,
        MusicIdentity.WindowsRoot => Windows,
        MusicIdentity.WslRoot => Wsl,
        MusicIdentity.Repository => Repo,
        MusicIdentity.Hazard or MusicIdentity.Abyss => HazardWorld,
        _ => Band(id - MusicIdentity.Outskirts + 1),
    };

    /// <summary>Frames per sixteenth of the theme (the score: half the pulse in a half-time arrangement).</summary>
    internal static double ThemeFramesPerSixteenth(MusicIdentity id, int rate = Rate) => rate * 60.0 / (SkySynth.ThemeTempoFor(id) * 4.0);
}
