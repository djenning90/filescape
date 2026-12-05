using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Slice N's highlights (AD-107, LSKY-16; design 2.7.2): the restrained hover ring and the selection ring on sky bodies (the
/// composed neighbours and the far bodies and clusters), and the same hover ring in the overview (a shared fix, decision D10),
/// and its part of the probe state. The rings are 2D circles drawn on the planets' screen layer at the body's projected centre,
/// sized from its drawn radius, so they sit exactly on what is rendered and need no mesh per body.
/// <para>
/// Why 2D rather than the overview's 3D torus: a screen-space circle is pixel-exact at any distance (the far shell is 2 km
/// away, where a world-space line would shimmer), costs one draw call, and, being a canvas item, is left out of clean
/// screenshots by the canvas cull mask with every other piece of interface (AD-100), so no capture code had to change.
/// The overview keeps its own 3D selection ring; only its hover ring is new.
/// </para>
/// <para>
/// What a change must preserve (the seam contract, frozen at slice F's merge): main thread only; rings are interface (never
/// in a clean capture); <see cref="UpdateUniverseHoverRing"/> is called once a frame while the overview is open, after its
/// hover is decided; a ring is drawn only for a body that is drawn and unoccluded this frame, centred on its projected
/// centre (LSKY-16: within 1 px); the hover ring is warm white at <see cref="SkyInteractionTuning.HoverRingAlpha"/>, line
/// <see cref="SkyInteractionTuning.HoverRingLinePixels"/>, radius drawn radius × <see cref="SkyInteractionTuning.HoverRingShare"/>
/// (at least <see cref="SkyInteractionTuning.HoverRingMinPixels"/>).
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>One ring to draw this frame: centre and radius in viewport pixels, colour, line width in pixels.</summary>
    private readonly record struct SkyRing(Vector2 Centre, float Radius, Color Colour, float Width);

    /// <summary>The control the rings are drawn on: full-rect, ignores the mouse, under the warp's flash on the planets' screen layer.</summary>
    private sealed partial class SkyRingLayer : Control
    {
        public readonly List<SkyRing> Rings = [];

        /// <summary>Segments per ring (smooth at the largest ring a far body can have).</summary>
        private const int RingSegments = 64;

        public override void _Draw()
        {
            foreach (var r in Rings) DrawArc(r.Centre, r.Radius, 0f, Mathf.Tau, RingSegments, r.Colour, r.Width, antialiased: true);
        }
    }

    private SkyRingLayer? _skyRings;

    /// <summary>The hover ring's warm white (its opacity is <see cref="SkyInteractionTuning.HoverRingAlpha"/>).</summary>
    private static readonly Color HoverRingColour = new(1f, 0.96f, 0.86f);

    /// <summary>The sky selection ring's colour: the overview selection ring's gold (PlanetWorld.Universe), a little translucent.</summary>
    private static readonly Color SelectRingColour = new(1f, 0.92f, 0.55f, 0.85f);

    /// <summary>The sky selection ring stands this far outside the drawn radius, as a share of it (the overview's torus sits at ≈ 1.6–1.75 radii).</summary>
    private const float SelectRingShare = 1.65f;

    /// <summary>…and at least this many pixels outside the body (a 2 px far body still gets a ring that reads), pixels.</summary>
    private const float SelectRingMinGapPixels = 6f;

    /// <summary>The selection ring's line, pixels (heavier than the hover's: the selection is the stronger statement).</summary>
    private const float SelectRingLinePixels = 2f;

    /// <summary>The rings drawn last frame (probes: which bodies have which ring, and where).</summary>
    public IReadOnlyList<(string Kind, int Id, Vector2 Centre, float Radius)> SkyRingsShown => _skyRingsShown;
    private readonly List<(string Kind, int Id, Vector2 Centre, float Radius)> _skyRingsShown = [];

    private SkyRingLayer SkyRings()
    {
        if (_skyRings != null) return _skyRings;
        _skyRings = new SkyRingLayer { Name = "SkyRings", MouseFilter = Control.MouseFilterEnum.Ignore };
        _skyRings.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var root = _overlay.GetChild<Control>(0);
        root.AddChild(_skyRings);
        root.MoveChild(_skyRings, 0); // under the warp's flash (drawn later, on top)
        return _skyRings;
    }

    /// <summary>Clears the rings (nothing to ring this frame: travelling).</summary>
    private void ClearSkyRings()
    {
        if (_skyRings == null || (_skyRings.Rings.Count == 0 && _skyRingsShown.Count == 0)) return;
        _skyRings.Rings.Clear();
        _skyRingsShown.Clear();
        _skyRings.QueueRedraw();
    }

    private void AddHoverRing(int id, Vector2 centre, float drawnPixels)
    {
        var t = SkyTuning;
        var r = MathF.Max(drawnPixels * t.HoverRingShare, t.HoverRingMinPixels);
        SkyRings().Rings.Add(new SkyRing(centre, r, HoverRingColour with { A = t.HoverRingAlpha }, t.HoverRingLinePixels));
        _skyRingsShown.Add(("hover", id, centre, r));
    }

    private void AddSelectRing(int id, Vector2 centre, float drawnPixels)
    {
        var r = MathF.Max(drawnPixels * SelectRingShare, drawnPixels + SelectRingMinGapPixels);
        SkyRings().Rings.Add(new SkyRing(centre, r, SelectRingColour, SelectRingLinePixels));
        _skyRingsShown.Add(("select", id, centre, r));
    }

    /// <summary>
    /// The surface's rings for this frame, after the hover and the signs are decided (from <c>UpdateSigns</c>): a hover ring on
    /// the hovered sky body and a selection ring on the selected one, each only while drawn, unoccluded and in front.
    /// </summary>
    private void UpdateSkyRings()
    {
        var layer = SkyRings();
        layer.Rings.Clear();
        _skyRingsShown.Clear();
        var selected = _s.Selection.Selected;
        if (selected >= 0 && SkyCandidateOf(selected) is { Pickable: true } s) AddSelectRing(selected, new Vector2(s.ScreenCentre.X, s.ScreenCentre.Y), s.DrawnPixels);
        if (_hovered >= 0 && _hoverHit.Sky && SkyCandidateOf(_hovered) is { Pickable: true } h) AddHoverRing(_hovered, new Vector2(h.ScreenCentre.X, h.ScreenCentre.Y), h.DrawnPixels);
        layer.QueueRedraw();
    }

    /// <summary>
    /// Called by <c>UpdateUniverse</c> once a frame after the overview's hover is decided: <paramref name="hovered"/> is the
    /// hovered world's folder id, or −1. Draws the same restrained hover ring as on the surface round its drawn disc.
    /// </summary>
    private void UpdateUniverseHoverRing(int hovered)
    {
        HideFakeFarWhenIdle();
        var layer = SkyRings();
        layer.Rings.Clear();
        _skyRingsShown.Clear();
        if (hovered >= 0 && _uniIndex.TryGetValue(hovered, out var i) && Drawn(i) && !_camera.IsPositionBehind(_uniBodies[i].At))
        {
            var (body, at) = _uniBodies[i];
            var centre = _camera.UnprojectPosition(at);
            var edge = _camera.UnprojectPosition(at + _camera.GlobalBasis.Y * DrawnRadius(body, at));
            AddHoverRing(hovered, centre, centre.DistanceTo(edge));
        }

        layer.QueueRedraw();
    }

    /// <summary>
    /// [direct] Probes: draws the overview's hover ring for <paramref name="id"/> now, as if the pointer were on it, and returns
    /// it (centre and radius, viewport pixels), or null when that world is not drawn. The overview reads the desktop's own
    /// cursor, which a journey does not move; the next frame draws the ring for the real hover again.
    /// </summary>
    public (Vector2 Centre, float Radius)? ProbeUniverseHoverRing(int id)
    {
        if (_universe == null) return null;
        UpdateUniverseHoverRing(id);
        return _skyRingsShown.FirstOrDefault(r => r.Kind == "hover" && r.Id == id) is { Kind: "hover" } r ? (r.Centre, r.Radius) : null;
    }

    /// <summary>Slice N's part of the probe state's <c>"sky"</c> object: <c>,"key":value…</c> (a leading comma).</summary>
    private string SkyInteractionStateJson()
    {
        var rings = string.Join(",", _skyRingsShown.Select(r => System.FormattableString.Invariant($"[\"{r.Kind}\",{r.Id},{r.Centre.X:0.#},{r.Centre.Y:0.#},{r.Radius:0.#}]")));
        return SkyPickStateJson() + $",\"rings\":[{rings}]";
    }
}
