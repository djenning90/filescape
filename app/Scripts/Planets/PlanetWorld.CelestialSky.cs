using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Where the worlds in the surface's sky hang at this frame's surface time, and how the sky itself turns (AD-107, LSKY-1..4,
/// LSKY-7..10; superseding AD-106's swing). Owns each neighbour's <b>seat</b> (its rest place and what moves it) and is the
/// only code that places a neighbour's node; owns the per-world <see cref="DecorativeClocks"/>, the cached
/// <see cref="CrownMotion"/> of each composition, the belt's orbit, and the advance of the sky orientation <see cref="Sky"/>
/// about the pole. Once a frame, right after the clock and before anything reads where the worlds are, it advances every
/// world's decorative time by the surface's step and puts every seat there: a crown world on its own small never-resting
/// loop over its pad and spinning about the line to its parent; the world above as the inverse of the current world's seat
/// in it (so it is still while you stand here: the current world's decorative time is frozen); belts round their ring
/// normals; and the sky layer (backdrop, and the far layer's "beyond" halo through <see cref="Sky"/>) turning about the
/// direction to the world above at the day rate. Pads, names, picking, the telescope, flights and route beads read the nodes
/// or <see cref="SkyPlaceNow"/>, so they follow without a rule of their own.
/// <para>
/// What a change must preserve:
/// </para>
/// <list type="bullet">
/// <item>a seat is a composed rest place (<see cref="ChildPlacement"/>) whose centre moves and whose body turns about its own
/// centre, never anything else: the ground you land on is the rest frame turned rigidly, the world you stand on stays the
/// identity, and the inverse is exact, which is why a landing shows no jump at any drift or spin (LSKY-9);</item>
/// <item>a parent and child use the <b>child's</b> decorative time and its motion from the <b>parent's</b> composition, on both
/// surfaces: the parent seen from the child is exactly the inverse of the child seen from the parent;</item>
/// <item>a world's decorative time is frozen while it is occupied or approached (<see cref="SkyApproachTarget"/>), so the world
/// above holds still over its way-back pad and a flight lands on a still target (LSKY-7);</item>
/// <item>surface time only (<see cref="SurfaceNow"/>): nothing here reads the overview's time, so the overview's accepted
/// orbits are untouched and returning from it finds the sky exactly as it was (LSKY-5, LSKY-6);</item>
/// <item>nothing in the sky casts a shadow (<see cref="ShadowsFollowTheGround"/>): it would move over the ground you stand on;</item>
/// <item>one time per frame. What is built later in a frame is placed at once with the same state;</item>
/// <item>a world that is being drawn never jumps when a listing hangs it elsewhere: it eases from where it is drawn. That
/// needs its drawn transform to be in the current frame, so after a landing only the world you came from may ease.</item>
/// </list>
/// The far scatter of unnamed worlds was removed by AD-107 (slice F); the far layer (PlanetWorld.FarSkySeam) replaces it.
/// </summary>
public partial class PlanetWorld
{
    /// <summary>A world that a new listing hangs elsewhere takes this long to get there, seconds: as the overview's worlds glide to a new layout.</summary>
    private const float ResettleSeconds = 1.2f;

    /// <summary>A changed place closer than this to where the world is drawn is taken at once: metres and degrees nobody can see move.</summary>
    private const float ResettleMinMetres = 0.02f, ResettleMinDegrees = 0.1f;

    /// <summary>A changed size of less than this share is taken at once.</summary>
    private const float ResettleMinScaleShare = 0.002f;

    /// <summary>
    /// Where a world hangs at rest and what moves it. Made when its place is decided, so that placing it each frame looks
    /// nothing up.
    /// </summary>
    /// <param name="Rest">Its place with no drift or spin. With <paramref name="Inverse"/>: this pair's child (the current world) in the parent's frame.</param>
    /// <param name="ChildId">The pair's child, whose decorative time moves the seat (this world, or the current world for the world above).</param>
    /// <param name="Motion">The child's drift and spin from the parent's composition; default (still) for a world that does not move.</param>
    /// <param name="Axis">The child's spin axis in its own frame (<see cref="SurfaceSkyMotion.SpinAxis"/>).</param>
    /// <param name="Inverse">It is the parent: the seat is the child's place seen from the parent, then inverted.</param>
    /// <param name="Moves">False for a stand-in place (<see cref="DefaultParentPlacement"/>): it stays as it is.</param>
    private sealed record SkySeat(Transform3D Rest, int ChildId, CrownWorld Motion, Godot.Vector3 Axis, bool Inverse, bool Moves);

    private SurfaceSkyMotion? _surfaceMotion;
    private DecorativeClocks? _decorative;

    /// <summary>The surface sky's model with this world's tuning (made at first use, after the measurement arguments are in).</summary>
    private SurfaceSkyMotion SurfaceMotion => _surfaceMotion ??= new SurfaceSkyMotion(CelestialTuning.Surface.Motion);

    /// <summary>Every world's decorative time this session.</summary>
    private DecorativeClocks Decorative => _decorative ??= new DecorativeClocks(CelestialTuning.Surface.Motion);

    /// <summary>Each composition's crown and belt motion, kept as long as the composition is (a recompose makes a new one).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanetComposition, CrownMotion> _crowns = new();

    /// <summary>The surface time the sky was last advanced to (NaN: never), so each frame takes exactly the clock's step, skips included.</summary>
    private double _skyAdvancedTo = double.NaN;

    /// <summary>Whether the current world's belt may turn: its composition's own check and the world above as drawn (decided at each arrival and re-seat).</summary>
    private bool _currentBeltTurns;

    private CrownMotion CrownOf(PlanetComposition comp) => _crowns.GetValue(comp, c => SurfaceMotion.Crown(c));

    /// <summary>Seats changed with an ease in this session (probes: a landing starts none, a listing that rearranges the sky may).</summary>
    public int SkyResettles { get; private set; }

    /// <summary>Those of them that a landing asked of the world you left, which must be none: it is drawn where its seat is.</summary>
    public int LandingResettles { get; private set; }

    /// <summary>The last of them: which folder's world, how far it goes and how its size changes (probes, the log).</summary>
    public string LastSkyResettle { get; private set; } = "";

    /// <summary>A seat's place now (its child's decorative drift and spin as they stand), in the current world's frame.</summary>
    private Transform3D PlaceAt(SkySeat seat)
    {
        var place = seat.Rest;
        if (seat.Moves)
        {
            var d = Decorative.Read(seat.ChildId);
            var centre = seat.Motion.DriftRadians > 0 ? SurfaceMotion.Drift(Nv(place.Origin), seat.Motion.DriftRadians, d.DriftPhase) : Nv(place.Origin);
            // Core's one construction of a seat (CelestialSky.Seat: the spin first, in the child's own frame, about its tidal
            // axis), so the Core tests of landing and of the still world above test this very transform (review).
            if (d.Spin != 0) place = FromNumerics(CelestialSky.Seat(ToNumerics(place.Basis), centre, Nv(seat.Axis), d.Spin));
            else place.Origin = Gd(centre);
        }

        return seat.Inverse ? place.AffineInverse() : place;
    }

    /// <summary>A Godot basis as a System.Numerics matrix of row vectors (each Godot column, the image of an axis, is a row), no translation.</summary>
    private static System.Numerics.Matrix4x4 ToNumerics(Basis b) =>
        new(b.X.X, b.X.Y, b.X.Z, 0, b.Y.X, b.Y.Y, b.Y.Z, 0, b.Z.X, b.Z.Y, b.Z.Z, 0, 0, 0, 0, 1);

    /// <summary>The inverse of <see cref="ToNumerics"/>, with the matrix's translation as the origin.</summary>
    private static Transform3D FromNumerics(System.Numerics.Matrix4x4 m) =>
        new(new Basis(new Godot.Vector3(m.M11, m.M12, m.M13), new Godot.Vector3(m.M21, m.M22, m.M23), new Godot.Vector3(m.M31, m.M32, m.M33)), new Godot.Vector3(m.M41, m.M42, m.M43));

    /// <summary>The seat of a child or the parent in the current world's sky; null for one it does not list (it keeps the seat it has).</summary>
    private SkySeat? SeatOf(Body body)
    {
        var current = _current!.Comp;
        if (_parent == body)
        {
            foreach (var mine in body.Comp.SkyBodies)
            {
                if (mine.TargetId == current.FolderId && !mine.InBelt && !mine.IsParent)
                    return new SkySeat(ChildPlacement(body.Comp, mine, current), current.FolderId, CrownOf(body.Comp).Of(current.FolderId), Gd(SurfaceMotion.SpinAxis(current.FolderId)), Inverse: true, Moves: true);
            }

            // It does not list us (yet), or only in its belt: a still stand-in.
            return new SkySeat(DefaultParentPlacement(current, body.Comp), current.FolderId, default, Godot.Vector3.Up, Inverse: false, Moves: false);
        }

        foreach (var sky in current.SkyBodies)
        {
            if (sky.TargetId == body.FolderId && !sky.InBelt && !sky.IsParent)
                return new SkySeat(ChildPlacement(current, sky, body.Comp), body.FolderId, CrownOf(current).Of(body.FolderId), Gd(SurfaceMotion.SpinAxis(body.FolderId)), Inverse: false, Moves: true);
        }

        return null;
    }

    /// <summary>
    /// Decides where a neighbour hangs and puts it there for this frame. Call it when a world enters the sky and whenever its
    /// or the current world's composition is replaced.
    /// </summary>
    /// <param name="ease">Its node is drawn, in the current frame: it goes to a changed place over <see cref="ResettleSeconds"/> instead of at once.</param>
    private void Seat(Body body, bool ease)
    {
        ShadowsFollowTheGround(body);
        var drawn = body.Node.Transform;
        var radius = body.Comp.Shape.Radius;
        if (SeatOf(body) is { } seat)
        {
            body.Seat = seat;
            // Its decorative time starts at its rank's phase; frozen if it is the ground or being approached already.
            Decorative.Track(seat.ChildId, seat.Motion.DriftPhaseRadians, frozen: seat.ChildId == _current?.FolderId || seat.ChildId == SkyApproachTarget, spin: seat.Motion.SpinPhaseRadians);
        }

        if (body.Seat == null) return; // never listed: it stays where it was put
        var place = PlaceAt(body.Seat);
        // A new look may have another radius: the ease starts from the same size on screen, not from the same scale.
        if (ease && body.SeatRadiusMetres > 0) drawn.Basis = drawn.Basis.Scaled(Godot.Vector3.One * (body.SeatRadiusMetres / radius));
        body.SeatRadiusMetres = radius;
        body.EaseSeconds = ResettleSeconds;
        if (ease && Resettles(drawn, place))
        {
            body.EaseFrom = drawn;
            body.EaseSeconds = 0;
            SkyResettles++;
            LastSkyResettle = FormattableString.Invariant($"{_s.Tree?.DisplayName(body.FolderId)}{(body == _parent ? " (the world above)" : "")} goes {drawn.Origin.DistanceTo(place.Origin):0.00} m, size ×{place.Basis.Scale.X / drawn.Basis.Scale.X:0.000}, surface t {SurfaceNow:0.0} s");
            FrameDiag.Note($"resettle {LastSkyResettle}");
        }

        PlaceInSky(body, 0);
    }

    /// <summary>Whether a world drawn at <paramref name="from"/> would be seen to jump to <paramref name="to"/>.</summary>
    private static bool Resettles(Transform3D from, Transform3D to)
    {
        var (a, b) = (from.Basis.Orthonormalized(), to.Basis.Orthonormalized());
        // The axes' own distance, not the angle between quaternions: that comes out as up to 0.1° for equal ones (an arc cosine near 1).
        var turn = MathF.Max(a.X.DistanceTo(b.X), a.Y.DistanceTo(b.Y));
        return from.Origin.DistanceTo(to.Origin) > ResettleMinMetres
            || MathF.Abs(from.Basis.Scale.X / to.Basis.Scale.X - 1) > ResettleMinScaleShare
            || Mathf.RadToDeg(turn) > ResettleMinDegrees;
    }

    private static Quaternion RotationOf(Transform3D t) => t.Basis.Orthonormalized().GetRotationQuaternion();

    /// <summary>Places one neighbour for this frame: on its seat, or on the way to it.</summary>
    private void PlaceInSky(Body body, float dt)
    {
        if (body.Seat is not { } seat) return;
        var easing = body.EaseSeconds < ResettleSeconds;
        // Off, the overview open or the window in the background: no surface time passed, so no decorative time either.
        if (!easing && body.PlacedSeconds == SurfaceNow && dt > 0) return;
        var place = PlaceAt(seat);
        if (easing)
        {
            body.EaseSeconds += dt;
            var k = Smooth(Mathf.Clamp(body.EaseSeconds / ResettleSeconds, 0, 1));
            place = Between(body.EaseFrom, place, k);
        }

        body.PlacedSeconds = SurfaceNow; // Body.PlacedSeconds holds surface time since AD-107
        body.Node.Transform = place;
    }

    /// <summary>A transform part of the way between two: round the planet, not through it, turning evenly, its size changing by equal factors.</summary>
    private static Transform3D Between(Transform3D from, Transform3D to, float share)
    {
        if (share >= 1) return to;
        var scale = MathF.Exp(Mathf.Lerp(MathF.Log(from.Basis.Scale.X), MathF.Log(to.Basis.Scale.X), share));
        var basis = new Basis(RotationOf(from).Slerp(RotationOf(to), share)).Scaled(Godot.Vector3.One * scale);
        return new Transform3D(basis, Gd(CelestialSky.Between(Nv(from.Origin), Nv(to.Origin), share)));
    }

    /// <summary>
    /// Called by <see cref="Tick"/> right after the clock, before every early return, so the worlds are also in place in the
    /// first frame after the overview closes. Only each neighbour's node is set, never its parts. In order: the decorative
    /// clocks take the surface's step, the seats are placed, the belts turned, and the sky orientation turned about the pole
    /// and written into the backdrop (PlanetWorld.Sky).
    /// </summary>
    private void UpdateCelestialSky(float dt)
    {
        if (_current == null) return;
        var step = double.IsNaN(_skyAdvancedTo) ? 0 : SurfaceNow - _skyAdvancedTo;
        _skyAdvancedTo = SurfaceNow;
        Decorative.Advance(step, _current.FolderId, SkyApproachTarget, DecorativeRates);
        foreach (var child in _children.Values)
        {
            PlaceInSky(child, dt);
            TurnBelt(child);
        }

        if (_parent != null)
        {
            PlaceInSky(_parent, dt);
            TurnBelt(_parent);
        }

        TurnBelt(_current);
        Sky.Advance(Nv(SkyPoleNow()), SurfaceMotion.DayRadiansPerSecond, step);
        WriteSkyOrientation(); // PlanetWorld.Sky: the backdrop shows this frame's O
        RefreshRouteBeads(); // PlanetWorld.Routes: the trails end where the worlds now are
    }

    /// <summary>
    /// The rates of a world's drift phase and spin, radians per decorative second (<see cref="DecorativeClocks.Advance"/>):
    /// from its seat as a child of the current world, or (for the current world) from its seat in the world above; the
    /// spin slowed by how large the world is drawn now. A world not in the sky does not move.
    /// </summary>
    private (double Drift, double Spin) DecorativeRates(int id)
    {
        if (_children.TryGetValue(id, out var child) && child.Seat is { Moves: true } seat)
        {
            var radius = child.Comp.Shape.Radius * child.Node.Transform.Basis.Scale.X;
            var to = child.Node.GlobalPosition - _camera.GlobalPosition;
            var offAxis = to.LengthSquared() > 1e-6f ? (-_camera.GlobalBasis.Z).AngleTo(to) : 0;
            var px = SurfaceSkyMotion.DrawnRadiusPixels(radius, to.Length()) * SurfaceSkyMotion.OffAxisFactor(offAxis);
            return (SurfaceSkyMotion.DriftRadiansPerSecond(seat.Motion.DriftPeriodSeconds), SurfaceMotion.SpinRadiansPerSecond(seat.Motion.SpinPeriodSeconds, px));
        }

        if (_parent?.Seat is { Inverse: true } up && up.ChildId == id)
            return (SurfaceSkyMotion.DriftRadiansPerSecond(up.Motion.DriftPeriodSeconds), SurfaceMotion.SpinRadiansPerSecond(up.Motion.SpinPeriodSeconds, 0));
        return (0, 0);
    }

    /// <summary>
    /// The day's axis in the current world's frame: towards the world above as drawn, or, at a root (no world above), 45°
    /// up behind the arrival, where a parent would hang (<see cref="ChildPlacement"/>). Not normalised.
    /// </summary>
    private Godot.Vector3 SkyPoleNow()
    {
        if (_parent != null && _parent.Node.Position.LengthSquared() > 1e-6f) return _parent.Node.Position;
        var a = _current!.Comp.Arrival;
        return Gd(System.Numerics.Vector3.Normalize(a.Up) - System.Numerics.Vector3.Normalize(a.Facing));
    }

    /// <summary>A belt's angle now about its ring normal, radians: the belt's rate times surface time, or 0 when it may not turn.</summary>
    private double BeltAngle(Body body)
    {
        var turns = body == _current ? _currentBeltTurns : CrownOf(body.Comp).BeltTurns;
        return turns ? Math.IEEERemainder(SurfaceMotion.BeltRadiansPerSecond * SurfaceNow, Math.Tau) : 0;
    }

    /// <summary>Turns a fully built world's belt of small moons about its own ring normal (a preview has none).</summary>
    private void TurnBelt(Body body)
    {
        if (body.Full) body.Visual?.SetBeltTurn(Gd(CrownOf(body.Comp).BeltNormal), (float)BeltAngle(body));
    }

    /// <summary>
    /// Whether the current world's belt may turn: its composition's own check (crown worlds and their drift), and the world
    /// above as drawn now (a large ball 45° up behind the arrival), which the composition does not know. Called at each arrival.
    /// </summary>
    private void DecideCurrentBelt()
    {
        if (_current == null) return;
        var crown = CrownOf(_current.Comp);
        _currentBeltTurns = crown.BeltTurns;
        if (!_currentBeltTurns || _parent == null) return;
        var above = (Nv(_parent.Node.Position), _parent.Comp.Shape.Radius * _parent.Node.Transform.Basis.Scale.X);
        var moons = _current.Comp.SkyBodies.Where(k => k.InBelt).Select(k => (k.Position, k.Radius));
        _currentBeltTurns = SurfaceSkyMotion.BeltClears(moons, crown.BeltNormal, [above], SurfaceMotion.Tuning.BeltClearanceMargin.Value);
    }

    /// <summary>
    /// Only the world you stand on casts shadows. Call it when a body gets a visual and when it becomes the current world or
    /// a neighbour. The sun's direction is the current world's, so a landing already lays every shadow anew.
    /// </summary>
    private void ShadowsFollowTheGround(Body body) => body.Visual?.SetCastsShadows(body == _current);

    /// <summary>
    /// Where a destination of the current world is now, in its frame: a hung world where its node is
    /// drawn, a belt moon or a link (which have no world of their own) where their place in the sky has turned to.
    /// </summary>
    private Godot.Vector3 SkyPlaceNow(SkyBody sky)
    {
        if (!sky.InBelt && Neighbour(sky.TargetId) is { } body) return body.Node.Position;
        return sky.IsParent || _current == null ? Gd(sky.Position) : Gd(CelestialSky.BeltCentre(sky.Position, CrownOf(_current.Comp).BeltNormal, BeltAngle(_current)));
    }

    // ------------------------------------------------------------------ what probes read

    /// <summary>A world's decorative state (seconds, factor, drift phase, spin) as it stands this frame.</summary>
    public DecorativeClocks.Reading SkyDecorative(int folderId) => Decorative.Read(folderId);

    /// <summary>How a crown world of the current world moves (its drift reach, periods, phase); default for one the crown does not hang.</summary>
    public CrownWorld SkyCrownMotion(int folderId) => _current == null ? default : CrownOf(_current.Comp).Of(folderId);

    /// <summary>The surface sky's model in force (its tuning, the day rate).</summary>
    public SurfaceSkyMotion SkyMotionModel => SurfaceMotion;

    /// <summary>Whether the current world's belt turns, and its angle now (radians).</summary>
    public (bool Turns, double Radians) CurrentBelt => _current == null ? (false, 0) : (_currentBeltTurns, BeltAngle(_current));

    /// <summary>A neighbour's drawn transform in the current world's frame, or null when it is not in the sky.</summary>
    public Transform3D? SkyTransform(int folderId) => Neighbour(folderId)?.Node.Transform;

    /// <summary>Where the current world's composition hangs a destination at rest and where it is now (both in its frame), or null.</summary>
    public (Godot.Vector3 Composed, Godot.Vector3 Now)? SkyPlaces(int targetId) =>
        _current?.Comp.SkyBodies.FirstOrDefault(k => k.TargetId == targetId && !k.IsParent) is { } sky ? (Gd(sky.Position), SkyPlaceNow(sky)) : null;

    /// <summary>The point of a neighbour (in its own frame) that is drawn at a place on the screen, taken as a smooth ball; null when it is not there.</summary>
    public Godot.Vector3? WorldPointAt(int folderId, Vector2 screen)
    {
        if (Neighbour(folderId) is not { } b) return null;
        var toLocal = b.Node.Transform.AffineInverse();
        var o = toLocal * _camera.ProjectRayOrigin(screen);
        var d = (toLocal.Basis * _camera.ProjectRayNormal(screen)).Normalized();
        return RayPlanet(o, d, b.Comp.Shape.Radius) is { } t ? o + d * t : null;
    }

    /// <summary>
    /// Points fixed on a neighbour's body (they turn with its spin), in the current frame: <paramref name="count"/> points on
    /// the circle of its surface about its spin axis's equator (probes: how fast a spinning world's features move). Empty
    /// when it is not in the sky.
    /// </summary>
    public List<Godot.Vector3> SkyBodyPoints(int folderId, int count)
    {
        var list = new List<Godot.Vector3>();
        if (Neighbour(folderId) is not { } b) return list;
        var axis = Gd(SurfaceMotion.SpinAxis(folderId)).Normalized();
        var u = axis.Cross(Godot.Vector3.Right).Normalized();
        var v = axis.Cross(u);
        var r = b.Comp.Shape.Radius;
        for (var i = 0; i < count; i++)
        {
            var a = Mathf.Tau * i / count;
            list.Add(b.Node.Transform * ((u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r));
        }

        return list;
    }

    /// <summary>The composition a neighbour is shown with, or null when it is not in the sky (a probe's own look at what should hang where).</summary>
    public PlanetComposition? NeighbourComposition(int folderId) => Neighbour(folderId)?.Comp;

    /// <summary>Where a belt moon of the current world, or of a neighbour in full, is drawn, in the current world's frame; null when there is none.</summary>
    public Godot.Vector3? BeltMoonDrawn(int worldId, int targetId) =>
        (_current?.FolderId == worldId ? _current : Neighbour(worldId)) is { Visual: { } v } b && v.BeltMoonDrawn(targetId) is { } at ? b.Node.Transform * at : null;

    /// <summary>Parts that cast a shadow: of the world you stand on, and of every world in its sky (which must be none, CMOT-4).</summary>
    public (int Ground, int Sky) ShadowCasters => (_current?.Visual?.ShadowCasters ?? 0, _children.Values.Append(_parent).OfType<Body>().Sum(b => b.Visual?.ShadowCasters ?? 0));

    /// <summary>Whether the world you stand on or the one above, taken as smooth balls, stands between the camera and a point.</summary>
    public bool HiddenByWorlds(Godot.Vector3 at)
    {
        var (eye, to) = (_camera.GlobalPosition, at - _camera.GlobalPosition);
        bool Hides(Body b)
        {
            var toLocal = b.Node.Transform.AffineInverse();
            return RayPlanet(toLocal * eye, (toLocal.Basis * to).Normalized(), b.Comp.Shape.Radius) is { } hit && b.Node.Transform.Basis.Scale.X * hit < to.Length();
        }

        return _current != null && Hides(_current) || _parent != null && Hides(_parent);
    }

    /// <summary>The current world's own transform (the identity: the ground you stand on is not moved).</summary>
    public Transform3D GroundTransform => _current?.Node.Transform ?? Transform3D.Identity;

    /// <summary>Where you would touch down on a neighbour now, coming from the current world, in the current frame.</summary>
    public Godot.Vector3? TouchdownOn(int folderId) => Neighbour(folderId) is { } b ? TouchdownOn(b).At : null;
}
