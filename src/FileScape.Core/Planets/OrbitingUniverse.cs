using System.Numerics;

namespace FileScape.Core.Planets;

/// <summary>
/// Where the overview's worlds are at a moment (CMOT-1..3, CMOT-8, CMOT-13; AD-106): the layout's rest arrangement
/// (<see cref="UniverseLayout"/>) with every ring turned by <see cref="CelestialMotion.OrbitRadians"/>. One instance
/// belongs to one layout; a relayout makes the next one from it, so the glide to the new layout starts where the worlds
/// are drawn. It exists apart from the app's drawing so the composition can be tested without an engine.
/// <para>
/// Places are composed outward from the root (a world = its parent + its offset turned by its parent's ring) in double
/// precision, then given relative to one world, the <b>anchor</b>, which the caller says where to put. The anchor
/// stands exactly still and the rest of the universe moves round it, so a camera looking at it needs no carrying, and
/// what is near it keeps millimetre steps in a universe thousands of kilometres across.
/// </para>
/// <para>
/// What a change must preserve:
/// <list type="bullet">
/// <item>a system is carried by its parent's turn, never turned by it: each offset is turned by its own ring's angle
/// only. That keeps distances between siblings, and between a world and its parent, the layout's at every moment, so the
/// layout's room between systems and the level of detail's spacing (<see cref="OverviewDetail.Prepare"/>) stay true;</item>
/// <item>time zero is the layout;</item>
/// <item>the glide runs in the rest arrangement and is turned afterwards, so a relayout is continuous at any time, also
/// in the middle of another glide;</item>
/// <item>bodies come parents first, as <see cref="UniverseLayout.Compute"/> returns them;</item>
/// <item><see cref="Compose"/> is linear in the bodies and allocates nothing (it runs every frame).</item>
/// </list>
/// Metres in the overview's frame; seconds of celestial time. Not thread-safe: composing writes the working arrays.
/// </para>
/// </summary>
public sealed class OrbitingUniverse
{
    private readonly CelestialMotion _motion;
    private readonly int[] _ids, _parent;
    private readonly bool[] _turns;              // has child worlds: its ring needs an angle
    private readonly Vector3[] _normals;
    private readonly Vector3[] _from, _to;       // rest offsets from the parent: where the glide starts and ends
    private readonly float[] _reach;
    private readonly double[] _angle, _sin, _cos, _x, _y, _z; // as last composed

    private OrbitingUniverse(IReadOnlyList<UniverseBody> bodies, CelestialMotion motion, OrbitingUniverse? from, double progress)
    {
        _motion = motion;
        var n = bodies.Count;
        _ids = new int[n];
        _parent = new int[n];
        _turns = new bool[n];
        _normals = new Vector3[n];
        _from = new Vector3[n];
        _to = new Vector3[n];
        _reach = new float[n];
        _angle = new double[n];
        _sin = new double[n];
        _cos = new double[n];
        _x = new double[n];
        _y = new double[n];
        _z = new double[n];
        var index = new Dictionary<int, int>(n);
        var u = Math.Clamp(progress, 0, 1);
        for (var i = 0; i < n; i++)
        {
            var b = bodies[i];
            index[b.NodeId] = i;
            var p = b.ParentId >= 0 && index.TryGetValue(b.ParentId, out var pi) ? pi : -1;
            _ids[i] = b.NodeId;
            _parent[i] = p;
            _normals[i] = b.OrbitNormal;
            if (p < 0)
            {
                ReachMetres = MathF.Max(ReachMetres, b.Radius); // the root: no offset, wherever the layout put it
                continue;
            }

            _turns[p] = true;
            _to[i] = b.Offset;
            _from[i] = from == null ? b.Offset
                : from.Index.TryGetValue(b.NodeId, out var was) ? Vector3.Lerp(from._from[was], from._to[was], (float)u)
                : Vector3.Zero; // new: out of its parent, wherever that is
            _reach[i] = _reach[p] + MathF.Max(_from[i].Length(), _to[i].Length()); // the longer end of the glide: true during it too
            ReachMetres = MathF.Max(ReachMetres, _reach[i] + b.Radius);
        }

        Index = index;
    }

