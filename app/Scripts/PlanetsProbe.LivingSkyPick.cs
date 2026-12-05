namespace FileScape.App;

/// <summary>
/// Slice N's parts of <c>planets-living-sky</c> (AD-107): interaction, labels and navigation (LSKY-14..16, 18, 20: pick, occlusion, labels, rings, focus, travel-far, doubleclick). Slice F (foundation) wrote this file
/// as a stub with no parts; slice N owns it. The dispatch (PlanetsProbe.LivingSky.cs) runs every part listed in
/// <see cref="LivingSkyPickParts"/> for <c>--part=all</c> and offers every named part to <see cref="LivingSkyPickPart"/>.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): <see cref="LivingSkyPickPart"/> returns false
/// for a part it does not know, without side effects; each part starts and ends on the Starter Sky's surface.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The parts <c>--part=all</c> runs from this file (a recording clip is handled but not listed). [stub: none]</summary>
    private static readonly string[] LivingSkyPickParts = [];

    /// <summary>Runs <paramref name="part"/> if it is one of this file's and returns true; false otherwise. [stub: knows none]</summary>
    private Task<bool> LivingSkyPickPart(string part) => Task.FromResult(false);
}
