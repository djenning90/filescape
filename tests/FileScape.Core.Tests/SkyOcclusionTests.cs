using System.Numerics;
using FileScape.Core.Planets;

namespace FileScape.Core.Tests;

/// <summary>
/// The one occlusion rule for picking, labels and focus (AD-107, LSKY-14): the ground, the world above and crown worlds hide
/// what is behind them; nothing hides what is in front; a sphere around the eye hides nothing (as RayPlanet); a body's own
/// sphere is ignored; the nearest occluder is the one reported.
/// </summary>
public class SkyOcclusionTests
{
    /// <summary>A camera 2 m above the ground of a 30 m world centred at the origin, and a far point on the 2 km shell.</summary>
    private static readonly Vector3 Eye = new(0, 32, 0);

    private static readonly SkySphere Ground = new(Vector3.Zero, 30, 1);

    [Fact]
    public void The_ground_hides_the_sky_below_the_horizon_and_not_above()
    {
        SkySphere[] spheres = [Ground];
        SkyOcclusion.Hidden(Eye, new Vector3(0, -2000, 0), spheres).Should().BeTrue("straight down, through the planet");
        SkyOcclusion.Hidden(Eye, new Vector3(0, 2000, 0), spheres).Should().BeFalse("straight up");
        SkyOcclusion.Hidden(Eye, new Vector3(2000, 32, 0), spheres).Should().BeFalse("level with the eye, above the horizon (the horizon dips)");
    }

    [Fact]
    public void A_world_hides_what_is_behind_it_but_not_what_is_in_front()
    {
        var above = new SkySphere(new Vector3(0, 80, -40), 12, 2);
        SkySphere[] spheres = [Ground, above];
        var behind = Eye + Vector3.Normalize(above.Centre - Eye) * 2000;
        SkyOcclusion.FirstOccluder(Eye, behind, spheres).Should().Be(1);
        var inFront = Eye + Vector3.Normalize(above.Centre - Eye) * 10;
        SkyOcclusion.Hidden(Eye, inFront, spheres).Should().BeFalse("closer than the world");
    }

    [Fact]
    public void The_nearest_occluder_is_reported()
    {
        var near = new SkySphere(new Vector3(0, 52, 0), 3, 5);
        var far = new SkySphere(new Vector3(0, 300, 0), 40, 6);
        SkySphere[] spheres = [far, near];
        SkyOcclusion.FirstOccluder(Eye, new Vector3(0, 2000, 0), spheres).Should().Be(1);
    }

    [Fact]
    public void A_sphere_round_the_eye_hides_nothing_and_a_bodys_own_sphere_is_ignored()
    {
        SkySphere[] around = [new(Eye, 5, 9)];
        SkyOcclusion.Hidden(Eye, new Vector3(0, 2000, 0), around).Should().BeFalse("as RayPlanet: the entry is behind");
        var crown = new SkySphere(new Vector3(20, 60, 0), 4, 7);
        SkySphere[] spheres = [Ground, crown];
        SkyOcclusion.Hidden(Eye, crown.Centre, spheres).Should().BeTrue("its centre is behind its own front face");
        SkyOcclusion.Hidden(Eye, crown.Centre, spheres, ownId: 7).Should().BeFalse("its own sphere does not hide it");
    }

    [Fact]
    public void A_grazing_miss_and_a_degenerate_point_hide_nothing()
    {
        SkySphere[] spheres = [new(new Vector3(0, 100, 0), 10, 3)];
        SkyOcclusion.Hidden(Eye, new Vector3(10.5f * 2000 / 68, 2000, 0), spheres).Should().BeFalse("passes just outside");
        SkyOcclusion.Hidden(Eye, Eye, spheres).Should().BeFalse("no ray");
        SkyOcclusion.Enter(Eye, Vector3.UnitY, new Vector3(0, 100, 0), 10).Should().BeApproximately(58, 1e-4f);
    }
}
