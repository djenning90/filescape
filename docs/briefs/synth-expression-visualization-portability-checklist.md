# Checklist: expressive instruments, visible music and a copy-out engine (synth 0.6)

This is the delivery checklist for [the brief](synth-expression-visualization-portability.md), its addendum and
[the plan](synth-expression-visualization-portability-plan.md), dated 2026-12-01.

**Nobody has listened to any of the audio.** Every sound claim below is a measurement or a test, and acceptance of the
sound is David's call. The [listening guide](#listening-guide) lists the short clips to start with.

Status labels follow docs/development-methodology.md:

- **demonstrated**: shown by a test, a check or a run;
- **implemented, unverified**: built but not shown;
- **deferred**;
- **blocked**.

## Where everything is

| | |
|---|---|
| Synth (private) | `main` = **`8787af8`**, version 0.6.0 (not tagged, not released, visibility unchanged). Local = remote, verified. |
| FileScape | `main` = **the commit adding this checklist (see `review/expr-after`)**, pinned to synth `757f53c` (the last commit that touches vendored files; after it the synth adds only the notation doc, a player prototype and a `.uid`). Local = remote, verified. |
| Player (Windows) | `C:\Users\David\AppData\Local\FileScape-synth\playground-20261201-210528\FileScapeSynthPlayground.exe` (synth `8787af8`). The smoke run of this exe passed 88 of 88 checks (`…\FileScape-synth\smoke-20261201-210636`). |
| FileScape (staged, not promoted) | `C:\Users\David\AppData\Local\FileScape\staging-20261201-210656-1269185\FileScape.exe`, build **eafcbe9ba206** (promote with `tools/fs.sh promote <staging>` when you are ready; the first pin's staging folder `staging-20261201-200627-1167268` is superseded) |
| Evidence | `%LOCALAPPDATA%\FileScape\evidence\2026-12-01-expression\`:<br>• `golden\`: before and after captures on WSL and Windows, with `README-fsnd.md`<br>• `synth-clips-final\`: instruments, MIDI before/after, worlds, timing, each with `metrics.md`<br>• `in-game\` and `in-game\final\`: in-game pairs with `clips.md`<br>• `reports\`: slice reports and the design<br>• `review\`: findings JSON |
| Rider | See [Review ranges](#review-ranges). |

To run things:

- Player from source: `tools/playground.sh run`.
- Player smoke run: `tools/playground.sh smoke [--exe=…]`.
- Engine copy-out check: `tools/check-copy-out.sh`.
- Without the bank: `tools/check-without-bank.sh`.
- Synth tests: `tools/test.sh [--windows]`.
- Golden file: `SKYSYNTH_GOLDEN_OUT=f tools/test.sh --filter "FullyQualifiedName~SkySynthGoldenTests"`, then
  `tools/golden-classic-check.py before f`.

## Requirements

### A. Articulation and envelopes

| ID | Status | Evidence |
|---|---|---|
| ART-1 Public ADSR | demonstrated | `NoteShape.Decay` and `Sustain`, validated (also by `Sequence`). Semantics in `docs/envelopes.md`: linear attack; decay and release as exponential T60s; sustain as a level. Floors: 16 frames, 2 ms and 10 ms. Maximum 60 s. Tests: `EnvelopeTests`. |
| ART-2 Overrides and precedence | demonstrated | `SetInstrumentShape`, `SetLaneShape`, `SequenceLaneSettings.Shape` and `SequenceRenderOptions.InstrumentShapes`. Precedence, value by value: lane > note > instrument > preset. Exports honour it (byte-identical to live). |
| ART-3 Struck vs held, transients | demonstrated | A struck voice never sustains. Decay applies to body voices only, and onset layers are marked `Transient`. The catalogue's `Struck` is checked against the voices. |
| ART-4 Lifecycle | demonstrated | Tests cover: note-off in the attack or decay (no jump), short, repeated and overlapping notes, 0 and 60 s times, pause, seek, stop and instrument change (voices return to 0), and allocation-free Render with overrides, the clock, the tap and auditions. `StopAuditions`. |
| ART-5 Audition API | demonstrated | `PlayNote` and `PlayChord`, with an optional sample-exact delay (8 × 32nds measured at 2756 or 2757 frames apart) and `StopAuditions`. |
| ART-6 Envelope graph and audition in the player | demonstrated (smoke + screenshots) | Sound tab: an instrument or track target, A/D/S/R, brightness, send, reset, a graph drawn from the engine's own curves (tested against a rendered note), and Play note / chord / 8 × 32nds. |
| ART-7 Improved instruments | implemented, measured; **not heard** | Expressive voicing (the default):<br>• strings, horn, winds and brass: shorter attacks with a bow or breath onset, velocity→brightness, an onset filter bite, a horn filter open in 40 ms instead of 350 ms, drier sends;<br>• leads, kit, beds and cues across the worlds (WORLDS).<br>Loudness is held within ±1 LU of Classic. Classic stays selectable and bit-identical to 0.5. |
| ART-8 Before/after evidence | demonstrated (files) | `synth-clips-final\instruments` (dry and wet, Classic vs Expressive), `midi` (7 fixtures before/after), `worlds`, `timing`, plus the in-game pairs, each with metrics. |

### B. Music display

| ID | Status | Evidence |
|---|---|---|
| VIS-1 Piano roll | demonstrated | Lane colours, velocity shading, muted and solo-out lanes greyed, notes under the playhead lit, a drum strip, a C ruler and bar numbers (screenshots 05–07, 11–12). |
| VIS-2 Bars and beats from source | demonstrated | `Sequence.Meters`, `BarLines` and `MeterIsDefault`/`MeterIsAssumed` give the label "meter not in file: 4/4 assumed". SMPTE shows "no beat grid". The performance is never quantised. |
| VIS-3 Audible clock | demonstrated against the engine's clock; **speaker alignment unmeasured** | `SynthPlayer.AudibleFrame`, then `SequenceClockAt`, then smoothing. Within 10 ms of the clock it was given through seek, pause and ×1.5. The estimate of what the speakers play is not measured acoustically. |
| VIS-4 Zoom, pan, follow, dense pieces | demonstrated | Virtualised queries (20,000-note and long-note tests). The roll reads no note under the lock and adds no audio-thread work. |
| VIS-5 Works without the bank; adaptive music | demonstrated | `check-without-bank` passes. Generators show the note tap's live notes, labelled "live notes as scheduled (adaptive music has no fixed score)". |
| VIS-6 Staff notation | investigated, not delivered | `docs/notation.md` covers what MIDI lacks, the licences checked at source, the approaches and a plan. There is an unwired prototype (`NotationPrototype.cs`, 20 tests). |

### C. Copy-out engine

| ID | Status | Evidence |
|---|---|---|
| PORT-1 Self-contained folder | demonstrated | `src/FileScape.Synth` carries its own props (version 0.6.0), guards (targets, Packages.props, `.editorconfig` with `root=true`, `DiscoverGlobalAnalyzerConfigFiles=false`), LICENSE, NOTICE, README and `.gitignore`. `EngineFolderTests`. |
| PORT-2 Acceptance test | demonstrated | `tools/check-copy-out.sh`, 13 steps: a fresh folder outside both repositories; the tracked files only; it builds with no feed and no package cache; an unrelated console host renders a supplied note list to a valid WAV; 11 contract checks; it builds beneath a hostile host (props, targets, central package management, editorconfig, globalconfig, dead feed); 5 controls that prove each guard matters; and no build log mentions the repository. It also passed from a fresh clone. |
| PORT-3 Optional modules | demonstrated | MIDI import, the Godot adapter, the player and the bank depend on the engine, never the reverse (architecture tests). `docs/adopting-the-engine.md` covers adding each one. |
| PORT-4 FileScape vendoring | demonstrated | `update-synth.sh` reads the engine folder's version. FileScape builds from the snapshot with no sibling checkout. |

### D. FileScape's sound

| ID | Status | Evidence |
|---|---|---|
| FSND-1 Refactor proven separately | demonstrated | Every structural slice left the golden file identical at Classic. The golden file renders all 433 scenarios again under `/classic`, and `golden-classic-check` prints OK on WSL and Windows, for the synth and for FileScape. The FileScape baseline's `audio-classic` section equals the 0.5 audio lines. |
| FSND-2 Improved sound in the game, reversible | implemented, measured; **not heard** | Expressive is the default (David's direction), and Settings → Music → Instrument voicing switches it back to Classic (AD-105). 410 of 433 golden scenarios change: the same notes, voiced differently. The hazard lead (Unstable) and the abyss score are unchanged. DECKS-3 is still dormant. |
| FSND-3 In-game before/after | demonstrated (files) | 8 matched Classic/Expressive pairs from build eafcbe9ba206, recorded from Godot's own mix: `in-game\final\clips.md`. The pairs are hub Homecoming (gentle), Lantern Workshop (rhythmic), overlook, overview, wind-up/launch/landing, the Hazard world and its edge warning, fall and return (tense), and the bell toll. Loudness is within 0.2 LU in every pair. |

### E. Addendum

| ID | Status | Evidence |
|---|---|---|
| LIM-1 Timing: 32nds, tuplets, dotted, off-grid | demonstrated | The sixteenth is a convenience unit, not a limit. `NoteValue`, `SketchWriter.TimeSignature`, and meters in the sequence. A 104-note demonstration starts every note on its exact frame, and repeated 32nds re-articulate (`synth-clips-final\timing`). |
| LIM-2 Limits audit | demonstrated | `docs/timing-and-limits.md` lists every limit with its value, purpose, whether it can be configured and whether it is observable. Removed or made observable: the WAV 32-bit overflow (now refused), the offline render length, and validation gaps. `ControlsClamped` and the steal and drop counters. |
| LIM-3 Demonstration | demonstrated | As LIM-1, plus 20 and 400 BPM sources. |
| INST-1 Strings | implemented, measured; **not heard** | Violin, Viola, SoloCello, Contrabass, StringEnsemble, Pizzicato and TremoloStrings: register filters, a bow or rosin onset, delayed vibrato and velocity response. Each is as loud as the string it replaces (within ±1 LU, tested). |
| INST-2 Electronic set | implemented, measured; **not heard** | SubBass, AcidBass, ReeseBass, SynthPluck, TranceLead, SawPad, TechnoKick, TechnoClap, TechnoHat and TechnoOpenHat. Pairwise distinctness and mix headroom are tested. |
| INST-3 GM mapping | demonstrated | The Expanded edition is the default; Classic remains. String-section inference and solo-or-section inference are reported and overridable. The Auto kit, the per-track kit, and the player's Import row with "(guess)" tags. Program changes and controls are unchanged (tested on 7 fixtures). |
| INST-4 Catalogue | demonstrated | `InstrumentCatalog` and `docs/instruments.md` are generated, with an equality test. |
| DOC-1 README and guides | demonstrated | A developer-first README; getting-started, envelopes, instruments, timing-and-limits, midi-import, adopting-the-engine, player, sound-tips and notation. Every C# block equals compiled code that is run (`DocumentationSnippetTests`), and every command shown was run. |

### F. Verification and delivery

| ID | Status | Evidence |
|---|---|---|
| DEL-1 Independent review | demonstrated | Round 1: 6 dimensions, 27 findings, all fixed (`review\review1.json`, `reports\fixes.md`). Round 2, of the fixes: 4 real findings fixed and 1 refuted (`review\review2.json`). |
| DEL-2 Final regression, clean checkouts, staging, push | demonstrated | Synth final:<br>• WSL: 1409 passed, 12 skipped, 0 failed<br>• Windows at `e9948bb`: 1386 passed, 0 failed<br>• a fresh clone of `757f53c`: 1389 passed, 0 warnings, copy-out and no-bank pass<br>• player smoke: 88 of 88<br>FileScape: Core tests: WSL 1212 passed, 23 skipped, 0 failed; Windows 1210 passed, 25 skipped, 0 failed. On WSL and Windows the golden file's `/classic` lines equal the 0.5 lines, and its default lines equal the synth's. The baseline is byte-identical to the first pin: its layouts, composers and walkers are unchanged, and its `audio-classic` section equals 0.5. Journeys on the staged build: planets-audio-gaps 9/0, planets-sound 35/0, planets-music 13/0, planets-hazard 82/0, planets-starter-music 9/0. A tree with no sibling synth checkout builds from the vendored snapshot. A fresh public clone of `b1b1472`, made with no credentials and no sibling checkout, passed `dotnet test tests/FileScape.Core.Tests -c Release` with 1219 passed, 24 skipped and 0 failed. |

## Listening guide

Start with these short pairs. Each is Classic then Expressive; the folders are under the evidence folder.

1. **Attacks:**
   - `synth-clips-final\instruments\stringpad-{classic,expressive}-dry.wav`
   - `horn-…-dry`, `violins-…-dry`
   - The question is whether onsets now speak without sounding clicky.
2. **New strings:** `violin-dry`, `viola-dry`, `solocello-dry`, `contrabass-dry`, `stringensemble-dry`,
   `mix-strings.wav`.
3. **New electronic sounds:** `acidbass-dry`, `reesebass-dry`, `trancelead-dry`, `sawpad-dry`, `technokick-dry`,
   `mix-electronic.wav`.
4. **Real MIDI:**
   - `midi\pachelbel-canon-{before,after}.wav`
   - `mozart-symphony-25-i-…` (now sections)
   - `beethoven-quartet-op18-4-i-…` (solo players)
   - `gods-of-trance-…` (electronic kit and trance lead)
5. **FileScape's worlds:** `worlds\hub-…`, `deep-woods-…`, `trails-…`, `hazard-…`, and the cues `cue-belltoll-…`, `cue-land-6-arrive-…`.
6. **In the game:** `in-game\final\` (see its `clips.md`). Hub Homecoming (gentle), repository (rhythmic), the hazard pair (tense), the bell toll, launch and landing.
7. **Timing:** `timing\timing-demonstration.wav`: 32nds, triplets, a quintuplet, dotted notes, chords and off-grid notes.

## Limitations and unresolved findings

- **Nobody has listened.** Pick, bow and breath transients may sound clicky. The pad drift may sound out of tune. The
  snare crack may be too bright.
- **Onset detector at Expressive.** The detector hears fewer onsets in the orchestral world and Homecoming, because
  Classic's vibrato and swell pulses were counted as onsets. At Expressive, more of the detected onsets are real note
  starts (`reports\fixes.md`). Whether the attacks are clearer is a listening question.
- **The playhead against the speakers.** It follows the engine's audible-clock estimate, but the speakers have not been
  measured acoustically.
- **Sustain pedal.** The roll cannot show the pedal-held part separately: the performer folds the pedal into the note
  length.
- **The Mixer tab** is 3018 px tall and scrolls (this predates 0.6).
- **Inference thresholds are judgements**: section from register, solo or section from orchestration, and the Auto
  kit. Each is reported and can be overridden.
- **Windows golden at the final synth** was captured at `e9948bb`. The commits after it change only catalogue text,
  the importer, the player and docs, and the WSL golden at `757f53c` equals the one at `e9948bb`.

## Decisions for David

1. Listen to the guide's clips. Is Expressive better, and should it stay the default in the library and the game?
2. **DECKS-3**, the dormant hazard drone: still open from 0.5, and not introduced.
3. The inference defaults: string sections by register, solo or section by orchestration, and the Auto electronic kit.
   They are all on, following your "capabilities on" direction.
4. Notation (`docs/notation.md`):
   - MusicXML export, an in-player staff, or both?
   - Bravura or alphaTab?
   - Should the sequence carry key signatures?
   - Further questions in the doc.
5. Publication decisions (`docs/publication.md`): the name, the bank's home and licence, the first public defaults, the
   platforms to claim, how the player is distributed, and an API review before 1.0. The repository stays private.
6. Whether a live instrument override keeps the GM mapping's brightness. This is unchanged from 0.5 and still open.

## Review ranges

Compare each `-before` branch with its `-after` branch in Rider. The earlier `review/i-*`, `review/import-*` and older
pointers are kept unchanged.

**Synth** (`djenning90/filescape-synth`):

| Range | Before → after | What |
|---|---|---|
| `review/expr-before` → `review/expr-after` | `2872d0a` → `8787af8` | the whole milestone |
| `review/x-scaffold-*` | `2872d0a` → `9fd3924` | voicing and catalogue scaffold |
| `review/x-env-*` | `9fd3924` → `bbcb9f0` | envelopes, overrides, audition, catalogue |
| `review/x-clock-*` | `9fd3924` → `657e68e` | audible clock, note tap, meter, NoteValue, limits |
| `review/x-port-*` | `9fd3924` → `a4e4d5e` | copy-out engine folder and check |
| `review/x-inst-*` | `9fd3924` → `e8b557f` | Expressive voicing, 17 instruments |
| `review/x-wave1-merge-*` | `9fd3924` → `055b1d5` | wave-1 merges and integration fixes |
| `review/x-defaults-*` | `055b1d5` → `529ecb8` | capabilities on, golden `/classic` |
| `review/x-map-*` | `055b1d5` → `06d9985` | GM Expanded edition, inference, kits, CLI flags |
| `review/x-roll-*` | `055b1d5` → `9bf12aa` | piano roll |
| `review/x-sound-*` | `055b1d5` → `279a45a` | Sound tab |
| `review/x-worlds-*` | `055b1d5` → `5a0bbb4` | Expressive across FileScape's worlds, kit and cues |
| `review/x-wave2-merge-*` | `055b1d5` → `1f7437c` | wave-2 merges and test fixes |
| `review/x-polish-*` | `6b58ca6` → `5245dbc` | audition delay, import choices, layout, drum strip |
| `review/x-doc-*` | `6b58ca6` → `e6c90db` | README, guides, verified snippets |
| `review/x-fixes-*` | `60bd10b` → `757f53c` | both review rounds' fixes |
| `review/x-notation-*` | `e9948bb` → `1d47ea7` | notation investigation |

**FileScape** (`djenning90/filescape`):

| Range | Before → after | What |
|---|---|---|
| `review/expr-before` → `review/expr-after` | `51da3b6` → this commit | the whole assignment (plan, `update-synth`, integration, checklist) |
| `review/x-fs-pin1-*` | `069af7e` → `ebf66c0` | first pin (`1f7437c`), golden copy, baseline, voicing preference, AD-105, Settings row |
| `review/x-fs-repin-*` | `ebf66c0` → `90b5122` | re-pin to the final synth (`757f53c`) |


## Verification costs and reruns

- **Typical run times.** On WSL: the full synth suite 60–75 s, the golden 16 s, copy-out about 30 s, no-bank about 60 s,
  and the player smoke 3–4 min. On Windows: the full synth suite 44 s.
- **Reruns, with their reasons:**
  - After each merge, because conflicts were resolved: wave 1 (1 run), wave 2 (1 failing test was fixed, then a
    rerun), WORLDS (10 failing tests were fixed by an agent, then a rerun), POLISH, DOC (1 expected doc failure), the
    fixes and the final fixes.
  - The player smoke ran again after each player-touching merge, because the layout and fit check depend on the final
    set of tabs.
  - The first clean clone failed with no credentials (an instrument defect: the repository is private). It was rerun
    with the repository's credential helper.
- **Unchanged suites were not repeated:** the Windows synth suite ran once on the reviewed code, and FileScape's
  journeys ran once per staged build.
