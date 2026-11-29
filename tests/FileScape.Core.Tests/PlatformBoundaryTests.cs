using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FileScape.Core.Scanning;

namespace FileScape.Core.Tests;

/// <summary>
/// The platform boundary (Milestone C, docs/porting.md): operating-system interop — P/Invoke (<c>DllImport</c>,
/// <c>LibraryImport</c>), COM interop (<c>ComImport</c>) and the Windows registry — lives in the Windows adapter project,
/// not in FileScape.Core or the app's scripts. Two checks, so neither a source spelling nor a compiled form slips through:
/// a scan of the C# sources of Core and <c>app/Scripts</c>, and a reflection pass over the Core assembly for P/Invoke
/// methods and COM interface types.
/// <para>
/// What a change must preserve: the known violations are listed explicitly with the reason each is still there, and the
/// lists only shrink. A listed file or type that no longer has interop fails the test too, so the list is kept exact
/// (remove the entry). A new interop site goes into <c>src/FileScape.Platform.Windows</c> (or a later OS adapter) behind
/// a Core interface, never onto these lists. <c>src/FileScape.Fixtures</c> is a test instrument and is not scanned.
/// </para>
/// </summary>
public class PlatformBoundaryTests
{
    /// <summary>
    /// Source files (repository-relative, '/'-separated) still allowed to hold interop, and why. Shrinks to the files
    /// deferred to phase 2 of Milestone C or owned by another stream.
    /// </summary>
    private static readonly Dictionary<string, string> KnownSourceViolations = new(StringComparer.Ordinal)
    {
        ["src/FileScape.Core/Capture/WindowsImageClipboard.cs"] = "Milestone A owns Capture; moves to FileScape.Platform.Windows in Milestone C phase 2",
        ["app/Scripts/ConsoleLaunch.cs"] = "console/job detection at start-up, called from Main.cs (Milestone A's while phase 1 runs); moves in phase 2",
        ["app/Scripts/Planets/SkyAudio.cs"] = "MMCSS audio thread priority (avrt/winmm); Milestone B owns SkyAudio (documented in docs/porting.md)",
    };

    /// <summary>Core types (top-level, full name) still allowed to declare P/Invoke methods or COM interfaces, and why.</summary>
    private static readonly Dictionary<string, string> KnownCoreInteropTypes = new(StringComparer.Ordinal)
    {
        ["FileScape.Core.Capture.WindowsImageClipboard"] = "Milestone A owns Capture; moves in Milestone C phase 2",
    };

    /// <summary>Interop spellings in source: the attributes and the registry API (SafeHandles is portable and allowed).</summary>
    private static readonly Regex InteropSpelling = new(
        @"\[\s*(?:System\.Runtime\.InteropServices\.)?(?:DllImport|LibraryImport|ComImport)\b|\bMicrosoft\.Win32\b(?!\.SafeHandles)|\bRegistry\.(?:CurrentUser|LocalMachine|ClassesRoot|Users|CurrentConfig)\b|\bRegistryKey\b",
        RegexOptions.Compiled);

