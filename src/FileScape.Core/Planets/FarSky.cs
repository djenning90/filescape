using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>Which part of the surface sky a far body hangs in (AD-107, design 2.6.2), and so what it is anchored on.</summary>
public enum FarGroupKind
{
    /// <summary>A descendant of a crown world: a halo round that crown world, which leads there (the Toward pad).</summary>
    Family,

    /// <summary>Everything not below the world you stand on (siblings, ancestors, cousins): a halo round the world above, wheeling with the sky.</summary>
    Beyond,

    /// <summary>Children of the world you stand on that the composer did not hang or put in the belt, and descendants of belt moons: the overview's directions, the ring turned onto the belt.</summary>
    Own,
}

/// <summary>
/// What the composed sky shows, which the far layer leaves out and anchors its halos on (AD-107): the world you stand on, the
/// world above (−1 at the tree's root), the crown worlds hung over pads and the belt moons. Captured on the main thread from the
/// composition; the far layer never draws one of these ids.
/// </summary>
public sealed record FarSkyScene
{
    public FarSkyScene(int occupied, int parent, IEnumerable<int> crown, IEnumerable<int> belt)
    {
        Occupied = occupied;
        Parent = parent;
        Crown = crown.ToHashSet();
        Belt = belt.ToHashSet();
    }

    public int Occupied { get; }

    public int Parent { get; }

    public IReadOnlySet<int> Crown { get; }

    public IReadOnlySet<int> Belt { get; }

    /// <summary>Drawn by the composed sky (or the ground itself): never a far body.</summary>
    public bool Composed(int id) => id == Occupied || id == Parent || Crown.Contains(id) || Belt.Contains(id);

    /// <summary>The same composed bodies (a recompose that kept them needs no re-place).</summary>
    public bool SameBodies(FarSkyScene other) => Occupied == other.Occupied && Parent == other.Parent && Crown.SetEquals(other.Crown) && Belt.SetEquals(other.Belt);
}

/// <summary>
/// One group of far bodies (design 2.6.2) and its halo's fixed shape: the anchor body, how many members, and, set at a full
/// re-place and kept for the visit (so a body discovered later never stretches the halo and moves the others), the largest
/// offset angle in the overview (α_max) and, for a family, its cone Φ.
/// </summary>
/// <param name="AnchorId">The crown world (Family), the world above (Beyond) or the world you stand on (Own).</param>
/// <param name="AnchorIndex">The anchor's index in the layer's bodies, −1 when it is not laid out.</param>
/// <param name="AlphaMaxRadians">The largest angle between a member and the anchor seen from where you stand in the overview (π for Beyond; unused for Own).</param>
/// <param name="FamilyConeRadians">The family halo's width beyond the anchor's disc (Φ; Family only).</param>
public readonly record struct FarGroup(FarGroupKind Kind, int AnchorId, int AnchorIndex, int Members, float AlphaMaxRadians, float FamilyConeRadians);

