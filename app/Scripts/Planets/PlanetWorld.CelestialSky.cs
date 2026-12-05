using FileScape.Core.Planets;
using Godot;

namespace FileScape.App.Planets;

/// <summary>
/// Where the worlds in the surface's sky hang at this frame's celestial time (CMOT-2, CMOT-6, CMOT-9, CMOT-13; AD-106).
/// Owns each neighbour's <b>seat</b> (its rest place and what moves it) and is the only code that places a neighbour's node.
/// Once a frame, before anything reads where the worlds are, it turns every seat to <see cref="CelestialNow"/>: the child
/// worlds and the belt of small moons swing together round the arrival pole, and the parent by its own system's swing seen
/// from here. Pads, names, picking, the telescope, flights and route beads read the nodes or
/// <see cref="SkyPlaceNow"/>, so they follow without a rule of their own.
/// <para>
/// What a change must preserve:
/// </para>
/// <list type="bullet">
/// <item>a seat is made from composed positions only and its basis never turns (<see cref="ChildPlacement"/>): the ground
/// you land on is always the rest frame, and the world you stand on stays the identity;</item>
/// <item>a parent and child use the same angle, the <b>parent's</b> folder's, on both surfaces: the parent's place seen from
/// the child is exactly the inverse of the child's place seen from the parent, which is why a landing shows no jump;</item>
/// <item>nothing in the sky casts a shadow (<see cref="ShadowsFollowTheGround"/>): it would move over the ground you stand on;</item>
/// <item>one time per frame. What is built later in a frame is placed at once with the same <see cref="CelestialNow"/>;</item>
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

    /// <summary>Where a world hangs at rest and what moves it. Made when its place is decided, so that placing it each frame looks nothing up.</summary>
    /// <param name="Rest">Its place at celestial time zero. With <paramref name="Inverse"/>: this world's place in the other's frame.</param>
    /// <param name="SystemId">The folder whose ring it belongs to (the parent of the pair), or −1 for a world that does not move.</param>
    /// <param name="ChildPads">That folder's pads, which decide how far its ring swings.</param>
    /// <param name="Inverse">It is the parent: <paramref name="Rest"/> is turned in the parent's frame and then seen from here.</param>
    private sealed record SkySeat(Transform3D Rest, int SystemId, int ChildPads, bool Inverse);

    /// <summary>Seats changed with an ease in this session (probes: a landing starts none, a listing that rearranges the sky may).</summary>
    public int SkyResettles { get; private set; }

    /// <summary>Those of them that a landing asked of the world you left, which must be none: it is drawn where its seat is.</summary>
    public int LandingResettles { get; private set; }

    /// <summary>The last of them: which folder's world, how far it goes and how its size changes (probes, the log).</summary>
    public string LastSkyResettle { get; private set; } = "";

    /// <summary>A seat's place at a celestial time, in the current world's frame.</summary>
    private Transform3D PlaceAt(SkySeat seat, double tSeconds)
    {
        var place = seat.Rest;
        if (seat.SystemId >= 0) place.Origin = Gd(CelestialSky.Centre(Nv(place.Origin), Celestial.SkySwingRadians(seat.SystemId, seat.ChildPads, tSeconds)));
        return seat.Inverse ? place.AffineInverse() : place;
    }

    /// <summary>The seat of a child or the parent in the current world's sky; null for one it does not list (it keeps the seat it has).</summary>
    private SkySeat? SeatOf(Body body)
    {
        var current = _current!.Comp;
        if (_parent == body)
        {
            foreach (var mine in body.Comp.SkyBodies)
            {
                if (mine.TargetId == current.FolderId && !mine.InBelt && !mine.IsParent) return new SkySeat(ChildPlacement(body.Comp, mine, current), body.FolderId, CelestialSky.ChildPads(body.Comp), Inverse: true);
            }

            return new SkySeat(DefaultParentPlacement(current, body.Comp), SystemId: -1, ChildPads: 0, Inverse: false); // it does not list us (yet), or only in its belt
        }

        foreach (var sky in current.SkyBodies)
        {
            if (sky.TargetId == body.FolderId && !sky.InBelt && !sky.IsParent) return new SkySeat(ChildPlacement(current, sky, body.Comp), current.FolderId, CelestialSky.ChildPads(current), Inverse: false);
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
        if (SeatOf(body) is { } seat) body.Seat = seat;
        if (body.Seat == null) return; // never listed: it stays where it was put
        var place = PlaceAt(body.Seat, CelestialNow);
        // A new look may have another radius: the ease starts from the same size on screen, not from the same scale.
        if (ease && body.SeatRadiusMetres > 0) drawn.Basis = drawn.Basis.Scaled(Godot.Vector3.One * (body.SeatRadiusMetres / radius));
        body.SeatRadiusMetres = radius;
        body.EaseSeconds = ResettleSeconds;
        if (ease && Resettles(drawn, place))
        {
            body.EaseFrom = drawn;
            body.EaseSeconds = 0;
            SkyResettles++;
            LastSkyResettle = FormattableString.Invariant($"{_s.Tree?.DisplayName(body.FolderId)}{(body == _parent ? " (the world above)" : "")} goes {drawn.Origin.DistanceTo(place.Origin):0.00} m, size ×{place.Basis.Scale.X / drawn.Basis.Scale.X:0.000}, t {CelestialNow:0.0} s");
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
        if (!easing && body.PlacedSeconds == CelestialNow && dt > 0) return; // Off, or the window in the background: nothing has moved
        var place = PlaceAt(seat, CelestialNow);
        if (easing)
        {
            body.EaseSeconds += dt;
            var k = Smooth(Mathf.Clamp(body.EaseSeconds / ResettleSeconds, 0, 1));
            place = Between(body.EaseFrom, place, k);
        }

        body.PlacedSeconds = CelestialNow;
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
    /// first frame after the overview closes. Only each neighbour's node is set, never its parts.
    /// </summary>
    private void UpdateCelestialSky(float dt)
    {
        if (_current == null) return;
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
        RefreshRouteBeads(); // PlanetWorld.Routes: the trails end where the worlds now are
    }

    /// <summary>Turns a fully built world's belt of small moons with the rest of its own sky (a preview has none).</summary>
    private void TurnBelt(Body body)
    {
        if (body.Full) body.Visual?.SetBeltTurn((float)Celestial.SkySwingRadians(body.FolderId, CelestialSky.ChildPads(body.Comp), CelestialNow));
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
        return sky.IsParent ? Gd(sky.Position) : Gd(CelestialSky.Centre(sky.Position, SkySwingNow));
    }

    // ------------------------------------------------------------------ what probes read

    /// <summary>How far the current world's crown has swung by the model, radians.</summary>
    public double SkySwingNow => _current == null ? 0 : Celestial.SkySwingRadians(_current.FolderId, CelestialSky.ChildPads(_current.Comp), CelestialNow);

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
