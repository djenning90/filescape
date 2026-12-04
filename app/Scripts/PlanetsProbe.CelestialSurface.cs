namespace FileScape.App;

/// <summary>
/// The surface's and the flights' part of <c>planets-celestial</c> (CMOT-4, CMOT-6, CMOT-9, CMOT-11, CMOT-12): what the
/// worlds in the sky do, seen standing still, through the telescope and on a flight. The surface slice adds the checks
/// with the motion they check; the clips are complete. Each starts and ends on the Starter Sky's surface.
/// </summary>
public partial class PlanetsProbe
{
    private Task CelestialSurfaceSteps()
    {
        Log("SKIP the surface's celestial checks: the sky does not move yet");
        return Task.CompletedTask;
    }

    /// <summary>A clip of the Starter Sky's surface, standing still: nothing should read as the camera drifting.</summary>
    private async Task CelestialSurfaceClip() => await Seconds(CelestialClipSeconds);

    /// <summary>A clip of a flight to Garden Photos and back, with a moment on the ground before, between and after.</summary>
    private async Task CelestialFlightClip()
    {
        var root = App.Navigator.Current;
        var target = Child(root, "Garden Photos");
        if (!Check(target >= 0, "the Starter Sky has Garden Photos")) return;
        await Seconds(2);
        App.Selection.Select(target); // [direct] the selection a click makes
        await Frames(2);
        await Key(Godot.Key.G);
        await Until(() => App.Navigator.Current == target && !P.Busy, 15);
        Check(App.Navigator.Current == target, "landed on Garden Photos");
        await Seconds(4);
        await Key(Godot.Key.Backspace);
        await Until(() => App.Navigator.Current == root && !P.Busy, 15);
        Check(App.Navigator.Current == root, "back on the Starter Sky");
        await Seconds(4);
    }
}
