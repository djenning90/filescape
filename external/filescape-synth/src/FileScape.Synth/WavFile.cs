using System.Buffers.Binary;

namespace FileScape.Synth;

/// <summary>The sample formats <see cref="WavFile"/> can write.</summary>
public enum WavFormat
{
    /// <summary>16-bit signed PCM (format tag 1).</summary>
    Pcm16,

    /// <summary>32-bit IEEE float (format tag 3, with a fact chunk), the samples exactly as rendered.</summary>
    Float32,
}

/// <summary>
/// Writes interleaved stereo samples (the synth's <see cref="SynthEngine.Render(Span{float})"/> output) as a RIFF/WAVE file:
/// 16-bit PCM for listening and sharing, or 32-bit IEEE float for exact comparisons (the float bytes are the rendered
/// samples, so two renders compare with <c>cmp</c>).
/// <para>Why it exists: offline rendering (the command line, the playground's export, the tests' listening samples) needs
/// one WAV writer instead of a copy in every host. Not for the audio thread: it allocates and does file I/O.</para>
/// <para>Size limit (synth 0.6, LIM): a RIFF file states its sizes in 32 bits, so a WAV holds at most ≈ 4 GiB of
/// samples: <see cref="MaxFrames"/> (16-bit: 1,073,741,814 frames, ≈ 6.76 h at 44.1 kHz; float: 536,870,905 frames,
/// ≈ 3.38 h). Longer data is refused with an <see cref="ArgumentException"/> before anything is written, instead of
/// a header whose sizes wrapped around.</para>
/// <para>What a change must preserve: 16-bit conversion is <c>round(clamp(x, −1, 1) · 32767)</c> (the tests' writer at the
/// extraction), so 16-bit renders before and after compare byte for byte; the float format writes the samples unchanged;
/// the header's bytes for any size that fits (unsigned 32-bit sizes).</para>
/// </summary>
public static class WavFile
{
    /// <summary>Channels written: the synth renders interleaved stereo.</summary>
    private const short Channels = 2;

    /// <summary>
    /// The most stereo frames one file of <paramref name="format"/> can hold: the RIFF size field (unsigned 32-bit) counts
    /// everything after itself, so the data may take what the 32 bits leave after the header (36 bytes for 16-bit PCM, 50
    /// for float with its fact chunk).
    /// </summary>
    public static long MaxFrames(WavFormat format)
    {
        var isFloat = format == WavFormat.Float32;
        long headerAfterRiffSize = 4 + (8 + (isFloat ? 18 : 16)) + (isFloat ? 12 : 0) + 8;
        return (uint.MaxValue - headerAfterRiffSize) / (Channels * (isFloat ? 4 : 2));
    }

    /// <summary>Why <paramref name="samples"/> interleaved samples do not fit one file of <paramref name="format"/> (<see cref="MaxFrames"/>), or null when they do.</summary>
    private static string? TooLong(int samples, int sampleRateHz, WavFormat format)
    {
        var frames = samples / Channels;
        if (frames <= MaxFrames(format)) return null;
        var hours = MaxFrames(format) / (double)Math.Max(1, sampleRateHz) / 3600;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{frames} frames do not fit one {format} WAV file: its 32-bit sizes hold at most {MaxFrames(format)} frames ({hours:0.##} h at {sampleRateHz} Hz); write shorter parts");
    }

    /// <summary>Writes <paramref name="interleaved"/> (left, right, left, …) at <paramref name="sampleRateHz"/> to <paramref name="path"/>.</summary>
    /// <exception cref="ArgumentException">More frames than one file holds (<see cref="MaxFrames"/>): refused before the file is created.</exception>
    public static void Write(string path, ReadOnlySpan<float> interleaved, int sampleRateHz, WavFormat format = WavFormat.Pcm16)
    {
        // Before the file is created: a refused render leaves no empty file.
        if (TooLong(interleaved.Length, sampleRateHz, format) is { } problem) throw new ArgumentException(problem, nameof(interleaved));
        using var file = File.Create(path);
        Write(file, interleaved, sampleRateHz, format);
    }

    /// <summary>Writes <paramref name="interleaved"/> (left, right, left, …) at <paramref name="sampleRateHz"/> to <paramref name="output"/>.</summary>
    /// <exception cref="ArgumentException">An odd number of samples, or more frames than one file holds (<see cref="MaxFrames"/>; nothing is written).</exception>
    public static void Write(Stream output, ReadOnlySpan<float> interleaved, int sampleRateHz, WavFormat format = WavFormat.Pcm16)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRateHz);
        if (interleaved.Length % Channels != 0) throw new ArgumentException("Interleaved stereo needs an even number of samples.", nameof(interleaved));
        if (TooLong(interleaved.Length, sampleRateHz, format) is { } tooLong) throw new ArgumentException(tooLong, nameof(interleaved));
        var frames = interleaved.Length / Channels;

        var isFloat = format == WavFormat.Float32;
        short bytesPerSample = isFloat ? (short)4 : (short)2;
        var dataBytes = (uint)((long)interleaved.Length * bytesPerSample);
        var fmtBytes = isFloat ? 18 : 16; // the float format carries cbSize = 0
        var factBytes = isFloat ? 12 : 0; // a non-PCM format has a fact chunk (frames per channel)
        using var w = new BinaryWriter(output, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write("RIFF"u8);
        w.Write((uint)(4 + (8 + fmtBytes) + factBytes + 8) + dataBytes);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(fmtBytes);
        w.Write(isFloat ? (short)3 : (short)1);
        w.Write(Channels);
        w.Write(sampleRateHz);
        w.Write(sampleRateHz * Channels * bytesPerSample);
        w.Write((short)(Channels * bytesPerSample));
        w.Write((short)(bytesPerSample * 8));
        if (isFloat)
        {
            w.Write((short)0);
            w.Write("fact"u8);
            w.Write(4);
            w.Write((uint)frames);
        }

        w.Write("data"u8);
        w.Write(dataBytes);
        Span<byte> b = stackalloc byte[4];
        foreach (var x in interleaved)
        {
            if (isFloat)
            {
                BinaryPrimitives.WriteSingleLittleEndian(b, x);
                w.Write(b);
            }
            else
            {
                w.Write((short)Math.Round(Math.Clamp(x, -1f, 1f) * 32767));
            }
        }
    }
}
