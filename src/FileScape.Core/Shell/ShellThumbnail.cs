namespace FileScape.Core.Shell;

/// <summary>A thumbnail from Windows: RGBA8 pixels, top row first, alpha straight (opaque for photos).</summary>
public sealed record ShellThumbnail(byte[] Rgba, int Width, int Height, bool FromCache, double Milliseconds);
