using System.Globalization;

namespace FileScape.Core.Capture;

/// <summary>
/// The names of screenshot files (SHOT-08, AD-101): "FileScape 2026-11-29 14-03-07.123.png", local time to the
/// millisecond so files sort in the order they were taken and read as a date in Explorer; a second file in the same
/// millisecond (or one already there) gets " (2)", " (3)"… before the extension, which <see cref="ScreenshotWriter"/>
/// picks by trying names in turn. The partial name is what the writer writes before the final move, recognisable so a
/// later capture deletes only FileScape's own leftovers.
/// Preserve: names are culture-independent and valid on Windows (no ':'); attempt 1 has no suffix; <see cref="IsOwnPartial"/>
/// matches exactly what <see cref="PartialName"/> makes and nothing a person would name a file.
/// </summary>
public static class ScreenshotNaming
{
    /// <summary>How many names <see cref="ScreenshotWriter.Save"/> tries before giving up (a folder with a thousand
    /// screenshots from one millisecond is not a real case; the bound only stops an endless loop).</summary>
    public const int MaxNameAttempts = 1000;

    private const string PartialPrefix = ".filescape-", PartialSuffix = ".partial";

    /// <summary>The final file name for a capture taken at <paramref name="local"/> (local time), on its
    /// <paramref name="attempt"/>th try (1 = no suffix).</summary>
    public static string FileName(DateTime local, int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        var stamp = local.ToString("yyyy-MM-dd HH-mm-ss.fff", CultureInfo.InvariantCulture);
        return attempt == 1 ? $"FileScape {stamp}.png" : string.Create(CultureInfo.InvariantCulture, $"FileScape {stamp} ({attempt}).png");
    }

    /// <summary>The temporary name a save writes to before moving it into place: ".filescape-&lt;32 hex&gt;.partial".</summary>
    public static string PartialName(Guid id) => PartialPrefix + id.ToString("N") + PartialSuffix;

    /// <summary>Whether <paramref name="fileName"/> (a name, not a path) is one of <see cref="PartialName"/>'s.</summary>
    public static bool IsOwnPartial(string fileName)
    {
        if (!fileName.StartsWith(PartialPrefix, StringComparison.Ordinal) || !fileName.EndsWith(PartialSuffix, StringComparison.Ordinal)) return false;
        var id = fileName.AsSpan(PartialPrefix.Length, fileName.Length - PartialPrefix.Length - PartialSuffix.Length);
        if (id.Length != 32) return false;
        foreach (var c in id)
        {
            if (!char.IsAsciiHexDigitLower(c) && !char.IsAsciiDigit(c)) return false;
        }

        return true;
    }
}
