using System.Runtime.CompilerServices;

namespace FileScape.Synth;

/// <summary>
/// FileScape Synth's engine: original synthesis from scratch in plain C# (no samples, no engine types), deterministic for
/// a seed, so it can be rendered offline and tested. It owns the voices, their scheduling, the mix and the written-score
/// player; it knows no game, place or composition (those come from a host or an optional music bank, such as
/// banks/FileScapeMusic, whose SkySynth derives from this class).
/// <para>
/// <b>Engine.</b> A pool of <see cref="MaxVoices"/> voices (sine, triangle, soft band-limited square, 2-operator FM bell,
/// state-variable-filtered noise, a polyBLEP saw stack of up to three detuned copies through a two-pole filter, the
/// analog "aurora" voice, and a drawbar organ of six harmonic sines) with ADSR envelopes, exact-duration pitch glides,
/// optional tone sweeps and vibrato; voice buses
/// (<see cref="SynthBusLayout"/>: one effects bus by default, more for a generator that fades its own groups); equal-power
/// pan; a light Freeverb-style reverb (4 combs + 2 allpasses per channel); a peak limiter followed by a soft clipper, so
/// every output sample satisfies |x| &lt; 1. Rendering is block-based (64 frames), allocation-free in steady state, and
/// deterministic for a seed. Not thread-safe: call everything from one thread (or under one lock, as the Godot adapter does).
/// </para>
/// <para>
/// <b>Written music.</b> <see cref="PlaySequence"/> plays a <see cref="Scores.Sequence"/> (imported or written music) with a
/// transport: pause, resume, stop, seek, a live tempo multiplier (<see cref="TempoScale"/>) and lane controls
/// (SynthEngine.Sequences.cs, docs/playback.md); <see cref="PlayScore"/> plays a host's <see cref="Scores.SketchScore"/>
/// through it, on the instrument library (<see cref="Scores.SketchInstrument"/>); <see cref="RenderSequence"/> and
/// <see cref="RenderScore(Scores.SketchScore, int, int)"/> render offline. The mixer controls (<see cref="SetMasterVolume"/>, <see cref="Mute"/>, <see cref="ReverbLevel"/>,
/// <see cref="Brightness"/>, <see cref="SetLayerLevel"/>) apply to every note.
/// </para>
/// <para>
/// <b>Generators (the extension surface).</b> A derived class adds generated music by overriding the render hooks
/// (<see cref="OnScheduleBlock"/>, <see cref="OnNotesStarted"/>, <see cref="OnBusGains"/>, called once per block at fixed
/// points) and using the protected low-level API: <see cref="Frame"/>, <see cref="NoteSpec"/>, <see cref="Enqueue(long, NoteSpec)"/>,
/// <see cref="StartVoice"/> and the <see cref="Voice"/> handle, <see cref="Voices"/>, <see cref="RemovePending"/>, the shared
/// generator (<see cref="NextSeed"/>, <see cref="Rand01"/>), the instrument helpers and <see cref="PlayWrittenNote"/>.
/// </para>
/// Time is the render cursor (<see cref="FramesRendered"/>): a note scheduled now starts at the next frame rendered.
/// <para>
/// What a change must preserve (the golden file checks it): the order of work in RenderBlock (a sequence's or score's
/// notes, then the generator's, then the sequence's due controls, then the due notes start, then the sequence's tempo
/// boundaries, then the generator's releases, then the voices render in slot order, then the
/// bus gains, then the buses mix in index order, the reverb, brightness, master, limiter and clipper); the single pending
/// list and its swap-remove order; one call of the generator per started voice; the bus a stolen voice's residual goes to.
/// </para>
/// </summary>
public partial class SynthEngine
{
    /// <summary>The default and intended sample rate, frames per second (the Godot generator's mix rate).</summary>
    public const int DefaultSampleRateHz = 44100;

    /// <summary>The default size of the voice pool (music and effects together); <see cref="VoiceCount"/> is an engine's own.</summary>
    public const int MaxVoices = 40;

    /// <summary>
    /// The largest voice pool an engine may ask for (<see cref="SynthEngine(int, int, int)"/>): enough for dense imported
    /// music (orchestral MIDI files hold 100+ notes at once with their release tails); each voice costs a little render
    /// time only while it sounds, and the pool is scanned per note started.
    /// </summary>
    public const int MaxVoiceLimit = 256;

    /// <summary>
    /// Voices the music may use at once; the rest are kept for effects. When the music's share is full, a new music note
    /// takes over the quietest music voice (never an effect's).
    /// </summary>
    public const int MaxMusicVoices = 28;

    /// <summary>
    /// Frames rendered per block (1.45 ms at 44.1 kHz): music is scheduled and group gains are ramped once per block, so
    /// every gain change must be slow compared with it. The reverb's delay lines are all longer than a block (see <see cref="Reverb"/>).
    /// </summary>
    private const int Block = 64;

    /// <summary>Envelope level (≈ −66 dB) below which a decaying or released voice is finished and frees its slot.</summary>
    private const float EndLevel = 0.0005f;

    /// <summary>Control-rate period in frames: envelopes, glides and FM index are computed every 16 frames and interpolated between.</summary>
    private const int ControlFrames = 16;

    /// <summary>
    /// The largest phase step any oscillator takes, cycles per frame (R2FIX-1): 0.45, the filters' ceiling (0.45 × the
    /// rate, just under Nyquist). A voice's frequency after glide, steering and vibrato, and each detuned saw copy's, is
    /// held here, so no note can push an oscillator past what the rate carries: above one cycle per frame the sine and
    /// soft-square phase ran off the end of its table (an exception on every later Render) and the polyBLEP saws and the
    /// triangle grew to full scale. At 44.1 kHz the cap is 19.8 kHz, above MIDI's top note (12.5 kHz), so it never acts
    /// on FileScape's music (the golden file is unchanged); at a low rate a note too high for it sounds at the cap. The
    /// voice keeps its true frequency (a glide or steer back down is exact); only the step rendered is held. The FM
    /// bell's modulator and the soft square's 3rd and 5th harmonics are wrapped whole-cycle and may alias, never break.
    /// </summary>
    internal const float MaxOscillatorCyclesPerFrame = 0.45f;

    /// <summary>Peak level above which the limiter pulls the output down (linear; the soft clipper above it catches the rest).</summary>
    private const float LimiterThreshold = 0.8f;
    private const float OutputGain = 1.6f; // voice gains are designed small; this sets the overall loudness

    // ---- smoothing times (T60: the time to close 99.9 % of a step, see Coef)
    /// <summary>T60 of a stolen voice's last sample as it fades through its group's residual: short, but a ramp, so a steal never clicks.</summary>
    private const float StolenVoiceResidualT60Seconds = 0.003f;

    /// <summary>T60 of the master volume and mute ramp: fast enough to feel instant, slow enough not to click.</summary>
    private const float MasterVolumeT60Seconds = 0.015f;

    /// <summary>T60 of the limiter's release after a peak (attack is instant): longer pumps less, shorter recovers loudness sooner.</summary>
    private const float LimiterReleaseT60Seconds = 0.2f;

    private readonly int _rate;
    private readonly float _invRate;
    private readonly int _busCount;
    private readonly int _effectsBus;
    private readonly Voice[] _voices;
    private readonly int _maxMusicVoices;
    private long _voicesStolen;
    private long _notesDropped;
    private readonly List<(long Frame, NoteSpec Note)> _pending = new(128);
    private readonly float[][] _gL;
    private readonly float[][] _gR;
    private readonly float[][] _gS;
    private readonly float[] _residualL;
    private readonly float[] _residualR;
    private readonly float _residualK;
    private readonly Reverb _reverb;
    private readonly float[] _mixL = new float[Block];
    private readonly float[] _mixR = new float[Block];
    private readonly float[] _mixS = new float[Block];
    private readonly float[] _wetL = new float[Block];
    private readonly float[] _wetR = new float[Block];
    private readonly float[] _voiceBuffer = new float[Block];
    private readonly float _masterK;
    private readonly float _limiterReleaseK;
    private readonly float _laneLevelK;
    private readonly float _laneBendK;

    private long _frame;
    private int _generation;
    private uint _noiseSeed;
    private float _masterVolume = 0.8f;
    private bool _muted;
    private float _masterGain;
    private float _limiterEnv;

    /// <summary>
    /// Creates an engine for a host's own music (<see cref="PlayScore"/>, written notes): silent until asked, one bus
    /// (the effects bus). Rates from 8 kHz; the seed chooses the noise (drums, breath) and nothing else in a score.
    /// </summary>
    /// <param name="seed">Chooses the noise; the same seed and calls give the same samples.</param>
    /// <param name="sampleRateHz">Frames per second (default 44 100).</param>
    public SynthEngine(int seed = 72, int sampleRateHz = DefaultSampleRateHz)
        : this(seed, sampleRateHz, SynthBusLayout.EffectsOnly)
    {
    }

