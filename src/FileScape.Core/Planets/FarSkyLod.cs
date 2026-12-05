using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// One far body offered to the level of detail (AD-107, design 2.6.3): its index in the layer, its group, where it hangs in its
/// group's own angular frame (unit), how large it is drawn (pixels of radius), its rank weight, a stable tie-break key (its
/// path, never its id: ids follow discovery order), whether it is pinned, whether it was accepted last time (hysteresis), and its
/// parent's index (−1 at the top).
/// </summary>
public readonly record struct FarLodItem(int Index, int Group, Vector3 Direction, float Pixels, float Weight, string Key, bool Pinned, bool WasAccepted, int Parent);

/// <summary>
/// A cluster haze standing for far bodies too small or too close to draw one by one (design 2.6.3): its root (an accepted
/// ancestor, or the topmost unaccepted one in the group, which is what a click on the haze selects), how many bodies it holds,
/// and how far they spread from the root, radians.
/// </summary>
public readonly record struct FarCluster(int Root, int Members, float ExtentRadians, bool RootAccepted);

/// <summary>What the level of detail decided: drawn one by one, the cluster each folded body belongs to (−1: drawn or none), the clusters drawn, and what each cap turned away.</summary>
public sealed record FarLodResult(bool[] Accepted, int[] ClusterOf, IReadOnlyList<FarCluster> Clusters, int GlobesCapped, int ClustersCapped)
{
    public int Globes => Accepted.Count(a => a);

    /// <summary>Bodies a drawn cluster stands for.</summary>
    public int Folded => Clusters.Sum(c => c.Members);
}

/// <summary>
/// The far layer's level of detail (AD-107, LSKY-12; design 2.6.3): which far bodies are drawn one by one, and which fold into a
/// cluster haze. Greedy, in each group's own angular frame (a group moves rigidly, so its spacing holds as the sky wheels):
/// largest first by drawn pixels × (1 + weight), each accepted only if no accepted body of its group is nearer than the
/// spacing, with hysteresis (a body drawn last time stays down to <see cref="FarSkyTuning.MergePixels"/>; a new one needs
/// <see cref="FarSkyTuning.SplitPixels"/>; the first decision uses <see cref="FarSkyTuning.MinSpacingPixels"/>). Pinned bodies
/// (selected, hovered, focused, a trip's destination) are always drawn. A body below <see cref="FarSkyTuning.ResolvePixels"/>
/// folds. Rejected bodies fold into their nearest accepted ancestor's cluster, else into the cluster of their topmost ancestor
/// in the group.
/// <para>
/// Why: the overview's ring rule (<see cref="OverviewDetail"/>) assumes a camera outside the systems; seen from inside, what
/// crowds is what lies close in angle. The caps are rendering budgets, not a surface-only population cutoff: reaching one folds
/// the lowest-ranked bodies first and is reported; a nearby or prominent body always outranks a small far one.
/// </para>
/// <para>
/// What a change must preserve: the result does not depend on the order of the items (ranks tie-break on the key, a path),
/// so discovery order never decides what is drawn; pinned bodies are always accepted; every rejected body that a drawn cluster
/// stands for is counted once; within a visit a drawn haze keeps its place in the cluster budget while it still stands for
/// folded bodies. Engine-free, deterministic; runs on the far layer's worker.
/// </para>
/// </summary>
public static class FarSkyLod
{
    /// <summary>A listed folder's rank weight: what you have seen inside matters more than a name (the rank is pixels × (1 + weight)).</summary>
    public const float ListedWeight = 1f;

    /// <summary>A partly listed folder's rank weight.</summary>
    public const float PartialWeight = 0.5f;

    /// <summary>Added to a body hanging directly from its group's anchor (the systems a halo is made of), so a halo shows its main systems before their moons.</summary>
    public const float TopLevelWeight = 1f;

    /// <summary>The rank weight of a body (see <see cref="ListedWeight"/>, <see cref="PartialWeight"/>, <see cref="TopLevelWeight"/>).</summary>
    public static float Weight(Discovery discovery, bool topLevel) =>
        (discovery == Discovery.Listed ? ListedWeight : discovery == Discovery.Partial ? PartialWeight : 0f) + (topLevel ? TopLevelWeight : 0f);

