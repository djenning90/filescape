# Plan: expressive instruments, visible music and a copy-out engine (synth 0.6)

Plan for [the brief](synth-expression-visualization-portability.md) and its addendum (musical range, instrument coverage
and developer documentation), 2026-12-01. Start points: FileScape `51da3b6`; synth `2872d0a`, pinned in FileScape at
`7355b42` (Rider: `review/expr-before` in both repositories). The delivery checklist with evidence will be
`synth-expression-visualization-portability-checklist.md`.

## What the investigation found (source reading, not listening)

- **Envelopes exist.** Every voice has a linear attack and exponential (T60) decay and release towards a sustain level.
  The public per-note `NoteShape` exposes only attack, release, brightness and reverb send. No per-instrument or per-track
  override exists.
- **Likely causes of the muted attacks** are ranked in the investigation. None of them is confirmed by ear.
  - The held instruments that General MIDI strings and pads map to have slow linear attacks: StringPad 0.35 s, Pad
    0.25 s, AuroraPad 0.9 s; horn, violins and cello 70–100 ms. Notes are let go before the attack ends: at 120 BPM a
    sixteenth reaches −10.5 dB on StringPad.
  - The saw sections use dark static filters. The horn's filter starts at 380 Hz and opens over 0.35 s.
  - Velocity is squared, and on some instruments the squared value also drives brightness.
  - High reverb sends and long releases mask the next onset.
- **The sixteenth is a convenience unit, not a resolution limit.** Fractional sixteenths and absolute seconds already
  express 32nds, tuplets and off-grid timing. Note starts are sample-accurate and releases are accurate to 16 frames.
- **Real limits found:**
  - The score writer is 4/4 only, and the engine sequence carries no meter.
  - Validation is inconsistent.
  - WAV headers overflow silently above about 3.4 h.
  - Long offline renders are limited by one array.
  - A minimum hold of 40 ms and a 20 ms articulation gap apply, unnamed.
- **No audible clock exists.** The position is the render cursor, ahead of the speakers by the queue (50–200 ms) plus
  device latency.
- **Copying the engine folder alone fails.** It relies on the root `Directory.Build.props` (implicit usings, nullable,
  version). Even with that file, a host's `Directory.Build.targets`, central package management, `.editorconfig` or
  `global.json` still reach in. All four cases were demonstrated.
- **One table voices all three uses.** `LeadSpec` voices FileScape's generated worlds, every written score and part of
  the MIDI import, so one edit changes them all. The always-on abyss hash pins the hazard lead.

## Requirements

