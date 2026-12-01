using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileScape.Core.Shell;

namespace FileScape.Platform.Windows;

/// <summary>
/// Windows implementation built on ShellExecuteExW and the shell: the real actions behind Open, Show in Explorer and the
/// editor launches (DEV-03). Every call is synchronous and reports Windows' own error text rather than a shell dialog.
/// <para>
/// <see cref="OutsideJob"/> (PLANET-89, AD-76): when FileScape runs in a job object (under FileScape.console.exe), what
/// it starts for the person is started by the desktop's Explorer instead (<see cref="DesktopShell"/>), so it is not in
/// the job: the console wrapper waits for every process in its job and kills them on Ctrl+C. Explorer reports no
/// errors back, so then only "it is no longer there" is checked first; anything else Windows shows itself (its own
/// "How do you want to open this file?" for a type with no app). Show in Explorer never starts a child with
/// FileScape's handles (SHOpenFolderAndSelectItems asks the running shell).
/// </para>
/// <para>
/// COM apartment (PL-1): every action first asks for a single-threaded apartment on the calling thread
/// (<see cref="EnsureSingleThreadedApartment"/>), before anything COM-backed runs, the desktop-shell route included: the
/// first COM activation on a thread without an apartment would otherwise make the CLR join the multithreaded one, and
/// ShellExecuteEx, SHOpenFolderAndSelectItems and DesktopShell expect STA. If the thread is already in the
/// multithreaded apartment (RPC_E_CHANGED_MODE) the action still runs, and that is logged once per process.
/// Preserve: the apartment request precedes every shell call on every route; the log line is written at most once.
/// </para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsShellActions : IShellActions
{
    /// <summary>Start what the person opens through the desktop shell, outside FileScape's job (set when FileScape runs in one).</summary>
    public bool OutsideJob { get; init; }

    /// <summary>Where a diagnostic line goes (the app's log); null drops it.</summary>
    public Action<string>? Log { get; init; }

    /// <summary>
    /// Open, reveal with the item selected, and start, in File Explorer's name; nothing off Windows, where every action
    /// below answers Unsupported (the app composes this shell only on Windows, through AppPlatform; the guard keeps the
    /// type honest if it is ever built elsewhere).
    /// </summary>
    public ShellCapabilities Capabilities => OperatingSystem.IsWindows() ? ShellCapabilities.Windows : ShellCapabilities.None;

    /// <summary>"shell:" names (This PC) are not files: the existence check does not apply to them.</summary>
    private static bool IsShellName(string path) => path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);

    public ShellResult Open(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new ShellResult(false, false, "Opening files requires Windows.") { Unsupported = true };
        }

        EnsureSingleThreadedApartment();
        // PLANET-191: a folder is opened with the explicit "open" verb, never the machine's default (which may be a terminal).
        var verb = ShellVerbs.ForOpen(path, !IsShellName(path) && Directory.Exists(path));
        if (OutsideJob)
        {
            if (!IsShellName(path) && !File.Exists(path) && !Directory.Exists(path))
                return new ShellResult(false, false, ShellErrors.OpenFailed(path, FileNotFoundCode, new Win32Exception(FileNotFoundCode).Message));
            LetTheViewerComeForward();
            if (DesktopShell.TryShellExecute(path, null, null, verb ?? "", out _)) return new ShellResult(true, false, $"Opened with Windows: {path}");
            // No desktop shell to ask (no Explorer, another shell): open directly, as outside a job.
        }

        // Calls COM-backed shell code. Godot's main thread is a GUI thread with a message loop. NOASYNC makes the
        // call complete before returning, so errors can be reported. FLAG_NO_UI suppresses the shell's own error
        // dialog, so FileScape can show the error instead.
        var info = new ShellExecuteInfo
        {
            cbSize = Marshal.SizeOf<ShellExecuteInfo>(),
            fMask = SeeMaskNoAsync | SeeMaskFlagNoUi,
            lpVerb = verb,
            lpFile = path,
            nShow = SwShowNormal,
        };
        LetTheViewerComeForward();
        if (ShellExecuteExW(ref info))
        {
            return new ShellResult(true, false, $"Opened with Windows: {path}");
        }

        var error = Marshal.GetLastWin32Error();
        return new ShellResult(false, false, ShellErrors.OpenFailed(path, error, new Win32Exception(error).Message));
    }

    /// <summary>
    /// ShellExecuteEx, not Process.Start with inherited handles: the editor must not hold FileScape's console or pipes
    /// (a child holding them keeps a waiting launcher open after FileScape closes, SHUT-01).
    /// </summary>
    public ShellResult Start(string program, IReadOnlyList<string> args)
    {
        if (!OperatingSystem.IsWindows()) return new ShellResult(false, false, "Starting programs requires Windows.") { Unsupported = true };
        EnsureSingleThreadedApartment();
        if (OutsideJob && DesktopShell.TryShellExecute(program, WindowsCommandLine.Join(args), null, ShellVerbs.ForStart(), out _))
            return new ShellResult(true, false, $"Started {Path.GetFileName(program)} {WindowsCommandLine.Join(args)}");
        var info = new ShellExecuteInfo
        {
            cbSize = Marshal.SizeOf<ShellExecuteInfo>(),
            fMask = SeeMaskNoAsync | SeeMaskFlagNoUi,
            lpVerb = ShellVerbs.ForStart(), // PLANET-191: explicit, as for folders
            lpFile = program,
            lpParameters = WindowsCommandLine.Join(args),
            nShow = SwShowNormal,
        };
        if (ShellExecuteExW(ref info)) return new ShellResult(true, false, $"Started {Path.GetFileName(program)} {info.lpParameters}");
        var error = Marshal.GetLastWin32Error();
        return new ShellResult(false, false, $"Could not start {Path.GetFileName(program)} (error {error}: {new Win32Exception(error).Message}).");
    }

    public ShellResult RevealInExplorer(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new ShellResult(false, false, "Explorer requires Windows.") { Unsupported = true };
        }

        // Before 2026-11-19 this was Process.Start("explorer.exe /select,...") with UseShellExecute = false: a child that
        // inherited FileScape's handles and, under the console wrapper, joined its job (PLANET-89). From 2026-11-19 to
        // 2026-11-20 a job sent "explorer /select" through the desktop shell first; that route cannot report a missing
        // item and did not select a WSL distribution in Linux (tools/os-file-actions-probe.ps1). SHOpenFolderAndSelectItems
        // asks the running shell and starts no process of FileScape's (the probe checks FileScape's children after every
        // step), so it is the route in and out of a job; the desktop shell is only the fallback.
        if (!IsShellName(path) && !ItselfExists(path))
            return new ShellResult(false, false, $"Could not show {path} in File Explorer: it is no longer there (moved, renamed or deleted since FileScape listed it).");
        EnsureSingleThreadedApartment();
        var hr = SHParseDisplayName(path, IntPtr.Zero, out var pidl, 0, out _);
        if (hr != 0)
        {
            if (OutsideJob && DesktopShell.TryShellExecute("explorer.exe", $"/select,\"{path}\"", null, ShellVerbs.ForStart(), out _))
                return new ShellResult(true, false, $"Explorer asked (through the desktop shell) to show: {path}");
            var code = hr & 0xFFFF;
            var why = code is FileNotFoundCode or PathNotFoundCode ? "it is no longer there (moved, renamed or deleted since FileScape listed it)" : "Windows refused";
            return new ShellResult(false, false, $"Could not show {path} in File Explorer: {why}. (Windows: {new Win32Exception(code).Message.TrimEnd('.')}; HRESULT 0x{hr:X8}.)");
        }

        // PLANET-138 (2026-11-20, DJ: "Open on a folder and Show in Explorer appeared to do the same thing"): the item is
        // named as the one child of its parent's ID list, so File Explorer opens the parent with the item selected; for
        // a drive the parent is This PC, for \\wsl.localhost\Ubuntu it is Linux, for a share its server. (The documented
        // cidl-0 form did the same for ordinary folders, measured on the base build; the explicit form also says when
        // nothing contains the item. What made the two actions look alike was mostly their labels: SelectionActions.)
        var parent = ILClone(pidl);
        try
        {
            if (parent == IntPtr.Zero || !ILRemoveLastID(parent))
                return new ShellResult(false, false, $"Could not show {path} in File Explorer: nothing in File Explorer contains it.");
            var child = ILFindLastID(pidl);
            var children = new[] { child };
            LetTheViewerComeForward();
            hr = SHOpenFolderAndSelectItems(parent, 1, children, 0);
            return hr == 0
                ? new ShellResult(true, false, $"Explorer asked to show: {path}")
                : new ShellResult(false, false, $"Could not show {path} in File Explorer (HRESULT 0x{hr:X8}: {new Win32Exception(hr & 0xFFFF).Message.TrimEnd('.')}).");
        }
        finally
        {
            if (parent != IntPtr.Zero) Marshal.FreeCoTaskMem(parent);
            Marshal.FreeCoTaskMem(pidl);
        }
    }

    /// <summary>
    /// Whether the item itself is there — a link or junction counts even when its target is gone (its attributes are the
    /// link's own; File.Exists and Directory.Exists would follow it). Show in folder selects the link, not the target.
    /// </summary>
    private static bool ItselfExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return e is UnauthorizedAccessException; // denied: it is there, Windows only refuses to say more
        }
    }

    /// <summary>
    /// Asks for a single-threaded COM apartment on this thread (see the class summary). S_OK and S_FALSE (already STA)
    /// are the normal answers; RPC_E_CHANGED_MODE means the thread is in the multithreaded apartment already, which the
    /// shell does not expect: that is logged once per process, not on every action.
    /// </summary>
    private void EnsureSingleThreadedApartment()
    {
        var hr = CoInitializeEx(IntPtr.Zero, CoinitApartmentThreaded | CoinitDisableOle1Dde);
        // The once-per-process flag is spent only by a shell that can log (review of PL-1).
        if (hr == RpcEChangedMode && Log != null && Interlocked.Exchange(ref _apartmentReported, 1) == 0)
            Log($"[shell] this thread is in COM's multithreaded apartment (CoInitializeEx: RPC_E_CHANGED_MODE 0x{hr:X8}); shell actions run anyway, but shell extensions expect a single-threaded one");
    }

    /// <summary>1 once the RPC_E_CHANGED_MODE line has been logged (once per process, whichever shell instance saw it).</summary>
    private static int _apartmentReported;

    /// <summary>CoInitializeEx's answer when the thread already has the other apartment model (winerror.h).</summary>
    private const int RpcEChangedMode = unchecked((int)0x80010106);

    /// <summary>Win32 ERROR_FILE_NOT_FOUND and ERROR_PATH_NOT_FOUND (winerror.h).</summary>
    private const int FileNotFoundCode = 2, PathNotFoundCode = 3;

    /// <summary>
    /// PLANET-52: lets the app that opens the file take the foreground, so it comes forward instead of only flashing on
    /// the taskbar (an app that was already running, such as an editor receiving the file, is otherwise refused by
    /// Windows' foreground lock). Only when FileScape itself is the foreground app, which it is when a person has just
    /// pressed Enter or clicked Open: FileScape passes on its own right and never takes the foreground from anyone else.
    /// The right lasts until the next input (AllowSetForegroundWindow, ASFW_ANY); Alt+Tab returns to FileScape as usual.
    /// </summary>
    private static void LetTheViewerComeForward()
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return;
            _ = GetWindowThreadProcessId(fg, out var pid);
            if (pid != (uint)Environment.ProcessId) return;
            if (AllowSetForegroundWindow(AsfwAny)) ViewerAllowedForward++;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // Not Windows' user32 (never on Windows): opening goes on without it.
        }
    }

    /// <summary>Opens for which FileScape was the foreground app and passed on its right to come forward (diagnostics, logged by the app).</summary>
    public static int ViewerAllowedForward { get; private set; }

    // Win32 values (shellapi.h, winuser.h, objbase.h), fixed by Windows.
    private const uint AsfwAny = 0xFFFFFFFF;
    private const uint SeeMaskNoAsync = 0x00000100;
    private const uint SeeMaskFlagNoUi = 0x00000400;
    private const int SwShowNormal = 1;
    private const uint CoinitApartmentThreaded = 0x2;
    private const uint CoinitDisableOle1Dde = 0x4;

    /// <summary>SHELLEXECUTEINFOW, field for field for P/Invoke (<c>hIconOrMonitor</c> is the DUMMYUNIONNAME union).</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIconOrMonitor;
        public IntPtr hProcess;
    }

#pragma warning disable SYSLIB1054 // DllImport keeps the struct marshalling simple; nothing here is on a hot path
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellExecuteExW(ref ShellExecuteInfo info);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint count, IntPtr[] children, uint flags);

    /// <summary>A copy of an ID list (freed with CoTaskMemFree).</summary>
    [DllImport("shell32.dll")]
    private static extern IntPtr ILClone(IntPtr pidl);

    /// <summary>Cuts the last item off an ID list in place: the parent's ID list. False for the desktop (nothing above).</summary>
    [DllImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ILRemoveLastID(IntPtr pidl);

    /// <summary>The last item of an ID list (a pointer into it, not a copy): the child relative to its parent.</summary>
    [DllImport("shell32.dll")]
    private static extern IntPtr ILFindLastID(IntPtr pidl);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AllowSetForegroundWindow(uint processId);
#pragma warning restore SYSLIB1054
}