    /// <summary>
    /// Creates an engine with a generator's bus layout (<paramref name="layout"/>): its bus count, and which bus is the
    /// effects bus (gain 1, never faded; a note without a bus goes there).
    /// </summary>
    /// <param name="seed">Chooses the noise; the same seed and calls give the same samples.</param>
    /// <param name="sampleRateHz">Frames per second (from 8000).</param>
    /// <param name="layout">The buses (see <see cref="SynthBusLayout"/>).</param>
    protected SynthEngine(int seed, int sampleRateHz, SynthBusLayout layout)
        : this(seed, sampleRateHz, layout, MaxVoices)
    {
    }

    /// <summary>
    /// Creates an engine for a host's own music with a voice pool of <paramref name="maxVoices"/> voices
    /// (1 … <see cref="MaxVoiceLimit"/>) instead of <see cref="MaxVoices"/>: for dense music (an
    /// imported orchestral file) whose notes would otherwise steal each other's tails. <see cref="VoicesStolen"/> and
    /// <see cref="NotesDropped"/> say whether the pool is big enough.
    /// </summary>
    /// <param name="seed">Chooses the noise; the same seed and calls give the same samples.</param>
    /// <param name="sampleRateHz">Frames per second (from 8000).</param>
    /// <param name="maxVoices">Voices in the pool, 1 … <see cref="MaxVoiceLimit"/>.</param>
    public SynthEngine(int seed, int sampleRateHz, int maxVoices)
        : this(seed, sampleRateHz, SynthBusLayout.EffectsOnly, maxVoices)
    {
    }

