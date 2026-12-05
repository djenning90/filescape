using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>A merge of a newer surface layout into the visit's (design 2.6.5): the merged bodies (parents first), the ids added, and the ids left for the next full re-place.</summary>
public sealed record FarMerge(IReadOnlyList<UniverseBody> Bodies, IReadOnlyList<int> Added, IReadOnlyList<int> Deferred);

/// <summary>
/// Asynchronous discovery in the surface's sky without rearrangement (AD-107, LSKY-13; design 2.6.5). Within a visit the far
/// layer is append-only: a body already there keeps its place for the whole visit (its only motion is its group's and the
/// internal orbits'), and a newly discovered one is added where it hangs from its parent's existing place. A full re-place
/// happens only while the layer is hidden (an arrival, a warp).
/// <para>
/// Why: seen from inside, a relayout of the overview moves existing worlds by 4.5–84° (the population investigation's
/// growth runs), which in the sky would read as worlds jumping or swapping. The overview can glide; the sky must not.
/// </para>
/// <para>
/// What a change must preserve: <see cref="Merge"/> never changes an existing body's offset, position, radius or ring (only
/// what it is known to hold); added bodies always follow their parent; a pinned id is never removed by the fades
/// (<see cref="FarSkyFades"/>); everything is deterministic for the same inputs. Engine-free; the merge runs on the far
/// layer's worker, the fades on the main thread.
/// </para>
/// </summary>
public static class FarSkyContinuity
{
    /// <summary>
    /// Merges <paramref name="next"/> (a fresh surface layout) into <paramref name="previous"/> (the visit's layer bodies).
    /// Existing ids keep their place and size and take only the new listing state; a new id whose parent is present is added
    /// at (its offset in <paramref name="next"/>) from its parent's existing place, unless it would land within
    /// <paramref name="deferChordShare"/> of its siblings' smallest spacing (then it waits for the next re-place), or the
    /// merged layer already holds <paramref name="maxBodies"/>. Ids only in <paramref name="previous"/> stay (a folder is never
    /// forgotten within a visit; the level of detail may fold it).
    /// </summary>
    public static FarMerge Merge(IReadOnlyList<UniverseBody> previous, IReadOnlyList<UniverseBody> next, float deferChordShare, int maxBodies)
    {
        var merged = new List<UniverseBody>(Math.Max(previous.Count, next.Count));
        var index = new Dictionary<int, int>(previous.Count + 16);
        var nextById = new Dictionary<int, UniverseBody>(next.Count);
        foreach (var b in next) nextById[b.NodeId] = b;
        var siblings = new Dictionary<int, List<Vector3>>();
        foreach (var b in previous)
        {
            var kept = nextById.TryGetValue(b.NodeId, out var nb) ? b with { Discovery = nb.Discovery, HiddenChildren = nb.HiddenChildren } : b;
            index[b.NodeId] = merged.Count;
            merged.Add(kept);
            if (b.ParentId >= 0)
            {
                if (!siblings.TryGetValue(b.ParentId, out var list)) siblings[b.ParentId] = list = [];
                list.Add(b.Offset);
            }
        }

        var added = new List<int>();
        var deferred = new List<int>();
        foreach (var b in next)
        {
            if (index.ContainsKey(b.NodeId)) continue;
            if (b.ParentId < 0 || !index.TryGetValue(b.ParentId, out var pi) || merged.Count >= maxBodies)
            {
                deferred.Add(b.NodeId);
                continue;
            }

            var sibs = siblings.GetValueOrDefault(b.ParentId);
            if (sibs != null && TooClose(b.Offset, sibs, deferChordShare))
            {
                deferred.Add(b.NodeId);
                continue;
            }

            var parent = merged[pi];
            index[b.NodeId] = merged.Count;
            merged.Add(b with { Position = parent.Position + b.Offset });
            added.Add(b.NodeId);
            if (sibs == null) siblings[b.ParentId] = sibs = [];
            sibs.Add(b.Offset);
        }

        return new FarMerge(merged, added, deferred);
    }

