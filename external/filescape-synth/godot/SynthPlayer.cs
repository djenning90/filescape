using System.Diagnostics;
using FileScape.Synth;
using Godot;

namespace FileScape.Synth.Godot;

/// <summary>
/// Plays a <see cref="SynthEngine"/> (the engine, or a generator built on it such as the FileScape bank's SkySynth) in a
/// Godot game: an <see cref="AudioStreamPlayer"/> fed by an <see cref="AudioStreamGenerator"/> (stereo, at the synth's
/// rate, a 0.5 s ring buffer) from the node's own audio thread, which wakes every few milliseconds and renders just enough frames to keep <see cref="TargetFill"/> queued, so an effect
/// called this frame is heard after roughly that much (plus the driver's own output latency). The thread does not depend
/// on Godot's frame callback: the music keeps flowing while the main loop stalls (loading, shader compilation at startup,
/// the Windows move and resize loop, which stop <c>_Process</c>).
/// <para>
/// Why it exists: this is FileScape's SkyAudio node with FileScape's place types taken out (FileScape 3ea5e63,
/// app/Scripts/Planets/SkyAudio.cs), so the playground and FileScape share one playback adapter. It is shipped as source
/// (Godot C# nodes compile inside the host's Godot project; <c>FileScape.Synth.Godot.csproj</c> here only checks that it
/// compiles). A host adds this file to its project and the engine as a reference, and keeps its own meaning (which place
/// a level is, when to duck) outside: FileScape's SkyAudio wraps it with its world mapping.
/// </para>
/// <para>
/// The engine/bank split (2026-11-30): the player is typed to the engine, so it builds without any music bank. A host
/// that drives a generator's own API (the FileScape bank's cues, worlds) keeps its own reference to that object and
/// reaches it inside <see cref="Do"/> (or casts the engine it is handed); the player calls only the engine's
/// <see cref="SynthEngine.Prepare"/> (in <see cref="_Ready"/>) and <see cref="SynthEngine.DescribeStateJson"/>
/// (<see cref="MusicStateJson"/>), which a generator overrides.
/// </para>
/// <para>
/// What a change must preserve (FileScape PLANET-50, FOLLOW-2, 2026-11-17: filling from <c>_Process</c> with 50 ms queued
/// gave 206 gaps at startup, 144 in three hops and 8–163 per 60–500 ms stall; the measures below brought it to none):
/// every synth access inside <see cref="_gate"/> (the audio thread renders a chunk of at most <see cref="PushChunkFrames"/>
/// under it, ≈ 0.3 ms; every call through <see cref="Do"/> takes it briefly); render only up to the target, never ahead
/// (latency); the startup headroom; priming the generator before its first mix; the instant player mute; the policy
/// constants (4 ms, 0.05/0.2/8 s, 0.5 s, 512 frames, +5/−80 dB, the 0.2 duck); nothing allocated per fill while not
/// recording; the JSON field names (FileScape's probes parse them).
/// </para>
/// <para>
/// Tree lifecycle (2026-11-30, review SR-1): the node may leave and re-enter the tree (a host's RemoveChild then AddChild,
/// or a Reparent of an ancestor). Leaving stops the audio thread and the player; entering again starts a new thread and,
/// if the node is active, resumes playback once the node and its player are back inside (deferred: a player can only
/// play inside the tree). <see cref="SetActive"/> outside the tree only records the wish. Each audio thread has its own
/// stop flag, so a thread that outlives the 200 ms join on leaving still exits and never runs beside the next one's loop.
/// A host that adds the node once and never moves it (FileScape) sees exactly the behaviour it always had.
/// </para>
/// Call everything from the main thread.
/// </summary>
public partial class SynthPlayer : Node
{
    /// <summary>The generator's ring buffer: the most that could be queued (the audio thread keeps only TargetFill in it).</summary>
    public static readonly TimeSpan BufferLength = TimeSpan.FromSeconds(0.5);

    /// <summary>How long the audio thread sleeps between top-ups, milliseconds (Windows rounds short sleeps up to its
    /// timer, ≈ 1–16 ms; well inside TargetFill either way).</summary>
    private const int FillIntervalMs = 4;

