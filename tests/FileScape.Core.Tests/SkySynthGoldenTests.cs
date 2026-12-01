using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using FileScape.Core.Music;
using FileScape.Core.Planets;
using FileScape.Synth;
using FileScape.Synth.Compositions;
using FileScape.Synth.Scores;
using FileScape.Synth.Theory;
using static FileScape.Core.Tests.SkySynthKit;
using Xunit.Abstractions;

namespace FileScape.Core.Tests;

/// <summary>Runs only when SKYSYNTH_GOLDEN_OUT names an output file (the synth extraction's audio baseline, B2); otherwise skipped.</summary>
public sealed class SkySynthGoldenFactAttribute : FactAttribute
{
    public SkySynthGoldenFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SkySynthGoldenTests.OutVariable)))
        {
            Skip = $"Set {SkySynthGoldenTests.OutVariable} to a file to write the golden audio hashes of every synth scenario.";
        }
    }
}

/// <summary>
/// The golden audio baseline for the synth extraction (Milestone B2, 2026-11-29): one line per scenario with the SHA-256
/// of the <b>raw float</b> output (interleaved stereo, little-endian IEEE 754 bytes, not 16-bit), driven only through the
/// public API, so a run before a refactor and a run after it can be compared exactly with <c>diff</c>. Opt-in: it runs
/// only when <c>SKYSYNTH_GOLDEN_OUT</c> names the output file.
/// <para>What it covers: steady state of every <see cref="MusicIdentity"/> at visits 1–3 on five palettes; the other
/// places' packing (worktree, echo inside a repository); every <see cref="StarterTheme"/> on the hub and the switches
/// between them; <see cref="SkySynth.SetExperience"/> overlook/overview transitions and returns; the minimum dwell, quick
/// hops and the memory's resume and forgetting; every cue (movement, launch and landing, selection, hazard warning, fall
/// and return, bell, lighthouse, scenery replies, recovery twirl, last effort); flights and their builds; mute, master and
/// music volume; the sketches through <see cref="SynthEngine.RenderScore(SketchScore, InstrumentVoicing, AuroraFeatures, int, int)"/> with
/// and without each aurora feature; the behaviour baseline's own cue script; whole cycles of every score (the cycle hashes' script); all at the
/// engine's default voicing (Expressive since synth 0.6), then every scenario again at <see cref="InstrumentVoicing.Classic"/> under a
/// "/classic" label, which must equal the 0.5 lines (tools/golden-classic-check.py). Beside each hash: the
/// <see cref="SkySynth.MelodyObserver"/> stream's count and hash, the synth's observable state at the end (identity, key,
/// piece, <see cref="SkySynth.LastArrival"/>, <see cref="SkySynth.LastBellToll"/>…), and as text the
/// <see cref="SkySynth.AlignToGrid"/> answers, a few full note streams and the static tables (keys, tempi, pieces).</para>
/// <para>File format: lines starting with <c>#</c> are the header (format, commit, SDK, runtime, OS) and differ between
/// runs by design; every other line is <c>label value…</c> with a label free of spaces. Compare two runs with
/// <c>diff &lt;(grep -v '^#' before.txt) &lt;(grep -v '^#' after.txt)</c>. The comparison is exact and per OS: the
/// maths library differs between Linux and Windows in the last bits (see the two hashes in the synth
/// repository's <c>SkySynthTests.Drama.cs</c>), so compare a WSL run with a WSL run and a Windows run with a Windows run, on the same
/// SDK (the header names it).</para>
/// <para>How to run: <c>SKYSYNTH_GOLDEN_OUT=/tmp/golden.txt tools/fs.sh test-wsl --filter
/// "FullyQualifiedName~SkySynthGoldenTests"</c>, and on Windows the same with <c>tools/fs.sh test</c> and
/// <c>WSLENV=SKYSYNTH_GOLDEN_OUT/p</c> (so the path is translated). <c>SKYSYNTH_GOLDEN_COMMIT</c> and
/// <c>SKYSYNTH_GOLDEN_SDK</c> override the header's commit and SDK when the test cannot ask git or dotnet itself.</para>
/// <para>What a change must preserve: a scenario's label and its script, call for call, frame for frame, are the baseline;
/// since the extraction the same table runs through FileScape's mapping (<see cref="WorldMusic"/>: PlanetTheme and
/// WorldCharacter → the library's place), so the file captured before it and the file written now compare like with like. Add scenarios at the end of a section; never change an existing one's
/// script without recapturing the "before" file on the baseline commit. Scenarios run in parallel, each on its own synth:
/// nothing here may share mutable state.</para>
/// </summary>
public class SkySynthGoldenTests(ITestOutputHelper output)
{
    internal const string OutVariable = "SKYSYNTH_GOLDEN_OUT";

    /// <summary>The file format's version (the first header line): raise it when the line syntax changes.</summary>
    private const int FormatVersion = 1;

    /// <summary>
    /// The render step, frames: one 60 Hz game frame at 44.1 kHz, as the app's effects arrive between chunks. Not a whole
    /// number of the synth's 64-frame blocks, so the chunking is part of the baseline (SkySynthChunkSizeTests: only
    /// whole-block chunks are byte-equal); keep it, and the 4410-frame blocks of the behaviour-baseline section.
    /// </summary>
    private const int StepFrames = 735;

    /// <summary>How long each steady-state scenario plays, seconds: past the arrival's intro into the first phrases.</summary>
    private const double SteadySeconds = 8;

    /// <summary>The palettes the steady state is heard on: the hub's, a bright one, the reference (Library), a dark one, the last member.</summary>
    private static readonly PlanetTheme[] SteadyPalettes = [PlanetTheme.Hearth, PlanetTheme.Meadow, PlanetTheme.Library, PlanetTheme.Vault, PlanetTheme.Veiled];

    /// <summary>Places beyond the representative character of each identity: a worktree (the alternative figure), folders inside a repository (the echo), every band, the baseline's deep folder.</summary>
    private static readonly WorldCharacter[] ExtraPlaces =
        [Worktree, Band(1), Band(2), Band(3), Band(4), Band(2, repositoryId: 42), Band(3, repositoryId: 42), new(WorldKind.Folder, 7, 4, 5), new(WorldKind.Repository, 2, 0, 5)];

    /// <summary>Every place kind with its bands, inside a project or not (the key tables are written for each).</summary>
    private static readonly WorldCharacter[] KeyPlaces =
        [Hub, Windows, Wsl, Repo, Worktree, Band(1), Band(2), Band(3), Band(4), Band(2, repositoryId: 42), Band(3, repositoryId: 42), HazardWorld];