    /// <summary>
    /// Creates an engine with a generator's bus layout and a voice pool of <paramref name="maxVoices"/> voices (1 …
    /// <see cref="MaxVoiceLimit"/>). Music (any bus but the effects bus) may hold all but
    /// <see cref="MaxVoices"/> − <see cref="MaxMusicVoices"/> of them (at the default pool, <see cref="MaxMusicVoices"/>).
    /// </summary>
    protected SynthEngine(int seed, int sampleRateHz, SynthBusLayout layout, int maxVoices)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRateHz, 8000);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxVoices, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxVoices, MaxVoiceLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(layout.BusCount, 1, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfNegative(layout.EffectsBus, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layout.EffectsBus, layout.BusCount, nameof(layout));
        _rate = sampleRateHz;
        _invRate = 1f / sampleRateHz;
        _busCount = layout.BusCount;
        _effectsBus = layout.EffectsBus;
        _gL = new float[_busCount][];
        _gR = new float[_busCount][];
        _gS = new float[_busCount][];
        _residualL = new float[_busCount];
        _residualR = new float[_busCount];
        // Knuth's multiplicative hash spreads neighbouring seeds; | 1 keeps the generator state odd, hence never zero
        // (an xorshift voice seeded with 0 would stay silent forever).
        _noiseSeed = (uint)seed * 2654435761u | 1u;
        _voices = new Voice[maxVoices];
        for (var i = 0; i < maxVoices; i++) _voices[i] = new Voice();
        // The effects' reserve is the default pool's (12 voices) whatever the pool's size, at least one voice for music.
        _maxMusicVoices = Math.Max(1, maxVoices - (MaxVoices - MaxMusicVoices));
        for (var g = 0; g < _busCount; g++)
        {
            _gL[g] = new float[Block];
            _gR[g] = new float[Block];
            _gS[g] = new float[Block];
        }

        // Per-frame coefficients: Coef is the decay multiplier per frame; 1 − Coef is the fraction of the gap closed per frame.
        _residualK = Coef(StolenVoiceResidualT60Seconds);
        _masterK = 1f - Coef(MasterVolumeT60Seconds);
        _limiterReleaseK = 1f - Coef(LimiterReleaseT60Seconds);
        _laneLevelK = 1f - Coef(LaneLevelT60Seconds);
        _laneBendK = 1f - Coef(LaneBendT60Seconds);
        _reverb = new Reverb(sampleRateHz);
        _masterGain = _masterVolume;
        // Runs the class's static initialisers (the 2049-entry sine table, 8 KB) here, on the thread that builds an engine,
        // not lazily inside the first Render that sounds a voice: Render must never allocate, even once per process.
        RuntimeHelpers.RunClassConstructor(typeof(SynthEngine).TypeHandle);
    }

    /// <summary>Frames per second of the output.</summary>
    public int SampleRateHz => _rate;

    /// <summary>The render cursor: frames rendered so far (the time base of every call).</summary>
    public long FramesRendered => _frame;

    /// <summary>The render cursor for a generator: the first frame of the block being rendered (or of the next one between renders).</summary>
    protected long Frame => _frame;

    /// <summary>One frame's duration, seconds (1 / <see cref="SampleRateHz"/>).</summary>
    protected float SecondsPerFrame => _invRate;

    /// <summary>The effects bus: gain 1, never faded; notes scheduled without a bus (<c>Group == -1</c>) play there.</summary>
    protected int EffectsBus => _effectsBus;

    /// <summary>The voice pool in slot order (the order voices render and are stolen in), for a generator that releases its own.</summary>
    protected ReadOnlySpan<Voice> Voices => _voices;

    /// <summary>The slowest <see cref="TempoScale"/>: half the written tempo.</summary>
    public const float MinTempoScale = 0.5f;

    /// <summary>The fastest <see cref="TempoScale"/>: twice the written tempo.</summary>
    public const float MaxTempoScale = 2f;

    private float _tempoScale = 1f;

    /// <summary>
    /// A creative control (the playground's tempo slider): the playback tempo multiplier, clamped to
    /// <see cref="MinTempoScale"/>…<see cref="MaxTempoScale"/> (a non-finite value resets it to 1). The music keeps its
    /// own tempo changes and its pitch; only how fast its time passes changes. 1, the default, is the written tempo and
    /// changes no sample. A sequence or score playing (<see cref="PlaySequence"/>, <see cref="PlayScore"/>) takes it at the
    /// first beat of its tempo map after the notes already queued (≈ 70 ms ahead; docs/playback.md); a generator says when
    /// its music takes it in <see cref="OnTempoScaleChanged"/>. Set it between renders (an adapter's lock).
    /// </summary>
    public float TempoScale
    {
        get => _tempoScale;
        set
        {
            var scale = float.IsFinite(value) ? Math.Clamp(value, MinTempoScale, MaxTempoScale) : 1f;
            if (scale == _tempoScale) return;
            _tempoScale = scale;
            SequenceTempoChanged(); // the engine's sequence transport (SynthEngine.Sequences.cs): from its next beat after the horizon
            OnTempoScaleChanged();
        }
    }

    /// <summary>Called after <see cref="TempoScale"/> changes (between renders); the base does nothing.</summary>
    protected virtual void OnTempoScaleChanged()
    {
    }

    /// <summary>The most <see cref="ReverbLevel"/> allows: twice the hall's usual return.</summary>
    public const float MaxReverbLevel = 2f;

    private float _reverbLevel = 1f;

    /// <summary>
    /// A creative control (the playground, 2026-11-29): the reverb's return level, linear, 0 (dry) … <see cref="MaxReverbLevel"/>;
    /// 1, the default, is the mix as written and gives exactly the samples it always did (FileScape never sets it). The
    /// sends into the hall are unchanged, so it acts at once and its tail follows. Set it between renders (an adapter's lock).
    /// </summary>
    public float ReverbLevel
    {
        get => _reverbLevel;
        set => _reverbLevel = float.IsFinite(value) ? Math.Clamp(value, 0f, MaxReverbLevel) : 1f;
    }

    /// <summary>The size of this engine's voice pool (<see cref="MaxVoices"/> unless the engine was made with another).</summary>
    public int VoiceCount => _voices.Length;

    /// <summary>
    /// Notes that took over a sounding voice because the pool (or the music's share of it) was full, since the engine was
    /// made (for diagnostics: a steal fades the old voice in ≈ 3 ms, so a busy passage loses tails, not attacks).
    /// </summary>
    public long VoicesStolen => _voicesStolen;

    /// <summary>
    /// Notes that found no voice at all and were not played (every voice had only just started in the same block), since
    /// the engine was made: an audible loss, so a host can tell a dense piece needs a bigger pool.
    /// </summary>
    public long NotesDropped => _notesDropped;

    /// <summary>Voices sounding now (for diagnostics).</summary>
    public int ActiveVoices
    {
        get
        {
            var n = 0;
            foreach (var v in _voices) if (v.Active) n++;
            return n;
        }
    }


    /// <summary>Voices sounding now on any bus but the effects bus (at most <see cref="MaxMusicVoices"/> in the default pool).</summary>
    public int ActiveMusicVoices
    {
        get
        {
            var n = 0;
            foreach (var v in _voices) if (v.Active && v.Group != _effectsBus) n++;
            return n;
        }
    }

    /// <summary>
    /// The generated music's level relative to its designed level, 0..1 (default 1): a generator applies it to its own
    /// buses (<see cref="OnBusGains"/>); a score (<see cref="PlayScore"/>) and the effects bus ignore it.
    /// </summary>
    public float MusicVolume { get; set; } = 1f;

    /// <summary>Overall output level 0..1 (linear amplitude; default 0.8), smoothed over ≈ 15 ms.</summary>
    public void SetMasterVolume(float volume01) => _masterVolume = Clamp01(volume01);

    /// <summary>Silences (or restores) the output with a short ramp; music time keeps running.</summary>
    public void Mute(bool muted) => _muted = muted;

    /// <summary>
    /// Prepares anything slow ahead of real time: the Godot adapter calls it in <c>_Ready</c>, outside its audio lock and
    /// possibly while its audio thread renders, so an override must touch nothing <see cref="Render(Span{float})"/> uses
    /// (the FileScape bank builds its static written pieces). The engine itself needs nothing.
    /// </summary>
    public virtual void Prepare()
    {
    }

    /// <summary>
    /// The state as a JSON object for diagnostics and probes (the Godot adapter's <c>MusicStateJson</c>): the engine's
    /// voices, music voices and frames rendered; a generator reports its own.
    /// </summary>
    public virtual string DescribeStateJson() =>
        FormattableString.Invariant($"{{\"voices\":{ActiveVoices},\"musicVoices\":{ActiveMusicVoices},\"frames\":{FramesRendered}}}");

    // ---------------------------------------------------------------- generator hooks

    /// <summary>
    /// Called once per block after a host score's notes were queued and before due notes start: a generator schedules
    /// its notes due before <paramref name="blockEnd"/> here (it may also start or release voices and drop pending notes).
    /// </summary>
    protected virtual void OnScheduleBlock(long blockEnd)
    {
    }

    /// <summary>Called once per block after due notes started and before any voice renders: a generator releases stale voices here.</summary>
    protected virtual void OnNotesStarted(long blockEnd)
    {
    }

    /// <summary>
    /// Called once per block after the voices rendered: the gain of every bus at the block's start
    /// (<paramref name="atStart"/>) and end (<paramref name="atEnd"/>), ramped linearly between. The engine has set the
    /// effects bus to 1 and every other bus to 0 (a bus at 0 throughout is skipped and its stolen-voice residual dropped).
    /// </summary>
    protected virtual void OnBusGains(Span<float> atStart, Span<float> atEnd, int frames)
    {
    }


    // ---------------------------------------------------------------- rendering

    /// <summary>Renders the next <paramref name="frames"/> frames as interleaved stereo (L, R, L, R, …), each |x| &lt; 1.</summary>
    public float[] Render(int frames)
    {
        var buffer = new float[Math.Max(0, frames) * 2];
        Render(buffer);
        return buffer;
    }

    /// <summary>Renders <c>interleavedStereo.Length / 2</c> frames into the span (allocation-free).</summary>
    public void Render(Span<float> interleavedStereo)
    {
        var frames = interleavedStereo.Length / 2;
        var offset = 0;
        while (offset < frames)
        {
            var n = Math.Min(Block, frames - offset);
            RenderBlock(interleavedStereo.Slice(offset * 2, n * 2), n);
            offset += n;
        }
    }

    /// <summary>
    /// Renders one block of at most <see cref="Block"/> frames: queues a host score's notes due in it, lets a generator
    /// schedule its own (<see cref="OnScheduleBlock"/>), starts due notes, lets the generator release stale voices
    /// (<see cref="OnNotesStarted"/>), renders every voice into its bus, applies the bus gains (<see cref="OnBusGains"/>:
    /// the effects bus at 1, a generator's fades on its own), the reverb, the master volume, the limiter and the soft
    /// clipper, then advances the render cursor. This order is the samples' (the golden file).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RenderBlock(Span<float> output, int n)
    {
        var blockEnd = _frame + n;
        if (_seqState == Scores.SequenceState.Playing) FeedSequence(); // a host's sequence or score (SynthEngine.Sequences.cs), queued before the block's generated music as offline
        OnScheduleBlock(blockEnd);
        if (_ctlCount > 0) ApplyDueControls(blockEnd); // the sequence's level and bend controls due in this block, before its notes start
        StartDueNotes(blockEnd);
        if (_segCount > 1 && _seqState == Scores.SequenceState.Playing) CrossTempoBoundaries(blockEnd); // a tempo change reached: rescale the holds
        OnNotesStarted(blockEnd);

        for (var g = 0; g < _busCount; g++)
        {
            Array.Clear(_gL[g], 0, n);
            Array.Clear(_gR[g], 0, n);
            Array.Clear(_gS[g], 0, n);
        }

        foreach (var v in _voices)
        {
            if (v.Active) RenderVoice(v, n, _gL[v.Group], _gR[v.Group], _gS[v.Group]);
        }

        // Bus gains at the block's start and end (linear inside: all ramps are slow compared with 64 frames).
        Span<float> g0 = stackalloc float[_busCount];
        Span<float> g1 = stackalloc float[_busCount];
        g0[_effectsBus] = 1f;
        g1[_effectsBus] = 1f;
        OnBusGains(g0, g1, n);

        var mixL = _mixL;
        var mixR = _mixR;
        var mixS = _mixS;
        Array.Clear(mixL, 0, n);
        Array.Clear(mixR, 0, n);
        Array.Clear(mixS, 0, n);
        var invN = 1f / n;
        var residualK = _residualK;
        for (var g = 0; g < _busCount; g++)
        {
            var gain = g0[g];
            var dGain = (g1[g] - g0[g]) * invN;
            var rl = _residualL[g];
            var rr = _residualR[g];
            var hasResidual = rl != 0 || rr != 0;
            if (gain == 0 && dGain == 0)
            {
                _residualL[g] = _residualR[g] = 0;
                continue;
            }

            var gl = _gL[g];
            var gr = _gR[g];
            var gs = _gS[g];
            for (var i = 0; i < n; i++)
            {
                var l = gl[i];
                var r = gr[i];
                if (hasResidual)
                {
                    l += rl;
                    r += rr;
                    rl *= residualK;
                    rr *= residualK;
                }

                mixL[i] += l * gain;
                mixR[i] += r * gain;
                mixS[i] += gs[i] * gain;
                gain += dGain;
            }

            // Snap an inaudible residual (−140 dB) to zero, so the per-sample residual path switches off again.
            _residualL[g] = MathF.Abs(rl) < 1e-7f ? 0 : rl;
            _residualR[g] = MathF.Abs(rr) < 1e-7f ? 0 : rr;
        }

        _reverb.Process(mixS, _wetL, _wetR, n);
        if (_reverbLevel != 1f)
        {
            // The playground's reverb control; at the default (1) the wet signal is left exactly as it was.
            for (var i = 0; i < n; i++)
            {
                _wetL[i] *= _reverbLevel;
                _wetR[i] *= _reverbLevel;
            }
        }

        ApplyBrightness(mixL, mixR, _wetL, _wetR, n); // the playground's brightness (SynthEngine.Mixer.cs); off by default

        var masterTarget = _muted ? 0f : _masterVolume;
        var masterGain = _masterGain;
        var masterK = _masterK;
        var env = _limiterEnv;
        var releaseK = _limiterReleaseK;
        var wetL = _wetL;
        var wetR = _wetR;
        var bad = false;
        for (var i = 0; i < n; i++)
        {
            masterGain += (masterTarget - masterGain) * masterK;
            var l = (mixL[i] + wetL[i]) * masterGain * OutputGain;
            var r = (mixR[i] + wetR[i]) * masterGain * OutputGain;
            if (!float.IsFinite(l) || !float.IsFinite(r))
            {
                // A defensive mute: a NaN or infinity never reaches the speakers, and the reverb (which would recirculate it) is cleared below.
                l = r = 0;
                bad = true;
            }

            // Peak limiter (instant attack, 0.2 s release) then a soft clipper: never |x| ≥ 1.
            var peak = MathF.Max(MathF.Abs(l), MathF.Abs(r));
            if (peak > env) env = peak;
            else env += (peak - env) * releaseK;
            if (env > LimiterThreshold)
            {
                var reduce = LimiterThreshold / env;
                l *= reduce;
                r *= reduce;
            }

            output[i * 2] = SoftClip(l);
            output[i * 2 + 1] = SoftClip(r);
        }

        if (bad) _reverb.Clear();
        _masterGain = masterGain;
        _limiterEnv = env;
        _frame = blockEnd;
    }

    /// <summary>
    /// Renders one voice into its group's buffers. Envelope, glide, level and FM index run at a control rate of
    /// <see cref="ControlFrames"/> frames (0.36 ms) and are interpolated linearly inside; the oscillators and filters run
    /// per frame, in one tight loop per waveform.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RenderVoice(Voice v, int n, float[] bufL, float[] bufR, float[] bufS)
    {
        var start = v.Delay;
        v.Delay = 0;
        var wave = v.Wave;
        if (wave == Wave.Noise) v.UpdateFilter(n);
        var table = SineTable;
        var invRate = _invRate;
        var mono = _voiceBuffer;

        // Everything the loops touch lives in locals (fast in Debug builds too) and is written back afterwards.
        float phase = v.Phase, modPhase = v.ModPhase, freq = v.FreqHz, env = v.Env, level = v.Level;
        float lp = v.ToneState, lpA = v.ToneA, fmIndex = v.FmIndex, fmRatio = v.FmRatio;
        var stage = v.Stage;
        int hold = v.HoldRemaining, glide = v.GlideRemaining;
        var noise = v.NoiseState;
        float fk = v.FilterK, a1 = v.A1, a2 = v.A2, a3 = v.A3, ic1 = v.Ic1, ic2 = v.Ic2;
        var lowpass = v.Lowpass;
        float lp2 = v.ToneState2, toneHz = v.ToneHz, vibPhase = v.VibPhase;
        var toneRemaining = v.ToneRemaining;
        var done = false;
        var i = start;
        while (i < n && !done)
        {
            var m = Math.Min(ControlFrames, n - i);
            var full = m == ControlFrames;

            // Control rate: where the envelope, level, pitch and FM index will be at the end of these m frames.
            var envEnd = env;
            switch (stage)
            {
                case Stage.Attack:
                    envEnd = env + v.AttackInc * m;
                    if (envEnd >= 1f)
                    {
                        envEnd = 1f;
                        stage = Stage.Decay;
                    }

                    break;
                case Stage.Decay:
                    envEnd = v.Sustain + (env - v.Sustain) * (full ? v.DecayCoefControl : MathF.Pow(v.DecayCoef, m));
                    if (v.Sustain <= 0f && envEnd < EndLevel) done = true;
                    break;
                default:
                    envEnd = env * (full ? v.ReleaseCoefControl : MathF.Pow(v.ReleaseCoef, m));
                    if (envEnd < EndLevel) done = true;
                    break;
            }

            if (hold > 0)
            {
                hold -= m;
                if (hold <= 0)
                {
                    hold = 0;
                    stage = Stage.Release;
                }
            }

            if (glide > 0)
            {
                var s = Math.Min(m, glide);
                freq *= s == ControlFrames ? v.GlideRatioControl : MathF.Pow(v.GlideRatio, s);
                glide -= s;
            }

            if (v.FreqK > 0)
            {
                // Steered pitch (SetFreqTarget): exponential smoothing in log frequency, so a fall sounds even across octaves.
                freq *= MathF.Pow(v.FreqTarget / freq, full ? v.FreqKControl : 1f - MathF.Pow(1f - v.FreqK, m));
            }

            if (toneRemaining > 0)
            {
                // A tone sweep: the filter's cutoff moves by a constant ratio per frame, its coefficient recomputed per control period.
                var s = Math.Min(m, toneRemaining);
                toneHz *= s == ControlFrames ? v.ToneRatioControl : MathF.Pow(v.ToneRatio, s);
                toneRemaining -= s;
                lpA = 1f - MathF.Exp(-2f * MathF.PI * toneHz * invRate);
            }

            if (v.VibRising) v.AdvanceVibratoOnset(m); // a delayed vibrato (SynthEngine.Articulation.cs); off for every older sound
            var vib = 1f;
            if (v.VibDepth > 0)
            {
                vibPhase += v.VibInc * m;
                if (vibPhase >= 1f) vibPhase -= (int)vibPhase;
                vib = 1f + v.VibDepth * MathF.Sin(2f * MathF.PI * vibPhase);
            }

            var levelEnd = v.LevelK != 0 ? level + (v.LevelTarget - level) * (1f - MathF.Pow(1f - v.LevelK, m)) : level;
            float amp, dAmp;
            if (v.TremDepth > 0f)
            {
                // A bowed tremolo (SynthEngine.Articulation.cs): the level dips with each stroke; off for every older sound.
                (amp, dAmp) = v.Tremolo(env * level, envEnd * levelEnd, m);
            }
            else
            {
                amp = env * level;
                dAmp = (envEnd * levelEnd - amp) / m;
            }

            var inc = MathF.Min(freq * vib * invRate, MaxOscillatorCyclesPerFrame); // R2FIX-1: never past the rate
            var end = i + m;

            switch (wave)
            {
                case Wave.Sine:
                    for (; i < end; i++)
                    {
                        var t = phase * TableSize;
                        var j = (int)t;
                        var x = table[j] + (table[j + 1] - table[j]) * (t - j);
                        phase += inc;
                        if (phase >= 1f) phase -= 1f;
                        lp += lpA * (x - lp);
                        mono[i] = lp * amp;
                        amp += dAmp;
                    }

                    break;
                case Wave.Triangle:
                    for (; i < end; i++)
                    {
                        var x = 4f * MathF.Abs(phase - 0.5f) - 1f;
                        phase += inc;
                        if (phase >= 1f) phase -= 1f;
                        lp += lpA * (x - lp);
                        mono[i] = lp * amp;
                        amp += dAmp;
                    }

                    break;
                case Wave.SoftSquare:
                    // Odd harmonics 1, 3, 5 with gentle weights: square-ish, band-limited for every note we play.
                    for (; i < end; i++)
                    {
                        var t = phase * TableSize;
                        var j = (int)t;
                        var x = table[j] + (table[j + 1] - table[j]) * (t - j);
                        var f = phase * 3f;
                        t = (f - (int)f) * TableSize;
                        j = (int)t;
                        x += 0.26f * (table[j] + (table[j + 1] - table[j]) * (t - j));
                        f = phase * 5f;
                        t = (f - (int)f) * TableSize;
                        j = (int)t;
                        x += 0.1f * (table[j] + (table[j + 1] - table[j]) * (t - j));
                        phase += inc;
                        if (phase >= 1f) phase -= 1f;
                        lp += lpA * (0.8f * x - lp);
                        mono[i] = lp * amp;
                        amp += dAmp;
                    }

                    break;
                case Wave.Bell:
                {
                    // 2-operator FM (phase modulation); the modulator's index decays faster than the note.
                    var fmEnd = fmIndex * (full ? v.FmIndexCoefControl : MathF.Pow(v.FmIndexCoef, m));
                    var depth = fmIndex * (1f / (2f * MathF.PI));
                    var dDepth = (fmEnd - fmIndex) * (1f / (2f * MathF.PI)) / m;
                    var modInc = inc * fmRatio;
                    // Whole cycles added so the modulated phase never goes below 0 (it indexes the table). 1 for a depth under one
                    // cycle (an index under 2π: every instrument as voiced); a brightness of 4 takes the glass's past it.
                    var lift = 1f + (int)depth;
                    for (; i < end; i++)
                    {
                        var t = modPhase * TableSize;
                        var j = (int)t;
                        var f = phase + lift + (table[j] + (table[j + 1] - table[j]) * (t - j)) * depth; // depth only falls, so f ≥ 0
                        t = (f - (int)f) * TableSize;
                        j = (int)t;
                        var x = table[j] + (table[j + 1] - table[j]) * (t - j);
                        phase += inc;
                        if (phase >= 1f) phase -= 1f;
                        modPhase += modInc;
                        if (modPhase >= 1f) modPhase -= (int)modPhase;
                        depth += dDepth;
                        lp += lpA * (x - lp);
                        mono[i] = lp * amp;
                        amp += dAmp;
                    }

                    fmIndex = fmEnd;
                    break;
                }

                case Wave.Saw:
                {
                    // Up to three detuned polyBLEP saws (the third weighted 0 for a pair), scaled by 1/√copies, through two
                    // one-pole low-passes in series (12 dB per octave: a sweep of it is a recognisable filter opening).
                    float p0 = v.U0, p1 = v.U1, p2 = v.U2;
                    float i0 = inc * v.D0, i1 = CopyIncrement(inc, v.D1), i2 = CopyIncrement(inc, v.D2); // D0 = 1; a copy detuned up may pass
                    float w2 = v.W2, norm = v.UnisonNorm;
                    var single = v.D1 == 1f && w2 == 0f;
                    for (; i < end; i++)
                    {
                        var x = BlepSaw(p0, i0);
                        p0 += i0;
                        if (p0 >= 1f) p0 -= 1f;
                        if (!single)
                        {
                            x += BlepSaw(p1, i1) + w2 * BlepSaw(p2, i2);
                            p1 += i1;
                            if (p1 >= 1f) p1 -= 1f;
                            p2 += i2;
                            if (p2 >= 1f) p2 -= 1f;
                        }

                        lp += lpA * (x * norm - lp);
                        lp2 += lpA * (lp - lp2);
                        mono[i] = lp2 * amp;
                        amp += dAmp;
                    }

                    v.U0 = p0;
                    v.U1 = p1;
                    v.U2 = p2;
                    break;
                }

                case Wave.Drawbar:
                    i = RenderDrawbar(v, i, end, inc, amp, dAmp, mono, ref phase, ref lp, lpA); // SynthEngine.GeneralInstruments.cs
                    break;

                case Wave.Analog:
                    // AD-79: the saw stack, driven, into a resonant low-pass whose cutoff follows the filter envelope (SynthEngine.Analog.cs).
                    i = RenderAnalog(v, i, end, inc, amp, dAmp, stage == Stage.Release, mono);
                    ic1 = v.Ic1; // the filter's state lives in the voice; keep the write-back below from restoring the old one
                    ic2 = v.Ic2;
                    break;

                default:
                    // White noise (xorshift) through a topology-preserving state-variable filter.
                    for (; i < end; i++)
                    {
                        noise ^= noise << 13;
                        noise ^= noise >> 17;
                        noise ^= noise << 5;
                        var w = (int)noise * (1f / 2147483648f); // the state as a signed int, scaled by 2^-31 to −1…1
                        var v3 = w - ic2;
                        var v1 = a1 * ic1 + a2 * v3;
                        var v2 = ic2 + a2 * ic1 + a3 * v3;
                        ic1 = 2f * v1 - ic1;
                        ic2 = 2f * v2 - ic2;
                        var x = lowpass ? v2 : fk * v1 * 1.6f; // normalised band-pass (unity peak), lifted to match the low-pass
                        lp += lpA * (x - lp);
                        mono[i] = lp * amp;
                        amp += dAmp;
                    }

                    break;
            }

            env = envEnd;
            level = levelEnd;
        }

        // Equal-power pan into the group's dry buffers, and the reverb send.
        float panL = v.PanL, panR = v.PanR, send = v.Send;
        for (var k = start; k < i; k++)
        {
            var y = mono[k];
            bufL[k] += y * panL;
            bufR[k] += y * panR;
            bufS[k] += y * send;
        }

        var last = i > start ? mono[i - 1] : 0f;
        v.LastL = last * panL;
        v.LastR = last * panR;
        v.Phase = phase;
        v.ModPhase = modPhase;
        v.FreqHz = freq;
        v.Env = env;
        v.Level = level;
        v.ToneState = lp;
        v.FmIndex = fmIndex;
        v.Stage = stage;
        v.HoldRemaining = hold;
        v.GlideRemaining = glide;
        v.NoiseState = noise;
        v.Ic1 = ic1;
        v.Ic2 = ic2;
        v.ToneA = lpA;
        v.ToneState2 = lp2;
        v.ToneHz = toneHz;
        v.ToneRemaining = toneRemaining;
        v.VibPhase = vibPhase;
        if (done) v.Active = false;
    }

    /// <summary>
    /// A detuned saw copy's phase step: <paramref name="inc"/> × <paramref name="detune"/>, held at
    /// <see cref="MaxOscillatorCyclesPerFrame"/> (R2FIX-1; a copy detuned up can pass it: copy 1, or copy 2 for a negative detune).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float CopyIncrement(float inc, float detune) => MathF.Min(inc * detune, MaxOscillatorCyclesPerFrame);

    /// <summary>
    /// A naive sawtooth (−1…1 over a phase in cycles) with the polyBLEP correction around its reset: the two-sample
    /// polynomial step residual that removes most of the aliasing of the jump, cheaply (<paramref name="dt"/> is the phase increment).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float BlepSaw(float p, float dt)
    {
        var x = 2f * p - 1f;
        if (p < dt)
        {
            var t = p / dt;
            x -= t + t - t * t - 1f;
        }
        else if (p > 1f - dt)
        {
            var t = (p - 1f) / dt;
            x -= t * t + t + t + 1f;
        }

        return x;
    }

    // ---------------------------------------------------------------- voices and scheduling

    /// <summary>
    /// Schedules a note to start at <paramref name="frame"/> (never earlier than the render cursor); a note without a group
    /// (<c>Group == -1</c>, the <see cref="NoteSpec.Tone"/> default) plays on the effects bus.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The note's <c>Group</c> is neither −1 nor a bus of the layout (nothing is queued).</exception>
    protected void Enqueue(long frame, NoteSpec note)
    {
        if ((uint)note.Group >= (uint)_busCount) note = CheckedBus(note);
        if (_shaping) note = Shaped(note); // a written note's expression and the overrides (SynthEngine.Scores.cs, .Envelopes.cs); off for everything else
        if (_tagPlayback != 0) note = TagSequenceVoice(note); // a sequence note's voice (SynthEngine.Sequences.cs): its lane's tag and the note's gain
        if (_audition) note = note with { Audition = true }; // an audition's voice (SynthEngine.Envelopes.cs), so StopAuditions finds it
        _pending.Add((Math.Max(frame, _frame), note));
    }

    /// <summary>Starts every pending note due before <paramref name="blockEnd"/>, each at its own offset into the block (swap-remove: order is not kept).</summary>
    private void StartDueNotes(long blockEnd)
    {
        for (var i = 0; i < _pending.Count;)
        {
            var (frame, note) = _pending[i];
            if (frame < blockEnd)
            {
                if (note.Playback != 0) StartSequenceVoice(frame, note); // at its lane's live level and bend (SynthEngine.Sequences.cs)
                else StartVoice(note, (int)(frame - _frame));
                _pending[i] = _pending[^1];
                _pending.RemoveAt(_pending.Count - 1);
            }
            else
            {
                i++;
            }
        }
    }

    /// <summary>
    /// Starts a note on a free voice, or steals one: music may only take the quietest music voice once it holds
    /// <see cref="MaxMusicVoices"/>, so effects always find room; an effect takes the quietest voice of any kind. A voice
    /// started in this same pass is never stolen; "quietest" is <see cref="StealLevel"/> (a sequence note waiting at its
    /// lane's level 0 counts at its own level). Returns null when the note is dropped. A note without a group
    /// (<c>Group == -1</c>) plays on the effects bus, as with <see cref="Enqueue"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The note's <c>Group</c> is neither −1 nor a bus of the layout (no voice is touched).</exception>
    protected Voice? StartVoice(NoteSpec note, int delay)
    {
        if ((uint)note.Group >= (uint)_busCount) note = CheckedBus(note); // −1 (and a bad bus) only: the usual note is not copied
        var music = note.Group != _effectsBus;
        Voice? slot = null;
        var musicCount = 0;
        foreach (var v in _voices)
        {
            if (!v.Active) slot ??= v;
            else if (v.Group != _effectsBus) musicCount++;
        }

        if (music && (musicCount >= _maxMusicVoices || slot == null))
        {
            // The music's share is full: take over the quietest music voice (never an effect's).
            slot = null;
            var quietest = float.MaxValue;
            foreach (var v in _voices)
            {
                if (!v.Active || v.Group == _effectsBus) continue;
                if (v.Stage == Stage.Attack && v.Env == 0f) continue; // started this pass: never steal a note that has not sounded
                var loud = StealLevel(v); // a sequence note waiting at level 0 is not a tail (SynthEngine.Sequences.cs)
                if (loud < quietest)
                {
                    quietest = loud;
                    slot = v;
                }
            }

            if (slot == null)
            {
                _notesDropped++;
                return null;
            }

            _voicesStolen++;
            _residualL[slot.Group] += slot.LastL;
            _residualR[slot.Group] += slot.LastR;
        }
        else if (slot == null)
        {
            // Steal the quietest voice; its last output decays through the group's residual, so the cut never clicks.
            var best = float.MaxValue;
            foreach (var v in _voices)
            {
                if (v.Stage == Stage.Attack && v.Env == 0f) continue; // started this pass
                var loud = StealLevel(v);
                if (loud < best)
                {
                    best = loud;
                    slot = v;
                }
            }

            if (slot == null)
            {
                _notesDropped++; // every voice has only just started: drop this note
                return null;
            }

            _voicesStolen++;
            _residualL[slot.Group] += slot.LastL;
            _residualR[slot.Group] += slot.LastR;
        }

        slot!.Start(note, delay, _rate, ++_generation, NextSeed());
        TapStartedVoice(note, slot, delay); // the note tap (SynthEngine.Clock.cs): a struct write, no sound changes
        return slot;
    }

    /// <summary>
    /// The note with its bus checked (BOUNDARY-1): −1 becomes the effects bus; any other value must be a bus of the layout
    /// (0 … bus count − 1), or the call that names it throws before anything changes, so a generator's mistake is reported
    /// where it is made instead of leaving a voice that would index the bus mix out of range on every block.
    /// </summary>
    private NoteSpec CheckedBus(in NoteSpec note)
    {
        if (note.Group == -1) return note with { Group = _effectsBus };
        if ((uint)note.Group >= (uint)_busCount)
        {
            throw new ArgumentOutOfRangeException(nameof(note), note.Group, $"the note's Group must be -1 (the effects bus) or a bus 0 … {_busCount - 1} of the engine's layout");
        }

        return note;
    }

    /// <summary>The next value of the synth's own generator (the Numerical Recipes LCG constants), odd so it can seed a voice's xorshift.</summary>
    protected uint NextSeed()
    {
        _noiseSeed = _noiseSeed * 1664525u + 1013904223u;
        return _noiseSeed | 1u;
    }

    /// <summary>Uniform in [0, 1): the top 24 bits of <see cref="NextSeed"/> (an LCG's low bits are its weakest).</summary>
    protected float Rand01()
    {
        var s = NextSeed();
        return (s >> 8) * (1f / 16777216f);
    }

    /// <summary>
    /// Drops the pending notes <paramref name="match"/> selects (with <paramref name="state"/>; a static lambda allocates
    /// nothing), walking the list from its end and swap-removing, so the notes that stay keep the order a generator's
    /// removal has always left them in (the order due notes start in, hence the samples).
    /// </summary>
    protected void RemovePending<TState>(TState state, Func<long, NoteSpec, TState, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (frame, note) = _pending[i];
            if (!match(frame, note, state)) continue;
            _pending[i] = _pending[^1];
            _pending.RemoveAt(_pending.Count - 1);
        }
    }


    protected long Frames(float seconds) => (long)Math.Round(seconds * _rate);

    /// <summary>
    /// The per-frame multiplier of an exponential decay that falls to 0.001 (−60 dB) in <paramref name="t60Seconds"/>.
    /// As a smoothing factor, <c>1 − Coef</c> is the fraction of the remaining gap closed each frame.
    /// </summary>
    protected float Coef(float t60Seconds) => MathF.Exp(MathF.Log(0.001f) / (t60Seconds * _rate));

    /// <summary>Equal temperament: MIDI 69 is A 440 Hz, and each semitone is a factor of 2^(1/12).</summary>
    protected static float MidiHz(int note) => 440f * MathF.Pow(2f, (note - 69) / 12f);

    protected static float Clamp01(float x) => float.IsFinite(x) ? Math.Clamp(x, 0f, 1f) : 0f;

    /// <summary>
    /// Leaves |x| ≤ 0.85 untouched, bends anything louder smoothly (tanh) towards 1, and caps at 0.9999: the output
    /// contract |x| &lt; 1 holds even if the limiter has not caught a peak yet.
    /// </summary>
    private static float SoftClip(float x)
    {
        const float knee = 0.85f;
        var a = MathF.Abs(x);
        if (a > knee) a = knee + (1f - knee) * MathF.Tanh((a - knee) / (1f - knee));
        a = MathF.Min(a, 0.9999f);
        return x < 0 ? -a : a;
    }

    // A 2048-entry sine table with linear interpolation (phase in cycles, 0..1). One extra entry (TableSize + 1) repeats
    // the first, so interpolation at the last index never needs a wrap.
    private const int TableSize = 2048;
    private static readonly float[] SineTable = BuildSine();

    private static float[] BuildSine()
    {
        var t = new float[TableSize + 1];
        for (var i = 0; i <= TableSize; i++) t[i] = MathF.Sin(2f * MathF.PI * i / TableSize);
        return t;
    }

    // ---------------------------------------------------------------- voice

    /// <summary>
    /// A voice's oscillator: the pitched waveforms and filtered noise (drums, wind, whooshes). <see cref="Saw"/> (AD-52) is a
    /// band-limited (polyBLEP) sawtooth stack of up to three detuned copies (<see cref="NoteSpec.Unison"/>) through a
    /// two-pole low-pass at <see cref="NoteSpec.ToneHz"/>: the supersaw, the string ensemble, the horns and the reese bass.
    /// <see cref="Analog"/> (AD-79) is the same saw stack driven into a resonant state-variable low-pass whose cutoff
    /// follows its own envelope: the "aurora" voice (SynthEngine.Analog.cs). <see cref="Drawbar"/> (2026-12-01) is the
    /// organ's six ranks (SynthEngine.GeneralInstruments.cs). Append new waves: generators name these members.
    /// </summary>
    protected enum Wave
    {
        Sine,
        Triangle,
        SoftSquare,
        Bell,
        Noise,
        Saw,
        Analog,

        /// <summary>A drawbar organ: six harmonic sines from 16′ to 2′ at fixed levels (SynthEngine.GeneralInstruments.cs).</summary>
        Drawbar,
    }

    /// <summary>
    /// A voice's envelope stage: a linear attack to 1, an exponential decay towards the sustain level, then an exponential
    /// release once the note's <c>Hold</c> (counted from its start) runs out or it is released. A note with zero sustain
    /// can end in its decay.
    /// </summary>
    internal enum Stage
    {
        Attack,
        Decay,
        Release,
    }

    /// <summary>
    /// What to play. Times are seconds (Attack, Glide, Hold), Decay/Release are T60 seconds; frequencies Hz. Gain is linear
    /// amplitude (voices are designed small, see <see cref="OutputGain"/>), Pan −1 (left) … +1, Send the share into the
    /// reverb, ToneHz a one-pole low-pass (0: none; two poles for <see cref="Wave.Saw"/>), Group the voice's bus (−1, the
    /// factories' default: the effects bus, as <see cref="Enqueue"/> and <see cref="StartVoice"/> map it; any other value
    /// must be a bus of the layout, or those calls throw). The factories give the defaults every effect and score starts from, adjusted
    /// with <c>with</c>.
    /// <para>
    /// AD-52 additions, all off by default (so the older sounds render exactly as before): ToneToHz and ToneGlide sweep the
    /// tone filter (exponentially, in ToneGlide seconds: a filter opening, a horn's swell); VibratoHz and VibratoDepth (a
    /// fraction of the pitch, 0.003 ≈ 5 cents) wobble the pitch; Unison (1–3) and DetuneCents (the outer copies' offset) stack
    /// detuned saws.
    /// </para>
    /// </summary>
    protected readonly record struct NoteSpec
    {
        public Wave Wave { get; init; }
        public float FreqHz { get; init; }
        public float GlideToHz { get; init; }
        public float Glide { get; init; }
        public float Attack { get; init; }
        public float Decay { get; init; }
        public float Sustain { get; init; }
        public float Hold { get; init; }
        public float Release { get; init; }
        public float Gain { get; init; }
        public float Pan { get; init; }
        public float Send { get; init; }
        public float ToneHz { get; init; }
        public float FmRatio { get; init; }
        public float FmIndex { get; init; }
        public float FmIndexDecay { get; init; }
        public float CutoffHz { get; init; }
        public float CutoffToHz { get; init; }
        public float CutoffGlide { get; init; }
        public float Q { get; init; }
        public bool Lowpass { get; init; }
        public int Group { get; init; }
        public float ToneToHz { get; init; }
        public float ToneGlide { get; init; }
        public float VibratoHz { get; init; }
        public float VibratoDepth { get; init; }
        public int Unison { get; init; }
        public float DetuneCents { get; init; }

        // AD-79, the analog voice (Wave.Analog only; see SynthEngine.Analog.cs): the resonant filter's resonance 0..0.95, how
        // far its envelope lifts the cutoff above ToneHz (octaves at the envelope's peak), the envelope's attack (seconds),
        // decay (T60 seconds) and sustain (0..1), the drive into the filter (1 = clean), and the most a note's pitch may
        // drift from true (cents, a fixed random offset per note).
        public float Resonance { get; init; }
        public float FilterEnvOctaves { get; init; }
        public float FilterAttack { get; init; }
        public float FilterDecay { get; init; }
        public float FilterSustain { get; init; }
        public float Drive { get; init; }
        public float DriftCents { get; init; }

        // Synth 0.6 (ART): a transient layer of a note (a flute's breath, the supersaw's attack bell, a piano's hammer
        // "prompt", a kick's click, a timpani's mallet noise), not its body. A shape's or override's decay and sustain apply
        // to the body voices only (docs/envelopes.md), so shaping a note never turns a click into a drone. It changes no sound.
        public bool Transient { get; init; }

        // Synth 0.6 articulation (SynthEngine.Articulation.cs), off by default: seconds before the vibrato begins and to
        // reach its depth; a tremolo's rate (Hz) and depth (0..1 of the level).
        public float VibratoDelay { get; init; }
        public float VibratoRise { get; init; }
        public float TremoloHz { get; init; }
        public float TremoloDepth { get; init; }

        // The sequence transport's tag (SynthEngine.Sequences.cs): the playback whose note this voice is (0: none) and its
        // lane. Engine-only, so a generator cannot forge one; they change no sound.
        internal int Playback { get; init; }
        internal int Lane { get; init; }

        // An audition's voice (PlayNote/PlayChord, SynthEngine.Envelopes.cs), so StopAuditions finds it. Engine-only; it
        // changes no sound.
        internal bool Audition { get; init; }

        public static NoteSpec Tone(Wave wave, float hz) => new() { Wave = wave, FreqHz = hz, Attack = 0.003f, Decay = 0.5f, Release = 0.3f, Gain = 0.1f, Group = -1 };

        public static NoteSpec Bell(float hz, float ratio, float index, float indexDecay) =>
            Tone(Wave.Bell, hz) with { FmRatio = ratio, FmIndex = index, FmIndexDecay = indexDecay };

        public static NoteSpec Noise(float cutoffHz, float cutoffToHz, float glideSeconds, float q, bool lowpass = false) =>
            Tone(Wave.Noise, 0) with { CutoffHz = cutoffHz, CutoffToHz = cutoffToHz, CutoffGlide = glideSeconds, Q = q, Lowpass = lowpass };

        /// <summary>A stack of <paramref name="unison"/> saws, the outer ones <paramref name="detuneCents"/> above and below (a middle one stays in tune).</summary>
        public static NoteSpec Saw(float hz, int unison, float detuneCents, float toneHz) =>
            Tone(Wave.Saw, hz) with { Unison = unison, DetuneCents = detuneCents, ToneHz = toneHz };
    }

    /// <summary>
    /// One pooled voice: oscillator, envelope, glide, one-pole tone filter, pan and send, and for noise a state-variable
    /// filter. <c>Start</c> reinitialises every field, so voices are reused without allocation; <see cref="Generation"/>
    /// tells a caller holding a voice (a generator's steered cue, such as the FileScape bank's flight wind) whether it has
    /// since been stolen for another note. Filter cutoffs are clamped to 20 Hz … 0.45 × the sample rate, just under
    /// Nyquist, where the filters stay stable.
    /// <para>For a generator (protected API) it is a handle: the public members (<see cref="Active"/>, <see cref="Released"/>,
    /// <see cref="Generation"/>, <see cref="Group"/>, <see cref="LevelTarget"/>, <see cref="LevelK"/>, <see cref="Release"/>,
    /// <see cref="Kill"/>, <see cref="SetFreqTarget"/>, <see cref="SetCutoffTarget"/>) are those FileScape's music used
    /// before the split; the rest is the engine's (internal), so a change there cannot break a generator.</para>
    /// </summary>
    protected sealed partial class Voice
    {
        /// <summary>Sounding (or waiting to start in this block); false once the voice has finished and its slot is free.</summary>
        public bool Active;

        /// <summary>Released (by <see cref="Release"/>, <see cref="Kill"/> or its hold running out through a release call): fading out.</summary>
        public bool Released;

        /// <summary>Which note this voice plays: a new value for every note started, so a holder can tell its note was stolen.</summary>
        public int Generation;

        /// <summary>The bus the voice mixes into (a bus of the layout, checked when the note started; only the engine sets it).</summary>
        public int Group { get; internal set; }

        internal Wave Wave;
        internal int Delay;
        internal float Phase, ModPhase, FreqHz, GlideRatio;
        internal int GlideRemaining;
        internal Stage Stage;
        internal float Env, AttackInc, DecayCoef, Sustain, ReleaseCoef;
        internal float DecayCoefControl, ReleaseCoefControl, GlideRatioControl, FmIndexCoefControl; // per ControlFrames
        internal int HoldRemaining;
        internal float Level;

        /// <summary>The level (linear gain) a steered voice moves to, by <see cref="LevelK"/> of the gap per frame (starts at the note's gain).</summary>
        public float LevelTarget;

        /// <summary>The fraction of the gap to <see cref="LevelTarget"/> closed per frame (0, the default, holds the level).</summary>
        public float LevelK;

        internal float PanL, PanR, Send;
        internal float ToneA, ToneState;
        internal float FmRatio, FmIndex, FmIndexCoef;
        internal uint NoiseState;
        internal float LastL, LastR;

        // The sequence transport's tag (SynthEngine.Sequences.cs): the playback and lane (from the spec), the gain before the
        // lane's control level and the player's factor (spec × the note's own gain), its pitch before bend (0: not steered)
        // and its start frame.
        internal int Playback, Lane;
        internal float BaseGain, BaseHz;
        internal long SeqStartFrame;

        // Whether the voice is an audition's (NoteSpec.Audition), for StopAuditions.
        internal bool Audition;

        // AD-52: the second tone pole (saws), the tone sweep, vibrato, the saw stack and frequency steering.
        internal float ToneState2, ToneHz, ToneRatio, ToneRatioControl;
        internal int ToneRemaining;
        internal float VibPhase, VibInc, VibDepth;
        internal float U0, U1, U2, D0, D1, D2, W2, UnisonNorm;
        internal float FreqTarget, FreqK, FreqKControl;

        // AD-79: the analog voice's filter envelope (level 0..1, rising until FenvRising is cleared), its cutoff and drive.
        internal float Fenv, FenvInc, FenvDecayCoefControl, FenvSustain, FenvBaseHz, FenvOctaves, FilterDamping, Drive, DriveNorm;
        internal bool FenvRising;

        // The drawbar organ's rank levels (Wave.Drawbar only; SynthEngine.GeneralInstruments.cs): 16′, 8′, 5⅓′, 4′, 2⅔′, 2′.
        internal float Bar16, Bar8, Bar513, Bar4, Bar223, Bar2;

        // Noise filter (topology-preserving state-variable filter).
        private float _cutoffHz, _cutoffRatio, _cutoffTargetHz, _cutoffK;
        private int _cutoffRemaining;
        internal float FilterK, A1, A2, A3, Ic1, Ic2;
        internal bool Lowpass;
        private int _rate;

        /// <summary>Starts <paramref name="n"/> <paramref name="delay"/> frames into the next block, precomputing every per-frame and per-control-period coefficient.</summary>
        internal void Start(in NoteSpec n, int delay, int rate, int generation, uint noiseSeed)
        {
            _rate = rate;
            Active = true;
            Released = false;
            Generation = generation;
            Group = n.Group;
            Wave = n.Wave;
            Delay = delay;
            Phase = 0;
            ModPhase = 0;
            FreqHz = n.FreqHz;
            var glideFrames = (int)Math.Round(n.Glide * rate);
            GlideRemaining = n.GlideToHz > 0 && glideFrames > 0 ? glideFrames : 0;
            GlideRatio = GlideRemaining > 0 ? MathF.Pow(n.GlideToHz / n.FreqHz, 1f / glideFrames) : 1f;
            Stage = Stage.Attack;
            Env = 0;
            AttackInc = 1f / MathF.Max(1f, n.Attack * rate);
            DecayCoef = T60(n.Decay, rate);
            Sustain = n.Sustain;
            ReleaseCoef = T60(MathF.Max(0.01f, n.Release), rate);
            HoldRemaining = n.Hold > 0 ? Math.Max(1, (int)(n.Hold * rate)) : 0;
            Level = n.Gain;
            LevelTarget = n.Gain;
            LevelK = 0;
            // Equal-power pan: pan −1…+1 becomes an angle 0…π/2, and cos² + sin² = 1 keeps loudness constant across the field.
            var angle = (Math.Clamp(n.Pan, -1f, 1f) + 1f) * MathF.PI * 0.25f;
            PanL = MathF.Cos(angle);
            PanR = MathF.Sin(angle);
            Send = n.Send;
            // The one-pole tone (low-pass) filter's coefficient for ToneHz; 0 means no filtering (coefficient 1).
            ToneA = n.ToneHz > 0 ? 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(n.ToneHz, 0.45f * rate) / rate) : 1f;
            ToneState = 0;
            FmRatio = n.FmRatio;
            FmIndex = n.FmIndex;
            FmIndexCoef = n.FmIndexDecay > 0 ? T60(n.FmIndexDecay * 3f, rate) : 1f; // index falls ≈ 20 dB in FmIndexDecay
            DecayCoefControl = MathF.Pow(DecayCoef, ControlFrames);
            ReleaseCoefControl = MathF.Pow(ReleaseCoef, ControlFrames);
            GlideRatioControl = MathF.Pow(GlideRatio, ControlFrames);
            FmIndexCoefControl = MathF.Pow(FmIndexCoef, ControlFrames);
            NoiseState = noiseSeed;
            LastL = LastR = 0;
            Playback = n.Playback;
            Lane = n.Lane;
            Audition = n.Audition;
            BaseGain = n.Gain;
            BaseHz = 0f;
            SeqStartFrame = 0;
            Ic1 = Ic2 = 0;
            ToneState2 = 0;
            ToneHz = n.ToneHz > 0 ? MathF.Min(n.ToneHz, 0.45f * rate) : 0;
            var toneFrames = (int)Math.Round(n.ToneGlide * rate);
            ToneRemaining = ToneHz > 0 && n.ToneToHz > 0 && toneFrames > 0 ? toneFrames : 0;
            ToneRatio = ToneRemaining > 0 ? MathF.Pow(MathF.Min(n.ToneToHz, 0.45f * rate) / ToneHz, 1f / toneFrames) : 1f;
            ToneRatioControl = MathF.Pow(ToneRatio, ControlFrames);
            VibPhase = 0;
            VibInc = n.VibratoHz / rate;
            VibDepth = n.VibratoDepth;
            // The saw stack: copy 0 in tune, copies 1 and 2 detuned up and down; the stack is scaled by 1/√copies (detuned
            // copies add in power, not amplitude), so a supersaw is about as loud as one saw. Phases start spread so the
            // copies do not all reset together on the first cycle.
            var unison = Math.Clamp(n.Unison, 1, 3);
            var detune = MathF.Pow(2f, n.DetuneCents / 1200f);
            U0 = 0;
            U1 = 0.37f;
            U2 = 0.71f;
            D0 = 1f;
            D1 = unison >= 2 ? detune : 1f;
            D2 = unison >= 3 ? 1f / detune : 1f;
            W2 = unison >= 3 ? 1f : 0f;
            UnisonNorm = 1f / MathF.Sqrt(unison);
            FreqTarget = 0;
            FreqK = 0;
            FreqKControl = 0;
            Lowpass = n.Lowpass;
            FilterK = 1f / MathF.Max(0.5f, n.Q); // damping = 1/Q; Q is floored at 0.5 (damping at most 2: the broadest, least resonant band)
            _cutoffHz = Math.Clamp(n.CutoffHz, 20f, 0.45f * rate);
            var cutoffFrames = (int)Math.Round(n.CutoffGlide * rate);
            _cutoffRemaining = n.CutoffToHz > 0 && cutoffFrames > 0 ? cutoffFrames : 0;
            _cutoffRatio = _cutoffRemaining > 0 ? MathF.Pow(Math.Clamp(n.CutoffToHz, 20f, 0.45f * rate) / _cutoffHz, 1f / cutoffFrames) : 1f;
            _cutoffTargetHz = 0;
            _cutoffK = 0;
            if (Wave == Wave.Noise) SetCoefficients();
            StartAnalog(n, rate, noiseSeed);
            StartDrawbar(rate);
            StartArticulation(n, rate);
        }

        /// <summary>
        /// The analog voice's own state (AD-79; reset for every note, whatever its wave, so a reused voice carries nothing
        /// over): the filter envelope, the resonant filter's damping, the drive and its make-up, and the note's drift.
        /// </summary>
        private void StartAnalog(in NoteSpec n, int rate, uint noiseSeed)
        {
            Fenv = 0;
            FenvRising = Wave == Wave.Analog;
            if (!FenvRising) return;
            FenvInc = ControlFrames / MathF.Max(1f, n.FilterAttack * rate);
            FenvDecayCoefControl = MathF.Pow(T60(MathF.Max(0.01f, n.FilterDecay), rate), ControlFrames);
            FenvSustain = Math.Clamp(n.FilterSustain, 0f, 1f);
            FenvBaseHz = Math.Clamp(n.ToneHz > 0 ? n.ToneHz : 1000f, 20f, 0.45f * rate);
            FenvOctaves = MathF.Max(0f, n.FilterEnvOctaves);
            FilterDamping = 2f - 2f * Math.Clamp(n.Resonance, 0f, AnalogMaxResonance); // k = 1/Q: 2 (no peak) … 0.1 (Q 10)
            Drive = MathF.Max(1f, n.Drive);
            DriveNorm = 1f / SoftSaturate(Drive); // a full-scale saw comes out of the drive near full scale, whatever the drive
            if (n.DriftCents > 0)
            {
                // A fixed drift per note from its noise seed (xorshift once, then −1…1): old oscillators never sat exactly in tune.
                var h = noiseSeed ^ (noiseSeed << 13);
                h ^= h >> 17;
                h ^= h << 5;
                var drift = ((h & 0xFFFF) / 32767.5f - 1f) * n.DriftCents;
                FreqHz *= MathF.Pow(2f, drift / 1200f);
            }
        }

        /// <summary>Moves the voice to its release now (it then fades out by its own release time).</summary>
        public void Release()
        {
            Released = true;
            if (Stage != Stage.Release) Stage = Stage.Release;
            HoldRemaining = 0;
        }

        /// <summary>Releases quickly (T60 <paramref name="t60Seconds"/>, ≈ 40 ms): fast enough to clear a deck, slow enough not to click.</summary>
        public void Kill(float t60Seconds)
        {
            Release();
            ReleaseCoef = T60(t60Seconds, _rate);
            ReleaseCoefControl = MathF.Pow(ReleaseCoef, ControlFrames);
        }

        /// <summary>
        /// Makes the pitch follow <paramref name="hz"/> (in log frequency, closing the fraction <paramref name="k"/> of the
        /// interval per frame), for a voice steered every frame (the fall's spiral); replaces any glide.
        /// </summary>
        public void SetFreqTarget(float hz, float k)
        {
            if (!(hz > 0) || !float.IsFinite(hz)) return;
            FreqTarget = hz;
            FreqK = k;
            FreqKControl = 1f - MathF.Pow(1f - k, ControlFrames);
            GlideRemaining = 0;
        }

        /// <summary>Makes the noise filter's cutoff follow <paramref name="hz"/>, closing the fraction <paramref name="k"/> of the gap per frame (replaces any glide).</summary>
        public void SetCutoffTarget(float hz, float k)
        {
            _cutoffTargetHz = Math.Clamp(hz, 20f, 0.45f * _rate);
            _cutoffK = k;
            _cutoffRemaining = 0;
        }

        /// <summary>Advances the cutoff by one block (glide or smoothing) and recomputes the filter.</summary>
        internal void UpdateFilter(int n)
        {
            if (_cutoffRemaining > 0)
            {
                var steps = Math.Min(n, _cutoffRemaining);
                _cutoffHz *= MathF.Pow(_cutoffRatio, steps);
                _cutoffRemaining -= steps;
            }
            else if (_cutoffK > 0)
            {
                _cutoffHz += (_cutoffTargetHz - _cutoffHz) * (1f - MathF.Pow(1f - _cutoffK, n));
            }
            else
            {
                return;
            }

            SetCoefficients();
        }

        /// <summary>The topology-preserving (trapezoidal) state-variable filter's coefficients for the current cutoff and damping.</summary>
        private void SetCoefficients()
        {
            var g = MathF.Tan(MathF.PI * MathF.Min(_cutoffHz, 0.45f * _rate) / _rate);
            A1 = 1f / (1f + g * (g + FilterK));
            A2 = g * A1;
            A3 = g * A2;
        }

        /// <summary>Per-frame multiplier falling to −60 dB in <paramref name="seconds"/> (at least 2 ms, so no envelope is a click).</summary>
        private static float T60(float seconds, int rate) => MathF.Exp(MathF.Log(0.001f) / (MathF.Max(0.002f, seconds) * rate));
    }

    // ---------------------------------------------------------------- reverb

    /// <summary>
    /// A light Freeverb-style reverb: 4 damped feedback combs and 2 allpasses per channel, mono in, stereo out. Half of
    /// Freeverb's 8 combs and 4 allpasses keeps the cost low; the shared "send" bus gives every voice the same room.
    /// </summary>
    private sealed class Reverb
    {
        /// <summary>Comb delay lengths in frames at 44.1 kHz: four of Freeverb's eight (mutually unrelated lengths, so echoes do not reinforce).</summary>
        private static readonly int[] CombTuning = [1116, 1277, 1422, 1557];

        /// <summary>Allpass delay lengths in frames at 44.1 kHz: two of Freeverb's four (they diffuse the combs' echoes).</summary>
        private static readonly int[] AllpassTuning = [556, 341];

        /// <summary>Extra frames on the right channel's lines (Freeverb's stereo spread): the channels decorrelate into width.</summary>
        private const int Spread = 23;

        /// <summary>Comb feedback: the room size. Higher rings longer.</summary>
        private const float Feedback = 0.83f;

        /// <summary>High-frequency damping inside the combs: higher sounds darker and softer.</summary>
        private const float Damp = 0.3f;

        /// <summary>Level of the send into the combs (the wet level; the voices' sends set each one's share).</summary>
        private const float InputGain = 0.06f;

        private readonly float[][] _combL, _combR, _apL, _apR;
        private readonly int[] _ciL, _ciR, _aiL, _aiR;
        private readonly float[] _filtL, _filtR;

        public Reverb(int rate)
        {
            var scale = rate / 44100.0;
            _combL = Lines(CombTuning, scale, 0);
            _combR = Lines(CombTuning, scale, Spread);
            _apL = Lines(AllpassTuning, scale, 0);
            _apR = Lines(AllpassTuning, scale, Spread);
            _ciL = new int[CombTuning.Length];
            _ciR = new int[CombTuning.Length];
            _aiL = new int[AllpassTuning.Length];
            _aiR = new int[AllpassTuning.Length];
            _filtL = new float[CombTuning.Length];
            _filtR = new float[CombTuning.Length];
        }

        private static float[][] Lines(int[] tuning, double scale, int spread)
        {
            var lines = new float[tuning.Length][];
            for (var i = 0; i < tuning.Length; i++) lines[i] = new float[Math.Max(1, (int)Math.Round((tuning[i] + spread) * scale))];
            return lines;
        }

        public void Clear()
        {
            foreach (var l in _combL) Array.Clear(l);
            foreach (var l in _combR) Array.Clear(l);
            foreach (var l in _apL) Array.Clear(l);
            foreach (var l in _apR) Array.Clear(l);
            Array.Clear(_filtL);
            Array.Clear(_filtR);
        }

        public void Process(float[] input, float[] left, float[] right, int n)
        {
            Channel(input, left, n, _combL, _ciL, _filtL, _apL, _aiL);
            Channel(input, right, n, _combR, _ciR, _filtR, _apR, _aiR);
        }

        // Block-wise: combs in parallel, then allpasses in series. Every line is longer than a block, so this is exactly
        // the per-sample Freeverb structure.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static void Channel(float[] input, float[] output, int n, float[][] combs, int[] ci, float[] filt, float[][] aps, int[] ai)
        {
            Array.Clear(output, 0, n);
            for (var c = 0; c < combs.Length; c++)
            {
                var line = combs[c];
                var idx = ci[c];
                var fs = filt[c];
                for (var i = 0; i < n; i++)
                {
                    var o = line[idx];
                    fs = o * (1f - Damp) + fs * Damp;
                    line[idx] = input[i] * InputGain + fs * Feedback;
                    if (++idx == line.Length) idx = 0;
                    output[i] += o;
                }

                ci[c] = idx;
                filt[c] = fs;
            }

            for (var a = 0; a < aps.Length; a++)
            {
                var line = aps[a];
                var idx = ai[a];
                for (var i = 0; i < n; i++)
                {
                    var b = line[idx];
                    var s = output[i];
                    line[idx] = s + b * 0.5f; // Freeverb's allpass feedback
                    output[i] = b - s;
                    if (++idx == line.Length) idx = 0;
                }

                ai[a] = idx;
            }
        }
    }
}
