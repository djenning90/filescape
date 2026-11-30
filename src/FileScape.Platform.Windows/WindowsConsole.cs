using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileScape.Core.Platform;

namespace FileScape.Platform.Windows;

/// <summary>
/// The Windows side of the app's console handling (SHUT-01/02, AD-28, AD-76; moved here from app/Scripts/ConsoleLaunch.cs
/// in Milestone C phase 2 with the same Win32 calls): reads standard output's kind, the parent process and the job
/// object (<see cref="Probe"/>) and lets go of the console (<see cref="Release"/>). ConsoleLaunch, through AppPlatform,
/// decides what to do with them and logs.
/// Preserve: nothing here blocks or waits on the console; the calls and their order are as they were in ConsoleLaunch.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsConsole
{
    /// <summary>Win32 STD_OUTPUT_HANDLE.</summary>
    private const int StdOutputHandle = -11;

    /// <summary>Reads how this process was started. Throws the interop exceptions (EntryPointNotFound, DllNotFound) as they come.</summary>
    public static ConsoleState Probe()
    {
        var type = GetFileType(GetStdHandle(StdOutputHandle)); // FILE_TYPE_DISK = 1, CHAR (a console) = 2, PIPE = 3
        var stdout = type switch { 1 => ConsoleStdout.File, 2 => ConsoleStdout.Console, 3 => ConsoleStdout.Pipe, _ => ConsoleStdout.None };
        var parent = ParentName();
        var inJob = IsProcessInJob(Process.GetCurrentProcess().Handle, IntPtr.Zero, out var result) && result;
        return new ConsoleState(stdout, parent, inJob);
    }

    /// <summary>Lets go of the console (FreeConsole): what the process writes from then on reaches only its log file.</summary>
    public static void Release() => FreeConsole();

    /// <summary>The parent process's name, or null if it cannot be found.</summary>
    private static string? ParentName()
    {
        var info = new ProcessBasicInformation();
        if (NtQueryInformationProcess(Process.GetCurrentProcess().Handle, 0 /* ProcessBasicInformation */, ref info, Marshal.SizeOf(info), out _) != 0) return null;
        try
        {
            return Process.GetProcessById((int)info.InheritedFromUniqueProcessId.ToInt64()).ProcessName;
        }
        catch (ArgumentException)
        {
            return null; // the parent has already exited
        }
    }

    /// <summary>The Win32 PROCESS_BASIC_INFORMATION layout; only the parent's process id is read.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr Reserved1, PebBaseAddress, Reserved2a, Reserved2b, UniqueProcessId, InheritedFromUniqueProcessId;
    }

#pragma warning disable SYSLIB1054
    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, ref ProcessBasicInformation info, int size, out int returned);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int which);

    [DllImport("kernel32.dll")]
    private static extern uint GetFileType(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);
#pragma warning restore SYSLIB1054
}
