using FileScape.Core.Shell;

namespace FileScape.Core.Platform;

/// <summary>Thumbnail requests answered since start (diagnostics: the gallery probe logs them).</summary>
/// <param name="CacheHits">Served from the system's thumbnail cache.</param>
/// <param name="Extracted">Made by the system's thumbnail handler.</param>
/// <param name="Misses">No thumbnail.</param>
public readonly record struct ThumbnailCounts(int CacheHits, int Extracted, int Misses);

/// <summary>
/// Picture thumbnails from the operating system's own thumbnail machinery (PLANET-131, AD-86), asked before FileScape
/// decodes a picture itself (<c>GalleryThumbnails</c>). Windows: <c>FileScape.Platform.Windows.WindowsThumbnails</c>
/// (the thumbnail cache Explorer fills, and for a cloud-only photo the provider's thumbnail without a download);
/// elsewhere <see cref="NoThumbnails"/>, so FileScape's own bounded decoder answers.
/// Preserve: read-only (no file, attribute or pin state changes); a missing thumbnail is null, never an exception; callers
/// bound how many requests are in flight.
/// </summary>
public interface IThumbnailProvider
{
    /// <summary>The thumbnail source's name for diagnostics ("Windows thumbnails: 3 from the cache…" in the gallery probe).</summary>
    string Name { get; }

    /// <summary>
    /// The clause a reason shown to the person uses when no thumbnail came back, true of this platform: "Windows has no
    /// thumbnail of it" where the system was asked; "FileScape does not read Linux's thumbnails" where FileScape has no
    /// adapter (the desktop may well keep thumbnails; FileScape just cannot read them yet). Callers may append " yet".
    /// </summary>
    string NoThumbnailClause { get; }

    /// <summary>False when this platform has no thumbnail source: every request answers null at once.</summary>
    bool IsSupported { get; }

    /// <summary>Requests answered so far, by outcome.</summary>
    ThumbnailCounts Counts { get; }

    /// <summary>A thumbnail fitting <paramref name="pixels"/> square (aspect kept), or null; <paramref name="cacheOnly"/>: no file is opened.</summary>
    Task<ShellThumbnail?> GetAsync(string path, int pixels, bool cacheOnly = false);
}

/// <summary>
/// No system thumbnails read (Linux and macOS today): every request is null, so the gallery decodes what it may itself.
/// The desktop may keep thumbnails; FileScape has no adapter for them yet, and the reason says so. A Linux adapter would
/// read the freedesktop cache (<c>~/.cache/thumbnails/…/md5(uri).png</c>) read-only; macOS needs QuickLook
/// (docs/porting.md). Preserve: no I/O and no exception, whatever the path.
/// </summary>
public sealed class NoThumbnails(string platformName) : IThumbnailProvider
{
    public string Name { get; } = platformName;

    public string NoThumbnailClause => $"FileScape does not read {Name}'s thumbnails";

    public bool IsSupported => false;

    public ThumbnailCounts Counts => default;

    public Task<ShellThumbnail?> GetAsync(string path, int pixels, bool cacheOnly = false) => Task.FromResult<ShellThumbnail?>(null);
}
