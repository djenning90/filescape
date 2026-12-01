# The FileScape music bank (optional)

This folder is all of FileScape's music for FileScape Synth: the adaptive world scores and their decks, the FileScape
theme, the cues (footsteps, jumps, the bell tower, hazard warnings, falls…), places and palettes (`MusicPlace`,
`KeyPalette`, `MusicIdentity`), the starter themes, the experience pieces and the mode sketches (`Compositions`). It is
a generator on the engine: `SkySynth : SynthEngine` (in `FileScape.Synth.FileScapeMusic.dll`), with the public API the
one-class synth had before the split (2026-11-30) and the same samples.

The engine (`src/FileScape.Synth`) knows nothing of it. Everything else in the repository builds, passes its tests
and runs without it, as `tools/check-without-bank.sh` shows (the player is only compiled there, not launched; a copy
without the bank passed the player's smoke session by hand, 35 of 35 checks, on 2026-12-01).

## Removing it

Delete this folder:

```sh
rm -rf banks/FileScapeMusic
```

Nothing else needs editing. What changes:

- The solution builds as before (it never lists the bank's project).
- `filescape-synth` builds and keeps `import` and `render-midi`; its FileScape commands (`list`, `render`, `demo`)
  leave with the bank.
- `tests/FileScape.Synth.Tests` runs the engine's, the import's and the player library's tests (the repertoire's tests,
  `BankArchitectureTests` and the golden file leave with the bank).
- `examples/CanonInD`, `examples/MidiToWav` and `godot/SynthPlayer.cs` are unaffected: they do not use the bank.
- The player (`playground/`, not in the solution) builds without it: its FileScape collection and tab leave with the
  bank, and everything else (imports, Open URL, the examples, the transport, export) stays.

`tools/check-without-bank.sh` demonstrates this: it copies the repository's tracked files without this folder into a
fresh temporary folder, then builds the solution, runs the tests, prints the command line's help, imports a MIDI
fixture and renders one with `render-midi`, renders the CanonInD and MidiToWav examples, builds the player
(`playground/`, with the Linux SDK; it is not launched), and checks that no bank assembly was built. See
[docs/architecture.md](../../docs/architecture.md#removing-the-bank-what-the-check-proves).

## How hosts include it

Each host sets which glue it wants and imports the bank's props only if the file exists:

```xml
<PropertyGroup>
  <SynthBankHost>Cli</SynthBankHost>   <!-- or Playground, or Tests -->
</PropertyGroup>
<Import Project="..\..\banks\FileScapeMusic\FileScapeMusic.props" Condition="Exists('..\..\banks\FileScapeMusic\FileScapeMusic.props')" />
```

[FileScapeMusic.props](FileScapeMusic.props) adds a project reference to the bank's assembly and compiles that host's
glue folder:

| Folder | Compiled into | What it is |
|---|---|---|
| `src/` | its own assembly, `FileScape.Synth.FileScapeMusic` | `SkySynth` and its partials, `KeyPalette`, `MusicPlace`, `Scores/ExperiencePiece`, `Compositions/*` |
| `cli/` | `filescape-synth` (`SynthBankHost=Cli`) | the `list`, `render` and `demo` commands, the cue script, the demo scenes |
| `playground/` | the player (`SynthBankHost=Playground`); `PlaygroundMusic.cs` also the tests | `PlaygroundMusic`: the FileScape catalogue, synth set-up and export replay; `FileScapeCollection`: its library group, FileScape tab and smoke steps |
| `tests/` | `tests/FileScape.Synth.Tests` (`SynthBankHost=Tests`) | the repertoire's tests, the golden file, `TestPlace`, `BankArchitectureTests` |

A host discovers the glue through partial methods it declares itself: the command line declares
`static partial void AddBankCommands(CommandTable commands)`, and `cli/FileScapeCommands.cs` implements it; the player
declares `AddBankCollections`, `OnPlaybackChanged` and `AddBankSmokeSteps`, and `playground/FileScapeCollection.cs`
implements them. Without the
bank the method has no implementation, so the compiler removes it and its call: no `#if`, no switch, no setting.

A host outside this repository (FileScape) references `banks/FileScapeMusic/src/FileScape.Synth.FileScapeMusic.csproj`
beside the engine's project, or the two built assemblies. The namespaces are unchanged (`FileScape.Synth`, `FileScape.Synth.Compositions`,
`FileScape.Synth.Scores`), so its `using`s stay.

## What a change must preserve

- The bank references the engine and .NET only (`BankArchitectureTests`); the engine never names the bank
  (`ArchitectureTests`).
- Deleting this folder needs no other edit (`tools/check-without-bank.sh` must pass).
- The sound: the golden file (`tests/SkySynthGoldenTests.cs`, `SKYSYNTH_GOLDEN_OUT`; opt-in and not committed) stays
  byte-identical per OS for a refactor; ordinals are hashed into the music (`SkySynthOrdinalTests`); see [docs/architecture.md](../../docs/architecture.md).
