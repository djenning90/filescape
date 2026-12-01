using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FileScape.Core.Scanning;

namespace FileScape.Core.Tests;

/// <summary>
/// The platform boundary (Milestone C, docs/porting.md): operating-system interop — P/Invoke (<c>DllImport</c>,
/// <c>LibraryImport</c>, <c>extern</c> methods), COM interop (<c>ComImport</c>, source-generated
/// <c>GeneratedComInterface</c>/<c>GeneratedComClass</c>, <c>ComWrappers</c>, <c>Type.GetTypeFromCLSID/ProgID</c>),
/// native libraries (<c>NativeLibrary</c>, <c>delegate* unmanaged</c>) and the Windows registry — lives in the Windows
/// adapter project, not in FileScape.Core or the app's sources. Starting a process, naming a Windows program, and
/// branching on the OS (<c>OperatingSystem.Is…</c>, <c>RuntimeInformation.IsOSPlatform</c>, Godot's <c>OS.GetName</c>)
/// are platform decisions too: each is allowed only in the files listed with a reason.
/// <para>
/// Checks: a scan of every C# source of Core and of the app — everything under <c>app/</c> that the Godot project
/// compiles by default, and the <c>Compile Include</c> items its csproj links from elsewhere (the vendored synth adapter)
/// — read whole (comments removed, so an attribute split over lines, with a target such as <c>method:</c>, or through a
/// <c>using</c> alias is still seen); a reflection pass over the Core assembly for P/Invoke methods and COM types
/// (<c>ComImport</c>, generated COM, <c>ComWrappers</c>); and the adapter assembly's metadata (never loaded) for the
/// assembly-level Windows-only marker. The app's assembly is Godot's and is not loaded by these tests, so for the app
/// the source scan is the only check. It is a scan, not a compiler: a deliberate evasion (reflection, a generated
/// file) can still pass it; it catches the ordinary spellings.
/// </para>
/// <para>
/// What a change must preserve: the known violations are listed explicitly with the reason each is still there, and the
/// lists only shrink. A listed file or type that no longer has the construct fails the test too, so the list is kept
/// exact (remove the entry); the OS-branch list counts the branches per file. A new interop site goes into
/// <c>src/FileScape.Platform.Windows</c> (or a later OS adapter) behind a Core interface, never onto these lists. Only the
/// build folders (<see cref="BuildFolders"/>) are skipped. <c>src/FileScape.Fixtures</c> is a test instrument and is not
/// scanned. Each detection is shown by a test on a planted spelling (<see cref="The_interop_scan_catches_each_spelling"/>
/// and its neighbours).
/// </para>
/// </summary>
public class PlatformBoundaryTests
{
    /// <summary>
    /// Source files (repository-relative, '/'-separated) still allowed to hold interop, and why. Since Milestone C phase 2
    /// nothing in Core or app/Scripts: interop belongs in src/FileScape.Platform.Windows, and a new entry needs a stated
    /// reason.
    /// </summary>
    private static readonly Dictionary<string, string> KnownSourceViolations = new(StringComparer.Ordinal)
    {
        ["external/filescape-synth/godot/SynthPlayer.cs"] = "the vendored synth's Godot adapter (Milestone B, AD-102), compiled into the app by a Compile link: " +
            "MMCSS (avrt) and timer resolution (winmm) for the audio thread, guarded by OperatingSystem.IsWindows(); read-only here, upstream's to port (AD-103)",
    };

    /// <summary>Core types (top-level, full name) still allowed to declare P/Invoke methods or COM interfaces, and why.</summary>
    private static readonly Dictionary<string, string> KnownCoreInteropTypes = new(StringComparer.Ordinal)
    {
    };

    /// <summary>The interop attributes, by the name a source may use for them (with or without <c>Attribute</c>).</summary>
    private const string InteropAttributeNames = "DllImport|LibraryImport|ComImport|GeneratedComInterface|GeneratedComClass";

