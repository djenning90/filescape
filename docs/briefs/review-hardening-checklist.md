# Review and hardening: checklist and handoff

Living handoff for [the brief](review-hardening.md), started 2026-11-30 by Claude. Kept current through the work so
it survives context compaction. Status words: **demonstrated**, **implemented, unverified**, **in progress**,
**rejected** (reason), **open**.

## Starting points

| Repository | Commit | Local pointer |
|---|---|---|
| FileScape (`/home/david/src/filescape`) | `b9f2dfc` | `review/hardening-before` |
| Synth (`/home/david/src/filescape-synth`) | `8bf0dd6` (v0.3.0) | `review/hardening-before` |

The compound assignment's pointers (`review/a-*`, `review/b-synth-*`, `review/c-phase1-*`, `review/c-phase2-*`,
`review/baseline`; synth `review/extraction-*`, `review/after-extraction-after`) are kept.

## Plan

1. Independent review (fresh agents, one per area, each finding adversarially checked) → findings table below.
2. Test failures: focused reproductions of planets-ui1.0 / planets-overview-sample (parallel focus) and project-ui1.0
   "P again unpins it", classified separately.
3. Outside-developer example in the synth repo (`examples/`), a public-domain piece, through the public API only.
4. Reproducibility: clean clones of both repositories; the snapshot update exercised in an isolated checkout.
5. Publication preparation: history and ref audit, public introduction, publication checklist.
6. Delivery: commits, pushes, staged builds where code changed, review pointers, review guide.

## Findings (filled from the review)

Raw findings and the skeptics' verdicts: `%LOCALAPPDATA%\FileScape\evidence\2026-11-30-hardening\review\review-and-verdicts.json`
(5 reviewers, 5 adversarial verifiers; 17 confirmed, 5 partly, 0 refuted).

