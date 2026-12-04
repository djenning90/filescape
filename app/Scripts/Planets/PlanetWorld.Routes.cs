using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Remembered routes (research E3: the route is revealed by flying it, then remembered): once you have flown between two
/// worlds, the launcher's arc to that world is marked by a faint trail of glowing beads, in both directions, for the rest
/// of the session. New worlds have none, so where you have been and where you have not reads at a glance.
/// <para>
/// The beads trace the arc a flight takes (Core's <see cref="FlightArc"/>, which <see cref="AimFlight"/> flies too; a flight
/// starts from your feet, the beads 0.6 m above the pad), from the pad to the target's arrival point (or, for the way back,
/// to where you arrive beside this world's launcher on the parent). They are rebuilt whenever the current planet is
/// (<see cref="BuildCurrent"/>), since they live in its frame, and in between they follow the worlds as they move
/// (<see cref="RefreshRouteBeads"/>). Keep the number of beads of a route as built: moving it only rewrites them.
/// </para>
/// </summary>
public partial class PlanetWorld
{
    /// <summary>Folder pairs flown between this session, unordered (smaller id first), so a route counts both ways.</summary>
    private readonly HashSet<(int, int)> _flownRoutes = [];
    private MultiMeshInstance3D? _routeBeads;

    // The beads (by eye; rationale not recorded): about one per 1.6 m of straight-line distance, 8–60 per route, shrinking
    // from 0.16 m to 0.07 m in radius towards the destination, starting 0.6 m above the pad.
    private const float BeadSpacingMetres = 1.6f;
    private const int MinBeadsPerRoute = 8, MaxBeadsPerRoute = 60;
    private const float BeadStartRadiusMetres = 0.16f, BeadEndRadiusMetres = 0.07f, BeadPadHeightMetres = 0.6f;

    public int RememberedRouteCount => _flownRoutes.Count;
    public int RouteBeadCount => _routeBeads?.Multimesh?.InstanceCount ?? 0;

    /// <summary>Remembers that you have flown between two folders (ignored for an unknown folder, −1, or a self-loop).</summary>
    private void RememberRoute(int from, int to)
    {
        if (from < 0 || to < 0 || from == to) return;
        _flownRoutes.Add((Math.Min(from, to), Math.Max(from, to)));
    }

    private bool Flown(int a, int b) => _flownRoutes.Contains((Math.Min(a, b), Math.Max(a, b)));

    /// <summary>A remembered route as drawn: which beads are its own and where its trail ended when they were last written.</summary>
    private sealed class RouteTrail
    {
        public required PlanetLauncher Pad;
        public required Body Target;
        public required int FirstBead, Beads;
        public required Color Colour;
        public Godot.Vector3 End;
    }

    private readonly List<RouteTrail> _routeTrails = [];

    /// <summary>A trail is drawn again once its end has moved this far, metres: a third of its last bead's width, about once a second at the worlds' pace.</summary>
    private const float RouteRefreshMetres = 0.02f;

    /// <summary>Where you touch down on a neighbour coming from the current world, as it is drawn now, and up there: the end of the flight and of its trail.</summary>
    private (Godot.Vector3 At, Godot.Vector3 Up) TouchdownOn(Body body)
    {
        var pose = body == _parent ? body.Comp.ArrivalFor(_current!.FolderId) : body.Comp.Arrival;
        var place = body.Node.Transform;
        return (place * Gd(body.Comp.Surface.PointAt(pose.Up)), (place.Basis * Gd(pose.Up)).Normalized());
    }

    /// <summary>Redraws the beads for the current planet's launchers whose worlds you have flown to (or from).</summary>
    private void UpdateRouteBeads()
    {
        _routeBeads?.QueueFree();
        _routeBeads = null;
        _routeTrails.Clear();
        if (_current == null) return;
        var beads = 0;
        foreach (var l in _current.Comp.Launchers)
        {
            if (!Flown(_current.FolderId, l.TargetId)) continue;
            Body? body = l.IsParent ? _parent : _children.GetValueOrDefault(l.TargetId);
            if (body == null) continue;
            var (to, _) = TouchdownOn(body);
            var dist = Gd(_current.Comp.Surface.PointAt(l.Direction, BeadPadHeightMetres)).DistanceTo(to);
            var n = Math.Clamp((int)(dist / BeadSpacingMetres), MinBeadsPerRoute, MaxBeadsPerRoute) - 1;
            _routeTrails.Add(new RouteTrail { Pad = l, Target = body, FirstBead = beads, Beads = n, Colour = PlanetArt.Palette(body.Comp.Theme).Accent.Lightened(0.3f) });
            beads += n;
        }

        if (beads == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 8, Rings = 4 }, InstanceCount = beads };
        foreach (var trail in _routeTrails)
        {
            for (var i = 0; i < trail.Beads; i++) mm.SetInstanceColor(trail.FirstBead + i, trail.Colour);
            WriteTrail(mm, trail);
        }

        _routeBeads = new MultiMeshInstance3D
        {
            Name = "RememberedRoutes",
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1, 1, 1, 0.55f) }, // faint: 55 % opaque
        };
        AddChild(_routeBeads);
    }

    /// <summary>Writes a trail's beads along the arc to where its world is drawn now.</summary>
    private void WriteTrail(MultiMesh mm, RouteTrail trail)
    {
        var from = _current!.Comp.Surface.PointAt(trail.Pad.Direction, BeadPadHeightMetres);
        var (to, toUp) = TouchdownOn(trail.Target);
        trail.End = to;
        var arc = FlightArc.Between(from, trail.Pad.Direction, Nv(to), Nv(toUp)); // the flight's own curve
        for (var i = 0; i < trail.Beads; i++)
        {
            var u = (i + 1) / (float)(trail.Beads + 1);
            var s = Mathf.Lerp(BeadStartRadiusMetres, BeadEndRadiusMetres, u); // the unit sphere scaled: s is the radius
            mm.SetInstanceTransform(trail.FirstBead + i, new Transform3D(Basis.FromScale(new Godot.Vector3(s, s, s)), Gd(arc.At(u))));
        }
    }

    /// <summary>Once a frame, after the sky is placed: the trails whose world has moved <see cref="RouteRefreshMetres"/> end at it again.</summary>
    private void RefreshRouteBeads()
    {
        if (_routeBeads?.Multimesh is not { } mm) return;
        foreach (var trail in _routeTrails)
        {
            if (TouchdownOn(trail.Target).At.DistanceTo(trail.End) > RouteRefreshMetres) WriteTrail(mm, trail);
        }
    }

    /// <summary>The last bead of the first trail as the renderer has it, in the current frame, or null without a trail (probes: what a picture shows).</summary>
    public Transform3D? LastBeadDrawn => _routeBeads?.Multimesh is { } mm && _routeTrails.Count > 0 ? mm.GetInstanceTransform(_routeTrails[0].FirstBead + _routeTrails[0].Beads - 1) : null;

    /// <summary>The largest distance between a trail's end as drawn and where you would touch down now, metres (probes; −1 without a trail).</summary>
    public float LargestRouteEndGapMetres => _routeTrails.Count == 0 ? -1 : _routeTrails.Max(t => TouchdownOn(t.Target).At.DistanceTo(t.End));
}
