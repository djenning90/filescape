using System.Numerics;
using FileScape.Core.Model;

namespace FileScape.Core.Planets;

/// <summary>
/// What one far-layer job needs (AD-107; design 2.6.1), all captured on the main thread before the worker starts: the tree (held
/// still by a read lease), the layout's rules and attention snapshot, the composed sky, the visit's previous layer (null: a full
/// re-place), how large each halo anchor is drawn now, the view's scale, the pinned ids, the far layer's time, and how a body's
/// look and stable key are found.
/// </summary>
public sealed record FarSkyJob
{
    public required FsTree? Tree { get; init; }

    public Func<FsNode, bool>? Visible { get; init; }

    public int Root { get; init; }

    /// <summary>The way to where you stand (always laid out, as the overview's).</summary>
    public IReadOnlySet<int>? OnTheWay { get; init; }

    /// <summary><see cref="OverviewAttention.SurfaceAttention"/>, taken on the main thread.</summary>
    public UniverseLayout.Attention? Attention { get; init; }

    public required FarSkyScene Scene { get; init; }

    /// <summary>The visit's layer to merge into (append-only), or null for a full re-place.</summary>
    public FarSkyLayer? Previous { get; init; }

    /// <summary>Use <see cref="Previous"/>'s bodies as they are (a new level of detail only: the field of view changed).</summary>
    public bool ReuseLayout { get; init; }

    /// <summary>A layout supplied instead of computing one (the diagnostic population, tests).</summary>
    public IReadOnlyList<UniverseBody>? Layout { get; init; }

    /// <summary>Each halo anchor's drawn angular radius from the camera now, radians (crown worlds and the world above).</summary>
    public IReadOnlyDictionary<int, float> AnchorRadii { get; init; } = new Dictionary<int, float>();

    /// <summary>The view's scale at the centre, pixels per radian (viewport height ÷ (2 tan(fov/2))).</summary>
    public float PixelsPerRadian { get; init; } = 749f;

    public IReadOnlySet<int> Pinned { get; init; } = new HashSet<int>();

    /// <summary>The far layer's orbit time: surface seconds × <see cref="SurfaceMotionTuning.FarOrbitFactor"/>.</summary>
    public double FarSeconds { get; init; }

    public required CelestialMotion Motion { get; init; }

    public required FarSkyTuning Tuning { get; init; }

    /// <summary>A body's overview look (null: a ghost, known only by name). Called on the worker; reads the tree only.</summary>
    public Func<UniverseBody, WorldLook?>? LookOf { get; init; }

    /// <summary>A body's stable tie-break key (its path): never its id, which follows discovery order.</summary>
    public Func<int, string>? KeyOf { get; init; }
}

/// <summary>
/// The surface sky's discovered universe for one visit, as one job made it (AD-107, LSKY-11..13; design 2.6): the merged layout
/// bodies and their orbits, the group of each, each group's halo shape, the angles at the moment of placement, the level of
/// detail's decision and the looks of what is drawn. Built on a worker by <see cref="Build"/> and then handed to the main
/// thread, which only reads it (and composes its orbits once a frame, which is why it must then be used by one thread only).
/// <para>
/// It exists so the whole far-layer pipeline (<see cref="OverviewAttention.SurfaceLayout(FsTree, Func{FsNode, bool}?, int, IReadOnlySet{int}?, UniverseLayout.Attention)"/>
/// → <see cref="FarSkyContinuity.Merge"/> → <see cref="FarSky.Assign"/>/<see cref="FarSky.Shape"/> → <see cref="FarSkyLod.Decide"/>)
/// runs off the main thread in one engine-free, testable place.
/// </para>
/// <para>
/// What a change must preserve: a layer with a <see cref="FarSkyJob.Previous"/> of the same visit keeps every previous body's
/// rest place and every group's halo shape (append-only, LSKY-13); composed ids are never members; directions are taken from
/// the world you stand on (the overview's places composed with it as the anchor at the origin).
/// </para>
/// </summary>
public sealed class FarSkyLayer
{
    private FarSkyLayer(FarSkyScene scene, IReadOnlyList<UniverseBody> bodies, CelestialMotion motion)
    {
        Scene = scene;
        Bodies = bodies;
        Orbits = OrbitingUniverse.Of(bodies, motion);
        var n = bodies.Count;
        Index = Orbits.Index;
        ParentIndex = new int[n];
        for (var i = 0; i < n; i++) ParentIndex[i] = Index.TryGetValue(bodies[i].ParentId, out var p) ? p : -1;
        OccupiedIndex = Index.TryGetValue(scene.Occupied, out var o) ? o : -1;
        Places = new Vector3[n];
        Alpha = new float[n];
        Psi = new float[n];
        AngularRadius = new float[n];
        Looks = new WorldLook?[n];
        Keys = new string[n];
    }

