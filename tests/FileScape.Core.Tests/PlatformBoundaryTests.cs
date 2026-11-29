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
        ["src/FileScape.Core/Scanning/Reparse.cs"] = "ReadTag (FindFirstFileExW): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Scanning/Locations.cs"] = "WSL discovery (registry): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Shell/ShellActions.cs"] = "WindowsShellActions (shell32/user32/ole32): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Shell/DesktopShell.cs"] = "Explorer COM (PLANET-89): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Shell/ShellThumbnails.cs"] = "IShellItemImageFactory and gdi32: moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Shell/DeveloperActions.cs"] = "WslHome.DefaultUid (registry): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Planets/MediaWorld.cs"] = "PictureLibraries.FromSystem (SHGetKnownFolderPath): moves to FileScape.Platform.Windows",
        ["src/FileScape.Core/Capture/WindowsImageClipboard.cs"] = "Milestone A owns Capture; moves in Milestone C phase 2",
        ["app/Scripts/Main.Projects.cs"] = "Downloads known folder (SHGetKnownFolderPath): moves to FileScape.Platform.Windows",
        ["app/Scripts/ConsoleLaunch.cs"] = "console/job detection at start-up; called from Main.cs, moves in Milestone C phase 2",
        ["app/Scripts/Planets/SkyAudio.cs"] = "MMCSS audio thread priority (avrt/winmm); Milestone B owns SkyAudio",
    };

    /// <summary>Core types (top-level, full name) still allowed to declare P/Invoke methods or COM interfaces, and why.</summary>
    private static readonly Dictionary<string, string> KnownCoreInteropTypes = new(StringComparer.Ordinal)
    {
        ["FileScape.Core.Scanning.Reparse"] = "ReadTag: moves to FileScape.Platform.Windows",
        ["FileScape.Core.Shell.WindowsShellActions"] = "moves to FileScape.Platform.Windows",
        ["FileScape.Core.Shell.DesktopShell"] = "moves to FileScape.Platform.Windows",
        ["FileScape.Core.Shell.ShellThumbnails"] = "moves to FileScape.Platform.Windows",
        ["FileScape.Core.Planets.PictureLibraries"] = "FromSystem: moves to FileScape.Platform.Windows",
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
}
