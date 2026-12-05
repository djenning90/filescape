using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>One sky body the keyboard focus may step to: its folder id and its angle from the view's centre, radians.</summary>
/// <param name="Id">The folder it leads to.</param>
/// <param name="FromCentreRadians">The angle between the camera's forward and the direction to its centre, radians.</param>
public readonly record struct SkyFocusEntry(int Id, float FromCentreRadians);

/// <summary>
/// The order <c>]</c> and <c>[</c> step through the sky's bodies on the surface (AD-107, LSKY-20; design 2.7.3): every
/// pickable, drawn, unoccluded body in view, nearest the view's centre first. The order is snapshotted at a press and kept
/// while the presses come quickly and the camera holds still, so stepping visits each body once instead of jumping about as
/// the sky turns; it is taken again when the camera has turned more than <see cref="SkyInteractionTuning.FocusSnapshotTurn"/>
/// or <see cref="SkyInteractionTuning.FocusSnapshotHold"/> has passed since the last press.
/// <para>
/// It exists so the keyboard reaches the same bodies as the pointer (the app builds the visible list from the same candidates
/// and occlusion as <see cref="SkyPick"/>) without a second notion of what is in view.
/// </para>
/// <para>
/// What a change must preserve: deterministic (ties on the angle end on the lower id); a body that is no longer in the
/// visible list is skipped, never focused (LSKY-14: a body that moved behind a world is not reachable); the first press with
/// nothing focused from the order goes to the nearest-centre body whichever key it is. Main thread (it keeps state).
/// </para>
/// </summary>
public sealed class SkyFocusCycle
{
    private readonly List<int> _order = [];
    private Vector3 _forward;
    private TimeSpan _lastPress;
    private bool _has;

    /// <summary>The snapshotted order (nearest the centre first), for probes and tests.</summary>
    public IReadOnlyList<int> Order => _order;

    /// <summary>Drops the snapshot (a new world, the overview): the next press takes a fresh one.</summary>
    public void Reset()
    {
        _order.Clear();
        _has = false;
    }

    /// <summary>
    /// One press: <paramref name="direction"/> +1 for <c>]</c>, −1 for <c>[</c>. <paramref name="visible"/> is what is in view
    /// and pickable now, <paramref name="forward"/> the camera's unit forward, <paramref name="now"/> the game clock and
    /// <paramref name="current"/> the body focused or selected now (−1: none). Returns the id to focus, or −1 when nothing is in view.
    /// </summary>
    public int Step(IReadOnlyList<SkyFocusEntry> visible, int direction, Vector3 forward, TimeSpan now, int current, SkyInteractionTuning tuning)
    {
        if (visible.Count == 0)
        {
            Reset();
            return -1;
        }

        var turned = _has && Angle(_forward, forward) > tuning.FocusSnapshotTurn.ToRadians();
        var stale = _has && now - _lastPress > tuning.FocusSnapshotHold;
        if (!_has || turned || stale || !AnyVisible(visible)) Snapshot(visible, forward);
        _lastPress = now;
        var at = _order.IndexOf(current);
        if (at < 0) return FirstVisible(visible);
        var step = direction >= 0 ? 1 : -1;
        for (var k = 1; k <= _order.Count; k++)
        {
            var id = _order[((at + step * k) % _order.Count + _order.Count) % _order.Count];
            if (Contains(visible, id)) return id;
        }

        return FirstVisible(visible);
    }

    private void Snapshot(IReadOnlyList<SkyFocusEntry> visible, Vector3 forward)
    {
        _order.Clear();
        var sorted = visible.ToArray();
        Array.Sort(sorted, (a, b) => a.FromCentreRadians != b.FromCentreRadians ? a.FromCentreRadians.CompareTo(b.FromCentreRadians) : a.Id.CompareTo(b.Id));
        foreach (var e in sorted)
        {
            if (!_order.Contains(e.Id)) _order.Add(e.Id);
        }

        _forward = forward;
        _has = true;
    }

    /// <summary>The first id of the order that is still visible (the nearest the centre at the snapshot).</summary>
    private int FirstVisible(IReadOnlyList<SkyFocusEntry> visible)
    {
        foreach (var id in _order)
        {
            if (Contains(visible, id)) return id;
        }

        return -1;
    }

    private bool AnyVisible(IReadOnlyList<SkyFocusEntry> visible) => _order.Any(id => Contains(visible, id));

    private static bool Contains(IReadOnlyList<SkyFocusEntry> visible, int id)
    {
        for (var i = 0; i < visible.Count; i++)
        {
            if (visible[i].Id == id) return true;
        }

        return false;
    }

    /// <summary>The angle between two directions, radians (atan2 form: exact for small angles).</summary>
    private static float Angle(Vector3 a, Vector3 b) => MathF.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b));
}
