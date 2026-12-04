namespace FileScape.App.Planets;

/// <summary>
/// Where the worlds in the surface's sky hang at this frame's celestial time (CMOT-2, CMOT-6, CMOT-9; AD-106). It places
/// them from <see cref="CelestialNow"/> and the model <see cref="Celestial"/>, once a frame and before anything reads
/// where they are. Nothing moves yet: the surface slice fills this in; until then every world stays where
/// <see cref="ChildPlacement"/> puts it.
/// </summary>
public partial class PlanetWorld
{
    /// <summary>Called by <see cref="Tick"/> right after the clock, before every early return, so the worlds are also in place in the first frame after the overview closes.</summary>
    private void UpdateCelestialSky()
    {
    }
}
