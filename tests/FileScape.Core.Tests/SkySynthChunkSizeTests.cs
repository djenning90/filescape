using System.Runtime.InteropServices;
using FileScape.Core.Audio;
using FileScape.Core.Planets;
using static FileScape.Core.Tests.SkySynthKit;

namespace FileScape.Core.Tests;

/// <summary>
/// How the synth's output depends on how its caller chunks the render (2026-11-29, before the synth extraction, B2): ten
/// seconds rendered in chunks that are whole 64-frame blocks (64, 512, 1024) are byte-equal, with the effects arriving at
/// the same frames; a chunk that splits a block (1023) is not, and its difference is pinned as small.
/// Why it exists: the Godot adapter (SkyAudio) renders at most 512 frames at a time and as much as its buffer lacks,
/// the offline renders and tests use other sizes, and the claim was only a comment (SkySynth.Sketches.cs: "any size gives
/// the same samples, the blocks inside are 64 frames"), which holds only for whole blocks. The golden baseline and any
/// adapter after the extraction rely on knowing which.
/// What a change must preserve: an effect called between two chunks takes effect at the frame where the first chunk
/// ended, whatever the sizes before it; a chunk that would cross an effect's frame is split there, as an adapter's lock
/// does (effects are called between renders).
/// </summary>
public class SkySynthChunkSizeTests
{
    /// <summary>How long each script plays, seconds.</summary>
    private const double ScriptSeconds = 10;

    /// <summary>The whole-block chunk sizes compared, frames: the synth's own 64-frame block, the adapter's largest chunk (512), and a sketch's chunk (1024).</summary>
    private static readonly int[] WholeBlockChunkFrames = [64, 512, 1024];

    /// <summary>A chunk size that never lines up with the 64-frame block, frames.</summary>
    private const int SplitBlockChunkFrames = 1023;

    /// <summary>The largest sample difference a block-splitting chunk may make (full scale 1): about four times what was measured (0.012), well under a note's level.</summary>
    private const float MaxSplitBlockDifference = 0.05f;

    /// <summary>One 60 Hz game frame, frames: per-frame effects (the warning, Fly) are called this often.</summary>
    private const int GameFrame = 735;

    /// <summary>A script: the synth it starts from and its effects at fixed frames.</summary>
    private sealed record Script(Func<SkySynth> Make, IReadOnlyList<(long Frame, Action<SkySynth> Effect)> Effects);

    private static long At(double seconds) => Frames(seconds);

    /// <summary>
    /// A world, a jump, the overlook with a bell and a world named during it, the return, a launch with a per-frame flight
    /// and a landing (with the game's minimum dwell).
    /// </summary>
    private static Script Journey()
    {
        var effects = new List<(long, Action<SkySynth>)>
        {
            (0, s => s.SetWorld(PlanetTheme.Library, Band(1), 1)),
            (At(1.0), s => s.Jump()),
            (At(2.0), s => s.SetExperience(MusicExperience.Overlook)),
            (At(3.3), s => s.BellToll()),
            (At(4.1), s => s.SetWorld(PlanetTheme.Workshop, Repo, 1)),
            (At(5.0), s => s.SetExperience(MusicExperience.World)),
            (At(6.5), s => s.WindUp(TimeSpan.FromSeconds(0.4))),
            (At(6.9), s => s.Launch()),
        };
        for (var f = At(6.9); f < At(8.9); f += GameFrame)
        {
            var p = (float)((f - At(6.9)) / (double)(At(8.9) - At(6.9)));
            effects.Add((f, s => s.Fly(p)));
        }

        effects.Add((At(8.9), s => { s.Fly(1); s.Land(8); s.SetWorld(PlanetTheme.Hearth, Hub, 2); s.Arrive(); }));
        effects.Add((At(9.4), s => s.Select()));
        return new(() => new SkySynth(5, PlanetTheme.Library, Rate, Band(1)) { MinimumDwell = SkySynth.GameMinimumDwell }, effects);
    }

    /// <summary>A hazard world: a per-frame warning that rises, the fall with a last effort, the return; and a mute ramp.</summary>
    private static Script Hazard()
    {
        var effects = new List<(long, Action<SkySynth>)> { (0, s => s.SetWorld(PlanetTheme.Vault, HazardWorld, 1)) };
        for (var f = At(1); f < At(4); f += GameFrame)
        {
            var n = (float)((f - At(1)) / (double)(At(4) - At(1)));
            effects.Add((f, s => s.HazardWarning(n)));
        }

        effects.Add((At(4), s => s.FallStart()));
        for (var f = At(4); f < At(6.5); f += GameFrame)
        {
            var p = (float)((f - At(4)) / (double)(At(6.5) - At(4)));
            effects.Add((f, s => s.Fall(p)));
        }

        effects.Add((At(5), s => s.LastEffort()));
        effects.Add((At(6.5), s => { s.Fall(1); s.SetWorld(PlanetTheme.Meadow, Band(1), 2); s.FallReturn(); s.Arrive(); }));
        effects.Add((At(8), s => s.Mute(true)));
        effects.Add((At(8.6), s => s.Mute(false)));
        effects.Add((At(9), s => s.MusicVolume = 0.2f));
        return new(() => new SkySynth(9, PlanetTheme.Vault, Rate, HazardWorld), effects);
    }

