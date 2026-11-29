using System.Buffers.Binary;

namespace FileScape.Core.Capture;

/// <summary>
/// The clipboard's device-independent bitmap of a screenshot (SHOT-05, AD-101): a CF_DIB block, a 40-byte
/// BITMAPINFOHEADER followed by 32-bit BI_RGB pixels in BGRA, rows bottom-up (positive height), alpha forced to 255.
/// CF_DIB rather than CF_DIBV5 because some programs mishandle V5's alpha bit fields, and bottom-up because many
/// mishandle top-down DIBs; Windows synthesises CF_BITMAP and CF_DIBV5 from it for programs that ask for those.
/// Built on the screenshot worker from the same RGBA as the PNG, so the clipboard and the file hold the same pixels.
/// Preserve: the header layout (it is a Win32 structure); opaque alpha (a pasted screenshot must not be see-through).
/// </summary>
public static class DibImage
{
    private const int HeaderBytes = 40, BitsPerPixel = 32, BiRgb = 0;

    /// <summary>The CF_DIB bytes for <paramref name="rgba"/>: top-down rows of <paramref name="width"/> RGBA pixels.</summary>
    public static byte[] FromRgba(ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var pixelBytes = (long)width * height * 4;
        if (rgba.Length != pixelBytes) throw new ArgumentException($"expected {width}×{height}×4 = {pixelBytes} bytes, got {rgba.Length}", nameof(rgba));

        var dib = new byte[HeaderBytes + pixelBytes];
        var h = dib.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(h, HeaderBytes);               // biSize
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], width);                // biWidth
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], height);               // biHeight > 0: bottom-up
        BinaryPrimitives.WriteInt16LittleEndian(h[12..], 1);                   // biPlanes
        BinaryPrimitives.WriteInt16LittleEndian(h[14..], BitsPerPixel);        // biBitCount
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], BiRgb);               // biCompression
        BinaryPrimitives.WriteInt32LittleEndian(h[20..], (int)pixelBytes);     // biSizeImage
        // biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant: 0 (unknown resolution, no palette).

        var rowBytes = width * 4;
        for (var y = 0; y < height; y++)
        {
            var src = rgba.Slice(y * rowBytes, rowBytes);
            var dst = dib.AsSpan(HeaderBytes + (height - 1 - y) * rowBytes, rowBytes);
            for (var i = 0; i < rowBytes; i += 4)
            {
                dst[i] = src[i + 2];
                dst[i + 1] = src[i + 1];
                dst[i + 2] = src[i];
                dst[i + 3] = 255;
            }
        }

        return dib;
    }
}
