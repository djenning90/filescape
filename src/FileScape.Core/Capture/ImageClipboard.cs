using System.Globalization;
using System.Security.Cryptography;

namespace FileScape.Core.Capture;

/// <summary>Whether a picture reached the clipboard, and if not, the phrase the feedback shows after "not copied: ".</summary>
public readonly record struct ClipboardResult(bool Copied, string? Error);

/// <summary>
/// Puts a screenshot on the clipboard as a real picture (SHOT-05, SHOT-13, AD-101). Called only on the screenshot
/// worker's thread (STA on Windows), one picture at a time in capture order, so the clipboard ends with the latest
/// successful capture. The implementation is chosen once by the app: the platform's (Windows: <c>FileScape.Platform.Windows.WindowsImageClipboard</c>, through PlatformServices) for a person's
/// session, <see cref="RecordingImageClipboard"/> under <c>--test-shell=record</c> (a probe never touches the person's
/// clipboard), <see cref="UnsupportedImageClipboard"/> elsewhere.
/// Preserve: an implementation never throws for an ordinary failure (busy, refused): it returns the reason.
/// </summary>
public interface IImageClipboard
{
    /// <param name="png">The PNG file's bytes (the registered "PNG" format).</param>
    /// <param name="dib">The same pixels as a CF_DIB block (<see cref="DibImage"/>).</param>
    ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence);
}

/// <summary>
/// The clipboard for probes and journeys (SHOT-13): records what would have been copied — sequence, size, the byte counts
/// and the first 16 hex digits of the PNG's SHA-256 — and copies nothing. Thread-safe (the worker writes, the main
/// thread reads for the state file).
/// </summary>
public sealed class RecordingImageClipboard : IImageClipboard
{
    /// <summary>One recorded copy.</summary>
    public sealed record Record(long Sequence, int Width, int Height, int PngBytes, int DibBytes, string PngSha256);

    private readonly Lock _gate = new();
    private readonly List<Record> _records = [];

    public ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(png))[..16];
        lock (_gate) _records.Add(new Record(sequence, width, height, png.Length, dib.Length, hash));
        return new ClipboardResult(true, null);
    }

    /// <summary>A snapshot of every recorded copy, oldest first.</summary>
    public IReadOnlyList<Record> Records
    {
        get
        {
            lock (_gate) return [.. _records];
        }
    }

    /// <summary>The log for the state file: "seq:WxH:hash" per copy, comma-separated, oldest first.</summary>
    public string Describe() => string.Join(",", Records.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Sequence}:{r.Width}x{r.Height}:{r.PngSha256}")));
}

/// <summary>The clipboard where FileScape cannot place a picture (not Windows): every copy reports why, the file is still saved.</summary>
public sealed class UnsupportedImageClipboard : IImageClipboard
{
    public const string Reason = "copying pictures isn't supported on this system";

    public ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence) => new(false, Reason);
}