/// <summary>
/// The geometry of the discovered universe in the surface's sky (AD-107, LSKY-11; design 2.6.2): which group each laid-out body
/// belongs to, the halo mapping that puts a group round the body that leads to it, true angular size, and the far globes'
/// decorative spin. Engine-free and pure, so the mapping is tested without the app; <c>PlanetWorld.FarSky</c> applies it.
/// <para>
/// Why halos: the overview's directions seen from a deep world put 90 % of the universe within 23° of the world above, behind
/// its disc, and a crown world's descendants anywhere in the sky; a halo makes each visible body carry the part of the tree it
/// leads to (which is also the route there). The halo keeps the overview's arrangement recognisable: a member's angle from the
/// anchor is stretched monotonically to start outside the anchor's drawn disc, and its azimuth round the anchor is kept,
/// measured from the anchor's own ring normal (so name order round a ring stays name order round the halo).
/// </para>
/// <para>
/// Conventions: angles in radians at this level (float, suffix <c>Radians</c>); directions are unit vectors; "overview frame"
/// is the overview's metres with the world you stand on at the origin (<see cref="OrbitingUniverse.Compose"/> anchored there),
/// "drawn" is the occupied planet's frame. Both frames are right-handed and a halo maps (u_a, e1, e2) onto (d_a, e1', e2') with
/// the same handedness, so the arrangement is not mirrored: in both the observer looks out towards the anchor.
/// </para>
/// <para>
/// What a change must preserve: the halo angle α' is monotone in α and starts at the anchor disc (ρ'_a) or beyond, so no member
/// is drawn inside its anchor's disc; azimuth is unchanged; angular size is atan(r/d) (scale-free, so a 2 km shell shows the
/// overview's universe at true apparent size); groups follow the tree only (never discovery order).
/// </para>
/// </summary>
public static class FarSky
{
    /// <summary>Below this length a vector is too short to give a direction (metres or a unit vector's remainder).</summary>
    private const float DegenerateLength = 1e-6f;

    /// <summary>
    /// The group of each body in <paramref name="bodies"/> (parents first, as <see cref="UniverseLayout.Compute"/> returns them):
    /// an index into the returned groups, or −1 for a body the composed sky draws (or one that belongs nowhere: a "beyond"
    /// body at the tree's root, where there is no world above to anchor it). The groups' α_max and cone are left 0: see
    /// <see cref="Shape"/>.
    /// </summary>
    public static (int[] Group, FarGroup[] Groups) Assign(IReadOnlyList<UniverseBody> bodies, FarSkyScene scene)
    {
        var n = bodies.Count;
        var index = new Dictionary<int, int>(n);
        for (var i = 0; i < n; i++) index[bodies[i].NodeId] = i;

        // tag[i]: what body i's descendants belong to: a crown id (Family), Own (−2) or Beyond (−3).
        const int OwnTag = -2, BeyondTag = -3;
        var tag = new int[n];
        var group = new int[n];
        var groups = new List<FarGroup>();
        var byTag = new Dictionary<int, int>();
        for (var i = 0; i < n; i++)
        {
            var b = bodies[i];
            var parentTag = index.TryGetValue(b.ParentId, out var pi) && pi < i ? tag[pi] : BeyondTag;
            tag[i] = scene.Crown.Contains(b.NodeId) ? b.NodeId
                : b.NodeId == scene.Occupied || scene.Belt.Contains(b.NodeId) ? OwnTag
                : parentTag;
            group[i] = -1;
            if (scene.Composed(b.NodeId)) continue;
            if (parentTag == BeyondTag && scene.Parent < 0) continue; // nothing above to hang it on
            if (!byTag.TryGetValue(parentTag, out var g))
            {
                var (kind, anchor) = parentTag switch
                {
                    OwnTag => (FarGroupKind.Own, scene.Occupied),
                    BeyondTag => (FarGroupKind.Beyond, scene.Parent),
                    _ => (FarGroupKind.Family, parentTag),
                };
                g = groups.Count;
                byTag[parentTag] = g;
                groups.Add(new FarGroup(kind, anchor, index.GetValueOrDefault(anchor, -1), 0, 0, 0));
            }

            group[i] = g;
            groups[g] = groups[g] with { Members = groups[g].Members + 1 };
        }

        return (group, groups.ToArray());
    }

    /// <summary>
    /// The halo coordinates of a body seen from where you stand in the overview: its angle α from the anchor's direction and its
    /// azimuth ψ round it, measured from <paramref name="reference"/> (the anchor's ring normal) projected across the anchor's
    /// direction. <paramref name="u"/> and <paramref name="anchor"/> need not be unit vectors.
    /// </summary>
    public static (float AlphaRadians, float PsiRadians) HaloCoordinates(Vector3 u, Vector3 anchor, Vector3 reference)
    {
        var ua = Unit(anchor, Vector3.UnitZ);
        var d = Unit(u, ua);
        var e1 = Across(ua, reference);
        var e2 = Vector3.Cross(ua, e1);
        var cos = Math.Clamp(Vector3.Dot(d, ua), -1f, 1f);
        var across = d - ua * cos;
        var alpha = MathF.Atan2(across.Length(), cos);
        var psi = across.LengthSquared() < DegenerateLength * DegenerateLength ? 0f : MathF.Atan2(Vector3.Dot(across, e2), Vector3.Dot(across, e1));
        return (alpha, psi);
    }

