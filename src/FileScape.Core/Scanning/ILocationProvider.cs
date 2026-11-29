using FileScape.Core.Model;

namespace FileScape.Core.Scanning;

/// <summary>
/// Where the hub's location roots come from (LOC-01, AD-17), and the WSL facts that typed Linux paths and the root
/// landmark's "~" need: the platform's side of <see cref="Locations"/> (which keeps the pure path rules). Windows:
/// <c>FileScape.Platform.Windows.WindowsLocations</c> (drives and the WSL registry); elsewhere <see cref="PosixLocations"/>.
/// The scanner calls <see cref="Discover"/> on its coordinator thread (<c>WorldExplorer.Options.LocationProvider</c>).
/// Preserve: cheap and non-blocking (nothing is listed and WSL is never started); a failure is an empty answer, never
/// an exception.
/// </summary>
public interface ILocationProvider
{
    /// <summary>The location roots the hub offers: drives and WSL distributions on Windows, "/" on POSIX hosts.</summary>
    IReadOnlyList<LocationSeed> Discover();

    /// <summary>Registered WSL distribution names, sorted; empty where there is no WSL (not Windows).</summary>
    IReadOnlyList<string> WslDistributions();

    /// <summary>The default WSL distribution's name, used for pasted Linux paths such as /home/user; null where there is none.</summary>
    string? DefaultWslDistribution();

    /// <summary>A WSL distribution's default user id (the user WSL logs in as), or null when it is not recorded or there is no WSL.</summary>
    int? WslDefaultUid(string distro);
}

/// <summary>
/// Location discovery on a POSIX host (Linux, macOS), as FileScape has always done there: the root "/" only,
/// case-sensitive, and no WSL. Mount discovery (<c>/proc/self/mountinfo</c>, <c>/media</c>, <c>/Volumes</c>) is the
/// first adapter a port writes (docs/porting.md). Also the scanner's default when it is given no provider.
/// </summary>
public sealed class PosixLocations : ILocationProvider
{
    /// <summary>The one instance (it holds no state).</summary>
    public static readonly PosixLocations Instance = new();

    public IReadOnlyList<LocationSeed> Discover() => [new LocationSeed("/", "/", LocationKind.Volume, CaseSensitive: true)];

    public IReadOnlyList<string> WslDistributions() => [];

    public string? DefaultWslDistribution() => null;

    public int? WslDefaultUid(string distro) => null;
}