    /// <summary>
    /// Interop spellings in source with comments and string contents removed: an interop attribute in any position of an
    /// attribute list, on its own line or not, with or without a target (<c>[method: DllImport(…)]</c>); an <c>extern</c>
    /// method (any modifier order; <c>extern alias</c> is not interop); <c>ComWrappers</c> (and its strategy-based
    /// subclass); native-library and unmanaged function-pointer use; COM activation by CLSID/ProgID; and the registry API
    /// (SafeHandles is portable and allowed). <see cref="HasInterop"/> adds the names of <c>using</c> aliases.
    /// </summary>
    private static readonly Regex InteropSpelling = new(
        AttributePattern(InteropAttributeNames)
        + @"|\bextern\s+(?!alias\b)|\w*ComWrappers\b"
        + @"|\bNativeLibrary\.|\bdelegate\s*\*\s*unmanaged\b|\bGetTypeFromCLSID\b|\bGetTypeFromProgID\b"
        + @"|\bMicrosoft\.Win32\b(?!\.SafeHandles)|\bRegistry\.(?:CurrentUser|LocalMachine|ClassesRoot|Users|CurrentConfig)\b|\bRegistryKey\b",
        RegexOptions.Compiled);

    /// <summary>An attribute named one of <paramref name="names"/> ('|'-separated) used in an attribute list: after '[', ',' or a target, before '(', ']' or ','.
    /// Any qualification counts (full, partial such as <c>Marshalling.</c> or <c>InteropServices.</c>, or a namespace alias such as <c>RIS.</c>; review of PD-1).</summary>
    private static string AttributePattern(string names) =>
        @"(?:[\[,]|\b(?:assembly|module|method|type|return|field|param|property|event)\s*:)\s*(?:global::)?(?:\w+(?:::\w+)?\.)*"
        + $"(?:{names})(?:Attribute)?" + @"\s*[\](,]";

    /// <summary>A <c>using</c> alias for an interop attribute (<c>using DI = System.Runtime.InteropServices.DllImportAttribute;</c>): group 1 is the alias.</summary>
    private static readonly Regex InteropAlias = new(
        @"\busing\s+(\w+)\s*=\s*(?:global::)?(?:System\.Runtime\.InteropServices\.(?:Marshalling\.)?)?(?:" + InteropAttributeNames + @")(?:Attribute)?\s*;",
        RegexOptions.Compiled);

    /// <summary>True when <paramref name="source"/> (a whole file) spells interop (see <see cref="InteropSpelling"/>), comments and strings ignored.</summary>
    private static bool HasInterop(string source)
    {
        var code = Strip(source, keepStrings: false);
        if (InteropSpelling.IsMatch(code)) return true;
        var aliases = InteropAlias.Matches(code).Select(m => Regex.Escape(m.Groups[1].Value)).ToList();
        return aliases.Count > 0 && Regex.IsMatch(code, AttributePattern(string.Join('|', aliases)));
    }

    /// <summary>
    /// Sources that name a Windows executable in a string (started by name, or matched against one), and why. These are
    /// portable code that is only reached on Windows, or knowledge of a Windows program; a new one is a porting decision
    /// (docs/porting.md, "External programs"), so it is listed here, and the list stays exact.
    /// </summary>
    private static readonly Dictionary<string, string> KnownWindowsExecutables = new(StringComparer.Ordinal)
    {
        ["src/FileScape.Core/Samples/SampleSky.cs"] = "cmd.exe for mklink when building the sample's Windows links; only reached on Windows",
        ["src/FileScape.Core/Shell/DeveloperActions.cs"] = "the terminal policy names wsl.exe and powershell.exe (Windows' terminals); a POSIX terminal adapter is a port's job",
        ["app/Scripts/Planets/PlanetWorld.RootMark.cs"] = "names the terminal for its label (wt.exe: Windows Terminal)",
        ["app/Scripts/PlanetsProbe.Landmarks.cs"] = "the landmark probe's expected recorded commands (wsl.exe), a Windows journey",
    };

    /// <summary>Windows programs a source might start by name (with or without .exe), for <see cref="WindowsExecutable"/> and <see cref="WindowsProgramStart"/>.</summary>
    private const string WindowsProgramNames =
        "cmd|wt|powershell|pwsh|explorer|wsl|wslpath|rundll32|conhost|notepad|reg|regedit|code|mklink|icacls|attrib|robocopy|xcopy|taskkill|tasklist|schtasks|msiexec|mshta|cscript|wscript|control|netsh|certutil|wmic|bitsadmin";

