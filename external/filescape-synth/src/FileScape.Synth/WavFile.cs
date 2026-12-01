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
/// <para>What a change must preserve: 16-bit conversion is <c>round(clamp(x, −1, 1) · 32767)</c> (the tests' writer at the
/// extraction), so 16-bit renders before and after compare byte for byte; the float format writes the samples unchanged.</para>
/// </summary>
public static class WavFile
{
    /// <summary>Channels written: the synth renders interleaved stereo.</summary>
    private const short Channels = 2;

    /// <summary>Writes <paramref name="interleaved"/> (left, right, left, …) at <paramref name="sampleRateHz"/> to <paramref name="path"/>.</summary>
    public static void Write(string path, ReadOnlySpan<float> interleaved, int sampleRateHz, WavFormat format = WavFormat.Pcm16)
    {
        using var file = File.Create(path);
        Write(file, interleaved, sampleRateHz, format);
    }

    /// <summary>Writes <paramref name="interleaved"/> (left, right, left, …) at <paramref name="sampleRateHz"/> to <paramref name="output"/>.</summary>
    public static void Write(Stream output, ReadOnlySpan<float> interleaved, int sampleRateHz, WavFormat format = WavFormat.Pcm16)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRateHz);
        if (interleaved.Length % Channels != 0) throw new ArgumentException("Interleaved stereo needs an even number of samples.", nameof(interleaved));
        var isFloat = format == WavFormat.Float32;
        short bytesPerSample = isFloat ? (short)4 : (short)2;
        var dataBytes = interleaved.Length * bytesPerSample;
        var fmtBytes = isFloat ? 18 : 16; // the float format carries cbSize = 0
        var factBytes = isFloat ? 12 : 0; // a non-PCM format has a fact chunk (frames per channel)
        using var w = new BinaryWriter(output, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write("RIFF"u8);
        w.Write(4 + (8 + fmtBytes) + factBytes + 8 + dataBytes);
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
            w.Write(interleaved.Length / Channels);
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
