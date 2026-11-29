using System.Buffers.Binary;
using System.Diagnostics;
using FileScape.Core.Capture;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-05 (AD-101): the PNG and the clipboard DIB come from the same RGBA pixels. The PNG is decoded here by an
/// independent decoder (<see cref="ScreenshotPngDecoder"/>: inflate, unfilter, CRCs) and compared pixel for pixel; the DIB's
/// header is checked field by field and its rows bottom-up in BGRA with alpha forced opaque.
/// </summary>
public class ScreenshotImageTests
{
    private readonly ITestOutputHelper _out;

    public ScreenshotImageTests(ITestOutputHelper output) => _out = output;

    private static void RoundTrips(int width, int height, int seed, bool gradient)
    {
        var rgba = ScreenshotPngDecoder.Picture(width, height, seed, gradient);
        var png = PngEncoder.EncodeRgb(rgba, width, height);
        var back = ScreenshotPngDecoder.Decode(png);
        back.Width.Should().Be(width);
        back.Height.Should().Be(height);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (back.Rgba[i] != rgba[i] || back.Rgba[i + 1] != rgba[i + 1] || back.Rgba[i + 2] != rgba[i + 2])
            {
                var p = i / 4;
                throw new Xunit.Sdk.XunitException($"{width}x{height}: pixel ({p % width}, {p / width}) is {back.Rgba[i]},{back.Rgba[i + 1]},{back.Rgba[i + 2]}, expected {rgba[i]},{rgba[i + 1]},{rgba[i + 2]}");
            }
        }
    }

    [Fact]
    public void Every_pixel_survives_the_PNG_for_tiny_and_odd_sizes()
    {
        RoundTrips(1, 1, 1, gradient: false);
        RoundTrips(1, 7, 2, gradient: true);
        RoundTrips(7, 1, 3, gradient: false);
        RoundTrips(3, 5, 4, gradient: true);
        RoundTrips(333, 77, 5, gradient: true);
        RoundTrips(257, 3, 6, gradient: false);
    }

    [Fact]
    public void Every_pixel_survives_the_PNG_at_1600x900_for_noise_and_for_a_gradient()
    {
        RoundTrips(1600, 900, 7, gradient: false);
        RoundTrips(1600, 900, 8, gradient: true);
    }

    [Fact]
    public void The_PNG_is_8_bit_RGB_with_the_standard_chunks_and_compresses_smooth_pictures()
    {
        var rgba = ScreenshotPngDecoder.Picture(640, 360, 9, gradient: true);
        var png = PngEncoder.EncodeRgb(rgba, 640, 360);
        var d = ScreenshotPngDecoder.Decode(png);
        d.Chunks[0].Should().Be("IHDR");
        d.Chunks.Should().Contain("IDAT").And.EndWith("IEND");
        d.Chunks.Should().OnlyContain(c => c == "IHDR" || c == "IDAT" || c == "IEND");
        png.Length.Should().BeLessThan(640 * 360 * 3 / 2, "the row filters make a gradient compress well");

        var flat = new byte[64 * 64 * 4];
        PngEncoder.EncodeRgb(flat, 64, 64).Length.Should().BeLessThan(200, "a flat picture is tiny");
    }

    [Fact]
    public void Bad_sizes_are_refused()
    {
        var a = () => PngEncoder.EncodeRgb(new byte[12], 2, 2);
        a.Should().Throw<ArgumentException>();
        var b = () => PngEncoder.EncodeRgb([], 0, 0);
        b.Should().Throw<ArgumentOutOfRangeException>();
        var c = () => DibImage.FromRgba(new byte[15], 2, 2);
        c.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void The_DIB_is_a_bottom_up_32_bit_BI_RGB_bitmap_in_BGRA_with_opaque_alpha()
    {
        const int w = 3, h = 2;
        // Row 0 (top): red, green, blue; row 1: white, black, a half-transparent grey.
        byte[] rgba =
        [
            255, 0, 0, 255, 0, 255, 0, 10, 0, 0, 255, 0,
            255, 255, 255, 255, 0, 0, 0, 255, 128, 129, 130, 64,
        ];
        var dib = DibImage.FromRgba(rgba, w, h);
        dib.Length.Should().Be(40 + w * h * 4);
        var s = dib.AsSpan();
        BinaryPrimitives.ReadInt32LittleEndian(s).Should().Be(40, "biSize: BITMAPINFOHEADER");
        BinaryPrimitives.ReadInt32LittleEndian(s[4..]).Should().Be(w, "biWidth");
        BinaryPrimitives.ReadInt32LittleEndian(s[8..]).Should().Be(h, "biHeight positive: bottom-up");
        BinaryPrimitives.ReadInt16LittleEndian(s[12..]).Should().Be(1, "biPlanes");
        BinaryPrimitives.ReadInt16LittleEndian(s[14..]).Should().Be(32, "biBitCount");
        BinaryPrimitives.ReadInt32LittleEndian(s[16..]).Should().Be(0, "BI_RGB");
        BinaryPrimitives.ReadInt32LittleEndian(s[20..]).Should().Be(w * h * 4, "biSizeImage");
        BinaryPrimitives.ReadInt32LittleEndian(s[32..]).Should().Be(0, "biClrUsed");
        BinaryPrimitives.ReadInt32LittleEndian(s[36..]).Should().Be(0, "biClrImportant");

        // First stored row is the bottom one.
        s.Slice(40, 12).ToArray().Should().Equal([255, 255, 255, 255, 0, 0, 0, 255, 130, 129, 128, 255]);
        s.Slice(52, 12).ToArray().Should().Equal([0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255]);
    }

    [Fact]
    public void The_DIB_and_the_PNG_hold_the_same_pixels()
    {
        const int w = 101, h = 37;
        var rgba = ScreenshotPngDecoder.Picture(w, h, 11);
        var png = ScreenshotPngDecoder.Decode(PngEncoder.EncodeRgb(rgba, w, h)).Rgba;
        var dib = DibImage.FromRgba(rgba, w, h);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = (y * w + x) * 4;
            var d = 40 + ((h - 1 - y) * w + x) * 4;
            (dib[d + 2], dib[d + 1], dib[d], dib[d + 3]).Should().Be((png[p], png[p + 1], png[p + 2], (byte)255), $"pixel ({x}, {y})");
        }
    }

    /// <summary>
    /// The worker's cost per capture at 4K (3840×2160) and 1600×900: PNG encoding and the DIB. A hang guard, not a speed claim: the
    /// figures go to the test output (the 2026-11-29 measurements are recorded on <c>PngEncoder.Level</c>).
    /// </summary>
    [Fact]
    [Trait(TestKinds.Trait, TestKinds.Perf)]
    public void Encoding_a_4K_capture_costs_a_bounded_time_off_the_main_thread()
    {
        foreach (var (w, h) in new[] { (3840, 2160), (1600, 900) })
        foreach (var gradient in new[] { true, false })
        {
            var rgba = ScreenshotPngDecoder.Picture(w, h, 12, gradient);
            PngEncoder.EncodeRgb(rgba.AsSpan(0, 64 * 64 * 4), 64, 64); // JIT warm-up
            var sw = Stopwatch.StartNew();
            var png = PngEncoder.EncodeRgb(rgba, w, h);
            var pngMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var dib = DibImage.FromRgba(rgba, w, h);
            var dibMs = sw.Elapsed.TotalMilliseconds;
            _out.WriteLine($"{w}x{h} {(gradient ? "gradient+noise" : "random noise")}: PNG {pngMs:0} ms ({png.Length / 1e6:0.0} MB), DIB {dibMs:0} ms ({dib.Length / 1e6:0.0} MB)");
            ScreenshotPngDecoder.Decode(png).Width.Should().Be(w);
            pngMs.Should().BeLessThan(30_000, "a hang guard (≈ 30× the slowest Release measurement, room for Debug and load)");
            dibMs.Should().BeLessThan(5_000);
        }
    }
}