    // ------------------------------------------------------------------ the take: one scenario's synth, hash and notes

    /// <summary>
    /// One scenario's run: renders its synth in <see cref="StepFrames"/> chunks into a running SHA-256 of the raw float
    /// bytes, records the melody notes, and collects text values. The helpers (<see cref="Walk"/>, <see cref="Flight"/>,
    /// <see cref="Travel"/>) are the app's scripts as the synth tests' <c>Route</c> (FileScape 3ea5e63) plays them.
    /// </summary>
    private sealed class Take
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly IncrementalHash _noteHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly float[] _buffer = new float[StepFrames * 2];
        private readonly StringBuilder? _noteText;

        public Take(SkySynth? synth, bool keepNotes)
        {
            S = synth!;
            if (keepNotes) _noteText = new StringBuilder();
            if (synth is null) return;
            synth.MelodyObserver = n =>
            {
                var line = string.Create(CultureInfo.InvariantCulture, $"{n.Frame} {n.MidiNote} {n.Part} {n.Variation}");
                _noteHash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
                NoteCount++;
                _noteText?.Append(line).Append('\n');
            };
        }

        public SkySynth S { get; }

        /// <summary>The voicing the scenario renders at: a sketch script passes it to the offline render (<see cref="Sketch"/>).</summary>
        public InstrumentVoicing Voicing { get; init; } = SynthEngine.DefaultVoicing;

        /// <summary>A sketch rendered offline at this take's <see cref="Voicing"/> (<see cref="SynthEngine.RenderScore(SketchScore, InstrumentVoicing, AuroraFeatures, int, int)"/>).</summary>
        public void Sketch(SketchScore score, AuroraFeatures auroraOff = AuroraFeatures.None, int sampleRateHz = SkySynth.DefaultSampleRateHz, int seed = 72) =>
            Add(SkySynth.RenderScore(score, Voicing, auroraOff, sampleRateHz, seed));

        public int NoteCount { get; private set; }

        public long Frames { get; private set; }

        public List<(string Name, string Value)> Values { get; } = [];

        public string? NoteText => _noteText?.ToString();

        /// <summary>Seconds rendered so far.</summary>
        public double T => Frames / (double)Rate;

        /// <summary>Renders <paramref name="seconds"/> more, calling <paramref name="each"/> (with the seconds since this call began) before every chunk.</summary>
        public void Play(double seconds, Action<double>? each = null)
        {
            var target = Frames + SkySynthKit.Frames(seconds);
            var start = Frames;
            while (Frames < target)
            {
                each?.Invoke((Frames - start) / (double)Rate);
                var n = (int)Math.Min(StepFrames, target - Frames);
                var span = _buffer.AsSpan(0, n * 2);
                S.Render(span);
                Add(span);
            }
        }

        public void Add(ReadOnlySpan<float> samples)
        {
            _hash.AppendData(MemoryMarshal.AsBytes(samples));
            Frames += samples.Length / 2;
        }

        public void Value(string name, string value) => Values.Add((name, value));

        public string Hash() => Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();

        public string NoteHash() => Convert.ToHexString(_noteHash.GetHashAndReset()).ToLowerInvariant();

        /// <summary>Footsteps every 0.36 s from 0.3 s on, for <paramref name="seconds"/> (Route.Walk).</summary>
        public void Walk(double seconds)
        {
            var next = 0.3;
            Play(seconds, now =>
            {
                if (now < next) return;
                S.Step(0.6f);
                next += 0.36;
            });
        }

        /// <summary>A launch as the app makes it (Route.Flight): a 0.4 s wind-up on the grid, Fly every frame, landing at 8 m/s, SetWorld, Arrive.</summary>
        public void Flight(PlanetTheme theme, WorldCharacter character, int visits, double flightSeconds = 2.0, MusicIdentity? score = null)
        {
            var windUp = S.AlignToGrid(TimeSpan.FromSeconds(0.4), TimeSpan.FromSeconds(0.09));
            Value("windup-ticks", windUp.Ticks.ToString(CultureInfo.InvariantCulture));
            S.WindUp(windUp);
            Play(windUp.TotalSeconds);
            S.Launch();
            Play(flightSeconds, now => S.Fly((float)(now / flightSeconds)));
            S.Fly(1);
            S.Land(8);
            S.SetWorld(theme, character, visits, score ?? WorldMusic.IdentityOf(character));
            S.Arrive();
        }

