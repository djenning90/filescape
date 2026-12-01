# General music import, live tempo and optional repertoire: checklist and handoff

The assignment: [synth-standard-music-import.md](synth-standard-music-import.md) (2026-11-30). Delivered 2026-12-01.

- **Synth** (private, `djenning90/filescape-synth`): version 0.5.0 (not tagged or released), `main` at `7355b42`.
- **FileScape:** `main` includes the bank explicitly (AD-104), vendoring synth `7355b42`.

The durable evidence is in `%LOCALAPPDATA%\FileScape\evidence\2026-12-01-music-import\`. Each subfolder is described where
it is used below:

| Folder | Contents |
|---|---|
| `clips` | the listening clips and `clips.md` |
| `player-smoke` | `exported-final`, `nobank` |
| `golden` | the synth's golden files, before and final, per OS; `filescape/` holds the behaviour baselines |
| `review` | both review rounds' findings as JSON, and the working design |
| `decks3` | the DECKS-3 drone before and after |
| `instruments` | instrument demos |

## Requirement checklist

Status words: **done** (demonstrated), **partly** (what is missing is said), **open**.

### 1. Tempo and palette

| Requirement | Status | Evidence |
|---|---|---|
| Reproduce "palette speeds the music up and it stays fast" | done | Regression test (bank `SkySynthLiveTempoTests`) failed before the fix: 120 vs 150 BPM. Cause: `TempoScale` reached a deck only when a new one was configured, and a palette change configures one. |
| The tempo control acts on music already playing, at a documented boundary | done | **Generated music:** the next beat after the deck's scheduled horizon. **Sequences and scores:** the next beat of the piece's tempo map after the 71 ms feed horizon. **Latency:** up to 71 ms plus one beat at the old tempo. Policy: synth `docs/architecture.md`, "Tempo policy". |
| No pitch change, arbitrary restart, stuck notes or drift | done | `SequencePlaybackTests`: 20 alternating changes with no drift; held notes rescaled at the boundary; no voice of a stopped or paused sequence sounds 0.5 s later. The bank has the same tests for the decks. |
| Effective BPM shown; source tempo map kept apart from the multiplier | done | `SequenceTempo` and `SourceTempoBeatsPerMinute`. The player shows "Source 160 BPM × 1.50 = 240 BPM" and the pending beat. Written scores now carry their writer's tempo map (BRIEF-2). |
| Palette and instrument changes do not alter tempo or arrangement; A → B → A | done | `ChangeKey` changes the key in place at the next bar: same position, arrangement, random stream and tempo, and a round trip restores the notes. The player smoke on the exported build held 157.5 BPM through Hearth → Meadow → Hearth. FileScape keeps `SetPalette`'s game meaning (a new world), still at the same tempo. |
| Successive changes, pause/resume, piece changes, tempo maps, live/export agreement | done | `SequencePlaybackTests`: a two-tempo source map; live in whole blocks is byte-equal to `RenderSequence`; pause and resume re-attack sustained notes. |
| FileScape's sound unchanged at default settings | done | The synth's golden file (2044 lines) is identical to 0.4.0 on WSL and Windows. FileScape's golden file and behaviour baseline (122 lines) are identical before and after on both hosts. |

### 2. FileScape's music optional

| Requirement | Status | Evidence |
|---|---|---|
| Compositions, themes, cues and mappings out of the engine | done | The engine `FileScape.Synth` has no repertoire, enforced by `ArchitectureTests`. The bank is `banks/FileScapeMusic` (`SkySynth : SynthEngine`, the old API kept as the facade). |
| The simplest removal | done | Delete the folder `banks/FileScapeMusic`: nothing else needs an edit. Hosts import it through one conditional line; their glue uses partial methods (no `#if`). `tools/check-without-bank.sh` builds and runs the following without it: the engine tests; CLI help, import and render-midi; CanonInD; MidiToWav. It also builds the player and checks that no bank assembly exists. The player without the bank was also run by hand: 35/35 smoke checks (evidence `player-smoke/nobank`). |
| Nothing FileScape plays implicitly; the player works without it | done | A plain `SynthEngine` is silent until given music. The no-bank player imports, plays and exports (as above). |
| FileScape includes the bank explicitly and keeps its music | done | `FileScape.Core.csproj` references the bank; `update-synth.sh` vendors it. Audio journeys on the staged build: planets-audio-gaps 9/0, planets-sound 35/0, planets-music 11/0. |
| API changes documented and versioned | done | Synth `CHANGELOG.md` 0.5.0, "Changed (breaking)". `SynthPlayer` is typed to the engine; FileScape's `SkyAudio` has typed wrappers. |

### 3. Standard MIDI import