    /// <summary>
    /// Whether <paramref name="offset"/> lands within <paramref name="share"/> of the siblings' smallest spacing: the smallest
    /// distance between two existing siblings, or with one sibling its distance from the parent (the ring's radius).
    /// </summary>
    public static bool TooClose(Vector3 offset, IReadOnlyList<Vector3> siblings, float share)
    {
        if (siblings.Count == 0 || share <= 0) return false;
        var smallest = float.PositiveInfinity;
        if (siblings.Count == 1) smallest = siblings[0].Length();
        for (var i = 0; i < siblings.Count; i++)
        {
            for (var j = i + 1; j < siblings.Count; j++) smallest = MathF.Min(smallest, Vector3.Distance(siblings[i], siblings[j]));
        }

        if (!float.IsFinite(smallest) || smallest <= 0) return false;
        var limit = share * smallest;
        foreach (var s in siblings)
        {
            if (Vector3.Distance(s, offset) < limit) return true;
        }

        return false;
    }
}

/// <summary>
/// The far layer's per-body fades and growth (AD-107, LSKY-13; design 2.6.5): a body newly shown during a visit grows and fades
/// in from its parent's drawn place over <see cref="FarSkyTuning.NewBodyGrow"/>; one no longer shown (folded by the level of
/// detail) fades out over <see cref="FarSkyTuning.RemovedFade"/>; a pinned body is held at full strength until released, so a
/// hover target never vanishes under the pointer. A full re-place (<see cref="Reset"/>) shows everything at once: the whole
/// layer fades in instead (the app's layer fade).
/// <para>
/// What a change must preserve: fades move at most one step a frame (no flicker), are 0…1, and a pinned id that is known is
/// at 1 after the frame it was pinned in. Main thread only.
/// </para>
/// </summary>
public sealed class FarSkyFades
{
    /// <summary>One body's state, a mutable cell so a frame updates it without writing the dictionary (no allocation per frame).</summary>
    private sealed class Cell
    {
        public float Fade, Grow;
        public bool Target;
    }

    private readonly Dictionary<int, Cell> _state = [];
    private readonly List<int> _gone = [];

    /// <summary>Forgets everything and shows exactly <paramref name="shown"/> at full strength, grown (a full re-place).</summary>
    public void Reset(IEnumerable<int> shown)
    {
        _state.Clear();
        foreach (var id in shown) _state[id] = new Cell { Fade = 1f, Grow = 1f, Target = true };
    }

    /// <summary>
    /// The level of detail's new decision: ids in <paramref name="shown"/> are wanted; a wanted id not known before starts at 0
    /// and grows from its parent; ids no longer wanted fade out (and are forgotten once at 0).
    /// </summary>
    public void Want(IReadOnlySet<int> shown)
    {
        foreach (var (id, c) in _state) c.Target = shown.Contains(id);
        foreach (var id in shown)
        {
            if (!_state.ContainsKey(id)) _state[id] = new Cell { Fade = 0f, Grow = 0f, Target = true };
        }
    }

    /// <summary>One frame of <paramref name="dt"/>: fades and growth move toward their targets; pinned known ids are held at 1.</summary>
    public void Advance(TimeSpan dt, IReadOnlySet<int> pinned, FarSkyTuning tuning)
    {
        var seconds = (float)Math.Max(0, dt.TotalSeconds);
        var growStep = tuning.NewBodyGrow > TimeSpan.Zero ? seconds / (float)tuning.NewBodyGrow.TotalSeconds : 1f;
        var fadeStep = tuning.RemovedFade > TimeSpan.Zero ? seconds / (float)tuning.RemovedFade.TotalSeconds : 1f;
        _gone.Clear();
        foreach (var (id, c) in _state)
        {
            if (pinned.Contains(id))
            {
                c.Fade = c.Grow = 1f;
                continue;
            }

            if (c.Target && c.Fade >= 1f && c.Grow >= 1f) continue; // settled: the common case costs nothing more
            c.Fade = c.Target ? MathF.Min(1f, c.Fade + growStep) : MathF.Max(0f, c.Fade - fadeStep);
            c.Grow = MathF.Min(1f, c.Grow + growStep);
            if (!c.Target && c.Fade <= 0f) _gone.Add(id);
        }

        foreach (var id in _gone) _state.Remove(id);
    }

    /// <summary>The ids known now (wanted, or fading out).</summary>
    public IEnumerable<int> Ids => _state.Keys;

    /// <summary>How strongly <paramref name="id"/> is drawn now, 0…1 (0: unknown or faded out).</summary>
    public float Fade(int id) => _state.TryGetValue(id, out var c) ? c.Fade : 0f;

    /// <summary>How far <paramref name="id"/> has grown out of its parent's place, 0…1 (1: at its own place, full size).</summary>
    public float Grow(int id) => _state.TryGetValue(id, out var c) ? c.Grow : 1f;

