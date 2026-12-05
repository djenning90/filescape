namespace FileScape.Core.Planets;

/// <summary>
/// The id space of the planet view's signs (names drawn by the sign layer): a pad, object or moon is named by its node's own
/// id (0 and up); a world in the sky (crown, world above, far body) by <see cref="World"/>; a key place over the workbench by
/// <see cref="Bench"/>; and a few fixed markers (the telescope, the workbench marker, grove names) by small negative
/// constants above <see cref="ReservedFloor"/>.
/// <para>
/// It exists because the older encoding (−100 000 − id for worlds, −200 000 − id for the bench) overlapped once a session had
/// listed 100 000 entries (a world's sign decoded as none, and matched a bench tile's), which the far sky, naming deep and
/// late-discovered folders, made likely (review). Node ids are assigned over every listed entry, and the session's tree is
/// capped well below <see cref="MaxNodeId"/> (<c>OverviewDiscovery.MaxTreeNodes</c>, 200 000).
/// </para>
/// <para>
/// What a change must preserve: the three ranges are disjoint for every id from 0 to <see cref="MaxNodeId"/>, and every
/// marker constant lies above <see cref="ReservedFloor"/>; <see cref="WorldOf"/> inverts <see cref="World"/> exactly.
/// </para>
/// </summary>
public static class SignIds
{
    /// <summary>Marker signs (telescope, workbench, groves) use ids from −1 down to here, never lower.</summary>
    public const int ReservedFloor = -10_000_000;

    /// <summary>A world's name is <c>WorldBase − id</c>.</summary>
    public const int WorldBase = -10_000_001;

    /// <summary>A workbench key place's name is <c>BenchBase − id</c>.</summary>
    public const int BenchBase = -1_010_000_001;

    /// <summary>The largest node id the encoding holds without overlap (each range is a billion ids wide).</summary>
    public const int MaxNodeId = 999_999_999;

    /// <summary>The sign id of the world (in the sky) of folder <paramref name="id"/>.</summary>
    public static int World(int id) => WorldBase - id;

    /// <summary>The sign id of the workbench key place of node <paramref name="id"/>.</summary>
    public static int Bench(int id) => BenchBase - id;

    /// <summary>The folder a world's sign names, or −1 when <paramref name="signId"/> is not a world's sign.</summary>
    public static int WorldOf(int signId) => signId <= WorldBase && signId > BenchBase ? WorldBase - signId : -1;

    /// <summary>The node a workbench sign names, or −1 when <paramref name="signId"/> is not one.</summary>
    public static int BenchOf(int signId) => signId <= BenchBase && signId >= BenchBase - MaxNodeId ? BenchBase - signId : -1;
}