| Requirement | Status | Evidence |
|---|---|---|
| Researched standards and parsers; justified choice | done | Own parser, no runtime dependency. DryWetMIDI (MIT) is test-only as a reference. See synth `docs/midi-import.md`. |
| Formats 0 and 1; format 2; SMPTE; SysEx; other constructs | done | **Format 2:** the first sequence is imported, with a warning naming the others. **SMPTE:** treated as absolute time, with a warning. Every unsupported construct is reported with counts. The coverage tables are in `docs/midi-import.md`. |
| Notes, durations, parts, tracks and channels, velocity, tempo map, metadata | done | Against DryWetMIDI: all notes of all 7 real fixtures and 7 synthetic files are identical, with times within 0.5 µs. |
| Controllers | done | **Applied:** sustain (CC64), volume and expression (CC7/CC11 on the GM curve), pan (CC10, at note start), pitch bend with the RPN 0 range, program and bank changes, channel 10 percussion, CC120/121/123. **Not applied, reported as warnings with counts:** modulation and other sound controllers. |
| GM mapping with documented approximations and per-lane overrides | done | All 128 programs and drum keys 35–81 are mapped, with notes on each approximation. There are 7 new instruments: Piano, Organ, Guitar, Brass, Oboe, Clap, Rim. Overrides work in the player, the CLI and the API. Not a full GM sound set, as the docs say. |
| Overlaps, velocity-0 notes, pairing, tails, dense music, voice limits | done | **Pairing:** first in, first out (as DryWetMIDI does). **Release tails:** added. **Voices:** the player picks 64–128 from the polyphony estimate; steals and drops are counted and shown. **Bounds** on size, events, notes, warnings and controls. **Speed:** two crafted files that took minutes now import in under 1 s (SMF-1, R2FIX-2, R2FIX-3). |
| Structured, engine-independent result; malformed input safe | done | `ImportResult` holds either a song or an error. Fuzz tests use about 6,400 inputs. The reader namespaces are independent of the engine, Godot and the UI. |

### 4. Player

