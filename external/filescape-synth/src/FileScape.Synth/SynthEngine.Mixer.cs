namespace FileScape.Synth;

/// <summary>The instrument layers of the procedural music, each with its own level (<see cref="SynthEngine.SetLayerLevel"/>).</summary>
public enum MusicLayer
{
    /// <summary>The kit and the percussion: kicks, snares, claps, hats, crashes, shakers, keystrokes, clockwork, toms, timpani, the heartbeat.</summary>
    Drums,

    /// <summary>The bass lines: plucked and held basses, the reese, the saw bass, the sub drop, and a pad's low root.</summary>
    Bass,

    /// <summary>The harmony: pads, chord stabs, arpeggios (the flight's too), strings, the harp, the arrival bells.</summary>
    Harmony,

    /// <summary>The melodies: the theme and its doublings, grace notes, counter-lines, motifs, the music box, second themes.</summary>
    Melody,
}

/// <summary>
/// The synth's mixer controls for a host that wants to play with the music (the playground, 2026-11-29, B6): a level per
/// instrument layer (<see cref="MusicLayer"/>) and a brightness (a low-pass over the whole output).
/// <para>Why it exists: the brief asks the playground for "useful instrument/effect controls"; the tempo, music level and
/// reverb return alone left no way to hear the drums, bass, harmony or melody on their own or the music darkened. Every
/// music note is tagged with its layer where it is scheduled (<c>Enqueue(MusicLayer, …)</c>; a written piece's notes by
/// their <see cref="Scores.SketchPart"/>, since review SA-1, 2026-11-30); risers, drop impacts, the
/// abyss's arrival (the hazard worlds' too) and every cue stay untagged and always play at their written level.</para>
/// <para>What a change must preserve: at the defaults (every layer at 1, <see cref="Brightness"/> 1) the synth gives
/// exactly the samples it always did (the gain is not even multiplied; the filter is not run), which the golden baseline
/// checks; FileScape never sets these. A layer level applies to notes scheduled after it is set (a held pad keeps the
/// level it started with); the brightness acts from the next block. Nothing allocates.</para>
/// </summary>
public partial class SynthEngine
{
    /// <summary>The loudest <see cref="SetLayerLevel"/> allows: twice the layer's written level.</summary>
    public const float MaxLayerLevel = 2f;

    /// <summary>The low-pass cutoff at <see cref="Brightness"/> 0, Hz: dark, but the bass and the pads' body still sound.</summary>
    private const float DarkestCutoffHz = 300f;

    /// <summary>The low-pass cutoff just under <see cref="Brightness"/> 1, Hz: near the top of hearing (at 1 the filter is off).</summary>
    private const float BrightestCutoffHz = 18000f;

    /// <summary>
    /// How far the filter's coefficient moves towards a new brightness each 64-frame block (0..1): ≈ 0.3, so a slider's
    /// jump settles in ≈ 10 blocks (15 ms) without a click.
    /// </summary>
    private const float BrightnessSmoothingPerBlock = 0.3f;

    /// <summary>How close the coefficient must come to the brightest one before the filter switches off at <see cref="Brightness"/> 1.</summary>
    private const float BrightnessOffTolerance = 1e-4f;

    private readonly float[] _layerLevels = [1f, 1f, 1f, 1f];
    private float _brightness = 1f;
    private bool _brightnessActive;
    private float _brightnessK;
    private float _toneL1, _toneL2, _toneR1, _toneR2;

    /// <summary>The level of <paramref name="layer"/>, linear (1, the default, is as written).</summary>
    public float LayerLevel(MusicLayer layer) => _layerLevels[LayerIndex(layer)];

    /// <summary>
    /// A creative control: sets <paramref name="layer"/>'s level, linear, 0 (silent) … <see cref="MaxLayerLevel"/>; a non-finite
    /// value resets it to 1. It applies to the layer's notes scheduled from now on. Set it between renders (an adapter's lock).
    /// </summary>
    public void SetLayerLevel(MusicLayer layer, float level) =>
        _layerLevels[LayerIndex(layer)] = float.IsFinite(level) ? Math.Clamp(level, 0f, MaxLayerLevel) : 1f;

    /// <summary>
    /// A creative control: the output's brightness, 0 (a two-pole low-pass at 300 Hz) … 1 (the default: no filter, the
    /// samples exactly as before). The cutoff is exponential in it (300 Hz → 18 kHz), so the slider sounds even. It filters
    /// everything (music, reverb and cues) before the master volume. Set it between renders (an adapter's lock).
    /// </summary>
    public float Brightness
    {
        get => _brightness;
        set => _brightness = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f;
    }

    private static int LayerIndex(MusicLayer layer)
    {
        if ((uint)layer > (uint)MusicLayer.Melody) throw new ArgumentOutOfRangeException(nameof(layer), layer, "not a music layer");
        return (int)layer;
    }

    /// <summary>Schedules a music note of <paramref name="layer"/> (see <see cref="Enqueue(long, NoteSpec)"/>), at the layer's level (an audition's voices, <see cref="PlayChord"/>, at unity).</summary>
    protected void Enqueue(MusicLayer layer, long frame, NoteSpec note)
    {
        var level = _layerLevels[(int)layer];
        if (level != 1f && !_audition) note = note with { Gain = note.Gain * level }; // at 1 the note is passed on untouched; an audition (PlayChord) is at unity
        Enqueue(frame, note);
    }

    /// <summary>The one-pole coefficient for a brightness below 1 (or the brightest, for 1).</summary>
    private float BrightnessCoefficient(float brightness)
    {
        var cutoffHz = DarkestCutoffHz * MathF.Pow(BrightestCutoffHz / DarkestCutoffHz, brightness);
        return 1f - MathF.Exp(-2f * MathF.PI * cutoffHz * _invRate);
    }

    /// <summary>
    /// The brightness filter over one block: folds the reverb's return into the dry mix and low-passes the sum (two
    /// one-pole stages per channel), leaving the wet buffers silent, so the output stage sums the same total. Does nothing
    /// at <see cref="Brightness"/> 1 once the filter has opened fully.
    /// </summary>
    private void ApplyBrightness(float[] mixL, float[] mixR, float[] wetL, float[] wetR, int n)
    {
        if (!_brightnessActive && _brightness >= 1f) return;
        var target = BrightnessCoefficient(_brightness);
        if (!_brightnessActive)
        {
            // Switching on: start from the open filter and the block's first sample, so nothing steps.
            _brightnessActive = true;
            _brightnessK = BrightnessCoefficient(1f);
            _toneL1 = _toneL2 = mixL[0] + wetL[0];
            _toneR1 = _toneR2 = mixR[0] + wetR[0];
        }

        _brightnessK += (target - _brightnessK) * BrightnessSmoothingPerBlock;
        var k = _brightnessK;
        float l1 = _toneL1, l2 = _toneL2, r1 = _toneR1, r2 = _toneR2;
        for (var i = 0; i < n; i++)
        {
            l1 += k * (mixL[i] + wetL[i] - l1);
            l2 += k * (l1 - l2);
            r1 += k * (mixR[i] + wetR[i] - r1);
            r2 += k * (r1 - r2);
            mixL[i] = l2;
            mixR[i] = r2;
            wetL[i] = 0;
            wetR[i] = 0;
        }

        (_toneL1, _toneL2, _toneR1, _toneR2) = (l1, l2, r1, r2);
        if (_brightness >= 1f && MathF.Abs(_brightnessK - target) < BrightnessOffTolerance) _brightnessActive = false;
    }
}
