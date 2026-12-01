# Expression milestone: complete-assignment acceptance review

Recorded at David's request, 2026-12-01. Read with
[synth-expression-visualization-portability.md](synth-expression-visualization-portability.md).
This document preserves the subsequent musical-range/instrument/documentation addendum and the requirement to
check that the full assignment was completed when Claude returns. It is not an implementation or acceptance claim.

## Review rule

Do not infer completion from the report's headline, large test counts, or the existence of a playable build.
Reconcile the original brief, its addendum below, David's feedback, the implementation, and evidence. Use one row
per requirement with source, commit/file, verification, limitations, and disposition. Distinguish demonstrated,
implemented but unverified, partial, deferred, and blocked. Keep every unfinished request visible and explain any
scope substitution. Report work awaiting David explicitly. Inspect substantive source and representative artifacts;
do not require David to perform exhaustive diff review himself. Request focused corrections for omissions rather
than repeatedly rerunning whole suites. A technically correct result does not establish subjective sound quality.

## Full assignment coverage

- Diagnose muted attacks rather than assume ADSR is absent; expose coherent amplitude ADSR and useful override rules.
- Graph the envelope and audition notes/chords; preserve short/overlapping note, pedal, seek and stop behavior.
- Improve instrument voicing with isolated dry sounds and imported-music before/after examples; disclose listening limits.
- Deliver synchronized notes, durations, track colours, bar/beat lines, playhead, highlighting, zoom/pan/follow.
- Keep visual timing correct under tempo maps, live speed changes, pause and seek, without changing performance timing.
- Keep dense/long pieces responsive; work without the optional FileScape bank. Describe adaptive-music coverage honestly.
- Treat staff notation as optional investigation, not a delivered feature merely because a piano roll exists.
- Deliver one independently copyable engine folder including build configuration, source, license/notices and instructions.
- Prove copy-out builds and renders from an unrelated host outside both repos, including beneath foreign build configuration.
- Keep MIDI/networking/Godot/player/repertoire optional; do not maintain a duplicate export implementation.
- Integrate selected intentional audible improvements into FileScape; do not stop at player controls.
- Separate structural equivalence from audible changes, preserve old comparisons, explain changed golden baselines.
- Preserve themes, cues, adaptive behavior, audio continuity, user settings and running instances.
- Update pinned dependency, clean-checkout checks, code/API docs, runnable Windows builds and Rider before/after refs.
- Push verified milestones in both repos; verify remote IDs and expose uncommitted/unpushed work.
- Prepare publication documentation while leaving visibility, release/tag/package publishing for explicit approval.

## Addendum: musical range and constraints

Investigate whether sixteenth-note units are only a SketchWriter convenience or an actual restriction. Support
thirty-second notes, tuplets, dotted notes, simultaneous parts and expressive off-grid timing through a clear public API.
Do not impose a thirty-second-note floor: duration depends on tempo. Distinguish scheduling precision from instrument
attack time. Verify fast passages and audible articulation, not only parsing/acceptance.

Audit polyphony/stealing, tracks/channels, density, pitch/sample-rate ranges, long pieces, tempo extremes and import
bounds. Remove accidental limits; justify, document and expose necessary ones, with useful configuration where suitable.

## Addendum: instrument coverage and mapping

Provide differentiated violin, viola, cello and double-bass treatments with suitable registers, transients, envelopes,
filtering and expressive response; useful ensemble/articulation choices where practical. Respect source limitations:
generic MIDI strings do not reliably identify an orchestral section. Make register-based inference explicit and overridable.

Provide a coherent electronic selection: bass/sub, plucks, pads, leads and percussion appropriate to techno/trance and
related music. Prefer convincing distinct instruments over superficial preset count. Preserve existing sounds as choices.
Improve mapping alongside instruments; keep mapping separate, explain approximations, preserve program/control changes,
and allow audition and overrides. Do not claim complete General MIDI fidelity or sampled-orchestra realism without evidence.

Deliver an instrument catalogue with uses/ranges, isolated demonstrations including dry attacks, contrasting existing
MIDI before/after renders, and evidence of distinctness/balance in a mix. Keep FileScape's prior presets as compatibility
baselines and adopt new sounds deliberately.

## Addendum: developer-first README and guides

An inviting practical README must explain the engine and its limits, synthesis versus scheduling/instruments/import/
adapters/banks, quick start, independent copy-out, supplied notes, ADSR, MIDI mapping, player/visualization, CLI/WAV tools,
Godot integration and tested environments. Include verified small examples and link detailed API/architecture/catalogue
material. Explain timing, polyphony, threading/buffer ownership, real-time constraints and dependency boundaries.
Provide practical tips for strings/electronic sounds, short notes, dynamics and headroom. Make the player and FileScape
music clearly optional. Do not require knowledge of FileScape history to adopt the synth.

## When Claude reports back

Start with a concise gap summary and a complete traceability table. Separate engineering follow-ups from David's
listening/taste/publication choices. Resolve contradictory status claims and verify review refs against actual commits.
Keep unresolved work in the durable handoff and the next prompt, rather than losing it between iterations.