| ID | Area | Kind | Finding | Decision | Commit |
|---|---|---|---|---|---|
| SR-1 | synth adapter | defect, medium | SynthPlayer silent after leaving and re-entering the tree; a join timeout can leave two fill threads | fix || synth `b654c2a`; live check `40530a4` |
| SR-2 | synth adapter | defect, low | diagnostic counters reset/read outside the lock; DiagnosticsJson can throw | fix || synth `520cff7` |
| SR-3 | synth adapter | defect, low | a host's Mute(true) is undone by SetMuted/SetActive | fix || synth `f7692be` |
| SR-4 | synth adapter | risk, low | no exception guard on the audio thread (a throw ends the process) | fix || synth `99676c8` |
| SR-5 | synth adapter | optional, low | first SetExperience runs a ≈65 ms static initializer under the audio lock | fix (warm up outside the lock) || synth `ad501ed` |
| SA-1 | synth API | defect, medium | layer levels do nothing on written pieces (starter themes, experience pieces); docs say otherwise | fix || synth `aa09f48` |
| SA-2 | synth tests | risk, low (partly: deliberate bypasses only) | ArchitectureTests read csproj text; miss props/targets packages, System.* packages, reflection loads | fix || synth `2f5f3bc` |
| SA-3 | synth API | risk, medium | outside notes only offline, whole buffer, velocity and pan only | fix (score playback on a live synth, per-note expression) || synth `0d32138`, `b0325b9`, `da07d62`; review fixes `1608c41`, `a567345` |
| SA-4 | synth API | defect, low | public SketchScore accepts unsorted notes; RenderSketch plays them late | fix || synth `2d49e64` |
| SA-5 | synth docs | doc gap, low | playground presented as running on Linux/macOS (never run there) | fix || synth `b185380` |
| SA-6 | synth docs | doc gap, low | CONTRIBUTING/CREDITS forbid quoting music; no place to credit a public-domain piece | fix || synth `51c77c4` |
| SI-1 | update-synth.sh | defect, low | a non-default upstream branch fails with a bare git error | fix || `b5eb2b4` |
| SI-2 | AD-102 | doc gap, low | public score/cue names keep FileScape's place names (pinned ordinals); unstated | fix (document) || `142cc84` |
| SI-3 | update-synth.sh | risk, low | a local clone's unpublished commit is recorded under the GitHub URL | fix || `b5eb2b4` |
| SI-4 | update-synth.sh | optional, low | PROVENANCE licence row is fixed text | fix || `b5eb2b4` |
| PD-1 | PlatformBoundaryTests | risk, medium | line regex misses multi-line/aliased/generated interop, extern, launches without .exe, OS branches, linked sources, bin*/obj* folders | fix || `467d756`; review nits `0c6f60c` |
| PD-2 | reader | defect, medium | reader's Open and web links ignore capabilities; Unsupported drawn as a red failure after a Windows question | fix || `0629a40` |
| PD-3 | recorder | doc gap, low | porting.md says every shell's capabilities match its results; the recorder records regardless (by design) | docs only: the recorder's behaviour is deliberate (class header) || `b6756f0` |
| PD-4 | adapter | risk, low | Windows-only marker test misses some declarations | fix (assembly-level attribute, checked from metadata) || `03bf6f4` |
| PD-5 | docs | doc gap, low | phase-1 statements left in porting.md and comments | fix || `651784d` |
| PD-6 | capabilities | optional, low | reveal tooltip ignores RevealSelectsItem; hub Open passes a Windows shell: name to any adapter | fix || `2f50177` |
| PL-1 | adapter | risk, low | Open/Start under a job use COM before CoInitializeEx(STA) | fix || `6034a79`, `edd52c2`; nit `0c6f60c` |
| PL-2 | composition | risk, low | adapter load failure escapes _Ready; no portable fallback | fix || `49d772e`; after review `a9bf1f2` |
| T1 | instrument | instrument defect | planets-ui1.0 walk 5.4 m: held W re-pressed on the focus notification, before Windows' deferred release | fixed (instrument): restore dropped action state, only near a focus change; A/B reproduces the old failure || `d9983c7` |
| T2 | instrument | instrument defect | planets-ui1.0 (full run) +10.97 m: probe kept the Veiled pre-listing composition (12 m) while the walker was on the listed 22.9 m world | fixed: wait for ShowsOwnListing, checked || `f9e867e` |
| T3 | instrument | instrument defect | project-ui1.0 "P again unpins it": the notification re-press of a tap was a second keystroke | fixed: no event on restore; regression checks || `d9983c7` |
| T5 | instrument | instrument defect (T2 class) | planets-relief in the final full run: Lantern Workshop's pre-listing composition (12.0 m) kept, the listed world 19.7 m, an 8.27 m "gap" | fixed: the shared WaitOwnListing; the rerun had to wait (0.95 s, 0.30 s): the race observed | `1eb38b4` |
| T6 | instrument | unresolved | planets-selection-actions: one press of "Show in folder" on a folder did nothing (journeys-20261201-033501); reveal path unchanged; not reproduced in two later runs | diagnostic added (what is under the press); stays open | `0106051` |
| T7 | real-input route | pre-existing intermittent | os-planets-Route on the final stage: the real-keyboard jump onto the workbench fell short (onBench=False), so the spin and the last Backspace failed (7/2); the same signature in 2 of 12 earlier runs (2026-11-21 os-cand, osR-fix1) | not this assignment's code (the walker never reached the bench); rerun once for the playthrough: 10/0. Open | — |
| T4 | instrument | instrument defect | planets-overview-sample name click: the first click sampled a name still moving (layout 93→94 bodies) | fixed: wait for the name to stand still || `ad2c401` |

### Found by the fresh reviews of the fixes