    /// <summary>A Windows executable's name inside a string literal (<c>"…cmd.exe"</c>).</summary>
    private static readonly Regex WindowsExecutable = new(
        @"""[^""]*\b(?:" + WindowsProgramNames + @")\.(?:exe|cmd)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// A process started with a Windows program named as a literal, with or without .exe: <c>Process.Start("explorer", …)</c>,
    /// <c>new ProcessStartInfo("powershell")</c>, <c>FileName = "cmd"</c>, Godot's <c>OS.Execute("rundll32", …)</c>.
    /// </summary>
    private static readonly Regex WindowsProgramStart = new(
        @"(?:\b(?:Process\.Start|ProcessStartInfo|OS\.(?:ShellOpen|Execute|ExecuteWithPipe|CreateProcess|CreateInstance))\s*\(\s*|\bFileName\s*=\s*)[@$]*""\s*(?:"
        + WindowsProgramNames + @")(?:\.(?:exe|cmd|com))?\s*""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Sources that start a process (any program, by any expression), and why: starting programs is the shell adapter's job.</summary>
    private static readonly Dictionary<string, string> KnownProcessStarts = new(StringComparer.Ordinal)
    {
        ["src/FileScape.Core/Samples/SampleSky.cs"] = "cmd /c mklink /J for the Starter Sky's junction, only on Windows (porting.md: Directory.CreateSymbolicLink is a port's replacement)",
    };

    /// <summary>A process start in code: .NET's Process API or Godot's OS launchers.</summary>
    private static readonly Regex ProcessStart = new(
        @"\bProcess\.Start\s*\(|\bProcessStartInfo\b|\bOS\.(?:ShellOpen|ShellShowInFileManager|Execute|ExecuteWithPipe|CreateProcess|CreateInstance)\s*\(",
        RegexOptions.Compiled);

    /// <summary>
    /// Sources allowed to branch on the operating system, how many branches each has, and why. Each is a path or policy
    /// rule (a path's shape, a thread's apartment) or the composition point, not an interop leak; a new branch at a call
    /// site is the scattered state AD-103 replaced, so it needs an entry (or an adapter) and a reason.
    /// </summary>
    private static readonly Dictionary<string, (int Count, string Reason)> KnownOsBranches = new(StringComparer.Ordinal)
    {
        ["src/FileScape.Core/Platform/PlatformChoice.cs"] = (3, "CurrentHost: the composition point decides the host (Windows, Linux, macOS)"),
        ["src/FileScape.Core/Scanning/Locations.cs"] = (2, "Normalize resolves a drive or UNC path only on Windows; IsBroad's POSIX depth rule (porting.md section 2)"),
        ["src/FileScape.Core/Scanning/WorldExplorer.cs"] = (4, "the required-injection guard on Windows (reparse reader, locations) and path normalisation by host"),
        ["src/FileScape.Core/Capture/ScreenshotWorker.cs"] = (1, "the capture thread is STA on Windows (the image clipboard is COM-backed there)"),
        ["src/FileScape.Core/Samples/SampleSky.cs"] = (1, "the Starter Sky's junction is made with mklink only on Windows"),
        ["app/Scripts/Main.World.cs"] = (2, "a typed or dropped path is normalised by the host's path rules (Locations.Normalize)"),
        ["app/Scripts/ConsoleLaunch.cs"] = (1, "the console wrapper and job exist only on Windows (start-up, before the services)"),
        ["app/Scripts/Platform/AppPlatform.cs"] = (4, "the composition point: the Windows factory and the console probe are reached only on Windows"),
        ["external/filescape-synth/godot/SynthPlayer.cs"] = (2, "the vendored synth adapter's MMCSS calls are Windows-only (see KnownSourceViolations)"),
    };

    /// <summary>An OS branch: <c>OperatingSystem.Is…()</c>, <c>RuntimeInformation.IsOSPlatform(…)</c>, an <c>OSPlatform</c> value, <c>Environment.OSVersion</c>, Godot's <c>OS.GetName()</c> or <c>OS.HasFeature("windows")</c>.</summary>
    private static readonly Regex OsBranch = new(
        @"\bOperatingSystem\.Is\w+\s*\(|\bIsOSPlatform\s*\(|\bOSPlatform\.(?:Windows|Linux|OSX|FreeBSD|Create)\b|\bEnvironment\.OSVersion\b|\bOS\.GetName\s*\(|\bOS\.HasFeature\s*\(\s*""(?:windows|linuxbsd|linux|macos|android|ios|web)""",
        RegexOptions.Compiled);