    /// <summary>
    /// The universe of a layout. <paramref name="from"/> and <paramref name="progress"/>: the layout it replaces and how far
    /// that one's glide had got (0 to 1). Worlds in both start from their offset of that moment, new ones from their
    /// parent's centre; without <paramref name="from"/> every world is in place and there is nothing to glide.
    /// </summary>
    public static OrbitingUniverse Of(IReadOnlyList<UniverseBody> bodies, CelestialMotion motion, OrbitingUniverse? from = null, double progress = 1) => new(bodies, motion, from, progress);

    /// <summary>Each folder's index in the layout's order (the order of every index here).</summary>
    public IReadOnlyDictionary<int, int> Index { get; }

    /// <summary>Each world's parent's index, −1 for the root; a parent always comes before its children.</summary>
    public IReadOnlyList<int> Parent => _parent;

    /// <summary>
    /// A sphere of this radius round the root holds every world at every moment, metres: the ring radii on the way down to
    /// a world, added up, plus its own radius. The layout's positions alone are no bound: rings that lean inwards at rest
    /// stretch out as they turn.
    /// </summary>
    public float ReachMetres { get; }

    /// <summary>The farthest a world ever is from the root, metres (its centre; see <see cref="ReachMetres"/>).</summary>
    public float ReachOf(int i) => _reach[i];

    /// <summary>How far world <paramref name="i"/>'s ring had turned when last composed, radians [0, 2π); 0 for a world without child worlds. The drawn ring turns by it with its worlds.</summary>
    public double TurnRadians(int i) => _angle[i];

    /// <summary>
    /// Writes every world's place at a celestial time into <paramref name="places"/>: <paramref name="progress"/> 0 to 1
    /// is how far the glide has got (1: settled). World <paramref name="anchor"/> is put at exactly
    /// <paramref name="anchorPlace"/> and the others round it.
    /// </summary>
    public void Compose(double tSeconds, double progress, int anchor, Vector3 anchorPlace, Span<Vector3> places)
    {
        var n = _parent.Length;
        if (n == 0) return;
        var u = Math.Clamp(progress, 0, 1);
        for (var i = 0; i < n; i++)
        {
            if (_turns[i])
            {
                _angle[i] = _motion.OrbitRadians(_ids[i], tSeconds);
                (_sin[i], _cos[i]) = Math.SinCos(_angle[i]);
            }

            var p = _parent[i];
            if (p < 0)
            {
                _x[i] = _y[i] = _z[i] = 0;
                continue;
            }

            // CelestialMotion.Turn's formula kept in double: two small neighbours on a ring of thousands of kilometres would
            // otherwise jitter by the ring's float step (0.25 m at 3,000 km) instead of keeping their distance.
            var (f, t, k) = (_from[i], _to[i], _normals[p]);
            double x = f.X + (t.X - (double)f.X) * u, y = f.Y + (t.Y - (double)f.Y) * u, z = f.Z + (t.Z - (double)f.Z) * u;
            double kx = k.X, ky = k.Y, kz = k.Z, sin = _sin[p], cos = _cos[p];
            var along = (kx * x + ky * y + kz * z) * (1 - cos);
            _x[i] = _x[p] + x * cos + (ky * z - kz * y) * sin + kx * along;
            _y[i] = _y[p] + y * cos + (kz * x - kx * z) * sin + ky * along;
            _z[i] = _z[p] + z * cos + (kx * y - ky * x) * sin + kz * along;
        }

        double ax = _x[anchor], ay = _y[anchor], az = _z[anchor];
        for (var i = 0; i < n; i++) places[i] = anchorPlace + new Vector3((float)(_x[i] - ax), (float)(_y[i] - ay), (float)(_z[i] - az));
        places[anchor] = anchorPlace;
    }

    /// <summary>
    /// The world nearest to a point (an index, −1 without worlds), kept to <paramref name="current"/> unless another is
    /// clearly nearer: <paramref name="current"/> may be up to <paramref name="hysteresis"/> times as far as the nearest.
    /// </summary>
    public static int Nearest(ReadOnlySpan<Vector3> places, Vector3 to, int current, float hysteresis = 1.25f)
    {
        var best = -1;
        var bestSquared = float.PositiveInfinity;
        for (var i = 0; i < places.Length; i++)
        {
            var d = Vector3.DistanceSquared(places[i], to);
            if (d >= bestSquared) continue;
            bestSquared = d;
            best = i;
        }

        return current >= 0 && current < places.Length && Vector3.DistanceSquared(places[current], to) <= bestSquared * hysteresis * hysteresis ? current : best;
    }
}
