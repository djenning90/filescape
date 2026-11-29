using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace FileScape.Core.Tests;

/// <summary>
/// Helpers for the screenshot tests (SHOT-05, SHOT-08, AD-101): an independent PNG decoder, so the encoder is checked
/// against the format and not against itself, and owned temporary folders under <c>%TEMP%/FileScape-fixtures</c>.
/// The decoder reads only what <c>PngEncoder</c> is meant to write (8-bit RGB, no interlace) and checks every chunk's
/// CRC and the zlib wrapper; it is deliberately written from the PNG specification (filters 0-4, Paeth as specified),
/// sharing no code with the encoder.
/// </summary>
public static class ScreenshotPngDecoder
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>The decoded picture: width, height, and the pixels as top-down RGBA (alpha 255).</summary>
    public sealed record Decoded(int Width, int Height, byte[] Rgba, IReadOnlyList<string> Chunks);

    public static Decoded Decode(byte[] png)
    {
        png.AsSpan(0, 8).SequenceEqual(Signature).Should().BeTrue("a PNG starts with its signature");
        var chunks = new List<string>();
        int width = 0, height = 0;
        using var idat = new MemoryStream();
        var at = 8;
        while (at < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            var type = Encoding.ASCII.GetString(png, at + 4, 4);
            var data = png.AsSpan(at + 8, length);
            var crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length));
            Crc32(png.AsSpan(at + 4, 4 + length)).Should().Be(crc, $"the {type} chunk's CRC");
            chunks.Add(type);
            switch (type)
            {
                case "IHDR":
                    width = (int)BinaryPrimitives.ReadUInt32BigEndian(data);
                    height = (int)BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                    data[8].Should().Be(8, "bit depth");
                    data[9].Should().Be(2, "colour type RGB");
                    data[10].Should().Be(0, "compression");
                    data[11].Should().Be(0, "filter method");
                    data[12].Should().Be(0, "no interlace");
                    break;
                case "IDAT":
                    idat.Write(data);
                    break;
            }

            at += 12 + length;
        }

        chunks[0].Should().Be("IHDR");
        chunks[^1].Should().Be("IEND");
        at.Should().Be(png.Length, "nothing after IEND");

        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        var stride = width * 3;
        bytes.Length.Should().Be(height * (stride + 1), "one filter byte and one row of RGB per line");

        var rgba = new byte[width * height * 4];
        var prev = new byte[stride];
        var cur = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var filter = bytes[y * (stride + 1)];
            var src = bytes.AsSpan(y * (stride + 1) + 1, stride);
            for (var i = 0; i < stride; i++)
            {
                int a = i >= 3 ? cur[i - 3] : 0, b = prev[i], c = i >= 3 ? prev[i - 3] : 0;
                var predictor = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException($"filter type {filter} on row {y}"),
                };
                cur[i] = (byte)(src[i] + predictor);
            }

            for (var x = 0; x < width; x++)
            {
                var o = (y * width + x) * 4;
                rgba[o] = cur[x * 3];
                rgba[o + 1] = cur[x * 3 + 1];
                rgba[o + 2] = cur[x * 3 + 2];
                rgba[o + 3] = 255;
            }

            (prev, cur) = (cur, prev);
        }

        return new Decoded(width, height, rgba, chunks);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>CRC-32 (ISO 3309, bitwise: slow and obviously right).</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var d in data)
        {
            crc ^= d;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>A deterministic test picture (seeded noise, or a gradient with some noise), top-down RGBA with alpha varying.</summary>
    public static byte[] Picture(int width, int height, int seed, bool gradient = false)
    {
        var rng = new Random(seed);
        var rgba = new byte[width * height * 4];
        if (!gradient)
        {
            rng.NextBytes(rgba);
            return rgba;
        }

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var o = (y * width + x) * 4;
            rgba[o] = (byte)(x * 255 / Math.Max(1, width - 1));
            rgba[o + 1] = (byte)(y * 255 / Math.Max(1, height - 1));
            rgba[o + 2] = (byte)((x + y + rng.Next(8)) & 0xFF);
            rgba[o + 3] = (byte)rng.Next(256);
        }

        return rgba;
    }
}

/// <summary>An owned temporary folder under <c>%TEMP%/FileScape-fixtures</c> (CLAUDE.md: tests use owned fixtures), deleted on dispose.</summary>
public sealed class ScreenshotTempFolder : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "FileScape-fixtures", "screenshot-" + Guid.NewGuid().ToString("N")[..8]);

    public ScreenshotTempFolder() => Directory.CreateDirectory(Root);

    public string Sub(params string[] parts) => Path.Combine([Root, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
