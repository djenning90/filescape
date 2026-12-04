namespace FileScape.App;

/// <summary>
/// The overview's part of <c>planets-celestial</c> (CMOT-2..4, CMOT-8..10): what the rings do with the view at rest, after a
/// pan and after a long stay. The overview slice adds the checks with the motion they check; the clip is complete. Each
/// starts and ends on the Starter Sky's surface.
/// </summary>
public partial class PlanetsProbe
{
    private Task CelestialOverviewSteps()
    {
        Log("SKIP the overview's celestial checks: its systems do not move yet");
        return Task.CompletedTask;
    }

    /// <summary>A clip of the overview framed on the Starter Sky, with the camera left alone.</summary>
    private async Task CelestialOverviewClip()
    {
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await Seconds(CelestialClipSeconds);
        Check(P.UniverseOpen, "the overview stayed open");
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 4);
    }
}
