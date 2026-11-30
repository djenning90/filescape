namespace FileScape.Core.Platform;

/// <summary>What the process's standard output is, as the OS reports it (Win32 GetFileType's kinds).</summary>
public enum ConsoleStdout
{
    /// <summary>No standard output, or a kind not listed here.</summary>
    None,

    /// <summary>A file.</summary>
    File,

    /// <summary>An interactive console (a terminal window).</summary>
    Console,

    /// <summary>A pipe (a wrapper or a script reading the output).</summary>
    Pipe,
}

/// <summary>
/// How the process was started, read once at start-up by the platform adapter (SHUT-01/02, AD-28, AD-76; Milestone C):
/// its standard output's kind, its parent process's name and whether it runs inside a job object (Godot's console
/// wrapper puts it in one). The app (ConsoleLaunch) decides from it whether to let go of the console and whether the
/// shell must start apps outside the job.
/// Preserve: a plain value; reading it does no I/O and never blocks on the console.
/// </summary>
/// <param name="Stdout">Standard output's kind.</param>
/// <param name="ParentName">The parent process's name (Godot's console wrapper is "FileScape.console"), or null if unknown.</param>
/// <param name="InJob">True when the process runs inside a job object.</param>
public sealed record ConsoleState(ConsoleStdout Stdout, string? ParentName, bool InJob);
