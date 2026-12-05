using System.Globalization;
using FileScape.Core.Model;
using FileScape.Core.Planets;
using Godot;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace FileScape.App.Planets;

/// <summary>
/// Instrument (AD-107 slice N, design 5.2): a stand-in far layer, so the sky's interaction (pick, occlusion, labels, rings,
/// focus, far travel, the double-click) can be built and checked before or without the real far layer (slice U). It is on
/// only with <c>--test-sky-fake-far=N</c> or a probe's [direct] <see cref="UseFakeFarSky"/>; a person's launch never sees it.
/// <para>
/// It hangs up to N real folders of the tree that this sky does not compose (and that the session shows) on a shell
/// <see cref="FakeShellMetres"/> away, spread round the camera's view when it is built (so they are in view at once), as
/// plain spheres of 0.15–1.2° angular radius, and two translucent cluster hazes set apart to the sides; and on
/// purpose one directly behind the world above, one behind a crown world in view, and one below the horizon, so occlusion
/// is exercised. Two folders with the same name go first when the tree has them (path context). It is rebuilt on each new
/// world, round the view at arrival.
/// </para>
/// <para>
/// What a change must preserve: it produces <see cref="SkyCandidate"/>s exactly as the seam promises the real far layer
/// does (one frame, after placement; viewport pixels; occlusion by <see cref="SkyOcclusion"/> against this sky's opaque
/// spheres; fade 1), so what passes against it passes for the same reasons against the real one; it never moves a composed
/// body and is hidden in the overview and while travelling. Main thread only.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>One stand-in far body: the folder, where it hangs (world space on the surface), its world radius, and whether it is a cluster.</summary>
    private readonly record struct FakeFarBody(int Id, Godot.Vector3 At, float Radius, bool Cluster);

    private readonly List<FakeFarBody> _fakeFar = [];
    private Node3D? _fakeFarRoot;
    private int _fakeFarWanted = -1, _fakeFarBuiltFor = -1;
    private bool _fakeFarArgRead;

    /// <summary>The stand-in shell's distance from the planet's centre, metres (the design's far shell, inside the 4 km far plane).</summary>
    private const float FakeShellMetres = 2000f;

    /// <summary>The stand-in bodies spread this far round the view's centre, degrees across and up and down.</summary>
    private const float FakeSpreadAcrossDegrees = 28f, FakeSpreadUpDegrees = 14f;

    /// <summary>The spread's centre is raised this far above the view's centre, degrees (into the open sky, above the ground's clutter).</summary>
    private const float FakeSpreadRaiseDegrees = 10f;

    /// <summary>Their angular radii run from this to <see cref="FakeLargestDegrees"/>, degrees (≈ 2–16 px at 1600×900, 62°).</summary>
    private const float FakeSmallestDegrees = 0.15f, FakeLargestDegrees = 1.2f;

    /// <summary>How many of the stand-in bodies are cluster hazes (set apart left and right of the spread).</summary>
    private const int FakeClusters = 2;

    /// <summary>The cluster hazes hang this far left and right of the spread's centre, degrees (outside the spread, inside the view).</summary>
    private const float FakeClusterAcrossDegrees = 36f;

    /// <summary>A cluster haze's angular radius, degrees (its glow radius: ≈ 20 px).</summary>
    private const float FakeClusterDegrees = 1.5f;

    /// <summary>The stand-in far layer is on (the flag or a probe asked for it).</summary>
    private bool FakeFarOn
    {
        get
        {
            if (!_fakeFarArgRead)
            {
                _fakeFarArgRead = true;
                var arg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--test-sky-fake-far=", StringComparison.Ordinal));
                if (arg != null && int.TryParse(arg["--test-sky-fake-far=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0) _fakeFarWanted = n;
            }

            return _fakeFarWanted > 0;
        }
    }

    /// <summary>[direct] Probes: turns the stand-in far layer on with up to <paramref name="count"/> bodies (0 turns it off), built round the view now.</summary>
    public void UseFakeFarSky(int count)
    {
        _fakeFarArgRead = true;
        _fakeFarWanted = count;
        _fakeFarBuiltFor = -1;
        _farCandidatesFrame = ulong.MaxValue;
        if (count <= 0) ClearFakeFar();
    }

    /// <summary>The stand-in far bodies' folder ids and whether each is a cluster (probes).</summary>
    public IReadOnlyList<(int Id, bool Cluster)> FakeFarBodies => _fakeFar.Select(b => (b.Id, b.Cluster)).ToList();

    /// <summary>The stand-in bodies placed on purpose behind the world above, behind a crown world and below the horizon (−1 where none could be).</summary>
    public (int BehindAbove, int BehindCrown, int BelowHorizon) FakeFarHidden { get; private set; } = (-1, -1, -1);

    private void ClearFakeFar()
    {
        _fakeFar.Clear();
        if (_fakeFarRoot != null) foreach (var c in _fakeFarRoot.GetChildren()) c.QueueFree();
        FakeFarHidden = (-1, -1, -1);
    }

    /// <summary>This frame's stand-in candidates as seen from <paramref name="camera"/> (built round the view on a new world first).</summary>
    private IReadOnlyList<SkyCandidate> FakeFarCandidates(Camera3D camera)
    {
        if (_current == null || _s.Tree is not { } tree) return [];
        if (_fakeFarBuiltFor != _current.FolderId) BuildFakeFar(tree);
        if (_fakeFarRoot != null) _fakeFarRoot.Visible = true;
        var list = new List<SkyCandidate>(_fakeFar.Count);
        var spheres = SkyOccluders();
        var eye = Nv(camera.GlobalPosition);
        var view = GetViewport().GetVisibleRect().Grow(64);
        foreach (var b in _fakeFar)
        {
            if (camera.IsPositionBehind(b.At)) continue;
            var s = camera.UnprojectPosition(b.At);
            if (!view.HasPoint(s)) continue;
            var hidden = SkyOcclusion.Hidden(eye, Nv(b.At), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(spheres), b.Id);
            list.Add(new SkyCandidate(b.Id, b.Cluster ? SkyCandidateKind.Cluster : SkyCandidateKind.Far, new NVector2(s.X, s.Y), DrawnPixelsOf(b.At, b.Radius), camera.GlobalPosition.DistanceTo(b.At), hidden, 1f));
        }

        return list;
    }

    /// <summary>Where the stand-in body for <paramref name="id"/> hangs, or null.</summary>
    private Godot.Vector3? FakeFarCentre(int id)
    {
        foreach (var b in _fakeFar)
        {
            if (b.Id == id) return b.At;
        }

        return null;
    }

    /// <summary>Hides the stand-in bodies while nothing may show them (the overview, travel); called from the sky's frame.</summary>
    private void HideFakeFarWhenIdle()
    {
        if (_fakeFarRoot != null && (_universe != null || _phase != Phase.Walking || !FakeFarOn)) _fakeFarRoot.Visible = false;
    }

    private void BuildFakeFar(FsTree tree)
    {
        ClearFakeFar();
        _fakeFarBuiltFor = _current!.FolderId;
        _fakeFarRoot ??= new Node3D { Name = "FakeFarSky" };
        if (_fakeFarRoot.GetParent() == null) AddChild(_fakeFarRoot);
        var ids = FakeFarFolders(tree, _fakeFarWanted);
        if (ids.Count == 0) return;
        var eye = _camera.GlobalPosition;
        var fwd = -_camera.GlobalBasis.Z;
        var right = _camera.GlobalBasis.X;
        var up = _camera.GlobalBasis.Y;
        var next = 0;
        var hidden = (-1, -1, -1);
        Godot.Vector3 Along(Godot.Vector3 dir) => eye + dir.Normalized() * FakeShellMetres;

        // On purpose, hidden: behind the world above, behind a crown world in view, below the horizon.
        if (_parent != null && next < ids.Count)
        {
            hidden.Item1 = ids[next];
            AddFake(ids[next++], Along(_parent.Node.GlobalPosition - eye), 0.4f, false);
        }

        var crown = _children.Values.Where(b => !_camera.IsPositionBehind(b.Node.GlobalPosition)).OrderBy(b => fwd.AngleTo(b.Node.GlobalPosition - eye)).FirstOrDefault();
        if (crown != null && next < ids.Count)
        {
            hidden.Item2 = ids[next];
            AddFake(ids[next++], Along(crown.Node.GlobalPosition - eye), 0.3f, false);
        }

        // Below the horizon: along the ray through the lowest point near the bottom middle of the view that meets the ground
        // (on a small world the horizon dips far below the view's centre, so a fixed angle could still be open sky).
        var view = GetViewport().GetVisibleRect().Size;
        for (var y = 0.95f; y >= 0.6f && next < ids.Count && hidden.Item3 < 0; y -= 0.05f)
        {
            var at = new Vector2(view.X * 0.5f, view.Y * y);
            var dir = _camera.ProjectRayNormal(at);
            if (RayPlanet(_camera.ProjectRayOrigin(at), dir, _current.Comp.Shape.Radius) == null) continue;
            hidden.Item3 = ids[next];
            AddFake(ids[next++], Along(dir), 0.6f, false);
        }

        FakeFarHidden = hidden;
        // The rest spread round the view's centre on a golden-angle spiral (no two alike, none on top of another); the last
        // two are cluster hazes set apart to the left and right, so no body lies inside their glow (a body there would win the
        // pick, as it should, and the haze could not be checked on its own).
        var clusters = Math.Min(FakeClusters, Math.Max(0, ids.Count - next - 3));
        var rest = ids.Count - next - clusters;
        Godot.Vector3 Spread(float acrossRadians, float upRadians)
        {
            var centre = fwd * MathF.Cos(Mathf.DegToRad(FakeSpreadRaiseDegrees)) + up * MathF.Sin(Mathf.DegToRad(FakeSpreadRaiseDegrees));
            return (centre + right * MathF.Tan(acrossRadians) + up * MathF.Tan(upRadians)).Normalized();
        }

        for (var k = 0; k < rest; k++)
        {
            var t = (k + 0.5f) / rest;
            var angle = k * 2.39996f; // the golden angle, radians
            var across = Mathf.DegToRad(FakeSpreadAcrossDegrees) * MathF.Sqrt(t) * MathF.Cos(angle);
            var upward = Mathf.DegToRad(FakeSpreadUpDegrees) * MathF.Sqrt(t) * MathF.Sin(angle);
            var id = ids[next + k];
            AddFake(id, Along(Spread(across, upward)), FakeSmallestDegrees + (FakeLargestDegrees - FakeSmallestDegrees) * Hash01(id) * Hash01(id * 7 + 3), false);
        }

        for (var k = 0; k < clusters; k++)
        {
            var side = k % 2 == 0 ? -1f : 1f;
            AddFake(ids[next + rest + k], Along(Spread(side * Mathf.DegToRad(FakeClusterAcrossDegrees), 0f)), FakeClusterDegrees, true);
        }

        void AddFake(int id, Godot.Vector3 at, float degrees, bool cluster)
        {
            var radius = eye.DistanceTo(at) * MathF.Tan(Mathf.DegToRad(degrees));
            _fakeFar.Add(new FakeFarBody(id, at, radius, cluster));
            var colour = PlanetArt.Palette(PlanetComposer.ThemeOf(tree, id)).Accent;
            var mesh = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = cluster ? colour with { A = 0.3f } : colour.Lightened(0.15f),
                    Transparency = cluster ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
                },
                Position = at,
                Scale = new Godot.Vector3(radius, radius, radius),
            };
            _fakeFarRoot!.AddChild(mesh);
        }
    }

    /// <summary>A stable 0…1 value from a folder id (sizes that do not change between runs).</summary>
    private static float Hash01(int id) => (uint)(id * 2654435761u) / (float)uint.MaxValue;

    /// <summary>
    /// Up to <paramref name="count"/> folders the session shows that this sky does not compose, breadth first from the world
    /// above; a pair with the same name first when there is one (path context).
    /// </summary>
    private List<int> FakeFarFolders(FsTree tree, int count)
    {
        var composed = new HashSet<int>(_children.Keys) { _current!.FolderId };
        if (_parent != null) composed.Add(_parent.FolderId);
        foreach (var k in _current.Comp.SkyBodies) composed.Add(k.TargetId);
        var found = new List<int>();
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        (int, int)? pair = null;
        // From the world above (its other children are this world's siblings), or from here at the top: the tree's own top
        // may be a chain of ancestors the session hides (AppData), which a walk from there could not pass.
        var queue = new Queue<int>();
        queue.Enqueue(_parent?.FolderId ?? _current.FolderId);
        while (queue.Count > 0 && found.Count < count * 4)
        {
            var id = queue.Dequeue();
            foreach (var c in tree[id].Children)
            {
                var n = tree[c];
                if (!n.IsDirectory || !_s.IsVisible(n)) continue;
                queue.Enqueue(c);
                if (composed.Contains(c)) continue;
                found.Add(c);
                var name = tree.DisplayName(c);
                if (pair == null && byName.TryGetValue(name, out var other)) pair = (other, c);
                else byName.TryAdd(name, c);
            }
        }

        var ids = new List<int>();
        // The hidden three come first (BuildFakeFar), then the namesakes, so both of a pair are drawn in view.
        var hiddenCount = Math.Min(3, found.Count);
        var plain = found.Where(i => pair == null || (i != pair.Value.Item1 && i != pair.Value.Item2)).ToList();
        ids.AddRange(plain.Take(hiddenCount));
        if (pair is { } p) ids.AddRange([p.Item1, p.Item2]);
        ids.AddRange(plain.Skip(hiddenCount));
        return ids.Take(count).ToList();
    }
}
