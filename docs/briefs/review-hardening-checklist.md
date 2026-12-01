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
| SR-1 | synth adapter | defect, medium | SynthPlayer silent after leaving and re-entering the tree; a join timeout can leave two fill threads | fix | |
| SR-2 | synth adapter | defect, low | diagnostic counters reset/read outside the lock; DiagnosticsJson can throw | fix | |
| SR-3 | synth adapter | defect, low | a host's Mute(true) is undone by SetMuted/SetActive | fix | |
| SR-4 | synth adapter | risk, low | no exception guard on the audio thread (a throw ends the process) | fix | |
| SR-5 | synth adapter | optional, low | first SetExperience runs a ≈65 ms static initializer under the audio lock | fix (warm up outside the lock) | |
| SA-1 | synth API | defect, medium | layer levels do nothing on written pieces (starter themes, experience pieces); docs say otherwise | fix | |
| SA-2 | synth tests | risk, low | ArchitectureTests read csproj text; miss props/targets packages, System.* packages, reflection loads | fix | |
| SA-3 | synth API | risk, medium | outside notes only offline, whole buffer, velocity and pan only | fix (score playback on a live synth, per-note expression) | |
| SA-4 | synth API | defect, low | public SketchScore accepts unsorted notes; RenderSketch plays them late | fix | |
| SA-5 | synth docs | doc gap, low | playground presented as running on Linux/macOS (never run there) | fix | |
| SA-6 | synth docs | doc gap, low | CONTRIBUTING/CREDITS forbid quoting music; no place to credit a public-domain piece | fix | |
| SI-1 | update-synth.sh | defect, low | a non-default upstream branch fails with a bare git error | fix | |
| SI-2 | AD-102 | doc gap, low | public score/cue names keep FileScape's place names (pinned ordinals); unstated | fix (document) | |
| SI-3 | update-synth.sh | risk, low | a local clone's unpublished commit is recorded under the GitHub URL | fix | |
| SI-4 | update-synth.sh | optional, low | PROVENANCE licence row is fixed text | fix | |
| PD-1 | PlatformBoundaryTests | risk, medium | line regex misses multi-line/aliased/generated interop, extern, launches without .exe, OS branches, linked sources, bin*/obj* folders | fix | |
| PD-2 | reader | defect, medium | reader's Open and web links ignore capabilities; Unsupported drawn as a red failure after a Windows question | fix | |
| PD-3 | recorder | doc gap, low | porting.md says every shell's capabilities match its results; the recorder records regardless (by design) | docs only: the recorder's behaviour is deliberate (class header) | |
| PD-4 | adapter | risk, low | Windows-only marker test misses some declarations | fix (assembly-level attribute, checked from metadata) | |
| PD-5 | docs | doc gap, low | phase-1 statements left in porting.md and comments | fix | |
| PD-6 | capabilities | optional, low | reveal tooltip ignores RevealSelectsItem; hub Open passes a Windows shell: name to any adapter | fix | |
| PL-1 | adapter | risk, low | Open/Start under a job use COM before CoInitializeEx(STA) | fix | |
| PL-2 | composition | risk, low | adapter load failure escapes _Ready; no portable fallback | fix | |
| T1 | instrument | instrument defect | planets-ui1.0 walk 5.4 m: held W re-pressed on the focus notification, before Windows' deferred release | fixed: restore dropped action state each frame | |
| T2 | instrument | instrument defect | planets-ui1.0 (full run) +10.97 m: probe kept the Veiled pre-listing composition (12 m) while the walker was on the listed 22.9 m world | fixed: wait for ShowsOwnListing, checked | |
| T3 | instrument | instrument defect | project-ui1.0 "P again unpins it": the notification re-press of a tap was a second keystroke | fixed: no event on restore; regression checks | |
| T4 | instrument | instrument defect | planets-overview-sample name click: the first click sampled a name still moving (layout 93→94 bodies) | fixed: wait for the name to stand still | |

## Log (newest last)

- 2026-11-30: review done (22 findings); test failures T1–T4 diagnosed from the logs of full-20261130-004404, journeys-20261130-011105 and journeys-20261130-004119.
- 2026-11-30: brief recorded; pointers `review/hardening-before` created in both repositories.
