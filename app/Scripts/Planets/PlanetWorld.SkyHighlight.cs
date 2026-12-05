namespace FileScape.App.Planets;

/// <summary>
/// Slice N's seam for highlights (AD-107, LSKY-16): the restrained hover ring and the selection ring on sky bodies, and the
/// same hover ring in the overview (a shared fix, decision D10), and its part of the probe state. Slice F (foundation) wrote
/// this file with stubs that draw nothing; slice N (interaction, labels, navigation) owns it and implements the rings.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): main thread only; rings live on the screen
/// layer that clean screenshots leave out (AD-100); <see cref="UpdateUniverseHoverRing"/> is called once a frame while the
/// overview is open, after its hover is decided.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>
    /// Called by <c>UpdateUniverse</c> once a frame after the overview's hover is decided: <paramref name="hovered"/> is the
    /// hovered world's folder id, or −1. [stub: nothing]
    /// </summary>
    private void UpdateUniverseHoverRing(int hovered)
    {
    }

    /// <summary>Slice N's part of the probe state's <c>"sky"</c> object: empty, or <c>,"key":value…</c> (a leading comma). [stub: empty]</summary>
    private string SkyInteractionStateJson() => "";
}