    /// <summary>
    /// Startup headroom (FOLLOW-2): for the first 8 s of playback 0.2 s stays queued instead of <see cref="TargetFill"/>.
    /// With the audio thread alone, 3 gaps remained at startup (frames up to 0.56 s while the first worlds load; the
    /// runtime's garbage collections pause this thread as well). Effects in those seconds are heard ≈ 0.15 s later.
    /// </summary>
    private static readonly TimeSpan StartupFill = TimeSpan.FromSeconds(0.2), StartupHeadroomDuration = TimeSpan.FromSeconds(8);

    private readonly Stopwatch _sinceStart = new();
    private readonly Stopwatch _sinceFill = new();
    private long _lastSkips;

    /// <summary>
    /// Underruns after the first <see cref="FirstSoundDuration"/> of playback: each is a gap in sound already playing. The
    /// generator counts a few empty blocks as playback starts (+3 at 10 ms in every run, with 0.2 s already queued
    /// by the next top-up): silence before the first sound, not a gap.
    /// </summary>
    public long AudibleSkips { get; private set; }

    /// <summary>The start of playback where the generator's own empty first blocks fall, 0.1 s.</summary>
    private static readonly TimeSpan FirstSoundDuration = TimeSpan.FromSeconds(0.1);

    /// <summary>The most underruns <see cref="SkipLog"/> keeps (the first ones; later ones are only counted).</summary>
    private const int MaxSkipLogEntries = 40;

    /// <summary>
    /// When underruns were noticed (diagnostics, FOLLOW-2): time since playback began, what was queued, the gap since the
    /// previous top-up. A copy taken under the audio lock (the audio thread adds to the log while it plays).
    /// </summary>
    public IReadOnlyList<string> SkipLog
    {
        get
        {
            lock (_gate) return _skipLog.ToArray();
        }
    }

    /// <summary>The underrun log itself: written by the audio thread under <see cref="_gate"/>, read only through <see cref="SkipLog"/>'s copy.</summary>
    private readonly List<string> _skipLog = [];

    /// <summary>The player's volume while sound is on, dB (+5: FileScape's mix sat at ≈ −28 dBFS RMS, quiet for a game, 2026-11-11).</summary>
    private const float PlayerVolumeDb = 5f;

    /// <summary>The player's volume while muted, dB: Godot's floor, silent.</summary>
    private const float MutedVolumeDb = -80f;

    /// <summary>Guards the synth and the playback between the main thread and the audio thread.</summary>
    private readonly object _gate = new();
    private System.Threading.Thread? _thread;

    /// <summary>The running audio thread's own stop flag (null while none runs): each thread gets a new one (SR-1).</summary>
    private AudioLoopControl? _loop;

    /// <summary>
    /// One audio thread's stop flag. Why per thread: if leaving the tree gives up waiting for a stalled thread, a quick
    /// re-entry starts another; with one shared flag, setting it again would keep the old loop running beside the new one.
    /// </summary>
    private sealed class AudioLoopControl
    {
        public volatile bool Running = true;
    }

    /// <summary>Frames rendered and pushed per step (the scratch buffers' size, so nothing allocates per frame).</summary>
    private const int PushChunkFrames = 512;

    /// <summary>How long leaving the tree waits for the audio thread to finish its top-up, milliseconds.</summary>
    private const int ThreadJoinTimeoutMs = 200;

    private readonly SynthEngine _synth;
    private readonly int _rate;
    private readonly float[] _interleaved = new float[PushChunkFrames * 2];
    private readonly Vector2[] _frames = new Vector2[PushChunkFrames];
    private readonly Stopwatch _cost = new();
    private AudioStreamPlayer _player = null!;
    private AudioStreamGeneratorPlayback? _playback;
    /// <summary>The generator's capacity in frames, read once when it is empty (so queued = capacity − available).</summary>
    private int _capacityFrames;

    /// <summary>A plain engine with seed 1, silent until a host plays a score on it (Godot needs a parameterless constructor).</summary>
    public SynthPlayer()
        : this(new SynthEngine(seed: 1))
    {
    }

    /// <summary>Plays <paramref name="synth"/> (its sample rate becomes the generator's mix rate; Godot resamples to the device).</summary>
    public SynthPlayer(SynthEngine synth)
    {
        _synth = synth;
        _rate = synth.SampleRateHz;
        ProcessMode = ProcessModeEnum.Always; // sound keeps flowing while the tree is paused
    }