| Requirement | Status | Evidence |
|---|---|---|
| File picker, drag and drop, imports apart from examples | done | Smoke (`player-smoke/exported-final`, 53/53 checks): screenshots 01–04 and 15–16. |
| Metadata and warnings; transport; seek; live tempo; levels; track instruments; mute/solo; WAV export | done | Screenshots 03–08. Controls that cannot apply are disabled with a reason (a drum lane's override; seek for adaptive music). |
| State restored after seeking; no hanging notes | done | Lane level and bend are rebuilt at the seek point and sustained notes are chased (`SequencePlaybackTests`). Stop, replace and pause release with a 60 ms T60. |
| Imports kept outside the repository; recent imports and settings remembered | done | `user://recent-imports.json` holds locations and settings, never music. Downloads are cached in `user://downloads`. |
| No stalls in the UI or audio thread | done | Longest frame 65 ms, 0 underruns. Import, perform, download and export run on worker tasks. |
| Canon available | done | Mutopia's *Canon per 3 Violini e Basso* (CC BY 4.0, typeset from an IMSLP source) is a fixture and an example download. The hand-written CanonInD is labelled as a code example whose edition check is pending. |
| CLI and developer example | done | `filescape-synth import` and `render-midi`; `examples/MidiToWav` uses public APIs only, with no bank and no Godot. |

### 5. Music from the web

| Requirement | Status | Evidence |
|---|---|---|
| Open URL through the same pipeline | done | Screenshots 09–14. |
| Redirects, errors, HTML, size and time bounds, cancellation, provenance, cache | done | `MidiDownloaderTests` (44, against a local HTTP listener). Redirects from https to http, and from a public host to a local or private address, are refused. Known gap: a public name that resolves to a private address is not caught (documented). |
| Licensed sources researched; contrasting pieces exercised | done | Mutopia and OpenGameArt, each file's licence verified, in `tests/fixtures/midi/README.md`. **Sparse:** Satie, Bach. **Expressive multi-part:** the Beethoven quartet, Mozart, the Canon. **Rhythmic:** northivanastan's Gods of Trance and Quantum 2 (CC0). LICENSE excludes these files from MIT. |
| Not redistributable, or unclear, sources named | done | BitMidi, Lakh MIDI, freemidi, Kunst der Fuge and piano-midi.de, with reasons (`docs/midi-import.md`). |

### 6. Evidence and integration

| Requirement | Status | Evidence |
|---|---|---|
| Focused tests | done | Synth: 744 passed, 11 skipped (opt-in renders) on both WSL and Windows. |
| Comparison with a reference parser | done | As above (DryWetMIDI). |
| UI workflows demonstrated | done | Smoke runs from source, from the exported build and without the bank. Each step goes through the player's own handlers; the drop handler and the URL handler are called directly. |
| Listening | **open** | No one has listened. Clips with sources, settings, levels, spectra and what to listen for are in `clips/clips.md`. |
| Clean checkouts | done | Synth: a clean clone at 0.5.0 builds (docs agent). FileScape: built from the vendored snapshot with no sibling checkout or credentials (`update-synth.sh` is not needed for a build). |
| Pinned update, staging, pushing | done | `update-synth.sh 7355b42`. FileScape is staged at build `2fb3fca41e05`, and the player is exported. Both repositories are pushed; the synth stays private, with no tag, release or package. |

## Reviews

**Two independent review rounds**, each with adversarial verification:

- **Round 1** found 25 issues: 21 confirmed and 4 partly right. All are fixed except **DECKS-3**, which predates this
  work: the hazard world's drone has never sounded. The false claims about it were removed and a test pins the current
  behaviour. Each fix has a regression test that failed before it.
- **Round 2** found 23 issues: 21 confirmed, 1 partly right, 1 refuted. All are fixed. BRIEF-1 was closed by the
  FileScape integration.
- **The rounds' most consequential finds:**
  - The level model: an imported note could jump several times louder at its channel's first volume change.
  - A generator could silence the engine with a bad bus index.
  - Quadratic import and performance paths.
  - Low-rate oscillator overruns.
  - Seven player state bugs, for example loading a short piece after a long one skipped to its end.
  - CLI exit codes.

**Test-instrument defect found and fixed:** the per-thread allocation counter jumped by nearly 8 KB with nothing
allocated when other tests ran beside it. Allocation tests now retry on fresh synths, and a self-test proves that a real
allocation still fails.

## Review ranges for Rider

All pointers are local branches.

**Synth:** the whole change is `review/import-before` `089e98c` → `review/import-after` `7355b42`. In order:

| Pointer pair (`-before` → `-after`) | Range | What |
|---|---|---|
| `review/i-split-moves` | 089e98c → bb1ff11 | moves only (mechanical; does not build alone) |
| `review/i-split` | bb1ff11 → a53e0f1 | the engine/bank split (pure refactor, golden unchanged) |
| `review/i-midi` | 813d26c → 8298bfc | the SMF reader, model, downloader |
| `review/i-transport` | f21d0b9 → e645845 | sequences, transport, live tempo |
| `review/i-decks` | e645845 → db59d31 | deck tempo, `ChangeKey` |
| `review/i-performer` | db59d31 → 4f1faa6 | GM mapping, instruments, merge fixes |
| `review/i-fixes1` | d988f42 → eff05f5 | round-1 fixes |
| `review/i-tools` | eff05f5 → 9b5b4e0 | `render-midi`, MidiToWav |
| `review/i-player` | 9b5b4e0 → 2e4a150 | the player |
| `review/i-docs` | 2e4a150 → 6cc55d8 | docs only |
| `review/i-fixes2` | b2a92b6 → 7355b42 | round-2 fixes |

**FileScape:** `review/import-before` `064c670` → `review/import-after`. The code change is the single commit `2fb3fca`;
the docs follow it.

## Final verification

| Check | Result |
|---|---|
| Synth tests, WSL | 744 passed, 11 skipped |
| Synth tests, Windows | 744 passed, 11 skipped (full run) |
| `check-without-bank` | all steps pass |
| Golden | identical on both hosts |
| FileScape Core | WSL 1202/0, Windows 1200/0 |
| FileScape golden and baseline | identical on both hosts |
| Staged FileScape | `C:\Users\David\AppData\Local\FileScape\staging-20261201-092546-912275\FileScape.exe`, build `2fb3fca41e05` (not promoted); audio journeys pass |
| Player | `C:\Users\David\AppData\Local\FileScape-synth\playground-20261201-092145\FileScapeSynthPlayground.exe` (synth `7355b42`); smoke 53/53, 0 underruns |

Reruns: the audio journeys ran twice. The first run was on the worktree with snapshot `b2a92b6`; the second was the
final run on main with `7355b42`.

## Limitations

- **Not tried:** Linux and macOS desktop runs of the player. The Linux build of its C# is checked.
- **Export:** it renders one tempo and one set of lane settings from its start. Changes made while playing are not
  replayed; the player says so.
- **What MIDI import gives you:** a performance on the synth's own instruments. It does not reproduce any recording's
  sound. The GM stand-ins are judgement calls (for example, a square lead plays on Clarinet), and the clips' spectra are
  dark above 3 kHz.
- **Downloader:** a public host name whose DNS answer is a private address is not refused.
- **CC121:** the policy is provisional; the RP-015 text was not obtained.

## Decisions for David

1. **Listen** to `clips/` (`clips.md` says what to listen for), to the player, and to an import of your choice.
2. **DECKS-3:** fix the hazard drone? The fix adds an F1/C2 drone under the hazard music and changes 32 golden
   scenarios. Before and after WAVs are in `decks3/`.
3. **A live instrument override and the source's NoteShape:** keep the shape (as now) or drop it, as the CLI's
   `LaneOverride` does.
4. **The hand-written CanonInD:** check its edition, or retire it now that a licensed Canon is available.
5. **Score and cue names** in the bank (FileScape's place names): rename them before 1.0, or keep them.
6. **Publication**, in order: CI, visibility, a v0.5.0 tag, packages. See synth `docs/publication.md`; that includes the
   CC BY-SA fixtures under the LICENSE exclusion.
