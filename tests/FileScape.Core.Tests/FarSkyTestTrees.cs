using FileScape.Core.Model;
using FileScape.Core.Planets;
using FileScape.Core.Scanning;

namespace FileScape.Core.Tests;

/// <summary>
/// Folder-only trees for the far layer's tests (AD-107, slice U): built from a children function and listed on request, so a
/// test can grow a tree the way discovery does, or list the same names in another order (another discovery order: other ids).
/// Owns nothing but the tree it builds; deterministic.
/// </summary>
internal sealed class FarSkyTree
{
    public readonly FsTree Tree = new(new DataSourceInfo(DataOrigin.Synthetic, "synthetic://farsky", "farsky"));
    private readonly Dictionary<int, string> _path = [];
    private readonly Dictionary<string, int> _byPath = [];
    private readonly Func<string, IEnumerable<string>> _children;
    private readonly bool _reverse;

    /// <param name="reverse">List each folder's children in reverse name order (ids then differ from the forward tree's).</param>
    public FarSkyTree(Func<string, IEnumerable<string>> children, bool reverse = false)
    {
        _children = children;
        _reverse = reverse;
        var b = new ScanBatch();
        b.NewNodes.Add(new NodeRecord(0, -1, "root", NodeKind.Directory, 0, 0, 0, null, null, null, 0, DirScanState.Unlisted));
        Tree.Apply(b);
        _path[0] = "";
        _byPath[""] = 0;
    }

    public int Id(string path) => _byPath[path];

    public string PathOf(int id) => _path[id];

    public bool Has(string path) => _byPath.ContainsKey(path);

    /// <summary>Lists one folder (its children become known, unlisted).</summary>
    public void Answer(int id)
    {
        if (Tree[id].ScanState == DirScanState.Complete) return;
        var b = new ScanBatch();
        var next = Tree.Count;
        var names = _children(_path[id]).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (_reverse) names.Reverse();
        foreach (var name in names)
        {
            var cid = next++;
            b.NewNodes.Add(new NodeRecord(cid, id, name, NodeKind.Directory, 0, 0, 0, null, null, null, Tree[id].Depth + 1, DirScanState.Unlisted));
            _path[cid] = _path[id] + "/" + name;
            _byPath[_path[cid]] = cid;
        }

        b.DirectoryUpdates.Add(new DirectoryUpdate(id, DirScanState.Complete, 0));
        Tree.Apply(b);
    }

    /// <summary>Lists everything, breadth first, down to <paramref name="levels"/> below the root.</summary>
    public FarSkyTree ListAll(int levels = 12)
    {
        for (var i = 0; i < Tree.Count; i++)
        {
            if (Tree[i].Depth < levels) Answer(i);
        }

        return this;
    }

    /// <summary>
    /// The tests' universe: /home holds the world you stand on (occ) and six siblings with four children each; occ holds
    /// c0…c5, each a 3 × 3 system; the root also holds four wide branches b0…b3 (6 × 6).
    /// </summary>
    public static IEnumerable<string> Universe(string p)
    {
        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var depth = parts.Length;
        if (depth == 0) return ["home", "b0", "b1", "b2", "b3"];
        if (parts[0] == "home")
        {
            if (depth == 1) return ["occ", "s0", "s1", "s2", "s3", "s4", "s5"];
            if (parts[1] == "occ")
            {
                if (depth == 2) return Enumerable.Range(0, 6).Select(i => $"c{i}");
                return depth <= 4 ? Enumerable.Range(0, 3).Select(i => $"m{i}") : [];
            }

            return depth == 2 ? Enumerable.Range(0, 4).Select(i => $"k{i}") : [];
        }

        return depth <= 2 ? Enumerable.Range(0, 6).Select(i => $"x{i}") : [];
    }

    /// <summary>The composed sky of /home/occ in the tests: c0…c3 hung over pads, c4 in the belt, c5 omitted (the Own group).</summary>
    public FarSkyScene Scene() => new(Id("/home/occ"), Id("/home"), Enumerable.Range(0, 4).Select(i => Id($"/home/occ/c{i}")), [Id("/home/occ/c4")]);

    /// <summary>A far-layer job for /home/occ over this tree, laid out with the overview's rules (attention on occ).</summary>
    public FarSkyJob Job(FarSkyLayer? previous = null, float anchorRadiusRadians = 0.06f, float pixelsPerRadian = 749f, FarSkyTuning? tuning = null, IReadOnlySet<int>? pinned = null)
    {
        var attention = new OverviewAttention();
        var scene = Scene();
        var onTheWay = new HashSet<int>();
        for (var a = scene.Occupied; a >= 0; a = Tree[a].ParentId) onTheWay.Add(a);
        var radii = new Dictionary<int, float>();
        foreach (var c in scene.Crown) radii[c] = anchorRadiusRadians;
        radii[scene.Parent] = anchorRadiusRadians * 3;
        return new FarSkyJob
        {
            Tree = Tree,
            Root = 0,
            OnTheWay = onTheWay,
            Attention = attention.SurfaceAttention(scene.Occupied),
            Scene = scene,
            Previous = previous,
            AnchorRadii = radii,
            PixelsPerRadian = pixelsPerRadian,
            Pinned = pinned ?? new HashSet<int>(),
            Motion = new CelestialMotion(CelestialTuning.Default),
            Tuning = tuning ?? new FarSkyTuning(),
            KeyOf = Tree.FullPath,
            LookOf = _ => new WorldLook(System.Numerics.Vector3.One, System.Numerics.Vector3.Zero, WorldPattern.Plain, 0f),
        };
    }
}
