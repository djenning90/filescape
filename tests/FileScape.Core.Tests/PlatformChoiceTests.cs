using FileScape.Core.Model;
using FileScape.Core.Platform;
using FileScape.Core.Shell;

namespace FileScape.Core.Tests;

/// <summary>
/// The platform composition (Milestone C, docs/porting.md): <see cref="PlatformChoice"/> picks the services per OS and
/// test mode, and on a host without an adapter every capability is reported as unsupported, deliberately and in plain
/// words, without throwing and without loading the Windows adapter. These are contract tests: they prove the portable
/// side and the choice, not that any OS adapter works (the Windows adapter is exercised by the Windows-only tests and
/// the journeys).
/// <para>
/// What a change must preserve: no Linux-run test touches a <c>FileScape.Platform.Windows</c> type (each such test is
/// Windows-only), so <see cref="On_linux_no_capability_throws_and_the_windows_adapter_is_never_loaded"/> can check the
/// whole test process.
/// </para>
/// </summary>
public class PlatformChoiceTests
{
    [Theory]
    [InlineData(PlatformHost.Linux, "Linux")]
    [InlineData(PlatformHost.MacOS, "macOS")]
    [InlineData(PlatformHost.Windows, "Windows")] // Windows without its adapter: the same honest refusals
    public async Task Without_an_adapter_every_capability_reports_unsupported(PlatformHost host, string name)
    {
        var p = PlatformChoice.Create(host, recordShell: false, detachLaunches: false, windowsAdapter: null);
        p.Host.Should().Be(host);
        p.HostName.Should().Be(name);

        var shell = p.NewShell();
        shell.Capabilities.Should().Be(ShellCapabilities.None);
        foreach (var r in new[] { shell.Open("/home/someone/notes.txt"), shell.RevealInExplorer("/home/someone"), shell.Start("code", ["/home/someone"]) })
        {
            r.Unsupported.Should().BeTrue();
            r.Succeeded.Should().BeFalse();
            r.WasMock.Should().BeFalse("an unsupported action is not a mock (UX-06)");
            r.Message.Should().Contain(name).And.Contain("docs/porting.md", "the message says what is missing and where a port starts");
        }

        p.Locations.Discover().Should().ContainSingle().Which.Should().Be(new Scanning.LocationSeed("/", "/", LocationKind.Volume, true));
        p.Locations.WslDistributions().Should().BeEmpty();
        p.Locations.DefaultWslDistribution().Should().BeNull();
        p.Locations.WslDefaultUid("Ubuntu").Should().BeNull();
        p.Folders.KnownFolders().Should().BeEmpty();
        p.Folders.PictureFolders().Paths.Should().BeEmpty();
        p.Thumbnails.IsSupported.Should().BeFalse();
        p.Thumbnails.Name.Should().Be(name);
        (await p.Thumbnails.GetAsync("/home/someone/a.png", 96)).Should().BeNull();
        p.Thumbnails.Counts.Should().Be(default(ThumbnailCounts));
        p.ReadReparseTag.Should().BeNull("without a tag reader every reparse entry is a POSIX link");
        p.FindWindowsTerminal().Should().BeNull();
        p.FindVsCode().Should().BeNull();
    }

    [Fact]
    public void Record_mode_records_live_items_and_synthetic_data_gets_the_mock()
    {
        var p = PlatformChoice.Create(PlatformHost.Linux, recordShell: true, detachLaunches: false, windowsAdapter: null);
        var a = p.NewShell().Should().BeOfType<RecordingShellActions>().Subject;
        p.NewShell().Should().NotBeSameAs(a, "each tree or feature has its own recorder, so their logs stay apart");
        a.Start("wsl.exe", ["-d", "Ubuntu", "--cd", "/a b"]).Succeeded.Should().BeTrue();
        a.Log.Should().Equal("start wsl.exe -d Ubuntu --cd \"/a b\"");
        p.NewShell(liveData: false).Should().BeOfType<MockShellActions>();
        p.NewShell(liveData: true).Should().BeOfType<RecordingShellActions>();
    }

    [Fact]
    public void The_windows_factory_is_called_only_for_windows_and_gets_the_mode()
    {
        var calls = 0;
        PlatformServices Fake()
        {
            calls++;
            return PortableServices.For(PlatformHost.Windows) with { HostName = "fake Windows", OsShell = detach => new MockShellActions() };
        }

        PlatformChoice.Create(PlatformHost.Linux, false, true, Fake).HostName.Should().Be("Linux");
        PlatformChoice.Create(PlatformHost.MacOS, false, true, Fake).HostName.Should().Be("macOS");
        calls.Should().Be(0);
        var w = PlatformChoice.Create(PlatformHost.Windows, recordShell: true, detachLaunches: true, Fake);
        calls.Should().Be(1);
        w.HostName.Should().Be("fake Windows");
        w.RecordShell.Should().BeTrue();
        w.DetachLaunches.Should().BeTrue();
    }