    /// <summary>
    /// How much audio to keep queued ahead of playback. 0.05 s (≈ 3 frames at 60 Hz) keeps effects responsive; raise it
    /// if the machine hitches and the sound crackles. Clamped to the buffer.
    /// </summary>
    public TimeSpan TargetFill { get; set; } = TimeSpan.FromSeconds(0.05);

    /// <summary>The audio thread's name (diagnostics, profilers); set before the node enters the tree.</summary>
    public string ThreadName { get; set; } = "Synth audio";

    /// <summary>
    /// A .wav path to record what the audio server actually mixed on the Master bus to, written when the node leaves the
    /// tree (diagnostics; null, the default, records nothing and adds nothing to the bus). Set before <c>_Ready</c>.
    /// FileScape sets it from FILESCAPE_AUDIO_RECORD.
    /// </summary>
    public string? RecordPath { get; set; }

    /// <summary>The most a recording keeps, seconds of output, clamped to 1…<see cref="LongestRecordSeconds"/> (default 60, ≈ 23 MB at 48 kHz stereo floats).</summary>
    public int MaxRecordSeconds
    {
        get => _maxRecordSeconds;
        set => _maxRecordSeconds = Math.Clamp(value, 1, LongestRecordSeconds);
    }

    private int _maxRecordSeconds = DefaultMaxRecordSeconds;

    /// <summary>The synth's sample rate, which is the generator's mix rate.</summary>
    public int MixRateHz => _rate;

    /// <summary>Runs <paramref name="call"/> on the synth under the audio lock: every effect, change and setting goes through here (or <see cref="Read{T}"/>).</summary>
    public void Do(Action<SynthEngine> call)
    {
        lock (_gate) call(_synth);
    }

    /// <summary>
    /// Runs <paramref name="call"/> with <paramref name="state"/> on the synth under the audio lock. With a static lambda
    /// nothing is allocated, so a per-frame call (a flight's progress, an edge warning) costs no garbage. The call is handed
    /// the engine; a host that drives a generator's own API passes its own reference to the generator in the state (a value
    /// tuple allocates nothing), here the FileScape bank's SkySynth <c>sky</c>:
    /// <c>player.Do((sky, progress), static (_, t) =&gt; t.sky.Fly(t.progress))</c>.
    /// </summary>
    public void Do<TState>(TState state, Action<SynthEngine, TState> call)
    {
        lock (_gate) call(_synth, state);
    }

    /// <summary>Reads from the synth under the audio lock (a consistent snapshot for diagnostics and probes).</summary>
    public T Read<T>(Func<SynthEngine, T> read)
    {
        lock (_gate) return read(_synth);
    }

    /// <summary>Reads from the synth with <paramref name="state"/> under the audio lock (allocation-free with a static lambda).</summary>
    public T Read<TState, T>(TState state, Func<SynthEngine, TState, T> read)
    {
        lock (_gate) return read(_synth, state);
    }

    /// <summary>Time spent rendering and pushing audio in the audio thread's last top-up.</summary>
    public TimeSpan LastProcessCost { get; private set; }

    /// <summary>Buffer underruns reported by the generator since playback started (each is an audible gap).</summary>
    public long Skips => _playback is { } pb ? pb.GetSkips() : 0;

    /// <summary>Audio queued ahead of playback at the last fill, before topping up, seconds (FOLLOW-2 diagnostics).</summary>
    public double QueuedSeconds { get; private set; }

