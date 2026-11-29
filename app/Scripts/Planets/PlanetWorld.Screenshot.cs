using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// What a screenshot needs from the planets (SHOT-02, SHOT-03, AD-100; the capture itself is Main.Screenshot.cs): the 3D
/// nodes that are interface rather than scenery, so the capture can hide them for its one frame, and a way to drop a left
/// press that has not yet become a click, so the release that arrives during or after the capture never selects or launches.
/// Preserve: only interface goes in <see cref="CaptureHiddenMarkers"/> — the overview's selection ring, the walkthrough's
/// beacon and the planets' selection and focus rings; the traveller, signs, halos and every scenic node stay in the picture.
/// </summary>
public partial class PlanetWorld
{
    /// <summary>The overview's selection ring is shown now (probes: put back after a capture hid it).</summary>
    public bool UniverseSelectRingVisible => _uniSelectRing is { Visible: true };

    /// <summary>
    /// Instrument (planets-screenshot, SHOT-02): the overview leaves its selection ring out of the next frames, by its own
    /// per-frame visibility rule, so a probe can draw the scene without the ring by a path other than the capture's.
    /// </summary>
    public bool ProbeHideUniverseRing { get; set; }

    /// <summary>The 3D interface markers that exist now (some are built lazily or only in the overview). Main thread.</summary>
    public IEnumerable<Node3D> CaptureHiddenMarkers()
    {
        if (_uniSelectRing != null) yield return _uniSelectRing;
        if (_beacon != null) yield return _beacon;
        foreach (var b in BodiesForCapture())
        {
            if (b.Visual == null) continue;
            foreach (var m in b.Visual.InterfaceMarkers()) yield return m;
        }
    }

    private IEnumerable<Body> BodiesForCapture()
    {
        if (_current != null) yield return _current;
        if (_parent != null) yield return _parent;
        foreach (var c in _children.Values) yield return c;
    }

    /// <summary>
    /// A capture began: a left press waiting to become a click is forgotten (as after a press that closed a panel), and so is
    /// the telescope's (it keeps its own press, and sees the mouse first): its release then ends a look, never aims or travels.
    /// </summary>
    public void CancelPendingClick()
    {
        ForgetPress();
        if (_scopePress != null) _scopeDragged = true; // the release is consumed as the end of a drag (PlanetWorld.Telescope.cs)
        _scopePressDouble = false;
        _scopeLastClickAimed = false; // as after a drag: the next click is a first click
    }
}