    /// <summary>Renders the script in chunks of at most <paramref name="chunk"/> frames, split at each effect's frame.</summary>
    private static float[] Render(Script script, int chunk, List<MelodyNote>? notes = null)
    {
        var s = script.Make();
        if (notes != null) s.MelodyObserver = notes.Add;
        var total = Frames(ScriptSeconds);
        var output = new float[total * 2];
        var effects = script.Effects.OrderBy(e => e.Frame).ToList(); // stable: effects at one frame keep their order
        var next = 0;
        long frame = 0;
        while (frame < total)
        {
            while (next < effects.Count && effects[next].Frame <= frame) effects[next++].Effect(s);
            var end = Math.Min(frame + chunk, total);
            if (next < effects.Count) end = Math.Min(end, effects[next].Frame);
            s.Render(output.AsSpan((int)(frame * 2), (int)((end - frame) * 2)));
            frame = end;
        }

        return output;
    }

    public static TheoryData<string> Scripts() => new("journey", "hazard");

    private static Script ScriptNamed(string name) => name == "journey" ? Journey() : Hazard();

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Ten_seconds_in_chunks_of_whole_blocks_64_512_and_1024_frames_are_byte_equal(string name)
    {
        var script = ScriptNamed(name);
        var reference = Render(script, WholeBlockChunkFrames[0]);
        reference.Should().Contain(x => MathF.Abs(x) > 1e-3f, "the script makes sound (a silent render would compare equal trivially)");
        foreach (var chunk in WholeBlockChunkFrames.Skip(1))
        {
            var other = Render(script, chunk);
            var first = MemoryMarshal.AsBytes(reference.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(other.AsSpan())) ? -1 : FirstDifference(reference, other);
            first.Should().Be(-1, $"{name}: chunks of {chunk} frames give the samples of chunks of {WholeBlockChunkFrames[0]} (first difference at sample {first})");
        }
    }

    /// <summary>
    /// A chunk that is not a whole number of 64-frame blocks (1023) is <b>not</b> byte-equal (measured 2026-11-29, WSL:
    /// first difference at frame 960, the end of the first chunk's last whole block; at most 0.012 in the journey and 0.007
    /// in the hazard script, against peaks of 0.35 and 0.32). The synth works in 64-frame blocks and 16-frame control steps
    /// counted from the start of each <see cref="SkySynth.Render(Span{float})"/> call, and the block's gains, duck and
    /// flight smoothing step once per block, so a short block moves that grid: a small, inaudible-in-isolation change of
    /// envelopes and ramps, not of notes or timing. What this pins: the change stays that small. The game's adapter renders
    /// whatever its buffer lacks (not whole blocks), so live output was never sample-reproducible; offline renders and every
    /// hash (the golden baseline, the cycle hashes, the behaviour baseline) must keep their exact chunking, and an adapter
    /// that needs reproducible output must render whole blocks.
    /// </summary>
    [Theory]
    [MemberData(nameof(Scripts))]
    public void A_chunk_that_splits_a_block_changes_the_samples_only_slightly(string name)
    {
        var script = ScriptNamed(name);
        var (referenceNotes, splitNotes) = (new List<MelodyNote>(), new List<MelodyNote>());
        var reference = Render(script, WholeBlockChunkFrames[0], referenceNotes);
        var split = Render(script, SplitBlockChunkFrames, splitNotes);
        splitNotes.Should().Equal(referenceNotes, $"{name}: the same melody notes on the same frames");
        var maxDifference = 0f;
        for (var i = 0; i < reference.Length; i++) maxDifference = MathF.Max(maxDifference, MathF.Abs(reference[i] - split[i]));
        maxDifference.Should().BeLessThan(MaxSplitBlockDifference, $"{name}: chunks of {SplitBlockChunkFrames} frames shift the block grid, never the notes");
    }

    private static int FirstDifference(float[] a, float[] b)
    {
        for (var i = 0; i < a.Length; i++)
        {
            if (BitConverter.SingleToInt32Bits(a[i]) != BitConverter.SingleToInt32Bits(b[i])) return i;
        }

        return -1;
    }
}
