# Compound assignment checklist and handoff (screenshot polish, synth extraction, platform layer)

Living handoff for [the brief](synth-platform-extraction.md), started 2026-11-29 by Claude. Kept current through the
work so it survives context compaction. Status words: **demonstrated** (evidence recorded), **implemented, unverified**,
**in progress**, **deferred** (reason), **blocked** (concrete blocker), **open**.

## Ownership plan (before parallel work; corrected after the audit's critic)

| Stream | Owns | Must not edit |
|---|---|---|
| A — screenshot/controls polish (main checkout) | Ui/Hud*.cs (camera icon, tooltip theme, quick controls strip), Main.Screenshot.cs, Main.cs shutdown path (AutoAcceptQuit, closing frame), Core/Capture (worker, PNG level, drain), info-text render layer on Label3D creation sites (PlanetVisual, PlaceWorld, Main.Places) | Core/Audio, SkyAudio, Core/Shell, Scanning |
| B — synth extraction (worktree `../filescape-wt-synth`, branch `stream/b-synth`; synth repo `../filescape-synth`) | Core/Audio → synth repo; SkyAudio.cs, PlanetWorld audio call sites, Main.Sound.cs, music tests, BehaviourBaselineTests audio section; new `external/filescape-synth/`, `tools/update-synth.sh`; FileScape music mapping (`FileScape.Core/Music/`) | Main.cs, Main.Screenshot.cs, Core/Shell, Capture, Hud except the one `using` in Hud.Settings.cs (after A) |
| C — platform layer (worktree `../filescape-wt-platform`, branch `stream/c-platform`; phase 1 now on files A does not touch; **Main.cs, Main.Screenshot.cs, Capture/* and Hud* only after A merges**) | new `src/FileScape.Platform.Windows`, `app/Scripts/Platform/PlatformServices.cs`, Core/Shell, Scanning (Locations, Reparse), Main.Projects/RootMark, GalleryThumbnails, MediaWorld picture libraries, construction lines in Main.cs and Main.Screenshot.cs, the architecture test | Core/Audio, SkyAudio (MMCSS documented only), Capture's IImageClipboard signature (unchanged) |

Shared files: solution/csproj files (each stream adds its own lines in separate commits); docs/implementation-status.md,
decisions.md, requirements.md, architecture.md and this checklist are edited **only by the integrator** (streams hand
their text over in reports). Integration order: A → B slices → C slices; A's OS probes (A5–A8) may run while B/C code.

## Design decisions taken (2026-11-29, integrator; revisit conditions in decisions.md when recorded)

- Synth: **one library assembly** `FileScape.Synth` (engine + `FileScape.Synth.Compositions` namespace for authored
  pieces) + `FileScape.Synth.Cli` (offline render) + a Godot playback adapter as source + a Godot playground project.
  Names kept (`SkySynth`, `MusicIdentity` members) for the extraction baseline; `KeyPalette` (same ordinals as
  PlanetTheme) and `MusicPlace` replace PlanetTheme/WorldCharacter in the library; ordinal-pin tests. FileScape keeps
  `IdentityOf`, the key packing inputs, `MusicActivity`, `GameMinimumDwell` and the PlanetTheme → KeyPalette map.
- Pinning: **vendored source snapshot** `external/filescape-synth/` with `PROVENANCE.md` (upstream URL, commit,
  version), a SHA-256 manifest checked by a fast Core test, `tools/update-synth.sh <ref>`; its own Directory.Build.props.
  Public: switch to a NuGet PackageReference with a lock file (needs David's approval to publish).
- History: extracted from the cleaned origin history only, with the built-in `git filter-branch` (no downloaded tool);
  provenance recorded.
- Audio baseline: an opt-in golden fact writes labelled SHA-256 of raw float renders for steady state, cues,
  transitions, experiences, sketches, starter themes, hazard/landmark cues, mute/volume, chunk-size invariance, per OS
  (WSL and Windows) with the SDK version; captured at the baseline commit, compared exactly after each slice.
- Platform: minimal scope — `FileScape.Platform.Windows` project for every DllImport/COM/registry type;
  `PlatformServices` record built once in Main; `IShellActions` + capabilities and an Unsupported flag (ShellResult
  kept); `ILocationProvider`, `IStandardFolders`, `IThumbnailProvider`; `ReadReparseTag` delegate; developer-tool
  discovery as functions on PlatformServices; `IImageClipboard` unchanged; architecture test with a shrinking allowlist;
  CA1416 for Core last; a WSL test that builds the non-Windows services without loading Windows types.
- Milestone A: SVG camera icon via the FileIcons rasteriser; a TooltipPanel style; quick controls strip with a Help
  action and a × (no new key); floating informational Label3D on a capture-hidden render layer (physical signs kept);
  close-during-burst: frame-driven bounded close with visible progress, Fastest compression and parallel encode only
  while closing, clipboard only for the newest job while closing, truthful timeout reporting.

## Review ranges (for David's code review in Rider)

Each refactor is recorded as a before/after pair of commits on `main` (and the synth repo), plus local branch pointers
`review/<stream>-before` and `review/<stream>-after` in the FileScape checkout (local only, not pushed; tags are not
used because the brief excludes publishing tags). In Rider: Git → Log, select the two commits → Compare, or
"Compare with Branch…" against the `-before` pointer. Docs-only commits are listed separately so they can be skipped.

| Stream | Before | After | What the range contains | Docs-only commits |
|---|---|---|---|---|
| C phase 2 — composition, clipboard, console, capabilities (main) | `aa06037` (`review/c-phase2-before`) | `546e297` (`review/c-phase2-after`) | `4075953` composition · `6efca74` clipboard move · `2fad656` console move · `546e297` capabilities in the UI | `9fc3144` (porting.md) |
| Merges into main | — | — | `f2ab037` (B), `aa06037` (C phase 1: conflict resolution in FileScape.sln, Core.csproj, fs.sh; SkyAudio entry dropped) | — |
| Baseline (pre-refactor) | `bf802fc` | — | the assignment as received; behaviour baseline captured here | — |
| A — screenshot/controls polish (main) | `ec2ef57` (`review/a-before`) | `da00928` (`review/a-after`) | camera icon, tooltip, quick controls strip, info-text layer, closing wait; refactor-only: `2a3b763` (FileIcons rasteriser); instrument: `8c48190`, `d944da8`, `a53108e`, `aa46c56` | `5bc3130` (docs + .uid), `47a8328` (integrator) |
| B — synth integration in FileScape (branch `stream/b-synth`, merged `f2ab037`) | `3ea5e63` (`review/b-synth-before`) | `edd584c` (`review/b-synth-after`) | snapshot `cb7d5a3`, mapping `463bbe6`, tests out `b20ee20`, **switch `e9964cf`** (the refactor), delete Core/Audio `4c52efc`, snapshots `343f205`/`0ef8d19`, update script `638033c` | `6525f2a`, `edd584c` |
| B — synth repo extraction (`../filescape-synth`; pointers there: `review/extraction-before`/`-after`) | `44eee7d` (last filtered FileScape commit) | `bd6eb74` | move only `6527a45` · remove MusicActivity `fcf0b71` · own build `78a66f1` · namespaces (mechanical) `1aee946` · **decouple: KeyPalette, MusicPlace `38c1fd3`** · tests to MusicPlace `72a7a47` · baseline + architecture test `c344e66` · WavFile `0b37b24` · CLI `4ce9cb0` · adapter `886caea`; the 75 commits up to `44eee7d` are FileScape's own history, filtered to the synth's files | `bd6eb74` |
| B — synth repo after extraction (adapter, creative, playground, review; pointer `review/after-extraction-after`) | `bd6eb74` | `8bf0dd6` (v0.3.0) | adapter `dcab1a3`; creative `b0f5047` tempo, `8d08310` reverb, `ff3b564` mixer; playground `f955507`, `74d36f4`, `9dda443`, `abfa509`; refactor `406b1b0` (dwell out); `2a66620` test text | `49e6c49`, `726505a` |
| C phase 1 — platform layer (branch `stream/c-platform`) | `d5968f3` (`review/c-phase1-before`) | `1015f0d` (`review/c-phase1-after`) | FileScape.Platform.Windows (moved interop, unchanged bodies), seams, PlatformServices/PlatformChoice, AppPlatform, boundary test; per-slice: `f87d335` test · `8d68015` move · `02589af` seams · `2790b0f` composition · `65eb7bc` call sites · `9ce1cdb` CA1416 · review fixes `45788ac`..`2540a9b` | `9bc66e1`, `1015f0d` (docs/porting.md) |

## Checklist

### Milestone A
| # | Request | Implementation | Evidence | Status |
|---|---|---|---|---|
| A1 | Recognizable, appropriately sized camera icon; legible tooltip | SVG camera via the FileIcons rasteriser (`2a3b763`, `d29cf15`), 20 units on the button; TooltipPanel style, opaque, 16 px (`a785d92`) | planets-screenshot shot 04 (1600×900, UI 1.0) looked at; toolbar fits at UI 1.0 and 1.25 | demonstrated (visual judgement is DJ's) |
| A2 | Compact controls strip restorable on demand via a discoverable Help action, dismissible; consistent across views; input ownership; hidden in captures | Help's Show/Hide quick controls + × (`09b929d`); Places names F12, hidden at the telescope (`2eae755`); prompt box, overview status and discovery chip above it (`da00928`); Esc not taken | planets-screenshot 164/0 (Help → strip, Esc leaves it, capture region 0.0 vs 131.3, overview text, no overlap checks, Hide) | demonstrated; wraps to 2 lines with the inspector open at 1600×900 |
| A3 | Floating informational labels (grove names/counts) hidden in clean captures; scenery and physical signs kept; policy explained | Info-text render layer culled during capture (`dd56835`); AD-101 amendment states the policy | grove label region 0.0 vs 9.3; Places capture keeps the gate plates, drops floating plaques (looked at) | demonstrated; landmark plaque classed informational (decision for DJ) |
| A4 | 4K four-capture burst vs 2 s drain resolved; accepted captures survive close-during-burst; bounded, truthful | Visible bounded closing wait, Close now, Fastest + parallel encode while closing, ledger counts (`1e20b50`, `2e513ff`, `3744223`, `06b45da`, `62799af`) | real input 3840×2160 (`-ShotCheck close-burst` 6/0): overlay at 285 ms, exit 3595 ms, 4/4 saved; planets-screenshot same-frame close 4/4 | demonstrated; Close now / timeout / stall in Core only |
| A5 | Real-run default destination (OS Pictures) | (existing policy) | `-ShotCheck default` 7/0: a person's launch saved to MyPictures\FileScape\Screenshots, hash-checked, deleted | demonstrated |
| A6 | Actual Show in folder (real Explorer) | probe hook `a53108e` | `-ShotCheck reveal` 9/0: feedback and Settings buttons each opened a new Explorer window (file selected), Unicode folder, closed by the probe | demonstrated |
| A7 | District capture | — | planets-screenshot: cull mask 0, 3 markers hidden, toolbar region 0.0 vs 26.3 | demonstrated |
| A8 | Revised clipboard cleanup demonstrated with owned test data, prior contents restored, nothing logged | read-back retry (`aa46c56`) | `-ShotCheck clipboard` 12/0: fixture restored and read back equal; a later marker left as is; only booleans/lengths logged | demonstrated |
| A9 | Screenshot checklist updated with new evidence and limits | requirements SHOT-12, AD-101 amendment, implementation-status | this commit | demonstrated |

### Milestone B
| # | Request | Implementation | Evidence | Status |
|---|---|---|---|---|
| B1 | Dependency audit of Core/Audio and SkyAudio | scratchpad audit-synth.md, summarised in AD-102 | audit before any move | demonstrated |
| B2 | Baseline audio (deterministic renders, cues, transitions) before refactoring | SkySynthGoldenTests (433 scenarios, per OS), FILESCAPE_BASELINE_OUT, 5 demo WAVs (`3ea5e63`) | golden-before-{wsl,win}, baseline-before{,-win}, wav-before | demonstrated (chunk-size equality is within 0.05, not byte-exact at 1023 frames; documented) |
| B3 | Library boundaries: synthesis/scheduling; compositions/arrangements; host adapters; FileScape mapping in FileScape | FileScape.Synth (+ .Compositions), Cli, godot/SynthPlayer.cs, playground; FileScape Core/Music/WorldMusic | synth docs/architecture.md; AD-102 | demonstrated |
| B4 | Library has no dependency on FileScape.Core, filesystem nodes, planet types, Godot (enforced by a test) | KeyPalette / MusicPlace replace PlanetTheme / WorldCharacter | synth ArchitectureTests (referenced assemblies) | demonstrated |
| B5 | Music, cues, transitions, volume/mute, glitch fixes preserved; after == baseline | snapshot switch `e9964cf`, delete `4c52efc` | golden 0 diff + baseline identical at merged main `f2ab037` on WSL and Windows; demo WAVs identical at 0.3.0; audio-gaps 9/0, sound, music 11/0, starter 7/7 match main | demonstrated |
| B6 | Standalone playground: play/stop, composition/arrangement, mode, tempo, instrument/effect controls, cues, WAV export | synth `f955507`..`abfa509` | windowed smoke on exported 0.3.0 build (evidence B\playground.png, smoke.txt); PlaygroundMusicTests | demonstrated |
| B7 | Command-line offline render example | FileScape.Synth.Cli (render, demo, list) | the 10 demo WAVs re-rendered at 8bf0dd6 | demonstrated |
| B8 | Private repo djenning90/filescape-synth (or variant), history from cleaned history where practical, provenance, MIT, credit | created private via the API 2026-11-29; filter-branch history (100 commits, noreply author); LICENSE MIT © David Jennings; CREDITS.md; PROVENANCE.md | https://github.com/djenning90/filescape-synth, main 8bf0dd6 | demonstrated; old test comment names a private folder in pre-`2a66620` history (also in FileScape's own history) |
| B9 | FileScape consumes a pinned reproducible version; public checkout builds with no credentials/sibling/DLLs | external/filescape-synth at 8bf0dd6, SHA256SUMS + SynthSnapshotTests, tools/update-synth.sh | fresh clone in an empty folder: Core + app build, snapshot/mapping tests 21/0 | demonstrated |
| B10 | Clean-checkout synth build/test/playground/WAV; README, architecture/API notes, contributing | README, docs/architecture.md, CONTRIBUTING.md, playground/README.md | fresh clone: build, 240 tests, CLI WAV, playground smoke | demonstrated |
| B11 | Short WAV examples incl. before/after comparison; listening | evidence B\wav (before, after-0.3.0, playground) with README.txt | before == after byte for byte | demonstrated except listening (DJ) |

### Milestone C
| # | Request | Implementation | Evidence | Status |
|---|---|---|---|---|
| C1 | Portability audit (shell open/reveal, terminal/editor launch, clipboard, std dirs, volumes/WSL, path identity, links, permissions, hidden/cloud, thumbnails, dialogs/window, build/export/test tooling, external exes) | scratchpad audit-platform.md → porting.md sections 2–5 (capability matrix, semantic differences, tooling) | porting.md | demonstrated |
| C2 | Small service interfaces + composition point + Windows implementations + capability/result semantics | IShellActions+ShellCapabilities+Unsupported, ILocationProvider, IStandardFolders, IThumbnailProvider, IImageClipboard, ReadReparseTag, ConsoleState; PlatformServices/PlatformChoice/AppPlatform; FileScape.Platform.Windows | PlatformChoiceTests, PlatformBoundaryTests; AD-103 | demonstrated |
| C3 | Windows behaviour moved behind them; portable code builds/tests without loading Windows APIs | phase 1 move `8d68015`; phase 2 `4075953`, `6efca74`, `2fad656` | interop lists empty; baseline identical; 11 platform-exposed journeys pass; console probe both exes | demonstrated on Windows; 'adapter not loaded' shown for PlatformChoice on WSL, app by source scan only |
| C4 | Unsupported capabilities reported deliberately | UnsupportedShellActions, PortableServices; UI consumption `546e297` | SelectionActionsTests (Windows identical, none → off with reason, synthetic unchanged, file-manager name); the reader added after review (PD-2: ReaderActionsTests, `0629a40`) | demonstrated in tests; never seen on a non-Windows desktop |
| C5 | Portability assessment + contributor porting guide (matrix, adapters remaining, differences, validation, where to start) | docs/porting.md (sections 1–9) | — | demonstrated |
| C6 | Portable projects build/test on Windows and WSL; environments named | fs.sh test / test-wsl | Windows (SDK 10.0.404) and WSL2 Ubuntu 24.04 (SDK 10.0.400): Core suites pass; WSL fast 1014/0 | demonstrated; native Linux desktop and macOS not tested |

### Delivery
| # | Request | Status |
|---|---|---|
| D1 | Separate commits per usable slice; pushed to both repos | demonstrated: FileScape origin/main, synth origin/main 8bf0dd6; review ranges above |
| D2 | Focused tests per milestone; one final broad regression; small real-input playthrough; timings and rerun reasons | demonstrated: check full once (44/47, 3 triaged: 1 fixed, 2 load flakes); -Route 10/0; session timing 3582 s active, reruns logged with reasons |
| D3 | Final staged Windows build verified; exact path | demonstrated: %LOCALAPPDATA%\FileScape\staging-20261130-011449-973316\FileScape.exe (110a961d145b) |
| D4 | Final report: checklist with evidence, repo URLs + commits, commands/paths, timings, limitations, decisions for David | delivered 2026-11-30 |

## Log (newest last)
- 2026-11-30: final regression, triage, top-bar fix `110a961`, final stage, report.
- 2026-11-30: C phase 1 merged (`aa06037`) and phase 2 done on main (`546e297`); docs AD-103.
- 2026-11-29: B merged into main (`f2ab037`); golden and baseline identical on both OSes; private repo created and pushed (8bf0dd6).
- 2026-11-29: A integrated and demonstrated (main `da00928`); B done in its worktree (`edd584c`, synth 0.3.0 `8bf0dd6`), awaiting merge.
- 2026-11-29: C phase 1 done on `stream/c-platform` (Windows 1284/34, WSL 1286/32, baseline identical, 10 journeys pass); phase 2 waits for A.
- 2026-11-29: audits done (`scratchpad p8/audit-*.md`); A on main and B in `../filescape-wt-synth` running; C phase 1 started in `../filescape-wt-platform`.
- 2026-11-29: assignment read; GitHub credential has repo scope; `djenning90/filescape-synth` is free (404).