| ID | Requirement (acceptance) |
|---|---|
| ART-1 | Public ADSR: `NoteShape` gains decay and sustain; attack, decay and release times are documented with their units, curves, minimums and maximums; values are validated. |
| ART-2 | Per-instrument and per-track overrides. Precedence, field by field, from lowest to highest: preset, instrument override, the note's own shape, the track override. |
| ART-3 | Struck and held instruments are distinguished. Struck voices ignore sustain and release overrides, and transient layers keep their own envelopes. |
| ART-4 | Lifecycle is tested for note-off during attack or decay, short, repeated and overlapping notes, zero and 60 s times, pause, seek and instrument change: no clicks, no stuck notes, bounded tails, no allocation during render. |
| ART-5 | Audition API: `PlayNote` and `PlayChord`. |
| ART-6 | Player: an envelope graph with A/D/S/R controls, reset, and immediate note, chord and short-note audition. |
| ART-7 | Expressive voicing improves the held, bowed, blown and brass instruments where the evidence points: onsets, velocity-dependent brightness, filters and masking tails. Classic stays the bit-identical default. |
| ART-8 | Evidence: isolated dry notes and real-MIDI comparisons, before and after, with metrics labelled as metrics. No claim of realism without listening. |
| VIS-1 | The player has a piano roll showing pitches, durations, track colours, velocity and muted or solo state. |
| VIS-2 | Bar and beat lines come from the source tempo and meter. A missing meter is shown as "4/4 assumed"; SMPTE files show "no beat grid". |
| VIS-3 | The playhead follows the audible clock (queue and latency) through seek, pause, tempo-map changes and live tempo. |
| VIS-4 | Zoom, pan, follow and fit work, and long or dense pieces stay responsive (virtualised drawing, no audio-thread work). |
| VIS-5 | The roll works without the bank. Adaptive music shows the notes actually scheduled (a note tap), or its limitation is labelled. |
| VIS-6 | Staff notation is investigated only after the rest; it is not claimed as delivered. |
| PORT-1 | `src/FileScape.Synth` is self-contained: its own build settings, guards against a host's targets, packages and editorconfig, LICENSE, notices and README. |
| PORT-2 | Copy-out acceptance script: copy to a fresh directory, build it, a tiny console host renders supplied note data to a valid WAV, contract checks pass, and the build also works beneath a hostile host configuration. Proves no player, bank or repository-root file is needed. |
| PORT-3 | MIDI import, the Godot adapter, the player and the bank stay optional modules, and the guide explains how to add each. |
| PORT-4 | FileScape's vendoring still works (pin update, snapshot test, build without a sibling checkout). |
| LIM-1 | Timing is audited. Public note-value helpers cover 32nds, dotted notes and tuplets. Meter support is added to the writer and the sequence. |
| LIM-2 | Limits are documented, with any accidental ones removed or made observable: polyphony and stealing, lanes, event density, pitch and sample-rate ranges, piece length, tempo extremes, import bounds. |
| LIM-3 | A demonstration of fast passages, 32nds, tuplets, dense chords and mixed lengths, with timing and re-articulation checked. |
| INST-1 | Differentiated violin, viola, cello and double bass, plus ensemble, pizzicato and tremolo, are added. |
| INST-2 | A coherent electronic set is added: sub bass, acid bass, reese bass, pluck, trance lead, pad, and techno kick, clap and hats. |
| INST-3 | The General MIDI mapping has an Expanded edition using the new instruments, with Classic kept. Explicit programs are respected. Inferring a strings section from register is visible, reported and overridable. |
| INST-4 | An instrument catalogue (API and doc, checked by a test). Instruments stay distinct and balanced in a mix. |
| DOC-1 | A developer-first README and guides: getting started, envelopes, instruments, timing and limits, MIDI import, adopting the engine, the player. Snippets are verified. |
| FSND-1 | FileScape takes the new synth through the pinned update. The golden file and baseline are identical at the synth default. |
| FSND-2 | The game opts into Expressive voicing through a reversible preference, so FileScape sounds better. New golden scenarios are appended; old lines stay. The hazard character is kept, and DECKS-3 is not introduced. |
| FSND-3 | In-game before/after recordings of gentle, rhythmic and tense contexts and the bell, launch and landing cues, with build IDs. |
| DEL-1 | Independent review of substantial changes; findings fixed. |
| DEL-2 | Clean checkouts of both repositories. Staged player and FileScape builds. Pushed, with local and remote IDs matched. Rider ranges. A checklist. |

## Slices (synth repository unless stated)

1. **Scaffold** (`9fd3924`): `InstrumentVoicing` and the catalogue types.
2. **Wave 1, in parallel worktrees:**
   - ENV: envelopes, overrides and audition.
   - CLOCK: frame-to-source history, note tap, meter, timing helpers and limits.
   - PORT: the copy-out folder.
   - INST: Expressive voicing and the new instruments.
3. **Wave 2:**
   - MAP: the General MIDI Expanded edition.
   - PLAYER: piano roll, Sound tab, tracks.
   - DOC: README and guides.
4. **Review:** independent reviewers, then fixes.
5. **FSND, in FileScape:** pin update, then the voicing preference, golden additions, in-game recordings, staging and journeys.
6. **Final:** integrated regression, clean clones, push, checklist.

**David's direction (2026-12-01):** the synth has no library users yet and is still its first edition, so no backward
compatibility is needed and every capability is enabled by default until he says otherwise. The improved voicing, the
Expanded mapping and string inference are therefore the defaults (library, tools, player and FileScape). The flip is one
separate, explained commit after the golden-identical refactors; Classic remains selectable as the recorded comparison.

Each structural slice must leave the golden file and baseline byte-identical. Audible changes are opt-in, separate
commits, with before/after evidence in `%LOCALAPPDATA%\FileScape\evidence\2026-12-01-expression\`.
