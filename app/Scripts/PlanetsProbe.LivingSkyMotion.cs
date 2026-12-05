namespace FileScape.App;

/// <summary>
/// Slice M's parts of <c>planets-living-sky</c> (AD-107): motion and spin (LSKY-1..4, 7..10, 19: pace, calm, rest, pads, tidal, landing, off, clip). Slice F (foundation) wrote this file
/// as a stub with no parts; slice M owns it. The dispatch (PlanetsProbe.LivingSky.cs) runs every part listed in
/// <see cref="LivingSkyMotionParts"/> for <c>--part=all</c> and offers every named part to <see cref="LivingSkyMotionPart"/>.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): <see cref="LivingSkyMotionPart"/> returns false
/// for a part it does not know, without side effects; each part starts and ends on the Starter Sky's surface.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts <c>--part=all</c> runs from this file (a recording clip is handled but not listed). [stub: none]</summary>
    private static readonly string[] LivingSkyMotionParts = [];

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise. [stub: knows none]</summary>
    private Task<bool> LivingSkyMotionPart(string part) => Task.FromResult(false);
}
