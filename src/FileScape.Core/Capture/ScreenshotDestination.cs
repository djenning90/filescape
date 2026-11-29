namespace FileScape.Core.Capture;

/// <summary>Where a screenshot folder came from (SHOT-06, SHOT-07): shown beside the path in Settings.</summary>
public enum DestinationSource
{
    /// <summary>&lt;Pictures&gt;\FileScape\Screenshots, Pictures as the OS resolves it (or a test run's output folder).</summary>
    Default,

    /// <summary>The folder the person chose (Settings → Screenshots → Choose folder…). Never redirected.</summary>
    Configured,

    /// <summary>&lt;LocalApplicationData&gt;\FileScape\Screenshots, because Pictures was unavailable; disclosed.</summary>
    Fallback,
}

/// <summary>
/// The screenshot destination policy (SHOT-06, SHOT-07, SHOT-13, AD-101): which folder captures go to and why.
/// <see cref="Resolve"/> is pure (it reads the OS folders through the providers and creates nothing): a chosen folder wins
/// exactly as given; otherwise &lt;Pictures&gt;\FileScape\Screenshots, Pictures as the OS reports it (Windows' known folder,
/// so a OneDrive or redirected Pictures is honoured); without Pictures, &lt;LocalApplicationData&gt;\FileScape\Screenshots,
/// disclosed in <see cref="Note"/>; a test run (<c>--automate</c> without a chosen folder) uses &lt;--out&gt;\screenshots, so a
/// probe never writes into the person's Pictures. <see cref="Prepare"/> runs on the worker just before a save: it creates the
/// folder lazily, and only a Pictures default that cannot be created falls back.
/// Preserve: an explicitly chosen folder (or a test run's) that fails is reported as an error and never silently replaced;
/// nothing is created before the first capture; paths are kept as strings exactly as given (Unicode, UNC), except that a
/// chooser's answer is put in the platform's form by <see cref="ChosenFolder"/> before it is saved.
/// </summary>
/// <param name="Folder">The folder, or "" when no folder could be found at all.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="Note">Why a fallback was used (shown in Settings and the feedback), or null.</param>
/// <param name="ForTestRun">A test run's default inside its output folder (SHOT-13): treated like a choice (never redirected).</param>
public sealed record ScreenshotDestination(string Folder, DestinationSource Source, string? Note, bool ForTestRun = false)
{
    public const string AppFolder = "FileScape";
    public const string ScreenshotsFolder = "Screenshots";

    /// <summary>The subfolder of a test run's <c>--out</c> that receives its captures.</summary>
    public const string TestRunFolder = "screenshots";