    public FarSkyScene Scene { get; }

    /// <summary>The merged layout, parents first (composed bodies and ancestors included: they carry the structure).</summary>
    public IReadOnlyList<UniverseBody> Bodies { get; }

    public IReadOnlyDictionary<int, int> Index { get; }

    public int[] ParentIndex { get; }

    /// <summary>The world you stand on's index (−1: not laid out, so the layer is empty).</summary>
    public int OccupiedIndex { get; }

    public OrbitingUniverse Orbits { get; }

    /// <summary>Each body's group (−1: composed, or nowhere to hang it).</summary>
    public int[] Group { get; private set; } = [];

    public FarGroup[] Groups { get; private set; } = [];

    /// <summary>Places from the world you stand on at the placement's far time, overview metres.</summary>
    public Vector3[] Places { get; }

    /// <summary>At placement: each member's angle from its anchor and azimuth round it (radians; 0 for Own), and its true angular radius.</summary>
    public float[] Alpha { get; }

    public float[] Psi { get; }

    public float[] AngularRadius { get; }

    public FarLodResult Lod { get; private set; } = new([], [], [], 0, 0);

    /// <summary>The overview look of each drawn body and cluster root (null: a ghost, or not needed).</summary>
    public WorldLook?[] Looks { get; }

    public string[] Keys { get; }

    /// <summary>Ids this job added to the visit (append-only merge) and how many it left for the next re-place.</summary>
    public IReadOnlyList<int> Added { get; private set; } = [];

    public int Deferred { get; private set; }

    /// <summary>A full re-place (not a merge into the visit's layer).</summary>
    public bool FullReplace { get; private set; }

    /// <summary>Members (the far layer's candidates: laid out and not composed).</summary>
    public int Members { get; private set; }

    /// <summary>The worker time this job took.</summary>
    public TimeSpan Elapsed { get; private set; }

    /// <summary>The scale the level of detail was decided at, pixels per radian.</summary>
    public float PixelsPerRadian { get; private set; }

    /// <summary>The tree version the layer's bodies were laid out or merged from (a level-of-detail-only job keeps its previous layer's): the app merges again only when the tree's version differs.</summary>
    public int TreeVersion { get; init; }

    public bool Accepted(int id) => Index.TryGetValue(id, out var i) && i < Lod.Accepted.Length && Lod.Accepted[i];

    /// <summary>Whether the world <paramref name="id"/> is a far body of this layer (laid out, not composed, in a group).</summary>
    public bool Member(int id) => Index.TryGetValue(id, out var i) && Group[i] >= 0;

    /// <summary>
    /// Runs one job (see <see cref="FarSkyJob"/>): lays out (or reuses), merges into the visit's layer, groups, shapes, decides
    /// the level of detail and fetches looks. On a worker: reads only the tree (held still) and the job's captured values.
    /// </summary>
    public static FarSkyLayer Build(FarSkyJob job)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var t = job.Tuning;
        var prev = job.Previous;
        var sameVisit = prev != null && prev.Scene.SameBodies(job.Scene);
        IReadOnlyList<UniverseBody> layout = job.ReuseLayout && prev != null ? prev.Bodies
            : job.Layout ?? (job.Tree != null && job.Attention != null ? OverviewAttention.SurfaceLayout(job.Tree, job.Visible, job.Root, job.OnTheWay, job.Attention) : []);
        var budget = job.Attention?.Budget ?? layout.Count;
        var maxBodies = (int)MathF.Ceiling(MathF.Max(budget, 1) * t.MergedBodiesShare);
        IReadOnlyList<int> added = [];
        var deferred = 0;
        IReadOnlyList<UniverseBody> bodies = layout;
        if (sameVisit && !job.ReuseLayout)
        {
            var m = FarSkyContinuity.Merge(prev!.Bodies, layout, t.DeferChordShare, maxBodies);
            (bodies, added, deferred) = (m.Bodies, m.Added, m.Deferred.Count);
        }

