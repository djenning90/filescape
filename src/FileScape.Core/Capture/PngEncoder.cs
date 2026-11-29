using System.Buffers.Binary;
using System.IO.Compression;

namespace FileScape.Core.Capture;

/// <summary>
/// Encodes a screenshot as a PNG (SHOT-05, AD-101): 8-bit RGB (alpha dropped: the frame is opaque, and a stray alpha
/// would make a pasted picture see-through), no interlace, one adaptive filter per row, zlib via .NET's
/// <see cref="ZLibStream"/>, CRC-32 from its own table. It is here rather than Godot's <c>Image.SavePngToBuffer</c> so the
/// encoder is tested in Core against an independent decoder, works from the same byte array the clipboard DIB comes from,
/// and runs on the screenshot worker without touching engine objects.
/// <para>
/// Row filter: for each row the encoder tries None, Sub, Up and Paeth and keeps the one whose filtered bytes, read as
/// signed, have the smallest sum of magnitudes (the PNG specification's recommended heuristic). Average is not tried
/// (AD-101 named these four to bound the per-row work; its effect on rendered frames was not measured).
/// </para>
/// Thread-safe (no shared state but the constant CRC table). Preserve: the output decodes to exactly the input's RGB;
/// chunks are IHDR, IDAT…, IEND only; the compression level trades worker time against file size (see
/// <see cref="Level"/>), never correctness.
/// </summary>
public static class PngEncoder
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>
    /// The zlib level (AD-101: Optimal). Measured on 3840×2160 test frames (WSL, Release, 2026-11-29; the encode runs on the
    /// worker, so this is worker time, not a stall): a smooth gradient with light noise took 842 ms for 5.1 MB with Optimal
    /// against 245 ms for 9.8 MB with Fastest; pure noise 962 ms / 24.9 MB against 815 ms / 26.2 MB. Optimal halves the
    /// files people keep and share for well under a second per 4K capture; Fastest is the lever if a burst of 4K captures
    /// should drain faster: it is used only while FileScape is closing (<see cref="ClosingLevel"/>).
    /// </summary>
    internal const CompressionLevel Level = CompressionLevel.Optimal;

    /// <summary>
    /// The zlib level while FileScape is closing with captures still queued (SHOT-12, A4 2026-11-29): Fastest, so a 4K
    /// burst fits the closing bound (<see cref="ClosingDrain"/>); those files are about twice the size of an ordinary
    /// capture's, which is the price of keeping them at all. Normal play never uses it.
    /// </summary>
    public const CompressionLevel ClosingLevel = CompressionLevel.Fastest;

    /// <summary>The largest IDAT chunk written (1 MiB): the stream is split into chunks of this size, as encoders
    /// conventionally do, so no reader needs a single multi-megabyte chunk buffer.</summary>
    private const int MaxIdatBytes = 1 << 20;

    private static readonly uint[] CrcTable = MakeCrcTable();

    /// <summary>The PNG of <paramref name="rgba"/>: top-down rows of <paramref name="width"/> RGBA pixels (alpha ignored), at <see cref="Level"/>.</summary>
    public static byte[] EncodeRgb(ReadOnlySpan<byte> rgba, int width, int height) => EncodeRgb(rgba, width, height, Level);

    /// <summary>The PNG of <paramref name="rgba"/> at the zlib <paramref name="level"/> (the pixels decode the same at every level).</summary>
    public static byte[] EncodeRgb(ReadOnlySpan<byte> rgba, int width, int height, CompressionLevel level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (rgba.Length != (long)width * height * 4) throw new ArgumentException($"expected {width}×{height}×4 = {(long)width * height * 4} bytes, got {rgba.Length}", nameof(rgba));

        var stride = width * 3;
        using var compressed = new MemoryStream(capacity: Math.Max(1024, stride * height / 4));
        using (var z = new ZLibStream(compressed, level, leaveOpen: true))
        {
            var prev = new byte[stride];
            var cur = new byte[stride];
            // One output row per filter type (index = PNG filter number; 3 = Average, unused), each with its filter byte.
            var candidates = new byte[5][];
            foreach (var f in (ReadOnlySpan<int>)[0, 1, 2, 4]) candidates[f] = new byte[stride + 1];
            for (var y = 0; y < height; y++)
            {
                var row = rgba.Slice(y * width * 4, width * 4);
                for (int x = 0, i = 0; x < width; x++, i += 3)
                {
                    cur[i] = row[x * 4];
                    cur[i + 1] = row[x * 4 + 1];
                    cur[i + 2] = row[x * 4 + 2];
                }

                z.Write(BestFilteredRow(cur, prev, y == 0, candidates));
                (prev, cur) = (cur, prev);
            }
        }

        // The file is written straight into an array of its exact size (no second stream and ToArray copy: at 4K a noisy
        // frame's PNG is ≈ 25 MB, and the worker's peak memory is what SHOT-10's bound has to cover; CaptureLedger).
        var data = compressed.GetBuffer().AsSpan(0, (int)compressed.Length);
        var idatChunks = (data.Length + MaxIdatBytes - 1) / MaxIdatBytes;
        var png = new byte[Signature.Length + (ChunkOverheadBytes + 13) + idatChunks * ChunkOverheadBytes + data.Length + ChunkOverheadBytes];
        var at = 0;
        Signature.CopyTo(png, 0);
        at += Signature.Length;
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], height);
        ihdr[8] = 8;   // bit depth
        ihdr[9] = 2;   // colour type: RGB
        ihdr[10] = 0;  // deflate
        ihdr[11] = 0;  // adaptive filtering
        ihdr[12] = 0;  // no interlace
        at = WriteChunk(png, at, "IHDR"u8, ihdr);
        for (var d = 0; d < data.Length; d += MaxIdatBytes) at = WriteChunk(png, at, "IDAT"u8, data.Slice(d, Math.Min(MaxIdatBytes, data.Length - d)));
        at = WriteChunk(png, at, "IEND"u8, []);
        System.Diagnostics.Debug.Assert(at == png.Length);
        return png;
    }

    /// <summary>Fills the candidates for one row and returns the one with the smallest sum of signed magnitudes.</summary>
    private static byte[] BestFilteredRow(byte[] cur, byte[] prev, bool firstRow, byte[][] candidates)
    {
        const int Bpp = 3; // bytes per pixel: the "left" neighbour is three bytes back
        var n = cur.Length;
        byte[] none = candidates[0], sub = candidates[1], up = candidates[2], paeth = candidates[4];
        none[0] = 0;
        sub[0] = 1;
        up[0] = 2;
        paeth[0] = 4;
        // Sums of the bytes read as signed (-128..127), widened to int first: Math.Abs(sbyte -128) overflows.
        long sNone = 0, sSub = 0, sUp = 0, sPaeth = 0;
        for (var i = 0; i < n; i++)
        {
            int x = cur[i], a = i >= Bpp ? cur[i - Bpp] : 0, b = firstRow ? 0 : prev[i], c = i >= Bpp && !firstRow ? prev[i - Bpp] : 0;
            var p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            var pred = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
            byte vNone = (byte)x, vSub = (byte)(x - a), vUp = (byte)(x - b), vPaeth = (byte)(x - pred);
            none[i + 1] = vNone;
            sub[i + 1] = vSub;
            up[i + 1] = vUp;
            paeth[i + 1] = vPaeth;
            sNone += Math.Abs((int)(sbyte)vNone);
            sSub += Math.Abs((int)(sbyte)vSub);
            sUp += Math.Abs((int)(sbyte)vUp);
            sPaeth += Math.Abs((int)(sbyte)vPaeth);
        }

        var best = none;
        var bestSum = sNone;
        if (sSub < bestSum) (best, bestSum) = (sub, sSub);
        if (sUp < bestSum) (best, bestSum) = (up, sUp);
        if (sPaeth < bestSum) best = paeth;
        return best;
    }

    /// <summary>Length, type and CRC around a chunk's data: 12 bytes.</summary>
    private const int ChunkOverheadBytes = 12;

    /// <summary>Writes one chunk at <paramref name="at"/> and returns the offset after it.</summary>
    private static int WriteChunk(byte[] png, int at, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var o = png.AsSpan(at);
        BinaryPrimitives.WriteInt32BigEndian(o, data.Length);
        type.CopyTo(o[4..]);
        data.CopyTo(o[8..]);
        var crc = Crc(Crc(0xFFFFFFFFu, type), data) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(o[(8 + data.Length)..], crc);
        return at + ChunkOverheadBytes + data.Length;
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var d in data) crc = CrcTable[(crc ^ d) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] MakeCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }

        return t;
    }
}
