using System.Runtime.CompilerServices;
using FileScape.Core.Platform;
using FileScape.Platform.Windows;

namespace FileScape.App;

/// <summary>
/// The app's platform services (Milestone C, docs/porting.md): the one place the app composes them, choosing the Windows
/// adapter on Windows and the portable services elsewhere through <see cref="PlatformChoice"/>. Everything in the app that
/// needs the OS (the shell, location discovery, known folders and picture libraries, thumbnails, the reparse-tag reader,
/// terminal and editor discovery) takes it from <see cref="Services"/>; nothing else names an adapter type.
/// <para>
/// Phase 1 (2026-11-29): Main.cs is Milestone A's while this phase runs, so the object is built on first use, from the
/// process's own command line (<c>--test-shell=record</c>) and the console's job state; Main.StartScan and
/// Main.SetupScreenshots still construct the Windows shell themselves on every OS (app/Scripts/Platform/PhaseOneAliases.cs),
/// so until phase 2 the app on Linux does load FileScape.Platform.Windows there and shows its "requires Windows" text.
/// </para>
/// <para>
/// Preserve: <see cref="Compose"/> names the Windows adapter only inside <see cref="WindowsServices"/>, a separate method
/// that is never inlined and is called only on Windows, so composing on another OS never makes the JIT resolve an adapter
/// token (a method group or a direct call in Compose's own body would load the assembly when Compose is compiled).
/// Building does no I/O. The lazy default is cached only once <see cref="ConsoleLaunch.Detect"/> has run, so an earlier
/// read never freezes "not in a job".
/// </para>
/// </summary>
public static class AppPlatform
{
    private static PlatformServices? _services;

    /// <summary>This host's services for this run.</summary>
    /// TODO(phase 2): Main._Ready assigns this once, right after ConsoleLaunch.Detect(), as
    /// <c>AppPlatform.Services = AppPlatform.Compose(recordShell: _recordShell, detachLaunches: ConsoleLaunch.InJob)</c>
    /// (or keeps it in a Main field), and Main.StartScan / Main.SetupScreenshots use <c>NewShell(liveData)</c> /
    /// <c>NewShell()</c>; then the lazy default below and PhaseOneAliases.cs go.
    public static PlatformServices Services
    {
        get
        {
            if (_services != null) return _services;
            var composed = Compose(recordShell: CommandLine.Parse(Godot.OS.GetCmdlineUserArgs()).TestShellRecord, detachLaunches: ConsoleLaunch.InJob);
            if (ConsoleLaunch.Detected) _services = composed; // before detection: a fresh, uncached object (no I/O to build)
            return composed;
        }
        set => _services = value;
    }

    /// <summary>Composes the services for this OS: the Windows adapter on Windows (its assembly is loaded only there).</summary>
    public static PlatformServices Compose(bool recordShell, bool detachLaunches) =>
        PlatformChoice.Create(PlatformChoice.CurrentHost, recordShell, detachLaunches, OperatingSystem.IsWindows() ? WindowsServices : null);

    /// <summary>The Windows adapter's services; the only method here whose body names an adapter type (see Preserve).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static PlatformServices WindowsServices() => OperatingSystem.IsWindows() ? WindowsPlatform.Create() : throw new PlatformNotSupportedException();
}