        // A new level of detail only (ReuseLayout) merged nothing: it keeps the version its bodies came from, so the app's
        // pump still sees a newer tree and merges what was discovered since (review: stamping the tree's version here hid those
        // listings for the rest of the visit).
        var version = job.ReuseLayout && prev != null ? prev.TreeVersion : job.Tree?.Version ?? 0;
        var layer = new FarSkyLayer(job.Scene, bodies, job.Motion) { TreeVersion = version };
        layer.Added = added;
        layer.Deferred = deferred;
        layer.FullReplace = !sameVisit;
        layer.PixelsPerRadian = job.PixelsPerRadian;
        var n = bodies.Count;
        if (layer.OccupiedIndex < 0)
        {
            layer.Group = Enumerable.Repeat(-1, n).ToArray();
            layer.Elapsed = sw.Elapsed;
            return layer;
        }

        layer.Orbits.Compose(job.FarSeconds, 1, layer.OccupiedIndex, Vector3.Zero, layer.Places);
        var (group, groups) = FarSky.Assign(bodies, job.Scene);
        for (var i = 0; i < n; i++)
        {
            var g = group[i];
            if (g < 0) continue;
            var gr = groups[g];
            if (gr.Kind != FarGroupKind.Own && gr.AnchorIndex < 0)
            {
                group[i] = -1; // its anchor is not laid out: nothing to hang it on
                continue;
            }

            layer.AngularRadius[i] = FarSky.AngularRadius(bodies[i].Radius, layer.Places[i].Length());
            if (gr.Kind == FarGroupKind.Own) continue;
            (layer.Alpha[i], layer.Psi[i]) = FarSky.HaloCoordinates(layer.Places[i], layer.Places[gr.AnchorIndex], bodies[gr.AnchorIndex].OrbitNormal);
        }

        groups = FarSky.Shape(groups, group, layer.Alpha, t);
        if (sameVisit)
        {
            // The halo shapes stay the visit's: a body found later never stretches a halo and moves the others.
            for (var g = 0; g < groups.Length; g++)
            {
                var kept = prev!.Groups.FirstOrDefault(p => p.Kind == groups[g].Kind && p.AnchorId == groups[g].AnchorId);
                if (kept.Members > 0) groups[g] = groups[g] with { AlphaMaxRadians = kept.AlphaMaxRadians, FamilyConeRadians = kept.FamilyConeRadians };
            }
        }

        layer.Group = group;
        layer.Groups = groups;

        // The level of detail, in each group's own frame (the anchor along +Z, its reference along +X).
        var items = new List<FarLodItem>(n);
        for (var i = 0; i < n; i++)
        {
            var g = group[i];
            if (g < 0) continue;
            var gr = groups[g];
            var id = bodies[i].NodeId;
            layer.Keys[i] = job.KeyOf?.Invoke(id) ?? id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Vector3 dir;
            if (gr.Kind == FarGroupKind.Own) dir = Vector3.Normalize(layer.Places[i]);
            else
            {
                var disc = FarSky.AnchorDisc(job.AnchorRadii.GetValueOrDefault(gr.AnchorId), t);
                var a = FarSky.HaloAngle(layer.Alpha[i], gr.AlphaMaxRadians, disc, FarSky.Cone(gr, disc));
                dir = FarSky.HaloDirection(a, layer.Psi[i], Vector3.UnitZ, Vector3.UnitX);
            }

            var pixels = MathF.Min(t.MaxPixels, layer.AngularRadius[i] * job.PixelsPerRadian);
            var top = layer.ParentIndex[i] == gr.AnchorIndex;
            items.Add(new FarLodItem(i, g, dir, pixels, FarSkyLod.Weight(bodies[i].Discovery, top), layer.Keys[i], job.Pinned.Contains(id), prev?.Accepted(id) ?? false, layer.ParentIndex[i]));
        }

