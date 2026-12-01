# FileScape Synth: the engine folder

This folder is the whole engine: a synthesiser and score player in pure C# with no samples and no dependency beyond
.NET's base library. Copy the folder anywhere, reference its project, give it notes, get audio. It builds the same
inside the repository and outside it: its build settings, its version and its licence are in the folder, and its guard
files keep a host's build configuration out.

## Prerequisite

The **.NET 10 SDK** (10.0.100 or later), installed on the machine. It is not in the folder and the folder does not pin
it (there is no `global.json`; a host's own `global.json`, if it has one, chooses the SDK `dotnet` runs, so it must
allow a .NET 10 SDK). Building restores no NuGet package: no feed or network access is needed.

## Build

```
dotnet build FileScape.Synth/FileScape.Synth.csproj -c Release
```

The result is `bin/Release/net10.0/FileScape.Synth.dll` (on Windows: `bin.win/...`, see `Directory.Build.props`).

## Use it from your project

Add a project reference to your `.csproj` (adjust the path to where you put the folder):

```xml
<ItemGroup>
  <ProjectReference Include="../FileScape.Synth/FileScape.Synth.csproj" />
</ItemGroup>
```

Then render notes to a WAV file (stereo float samples at 44.1 kHz; `WavFile` writes 16-bit PCM by default):

<!-- snippet: engine-scale -->
```csharp
using FileScape.Synth;
using FileScape.Synth.Scores;

int[] tune = [60, 62, 64, 65, 67, 65, 64, 62, 60];      // MIDI note numbers (60 = middle C)
const double step = 0.4;                                 // seconds from one note to the next
var lanes = new[] { new SequenceLane("Melody", SketchInstrument.Piano, SketchPart.Melody) };
var notes = tune.Select((pitch, i) => new SequenceNote(
    StartSeconds: i * step, LengthSeconds: step * 0.9, Lane: 0, MidiNote: pitch,
    Velocity: 0.8f, Pan: 0f, Instrument: SketchInstrument.Piano));
var sequence = new Sequence("Scale", lanes, notes, controls: [], tempo: [],
    duration: TimeSpan.FromSeconds(tune.Length * step + 1.5)); // + the last note's release and the reverb tail
float[] samples = SynthEngine.RenderSequence(sequence);  // interleaved stereo, SynthEngine.DefaultSampleRateHz
WavFile.Write("scale.wav", samples, SynthEngine.DefaultSampleRateHz);
Console.WriteLine($"{samples.Length / 2} frames written to scale.wav");
```

For live playback, keep a `SynthEngine`, call `PlaySequence` (or `PlayScore` with a `SketchScore` from `SketchWriter`)
and call `Render(Span<float>)` from your audio callback; `Render` allocates nothing. The repository's `README.md` and
`docs/` describe the API in full (instruments, note shapes, the transport, lanes, the mixer).

## What is in the folder

| File | Why |
|------|-----|
| `FileScape.Synth.csproj` and the `.cs` sources | the engine (namespaces `FileScape.Synth`, `.Scores`, `.Theory`) |
| `Directory.Build.props` | the build settings and the version: the single source of truth, also for the repository |
| `Directory.Build.targets` | empty: stops a host's targets file from reaching the engine |
| `Directory.Packages.props` | turns central package management off: a host's package settings cannot add a package |
| `.editorconfig` | `root = true`: a host's `.editorconfig` severities do not apply to the engine's sources (a host's `.globalconfig` is kept out by `DiscoverGlobalAnalyzerConfigFiles` in `Directory.Build.props`) |
| `.gitignore` | keeps the build output out of version control: `bin/`, `obj/`, and on Windows `bin.win/` and `obj.win/` (the folder's Windows output names, kept from the repository, where Windows and WSL share one tree; the usual .NET ignore templates do not match them) |
| `LICENSE`, `NOTICE.md` | the MIT licence and the credits |

## What is not in the folder, and how to add it

Each of these lives in the repository the folder comes from, beside it; none is needed to build or use the engine.

- **MIDI import** (`src/FileScape.Synth.Midi`: Standard MIDI File reader, General MIDI mapping, downloader). Copy that
  folder next to this one and reference its csproj. It has no settings of its own: give it the engine's by putting a
  `Directory.Build.props` in the folder that holds both, containing
  `<Project><Import Project="$(MSBuildThisFileDirectory)FileScape.Synth/Directory.Build.props" /></Project>` (this is
  what the repository's root file does).
- **Godot playback** (`godot/SynthPlayer.cs`, a Godot 4 C# node shipped as source). Add the file to your Godot project
  (a `Compile Include` link or a copy) and reference this csproj from the Godot project. The engine targets `net10.0`,
  so the Godot project's `TargetFramework` must be `net10.0` too (the editor's template may target an older one: restore
  then fails with NU1201), as in the repository's `playground/FileScape.Synth.Playground.csproj`.
- **The FileScape music bank** (`banks/FileScapeMusic`: FileScape's own compositions as a generator on the engine) and
  **the player** (`playground/`), the command line, the examples and the tests. They are optional hosts and modules of
  the engine; the engine names none of them.

`tools/check-copy-out.sh` in the repository copies exactly this folder's tracked files to a fresh directory, builds
them there (also beneath a deliberately hostile host build configuration), and renders notes read from a file to a
WAV from a separate console host.
