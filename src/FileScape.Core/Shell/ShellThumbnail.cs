namespace FileScape.Core.Shell;

/// <summary>
/// A system thumbnail, as any <c>IThumbnailProvider</c> returns it (Windows' today): RGBA8 pixels, top row first, alpha
/// straight (opaque for photos). <see cref="FromCache"/>: served from the system's thumbnail cache, not made on request.
/// </summary>
public sealed record ShellThumbnail(byte[] Rgba, int Width, int Height, bool FromCache, double Milliseconds);
