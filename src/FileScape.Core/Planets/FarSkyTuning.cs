using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// Where the far layer puts the discovered universe in the surface's sky (LSKY-11): as halos round the bodies that lead to
/// each part of it (the design's choice), or as one projection of the overview's directions (the recorded fallback, built only
/// if halos read badly).
/// </summary>
public enum FarPlacement
{
    /// <summary>Descendants round their crown world, everything beyond round the world above, omitted children round the belt plane.</summary>
    Halo,

    /// <summary>One global rotation of the overview's directions from the occupied world.</summary>
    Projection,
}

/// <summary>
/// How the discovered universe is drawn in the surface's sky (LSKY-11..13; AD-107): the shell it hangs on, when a body is
/// resolved, faint, shaded or capped, the level of detail's spacing and budgets, the fades that keep asynchronous discovery
/// calm, how often it may relayout, and the halo geometry. It exists so the far layer's look and cost are tuned in one place.
/// <para>
/// Slice F (foundation) created this record with the design's first defaults; slice U (universe in the sky) owns it and its
/// consumers (FarSky, FarSkyLod, FarSkyContinuity, PlanetWorld.FarSky). Pixel values are drawn radii in viewport pixels of a
/// 1600×900 window at the 62° field of view (docs/units.md).
/// </para>
/// <para>
/// What a change must preserve: no value here is a surface-only population cutoff (LSKY-12: the caps fold the lowest-ranked
/// bodies into clusters, they never hide nearby or prominent destinations); the shell stays inside the surface camera's far
/// plane (4,000 m, PlanetWorld.Universe) and beyond everything composed.
/// </para>
/// </summary>
public sealed record FarSkyTuning
{
    /// <summary>The radius of the shell the far layer is drawn on, metres from the occupied world's centre: inside the 4,000 m far plane, behind everything composed.</summary>
    public Meters Shell { get; init; } = Meters.Of(2000f);

    /// <summary>A body drawn smaller than this radius, pixels, is folded into its nearest accepted ancestor's cluster.</summary>
    public float ResolvePixels { get; init; } = 1.5f;

    /// <summary>From <see cref="ResolvePixels"/> to this radius, pixels, a body's emission ramps from <see cref="FaintBrightnessShare"/> to full.</summary>
    public float FullBrightPixels { get; init; } = 6f;

    /// <summary>The emission share of a body just resolved, so faint bodies stay dimmer than the backdrop's bright stars.</summary>
    public float FaintBrightnessShare { get; init; } = 0.35f;

    /// <summary>From this radius, pixels, a body is a shaded globe with its overview pattern and spin.</summary>
    public float ShadedGlobePixels { get; init; } = 6f;

    /// <summary>No far body is drawn larger than this radius, pixels, so the composed crown stays dominant.</summary>
    public float MaxPixels { get; init; } = 48f;

    /// <summary>The level of detail's minimum spacing between accepted bodies, pixels (greedy, largest first).</summary>
    public float MinSpacingPixels { get; init; } = 12f;

    /// <summary>Hysteresis of <see cref="MinSpacingPixels"/>: a cluster splits above this spacing, pixels.</summary>
    public float SplitPixels { get; init; } = 14f;

    /// <summary>Hysteresis of <see cref="MinSpacingPixels"/>: two accepted bodies merge below this spacing, pixels.</summary>
    public float MergePixels { get; init; } = 10f;

    /// <summary>The most individually drawn far globes (one MultiMesh, about 80 triangles each). Reaching it is logged; the lowest-ranked fold first.</summary>
    public int GlobeCap { get; init; } = 1500;

    /// <summary>The most cluster hazes drawn.</summary>
    public int ClusterCap { get; init; } = 300;