    /// <summary>
    /// An estimate of the engine frame leaving the speakers now (synth 0.6, VIS): the frames rendered
    /// (<see cref="SynthEngine.FramesRendered"/>) less the frames still queued in the generator less the driver's output
    /// latency (<c>AudioServer.GetOutputLatency()</c>) at the synth's rate, read under the audio lock, never below 0. Give it
    /// to <see cref="SynthEngine.SequenceTimeAtFrame"/> (inside <see cref="Read{TState, T}"/>) for the source time being
    /// heard: a piano roll's playhead.
    /// <para>It is an estimate. The audio server takes the generator's frames a mix block at a time (the driver's buffer,
    /// typically 256–1024 frames), so the queue, and this value, step by up to a block between mixes rather than moving
    /// smoothly, and the output latency is the driver's report. A display should smooth it (advance its own clock by the
    /// frame time and pull gently toward this value; never run backwards) rather than draw it raw. 0 while the node is
    /// inactive or has no playback yet. Cheap: two counters and one latency query under the lock; allocation-free.</para>
    /// </summary>
    public long AudibleFrame
    {
        get
        {
            // The driver's latency is the audio server's own figure; read outside the lock (it does not touch the synth).
            var latencyFrames = (long)Math.Round(AudioServer.GetOutputLatency() * _rate);
            lock (_gate)
            {
                if (_playback == null) return 0;
                var queued = _capacityFrames - _playback.GetFramesAvailable();
                return Math.Max(0, _synth.FramesRendered - queued - latencyFrames);
            }
        }
    }

    /// <summary>The least audio found queued at a fill since <see cref="ResetQueueLow"/>, seconds: 0 means it ran dry.</summary>
    public double QueueLowSeconds { get; private set; } = double.MaxValue;

    /// <summary>Starts a new <see cref="QueueLowSeconds"/>, <see cref="LoopGapMaxMs"/> and <see cref="MixGapMaxMs"/> measurement (under the audio lock, so the audio thread cannot write an old maximum back).</summary>
    public void ResetQueueLow()
    {
        lock (_gate)
        {
            QueueLowSeconds = double.MaxValue;
            LoopGapMaxMs = 0;
            MixGapMaxMs = 0;
        }
    }

    /// <summary>
    /// The diagnostics as a JSON object (FOLLOW-2): underruns, queue, the audio thread's longest wake gap, the mixer's
    /// longest gap, the runtime's collections and total pause time, and the first underruns' log.
    /// </summary>
    public string DiagnosticsJson()
    {
        // The audio thread's counters are read together under the lock (a consistent snapshot; the log never changes
        // while it is copied); the Godot and runtime figures outside it.
        long skips, audible;
        double queued, low, loopGap, mixGap;
        string[] lines;
        lock (_gate)
        {
            skips = Skips;
            audible = AudibleSkips;
            queued = QueuedSeconds;
            low = QueueLowSeconds == double.MaxValue ? -1 : QueueLowSeconds * 1000;
            loopGap = LoopGapMaxMs;
            mixGap = MixGapMaxMs;
            lines = _skipLog.ToArray();
        }

        var log = string.Join(",", lines.Select(l => "\"" + l.Replace("\"", "'") + "\""));
        return System.FormattableString.Invariant($"{{\"skips\":{skips},\"audible\":{audible},\"queuedMs\":{queued * 1000:0},\"lowMs\":{low:0},\"loopGapMaxMs\":{loopGap:0.#},\"mixGapMaxMs\":{mixGap:0.#},\"gc0\":{GC.CollectionCount(0)},\"gc1\":{GC.CollectionCount(1)},\"gc2\":{GC.CollectionCount(2)},\"gcPauseMs\":{GC.GetTotalPauseDuration().TotalMilliseconds:0},\"latencyMs\":{AudioServer.GetOutputLatency() * 1000:0},\"recordS\":{RecordSeconds:0.000},\"recordOverruns\":{RecordOverruns},\"log\":[{log}]}}");
    }

    /// <summary>
    /// The music's state as a JSON object, read under the audio lock: <see cref="SynthEngine.DescribeStateJson"/> (the
    /// engine's voices and frames; the FileScape bank's SkySynth gives AD-79's fields: the activity, the identity and key,
    /// the one sounding, the dwell, the bar, the piece, the tempo, the voices, the hub's theme).
    /// </summary>
    public string MusicStateJson()
    {
        lock (_gate) return _synth.DescribeStateJson();
    }

