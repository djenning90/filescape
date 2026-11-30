using System.Runtime.Versioning;
using FileScape.Core.Platform;
using FileScape.Core.Shell;

namespace FileScape.Platform.Windows;

/// <summary>
/// <see cref="IThumbnailProvider"/> over <see cref="ShellThumbnails"/> (PLANET-131, AD-86): Windows' thumbnail cache and
/// handlers, on its STA worker threads. Holds no state of its own (the counters and workers are ShellThumbnails').
/// Preserve: <see cref="NoThumbnailClause"/> is the gallery's wording from before Milestone C, word for word.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsThumbnails : IThumbnailProvider
{
    public string Name => "Windows";

    public string NoThumbnailClause => "Windows has no thumbnail of it";

    public bool IsSupported => true;

    public ThumbnailCounts Counts => new(ShellThumbnails.CacheHits, ShellThumbnails.Extracted, ShellThumbnails.Misses);

    public Task<ShellThumbnail?> GetAsync(string path, int pixels, bool cacheOnly = false) => ShellThumbnails.GetAsync(path, pixels, cacheOnly);
}
