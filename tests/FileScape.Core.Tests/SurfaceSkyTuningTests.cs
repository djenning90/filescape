using FileScape.Core.Planets;
using FileScape.Core.Units;

namespace FileScape.Core.Tests;

/// <summary>
/// The living surface sky's tuning surface (AD-107): the defaults validate and are the design's first trial values; every
/// motion part may be switched off alone at zero; invalid values are refused through <see cref="CelestialTuning.Validate"/>;
/// the diagnostic <c>--test-sky=</c> override changes exactly the keys given, refuses typos, and never touches the overview's
/// orbits.
/// </summary>
public class SurfaceSkyTuningTests
{
    [Fact]
    public void The_defaults_validate_and_are_the_designs_first_trial()
    {
        var t = CelestialTuning.Default;
        t.Validate();
        t.Surface.Should().BeSameAs(SurfaceSkyTuning.Default);
        var m = t.Surface.Motion;
        (m.DayDegreesPerMinute, m.DriftAzimuth.Value, m.BeltDegreesPerMinute, m.FarOrbitFactor, m.SpinAxisTilt.Value).Should().Be((12f, 2.5f, 1.5f, 1f, 0f));
        (m.FastestSpin, m.SlowestSpin, m.FastestDrift, m.SlowestDrift).Should().Be((TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(6), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(5)));
        (t.Surface.Far.Shell.Value, t.Surface.Far.GlobeCap, t.Surface.Far.Placement).Should().Be((2000f, 1500, FarPlacement.Halo));
        (t.Surface.Interaction.PickMinPixels, t.Surface.Interaction.DoubleClickHold).Should().Be((8f, TimeSpan.FromSeconds(0.6)));
    }

    [Fact]
    public void Every_motion_part_switches_off_alone_at_zero()
    {
        var m = new SurfaceMotionTuning();
        foreach (var off in new[]
                 {
                     m with { DayDegreesPerMinute = 0 },
                     m with { DriftAzimuth = Degrees.Zero },
                     m with { FastestDrift = TimeSpan.Zero, SlowestDrift = TimeSpan.Zero },
                     m with { FastestSpin = TimeSpan.Zero, SlowestSpin = TimeSpan.Zero },
                     m with { BeltDegreesPerMinute = 0 },
                     m with { FarOrbitFactor = 0 },
                     m with { FarFastestSpin = TimeSpan.Zero, FarSlowestSpin = TimeSpan.Zero },
                 })
        {
            var t = CelestialTuning.Default with { Surface = SurfaceSkyTuning.Default with { Motion = off } };
            t.Validate();
        }
    }

    [Fact]
    public void Invalid_values_are_refused_through_the_celestial_tuning()
    {
        var bad = new Func<SurfaceSkyTuning, SurfaceSkyTuning>[]
        {
            s => s with { Motion = s.Motion with { DayDegreesPerMinute = -1 } },
            s => s with { Motion = s.Motion with { SpinAxisTilt = Degrees.Of(11) } },
            s => s with { Motion = s.Motion with { FastestSpin = TimeSpan.FromMinutes(6), SlowestSpin = TimeSpan.FromMinutes(3) } },
            s => s with { Motion = s.Motion with { DriftElevationShare = 1.5f } },
            s => s with { Far = s.Far with { Shell = Meters.Of(5000) } },
            s => s with { Far = s.Far with { MergePixels = 13 } },
            s => s with { Far = s.Far with { GlobeCap = 0 } },
            s => s with { Interaction = s.Interaction with { HoverHoldMinPixels = 4 } },
            s => s with { Interaction = s.Interaction with { PathContextMaxNames = 0 } },
        };
        foreach (var make in bad)
        {
            var t = CelestialTuning.Default with { Surface = make(SurfaceSkyTuning.Default) };
            var act = () => t.Validate();
            act.Should().Throw<ArgumentOutOfRangeException>();
            var clock = () => new CelestialClock(t);
            clock.Should().Throw<ArgumentOutOfRangeException>("the clock validates the tuning it is given");
        }
    }

    [Fact]
    public void The_test_sky_override_changes_exactly_the_keys_given()
    {
        var t = SurfaceSkyTuning.ApplyTestSky(CelestialTuning.Default, "day:12, drift:1.5,driftperiod:3-5,spin:2-4,belt:2.5,farorbit:2,farspin:5,tilt:10,rim:3,ovspin:8-16");
        var m = t.Surface.Motion;
        (m.DayDegreesPerMinute, m.DriftAzimuth.Value, m.BeltDegreesPerMinute, m.FarOrbitFactor, m.SpinAxisTilt.Value, m.SpinRimLimitPixelsPerSecond).Should().Be((12f, 1.5f, 2.5f, 2f, 10f, 3f));
        (m.FastestDrift, m.SlowestDrift).Should().Be((TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(5)));
        (m.FastestSpin, m.SlowestSpin).Should().Be((TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4)));
        (m.FarFastestSpin, m.FarSlowestSpin).Should().Be((TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5)));
        (t.FastestSpin, t.SlowestSpin).Should().Be((TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(16)), "ovspin: the overview's globe spin");
        (t.FastestOrbit, t.SlowestOrbit).Should().Be((CelestialTuning.Default.FastestOrbit, CelestialTuning.Default.SlowestOrbit), "the overview's accepted orbits are never touched");
        t.Surface.Far.Should().Be(CelestialTuning.Default.Surface.Far);
        t.Surface.Interaction.Should().Be(CelestialTuning.Default.Surface.Interaction);
    }

    [Fact]
    public void An_empty_override_is_the_basis()
    {
        SurfaceSkyTuning.ApplyTestSky(CelestialTuning.Default, "").Should().Be(CelestialTuning.Default);
        var only = SurfaceSkyTuning.ApplyTestSky(CelestialTuning.Default, "day:4");
        only.Should().Be(CelestialTuning.Default with { Surface = SurfaceSkyTuning.Default with { Motion = new SurfaceMotionTuning() with { DayDegreesPerMinute = 4 } } });
    }

    [Theory]
    [InlineData("dya:8")]
    [InlineData("day")]
    [InlineData("day:fast")]
    [InlineData("spin:3-x")]
    [InlineData("day:NaN")]
    public void A_typo_is_refused_not_measured_as_the_default(string spec)
    {
        var act = () => SurfaceSkyTuning.ApplyTestSky(CelestialTuning.Default, spec);
        act.Should().Throw<FormatException>();
    }

    [Theory]
    [InlineData("tilt:20")]
    [InlineData("spin:6-3")]
    [InlineData("day:-2")]
    public void An_override_that_does_not_validate_is_refused(string spec)
    {
        var act = () => SurfaceSkyTuning.ApplyTestSky(CelestialTuning.Default, spec);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
