using FileScape.Core.Units;

namespace FileScape.Core.Planets;

/// <summary>
/// How sky bodies are pointed at, highlighted, named and cycled on the surface (LSKY-14..16, LSKY-18, LSKY-20; AD-107): the
/// pick rule's minimum and radius, the hover's hysteresis, the hover ring, the keyboard focus order's snapshot, the path
/// context's length and the double-click hold. It exists so the interaction's feel is tuned in one place and shared by
/// hover, click, labels and keys (one <c>SkyPick</c> rule).
/// <para>
/// Slice F (foundation) created this record with the design's first defaults; slice N (interaction) owns it and its consumers
/// (SkyPick, PathContext, PlanetWorld.Interact/Overlay/SkyHighlight). Pixel values are viewport pixels (docs/units.md).
/// </para>
/// <para>
/// What a change must preserve: a hover target stays while the pointer is plausibly still on it (hysteresis keyed by id), and
/// a body that is hidden behind another is never picked, named or focused (LSKY-14).
/// </para>
/// </summary>
public sealed record SkyInteractionTuning
{
    /// <summary>A far body qualifies when the pointer is within max(<see cref="PickRadiusShare"/> × drawn radius, this) pixels of its centre (the overview's FOLLOW-1 rule).</summary>
    public float PickMinPixels { get; init; } = 8f;

    /// <summary>A far body's pick radius as a multiple of its drawn radius.</summary>
    public float PickRadiusShare { get; init; } = 1.25f;

    /// <summary>The hovered body stays hovered while the pointer is within this multiple of its pick radius plus <see cref="HoverHoldExtraPixels"/>.</summary>
    public float HoverHoldShare { get; init; } = 1.5f;

    /// <summary>The fixed part of the hover hold, pixels.</summary>
    public float HoverHoldExtraPixels { get; init; } = 4f;

    /// <summary>The hover hold is never smaller than this, pixels.</summary>
    public float HoverHoldMinPixels { get; init; } = 10f;

    /// <summary>The hover ring's radius as a multiple of the body's drawn radius.</summary>
    public float HoverRingShare { get; init; } = 1.25f;

    /// <summary>The hover ring is never smaller than this radius, pixels.</summary>
    public float HoverRingMinPixels { get; init; } = 7f;

    /// <summary>The hover ring's opacity: restrained (warm white at 55 %).</summary>
    public float HoverRingAlpha { get; init; } = 0.55f;

    /// <summary>The hover ring's line width, pixels.</summary>
    public float HoverRingLinePixels { get; init; } = 1.5f;

    /// <summary>The `[`/`]` focus order is snapshotted at the first press and kept until the camera turns more than this.</summary>
    public Degrees FocusSnapshotTurn { get; init; } = Degrees.Of(2f);

    /// <summary>…or until this long has passed since the last press.</summary>
    public TimeSpan FocusSnapshotHold { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>The path context shows at most this many ancestor names.</summary>
    public int PathContextMaxNames { get; init; } = 3;

    /// <summary>The path context is at most this many characters, with a leading "…" when cut.</summary>
    public int PathContextMaxChars { get; init; } = 48;

    /// <summary>A double-click keeps the first click's target for this long, as the overview's name double-click does.</summary>
    public TimeSpan DoubleClickHold { get; init; } = TimeSpan.FromSeconds(0.6);

    /// <summary>A belt moon at least this large (radius, metres) occludes far bodies and is pickable; smaller ones are neither.</summary>
    public Meters OccludingMoonMinRadius { get; init; } = Meters.Of(1.2f);

    /// <summary>Throws when a value would make picking impossible or flicker (called through <see cref="CelestialTuning.Validate"/>).</summary>
    public void Validate()
    {
        static void Require(bool ok, string what)
        {
            if (!ok) throw new ArgumentOutOfRangeException(nameof(SkyInteractionTuning), what);
        }

        Require(PickMinPixels > 0 && PickRadiusShare >= 1, "the pick minimum must be positive and the pick radius at least the drawn radius");
        Require(HoverHoldShare >= 1 && HoverHoldExtraPixels >= 0 && HoverHoldMinPixels >= PickMinPixels, "the hover hold must not be smaller than the pick radius");
        Require(HoverRingShare >= 1 && HoverRingMinPixels > 0 && HoverRingAlpha is > 0 and <= 1 && HoverRingLinePixels > 0, "the hover ring must lie outside the body and be visible");
        Require(FocusSnapshotTurn.Value > 0 && FocusSnapshotHold > TimeSpan.Zero, "the focus snapshot's limits must be positive");
        Require(PathContextMaxNames >= 1 && PathContextMaxChars >= 8, "the path context must show at least one name in at least 8 characters");
        Require(DoubleClickHold >= TimeSpan.Zero && OccludingMoonMinRadius.Value >= 0, "the double-click hold and the occluding moon size must not be negative");
    }
}
