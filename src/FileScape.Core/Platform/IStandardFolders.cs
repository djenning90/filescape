using FileScape.Core.Planets;

namespace FileScape.Core.Platform;

/// <summary>
/// The folders the operating system names for the person (Milestone C, docs/porting.md): the known folders that make a
/// destination prominent and give the root landmark its places (PROM-01, PLANET-45), and the picture libraries that make
/// a folder a gallery (PLANET-130). Windows: <c>FileScape.Platform.Windows.WindowsStandardFolders</c> (SpecialFolder and
/// the shell's known folders, so a redirection into OneDrive is followed); elsewhere <see cref="NoStandardFolders"/>.
/// Preserve: paths only — nothing is created, listed or read; a folder the system does not name is simply absent.
/// </summary>
public interface IStandardFolders
{
    /// <summary>Path → name ("Home", "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos"), compared as
    /// <see cref="Places.ProminenceContext.PathComparer"/> does; empty where the platform names none.</summary>
    IReadOnlyDictionary<string, string> KnownFolders();

    /// <summary>This computer's picture libraries (<see cref="PictureLibraries.Empty"/> where none are known).</summary>
    PictureLibraries PictureFolders();
}

/// <summary>
/// Standard folders on a platform FileScape has no adapter for yet: none, as FileScape has always behaved off Windows
/// (no known-folder prominence, no picture-library galleries; galleries by contents and markers still work). A port's
/// adapter reads XDG user dirs (<c>~/.config/user-dirs.dirs</c>) on Linux, <c>~/Pictures</c> and friends on macOS.
/// Preserve: empty answers, no I/O, so a POSIX host behaves exactly as before Milestone C.
/// </summary>
public sealed class NoStandardFolders : IStandardFolders
{
    /// <summary>The one instance (it holds no state).</summary>
    public static readonly NoStandardFolders Instance = new();

    public IReadOnlyDictionary<string, string> KnownFolders() => new Dictionary<string, string>(Places.ProminenceContext.PathComparer);

    public PictureLibraries PictureFolders() => PictureLibraries.Empty;
}
