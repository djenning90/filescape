using System.Numerics;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// The surface sky's carried orientation (AD-107, LSKY-10): between landings it is a pure turn about the pole at the given
/// rate, exact over long stays; a landing re-expresses it with the camera's rotation and a pole change only changes the axis,
/// both without a jump; it stays a unit rotation through any number of frames.
/// </summary>
public class SkyFrameTests
{
    private const double Frame = 1 / 60.0;

    private static readonly Vector3 Pole = Vector3.Normalize(new Vector3(0, MathF.Cos(MathF.PI / 4), MathF.Sin(MathF.PI / 4)));

    /// <summary>The angle of the rotation between two orientations, radians; from the relative rotation's vector part (atan2), which stays exact for tiny angles where acos of a dot product does not.</summary>
    private static float Angle(Quaternion a, Quaternion b)
    {
        var r = Quaternion.Inverse(Quaternion.Normalize(a)) * Quaternion.Normalize(b);
        var v = Math.Sqrt((double)r.X * r.X + (double)r.Y * r.Y + (double)r.Z * r.Z);
        return (float)(2 * Math.Atan2(v, Math.Abs((double)r.W)));
    }

    [Fact]
    public void Between_landings_it_is_a_pure_turn_about_the_pole_at_the_rate()
    {
        var start = Quaternion.CreateFromYawPitchRoll(0.3f, -0.2f, 0.9f);
        var sky = new SkyFrame(start, Pole);
        var rate = 8.0 / 60 * Math.PI / 180; // 8°/min in rad/s
        for (var i = 0; i < 60 * 300; i++) sky.Advance(Pole, rate, Frame); // five minutes at 60 fps
        sky.TurnedRadians.Should().BeApproximately(5 * 8 * Math.PI / 180, 1e-9, "5 min × 8°/min = 40°, exactly");
        var expected = Quaternion.CreateFromAxisAngle(Pole, 40 * MathF.PI / 180) * start;
        Angle(sky.Orientation, expected).Should().BeLessThan(1e-5f);
        // The pole's own direction is a fixed point of the turn: the world above stays where it is.
        Vector3.Distance(Vector3.Transform(Pole, sky.Orientation * Quaternion.Inverse(start)), Pole).Should().BeLessThan(1e-5f);
    }

    [Fact]
    public void A_positive_rate_turns_counter_clockwise_seen_from_the_tip_of_the_pole()
    {
        var sky = new SkyFrame(Quaternion.Identity, Vector3.UnitY);
        sky.Advance(Vector3.UnitY, Math.PI / 2, 1);
        var x = sky.ToPlanet(Vector3.UnitX);
        Vector3.Distance(x, -Vector3.UnitZ).Should().BeLessThan(1e-6f, "+X goes to −Z: right-handed about +Y (the sign slice M pins against the backdrop)");
    }

    [Fact]
    public void A_long_stay_turns_exactly_and_stays_a_unit_rotation()
    {
        var sky = new SkyFrame(Quaternion.Identity, Pole);
        var rate = 16.0 / 60 * Math.PI / 180;
        for (var i = 0; i < 60 * 60 * 60; i++) sky.Advance(Pole, rate, Frame); // an hour
        sky.Orientation.Length().Should().BeApproximately(1, 1e-6f);
        var expected = Quaternion.CreateFromAxisAngle(Pole, (float)Math.IEEERemainder(60 * 16 * Math.PI / 180, 2 * Math.PI));
        Angle(sky.Orientation, expected).Should().BeLessThan(1e-4f, "no drift from a million float products");
    }