    /// <summary>Folder names that hold build output, never sources (Windows and WSL builds keep apart: Directory.Build.props; Godot's .godot cache). Exact names only.</summary>
    private static readonly HashSet<string> BuildFolders = new(StringComparer.Ordinal) { "bin", "obj", "bin.win", "obj.win", ".godot" };

    /// <summary>The repository root: the nearest directory above the test assembly that holds FileScape.sln.</summary>
    internal static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "FileScape.sln"))) return d.FullName;
        }

        throw new InvalidOperationException("FileScape.sln not found above " + AppContext.BaseDirectory);
    }

    /// <summary>
    /// Every C# source scanned, repository-relative and '/'-separated: Core's, everything under <c>app/</c> (the Godot
    /// project compiles every .cs below it), and the <c>Compile Include</c> items of <c>app/*.csproj</c> (linked files
    /// outside <c>app/</c>). Build folders (<see cref="BuildFolders"/>) are skipped by exact name.
    /// </summary>
    internal static IReadOnlyList<string> ScannedSources(string root)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var dir in new[] { "src/FileScape.Core", "app" })
        foreach (var f in SourcesUnder(root, dir)) found.Add(f);
        foreach (var f in LinkedAppSources(root)) found.Add(f);
        return found.ToList();
    }

    /// <summary>The .cs files under <paramref name="dir"/>, skipping only build folders.</summary>
    private static IEnumerable<string> SourcesUnder(string root, string dir) =>
        Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(rel => !rel.Split('/').Any(BuildFolders.Contains));

    /// <summary>The files the app's project files add with <c>&lt;Compile Include="…"&gt;</c> (a plain path or a '*' pattern in the file name).</summary>
    private static IEnumerable<string> LinkedAppSources(string root)
    {
        foreach (var proj in Directory.EnumerateFiles(Path.Combine(root, "app"), "*.csproj"))
        foreach (var item in XDocument.Load(proj).Descendants().Where(e => e.Name.LocalName == "Compile"))
        {
            var include = item.Attribute("Include")?.Value;
            if (string.IsNullOrWhiteSpace(include)) continue;
            foreach (var one in include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(proj)!, one.Replace('\\', '/')));
                var dir = Path.GetDirectoryName(full)!;
                var name = Path.GetFileName(full);
                // A recursive glob is not expanded here: refuse it rather than scan nothing (review of PD-1).
                if (one.Contains("**", StringComparison.Ordinal))
                    throw new NotSupportedException($"{Path.GetFileName(proj)} compiles {one}: a '**' glob; list the files or teach this scan to expand it");
                IEnumerable<string> files = name.Contains('*', StringComparison.Ordinal)
                    ? (Directory.Exists(dir) ? Directory.EnumerateFiles(dir, name) : [])
                    : File.Exists(full) ? [full] : throw new FileNotFoundException($"{Path.GetFileName(proj)} compiles {one}, which is not there", full);
                foreach (var f in files) yield return Path.GetRelativePath(root, f).Replace('\\', '/');
            }
        }
    }

    /// <summary>
    /// <paramref name="source"/> with comments blanked (newlines kept) and, unless <paramref name="keepStrings"/>, the
    /// contents of string and character literals blanked too, so a pattern sees code, not prose. Handles regular,
    /// verbatim (<c>@"…"</c>), interpolated and raw (<c>"""…"""</c>) strings and character literals; an interpolation
    /// hole's own strings are read as part of the outer string (good enough for a scan).
    /// </summary>
    internal static string Strip(string source, bool keepStrings)
    {
        var sb = new StringBuilder(source.Length);
        var i = 0;
        void Blank(int from, int to) { for (var k = from; k < to; k++) sb.Append(source[k] == '\n' ? '\n' : ' '); }
        void Literal(int from, int contentFrom, int contentTo, int to)
        {
            sb.Append(source, from, contentFrom - from);
            if (keepStrings) sb.Append(source, contentFrom, contentTo - contentFrom); else Blank(contentFrom, contentTo);
            sb.Append(source, contentTo, to - contentTo);
        }

        while (i < source.Length)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                var end = source.IndexOf('\n', i);
                if (end < 0) end = source.Length;
                Blank(i, end);
                i = end;
            }
            else if (c == '/' && next == '*')
            {
                var end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? source.Length : end + 2;
                Blank(i, end);
                i = end;
            }
            else if (c == '\'')
            {
                var j = i + 1;
                while (j < source.Length && source[j] != '\'' && source[j] != '\n') j += source[j] == '\\' ? 2 : 1;
                var end = Math.Min(j + 1, source.Length);
                Literal(i, i + 1, Math.Min(j, source.Length), end);
                i = end;
            }
            else if (c == '"' || ((c is '@' or '$') && (next == '"' || (next is '@' or '$' && i + 2 < source.Length && source[i + 2] == '"'))))
            {
                var q = source.IndexOf('"', i);
                var verbatim = source.AsSpan(i, q - i).Contains('@');
                var quotes = 0;
                while (q + quotes < source.Length && source[q + quotes] == '"') quotes++;
                int contentFrom, contentTo, end;
                if (quotes >= 3)
                {
                    // A raw string: it ends at the same run of quotes.
                    contentFrom = q + quotes;
                    var close = source.IndexOf(new string('"', quotes), contentFrom, StringComparison.Ordinal);
                    contentTo = close < 0 ? source.Length : close;
                    end = close < 0 ? source.Length : close + quotes;
                }
                else
                {
                    contentFrom = q + 1;
                    var j = contentFrom;
                    while (j < source.Length)
                    {
                        if (verbatim && source[j] == '"' && j + 1 < source.Length && source[j + 1] == '"') { j += 2; continue; }
                        if (!verbatim && source[j] == '\\') { j += 2; continue; }
                        if (source[j] == '"' || (!verbatim && source[j] == '\n')) break;
                        j++;
                    }

                    contentTo = Math.Min(j, source.Length);
                    end = Math.Min(j + 1, source.Length);
                }

                Literal(i, contentFrom, contentTo, end);
                i = end;
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }

        return sb.ToString();
    }

    /// <summary>The scanned sources (repository-relative) whose code matches <paramref name="matches"/>.</summary>
    private static HashSet<string> SourcesWhere(string root, Func<string, bool> matches) =>
        ScannedSources(root).Where(rel => matches(File.ReadAllText(Path.Combine(root, rel)))).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void The_scan_covers_core_the_app_and_its_linked_sources()
    {
        var sources = ScannedSources(RepoRoot());
        sources.Should().Contain("src/FileScape.Core/Platform/PlatformChoice.cs");
        sources.Should().Contain("app/Scripts/Main.cs");
        sources.Should().Contain("external/filescape-synth/godot/SynthPlayer.cs", "app/FileScape.App.csproj compiles it in (a Compile link)");
        sources.Should().NotContain(s => s.Split('/', StringSplitOptions.None).Any(BuildFolders.Contains), "build output is not source");
    }

    [Fact]
    public void Only_the_listed_core_and_app_sources_hold_interop()
    {
        var found = SourcesWhere(RepoRoot(), HasInterop);
        found.Except(KnownSourceViolations.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty(
            "operating-system interop belongs in src/FileScape.Platform.Windows behind a Core interface (docs/porting.md), not in Core or the app's sources");
        KnownSourceViolations.Keys.Except(found).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("a listed file no longer holds interop: remove it from the known violations, so the list stays exact");
    }

    [Fact]
    public void Only_the_listed_core_and_app_sources_name_windows_executables()
    {
        var found = SourcesWhere(RepoRoot(), s => Strip(s, keepStrings: true) is var code && (WindowsExecutable.IsMatch(code) || WindowsProgramStart.IsMatch(code)));
        found.Except(KnownWindowsExecutables.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("starting a Windows program by name is a platform decision: put it behind an adapter or list it with its reason (docs/porting.md)");
        KnownWindowsExecutables.Keys.Except(found).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("a listed file no longer names a Windows executable: remove it from the list");
    }

    [Fact]
    public void Only_the_listed_core_and_app_sources_start_processes()
    {
        var found = SourcesWhere(RepoRoot(), s => ProcessStart.IsMatch(Strip(s, keepStrings: false)));
        found.Except(KnownProcessStarts.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("starting programs is the shell adapter's job (IShellActions.Start), not a call site's (docs/porting.md)");
        KnownProcessStarts.Keys.Except(found).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("a listed file no longer starts a process: remove it from the list");
    }

    [Fact]
    public void Only_the_listed_core_and_app_sources_branch_on_the_os()
    {
        var root = RepoRoot();
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var rel in ScannedSources(root))
        {
            var n = OsBranch.Count(Strip(File.ReadAllText(Path.Combine(root, rel)), keepStrings: true));
            if (n > 0) found[rel] = n;
        }

        found.Keys.Except(KnownOsBranches.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("an OS branch at a call site is the scattered state AD-103 replaced: use PlatformServices, or list the file with its reason");
        foreach (var (file, (count, _)) in KnownOsBranches)
            found.GetValueOrDefault(file).Should().Be(count, $"{file}'s OS branches are counted: a new one needs a reason, a removed one shrinks the list");
    }

    [Theory]
    [InlineData("[DllImport(\"user32.dll\")]", true)]
    [InlineData("[StructLayout(LayoutKind.Sequential), DllImport(\"x\")]", true)]
    [InlineData("[Guid(\"0000\"), ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]", true)]
    [InlineData("[System.Runtime.InteropServices.LibraryImportAttribute(\"x\")]", true)]
    [InlineData("[Marshalling.GeneratedComInterface]", true)]
    [InlineData("[InteropServices.LibraryImport(\"x\")]", true)]
    [InlineData("using RIS = System.Runtime.InteropServices;\n[RIS.LibraryImport(\"x\")]", true)]
    [InlineData("var h = NativeLibrary.Load(\"libc\");", true)]
    [InlineData("delegate* unmanaged<int, void> f;", true)]
    [InlineData("var t = Type.GetTypeFromCLSID(id);", true)]
    [InlineData("using var k = Registry.CurrentUser.OpenSubKey(\"x\");", true)]
    [InlineData("using Microsoft.Win32.SafeHandles;", false)]
    [InlineData("var comImportant = list[0], x = 1;", false)]
    // PD-1: spellings the line-by-line scan missed.
    [InlineData("[\n    DllImport(\"user32.dll\")\n]\nstatic extern int F();", true)]
    [InlineData("[\n    DllImport(\"user32.dll\")]", true)]
    [InlineData("[method: DllImport(\"user32.dll\")]", true)]
    [InlineData("[return: MarshalAs(UnmanagedType.Bool), method: LibraryImport(\"x\")]", true)]
    [InlineData("using DI = System.Runtime.InteropServices.DllImportAttribute;\nclass N { [DI(\"user32.dll\")] static int F() => 0; }", true)]
    [InlineData("[GeneratedComInterface, Guid(\"0000\")] partial interface IThing { }", true)]
    [InlineData("[System.Runtime.InteropServices.Marshalling.GeneratedComClass] partial class Thing { }", true)]
    [InlineData("var cw = new StrategyBasedComWrappers();", true)]
    [InlineData("private static extern int GetTickCount();", true)]
    [InlineData("internal extern static int GetTickCount();", true)]
    [InlineData("public static unsafe extern int F(int* p);", true)]
    [InlineData("extern alias Old;", false)]
    [InlineData("// [DllImport(\"user32.dll\")] static extern int F();", false)]
    [InlineData("/* [DllImport(\"user32.dll\")]\n static extern int F(); */", false)]
    [InlineData("var s = \"[DllImport(x)] static extern\";", false)]
    [InlineData("var s = @\"[ComImport] \"\" extern int\";", false)]
    [InlineData("var s = \"\"\"\n[DllImport(\"x\")] static extern int F();\n\"\"\";", false)]
    [InlineData("var c = '\"'; [DllImport(\"x\")] static extern int F();", true)]
    public void The_interop_scan_catches_each_spelling(string source, bool interop) => HasInterop(source).Should().Be(interop, source);

    [Theory]
    [InlineData("Process.Start(\"explorer\", \"/select,\" + path);", true)]
    [InlineData("Process.Start(\"explorer.exe\");", true)]
    [InlineData("var p = new ProcessStartInfo(\"powershell\") { UseShellExecute = false };", true)]
    [InlineData("var p = new System.Diagnostics.ProcessStartInfo(\"pwsh\");", true)]
    [InlineData("var p = new ProcessStartInfo { FileName = \"cmd\" };", true)]
    [InlineData("OS.Execute(\"rundll32\", args);", true)]
    [InlineData("OS.CreateProcess(\"reg\", args);", true)]
    [InlineData("OS.ShellOpen(\"wt\");", true)]
    [InlineData("var x = \"C:\\\\Windows\\\\System32\\\\cmd.exe\";", true)]
    [InlineData("Process.Start(\"mklink\");", true)]
    [InlineData("Process.Start(\"xdg-open\", path);", false)]
    [InlineData("var label = \"Open with explorer\";", false)]
    public void The_windows_program_scan_catches_each_spelling(string line, bool windows)
    {
        var code = Strip(line, keepStrings: true);
        (WindowsExecutable.IsMatch(code) || WindowsProgramStart.IsMatch(code)).Should().Be(windows, line);
    }

    [Theory]
    [InlineData("Process.Start(program, args);", true)]
    [InlineData("var psi = new ProcessStartInfo(file);", true)]
    [InlineData("OS.ShellOpen(url);", true)]
    [InlineData("OS.Execute(path, args, output);", true)]
    [InlineData("OS.CreateProcess(path, args);", true)]
    [InlineData("// Process.Start(x)", false)]
    [InlineData("var s = \"Process.Start(x)\";", false)]
    public void The_process_start_scan_catches_each_spelling(string line, bool start) => ProcessStart.IsMatch(Strip(line, keepStrings: false)).Should().Be(start, line);

    [Theory]
    [InlineData("if (OperatingSystem.IsWindows()) x();", 1)]
    [InlineData("if (!OperatingSystem.IsLinux() && OperatingSystem.IsMacOS()) x();", 2)]
    [InlineData("if (OperatingSystem.IsWindowsVersionAtLeast(10)) x();", 1)]
    [InlineData("if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) x();", 2)]
    [InlineData("if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux)) x();", 2)]
    [InlineData("if (Environment.OSVersion.Platform == PlatformID.Win32NT) x();", 1)]
    [InlineData("if (OS.GetName() == \"Windows\") x();", 1)]
    [InlineData("if (OS.HasFeature(\"windows\")) x();", 1)]
    [InlineData("if (OS.HasFeature(\"editor\")) x();", 0)]
    [InlineData("// if (OperatingSystem.IsWindows()) x();", 0)]
    public void The_os_branch_scan_counts_each_spelling(string line, int branches) => OsBranch.Count(Strip(line, keepStrings: true)).Should().Be(branches, line);

    [Fact]
    public void Only_the_listed_core_types_declare_pinvoke_or_com()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in typeof(Locations).Assembly.GetTypes())
        {
            var top = t;
            while (top.DeclaringType != null) top = top.DeclaringType;
            var com = t.IsDefined(typeof(ComImportAttribute), false) // interfaces and coclasses
                || t.GetCustomAttributesData().Any(a => a.AttributeType.FullName is GeneratedComInterface or GeneratedComClass) // source-generated COM
                || DerivesFrom(t, "System.Runtime.InteropServices.ComWrappers");
            var pinvoke = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(m => (m.Attributes & MethodAttributes.PinvokeImpl) != 0);
            if (com || pinvoke) found.Add(top.FullName!);
        }

        found.Except(KnownCoreInteropTypes.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("FileScape.Core declares no P/Invoke or COM interop outside the known list (docs/porting.md)");
        KnownCoreInteropTypes.Keys.Except(found).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("a listed type no longer declares interop: remove it from the known list");
    }

    /// <summary>True when <paramref name="t"/> derives from the type named <paramref name="fullName"/> (by name: no platform-annotated type is touched).</summary>
    private static bool DerivesFrom(Type t, string fullName)
    {
        for (var b = t.BaseType; b != null; b = b.BaseType) if (b.FullName == fullName) return true;
        return false;
    }

    /// <summary>The source generators' COM markers (System.Runtime.InteropServices.Marshalling), by name.</summary>
    private const string GeneratedComInterface = "System.Runtime.InteropServices.Marshalling.GeneratedComInterfaceAttribute",
        GeneratedComClass = "System.Runtime.InteropServices.Marshalling.GeneratedComClassAttribute";

    [Fact]
    public void The_windows_adapter_assembly_is_marked_windows_only()
    {
        // PD-4: one assembly-level [SupportedOSPlatform("windows")] covers every type, however it is declared, so CA1416
        // makes each caller guard it. Read from the built assembly's metadata, never loaded: loading
        // FileScape.Platform.Windows in a Linux test process is what PlatformChoiceTests forbid.
        var path = Path.Combine(AppContext.BaseDirectory, "FileScape.Platform.Windows.dll");
        File.Exists(path).Should().BeTrue("the tests reference the adapter, so its build sits beside them");
        AssemblyPlatforms(path).Should().Contain("windows", "the adapter assembly carries [assembly: SupportedOSPlatform(\"windows\")] (src/FileScape.Platform.Windows/AssemblyAttributes.cs)");
        // Off Windows no test loads the adapter (PlatformChoiceTests), so this read must not have either; on Windows the
        // Windows-only tests in the same process load it on purpose.
        if (!OperatingSystem.IsWindows())
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).Should().NotContain("FileScape.Platform.Windows",
                "reading metadata does not load the assembly");
    }

    /// <summary>The platform names of the assembly-level SupportedOSPlatform attributes in the file at <paramref name="path"/>, read from its metadata without loading it.</summary>
    private static List<string> AssemblyPlatforms(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        var found = new List<string>();
        foreach (var h in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attr = md.GetCustomAttribute(h);
            if (attr.Constructor.Kind != System.Reflection.Metadata.HandleKind.MemberReference) continue;
            var ctor = md.GetMemberReference((System.Reflection.Metadata.MemberReferenceHandle)attr.Constructor);
            if (ctor.Parent.Kind != System.Reflection.Metadata.HandleKind.TypeReference) continue;
            var type = md.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)ctor.Parent);
            if (md.GetString(type.Namespace) != "System.Runtime.Versioning" || md.GetString(type.Name) != "SupportedOSPlatformAttribute") continue;
            var blob = md.GetBlobReader(attr.Value);
            if (blob.ReadUInt16() != 1) continue; // the custom attribute blob's prolog (ECMA-335 II.23.3)
            if (blob.ReadSerializedString() is { } platform) found.Add(platform);
        }

        return found;
    }

    [Fact]
    public void Core_does_not_reference_the_windows_adapter()
    {
        typeof(Locations).Assembly.GetReferencedAssemblies().Select(a => a.Name)
            .Should().NotContain(n => n!.StartsWith("FileScape.Platform", StringComparison.Ordinal), "Core holds the interfaces; adapters depend on Core, never the reverse");
    }

    /// <summary>App sources that may name the Windows adapter: the composition only (since Milestone C phase 2).</summary>
    private static readonly Dictionary<string, string> AdapterNamedIn = new(StringComparer.Ordinal)
    {
        ["app/Scripts/Platform/AppPlatform.cs"] = "the composition point",
    };

    /// <summary>A use of the Windows adapter in code: its namespace or one of its public types.</summary>
    private static readonly Regex AdapterName = new(
        @"\bFileScape\.Platform\.Windows\b|\b(?:WindowsShellActions|DesktopShell|ShellThumbnails|WindowsReparse|WindowsLocations|WindowsKnownFolders|WindowsDeveloperTools|WindowsStandardFolders|WindowsThumbnails|WindowsPlatform|WindowsImageClipboard|WindowsConsole)\b",
        RegexOptions.Compiled);

    [Fact]
    public void Only_the_composition_names_the_windows_adapter_in_the_app()
    {
        var root = RepoRoot();
        var found = ScannedSources(root).Where(rel => !rel.StartsWith("src/", StringComparison.Ordinal))
            .Where(rel => AdapterName.IsMatch(Strip(File.ReadAllText(Path.Combine(root, rel)), keepStrings: true)))
            .ToHashSet(StringComparer.Ordinal);

        found.Except(AdapterNamedIn.Keys).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("the app takes OS services from AppPlatform.Services (PlatformServices), never from an adapter type directly");
        AdapterNamedIn.Keys.Except(found).Order(StringComparer.Ordinal).ToList().Should().BeEmpty("a listed file no longer names the adapter: remove it from the list");
    }
}
