using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>What kind of sky body a <see cref="SkyCandidate"/> is: decides its pick order (composed by ray first, then far bodies, then clusters).</summary>
public enum SkyCandidateKind
{
    /// <summary>A composed body: a crown world, the world above or a belt moon. Picked by ray against its sphere.</summary>
    Composed,

    /// <summary>One far body of the discovered universe, drawn individually on the far shell.</summary>
    Far,

    /// <summary>A haze standing for far bodies too small to tell apart; it picks as its system's root folder.</summary>
    Cluster,
}

/// <summary>
/// One pickable sky body as it is drawn this frame (AD-107, LSKY-14..16): the seam between the far layer (slice U, which
/// produces them in <c>PlanetWorld.FarCandidates</c>) and the pick rule, labels and focus (slice N, <c>SkyPick</c>). It exists
/// so hover, click, labels and keys judge exactly what is rendered, with its motion, occlusion and apparent size, without
/// reaching into the far layer's drawing.
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): the values are of one frame, after every
/// placement in it; <see cref="ScreenCentre"/> and <see cref="DrawnPixels"/> are viewport pixels; a candidate with
/// <see cref="Occluded"/> set or a <see cref="Fade"/> below one half is never picked, named or focused.
/// </para>
/// </summary>
/// <param name="Id">The folder id it leads to (a cluster: its system's root folder).</param>
/// <param name="Kind">Composed, far or cluster.</param>
/// <param name="ScreenCentre">Its centre on screen, viewport pixels (x right, y down).</param>
/// <param name="DrawnPixels">Its drawn radius on screen, viewport pixels (a cluster: its glow radius).</param>
/// <param name="Depth">Distance from the camera to its centre, metres in the occupied world's frame.</param>
/// <param name="Occluded">Something opaque (the ground, the world above, a crown world, a large belt moon) stands between the camera and its centre (<see cref="SkyOcclusion"/>).</param>
/// <param name="Fade">How far it is faded in, 0 (invisible) to 1 (fully drawn).</param>
public readonly record struct SkyCandidate(int Id, SkyCandidateKind Kind, Vector2 ScreenCentre, float DrawnPixels, float Depth, bool Occluded, float Fade)
{
    /// <summary>Below this fade a body is not considered drawn for picking, naming or focus.</summary>
    public const float DrawnFade = 0.5f;

    /// <summary>Drawn (faded in at least half) and not hidden: may be picked, named and focused.</summary>
    public bool Pickable => !Occluded && Fade >= DrawnFade;
}