    [Fact]
    public void A_landing_reexpresses_it_with_the_cameras_rotation_and_nothing_moves_on_screen()
    {
        var sky = new SkyFrame(Quaternion.CreateFromYawPitchRoll(1.1f, 0.2f, -0.4f), Pole);
        for (var i = 0; i < 600; i++) sky.Advance(Pole, 0.002, Frame);
        var star = Vector3.Normalize(new Vector3(0.3f, 0.5f, -0.8f)); // a backdrop direction
        var camera = Quaternion.CreateFromYawPitchRoll(-0.7f, 0.1f, 0.25f); // the camera's orientation in the old frame
        var inv = Quaternion.CreateFromYawPitchRoll(0.4f, -1.2f, 0.6f); // Land's inv.Basis, as a rotation
        var seenBefore = Vector3.Transform(sky.ToPlanet(star), Quaternion.Inverse(camera)); // the star in camera space
        sky.Reexpress(inv);
        var cameraAfter = inv * camera; // Land re-expresses the camera by the same rotation
        var seenAfter = Vector3.Transform(sky.ToPlanet(star), Quaternion.Inverse(cameraAfter));
        Vector3.Distance(seenBefore, seenAfter).Should().BeLessThan(1e-5f, "the same direction in camera space: 0 px at touchdown");
        Vector3.Distance(sky.Pole, Vector3.Transform(Pole, inv)).Should().BeLessThan(1e-5f, "the pole is carried until the new world gives its own");
    }

    [Fact]
    public void A_new_pole_changes_only_the_axis_from_then_on()
    {
        var sky = new SkyFrame(Quaternion.Identity, Pole);
        for (var i = 0; i < 300; i++) sky.Advance(Pole, 0.01, Frame);
        var before = sky.Orientation;
        var other = Vector3.Normalize(new Vector3(0.2f, 0.9f, 0.3f));
        sky.Advance(other, 0.01, 0);
        Angle(sky.Orientation, before).Should().BeLessThan(1e-6f, "a re-seated world above moves nothing by itself");
        sky.Advance(other, 0.01, 1);
        var expected = Quaternion.CreateFromAxisAngle(other, 0.01f) * before;
        Angle(sky.Orientation, expected).Should().BeLessThan(1e-5f);
        Vector3.Distance(sky.Pole, other).Should().BeLessThan(1e-6f);
    }

    [Fact]
    public void Every_frame_moves_it_by_one_frames_turn_at_most()
    {
        var sky = new SkyFrame(Quaternion.Identity, Pole);
        var rate = 12.0 / 60 * Math.PI / 180;
        var random = new Random(7);
        var previous = sky.Orientation;
        for (var i = 0; i < 5000; i++)
        {
            // A wandering pole (a stand-in world above replaced, re-seats) and an occasional landing.
            var pole = Vector3.Normalize(Pole + new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f) * (random.Next(100) == 0 ? 1 : 0));
            sky.Advance(pole, rate, Frame);
            Angle(sky.Orientation, previous).Should().BeLessThan((float)(rate * Frame) + 1e-5f);
            previous = sky.Orientation;
        }
    }

    [Fact]
    public void Unusable_input_changes_nothing()
    {
        var sky = new SkyFrame(Quaternion.Identity, Pole);
        sky.Advance(Vector3.Zero, 0.1, 1);
        Vector3.Distance(sky.Pole, Pole).Should().BeLessThan(1e-6f, "a zero pole keeps the current one");
        var o = sky.Orientation;
        sky.Advance(Pole, double.NaN, 1);
        sky.Reexpress(new Quaternion(float.NaN, 0, 0, 1));
        Angle(sky.Orientation, o).Should().BeLessThan(1e-6f);
    }

    [Fact]
    public void A_reset_is_the_only_jump_and_clears_the_turn()
    {
        var sky = new SkyFrame(Quaternion.Identity, Pole);
        sky.Advance(Pole, 1, 1);
        var fresh = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 2f);
        sky.Reset(fresh, Vector3.UnitZ);
        Angle(sky.Orientation, fresh).Should().BeLessThan(1e-6f);
        (sky.TurnedRadians, sky.Pole).Should().Be((0.0, Vector3.UnitZ));
    }
}
