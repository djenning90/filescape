using System.Runtime.Versioning;

namespace FileScape.Platform.Windows;

/// <summary>
/// Finding the developer tools this Windows PC has (PLANET-45, DEV-03): Windows Terminal's execution alias and VS Code's
/// executable. Looked up, never installed; the pure builders (<c>TerminalLaunch</c>, <c>EditorLaunch</c>) turn the answers
/// into commands. Moved unchanged from <c>TerminalLaunch.FindWindowsTerminal</c> and <c>Main.VsCode</c>.
/// Preserve: file-existence checks only (nothing is started or read); null when not found.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsDeveloperTools
{
    /// <summary>Windows Terminal's execution alias for this user, if it is installed (<c>%LOCALAPPDATA%\Microsoft\WindowsApps\wt.exe</c>); null otherwise.</summary>
    public static string? FindWindowsTerminal()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) return null;
        var alias = Path.Combine(local, "Microsoft", "WindowsApps", "wt.exe");
        return File.Exists(alias) ? alias : null;
    }

    /// <summary>VS Code's executable if it is installed for this user or machine (looked up, never installed).</summary>
    public static string? FindVsCode()
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Programs\Microsoft VS Code", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\Microsoft VS Code" })
        {
            var exe = System.IO.Path.Combine(dir, "Code.exe");
            if (System.IO.File.Exists(exe)) return exe;
        }

        return null;
    }
}