    /// <summary>Ids with a fade above 0 (drawn, fading in or out).</summary>
    public IEnumerable<int> Visible => _state.Where(kv => kv.Value.Fade > 0f).Select(kv => kv.Key);

    /// <summary>Ids currently known (wanted or fading out).</summary>
    public int Count => _state.Count;
}

/// <summary>
/// The far layer's cluster hazes as drawn (AD-107, LSKY-13), keyed by the folder id of each haze's root: a haze the level of
/// detail adds fades in over <see cref="FarSkyTuning.NewBodyGrow"/> (as a new globe beside it grows in); one it drops fades
/// out over <see cref="FarSkyTuning.RemovedFade"/>; one whose membership changes eases its drawn member count and spread over
/// about <see cref="FarSkyTuning.HazeChange"/>. It exists because a merge or a new level of detail replaces the decided
/// clusters wholesale, and drawing those directly made hazes appear, vanish and change size in one frame (review).
/// <para>
/// What a change must preserve: fade, members and spread move at most one step a frame (no flicker); a full re-place
/// (<see cref="Reset"/>) shows its hazes at once (the whole layer fades in instead); a haze gone from the decision is still
/// drawn, with its last members and spread, until it has faded out. Main thread only.
/// </para>
/// </summary>
public sealed class FarHazeFades
{
    /// <summary>One haze as drawn now and what it is heading for; a mutable cell, so a frame writes no dictionary.</summary>
    public sealed class Haze
    {
        public float Fade, Members, Spread, TargetMembers, TargetSpread;
        public bool Target;
    }

    private readonly Dictionary<int, Haze> _state = [];
    private readonly List<int> _gone = [];

    /// <summary>Forgets everything and shows exactly <paramref name="clusters"/> (root folder id, members, spread in radians) at once.</summary>
    public void Reset(IEnumerable<(int RootId, int Members, float Spread)> clusters)
    {
        _state.Clear();
        foreach (var (id, m, sp) in clusters) _state[id] = new Haze { Fade = 1f, Members = m, Spread = sp, TargetMembers = m, TargetSpread = sp, Target = true };
    }

    /// <summary>The level of detail's new hazes: new ones start unseen, kept ones head for their new membership, the rest fade out.</summary>
    public void Want(IEnumerable<(int RootId, int Members, float Spread)> clusters)
    {
        foreach (var h in _state.Values) h.Target = false;
        foreach (var (id, m, sp) in clusters)
        {
            if (!_state.TryGetValue(id, out var h)) _state[id] = h = new Haze { Fade = 0f, Members = m, Spread = sp };
            (h.TargetMembers, h.TargetSpread, h.Target) = (m, sp, true);
        }
    }

    /// <summary>One frame of <paramref name="dt"/>: fades move toward their targets, members and spread ease to theirs; hazes faded out are forgotten.</summary>
    public void Advance(TimeSpan dt, FarSkyTuning tuning)
    {
        var seconds = (float)Math.Max(0, dt.TotalSeconds);
        var inStep = tuning.NewBodyGrow > TimeSpan.Zero ? seconds / (float)tuning.NewBodyGrow.TotalSeconds : 1f;
        var outStep = tuning.RemovedFade > TimeSpan.Zero ? seconds / (float)tuning.RemovedFade.TotalSeconds : 1f;
        var ease = tuning.HazeChange > TimeSpan.Zero ? MathF.Min(1f, seconds / (float)tuning.HazeChange.TotalSeconds) : 1f;
        _gone.Clear();
        foreach (var (id, h) in _state)
        {
            h.Fade = h.Target ? MathF.Min(1f, h.Fade + inStep) : MathF.Max(0f, h.Fade - outStep);
            h.Members += (h.TargetMembers - h.Members) * ease;
            h.Spread += (h.TargetSpread - h.Spread) * ease;
            if (!h.Target && h.Fade <= 0f) _gone.Add(id);
        }

        foreach (var id in _gone) _state.Remove(id);
    }

    /// <summary>Every haze known now (wanted, or fading out), by root folder id.</summary>
    public IReadOnlyDictionary<int, Haze> Hazes => _state;

    /// <summary>How strongly the haze rooted at <paramref name="rootId"/> is drawn now, 0…1.</summary>
    public float Fade(int rootId) => _state.TryGetValue(rootId, out var h) ? h.Fade : 0f;
}
