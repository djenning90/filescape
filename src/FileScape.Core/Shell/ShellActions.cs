using System.ComponentModel;

namespace FileScape.Core.Shell;

/// <summary>The outcome of a shell action. A mock action is never reported as a real OS action (UX-06).</summary>
public sealed record ShellResult(bool Succeeded, bool WasMock, string Message);

/// <summary>Deliberate user-initiated actions on a path. Nothing in FileScape calls these automatically (FILE-02).</summary>
public interface IShellActions
{
    /// <summary>Opens the item with Windows: a file with its default verb (its association), a folder with the explicit "open" verb (<see cref="ShellVerbs"/>).</summary>
    ShellResult Open(string path);

    /// <summary>Opens the folder that contains the item in File Explorer, with the item selected (a link: the link itself; PLANET-138).</summary>
    ShellResult RevealInExplorer(string path);

    /// <summary>Starts an installed program with separate arguments (an editor, DEV-03), detached from FileScape's console.</summary>
    ShellResult Start(string program, IReadOnlyList<string> args);
}

/// <summary>Used with synthetic data. It only describes what would have happened.</summary>
public sealed class MockShellActions : IShellActions
{
    public ShellResult Open(string path) =>
        new(false, true, $"MOCK — synthetic data has no real file to open ({path}).");

    public ShellResult RevealInExplorer(string path) =>
        new(false, true, $"MOCK — synthetic data has no real location ({path}).");

    public ShellResult Start(string program, IReadOnlyList<string> args) =>
        new(false, true, $"MOCK — would start {program} {string.Join(' ', args)}");
}

/// <summary>
/// Test instrument (<c>--test-shell=record</c>): records what would be opened, revealed or started and launches nothing,
/// so a journey can open a real file deliberately without starting another program on the desktop.
/// </summary>
public sealed class RecordingShellActions : IShellActions
{
    private readonly List<string> _log = [];

    public IReadOnlyList<string> Log => _log;

    /// <summary>
    /// A Win32 error code the next <see cref="Open"/> fails with, as Windows would (then cleared): how a probe checks
    /// that a refused open is reported (PLANET-43). The failure is logged as <c>open-failed</c>; nothing is launched.
    /// </summary>
    public int? FailNextOpenWith { get; set; }

    public ShellResult Open(string path)
    {
        if (FailNextOpenWith is { } code)
        {
            FailNextOpenWith = null;
            _log.Add("open-failed " + path);
            return new(false, false, "TEST — " + ShellErrors.OpenFailed(path, code, new Win32Exception(code).Message));
        }

        _log.Add("open " + path);
        return new(true, false, $"TEST — would open {path} with its default program (nothing was started).");
    }

    public ShellResult RevealInExplorer(string path)
    {
        _log.Add("reveal " + path);
        return new(true, false, $"TEST — would show {path} in File Explorer (nothing was started).");
    }

    public ShellResult Start(string program, IReadOnlyList<string> args)
    {
        _log.Add($"start {program} {WindowsCommandLine.Join(args)}".TrimEnd()); // with its arguments, so a probe can check where a terminal would start
        return new(true, false, $"TEST — would start {program} {string.Join(' ', args)}");
    }
}

/// <summary>
/// What to tell the user when Windows refuses to open something (PLANET-43, DJ 2026-11-16: "If an open fails, tell me
/// what happened"): the item's name, the likely reason in plain words for the common errors, and Windows' own text and
/// code for the record. Pure, so the wording is tested.
/// </summary>
public static class ShellErrors
{
    // Win32 error codes (winerror.h), fixed by Windows.
    private const int FileNotFound = 2, PathNotFound = 3, AccessDenied = 5, NoAssociation = 1155, Cancelled = 1223;

    /// <summary>"Could not open Lantern.sln: no app is set to open .sln files on this PC. (Windows: … error 1155)".</summary>
    public static string OpenFailed(string path, int code, string windowsText)
    {
        // Split by hand: Windows paths are named the same on any OS these tests run on ('\\' and '/').
        var trimmed = path.TrimEnd('\\', '/');
        var name = trimmed[(trimmed.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name.Length == 0) name = path;
        var ext = Path.GetExtension(name);
        var why = code switch
        {
            NoAssociation => ext.Length > 0
                ? $"no app is set to open {ext.ToLowerInvariant()} files on this PC (choose one in Windows: right-click the file, Open with)"
                : "no app is set to open this kind of item on this PC",
            FileNotFound or PathNotFound => "it is no longer there (moved, renamed or deleted since FileScape listed it)",
            AccessDenied => "Windows denied access to it",
            Cancelled => "the open was cancelled",
            _ => "Windows refused",
        };
        return $"Could not open {name}: {why}. (Windows: {windowsText.TrimEnd('.')}; error {code}.)";
    }
}

/// <summary>
/// The verb each shell call asks Windows for (PLANET-191, AD-98). A verb-less ShellExecute runs the item's default verb,
/// and what that is depends on the machine: on the desktop owner's PC <c>HKCR\Directory\shell</c> has the default
/// <c>none</c> with <c>cmd</c> ("Open command window here") listed first, so a verb-less open of a folder may start a
/// terminal there instead of File Explorer (2026-11-21, the report of a terminal at <c>\\wsl.localhost\Ubuntu-24.04\boot</c>).
/// So a folder (a drive, a share, a WSL folder, a <c>shell:</c> name) is opened with the explicit <see cref="Open"/> verb,
/// which every folder class registers as "show it in the file manager"; a program is started with <see cref="Open"/>.
/// A file and a web address keep their own default verb on purpose: what opens a document is the person's choice of app
/// (a picture's default may be "edit" or "play"), and an explicit "open" fails for a type that registers only another verb.
/// Pure, so the choice per kind is tested (<c>FileActionTests</c>); <c>FileScape.Platform.Windows.WindowsShellActions</c> calls it.
/// </summary>
public static class ShellVerbs
{
    /// <summary>The shell's "open" verb: a folder in the file manager, a program run.</summary>
    public const string Open = "open";

    /// <summary>
    /// The verb for opening <paramref name="path"/>: <see cref="Open"/> for a folder (<paramref name="isFolder"/>: it is
    /// a directory now) and for a <c>shell:</c> name; null (the item's own default) for a file or a web or mail address.
    /// </summary>
    public static string? ForOpen(string path, bool isFolder)
    {
        if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return Open;
        if (Uri.TryCreate(path, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto") return null;
        return isFolder ? Open : null;
    }

    /// <summary>The verb for starting a program with arguments (an editor, a terminal): always <see cref="Open"/>.</summary>
    public static string ForStart() => Open;
}

/// <summary>Classifies paths that would run code if opened, so the UI can ask for confirmation first (FILE-03).</summary>
public static class LaunchRisk
{
    private static readonly HashSet<string> Executable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".msi", ".msp", ".msc", ".scr", ".pif", ".cpl", ".hta", ".lnk", ".url", ".reg", ".jar", ".appref-ms",
        ".application", ".gadget", ".inf", ".sct", ".scf", ".appx", ".msix", ".appinstaller",
    };

    /// <summary>
    /// True for extensions Windows runs (or installs, or follows like a shortcut) when opened. Trailing dots and spaces
    /// are trimmed first because Windows ignores them, so "setup.exe." is still an executable.
    /// </summary>
    public static bool RunsCode(string path) => Executable.Contains(Path.GetExtension(path.TrimEnd('.', ' ')));
}