    /// <summary>The repository root: the nearest directory above the test assembly that holds FileScape.sln.</summary>
    internal static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "FileScape.sln"))) return d.FullName;
        }

        throw new InvalidOperationException("FileScape.sln not found above " + AppContext.BaseDirectory);
    }

    /// <summary>Repository-relative paths of the C# sources under <paramref name="dir"/> that spell interop (comments ignored).</summary>
    private static IEnumerable<string> FilesWithInterop(string root, string dir)
    {
        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
            if (rel.Split('/').Any(p => p.StartsWith("obj", StringComparison.Ordinal) || p.StartsWith("bin", StringComparison.Ordinal))) continue;
            var code = File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));
            if (code.Any(l => InteropSpelling.IsMatch(l))) yield return rel;
        }
    }

    [Fact]
    public void Only_the_listed_core_and_app_sources_hold_interop()
    {
        var root = RepoRoot();
        var found = FilesWithInterop(root, "src/FileScape.Core").Concat(FilesWithInterop(root, "app/Scripts")).ToHashSet(StringComparer.Ordinal);
        found.Except(KnownSourceViolations.Keys).Should().BeEmpty(
            "operating-system interop belongs in src/FileScape.Platform.Windows behind a Core interface (docs/porting.md), not in Core or app/Scripts");
        KnownSourceViolations.Keys.Except(found).Should().BeEmpty("a listed file no longer holds interop: remove it from the known violations, so the list stays exact");
    }

    [Fact]
    public void Only_the_listed_core_types_declare_pinvoke_or_com()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in typeof(Locations).Assembly.GetTypes())
        {
            var top = t;
            while (top.DeclaringType != null) top = top.DeclaringType;
            var com = t.IsInterface && t.IsDefined(typeof(ComImportAttribute), false);
            var pinvoke = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(m => (m.Attributes & MethodAttributes.PinvokeImpl) != 0);
            if (com || pinvoke) found.Add(top.FullName!);
        }

        found.Except(KnownCoreInteropTypes.Keys).Should().BeEmpty("FileScape.Core declares no P/Invoke or COM interop outside the known list (docs/porting.md)");
        KnownCoreInteropTypes.Keys.Except(found).Should().BeEmpty("a listed type no longer declares interop: remove it from the known list");
    }

    /// <summary>A top-level type declaration in a C# source line (the doc-coverage tool's pattern, simplified).</summary>
    private static readonly Regex TypeDeclaration = new(
        @"^(?:public|internal)\s+(?:(?:static|sealed|abstract|partial|readonly)\s+)*(?:class|record struct|record|struct|enum|interface)\s+(\w+)",
        RegexOptions.Compiled);

    [Fact]
    public void Every_windows_adapter_type_is_marked_windows_only()
    {
        // From the sources, not by reflection: loading FileScape.Platform.Windows on Linux is what PlatformChoiceTests forbid.
        var dir = Path.Combine(RepoRoot(), "src", "FileScape.Platform.Windows");
        var unmarked = new List<string>();
        var count = 0;
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            if (Path.GetRelativePath(dir, f).Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith("obj", StringComparison.Ordinal) || p.StartsWith("bin", StringComparison.Ordinal))) continue;
            var lines = File.ReadAllLines(f);
            for (var i = 0; i < lines.Length; i++)
            {
                if (TypeDeclaration.Match(lines[i]) is not { Success: true } m) continue; // top level only: column 0
                count++;
                var j = i - 1;
                while (j >= 0 && lines[j].TrimStart().StartsWith('[') && !lines[j].Contains("SupportedOSPlatform(\"windows\")", StringComparison.Ordinal)) j--;
                if (j < 0 || !lines[j].Contains("[SupportedOSPlatform(\"windows\")]", StringComparison.Ordinal)) unmarked.Add($"{Path.GetFileName(f)}: {m.Groups[1].Value}");
            }
        }

        count.Should().BeGreaterThan(5, "the adapter's types were found");
        unmarked.Should().BeEmpty("every type in the Windows adapter carries [SupportedOSPlatform(\"windows\")], so CA1416 makes each caller guard it");
    }

    [Fact]
    public void Core_does_not_reference_the_windows_adapter()
    {
        typeof(Locations).Assembly.GetReferencedAssemblies().Select(a => a.Name)
            .Should().NotContain(n => n!.StartsWith("FileScape.Platform", StringComparison.Ordinal), "Core holds the interfaces; adapters depend on Core, never the reverse");
    }

    /// <summary>App scripts that may name the Windows adapter: the composition, and (phase 1 only) Milestone A's files.</summary>
    private static readonly Dictionary<string, string> AdapterNamedIn = new(StringComparer.Ordinal)
    {
        ["app/Scripts/Platform/AppPlatform.cs"] = "the composition point",
        ["app/Scripts/Platform/PhaseOneAliases.cs"] = "phase 1 alias for Main.cs and Main.Screenshot.cs; deleted in phase 2",
        ["app/Scripts/Main.cs"] = "StartScan's shell choice (Milestone A owns Main.cs in phase 1); PlatformServices.NewShell(liveData) in phase 2",
        ["app/Scripts/Main.Screenshot.cs"] = "SetupScreenshots' shell choice (Milestone A's in phase 1); PlatformServices.NewShell() in phase 2",
    };

    /// <summary>A use of the Windows adapter in code: its namespace or one of its public types.</summary>
    private static readonly Regex AdapterName = new(
        @"\bFileScape\.Platform\.Windows\b|\b(?:WindowsShellActions|DesktopShell|ShellThumbnails|WindowsReparse|WindowsLocations|WindowsKnownFolders|WindowsDeveloperTools|WindowsStandardFolders|WindowsThumbnails|WindowsPlatform)\b",
        RegexOptions.Compiled);

    [Fact]
    public void Only_the_composition_names_the_windows_adapter_in_the_app()
    {
        var root = RepoRoot();
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, "app", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            var code = File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));
            if (code.Any(l => AdapterName.IsMatch(l))) found.Add(Path.GetRelativePath(root, f).Replace('\\', '/'));
        }

        found.Except(AdapterNamedIn.Keys).Should().BeEmpty("the app takes OS services from AppPlatform.Services (PlatformServices), never from an adapter type directly");
        AdapterNamedIn.Keys.Except(found).Should().BeEmpty("a listed file no longer names the adapter: remove it from the list");
    }
}