    /// <summary>The OS Pictures folder: on Windows the Pictures known folder (redirection honoured; DoNotVerify, so a folder
    /// that does not exist yet still resolves); on Linux XDG_PICTURES_DIR or ~/Pictures. "" when there is none.</summary>
    public static Func<string?> OsPictures { get; } = () => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>The per-user local application data folder (%LOCALAPPDATA% on Windows), the fallback's parent.</summary>
    public static Func<string?> OsLocalAppData { get; } = () => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>
    /// The destination for <paramref name="configured"/> (the saved preference; blank is no choice). The providers return
    /// null or "" when the folder is unavailable. <paramref name="automationOut"/> is a test run's <c>--out</c> folder (null otherwise).
    /// </summary>
    public static ScreenshotDestination Resolve(string? configured, Func<string?> pictures, Func<string?> localAppData, string? automationOut = null)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return new(configured.Trim(), DestinationSource.Configured, null);
        if (!string.IsNullOrWhiteSpace(automationOut)) return new(Path.Combine(automationOut, TestRunFolder), DestinationSource.Default, null, ForTestRun: true);
        var p = pictures();
        if (!string.IsNullOrWhiteSpace(p)) return new(Path.Combine(p, AppFolder, ScreenshotsFolder), DestinationSource.Default, null);
        return FallbackFor(localAppData, "Pictures unavailable");
    }

    /// <summary>
    /// A folder picked in a folder chooser, in the platform's own form before it is saved (SHOT-07): every separator is
    /// <paramref name="separator"/>, doubled ones are made one (a share's two leading ones stay), and a trailing one goes
    /// unless the folder is a root ("C:\", "/"). Godot's chooser answers "C:/Users/…" on Windows (2026-11-29); kept so,
    /// Settings showed forward slashes and every file joined to it mixed the two. Nothing is looked up on the disk.
    /// </summary>
    public static string ChosenFolder(string picked, char separator)
    {
        var p = separator == '\\' ? picked.Trim().Replace('/', separator) : picked.Trim(); // a backslash may be part of a Linux name
        var share = p.Length >= 2 && p[0] == separator && p[1] == separator;
        var sb = new System.Text.StringBuilder(p.Length);
        foreach (var ch in p)
        {
            if (ch == separator && sb.Length > 0 && sb[^1] == separator && !(share && sb.Length == 1)) continue;
            sb.Append(ch);
        }

        var root = sb.Length == 1 && sb[0] == separator || sb.Length == 3 && sb[1] == ':' && sb[2] == separator;
        if (!root && sb.Length > 1 && sb[^1] == separator) sb.Length--;
        return sb.ToString();
    }

    private static ScreenshotDestination FallbackFor(Func<string?> localAppData, string why)
    {
        var l = localAppData();
        return string.IsNullOrWhiteSpace(l)
            ? new("", DestinationSource.Fallback, "no Pictures or local app data folder")
            : new(Path.Combine(l, AppFolder, ScreenshotsFolder), DestinationSource.Fallback, why);
    }

    /// <summary>
    /// Makes <paramref name="d"/> ready to write into (call on the worker, just before a save): creates the folder. A
    /// Pictures default that cannot be created falls back to local app data (Source = Fallback, Note says why); anything
    /// else that fails returns the destination unchanged with a readable error (<see cref="ScreenshotErrors"/>).
    /// </summary>
    public static (ScreenshotDestination Dest, string? Error) Prepare(ScreenshotDestination d, Func<string?> localAppData)
    {
        var error = TryCreate(d.Folder);
        if (error == null) return (d, null);
        if (d.Source != DestinationSource.Default || d.ForTestRun) return (d, error);

        var fallback = FallbackFor(localAppData, "Pictures unavailable: " + error);
        var fallbackError = TryCreate(fallback.Folder);
        return (fallback, fallbackError == null ? null : error + "; " + fallbackError);
    }

    /// <summary>Creates <paramref name="folder"/> (and its parents); null on success, else why not.</summary>
    internal static string? TryCreate(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "there is no folder to save in (no Pictures or local app data folder)";
        if (!Path.IsPathFullyQualified(folder)) return $"{folder} isn't a full folder path";
        try
        {
            if (File.Exists(folder)) return $"{folder} is a file, not a folder";
            Directory.CreateDirectory(folder);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A file further up the path ("…\FileScape" is a file) reports as an IOException naming that path.
            return ScreenshotErrors.Describe(e, folder);
        }
    }

    /// <summary>The Settings line: the folder and where it came from ("(default)", "(your choice)", or the fallback's reason).</summary>
    public string Describe() => (Source, ForTestRun) switch
    {
        (_, true) => $"{Folder} (default for this test run)",
        (DestinationSource.Configured, _) => $"{Folder} (your choice)",
        (DestinationSource.Default, _) => $"{Folder} (default)",
        _ when Folder.Length == 0 => "no folder available: " + Note,
        _ => $"{Folder} ({Note ?? "Pictures unavailable"} — using this folder instead)",
    };

    /// <summary>
    /// The whole Settings line (SHOT-07): "Saved in " and <see cref="Describe"/>, or, when there is no folder at all, a sentence
    /// that says so ("Saved in no folder available…" would read as if a folder existed).
    /// </summary>
    public string SettingsLine() => Folder.Length == 0
        ? "Screenshots can't be saved: " + (Note ?? "no folder is available") + ". They are still copied."
        : "Saved in " + Describe();
}
