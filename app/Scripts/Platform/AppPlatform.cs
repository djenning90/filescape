using FileScape.Core.Platform;
using FileScape.Platform.Windows;

namespace FileScape.App;

/// <summary>
/// The app's platform services (Milestone C, docs/porting.md): the one place the app composes them, choosing the Windows
/// adapter on Windows and the portable services elsewhere through <see cref="PlatformChoice"/>. Everything in the app that
/// needs the OS (the shell, location discovery, known folders and picture libraries, thumbnails, the reparse-tag reader,
/// terminal and editor discovery) takes it from <see cref="Services"/>; nothing else names an adapter type.
/// <para>
/// Phase 1 (2026-11-29): Main.cs is Milestone A's while this phase runs, so the object is built on first use with the
/// console's job state and no recording; Main.StartScan and Main.SetupScreenshots still choose their shells themselves
/// (app/Scripts/Platform/PhaseOneAliases.cs). Building it does no I/O, so first use may come at any time after
/// <c>ConsoleLaunch.Detect()</c> (Main._Ready's first lines).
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
        get => _services ??= Compose(recordShell: false, detachLaunches: ConsoleLaunch.InJob);
        set => _services = value;
    }

    /// <summary>Composes the services for this OS: the Windows adapter on Windows (its assembly is loaded only there).</summary>
    public static PlatformServices Compose(bool recordShell, bool detachLaunches) =>
        PlatformChoice.Create(PlatformChoice.CurrentHost, recordShell, detachLaunches, OperatingSystem.IsWindows() ? WindowsPlatform.Create : null);
}
