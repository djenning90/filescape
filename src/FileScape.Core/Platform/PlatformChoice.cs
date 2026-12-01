namespace FileScape.Core.Platform;

/// <summary>
/// Chooses the platform services for a host and a test mode (Milestone C): the one place that decides per OS, so the
/// choice is tested in Core on any host (<c>PlatformChoiceTests</c>). The Windows adapter is passed in as a factory
/// because Core must not reference it; it is called only for <see cref="PlatformHost.Windows"/>, so on another OS the
/// adapter's assembly is never loaded. Without an adapter for the host, the portable services answer, each reporting
/// its capability as unsupported (<see cref="PortableServices"/>).
/// If the adapter's assembly cannot be loaded or bound (missing or mismatched in an export: the factory then throws
/// <see cref="FileNotFoundException"/>, <see cref="FileLoadException"/>, <see cref="TypeLoadException"/> or
/// <see cref="BadImageFormatException"/> when it is first called, or a <see cref="MissingMemberException"/> when an older
/// adapter lacks a member this build calls), the portable services answer instead, carrying the reason in
/// <see cref="PlatformServices.AdapterFailure"/>, and the reason goes to <c>adapterFailed</c>. They cannot run FileScape on
/// Windows (no reparse-tag reader for the scanner), so the app reports the reason and stops cleanly rather than stopping
/// part-way through start-up (PL-2 and its review). Any other exception from the factory is a programming error and propagates.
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
    /// <param name="adapterFailed">Told why, when the adapter could not be loaded and the portable services answer instead (the app logs it).</param>
    public static PlatformServices Create(PlatformHost host, bool recordShell, bool detachLaunches, Func<PlatformServices>? windowsAdapter, Action<string>? adapterFailed = null)
    {
        var native = host == PlatformHost.Windows && windowsAdapter != null ? Load(host, windowsAdapter, adapterFailed) : PortableServices.For(host);
        return native with { RecordShell = recordShell, DetachLaunches = detachLaunches };
    }

    /// <summary>The adapter's services, or the portable ones when its assembly cannot be loaded (see the class summary).</summary>
    private static PlatformServices Load(PlatformHost host, Func<PlatformServices> adapter, Action<string>? adapterFailed)
    {
        try
        {
            return adapter();
        }
        catch (Exception e) when (e is FileNotFoundException or FileLoadException or TypeLoadException or BadImageFormatException or MissingMemberException)
        {
            var reason = $"the {PortableServices.NameOf(host)} platform adapter (FileScape.Platform.Windows.dll) could not be loaded ({e.GetType().Name}: {e.Message})";
            adapterFailed?.Invoke(reason);
            return PortableServices.For(host) with { AdapterFailure = reason };
        }
    }
}