    [Theory]
    [InlineData(typeof(FileNotFoundException))]
    [InlineData(typeof(FileLoadException))]
    [InlineData(typeof(TypeLoadException))]
    [InlineData(typeof(BadImageFormatException))]
    [InlineData(typeof(MissingMethodException))]
    [InlineData(typeof(MissingFieldException))]
    public void An_adapter_that_cannot_be_loaded_falls_back_to_the_portable_services_and_says_why(Type failure)
    {
        // PL-2: a missing or mismatched FileScape.Platform.Windows.dll fails when the factory is first compiled and called.
        var reasons = new List<string>();
        PlatformServices Broken() => throw (Exception)Activator.CreateInstance(failure, "FileScape.Platform.Windows could not be loaded")!;
        var p = PlatformChoice.Create(PlatformHost.Windows, recordShell: true, detachLaunches: true, Broken, reasons.Add);
        p.Host.Should().Be(PlatformHost.Windows);
        p.HostName.Should().Be("Windows");
        p.RecordShell.Should().BeTrue("the test mode still applies after the fallback");
        p.DetachLaunches.Should().BeTrue();
        p.OsShell(true).Capabilities.Should().Be(ShellCapabilities.None, "every OS action is then not available here");
        p.OsShell(true).Open(@"C:\a.txt").Unsupported.Should().BeTrue();
        reasons.Should().ContainSingle().Which.Should().Contain(failure.Name).And.Contain("could not be loaded");
        p.AdapterFailure.Should().Be(reasons[0], "the app reads it to stop cleanly on Windows (the stand-in cannot list folders there)");
    }

    [Fact]
    public void Any_other_adapter_failure_is_not_hidden()
    {
        PlatformServices Broken() => throw new InvalidOperationException("a bug in the adapter");
        var reasons = new List<string>();
        var act = () => PlatformChoice.Create(PlatformHost.Windows, false, false, Broken, reasons.Add);
        PlatformChoice.Create(PlatformHost.Linux, false, false, null).AdapterFailure.Should().BeNull("no adapter for the host is not a failure");
        act.Should().Throw<InvalidOperationException>();
        reasons.Should().BeEmpty();
    }

    [PosixFact]
    public async Task On_linux_no_capability_throws_and_the_windows_adapter_is_never_loaded()
    {
        // The shape AppPlatform.Compose uses: the factory is a separate, never-inlined method whose body alone names the
        // adapter, so only calling it would load the adapter's assembly. This covers PlatformChoice and that shape, not
        // the app's composition itself (the app is not loaded here; PlatformBoundaryTests' source scan shows that only
        // AppPlatform.cs names the adapter in the app).
        WindowsFactoryCalls = 0;
        var p = PlatformChoice.Create(PlatformChoice.CurrentHost, recordShell: false, detachLaunches: true, OperatingSystem.IsWindows() ? WindowsServices : null);
        WindowsFactoryCalls.Should().Be(0);
        p.Host.Should().NotBe(PlatformHost.Windows);

        // Every capability, as the app would use it on this host.
        var shell = p.NewShell(liveData: true);
        shell.Capabilities.Should().Be(ShellCapabilities.None, "capabilities agree with the results below");
        (p with { RecordShell = true }).NewShell(liveData: true).Capabilities.Should().Be(ShellCapabilities.None, "record mode says what this OS's shell could do");
        shell.Open(Path.GetTempPath()).Unsupported.Should().BeTrue();
        shell.RevealInExplorer(Path.GetTempPath()).Unsupported.Should().BeTrue();
        shell.Start("/bin/true", []).Unsupported.Should().BeTrue();
        p.Locations.Discover().Should().ContainSingle(l => l.Path == "/" && l.CaseSensitive);
        _ = p.Locations.DefaultWslDistribution();
        WslHome.Resolve("Ubuntu", p.Locations).Should().Be(@"\\wsl.localhost\Ubuntu\home", "no WSL here: the documented fallback");
        _ = p.Folders.KnownFolders();
        _ = p.Folders.PictureFolders();
        (await p.Thumbnails.GetAsync(Path.Combine(Path.GetTempPath(), "missing.png"), 64)).Should().BeNull();
        p.Thumbnails.NoThumbnailClause.Should().Be($"FileScape does not read {p.HostName}'s thumbnails", "the missing piece is FileScape's adapter, not the desktop's thumbnails");
        _ = p.FindWindowsTerminal();
        _ = p.FindVsCode();
        TerminalLaunch.For("/home/someone", p.FindWindowsTerminal()).Should().BeNull("a POSIX folder has no terminal adapter yet (docs/porting.md)");

        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name)
            .Should().NotContain("FileScape.Platform.Windows", "a POSIX host never loads the Windows adapter (no Linux-run test may touch its types)");
    }

    private static int WindowsFactoryCalls;

    /// <summary>As AppPlatform.WindowsServices: the only body that names the adapter, never inlined, called only on Windows.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static PlatformServices WindowsServices()
    {
        WindowsFactoryCalls++;
        return OperatingSystem.IsWindows() ? FileScape.Platform.Windows.WindowsPlatform.Create() : throw new PlatformNotSupportedException();
    }
}