    /// <summary>
    /// The drawn direction of a halo member: <paramref name="alphaPrimeRadians"/> from the anchor's drawn direction
    /// <paramref name="anchor"/>, at azimuth <paramref name="psiRadians"/> from <paramref name="e1"/> (perpendicular to it, unit),
    /// turning towards anchor × e1.
    /// </summary>
    public static Vector3 HaloDirection(float alphaPrimeRadians, float psiRadians, Vector3 anchor, Vector3 e1)
    {
        var e2 = Vector3.Cross(anchor, e1);
        var (sa, ca) = MathF.SinCos(alphaPrimeRadians);
        var (sp, cp) = MathF.SinCos(psiRadians);
        return Vector3.Normalize(anchor * ca + (e1 * cp + e2 * sp) * sa);
    }

    /// <summary>
    /// The halo angle (design 2.6.2): α' = ρ'_a + share × Φ, with share = α / α_max clamped to [0, 1] (a body found after the
    /// re-place beyond α_max stays at the halo's rim rather than stretching it).
    /// </summary>
    public static float HaloAngle(float alphaRadians, float alphaMaxRadians, float anchorDiscRadians, float coneRadians)
    {
        var share = alphaMaxRadians > 0 ? Math.Clamp(alphaRadians / alphaMaxRadians, 0f, 1f) : 0f;
        return anchorDiscRadians + share * coneRadians;
    }

    /// <summary>The halo's start: the anchor's drawn angular radius times <see cref="FarSkyTuning.AnchorDiscShare"/>, capped short of the antipode.</summary>
    public static float AnchorDisc(float anchorAngularRadiusRadians, FarSkyTuning tuning) =>
        MathF.Min(MathF.PI * 0.9f, MathF.Max(0f, anchorAngularRadiusRadians) * tuning.AnchorDiscShare);

    /// <summary>A family's cone Φ = clamp(min + per-decade × log10(1 + members), min, max) (design 2.6.2).</summary>
    public static float FamilyCone(int members, FarSkyTuning tuning)
    {
        var degrees = tuning.FamilyConeMin.Value + tuning.FamilyConePerDecade.Value * MathF.Log10(1 + Math.Max(0, members));
        return Math.Clamp(degrees, tuning.FamilyConeMin.Value, tuning.FamilyConeMax.Value) * MathF.PI / 180f;
    }

    /// <summary>The beyond halo's cone: the whole sphere outside the world above's disc (Φ = π − ρ'_a, α_max = π).</summary>
    public static float BeyondCone(float anchorDiscRadians) => MathF.Max(0f, MathF.PI - anchorDiscRadians);

    /// <summary>A group's cone now, for an anchor disc of <paramref name="anchorDiscRadians"/> (Own has none: 0).</summary>
    public static float Cone(FarGroup g, float anchorDiscRadians) => g.Kind switch
    {
        FarGroupKind.Family => g.FamilyConeRadians,
        FarGroupKind.Beyond => BeyondCone(anchorDiscRadians),
        _ => 0f,
    };