    public override void _Ready()
    {
        // Anything slow is prepared here, outside the audio lock (SR-5: the FileScape bank builds its written pieces, not
        // the first SetExperience inside the lock). The audio thread may already run: Prepare touches nothing Render uses.
        _synth.Prepare();
        var generator = new AudioStreamGenerator
        {
            MixRateMode = AudioStreamGenerator.AudioStreamGeneratorMixRate.Custom,
            MixRate = _rate,
            BufferLength = (float)BufferLength.TotalSeconds,
        };
        _player = new AudioStreamPlayer { Name = "SynthPlayerOutput", Stream = generator, VolumeDb = Muted ? MutedVolumeDb : PlayerVolumeDb };
        AddChild(_player);
        lock (_gate)
        {
            _player.Play();
            _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
            _capacityFrames = _playback?.GetFramesAvailable() ?? 0;
            _sinceStart.Restart();
            if (!_active)
            {
                _player.Stop();
                _playback = null;
                _synth.Mute(true);
            }
            else
            {
                Fill(); // primed before the audio server mixes its first block (an empty first block was a gap)
            }
        }

        StartOutputRecording();
    }

    // ---------------------------------------------------------------- output recording (FOLLOW-2 diagnostics)

    /// <summary>
    /// With <see cref="RecordPath"/> set, what the audio server actually mixed on the Master bus is captured (an
    /// <see cref="AudioEffectCapture"/>) and written there when the node leaves the tree, so a gap a person hears can be
    /// looked for in the output itself, not only in the generator's counters (2026-11-17: the real resize glitch with 0
    /// skips). Recording appends to a list on the audio thread (it allocates); it is a diagnostic, off by default.
    /// </summary>
    private string? _recordingTo;
    private AudioEffectCapture? _capture;
    private readonly List<float> _recorded = [];
    private readonly Stopwatch _recordClock = new();

    /// <summary>The default most a recording keeps, seconds of output.</summary>
    private const int DefaultMaxRecordSeconds = 60;

    /// <summary>The longest recording <see cref="MaxRecordSeconds"/> may ask for, seconds (≈ 230 MB of floats at 48 kHz stereo).</summary>
    private const int LongestRecordSeconds = 600;

    /// <summary>The capture's own buffer, seconds: drained every few milliseconds, so it only overruns when the thread stalls.</summary>
    private const float CaptureBufferSeconds = 1f;

    /// <summary>A drain that finds the capture this full (a fraction of a second of frames) counts as an overrun: frames were lost from the recording.</summary>
    private const float CaptureOverrunFraction = 0.95f;

    private void StartOutputRecording()
    {
        if (string.IsNullOrEmpty(RecordPath)) return;
        _recordingTo = RecordPath;
        _capture = new AudioEffectCapture { BufferLength = CaptureBufferSeconds };
        AudioServer.AddBusEffect(0, _capture);
        _recordClock.Restart();
    }

    /// <summary>Wall-clock seconds since the recording started (probes write it next to their phases to place a gap).</summary>
    public double RecordSeconds => _recordClock.Elapsed.TotalSeconds;

    /// <summary>Times the capture's buffer was found full (frames lost from the recording, not from the output).</summary>
    public int RecordOverruns { get; private set; }

    /// <summary>Drains the capture into the recording (the audio thread, after each fill).</summary>
    private void DrainCapture()
    {
        if (_capture == null) return;
        var n = _capture.GetFramesAvailable();
        if (n <= 0) return;
        if (n >= (int)(AudioServer.GetMixRate() * CaptureOverrunFraction)) RecordOverruns++;
        var frames = _capture.GetBuffer(n);
        if (_recorded.Count / 2 > MaxRecordSeconds * AudioServer.GetMixRate()) return;
        foreach (var f in frames)
        {
            _recorded.Add(f.X);
            _recorded.Add(f.Y);
        }
    }

