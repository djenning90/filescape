using System.Runtime.Versioning;
using FileScape.Core.Platform;
using FileScape.Core.Shell;
using FileScape.Platform.Windows;

namespace FileScape.Core.Tests;

/// <summary>
/// On Windows the composition holds the Windows adapter (Milestone C): the shell is <see cref="WindowsShellActions"/>
/// with OutsideJob from the detach flag (PLANET-89), discovery and the tag reader are Windows', and the capabilities say
/// so. A separate class so that nothing in <see cref="PlatformChoiceTests"/> names an adapter type outside a lambda.
/// </summary>
[SupportedOSPlatform("windows")] // every test is Windows-only; calls the Windows adapter (CA1416)
public class PlatformChoiceWindowsTests
{
    [WindowsFact]
    public void On_windows_the_composition_holds_the_windows_adapter()
    {
        var p = PlatformChoice.Create(PlatformHost.Windows, recordShell: false, detachLaunches: true, WindowsPlatform.Create);
        p.HostName.Should().Be("Windows");
        p.NewShell().Should().BeOfType<WindowsShellActions>().Which.OutsideJob.Should().BeTrue();
        p.OsShell(false).Should().BeOfType<WindowsShellActions>().Which.OutsideJob.Should().BeFalse();
        p.NewShell().Capabilities.Should().Be(ShellCapabilities.Windows);
        p.Locations.Should().BeOfType<WindowsLocations>();
        p.Locations.Discover().Should().Contain(l => l.Kind == Model.LocationKind.Drive, "this PC has at least one drive");
        p.Folders.KnownFolders().Values.Should().Contain("Home");
        p.Thumbnails.IsSupported.Should().BeTrue();
        p.Thumbnails.Name.Should().Be("Windows");
        p.ReadReparseTag.Should().NotBeNull();
        p.ReadReparseTag!(Path.GetTempPath()).Should().BeNull("an ordinary folder is not a reparse point");
        PlatformChoice.Create(PlatformHost.Windows, recordShell: true, detachLaunches: true, WindowsPlatform.Create).NewShell().Should().BeOfType<RecordingShellActions>();
    }
}
