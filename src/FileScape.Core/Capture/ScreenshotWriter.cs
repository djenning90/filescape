namespace FileScape.Core.Capture;

/// <summary>The result of <see cref="ScreenshotWriter.Save"/>: the saved file's full path, or a readable error (one is null).</summary>
public readonly record struct SaveResult(string? Path, string? Error);

/// <summary>
/// Saves one screenshot's PNG bytes under a unique name (SHOT-08, SHOT-12, AD-101). The bytes go to a
/// <see cref="ScreenshotNaming.PartialName"/> file first (CreateNew, flushed to disk), which is then moved to the first
/// free <see cref="ScreenshotNaming.FileName"/> with overwrite off; a name that appears meanwhile (another capture, another
/// FileScape) only moves it on to the next suffix. So a capture never overwrites a file, and closing FileScape mid-save
/// leaves at most a .partial (deleted by a later capture once older than <see cref="StalePartialAge"/>), never a truncated
/// PNG under a final name. Runs on the screenshot worker thread; thread-safe (nothing shared but the folder).
/// Preserve: File.Move(…, overwrite: false) is the only way a final name is made; cleanup deletes only names
/// <see cref="ScreenshotNaming.IsOwnPartial"/> recognises, in the destination folder only, and only stale ones by the
/// folder's own clock (a fresh one may be another FileScape's save in progress, and a share's clock may differ from ours).
/// </summary>
public static class ScreenshotWriter
{
    /// <summary>How old one of our .partial files must be before a later capture deletes it (10 min: far longer than
    /// any save takes, so a running save of another FileScape is never touched).</summary>
    public static readonly TimeSpan StalePartialAge = TimeSpan.FromMinutes(10);

    private static readonly Lock MoveGate = new();

    /// <summary>Saves <paramref name="png"/> into <paramref name="folder"/> (created if missing) named for <paramref name="local"/>.</summary>
    public static SaveResult Save(string folder, ReadOnlySpan<byte> png, DateTime local)
    {
        var folderError = ScreenshotDestination.TryCreate(folder);
        if (folderError != null) return new(null, folderError);

        var partial = Path.Combine(folder, ScreenshotNaming.PartialName(Guid.NewGuid()));
        try
        {
            using (var f = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(png);
                f.Flush(flushToDisk: true);
            }

            // Stale is judged by the folder's own clock: our partial was just stamped by it. A share's server clock can be
            // minutes away from this PC's, and against the local clock a fresh save of another FileScape could look stale.
            DeleteStalePartials(folder, File.GetLastWriteTimeUtc(partial), keep: partial);

            // Within this process the name is picked and taken under one lock: File.Move without overwrite is atomic on
            // Windows (MoveFileEx fails if the name exists), but on Linux .NET checks and then renames, which two threads
            // can interleave (found by the 50-saves test, 2026-11-29). Another process on Linux could still race; the
            // delivered app is Windows-only.
            lock (MoveGate)
            {
                for (var attempt = 1; attempt <= ScreenshotNaming.MaxNameAttempts; attempt++)
                {
                    var final = Path.Combine(folder, ScreenshotNaming.FileName(local, attempt));
                    if (File.Exists(final) || Directory.Exists(final)) continue;
                    try
                    {
                        File.Move(partial, final, overwrite: false);
                        return new(final, null);
                    }
                    catch (IOException) when (File.Exists(final) || Directory.Exists(final))
                    {
                        // Taken between the check and the move (another FileScape): try the next suffix.
                    }
                }
            }

            return new(null, $"no free file name in {folder}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(null, ScreenshotErrors.Describe(e, folder));
        }
        finally
        {
            TryDelete(partial);
        }
    }

    /// <summary>
    /// Deletes our own .partial files in <paramref name="folder"/> last written more than <see cref="StalePartialAge"/> before
    /// <paramref name="folderNowUtc"/> — "now" as the folder's file system stamps it (a file just written there), not this
    /// PC's clock — except <paramref name="keep"/>. Called by <see cref="Save"/>; public for the tests of the clock rule.
    /// </summary>
    public static void DeleteStalePartials(string folder, DateTime folderNowUtc, string? keep = null)
    {
        try
        {
            var cutoff = folderNowUtc - StalePartialAge;
            foreach (var path in Directory.EnumerateFiles(folder, ".filescape-*.partial", SearchOption.TopDirectoryOnly))
            {
                if (keep != null && string.Equals(path, keep, StringComparison.OrdinalIgnoreCase)) continue;
                if (ScreenshotNaming.IsOwnPartial(Path.GetFileName(path)) && File.GetLastWriteTimeUtc(path) < cutoff) TryDelete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Cleanup is a courtesy: a folder we cannot list still gets the save attempt.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left for the next capture's cleanup.
        }
    }
}

/// <summary>
/// Turns a save failure into the short phrase the feedback and Settings show (SHOT-09): "can't write to D:\Shots (no
/// permission)", "Z:\Shots isn't available", "the disk is full (D:\Shots)". The phrases are what tests pin and what the
/// feedback composes with "not saved: …"; keep them lower-case, without a final full stop.
/// </summary>
public static class ScreenshotErrors
{
    // HRESULTs of the Windows "disk full" errors (ERROR_DISK_FULL 112, ERROR_HANDLE_DISK_FULL 39); 28 is Linux's ENOSPC.
    private const int DiskFullHResult = unchecked((int)0x80070070), HandleDiskFullHResult = unchecked((int)0x80070027), EnospcHResult = 28;

    public static string Describe(Exception e, string? folder = null)
    {
        var where = folder ?? "the folder";
        return e switch
        {
            UnauthorizedAccessException => $"can't write to {where} (no permission)",
            DirectoryNotFoundException or DriveNotFoundException => $"{where} isn't available",
            PathTooLongException => $"the path is too long ({where})",
            IOException io when io.HResult is DiskFullHResult or HandleDiskFullHResult or EnospcHResult => $"the disk is full ({where})",
            IOException io => $"can't write to {where} ({io.Message.Trim()})",
            ArgumentException or NotSupportedException => $"{where} isn't a valid folder path",
            _ when folder == null => e.Message,
            _ => $"can't save in {where} ({e.Message})",
        };
    }
}
