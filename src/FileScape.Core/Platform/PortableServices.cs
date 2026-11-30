using FileScape.Core.Capture;
using FileScape.Core.Scanning;
using FileScape.Core.Shell;

namespace FileScape.Core.Platform;

/// <summary>
/// The services on a host FileScape has no adapter for (Linux and macOS today; Windows without its adapter): what
/// FileScape has always done there, now said deliberately. Locations are "/" only; there are no known folders, picture
/// libraries, system thumbnails, reparse tags, terminals or editors; every shell action is refused as unsupported with a
/// message naming the platform. docs/porting.md lists the adapters a port writes in its place.
/// Preserve: nothing here calls the OS or throws (PlatformChoiceTests calls every capability on Linux), and nothing
/// names a FileScape.Platform.Windows type; a refusal says it is FileScape's missing adapter, not the OS, that is short.
/// </summary>
public static class PortableServices
{
    /// <summary>The name of <paramref name="host"/> as the person knows it.</summary>
    public static string NameOf(PlatformHost host) => host switch
    {
        PlatformHost.Windows => "Windows",
        PlatformHost.Linux => "Linux",
        PlatformHost.MacOS => "macOS",
        _ => "this system",
    };

    public static PlatformServices For(PlatformHost host)
    {
        var name = NameOf(host);
        var shell = new UnsupportedShellActions(name);
        return new PlatformServices
        {
            Host = host,
            HostName = name,
            OsShell = _ => shell,
            Locations = PosixLocations.Instance,
            Folders = NoStandardFolders.Instance,
            Thumbnails = new NoThumbnails(name),
            ImageClipboard = new UnsupportedImageClipboard(),
            ReadReparseTag = null,
            FindWindowsTerminal = static () => null,
            FindVsCode = static () => null,
        };
    }
}
