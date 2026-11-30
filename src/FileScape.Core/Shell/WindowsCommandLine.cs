namespace FileScape.Core.Shell;

/// <summary>
/// Windows command-line joining and quoting (CommandLineToArgvW rules), pure so it is tested on any host. Owned here,
/// not by the Windows shell adapter, because <see cref="RecordingShellActions"/> logs a start with exactly this string
/// and the landmark probes assert that log (PLANET-45): the recorded text must stay byte-identical whichever adapter
/// is loaded (Milestone C keeps Core free of Windows interop). Preserve: the output for every argument list.
/// </summary>
public static class WindowsCommandLine
{
    /// <summary>The arguments as one Windows command line, each quoted by <see cref="Quote"/>: what the Windows shell adapter
    /// passes when it starts a program (the terminal tests start programs with exactly this string, PLANET-45).</summary>
    public static string Join(IEnumerable<string> args) => string.Join(' ', args.Select(Quote));

    /// <summary>
    /// Windows command-line quoting for one argument (CommandLineToArgvW rules): backslashes are literal except before a
    /// quote, where each must be doubled and the quote itself escaped; a closing quote doubles any trailing backslashes.
    /// </summary>
    public static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0) return a;
        var sb = new System.Text.StringBuilder("\"");
        var slashes = 0;
        foreach (var ch in a)
        {
            if (ch == '\\') { slashes++; continue; }
            sb.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
            slashes = 0;
            sb.Append(ch);
        }

        sb.Append('\\', slashes * 2).Append('"');
        return sb.ToString();
    }
}