| ID | Finding | Decision | Commit |
|---|---|---|---|
| R2-1 | `PlayScore` replacing a score with voices still queued made Render allocate (126,488 bytes) | fixed; the new test fails with exactly that number without the fix | synth `1608c41` |
| R2-2 | a crash written on `SketchPart.Effect` followed the Drums level, unlike the docs and the example's comment | fixed (Effect-part crash on no layer); golden unchanged | synth `1608c41` |
| R2-3 | `NoteShape.Release` does nothing on struck instruments; an attack longer than the note never peaks | documented (behaviour of the envelopes, not a defect) | synth `a567345` |
| R2-4 | the Canon's note data is not checked against a named edition; no bar numbers | spot-checked against the composition's well-known lines; the edition check is an open publication item; CREDITS says so | synth `089e98c` |
| R2-5 | recording is not restarted after a re-entry (pre-existing, diagnostics only) | left as is (diagnostic recording only; documented here) | — |
| R2-6 | PL-2's fallback could not scan on Windows (no reparse reader), so start-up still stopped part-way; docs overstated it | fixed: the reason is reported and FileScape quits cleanly (exit 1); observed with a missing and a stale adapter DLL | `a9bf1f2` |
| R2-7 | PL-2 missed `MissingMethodException`/`MissingFieldException` (a stale adapter) | fixed (`MissingMemberException`); observed with the previous build's adapter | `a9bf1f2` |
| R2-8 | boundary scan missed partly qualified or namespace-aliased attributes; a `**` glob would scan nothing; the apartment log flag could be spent silently | fixed, with theory rows | `0c6f60c` |
| R2-9 | the example author's API gaps: no offline render with mixer settings, expression fixed per note, `SetMasterVolume` only cuts, silent voice stealing, undocumented part→layer map and instrument levels | documented in the README ("What to know when mixing your own score"); no new API (each has a workable path, shown by the example) | synth `a567345` |

## Evidence