    /// <summary>Writes the recording as a 16-bit stereo WAV at the mix rate (truncating conversion, as FileScape's recordings always were).</summary>
    private void WriteRecording()
    {
        if (_recordingTo == null) return;
        var rate = (int)AudioServer.GetMixRate();
        using var w = new System.IO.BinaryWriter(System.IO.File.Create(_recordingTo));
        var bytes = _recorded.Count * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8); w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        foreach (var v in _recorded) w.Write((short)Math.Clamp((int)(v * 32767f), -32768, 32767));
        _recordingTo = null;
    }

    /// <summary>
    /// Starts the audio thread (it tops up the buffer while active; see <see cref="Fill"/>). On a re-entry (the node has
    /// been ready before) an active node resumes playback once it is back inside the tree.
    /// </summary>
    public override void _EnterTree()
    {
        if (_thread != null) return;
        var control = new AudioLoopControl();
        _loop = control;
        _thread = new System.Threading.Thread(AudioLoop) { IsBackground = true, Name = ThreadName, Priority = System.Threading.ThreadPriority.AboveNormal };
        _thread.Start(control);
        // _Ready runs once per node: a re-entering node restarts its player here. Deferred, because the player (a child)
        // enters the tree after this node and can only play inside it.
        if (_player != null && _active) Callable.From(ResumeAfterReentry).CallDeferred();
    }

    /// <summary>Resumes playback after a re-entry, if the node is still inside the tree and active by then.</summary>
    private void ResumeAfterReentry()
    {
        if (!IsInsideTree() || !_active || _player == null) return;
        lock (_gate) StartPlayback();
    }

    /// <summary>
    /// Starts the player if it is stopped (the startup headroom restarts with it), takes its playback and primes it at
    /// once, before the first frame that might stall. Main thread, inside the tree, under <see cref="_gate"/>.
    /// </summary>
    private void StartPlayback()
    {
        if (!_player.Playing) { _player.Play(); _sinceStart.Restart(); }
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        Fill();
    }

    /// <summary>The audio thread: top up, sleep, until the node leaves the tree (its own <paramref name="state"/>, an <see cref="AudioLoopControl"/>, is cleared).</summary>
    private void AudioLoop(object? state)
    {
        var control = (AudioLoopControl)state!;
        var mmcss = JoinProAudioClass();
        var wake = Stopwatch.StartNew();
        try
        {
            while (control.Running)
            {
                // FOLLOW-2 diagnostics (2026-11-17, the real resize gap): how late this thread woke, and how long since the
                // audio server last mixed, so a gap can be placed in this thread, the runtime's pauses or the driver's mixer.
                // Measured outside the lock, folded into the maxima under it (so ResetQueueLow's reset is never undone).
                var loopGapMs = wake.Elapsed.TotalMilliseconds;
                wake.Restart();
                var mixGapMs = AudioServer.GetTimeSinceLastMix() * 1000;
                lock (_gate)
                {
                    LoopGapMaxMs = Math.Max(LoopGapMaxMs, loopGapMs);
                    MixGapMaxMs = Math.Max(MixGapMaxMs, mixGapMs);
                    if (_active) Fill();
                    DrainCapture();
                }

                System.Threading.Thread.Sleep(FillIntervalMs);
            }
        }
        catch (Exception e)
        {
            // An exception on a thread this node started would end the whole process (Godot guards only its own
            // callbacks). Record it, stop filling (the generator runs dry: silence) and report it on the main thread.
            lock (_gate) LastError ??= e;
            ReportFailureDeferred();
        }
        finally
        {
            LeaveProAudioClass(mmcss);
        }
    }

    /// <summary>
    /// The exception that stopped the audio thread (null while all is well; review SR-4). Once set the node renders no more
    /// (<see cref="Fill"/> does nothing, so the player falls silent) and stays silent; the host may read this, log it, and
    /// free and replace the node. The failure is also reported with <see cref="GD.PushError(string)"/> from the main thread.
    /// </summary>
    public Exception? LastError { get; private set; }

    /// <summary>Asks the main thread to report <see cref="LastError"/> (Godot's deferred calls are safe to post from any thread).</summary>
    private void ReportFailureDeferred()
    {
        try
        {
            Callable.From(ReportFailure).CallDeferred();
        }
        catch (Exception)
        {
            // Nothing more can be done from this thread: LastError still holds the failure for the host to read.
        }
    }

    /// <summary>The main thread's report of the audio thread's failure.</summary>
    private void ReportFailure() => GD.PushError($"SynthPlayer ({ThreadName}): the audio thread stopped and the music is silent: {LastError}");

    // ---------------------------------------------------------------- Windows scheduling (FOLLOW-2, 2026-11-17)

    /// <summary>
    /// On Windows the audio thread joins the multimedia scheduler's "Pro Audio" class (MMCSS, as audio apps' threads do) and
    /// asks for 1 ms timer resolution, so it wakes on time when the machine is busy: under a 24-thread CPU load its longest
    /// wake gap reached 33 ms against the 50 ms queued. DJ still heard a gap while resizing that no measurement in FileScape
    /// reproduced (0 skips, a clean mix and a clean device loopback in five runs), so this is margin, not a proven fix.
    /// Both are undone when the thread ends; elsewhere nothing happens (a port adds its own scheduling class here).
    /// </summary>
    private static IntPtr JoinProAudioClass()
    {
        if (!OperatingSystem.IsWindows()) return IntPtr.Zero;
        try
        {
            _ = TimeBeginPeriod(TimerResolutionMs);
            uint index = 0;
            return AvSetMmThreadCharacteristics("Pro Audio", ref index);
        }
        catch (Exception)
        {
            return IntPtr.Zero; // an older or restricted system: the thread keeps its AboveNormal priority
        }
    }

    private static void LeaveProAudioClass(IntPtr handle)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            if (handle != IntPtr.Zero) _ = AvRevertMmThreadCharacteristics(handle);
            _ = TimeEndPeriod(TimerResolutionMs);
        }
        catch (Exception)
        {
            // nothing to undo
        }
    }

    /// <summary>The timer resolution the audio thread asks for while it runs, milliseconds.</summary>
    private const uint TimerResolutionMs = 1;

    [System.Runtime.InteropServices.DllImport("avrt.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

    [System.Runtime.InteropServices.DllImport("avrt.dll")]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

    [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint periodMs);

    [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint periodMs);

    /// <summary>The longest interval between two wakes of the audio thread since <see cref="ResetQueueLow"/>, milliseconds (diagnostics).</summary>
    public double LoopGapMaxMs { get; private set; }

    /// <summary>The longest time since the audio server's last mix seen by the audio thread since <see cref="ResetQueueLow"/>, milliseconds (diagnostics).</summary>
    public double MixGapMaxMs { get; private set; }

    private bool _active;

    /// <summary>
    /// On while the host's scene with sound is shown: the music starts (muted ramp in), and off it stops filling, so the
    /// rest of the game pays nothing for it (FileScape: the Planets view, 2026-11-11). Starts off. Outside the tree it
    /// only records the choice: the node starts playing when it is (re-)entered and ready.
    /// </summary>
    public void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        lock (_gate) ApplySynthMute();
        if (_player == null || !IsInsideTree()) return;
        if (active)
        {
            lock (_gate) StartPlayback();
        }
        else
        {
            lock (_gate)
            {
                _player.Stop();
                _playback = null;
            }
        }
    }

    /// <summary>
    /// Sound off: silences the synth's master (a 15 ms ramp), so the music and every cue are silent while the music's clock
    /// keeps running; turning it back on resumes the music where it would be. A player's choice (FileScape: the sound
    /// button and N, saved in its preferences).
    /// </summary>
    public bool Muted { get; private set; }

    /// <summary>Sets <see cref="Muted"/> (see there).</summary>
    public void SetMuted(bool muted)
    {
        Muted = muted;
        lock (_gate) ApplySynthMute();
        // The player too, at once: the audio thread keeps up to 0.2 s queued ahead (FOLLOW-2), so muting the synth alone
        // let that much already-rendered sound play on after the click.
        if (_player != null) _player.VolumeDb = muted ? MutedVolumeDb : PlayerVolumeDb;
    }

    /// <summary>Flips <see cref="Muted"/>.</summary>
    public void ToggleMute() => SetMuted(!Muted);

    /// <summary>
    /// The host's own silence (a cutscene, a video): silences, or restores, all sound with a short ramp; never louder than
    /// <see cref="Muted"/> allows (it does not change Muted). It holds until the host calls <c>Mute(false)</c>:
    /// <see cref="SetMuted"/> and <see cref="SetActive"/> keep it (review SR-3).
    /// </summary>
    public void Mute(bool muted)
    {
        lock (_gate)
        {
            _hostMuted = muted;
            ApplySynthMute();
        }
    }

    /// <summary>The host's <see cref="Mute"/>, kept so every recomputation of the synth's mute includes it (false by default).</summary>
    private bool _hostMuted;

    /// <summary>The synth is muted while the player chose <see cref="Muted"/>, the host asked for <see cref="Mute"/>, or the node is inactive. Under <see cref="_gate"/>.</summary>
    private void ApplySynthMute() => _synth.Mute(Muted || _hostMuted || !_active);

    /// <summary>
    /// The largest absolute sample pushed to the output since <see cref="ResetOutputPeak"/> (linear, either channel): a
    /// meter a probe reads to show that a muted game sends silence. Cheap: one comparison per sample.
    /// </summary>
    public float OutputPeak { get; private set; }

    /// <summary>Starts a new <see cref="OutputPeak"/> measurement (under the audio lock, so a chunk being pushed cannot write the old peak back).</summary>
    public void ResetOutputPeak()
    {
        lock (_gate) OutputPeak = 0;
    }

    /// <summary>The music's level under a sound preview (linear, 20 %): the preview is clearly heard and the music
    /// does not stop (rationale for 0.2 not recorded).</summary>
    private const float DuckedMusicVolume = 0.2f;

    /// <summary>Lowers the music under a sound preview (and restores it).</summary>
    public void Duck(bool ducked) { lock (_gate) _synth.MusicVolume = ducked ? DuckedMusicVolume : 1f; }

    /// <summary>
    /// Stops the audio thread (waiting up to <see cref="ThreadJoinTimeoutMs"/>; a thread still busy then exits on its own
    /// flag after its top-up), writes any recording and stops the player. <see cref="SetActive"/>'s state is kept, so an
    /// active node that re-enters plays again.
    /// </summary>
    public override void _ExitTree()
    {
        if (_loop != null) _loop.Running = false;
        _loop = null;
        _thread?.Join(ThreadJoinTimeoutMs);
        _thread = null; // safe even if the join timed out: that thread's own flag is cleared, so it ends after its top-up
        lock (_gate) WriteRecording();
        lock (_gate)
        {
            _player?.Stop();
            _playback = null;
        }
    }

    /// <summary>
    /// Renders just enough to bring the queued audio up to <see cref="TargetFill"/> (never more than the buffer has room
    /// for), in chunks of <see cref="PushChunkFrames"/>. Rendering ahead of need would add latency to every effect, so
    /// this deliberately keeps the queue short. Records its own cost in <see cref="LastProcessCost"/>.
    /// </summary>
    private void Fill()
    {
        if (_playback == null || LastError != null) return;
        _cost.Restart();
        var available = _playback.GetFramesAvailable();
        var queued = _capacityFrames - available;
        var skipsNow = _playback.GetSkips();
        if (skipsNow != _lastSkips && _skipLog.Count < MaxSkipLogEntries) _skipLog.Add($"+{skipsNow - _lastSkips} at {_sinceStart.Elapsed.TotalSeconds:0.000} s (queued {queued * 1000 / _rate} ms, last fill {(_sinceFill.IsRunning ? _sinceFill.Elapsed.TotalMilliseconds : -1):0} ms ago, mix {AudioServer.GetTimeSinceLastMix() * 1000:0} ms ago, gc2 {GC.CollectionCount(2)})");
        if (_sinceStart.Elapsed > FirstSoundDuration) AudibleSkips += skipsNow - _lastSkips;
        _lastSkips = skipsNow;
        _sinceFill.Restart();
        QueuedSeconds = (double)queued / _rate;
        QueueLowSeconds = Math.Min(QueueLowSeconds, QueuedSeconds);
        // Startup headroom: for the first StartupHeadroomDuration of playback keep StartupFill queued (the game loads its
        // first scenes and compiles shaders then, and the runtime's collections pause every thread, this one too).
        var fill = _sinceStart.IsRunning && _sinceStart.Elapsed < StartupHeadroomDuration ? StartupFill : TargetFill;
        var target = Math.Min(_capacityFrames, (int)Math.Round(fill.TotalSeconds * _rate));
        var needed = Math.Min(available, target - queued);
        while (needed > 0)
        {
            var n = Math.Min(needed, PushChunkFrames);
            var samples = _interleaved.AsSpan(0, n * 2);
            _synth.Render(samples);
            var peak = OutputPeak;
            for (var i = 0; i < n; i++)
            {
                var l = samples[i * 2];
                var r = samples[i * 2 + 1];
                peak = MathF.Max(peak, MathF.Max(MathF.Abs(l), MathF.Abs(r)));
                _frames[i] = new Vector2(l, r);
            }

            OutputPeak = peak;
            _playback.PushBuffer(new ReadOnlySpan<Vector2>(_frames, 0, n));
            needed -= n;
        }

        _cost.Stop();
        LastProcessCost = _cost.Elapsed;
    }
}
