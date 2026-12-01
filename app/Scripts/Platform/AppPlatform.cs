using System.Runtime.CompilerServices;
using FileScape.Core.Platform;
using FileScape.Platform.Windows;
using Godot;

namespace FileScape.App;

/// <summary>
/// The app's platform services (Milestone C, docs/porting.md): the one place the app composes them, choosing the Windows
/// adapter on Windows and the portable services elsewhere through <see cref="PlatformChoice"/>. Everything in the app that
/// needs the OS (the shell, location discovery, known folders and picture libraries, thumbnails, the reparse-tag reader,
/// terminal and editor discovery) takes it from <see cref="Services"/>; nothing else names an adapter type.
/// <para>
/// Main._Ready composes it once, right after <see cref="ConsoleLaunch.Detect"/> and the command line
/// (<c>--test-shell=record</c>), before anything else can ask; reading it earlier is a programming error and throws.
/// </para>
/// <para>
/// It also reaches the adapter's console probe for <see cref="ConsoleLaunch"/>, which runs before the services exist.
/// Preserve: <see cref="Compose"/> names the Windows adapter only inside <see cref="WindowsServices"/>, a separate method
/// that is never inlined and is called only on Windows, so composing on another OS never makes the JIT resolve an adapter
/// token (a method group or a direct call in Compose's own body would load the assembly when Compose is compiled).
/// Building does no I/O.
/// </para>
/// </summary>
public static class AppPlatform
{
    private static PlatformServices? _services;

    /// <summary>This host's services for this run (set once by Main._Ready).</summary>
    public static PlatformServices Services
    {
        get => _services ?? throw new InvalidOperationException("AppPlatform.Services is read before Main._Ready composed it");
        set => _services = value;
    }

    /// <summary>Composes the services for this OS: the Windows adapter on Windows (its assembly is loaded only there). If
    /// the adapter cannot be loaded, the portable services answer and the reason is logged (PlatformChoice, PL-2).</summary>
    public static PlatformServices Compose(bool recordShell, bool detachLaunches) =>
        PlatformChoice.Create(PlatformChoice.CurrentHost, recordShell, detachLaunches, OperatingSystem.IsWindows() ? WindowsServices : null,
            adapterFailed: reason => GD.PushWarning("[platform] " + reason));

    /// <summary>How this process was started (ConsoleLaunch.Detect, before the services exist: they need its job state).
    /// Windows only; it names the adapter, so like <see cref="WindowsServices"/> it is never inlined.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static ConsoleState ProbeConsole() => OperatingSystem.IsWindows() ? WindowsConsole.Probe() : throw new PlatformNotSupportedException();

    /// <summary>Lets go of the console (ConsoleLaunch.Detect). Windows only; never inlined (see <see cref="ProbeConsole"/>).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ReleaseConsole()
    {
        if (OperatingSystem.IsWindows()) WindowsConsole.Release();
    }

    /// <summary>The Windows adapter's services; with the console's two above, the only methods here whose bodies name an adapter type (see Preserve).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static PlatformServices WindowsServices() => OperatingSystem.IsWindows() ? WindowsPlatform.Create(log: line => GD.Print(line)) : throw new PlatformNotSupportedException();
}
