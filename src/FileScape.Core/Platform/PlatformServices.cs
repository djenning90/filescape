using FileScape.Core.Capture;
using FileScape.Core.Scanning;
using FileScape.Core.Shell;

namespace FileScape.Core.Platform;

/// <summary>The operating system FileScape runs on, as far as the platform services care.</summary>
public enum PlatformHost
{
    Windows,
    Linux,
    MacOS,

    /// <summary>Anything else .NET runs on (FreeBSD…): treated like a POSIX host with no adapters.</summary>
    Other,
}

/// <summary>
/// The application's platform services in one composition object (Milestone C, docs/porting.md): the OS shell, location
/// discovery, standard folders, thumbnails, the reparse-tag reader and developer-tool discovery. Built once by
/// <see cref="PlatformChoice.Create"/> (per OS and per test mode) and handed to the places that need the OS; gameplay
/// code never asks which OS it is on. Small on purpose: each member is a seam with its own contract, not a general
/// plugin host.
/// <para>
/// Preserve: building it does no I/O and starts nothing (adapters are constructed, never called); the shell is made per
/// use (<see cref="NewShell()"/>), because a recording shell's log belongs to one tree (Main) or one feature (screenshots).
/// </para>
/// </summary>
public sealed record PlatformServices
{
    /// <summary>The OS these services are for.</summary>
    public required PlatformHost Host { get; init; }

    /// <summary>
    /// Why the host's adapter could not be loaded, when these are the portable services standing in for it (null
    /// otherwise). On Windows the stand-in cannot list folders (the scanner needs the adapter's reparse-tag reader to tell
    /// junctions from folders), so the app reports this and stops cleanly instead of running half-started (PL-2 review).
    /// </summary>
    public string? AdapterFailure { get; init; }

    /// <summary>The OS's name for messages ("Windows", "Linux", "macOS").</summary>
    public required string HostName { get; init; }

    /// <summary>
    /// The OS shell (open, reveal, start). The flag asks that programs started for the person are detached from
    /// FileScape's process group where the OS has one (Windows: outside the console wrapper's job, PLANET-89); adapters
    /// without such a notion ignore it.
    /// </summary>
    public required Func<bool, IShellActions> OsShell { get; init; }

    /// <summary>Location roots and WSL facts (<see cref="ILocationProvider"/>).</summary>
    public required ILocationProvider Locations { get; init; }

    /// <summary>Known folders and picture libraries (<see cref="IStandardFolders"/>).</summary>
    public required IStandardFolders Folders { get; init; }

    /// <summary>System thumbnails (<see cref="IThumbnailProvider"/>).</summary>
    public required IThumbnailProvider Thumbnails { get; init; }

    /// <summary>The person's clipboard for a screenshot's picture (SHOT-06): Windows' "PNG" + CF_DIB, or
    /// <see cref="UnsupportedImageClipboard"/> where FileScape has no adapter (the capture is still saved). Probes and
    /// automated runs use <see cref="RecordingImageClipboard"/> instead (Main.SetupScreenshots).</summary>
    public required IImageClipboard ImageClipboard { get; init; }

    /// <summary>The reparse-tag reader for the scanner (<c>WorldExplorer.Options.ReadReparseTag</c>); null on POSIX hosts.</summary>
    public Func<string, uint?>? ReadReparseTag { get; init; }

    /// <summary>Windows Terminal's path when it is installed, else null (always null off Windows). Looks; never installs.</summary>
    public required Func<string?> FindWindowsTerminal { get; init; }

    /// <summary>VS Code's executable when it is installed, else null (no adapter off Windows yet). Looks; never installs.</summary>
    public required Func<string?> FindVsCode { get; init; }

    /// <summary><c>--test-shell=record</c>: shells record instead of acting (<see cref="RecordingShellActions"/>).</summary>
    public bool RecordShell { get; init; }

    /// <summary>The flag <see cref="NewShell()"/> passes to <see cref="OsShell"/> (Windows: FileScape runs in a job).</summary>
    public bool DetachLaunches { get; init; }

    /// <summary>
    /// A shell for real items: a fresh recorder under <see cref="RecordShell"/> (reporting the OS shell's capabilities, so
    /// record mode on Linux says what Linux would), else the OS shell.
    /// </summary>
    public IShellActions NewShell()
    {
        var os = OsShell(DetachLaunches);
        return RecordShell ? new RecordingShellActions(os.Capabilities) : os;
    }

    /// <summary>A shell for a tree: <see cref="NewShell()"/> for live data, <see cref="MockShellActions"/> for synthetic data (UX-06).</summary>
    public IShellActions NewShell(bool liveData) => liveData ? NewShell() : new MockShellActions();
}