        layer.Members = items.Count;
        // The hazes drawn last time keep their places in the cluster budget (review: a merge swapped hazes in and out at the cap).
        HashSet<int>? keptHazes = null;
        if (sameVisit)
        {
            keptHazes = [];
            foreach (var c in prev!.Lod.Clusters)
            {
                if (layer.Index.TryGetValue(prev.Bodies[c.Root].NodeId, out var ci)) keptHazes.Add(ci);
            }
        }

        layer.Lod = FarSkyLod.Decide(items, n, job.PixelsPerRadian, t, firstDecision: !sameVisit, keptHazes);

        // Looks of what is drawn: kept from the visit's layer while the listing state is the same, else fetched.
        var need = new HashSet<int>();
        for (var i = 0; i < n; i++)
        {
            if (layer.Lod.Accepted[i]) need.Add(i);
        }

        foreach (var c in layer.Lod.Clusters) need.Add(c.Root);
        foreach (var i in need)
        {
            var b = bodies[i];
            if (prev != null && prev.Index.TryGetValue(b.NodeId, out var pi) && prev.Looks[pi] is { } kept && prev.Bodies[pi].Discovery == b.Discovery) layer.Looks[i] = kept;
            else layer.Looks[i] = b.Discovery == Discovery.Unknown ? null : job.LookOf?.Invoke(b);
        }

        layer.Elapsed = sw.Elapsed;
        return layer;
    }

    /// <summary>
    /// Writes every body's place from the world you stand on at far time <paramref name="farSeconds"/> into
    /// <paramref name="places"/> (overview metres). Main thread only once handed over (composing writes working arrays).
    /// </summary>
    public void Compose(double farSeconds, Span<Vector3> places)
    {
        if (OccupiedIndex >= 0) Orbits.Compose(farSeconds, 1, OccupiedIndex, Vector3.Zero, places);
    }

    /// <summary>
    /// A member's drawn direction now (unit, the occupied planet's frame) from its place in <paramref name="places"/> (see
    /// <see cref="Compose"/>) and its group's drawn frame <paramref name="frame"/>, and its true angular radius, radians.
    /// </summary>
    public (Vector3 Direction, float AngularRadiusRadians) Drawn(int i, ReadOnlySpan<Vector3> places, in FarGroupFrame frame)
    {
        var gr = Groups[Group[i]];
        var u = places[i];
        var angular = FarSky.AngularRadius(Bodies[i].Radius, u.Length());
        if (gr.Kind == FarGroupKind.Own)
        {
            var d = u.LengthSquared() > 0 ? Vector3.Normalize(u) : Vector3.UnitY;
            return (Vector3.Transform(d, frame.OwnRotation), angular);
        }

        var (alpha, psi) = FarSky.HaloCoordinates(u, places[gr.AnchorIndex], Bodies[gr.AnchorIndex].OrbitNormal);
        var a = FarSky.HaloAngle(alpha, gr.AlphaMaxRadians, frame.DiscRadians, FarSky.Cone(gr, frame.DiscRadians));
        return (FarSky.HaloDirection(a, psi, frame.Anchor, frame.E1), angular);
    }
}

/// <summary>
/// A group's drawn frame this frame (AD-107): the anchor's direction from the camera (unit), the halo's reference direction across
/// it (unit, e1: azimuth 0), the halo's start ρ'_a (radians) and, for the Own group, the rotation from the overview frame to the
/// occupied planet's frame (the occupied world's ring normal onto its belt's normal).
/// </summary>
public readonly record struct FarGroupFrame(Vector3 Anchor, Vector3 E1, float DiscRadians, Quaternion OwnRotation);
