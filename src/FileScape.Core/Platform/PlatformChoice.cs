namespace FileScape.Core.Platform;

/// <summary>
/// Chooses the platform services for a host and a test mode (Milestone C): the one place that decides per OS, so the
/// choice is tested in Core on any host (<c>PlatformChoiceTests</c>). The Windows adapter is passed in as a factory
/// because Core must not reference it; it is called only for <see cref="PlatformHost.Windows"/>, so on another OS the
/// adapter's assembly is never loaded. Without an adapter for the host, the portable services answer, each reporting
/// its capability as unsupported (<see cref="PortableServices"/>).
/// Preserve: the factory is called only for <see cref="PlatformHost.Windows"/> (and at most once per call); the test
/// mode is applied the same way on every host, after the choice. That this keeps the adapter unloaded depends on the
/// caller too: the factory must be a method whose own body alone names the adapter (AppPlatform.WindowsServices).
/// </summary>
public static class PlatformChoice
{
    /// <summary>The OS this process runs on.</summary>
    public static PlatformHost CurrentHost =>
        OperatingSystem.IsWindows() ? PlatformHost.Windows
        : OperatingSystem.IsLinux() ? PlatformHost.Linux
        : OperatingSystem.IsMacOS() ? PlatformHost.MacOS
        : PlatformHost.Other;

    /// <param name="host">The OS to compose for (normally <see cref="CurrentHost"/>; tests name another).</param>
    /// <param name="recordShell"><c>--test-shell=record</c>: shells record and start nothing.</param>
    /// <param name="detachLaunches">Started programs leave FileScape's process group (Windows: <c>ConsoleLaunch.InJob</c>).</param>
    /// <param name="windowsAdapter">Builds the Windows services (<c>FileScape.Platform.Windows.WindowsPlatform.Create</c>); called only on Windows.</param>
    public static PlatformServices Create(PlatformHost host, bool recordShell, bool detachLaunches, Func<PlatformServices>? windowsAdapter)
    {
        var native = host == PlatformHost.Windows && windowsAdapter != null ? windowsAdapter() : PortableServices.For(host);
        return native with { RecordShell = recordShell, DetachLaunches = detachLaunches };
    }
}
