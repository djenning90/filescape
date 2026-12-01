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
    /// <summary>The services without a log (a method group that fits <see cref="PlatformChoice.Create"/>'s factory).</summary>
    public static PlatformServices Create() => Create(null);

    /// <param name="log">Where the adapter's diagnostic lines go (the app's log); null drops them.</param>
    public static PlatformServices Create(Action<string>? log) => new()
    {
        Host = PlatformHost.Windows,
        HostName = "Windows",
        OsShell = outsideJob => new WindowsShellActions { OutsideJob = outsideJob, Log = log },
        Locations = new WindowsLocations(),
        Folders = new WindowsStandardFolders(),
        Thumbnails = new WindowsThumbnails(),
        ImageClipboard = new WindowsImageClipboard(),
        ReadReparseTag = WindowsReparse.ReadTag,
        FindWindowsTerminal = WindowsDeveloperTools.FindWindowsTerminal,
        FindVsCode = WindowsDeveloperTools.FindVsCode,
    };
}
