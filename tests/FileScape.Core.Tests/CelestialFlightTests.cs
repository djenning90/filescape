using System.Numerics;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// The flight's arc to a destination that moves (CMOT-11, AD-106; LSKY-9 at AD-107's speeds): built again each frame towards where the world is, it
/// ends exactly there, with no step the still arc would not have had apart from the world's own, at any frame rate.
/// </summary>
public sealed class CelestialFlightTests
{
    private static readonly Vector3 From = new(0, 21, 0), FromUp = Vector3.UnitY;
    private static readonly Vector3 ToUp = Vector3.Normalize(new Vector3(0.3f, -0.4f, 0.8f));
    private static readonly TimeSpan Flight = TimeSpan.FromSeconds(1.8);

    /// <summary>
    /// The destination's landing point, carried round the pole. <paramref name="radiansPerSecond"/> 1.2e-3 (4.1° a minute) is
    /// above the fastest crown drift of AD-107 (2.5° · 2π / 4 min = 3.9° a minute at its peak; an approached world is also
    /// frozen within a second, so this is the case of a target that is not); 60 times that is above the time-lapse.
    /// </summary>
    private static Vector3 To(float seconds, float radiansPerSecond) => CelestialMotion.Turn(new Vector3(30, 35, -40), Vector3.UnitY, seconds * radiansPerSecond);

    [Fact]
    public void It_starts_and_ends_where_it_says_and_rises_between()
    {
        var arc = FlightArc.Between(From, FromUp, To(0, 0), ToUp);
        arc.At(0).Should().Be(From);
        arc.At(1).Should().Be(arc.To).And.Be(To(0, 0));
        var chord = Vector3.Distance(arc.From, arc.To);
        Vector3.Distance(arc.Control, (arc.From + arc.To) / 2).Should().BeApproximately(chord * FlightArc.LiftFraction, 1e-3f);
        Vector3.Distance(arc.At(0.5f), (arc.From + arc.To) / 2).Should().BeApproximately(chord * FlightArc.LiftFraction / 2, 1e-3f);
    }

    [Fact]
    public void The_velocity_is_the_arcs_own()
    {
        var arc = FlightArc.Between(From, FromUp, To(0, 0), ToUp);
        const float H = 1e-3f;
        for (var u = 0.1f; u < 0.95f; u += 0.1f)
        {
            var measured = (arc.At(u + H) - arc.At(u - H)) / (2 * H * (float)Flight.TotalSeconds);
            Vector3.Distance(measured, arc.Velocity(u, Flight)).Should().BeLessThan(0.1f);
        }
    }

    [Fact]
    public void Opposite_ups_lift_along_the_departures()
    {
        var to = new Vector3(0, 80, 30);
        var arc = FlightArc.Between(From, FromUp, to, -FromUp);
        var lift = arc.Control - (From + to) / 2;
        Vector3.Distance(Vector3.Normalize(lift), FromUp).Should().BeLessThan(1e-4f);
    }

    [Theory]
    [InlineData(30, 1.2e-3f)]
    [InlineData(60, 1.2e-3f)]
    [InlineData(144, 1.2e-3f)]
    [InlineData(60, 60 * 1.2e-3f)]
    public void Aimed_each_frame_at_a_moving_world_it_lands_on_it_without_a_step(int framesPerSecond, float radiansPerSecond)
    {
        var dt = 1f / framesPerSecond;
        var length = (float)Flight.TotalSeconds;
        var still = FlightArc.Between(From, FromUp, To(0, 0), ToUp);
        var (last, lastStill, seconds) = (From, From, 0f);
        while (seconds < length)
        {
            seconds += dt;
            var u = MathF.Min(1, seconds / length);
            var to = To(seconds, radiansPerSecond);
            var p = FlightArc.Between(From, FromUp, to, ToUp).At(u);
            var s = still.At(u);
            // The still arc's step, the world's own in this frame, and the arc's bend towards how far the world has come.
            var bend = Vector3.Distance(to, still.To) * 4 * dt / length;
            Vector3.Distance(p, last).Should().BeLessThan(Vector3.Distance(s, lastStill) + Vector3.Distance(to, To(seconds - dt, radiansPerSecond)) * 1.5f + bend + 1e-4f);
            (last, lastStill) = (p, s);
        }

        Vector3.Distance(last, To(seconds, radiansPerSecond)).Should().BeLessThan(1e-4f);
    }

    [Fact]
    public void The_path_does_not_depend_on_the_frame_rate()
    {
        Vector3 At(float seconds) => FlightArc.Between(From, FromUp, To(seconds, 1.2e-3f), ToUp).At(seconds / (float)Flight.TotalSeconds);
        // Nothing is carried from frame to frame, so 30, 60 and 144 frames a second pass through the same places at the same times.
        foreach (var at in new[] { 0.5f, 1.0f, 1.5f })
        {
            foreach (var rate in new[] { 30, 60, 144 })
            {
                var seconds = 0f;
                for (var i = 0; i < MathF.Round(at * rate); i++) seconds += 1f / rate;
                Vector3.Distance(At(seconds), At(at)).Should().BeLessThan(2e-3f);
            }
        }
    }
}