    /// <summary>
    /// Decides the drawn set over <paramref name="items"/> (any order) for a layer of <paramref name="bodyCount"/> bodies at
    /// <paramref name="pixelsPerRadian"/>. <paramref name="firstDecision"/>: no earlier decision to keep (hysteresis off).
    /// <paramref name="keptHazes"/>: the layer indices of the cluster roots drawn by the previous decision of this visit; while
    /// they still stand for folded bodies they keep their places in the cluster budget, so a merge at the cap does not swap
    /// hazes in and out.
    /// </summary>
    public static FarLodResult Decide(IReadOnlyList<FarLodItem> items, int bodyCount, float pixelsPerRadian, FarSkyTuning tuning, bool firstDecision, IReadOnlySet<int>? keptHazes = null)
    {
        var accepted = new bool[bodyCount];
        var clusterOf = new int[bodyCount];
        Array.Fill(clusterOf, -1);
        if (items.Count == 0 || !(pixelsPerRadian > 0)) return new FarLodResult(accepted, clusterOf, [], 0, 0);

        var order = items.ToArray();
        Array.Sort(order, (a, b) =>
        {
            if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
            var c = (b.Pixels * (1 + b.Weight)).CompareTo(a.Pixels * (1 + a.Weight));
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        });

        // A grid of cells per group in its unit-sphere frame, the cell as wide as the widest spacing, so a neighbour within
        // the spacing is always in one of the 27 cells round a body's own.
        var widest = MathF.Max(tuning.SplitPixels, MathF.Max(tuning.MinSpacingPixels, tuning.MergePixels)) / pixelsPerRadian;
        var cell = MathF.Max(widest, 1e-5f);
        var grid = new Dictionary<(int, int, int, int), List<Vector3>>();
        (int, int, int, int) Cell(int g, Vector3 d) => (g, (int)MathF.Floor(d.X / cell), (int)MathF.Floor(d.Y / cell), (int)MathF.Floor(d.Z / cell));

        bool Clear(FarLodItem it, float spacingRadians)
        {
            var (g, x, y, z) = Cell(it.Group, it.Direction);
            var chord = 2 * MathF.Sin(MathF.Min(spacingRadians, MathF.PI) / 2);
            var chordSquared = chord * chord;
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue((g, x + dx, y + dy, z + dz), out var list)) continue;
                foreach (var d in list)
                {
                    if (Vector3.DistanceSquared(d, it.Direction) < chordSquared) return false;
                }
            }

            return true;
        }

        var globes = 0;
        var globesCapped = 0;
        foreach (var it in order)
        {
            if (!it.Pinned)
            {
                if (it.Pixels < tuning.ResolvePixels) continue;
                var spacing = (firstDecision ? tuning.MinSpacingPixels : it.WasAccepted ? tuning.MergePixels : tuning.SplitPixels) / pixelsPerRadian;
                if (!Clear(it, spacing)) continue;
                if (globes >= tuning.GlobeCap)
                {
                    globesCapped++;
                    continue;
                }
            }

            accepted[it.Index] = true;
            globes++;
            var key = Cell(it.Group, it.Direction);
            if (!grid.TryGetValue(key, out var cellList)) grid[key] = cellList = [];
            cellList.Add(it.Direction);
        }

        // Folding: each rejected body into its nearest accepted ancestor in its group, else its topmost ancestor there.
        var byIndex = new Dictionary<int, FarLodItem>(items.Count);
        foreach (var it in items) byIndex[it.Index] = it;
        var members = new Dictionary<int, (int Count, float Extent)>();
        foreach (var it in items)
        {
            if (accepted[it.Index]) continue;
            var root = -1;
            var top = it.Index;
            for (var p = it.Parent; p >= 0 && byIndex.TryGetValue(p, out var pi) && pi.Group == it.Group; p = pi.Parent)
            {
                top = p;
                if (accepted[p])
                {
                    root = p;
                    break;
                }
            }

            if (root < 0) root = top;
            var rootDir = byIndex[root].Direction;
            var extent = 2 * MathF.Asin(Math.Clamp(Vector3.Distance(rootDir, it.Direction) / 2, 0f, 1f));
            var m = members.GetValueOrDefault(root);
            members[root] = (m.Count + 1, MathF.Max(m.Extent, extent));
            clusterOf[it.Index] = root;
        }

        // The cluster budget, ranked like the globes (review: by member count, a merge reshuffled it): hazes drawn last time
        // first, then by their root's drawn pixels × (1 + weight), then by members, ties by key. The rest are counted and their
        // members stay folded, undrawn.
        float RootRank(int root) => byIndex[root].Pixels * (1 + byIndex[root].Weight);
        var clusters = members.Select(kv => new FarCluster(kv.Key, kv.Value.Count, kv.Value.Extent, accepted[kv.Key]))
            .OrderByDescending(c => keptHazes?.Contains(c.Root) == true)
            .ThenByDescending(c => RootRank(c.Root)).ThenByDescending(c => c.Members)
            .ThenBy(c => byIndex[c.Root].Key, StringComparer.Ordinal).ToList();
        var clustersCapped = Math.Max(0, clusters.Count - tuning.ClusterCap);
        if (clustersCapped > 0)
        {
            var dropped = clusters.Skip(tuning.ClusterCap).Select(c => c.Root).ToHashSet();
            clusters = clusters.Take(tuning.ClusterCap).ToList();
            for (var i = 0; i < clusterOf.Length; i++)
            {
                if (clusterOf[i] >= 0 && dropped.Contains(clusterOf[i])) clusterOf[i] = -1;
            }
        }

        return new FarLodResult(accepted, clusterOf, clusters, globesCapped, clustersCapped);
    }
}