    /// <summary>
    /// Fixes each group's halo shape at a full re-place: α_max from the members' angles (π for Beyond) and a family's cone from
    /// its size. <paramref name="alpha"/> holds each body's angle from its group's anchor (see <see cref="HaloCoordinates"/>).
    /// </summary>
    public static FarGroup[] Shape(FarGroup[] groups, int[] group, ReadOnlySpan<float> alpha, FarSkyTuning tuning)
    {
        var max = new float[groups.Length];
        for (var i = 0; i < group.Length; i++)
        {
            if (group[i] >= 0) max[group[i]] = MathF.Max(max[group[i]], alpha[i]);
        }

        var shaped = new FarGroup[groups.Length];
        for (var g = 0; g < groups.Length; g++)
        {
            shaped[g] = groups[g].Kind switch
            {
                FarGroupKind.Family => groups[g] with { AlphaMaxRadians = MathF.Max(max[g], DegenerateLength), FamilyConeRadians = FamilyCone(groups[g].Members, tuning) },
                FarGroupKind.Beyond => groups[g] with { AlphaMaxRadians = MathF.PI },
                _ => groups[g],
            };
        }

        return shaped;
    }

    /// <summary>A body's true angular radius seen from where you stand in the overview: atan(r / d), radians (scale-free).</summary>
    public static float AngularRadius(float radiusMetres, float distanceMetres) =>
        distanceMetres > DegenerateLength ? MathF.Atan2(MathF.Max(0f, radiusMetres), distanceMetres) : MathF.PI / 2;

    /// <summary>
    /// A unit vector across <paramref name="axis"/> (unit): <paramref name="hint"/> with its component along the axis removed,
    /// or, when the hint is (nearly) along the axis, the axis crossed with whichever of X or Z is less parallel to it.
    /// </summary>
    public static Vector3 Across(Vector3 axis, Vector3 hint)
    {
        var p = hint - axis * Vector3.Dot(hint, axis);
        if (p.Length() > 1e-3f) return Vector3.Normalize(p);
        var other = MathF.Abs(axis.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ;
        return Vector3.Normalize(Vector3.Cross(axis, other));
    }

    /// <summary>The shortest rotation taking unit <paramref name="from"/> onto unit <paramref name="to"/> (the Own group: the occupied world's overview ring normal onto its belt's normal).</summary>
    public static Quaternion ShortestRotation(Vector3 from, Vector3 to)
    {
        var f = Unit(from, Vector3.UnitY);
        var t = Unit(to, Vector3.UnitY);
        var dot = Math.Clamp(Vector3.Dot(f, t), -1f, 1f);
        if (dot > 1 - 1e-6f) return Quaternion.Identity;
        if (dot < -1 + 1e-6f) return Quaternion.CreateFromAxisAngle(Across(f, Vector3.UnitX), MathF.PI);
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(f, t)), MathF.Acos(dot));
    }

    /// <summary>
    /// A far globe's decorative spin about its own vertical at surface time <paramref name="surfaceSeconds"/> (radians, [0, 2π)):
    /// a period hashed per folder between <paramref name="fastest"/> and <paramref name="slowest"/>, and a hashed phase, so no two
    /// neighbours turn in step. Decoration only: never a landing frame, never read by picking (which uses the centre).
    /// </summary>
    public static double SpinRadians(int id, double surfaceSeconds, TimeSpan fastest, TimeSpan slowest)
    {
        var h = Hash(id);
        var share = (h & 0xFFFF) / 65535.0;
        var phase = (h >> 16) / 65535.0 * 2 * Math.PI;
        var period = fastest.TotalSeconds + (slowest.TotalSeconds - fastest.TotalSeconds) * share;
        if (!(period > 0)) return phase;
        return Math.IEEERemainder(phase + 2 * Math.PI * surfaceSeconds / period, 2 * Math.PI) is var a && a < 0 ? a + 2 * Math.PI : a;
    }

    /// <summary>The folder hash shared with the layout's look (Knuth's multiplicative constant; see UniverseLayout).</summary>
    private static uint Hash(int id) => (uint)(id * 2654435761u);

    private static Vector3 Unit(Vector3 v, Vector3 fallback)
    {
        var l = v.Length();
        return l > DegenerateLength && float.IsFinite(l) ? v / l : fallback;
    }
}