Under `%LOCALAPPDATA%\FileScape\evidence\2026-11-30-hardening\`: `review\review-and-verdicts.json` (the 22 findings and
verdicts), `update-synth\README.txt` (seven update cases and the manifest checks), `canon\` (the example's WAV,
`analysis.txt`, `canon-spectrogram.png`), `console\` (shutdown probe with both executables: 0 failures each),
`pl2\` (missing and stale adapter: exit code 1 with the reason). Journey runs under `evidence\checks\`:
`journeys-20261201-023839` (A/B: old instrument, the new checks fail), `journeys-20261201-024006` (fixed, first rule:
taps were "restored", see the log) and `journeys-20261201-024217` (fixed, final rule: the three affected journeys side
by side, the only restore the deliberate one), `journeys-20261201-033501` (targeted integration; route-hub and the
readers lacked their fixtures; the one unexplained reveal miss) and `journeys-20261201-033953` (the same with fixtures). Playground smoke: `%LOCALAPPDATA%\FileScape-synth\smoke-20261201-034329`
(re-entry resume disabled: fails), `smoke-20261201-034407` (fixed), `smoke-20261201-034508` (the exported build).

Sound: the synth's golden file (433 scenarios, 2044 lines) identical to `8bf0dd6` on WSL (SDK 10.0.400) and Windows
(SDK 10.0.404) after every change; FileScape's own golden identical to the `8bf0dd6` snapshot (WSL); the behaviour
baseline (`FILESCAPE_BASELINE_OUT`) identical to `b9f2dfc` on WSL and Windows.

Clean checkouts: the synth cloned from GitHub at `40530a4`: build 0 warnings, 291 passed / 11 skipped, CLI render, the
Canon byte-identical to the evidence render. FileScape: see "Final verification".

## Review ranges (for Rider)

Local branch pointers (not pushed). Rider: Git → Branches → a `-before` pointer → Compare with the `-after` one (or
select both commits in the log → Compare). The compound assignment's pointers are kept. Docs-only commits are listed so
they can be skipped.

FileScape (`/home/david/src/filescape`):

| Range | Before | After | Contents | Kind |
|---|---|---|---|---|
| Whole assignment | `review/hardening-before` (`b9f2dfc`) | `review/hardening-after` | everything below | — |
| Test instrument (T1–T4) | `review/h-instrument-before` (`d7cdd64`) | `review/h-instrument-after` (`ad2c401`) | ProbeBase held keys; ShowsOwnListing; WaitNameStill; regression checks | substantive (probes only) |
| Snapshot update process | `review/h-update-before` (`ad2c401`) | `review/h-update-after` (`b5eb2b4`) | tools/update-synth.sh, .gitignore | substantive (tooling) |
| Platform fixes, as written on their branch | `review/h-platform-branch-before` (`b9f2dfc`) | `review/h-platform-branch-after` (`136e8a6`) | PD-1..PD-6, PL-1, PL-2 (10 commits) | substantive |
| Platform fixes on main, with the review follow-ups | `review/h-platform-before` (`142cc84`) | `review/h-platform-after` (`0c6f60c`) | the merge `868d8a8`, PL-2 after review `a9bf1f2`, nits `0c6f60c` | substantive |
| Vendored synth 0.4.0 | `review/h-snapshot-before` (`0c6f60c`) | `review/h-snapshot-after` (`a4313f8`) | external/filescape-synth only | mechanical (made by the script; review the synth ranges instead) |
| Probe diagnostic | `a4313f8` | `0106051` | planets-selection-actions hover log | instrument |
| Docs only | — | — | `d7cdd64`, `142cc84`, `f8e5ead` (snapshot CREDITS), the final docs commit | docs |

Synth (`/home/david/src/filescape-synth`):

| Range | Before | After | Contents | Kind |
|---|---|---|---|---|
| Whole assignment | `review/hardening-before` (`8bf0dd6`) | `review/hardening-after` (`089e98c`) | everything below | — |
| Godot adapter (SR-1..SR-5) | `review/h-adapter-before` (`8bf0dd6`) | `review/h-adapter-after` (`ad501ed`) | godot/SynthPlayer.cs, SkySynth.WarmUp | substantive |
| Your own music: API (SA-4, SA-1, SA-3a, SA-3b) | `review/h-api-before` (`ad501ed`) | `review/h-api-after` (`b0325b9`) | SketchScore validation, layers on written pieces, ForScores/PlayScore, NoteShape | substantive |
| Architecture tests (SA-2) | `da07d62` | `2f5f3bc` | ArchitectureTests | tests |
| Example (EX-1..3) | `review/h-example-before` (`25f83ec`) | `review/h-example-after` (`b9206b4`) | examples/CanonInD, its tests | substantive (example) |
| Follow-ups after the fresh review | `review/h-followup-before` (`b9206b4`) | `review/h-followup-after` (`40530a4`) | R2-1, R2-2, docs, the live re-entry smoke | substantive |
| Docs only | — | — | `da07d62`, `b185380`, `51c77c4`, `25f83ec` (version), `a567345`, `089e98c` | docs |

## Final verification

- **One broad regression** (`check full`, `full-20261201-034809`, code of `f8e5ead`): build 0 warnings; Core tests
  Windows 1203/0 (23 skipped), WSL 1202/0, perf 8/0; journeys 56 of 57 pass, including the three that failed in the
  compound assignment. The one failure (planets-relief) was T5, an instrument defect of T2's class, fixed in `1eb38b4`
  and rerun with planets-ui1.0 (both pass, the race observed). No other step was rerun.
- **Targeted integration** before it: the three formerly failing journeys side by side (twice: first rule, final rule),
  an A/B of the old instrument; reader, reading, selection actions, route-hub, actions, landmarks, screenshot (164/0),
  audio gaps, sound, music; the shutdown probe with FileScape.exe and FileScape.console.exe (0 failures each); a
  missing and a stale adapter DLL (exit 1 with the reason).
- **Synth:** 291 passed on WSL and Windows; golden identical on both; playground smoke (editor build and exported
  build) with the live re-entry check.
- **Final stage:** `C:\Users\David\AppData\Local\FileScape\staging-20261201-041014-374844\FileScape.exe`, build
  `29005a495017` (clean; not promoted). Real input (`os-planets-Route`): 7/2 first (T7, the known bench-jump
  intermittent), 10/0 on the one rerun (the README opened by the spin, "Open with Windows" unchanged).
- **Synth playground:** `C:\Users\David\AppData\Local\FileScape-synth\playground-20261201-034438\FileScapeSynthPlayground.exe`
  (exported at `40530a4`; later synth commits are docs only), smoke 0 audible underruns, re-entry ok.

Timings of this assignment's checks (wall clock; reasons are in `tools/fs.sh timing`): A/B 79 s; the three journeys
68 s and 105 s; targeted integration 197 s and 71 s (the second with the fixtures the first lacked); full tier 1121 s
(1673 s of steps, ×2.76 in parallel, 887 s with app windows open); relief rerun 97 s; final stage 55 s; route 66 s + one rerun 51 s (T7); playground smokes ≈ 40 s each (4:
A/B fail, pass, exported) and one export. Lock wait 0 throughout.

## Limitations

- No Linux or macOS app or playground run; the platform layer is demonstrated on Windows, the portable side by
  contract tests on WSL.
- The SR-4 exception guard and PL-1's apartment ordering are reviewed and unit-checked, not provoked in the app.
- The PL-2 stop was observed headless under automation; the person's alert text was not seen on screen.
- The Canon's note data is not yet checked against a named edition; nobody has listened yet.
- Other probes keep `P.Composition` the way planets-ui1.0 and planets-relief did (NearFar, Lookouts, Music, Actions,
  Gallery); they have not failed, and are candidates for `WaitOwnListing` if they do.
- `SynthSnapshotTests` cannot catch a file and its manifest line edited together; the diff review and the recorded
  upstream commit are the safeguard.
- T6 is open.

## Review guide (for David)

**What was reviewed.** Both refactors, by five fresh reviewers whose findings were each attacked by a separate
verifier, then each fix by a fresh reviewer again. 22 findings + 9 from the second pass; nothing refuted, nothing
rejected except PD-3's code change (the recorder's behaviour is deliberate; the docs were corrected).

**What matters most, in order.**
1. Synth adapter (`review/h-adapter-*`, synth): a player that left and re-entered the tree went silent for good, and
   a join timeout could leave two fill threads; now symmetric, checked live (A/B in the playground smoke).
2. "Your own music" API (`review/h-api-*`, synth): `ForScores`/`PlayScore`/`StopScore`, `NoteShape`; written pieces
   now follow the layer sliders. `RenderSketch` is rebuilt on `PlayScore`, byte-identical (golden).
3. Platform (`review/h-platform-*`): the boundary test is now a whole-file scan of every compiled source with
   planted-violation proof; the reader obeys capabilities; a missing or stale adapter stops cleanly.
4. Test instrument (`review/h-instrument-*`, plus `1eb38b4`): the held-key restore and the listing wait. Probe code
   only; the product was not at fault in any of the failures.
5. `tools/update-synth.sh` (`review/h-update-*`): atomic swap, published-commit check.
Skip: `review/h-snapshot-*` (generated by the script) and the docs-only commits.

**Did the example expose coupling?** No dependency coupling: the Canon uses only `FileScape.Synth`,
`.Scores` and `.Theory`, enforced by tests, and none of the bundled compositions. It exposed API gaps (now
documented, two fixed): offline renders take no mixer settings, expression is fixed per note, the master volume only
cuts, voice stealing is silent, and the part-to-layer map was undocumented. The public score and cue names still carry
FileScape's place names (a naming coupling, documented; a decision below).

**Decisions for you before publication** (details in the synth's `docs/publication.md`):
1. Listen: the Canon (`--play`), the mixer on a written piece in the playground, the extraction's before/after WAVs.
2. Keep the synth history as it is (recommended) or rewrite out the private folder path (an identifying name, not a
   credential; already public via FileScape; a rewrite breaks every later commit ID FileScape cites).
3. Rename `MusicIdentity` members and FileScape-named cues before 1.0, or keep them.
4. The Canon's edition check (a named public-domain edition and bar numbers).
5. CI on the synth repository (uses Actions minutes while private), then visibility, a `v0.4.0` tag and release, and a
   NuGet package; FileScape then moves from the vendored snapshot to a `PackageReference`.

## Log (newest last)

- 2026-11-30: final full run, T5 fixed and rerun; docs; final stage and route; pushes; review pointers verified.
- 2026-11-30: synth 0.4.0 + example + follow-ups pushed (`089e98c`); platform fixes merged (`868d8a8`) with follow-ups;
  snapshot updated through the script; targeted integration, console probe, broken-adapter runs, playground smoke.

- 2026-11-30: review done (22 findings); test failures T1–T4 diagnosed from the logs of full-20261130-004404, journeys-20261130-011105 and journeys-20261130-004119.
- 2026-11-30: brief recorded; pointers `review/hardening-before` created in both repositories.
