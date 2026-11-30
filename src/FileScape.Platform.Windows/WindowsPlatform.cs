using System.Runtime.Versioning;
using FileScape.Core.Platform;

namespace FileScape.Platform.Windows;

/// <summary>
/// The Windows platform services (Milestone C): every adapter in this project in one <see cref="PlatformServices"/>,
/// handed to <see cref="PlatformChoice.Create"/> as its Windows factory. Constructs only; nothing here calls Windows
/// until a service is used.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsPlatform
{
    public static PlatformServices Create() => new()
    {
        Host = PlatformHost.Windows,
        HostName = "Windows",
        OsShell = outsideJob => new WindowsShellActions { OutsideJob = outsideJob },
        Locations = new WindowsLocations(),
        Folders = new WindowsStandardFolders(),
        Thumbnails = new WindowsThumbnails(),
        ImageClipboard = new WindowsImageClipboard(),
        ReadReparseTag = WindowsReparse.ReadTag,
        FindWindowsTerminal = WindowsDeveloperTools.FindWindowsTerminal,
        FindVsCode = WindowsDeveloperTools.FindVsCode,
    };
}
