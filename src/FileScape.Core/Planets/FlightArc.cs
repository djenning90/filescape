using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// The curve a flight between two worlds follows, and the trail of beads that remembers it (PLANET-12, CMOT-11): a
/// quadratic Bézier from <see cref="From"/> to <see cref="To"/> whose control point is raised away from both worlds. One
/// construction for both, so the beads and the flight cannot differ.
/// <para>
/// The destination moves slowly while you fly (AD-106), so a flight builds the arc again each frame from its fixed start to
/// where the destination is drawn, and reads its own point of it. That is exact for any motion of the destination and needs
/// no prediction; the traveller's path bends with it by the little the destination moved. What a change must preserve:
/// <see cref="At"/> is exactly <see cref="To"/> at 1, because the landing turns that very point into the place you stand;
/// and the curve depends only on the two ends, so it is the same at any frame rate. Positions are metres in the departure's frame.
/// </para>
/// </summary>
public readonly record struct FlightArc(Vector3 From, Vector3 Control, Vector3 To)
{
    /// <summary>The control point is raised by this share of the straight-line distance; the curve's top is half as high.</summary>
    public const float LiftFraction = 0.38f;

    /// <summary>The arc between two places, given the unit up at each end.</summary>
    public static FlightArc Between(Vector3 from, Vector3 fromUp, Vector3 to, Vector3 toUp)
    {
        var sum = fromUp + toUp;
        var length = sum.Length();
        // The two ups (nearly) opposite: lift along the departure's.
        var lift = float.IsFinite(length) && length > OppositeUpsLength ? sum / length : fromUp;
        return new FlightArc(from, (from + to) / 2 + lift * (Vector3.Distance(from, to) * LiftFraction), to);
    }

    /// <summary>Ups whose sum is shorter than this point opposite ways: the sum's direction would be rounding noise.</summary>
    private const float OppositeUpsLength = 1e-4f;

    /// <summary>The place at <paramref name="u"/>, the share of the flight's time that has passed (0…1).</summary>
    public Vector3 At(float u) => u >= 1 ? To : Vector3.Lerp(Vector3.Lerp(From, Control, u), Vector3.Lerp(Control, To, u), u);

    /// <summary>The velocity at <paramref name="u"/> in m/s for a flight of this length. The arc is fastest at its ends and slowest at the top.</summary>
    public Vector3 Velocity(float u, TimeSpan flight) =>
        (Vector3.Lerp(Control, To, u) - Vector3.Lerp(From, Control, u)) * (2 / (float)flight.TotalSeconds);
}