    /// <summary>A newly ready far layer fades in over this long after an arrival.</summary>
    public TimeSpan FadeIn { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>The far layer fades out over this long when a flight to a neighbour is released.</summary>
    public TimeSpan FlightFadeOut { get; init; } = TimeSpan.FromSeconds(0.6);

    /// <summary>A body discovered during a visit grows and fades in from its parent's drawn place over this long.</summary>
    public TimeSpan NewBodyGrow { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>A body folded by the budget or deleted fades out over this long (a pinned one is held until released).</summary>
    public TimeSpan RemovedFade { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>A cluster haze whose membership changed eases its drawn member count and spread to the new ones over about this long (its size and glow never jump).</summary>
    public TimeSpan HazeChange { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The far layout is computed again during play at most this often, and only when attention's listing changed.</summary>
    public TimeSpan RelayoutInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Halos (the design) or one projection (the fallback).</summary>
    public FarPlacement Placement { get; init; } = FarPlacement.Halo;

    /// <summary>A halo starts this many times the anchor's drawn angular radius from its centre (ρ'_a = share × ρ_a).</summary>
    public float AnchorDiscShare { get; init; } = 1.15f;

    /// <summary>The narrowest family halo, beyond the anchor's disc.</summary>
    public Degrees FamilyConeMin { get; init; } = Degrees.Of(4f);

    /// <summary>The widest family halo.</summary>
    public Degrees FamilyConeMax { get; init; } = Degrees.Of(10f);

    /// <summary>How much wider a family halo grows per factor of ten in its subtree's size (Φ = min + per-decade × log10(1 + size)).</summary>
    public Degrees FamilyConePerDecade { get; init; } = Degrees.Of(2f);

    /// <summary>A far body's colour is multiplied by this at 0° elevation above the arrival horizon, rising to 1 at <see cref="HorizonFullElevation"/>.</summary>
    public float HorizonDimShare { get; init; } = 0.5f;

    /// <summary>The elevation from which a far body is drawn at full colour.</summary>
    public Degrees HorizonFullElevation { get; init; } = Degrees.Of(20f);

    /// <summary>Far bodies outside a cone of this half-angle round the view direction are culled before mapping.</summary>
    public Degrees ViewCone { get; init; } = Degrees.Of(75f);

    /// <summary>A newly discovered body that would land within this share of its siblings' minimum chord is deferred to the next re-place.</summary>
    public float DeferChordShare { get; init; } = 0.6f;

    /// <summary>
    /// Within a visit the append-only layer may grow to this many times the layout budget (6,000) before newly discovered
    /// bodies wait for the next full re-place: bounds the per-frame composition cost of a very long visit.
    /// </summary>
    public float MergedBodiesShare { get; init; } = 1.5f;

    /// <summary>
    /// The level of detail is decided again (same layout) when the view's scale changes by more than this share since it was
    /// decided: the telescope narrowing the field resolves more far bodies.
    /// </summary>
    public float RedecideScaleShare { get; init; } = 0.15f;

    /// <summary>Throws when a value would put the layer in front of the crown, draw nothing, or flicker (called through <see cref="CelestialTuning.Validate"/>).</summary>
    public void Validate()
    {
        static void Require(bool ok, string what)
        {
            if (!ok) throw new ArgumentOutOfRangeException(nameof(FarSkyTuning), what);
        }

        static bool Share(float v) => v is >= 0 and <= 1;

        Require(Shell.IsFinite && Shell.Value > 0 && Shell.Value < 4000f, "the shell must lie inside the surface camera's 4,000 m far plane");
        Require(ResolvePixels > 0 && FullBrightPixels >= ResolvePixels && ShadedGlobePixels >= ResolvePixels && MaxPixels >= ShadedGlobePixels, "the pixel thresholds must rise: resolve, full bright and shaded, then the cap");
        Require(Share(FaintBrightnessShare) && Share(HorizonDimShare), "the brightness shares must be between 0 and 1");
        Require(MinSpacingPixels > 0 && MergePixels <= MinSpacingPixels && SplitPixels >= MinSpacingPixels, "the spacing must be positive with merge ≤ spacing ≤ split (hysteresis)");
        Require(GlobeCap > 0 && ClusterCap >= 0, "the globe cap must be positive and the cluster cap not negative");
        Require(FadeIn >= TimeSpan.Zero && FlightFadeOut >= TimeSpan.Zero && NewBodyGrow >= TimeSpan.Zero && RemovedFade >= TimeSpan.Zero && HazeChange >= TimeSpan.Zero, "the fades must not be negative");
        Require(RelayoutInterval > TimeSpan.Zero, "the relayout interval must be positive");
        Require(AnchorDiscShare >= 1 && float.IsFinite(AnchorDiscShare), "a halo must start outside its anchor's disc");
        Require(FamilyConeMin.Value > 0 && FamilyConeMax >= FamilyConeMin && FamilyConePerDecade.Value >= 0, "the family cone must be positive and its maximum not below its minimum");
        Require(HorizonFullElevation.Value > 0 && ViewCone.Value > 0 && ViewCone.Value <= 180, "the horizon elevation and the view cone must be positive");
        Require(Share(DeferChordShare), "the defer share must be between 0 and 1");
        Require(MergedBodiesShare >= 1 && float.IsFinite(MergedBodiesShare), "the merged layer must be allowed at least the budget");
        Require(RedecideScaleShare > 0 && float.IsFinite(RedecideScaleShare), "the re-decide share must be positive");
    }
}