        /// <summary>A launch with the flight's swell (Route.Travel): a 0.75 s wind-up on the grid, Fly and SetFlight every frame for 2.4 s, landing at 6 m/s.</summary>
        public void Travel(PlanetTheme theme, WorldCharacter character, int visits)
        {
            var windUp = S.AlignToGrid(TimeSpan.FromSeconds(0.75), TimeSpan.FromSeconds(0.09));
            Value("windup-ticks", windUp.Ticks.ToString(CultureInfo.InvariantCulture));
            S.WindUp(windUp);
            Play(windUp.TotalSeconds);
            S.Launch();
            Play(2.4, now =>
            {
                var p = (float)(now / 2.4);
                S.Fly(p);
                S.SetFlight(MathF.Sin(MathF.PI * Math.Clamp(p, 0, 1)));
            });
            S.Fly(1);
            S.SetFlight(0);
            S.Land(6);
            S.SetWorld(theme, character, visits);
            S.Arrive();
        }
    }

    /// <summary>
    /// A scenario: its label, how its synth is made (null for a pure sketch render), its script, whether its full note
    /// stream is written, and the voicing it renders at (null: the engine's default, <see cref="SynthEngine.DefaultVoicing"/>;
    /// set on the synth as soon as it is made, before its script, and on the take for the sketch renders).
    /// </summary>
    private sealed record Scenario(string Label, Func<SkySynth?> Make, Action<Take> Run, bool Notes = false, InstrumentVoicing? Voicing = null);

    private static string R(float x) => x.ToString("R", CultureInfo.InvariantCulture);

    private static string Place(WorldCharacter c) =>
        $"{c.Kind}-d{c.Depth}-b{c.Band}-r{c.RepositoryId}{(c.Worktree ? "-wt" : "")}";

    private static string Key(MusicalKey k) => $"{k.RootMidiNote}:{k.Mode}:{string.Join(',', k.IntervalsSemitones)}";

    private static string Notes(IReadOnlyList<int> notes) => notes.Count == 0 ? "-" : string.Join(',', notes);

    /// <summary>The synth's observable state after a scenario, as one line of text.</summary>
    private static string State(SkySynth s)
    {
        string Try(Func<string> f)
        {
            try { return f(); }
            catch (Exception e) { return "!" + e.GetType().Name; }
        }

        return string.Join(' ',
            "frames=" + s.FramesRendered,
            "identity=" + s.Identity,
            "playing=" + Try(() => s.PlayingIdentity.ToString()),
            "palette=" + Try(() => s.PlayingPalette.ToString()),
            "key=" + Try(() => Key(s.Key)),
            "playingkey=" + Try(() => Key(s.PlayingKey)),
            "experience=" + s.Experience,
            "piece=" + Try(() => s.PlayingPieceName ?? "-"),
            "piecevar=" + Try(() => s.PieceVariation.ToString(CultureInfo.InvariantCulture)),
            "bar=" + Try(() => s.PlayingBar.ToString(CultureInfo.InvariantCulture)),
            "variation=" + s.Variation,
            "development=" + s.Development,
            "bpm=" + Try(() => R(s.TempoBeatsPerMinute)),
            "held=" + s.ChangeHeld,
            "hub=" + s.HubTheme,
            "arrival=" + s.LastArrival.Frame + "/" + s.LastArrival.RootMidi,
            "bell=" + s.LastBellToll.Frame + "/" + Notes(s.LastBellToll.MidiNotes),
            "landmark=" + s.LastLandmarkReply.Frame + "/" + Notes(s.LastLandmarkReply.MidiNotes),
            "pulses=" + s.WarningPulses,
            "voices=" + s.ActiveVoices + "/" + s.ActiveMusicVoices);
    }

    // ------------------------------------------------------------------ the scenario table

    private static SkySynth Cueing(int seed = 7, PlanetTheme theme = PlanetTheme.Library, WorldCharacter? c = null)
    {
        var place = c ?? Band(2);
        var s = WorldMusic.NewSynth(seed, theme, place, Rate);
        s.SetWorld(theme, place, 1);
        return s;
    }

    private static SkySynth Game(int seed, PlanetTheme theme, WorldCharacter start)
    {
        var s = WorldMusic.NewSynth(seed, theme, start, Rate);
        s.MinimumDwell = WorldMusic.GameMinimumDwell;
        return s;
    }

    /// <summary>A cue scenario on the cue base: a second of music, the cue, three seconds after.</summary>
    private static Scenario Cue(string name, Action<SkySynth> cue, PlanetTheme theme = PlanetTheme.Library, WorldCharacter? c = null) =>
        new($"cue/{theme}/{Place(c ?? Band(2))}/{name}", () => Cueing(7, theme, c), t =>
        {
            t.Play(1);
            cue(t.S);
            t.Play(3);
        });

    /// <summary>Sections 1–13: every scenario at the default voicing (see <see cref="Scenarios"/> for 14).</summary>
    private static IEnumerable<Scenario> DefaultScenarios()
    {
        // 1. Steady state: every identity's representative place at visits 1–3 (its score chosen before the first downbeat,
        //    as the cycle hashes do), on five palettes.
        foreach (var palette in SteadyPalettes)
        {
            foreach (var id in Enum.GetValues<MusicIdentity>())
            {
                for (var v = 1; v <= 3; v++)
                {
                    var (p, i, visits) = (palette, id, v);
                    yield return new($"steady/{p}/{i}/v{visits}", () => WorldMusic.NewSynth(66, p, CharacterOf(i), Rate), t =>
                    {
                        t.S.SetWorld(p, CharacterOf(i), visits, i);
                        t.Play(SteadySeconds);
                    }, Notes: p == PlanetTheme.Library && visits == 1 && i is MusicIdentity.Hub or MusicIdentity.Repository);
                }
            }
        }

        // 2. Other places through IdentityOf (the world key's packing: worktree, echo, repository id), and the constructor
        //    alone, SetTheme (now SetPalette with the theme's palette) and the defaults.
        foreach (var palette in new[] { PlanetTheme.Hearth, PlanetTheme.Library })
        {
            foreach (var c in ExtraPlaces)
            {
                var (p, place) = (palette, c);
                yield return new($"place/{p}/{Place(place)}/v1", () => WorldMusic.NewSynth(21, p, place, Rate), t =>
                {
                    t.S.SetWorld(p, place, 1);
                    t.Play(SteadySeconds);
                });
                yield return new($"ctor/{p}/{Place(place)}", () => WorldMusic.NewSynth(21, p, place, Rate), t => t.Play(6));
            }
        }

        yield return new("ctor/default", () => new SkySynth(), t => t.Play(6));
        yield return new("ctor/seed2", () => new SkySynth(seed: 2), t => t.Play(6));
        yield return new("ctor/rate48000", () => WorldMusic.NewSynth(3, PlanetTheme.Chime, Band(1), 48000), t => t.Play(4));
        yield return new("ctor/rate8000", () => WorldMusic.NewSynth(3, PlanetTheme.Chime, Band(1), LowRate), t => t.Play(4));
        yield return new("settheme/Library-to-Meadow", () => Cueing(9), t =>
        {
            t.Play(2);
            t.S.SetPalette(WorldMusic.PaletteOf(PlanetTheme.Meadow));
            t.Play(4);
        });

        // 3. The starter themes on the hub (AD-95): each one at visits 1 and 2, a switch while it plays, a choice made
        //    away from the hub, and a return from the overview.
        foreach (var theme in StarterThemes.All)
        {
            for (var v = 1; v <= 2; v++)
            {
                var (st, visits) = (theme, v);
                yield return new($"starter/{st}/Hearth/v{visits}", () => Game(2026, PlanetTheme.Hearth, Hub), t =>
                {
                    t.S.SetHubTheme(st);
                    t.S.SetWorld(PlanetTheme.Hearth, Hub, visits);
                    t.Play(12);
                }, Notes: visits == 1 && st == StarterTheme.Homecoming);
            }
        }

        yield return new("starter/Homecoming/Library/v1", () => Game(2026, PlanetTheme.Library, Hub), t =>
        {
            t.S.SetHubTheme(StarterTheme.Homecoming);
            t.S.SetWorld(PlanetTheme.Library, Hub, 1);
            t.Play(12);
        });
        yield return new("starter/switch-Classic-Homecoming-AuroraDrift", () => Game(2026, PlanetTheme.Hearth, Hub), t =>
        {
            t.S.SetWorld(PlanetTheme.Hearth, Hub, 1);
            t.Play(4);
            t.S.SetHubTheme(StarterTheme.Homecoming);
            t.Play(5);
            t.S.SetHubTheme(StarterTheme.AuroraDrift);
            t.Play(5);
        });
        yield return new("starter/chosen-away-Revised", () => Game(2026, PlanetTheme.Meadow, Band(1)), t =>
        {
            t.S.SetWorld(PlanetTheme.Meadow, Band(1), 1);
            t.Play(2);
            t.S.SetHubTheme(StarterTheme.Revised);
            t.Play(2);
            t.S.SetWorld(PlanetTheme.Hearth, Hub, 2);
            t.S.Arrive();
            t.Play(8);
        });
        yield return new("starter/Homecoming-overview-return", () => Game(2026, PlanetTheme.Hearth, Hub), t =>
        {
            t.S.SetHubTheme(StarterTheme.Homecoming);
            t.S.SetWorld(PlanetTheme.Hearth, Hub, 1);
            t.Play(4);
            t.S.SetExperience(MusicExperience.Overview);
            t.Play(5);
            t.S.SetExperience(MusicExperience.World);
            t.Play(6);
        });

        // 4. Experiences (AD-79): world → overlook → world → overview → world, with the game's dwell, from several places;
        //    later visits; overview straight to overlook; a place named during an experience.
        foreach (var (palette, c) in new[] { (PlanetTheme.Hearth, Hub), (PlanetTheme.Workshop, Repo), (PlanetTheme.Workshop, Worktree), (PlanetTheme.Library, Band(2)), (PlanetTheme.Vault, HazardWorld) })
        {
            var (p, place) = (palette, c);
            yield return new($"experience/{p}/{Place(place)}/round", () => Game(4, p, place), t =>
            {
                t.S.SetWorld(p, place, 1);
                t.Play(2);
                t.S.SetExperience(MusicExperience.Overlook);
                t.Play(5);
                t.S.SetExperience(MusicExperience.World);
                t.Play(3);
                t.S.SetExperience(MusicExperience.Overview);
                t.Play(5);
                t.S.SetExperience(MusicExperience.World);
                t.Play(3);
            }, Notes: place == Band(2));
        }

        for (var v = 2; v <= 3; v++)
        {
            var visits = v;
            yield return new($"experience/Library/overlook-v{visits}", () => Game(4, PlanetTheme.Library, Band(2)), t =>
            {
                t.S.SetWorld(PlanetTheme.Library, Band(2), 1);
                t.Play(1);
                t.S.SetExperience(MusicExperience.Overlook, visits);
                t.Play(6);
            });
            yield return new($"experience/Library/overview-v{visits}", () => Game(4, PlanetTheme.Library, Band(2)), t =>
            {
                t.S.SetWorld(PlanetTheme.Library, Band(2), 1);
                t.Play(1);
                t.S.SetExperience(MusicExperience.Overview, visits);
                t.Play(6);
            });
        }

        yield return new("experience/Library/overview-to-overlook", () => Game(4, PlanetTheme.Library, Band(2)), t =>
        {
            t.S.SetWorld(PlanetTheme.Library, Band(2), 1);
            t.Play(1);
            t.S.SetExperience(MusicExperience.Overview);
            t.Play(3);
            t.S.SetExperience(MusicExperience.Overlook);
            t.Play(3);
            t.S.SetExperience(MusicExperience.World);
            t.Play(3);
        });
        yield return new("experience/Library/place-named-during", () => Game(4, PlanetTheme.Library, Band(2)), t =>
        {
            t.S.SetWorld(PlanetTheme.Library, Band(2), 1);
            t.Play(1.5);
            t.S.SetExperience(MusicExperience.Overlook);
            t.Play(2);
            t.S.SetWorld(PlanetTheme.Meadow, Band(3), 1);
            t.Play(2);
            t.S.SetExperience(MusicExperience.World);
            t.Play(5);
        });
        yield return new("experience/Library/no-dwell-round", () => Cueing(4), t =>
        {
            t.Play(1);
            t.S.SetExperience(MusicExperience.Overlook);
            t.Play(3);
            t.S.SetExperience(MusicExperience.World);
            t.Play(3);
        });

        // 5. The minimum dwell, quick hops and the memory (AD-49, AD-79).
        foreach (var dwell in new[] { true, false })
        {
            var game = dwell;
            yield return new($"dwell/{(game ? "game" : "none")}/quick-hops", () => game ? Game(7, PlanetTheme.Hearth, Hub) : WorldMusic.NewSynth(7, PlanetTheme.Hearth, Hub, Rate), t =>
            {
                t.Play(1);
                t.S.SetWorld(PlanetTheme.Library, Band(1), 1);
                t.S.Arrive();
                t.Play(0.5);
                t.S.SetWorld(PlanetTheme.Meadow, Band(2), 1);
                t.S.Arrive();
                t.Play(0.3);
                t.S.SetWorld(PlanetTheme.Theatre, Band(3), 1);
                t.S.Arrive();
                t.Play(0.3);
                t.S.SetWorld(PlanetTheme.Workshop, Repo, 1);
                t.S.Arrive();
                t.Play(8);
            });
        }

        yield return new("dwell/game/hazard-not-held", () => Game(7, PlanetTheme.Meadow, Band(1)), t =>
        {
            t.S.SetWorld(PlanetTheme.Meadow, Band(1), 1);
            t.Play(1);
            t.S.SetWorld(PlanetTheme.Meadow, Band(2), 1);
            t.Play(0.5);
            t.S.SetWorld(PlanetTheme.Vault, HazardWorld, 1);
            t.Play(6);
        });
        yield return new("memory/resume", () => Game(11, PlanetTheme.Library, Band(1)), t =>
        {
            t.S.SetWorld(PlanetTheme.Library, Band(1), 1);
            t.Play(6);
            t.S.SetWorld(PlanetTheme.Workshop, Repo, 1);
            t.S.Arrive();
            t.Play(6);
            t.S.SetWorld(PlanetTheme.Library, Band(1), 2);
            t.S.Arrive();
            t.Play(6);
            t.S.SetWorld(PlanetTheme.Workshop, Repo, 2);
            t.S.Arrive();
            t.Play(4);
        }, Notes: true);
        yield return new("memory/forgotten", () => WorldMusic.NewSynth(11, PlanetTheme.Library, Band(1), Rate), t =>
        {
            t.S.SetWorld(PlanetTheme.Library, Band(1), 1);
            t.Play(3);
            var others = new (PlanetTheme, WorldCharacter)[]
            {
                (PlanetTheme.Meadow, Band(1)), (PlanetTheme.Workshop, Band(1)), (PlanetTheme.Chime, Band(1)), (PlanetTheme.Theatre, Band(1)),
                (PlanetTheme.Vault, Band(1)), (PlanetTheme.Crystal, Band(1)), (PlanetTheme.Wild, Band(1)), (PlanetTheme.Quiet, Band(1)), (PlanetTheme.Veiled, Band(1)),
            };
            foreach (var (p, c) in others)
            {
                t.S.SetWorld(p, c, 1);
                t.S.Arrive();
                t.Play(1.5);
            }

            t.S.SetWorld(PlanetTheme.Library, Band(1), 2);
            t.S.Arrive();
            t.Play(6);
        });

        // 6. Cues on the cue base (Library, depth band 2, seed 7): a second of music, the cue, three seconds after.
        yield return Cue("step-0.6", s => s.Step(0.6f));
        yield return Cue("step-1", s => s.Step(1));
        yield return Cue("jump", s => s.Jump());
        yield return Cue("airjump", s => s.AirJump());
        yield return Cue("land-3", s => s.Land(3));
        yield return Cue("land-6-arrive", s => { s.Land(6); s.Arrive(); });
        yield return Cue("land-12", s => s.Land(12));
        yield return Cue("land-30", s => s.Land(30));
        yield return Cue("arrive", s => s.Arrive());
        yield return Cue("select", s => s.Select());
        yield return Cue("inspect", s => s.Inspect());
        yield return Cue("open", s => s.Open());
        yield return Cue("deny", s => s.Deny());
        for (var i = 0; i < 6; i++)
        {
            var index = i;
            yield return Cue($"chime-{index}", s => s.Chime(index));
        }

        yield return Cue("belltoll", s => s.BellToll());
        yield return Cue("lighthouse", s => s.LighthouseCall());
        foreach (var voice in Enum.GetValues<SceneryVoice>())
        {
            for (var variant = 0; variant < 4; variant++)
            {
                var (sv, va) = (voice, variant);
                yield return Cue($"scenery-{sv}-{va}", s => s.SceneryReply(sv, va));
            }
        }

        yield return Cue("recovery-twirl", s => s.RecoveryTwirl());
        yield return Cue("last-effort", s => s.LastEffort());
        yield return Cue("fire-everything", FireEverything);
        yield return Cue("windup-0.6", s => s.WindUp(TimeSpan.FromSeconds(0.6)));
        yield return Cue("launch", s => s.Launch());
        foreach (var (palette, c) in new[] { (PlanetTheme.Hearth, Hub), (PlanetTheme.Workshop, Repo), (PlanetTheme.Vault, HazardWorld) })
        {
            yield return Cue("belltoll", s => s.BellToll(), palette, c);
            yield return Cue("lighthouse", s => s.LighthouseCall(), palette, c);
            yield return Cue("arrive", s => s.Arrive(), palette, c);
            yield return Cue("chime-2", s => s.Chime(2), palette, c);
            yield return Cue("scenery-Crystal-1", s => s.SceneryReply(SceneryVoice.Crystal, 1), palette, c);
        }

        yield return new("cue/Library/jump-then-airjump", () => Cueing(), t =>
        {
            t.Play(1);
            t.S.Jump();
            t.Play(0.3);
            t.S.AirJump();
            t.Play(3);
        });
        yield return new("cue/Library/walk", () => Cueing(), t => t.Walk(5));
        yield return new("cue/Library/align-windup-launch", () => Cueing(), t =>
        {
            t.Play(1.2);
            var windUp = t.S.AlignToGrid(TimeSpan.FromSeconds(0.4), TimeSpan.FromSeconds(0.09));
            t.Value("windup-ticks", windUp.Ticks.ToString(CultureInfo.InvariantCulture));
            t.S.WindUp(windUp);
            t.Play(windUp.TotalSeconds);
            t.S.Launch();
            t.Play(3);
        });
        yield return new("cue/Library/bell-twice", () => Cueing(), t =>
        {
            t.Play(1);
            t.S.BellToll();
            t.Play(0.7);
            t.S.BellToll();
            t.Play(3);
        });
        yield return new("cue/Library/scenery-burst", () => Cueing(), t =>
        {
            t.Play(1);
            for (var i = 0; i < 6; i++)
            {
                t.S.SceneryReply((SceneryVoice)(i % 3), i);
                t.Play(0.12);
            }

            t.Play(3);
        });

        // 7. Hazards (AD-52, AD-60, AD-69): the warning's rise, the fall and the return, the twirl and the last effort.
        yield return new("hazard/warning-ramp", () => Cueing(7, PlanetTheme.Vault, HazardWorld), t =>
        {
            t.Play(1);
            t.Play(3, now => t.S.HazardWarning((float)(now / 3)));
            t.Play(2);
        });
        yield return new("hazard/warning-steady-0.8", () => Cueing(7, PlanetTheme.Vault, HazardWorld), t =>
        {
            t.Play(1);
            t.Play(2, _ => t.S.HazardWarning(0.8f));
            t.Play(2);
        });
        yield return new("hazard/warning-on-folder", () => Cueing(), t =>
        {
            t.Play(1);
            t.Play(2, _ => t.S.HazardWarning(0.9f));
            t.Play(2);
        });
        yield return new("hazard/fall-and-return", () => Cueing(7, PlanetTheme.Vault, HazardWorld), t =>
        {
            t.Play(2);
            t.S.FallStart();
            t.Play(2.6, now => t.S.Fall((float)(now / 2.6)));
            t.S.Fall(1);
            t.S.SetWorld(PlanetTheme.Meadow, Band(1), 2);
            t.S.FallReturn();
            t.S.Arrive();
            t.Play(4);
        });
        yield return new("hazard/fall-return-in-place", () => Cueing(7, PlanetTheme.Vault, HazardWorld), t =>
        {
            t.Play(2);
            t.S.FallStart();
            t.Play(1.5, now => t.S.Fall((float)(now / 2.5)));
            t.S.LastEffort();
            t.Play(1, now => t.S.Fall((float)((1.5 + now) / 2.5)));
            t.S.Fall(1);
            t.S.FallReturn();
            t.Play(3);
        });
        yield return new("hazard/twirl-under-warning", () => Cueing(7, PlanetTheme.Vault, HazardWorld), t =>
        {
            t.Play(2);
            t.Play(1, _ => t.S.HazardWarning(0.9f));
            t.S.RecoveryTwirl();
            t.Play(1, _ => t.S.HazardWarning(0.9f));
            t.Play(2);
        });
        foreach (var score in new MusicIdentity?[] { null, MusicIdentity.Abyss })
        {
            var sc = score;
            yield return new($"hazard/route/{(sc?.ToString() ?? "Hazard")}", () => WorldMusic.NewSynth(2026, PlanetTheme.Meadow, Band(1), Rate), t =>
            {
                // SkySynthTests.Drama's HazardRoute: walk, fly to the hazard world, walk, the warning rises, the fall, the return.
                t.Walk(1.0);
                t.Flight(PlanetTheme.Vault, HazardWorld, 1, score: sc);
                t.Walk(13);
                t.Play(7, now => t.S.HazardWarning((float)(0.1 + 0.9 * now / 7)));
                t.S.FallStart();
                t.Play(2.6, now => t.S.Fall((float)(now / 2.6)));
                t.S.Fall(1);
                t.S.SetWorld(PlanetTheme.Meadow, Band(1), 2);
                t.S.FallReturn();
                t.S.Arrive();
                t.Walk(5);
            });
        }

        // 8. Flights (AD-52): to every world identity, with the builds of Fly and the swell of SetFlight.
        foreach (var id in SkySynth.WorldIdentities)
        {
            var target = id;
            yield return new($"flight/to-{target}", () => WorldMusic.NewSynth(2026, PlanetTheme.Meadow, Band(1), Rate), t =>
            {
                t.S.SetWorld(PlanetTheme.Meadow, Band(1), 1);
                t.Walk(1);
                t.Flight(PlanetTheme.Library, CharacterOf(target), 1, score: target);
                t.Walk(5);
            }, Notes: target == MusicIdentity.Trails);
        }

        yield return new("flight/travel-to-repository", () => WorldMusic.NewSynth(2026, PlanetTheme.Meadow, Band(1), Rate), t =>
        {
            t.S.SetWorld(PlanetTheme.Meadow, Band(1), 1);
            t.Walk(1);
            t.Travel(PlanetTheme.Workshop, Repo, 1);
            t.Walk(5);
        });
        yield return new("flight/long-build-to-Trails", () => WorldMusic.NewSynth(2026, PlanetTheme.Meadow, Band(1), Rate), t =>
        {
            t.S.SetWorld(PlanetTheme.Meadow, Band(1), 1);
            t.Walk(1);
            t.Flight(PlanetTheme.Library, CharacterOf(MusicIdentity.Trails), 1, flightSeconds: 6, score: MusicIdentity.Trails);
            t.Walk(6);
        });
        yield return new("flight/setflight-swell", () => Cueing(), t =>
        {
            t.Play(1);
            t.Play(3, now => t.S.SetFlight((float)(now / 3)));
            t.S.SetFlight(1);
            t.Play(1);
            t.S.SetFlight(0);
            t.Play(2);
        });
        yield return new("flight/game-dwell-round-trip", () => Game(2026, PlanetTheme.Hearth, Hub), t =>
        {
            t.S.SetWorld(PlanetTheme.Hearth, Hub, 1);
            t.Walk(2);
            t.Flight(PlanetTheme.Workshop, Repo, 1);
            t.Walk(3);
            t.Flight(PlanetTheme.Hearth, Hub, 2);
            t.Walk(4);
        });

        // 9. Mute, master volume and music volume (the ramps; the app's duck is MusicVolume 0.2).
        yield return new("volume/mute-unmute", () => Cueing(), t =>
        {
            t.Play(2);
            t.S.Mute(true);
            t.Play(1.5);
            t.S.Mute(false);
            t.Play(2.5);
        });
        yield return new("volume/mute-flutter", () => Cueing(), t =>
        {
            t.Play(1);
            for (var i = 0; i < 20; i++)
            {
                t.S.Mute(i % 2 == 0);
                t.Play(0.05);
            }

            t.S.Mute(false);
            t.Play(2);
        });
        yield return new("volume/mute-during-bell", () => Cueing(), t =>
        {
            t.Play(1);
            t.S.BellToll();
            t.Play(0.3);
            t.S.Mute(true);
            t.Play(1);
            t.S.Mute(false);
            t.Play(2);
        });
        yield return new("volume/muted-from-start", () => Cueing(), t =>
        {
            t.S.Mute(true);
            t.Play(2);
            t.S.Mute(false);
            t.Play(2);
        });
        yield return new("volume/master", () => Cueing(), t =>
        {
            t.S.SetMasterVolume(0.8f);
            t.Play(2);
            t.S.SetMasterVolume(0.3f);
            t.Play(2);
            t.S.SetMasterVolume(1f);
            t.Play(2);
        });
        yield return new("volume/duck", () => Cueing(), t =>
        {
            t.Play(2);
            t.S.MusicVolume = 0.2f;
            t.Play(1);
            t.S.Select();
            t.Play(1);
            t.S.MusicVolume = 1f;
            t.Play(2);
        });
        yield return new("volume/music-zero", () => Cueing(), t =>
        {
            t.S.MusicVolume = 0f;
            t.Play(1);
            t.S.Jump();
            t.Play(2);
        });

        // 10. The behaviour baseline's audio section (BehaviourBaselineTests), exactly: six characters at seed 7 on the
        //     Library with Jump, WindUp, Launch, Land+Arrive and Select, in 4410-frame blocks.
        foreach (var c in new[] { new WorldCharacter(WorldKind.Hub, 0, 0, -1), new WorldCharacter(WorldKind.WindowsRoot, 0, 0, -1), new WorldCharacter(WorldKind.WslRoot, 0, 0, -1), new WorldCharacter(WorldKind.Repository, 2, 0, 5), new WorldCharacter(WorldKind.Folder, 3, 2, -1), new WorldCharacter(WorldKind.Folder, 7, 4, 5) })
        {
            var place = c;
            yield return new($"baseline/{place.Kind}-{place.Band}", () => WorldMusic.NewSynth(7, PlanetTheme.Library, place), t =>
            {
                t.S.SetWorld(PlanetTheme.Library, place, 1);
                var buf = new float[4410 * 2];
                for (var block = 0; block < 60; block++)
                {
                    if (block == 5) t.S.Jump();
                    if (block == 12) t.S.WindUp(TimeSpan.FromSeconds(0.4));
                    if (block == 17) t.S.Launch();
                    if (block == 30) { t.S.Land(6); t.S.Arrive(); }
                    if (block == 40) t.S.Select();
                    t.S.Render(buf);
                    t.Add(buf);
                }
            });
        }

        // 11. Sketches through RenderSketch (AD-79, AD-95), with and without the aurora's features.
        var sketches = new List<(string Name, Func<SketchScore> Make)>();
        foreach (var (score, i) in ModeSketches.All().Select((x, i) => (x, i))) sketches.Add(($"all-{i}-{score.Name}", () => ModeSketches.All()[i]));
        foreach (var mode in Enum.GetValues<DiatonicMode>()) sketches.Add(($"theme-in-{mode}", () => ModeSketches.ThemeInMode(mode)));
        sketches.Add(("launcher-Dorian", () => ModeSketches.Launcher(DiatonicMode.Dorian)));
        sketches.Add(("lydian-overlook-1", () => ModeSketches.LydianOverlook(1)));
        sketches.Add(("star-chart-Dorian-0", () => ModeSketches.StarChart(DiatonicMode.Dorian, 0)));
        sketches.Add(("star-chart-Dorian-deep", () => ModeSketches.StarChart(DiatonicMode.Dorian, ModeSketches.DeepSkyVariation)));
        sketches.Add(("star-chart-Ionian-1", () => ModeSketches.StarChart(DiatonicMode.Ionian, 1)));
        for (var v = 0; v < StarterThemeScores.Variations; v++)
        {
            var variation = v;
            sketches.Add(($"starter-revised-{variation}", () => StarterThemeScores.Revised(variation)));
            sketches.Add(($"starter-aurora-drift-{variation}", () => StarterThemeScores.AuroraDrift(variation)));
            sketches.Add(($"starter-homecoming-{variation}", () => StarterThemeScores.Homecoming(variation)));
        }

        sketches.Add(("aurora-comparison-before", () => ModeSketches.AuroraComparison(false)));
        sketches.Add(("aurora-comparison-after", () => ModeSketches.AuroraComparison(true)));
        foreach (var (name, make) in sketches)
        {
            var (n, m) = (name, make);
            yield return new($"sketch/{n}", () => null, t =>
            {
                var score = m();
                t.Value("duration-ticks", score.Duration.Ticks.ToString(CultureInfo.InvariantCulture));
                t.Value("notes", score.Notes.Count.ToString(CultureInfo.InvariantCulture));
                t.Sketch(score);
            });
        }

        foreach (var off in new[] { AuroraFeatures.Detune, AuroraFeatures.Drive, AuroraFeatures.FilterMotion, AuroraFeatures.Resonance, AuroraFeatures.Detune | AuroraFeatures.Drive | AuroraFeatures.FilterMotion | AuroraFeatures.Resonance })
        {
            var o = off;
            yield return new($"sketch/aurora-comparison-after/off-{o.ToString().Replace(", ", "+", StringComparison.Ordinal)}", () => null, t =>
                t.Sketch(ModeSketches.AuroraComparison(true), o));
        }

        yield return new("sketch/homecoming-0/seed7-rate48000", () => null, t => t.Sketch(StarterThemeScores.Homecoming(0), sampleRateHz: 48000, seed: 7));

        // 12. AlignToGrid at two moments of every identity's score, and across a change of world.
        foreach (var id in Enum.GetValues<MusicIdentity>())
        {
            var i = id;
            yield return new($"align/{i}", () => WorldMusic.NewSynth(66, PlanetTheme.Library, CharacterOf(i), Rate), t =>
            {
                t.S.SetWorld(PlanetTheme.Library, CharacterOf(i), 1, i);
                foreach (var at in new[] { 0.37, 2.71 })
                {
                    t.Play(at - t.T);
                    foreach (var (want, max) in new[] { (0.75, 0.09), (0.4, 0.09), (1.5, 0.09), (0.75, 0.0) })
                    {
                        t.Value(string.Create(CultureInfo.InvariantCulture, $"align-{at}-{want}-{max}"), t.S.AlignToGrid(TimeSpan.FromSeconds(want), TimeSpan.FromSeconds(max)).Ticks.ToString(CultureInfo.InvariantCulture));
                    }
                }
            });
        }

        yield return new("align/across-a-change", () => Cueing(66), t =>
        {
            t.Play(1);
            t.S.SetWorld(PlanetTheme.Workshop, Repo, 1);
            foreach (var want in new[] { 0.4, 0.75, 1.5 })
            {
                t.Value(string.Create(CultureInfo.InvariantCulture, $"align-{want}"), t.S.AlignToGrid(TimeSpan.FromSeconds(want), TimeSpan.FromSeconds(0.09)).Ticks.ToString(CultureInfo.InvariantCulture));
            }

            t.Play(2);
        });

        // 13. Whole cycles (AD-66's cycle hashes, the same script as SKYSYNTH_CYCLE_HASHES_OUT, so the two files agree):
        //     one cycle plus two seconds of every score at visits 1-3 on the Library, seed 66; and a repository against a
        //     worktree (whose difference, the commit figure, comes later in the cycle than the steady state reaches).
        foreach (var id in Enum.GetValues<MusicIdentity>())
        {
            for (var v = 1; v <= 3; v++)
            {
                var (i, visits) = (id, v);
                yield return new($"cycle/Library/{i}/v{visits}", () => WorldMusic.NewSynth(66, PlanetTheme.Library, CharacterOf(i), Rate), t =>
                {
                    t.S.SetWorld(PlanetTheme.Library, CharacterOf(i), visits, i);
                    t.Play(SkySynth.CycleBars * 16 * ThemeFramesPerSixteenth(i) / Rate + 2);
                });
            }
        }

        foreach (var c in new[] { Repo, Worktree })
        {
            var place = c;
            yield return new($"cycle/Workshop/{Place(place)}/v1", () => WorldMusic.NewSynth(66, PlanetTheme.Workshop, place, Rate), t =>
            {
                t.S.SetWorld(PlanetTheme.Workshop, place, 1);
                t.Play(SkySynth.CycleBars * 16 * ThemeFramesPerSixteenth(MusicIdentity.Repository) / Rate + 2);
            });
        }
    }

    // ---- BEGIN synth 0.6 voicing (slices INST, DEFAULTS) ---------------------------------------------------------------
    // 14. The voicing (synth 0.6). Sections 1–13 render at the engine's default voicing, InstrumentVoicing.Expressive since
    //     0.6, so their lines changed where a scenario plays a re-voiced instrument (the 0.6 DEFAULTS report lists each).
    //     Added at the default: the cues on a band-3 place. Then every scenario again at InstrumentVoicing.Classic, its label
    //     ending in "/classic": those lines must equal the 0.5 lines of the same base label exactly (Classic is the original
    //     sound, kept selectable for comparison; tools/golden-classic-check.py checks it against a 0.5 "before" file).
    //     FileScape keeps an identical copy of this test: keep this block whole and at the end.
    /// <summary>Every scenario: sections 1–13 and the band-3 cues at the default voicing, then all of them at Classic.</summary>
    private static IEnumerable<Scenario> Scenarios()
    {
        var atDefault = DefaultScenarios().Concat(BandThreeCues()).ToList();
        foreach (var sc in atDefault) yield return sc;
        foreach (var sc in atDefault) yield return sc with { Label = sc.Label + "/classic", Voicing = InstrumentVoicing.Classic };
    }

    /// <summary>The cues on a band-3 place (no 0.5 line: their Classic lines are the comparison).</summary>
    private static IEnumerable<Scenario> BandThreeCues()
    {
        foreach (var (name, cue) in new (string, Action<SkySynth>)[]
        {
            ("belltoll", s => s.BellToll()), ("launch", s => s.Launch()), ("land-6-arrive", s => { s.Land(6); s.Arrive(); }),
            ("select", s => s.Select()), ("jump", s => s.Jump()),
        })
        {
            yield return Cue(name, cue, PlanetTheme.Library, Band(3));
        }
    }

    // ---- END synth 0.6 voicing (slices INST, DEFAULTS) -----------------------------------------------------------------

    /// <summary>The static tables the mapping must reproduce: keys per palette and place, tempi, experience modes and pieces, the starter catalogue, the theme.</summary>
    private static IEnumerable<string> StaticLines()
    {
        foreach (var palette in Enum.GetValues<PlanetTheme>())
        {
            yield return $"static/key/{palette} {Key(SkySynth.KeyFor(WorldMusic.PaletteOf(palette)))}";
            foreach (var c in KeyPlaces)
            {
                yield return $"static/key/{palette}/{Place(c)} {Key(WorldMusic.KeyFor(palette, c))} identity={WorldMusic.IdentityOf(c)}";
                foreach (var id in new[] { MusicIdentity.Overlook, MusicIdentity.Overview })
                {
                    yield return $"static/experience/{palette}/{Place(c)}/{id} mode={SkySynth.ExperienceModeFor(id)} piece={SkySynth.PieceFor(id)?.Name ?? "-"}";
                }
            }
        }

        foreach (var id in Enum.GetValues<MusicIdentity>())
        {
            yield return $"static/tempo/{id} {R(SkySynth.TempoFor(id))} theme={R(SkySynth.ThemeTempoFor(id))} experience={SkySynth.IsExperience(id)}";
        }

        yield return $"static/world-identities {string.Join(',', SkySynth.WorldIdentities)}";
        foreach (var st in StarterThemes.All)
        {
            yield return $"static/starter/{st} key={StarterThemes.Key(st)} level={R(StarterThemes.LevelOf(st))} piece={StarterThemes.PieceOf(st)?.Name ?? "-"}";
        }

        yield return $"static/starter-default {StarterThemes.GameDefault}";
        yield return $"static/theme-melody {string.Join(',', SkySynth.ThemeMelody.Select(n => $"{n.StartSixteenths}:{n.LengthSixteenths}:{n.Degree}"))}";
        yield return $"static/constants rate={SkySynth.DefaultSampleRateHz} cycle={SkySynth.CycleBars} theme={SkySynth.ThemeLengthBars} voices={SkySynth.MaxVoices} music={SkySynth.MaxMusicVoices} remembered={SkySynth.RememberedWorlds} dwell={WorldMusic.GameMinimumDwell.Ticks} phrase={SkySynth.DwellPhraseBars} crossfade={SkySynth.ThemeCrossfade.Ticks}";
    }

    // ------------------------------------------------------------------ the fact

    [SkySynthGoldenFact]
    public void Write_the_golden_audio_hashes_when_asked()
    {
        var path = Environment.GetEnvironmentVariable(OutVariable)!;
        var scenarios = Scenarios().ToList();
        scenarios.Select(s => s.Label).Should().OnlyHaveUniqueItems("every scenario has its own label");
        var lines = new string[scenarios.Count][];
        var clock = Stopwatch.StartNew();
        Parallel.For(0, scenarios.Count, i =>
        {
            var sc = scenarios[i];
            var synth = sc.Make();
            if (sc.Voicing is { } voicing && synth is not null) synth.Voicing = voicing;
            var take = new Take(synth, sc.Notes) { Voicing = sc.Voicing ?? SynthEngine.DefaultVoicing };
            sc.Run(take);
            var block = new List<string> { $"{sc.Label} {take.Hash()}" };
            if (take.S is { } s)
            {
                block.Add($"{sc.Label}#notes {take.NoteCount} {take.NoteHash()}");
                block.Add($"{sc.Label}#state {State(s)}");
            }
            else
            {
                block.Add($"{sc.Label}#frames {take.Frames}");
            }

            block.AddRange(take.Values.Select(v => $"{sc.Label}#{v.Name} {v.Value}"));
            if (take.NoteText is { } text)
            {
                block.AddRange(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(n => $"{sc.Label}#note {n}"));
            }

            lines[i] = [.. block];
        });

        var header = new List<string>
        {
            $"# SkySynth golden audio, format {FormatVersion} (tests/FileScape.Core.Tests/SkySynthGoldenTests.cs)",
            "# commit " + (Environment.GetEnvironmentVariable("SKYSYNTH_GOLDEN_COMMIT") is { Length: > 0 } commit ? commit : Ask("git", "rev-parse HEAD")),
            "# dotnet-sdk " + (Environment.GetEnvironmentVariable("SKYSYNTH_GOLDEN_SDK") is { Length: > 0 } sdk ? sdk : Ask(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", "--version")),
            $"# runtime {RuntimeInformation.FrameworkDescription} {RuntimeInformation.RuntimeIdentifier}",
            $"# os {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}",
            $"# scenarios {scenarios.Count}",
        };
        var all = header.Concat(StaticLines()).Concat(lines.SelectMany(l => l)).ToList();
        File.WriteAllText(path, string.Join('\n', all) + "\n");
        output.WriteLine($"{scenarios.Count} scenarios, {all.Count} lines, {clock.Elapsed.TotalSeconds:0.0} s -> {path}");
    }

    /// <summary>The first line a tool prints (the commit, the SDK version), or "unknown" when it cannot be run.</summary>
    private static string Ask(string file, string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory,
            });
            if (p is null) return "unknown";
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(20_000);
            var first = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            return p.ExitCode == 0 && first is { Length: > 0 } ? first : "unknown";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return "unknown";
        }
    }
}
