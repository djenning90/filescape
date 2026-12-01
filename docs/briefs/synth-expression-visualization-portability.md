# Expressive sound, live music visualization, and a take-away engine

Ready to assign, 2026-12-01. Continue from the delivered 0.5 MIDI player and optional FileScape repertoire.

## Mission

Deliver more convincing performances of existing music, a player that makes the notes and their articulation visible,
a reusable engine that an outside developer can take by copying a self-contained folder, and deliberate audible
improvements integrated into FileScape. David welcomes substantial autonomous work, but completion must be evidenced.

Read both repositories' instructions, current architecture, import/hardening checklists, FileScape's long-term direction
and latest playtest feedback. This is implementation work, not just research. Preserve the successful MIDI catalogue,
imports, metadata, track controls, tempo fixes, optional bank, and the traveller/world experience.

## 1. Diagnose articulation and expose useful envelopes

David hears convincing dynamics but muted or indistinct attacks, with sustain/release more apparent. The engine already
has ADSR parameters internally: investigate instrument voicing, routing, filters, short notes, velocity and the imported
performance before concluding an envelope stage is missing. Do not blindly sharpen every instrument's attack.

Expose a coherent public amplitude-envelope model with attack, decay, sustain level, and release, appropriate units,
validation, defaults, and documented curve/time semantics. Make per-instrument and per-track overrides usable without
editing engine internals; preserve per-note expression and define override precedence. Show the envelope visually and
provide immediate note/chord audition so developers can hear what each parameter does. Keep presets musical and resettable.

Handle note-off during attack/decay, short/repeated/overlapping notes, zero/long times, sustain pedal, pause/seek, and
instrument changes without clicks, stuck notes, unbounded tails or extra audio-thread allocation. Explain treatment of
struck/percussive versus held instruments. Do not claim that ADSR alone makes an orchestra realistic; address timbre,
transients, filtering and velocity response where evidence shows the biggest weaknesses. Existing filter-envelope
controls may be exposed where useful; no wholesale modular-synth rewrite is required.

Use a small set of licensed existing MIDI passages and isolated dry instruments for diagnosis and comparisons. Preserve
the original imported musical content. Do not compose another imitation or rewrite a piece to hide synthesis defects.
Deliver genuinely improved instrument presets/treatment with clear before/after listening clips and evidence. If you
cannot hear audio, state that clearly; level/spectrum metrics and review agents are not substitutes for listening.

## 2. See the notes and bars as they play

Implement an attractive, readable, synchronized piano-roll/music view in the player: visible pitches and durations,
track/instrument colours, bar/beat lines from the source meter/tempo maps, a moving playhead, current-note highlights,
and useful zoom/pan/follow controls. Let users distinguish muted/solo tracks, velocity/dynamics, and released/sustained
notes where supported. Use the audible playback clock, accounting for queued output, rather than UI wall time alone.

Keep synchronization through pause/resume, seeks, source tempo changes and live speed changes. Retain notes in their
musical context; show when meter metadata is missing and a default is used. Do not permanently quantize the performance
for display. Virtualize dense/long pieces so drawing does not stall sound or allocate excessively on the audio thread.
The display must work with user MIDI and supplied scores without the FileScape bank. For generative/adaptive music,
show actual scheduled notes where practical or label the limitation; do not fabricate a prerecorded score.

David also likes conventional sheet-music notation. Investigate it as a separately scoped enhancement or prototype
if the substantive work is complete; explain MIDI's missing spelling/voice/notation information. A polished piano roll
with bars is the required first result, not a claim that staff notation has been delivered.

## 3. Copy-out engine with all required project material

The engine must be easy to take from this repo and use without the player or the FileScape repertoire. Choose and
document one clearly named self-contained source folder. Copying it to an unrelated directory must provide its project,
all required source/build configuration, license/notices, minimal API instructions, and the dependencies needed to build.
The installed supported .NET SDK/runtime is an explicit prerequisite, not something to copy into source control.

Today the engine project inherits root Directory.Build.props. Eliminate hidden dependence on parent props/targets,
solution files, shared version files, generators, sibling projects, Godot, test projects, bank assets, private NuGet feeds,
or developer-machine paths. Use a simple structure rather than a packaging framework. Keep the .NET-only/no-external-
runtime-dependency engine where practical. If a dependency is necessary, include its source where permitted or provide
an explicit reproducible dependency manifest and restore instructions; do not describe that as an offline-contained
folder unless the offline test proves it.

Keep MIDI import, download/networking, Godot playback, and the player as optional adapters/modules with clear dependency
direction. The standalone engine can perform supplied notes/scores and write WAV without those modules. Show how to add
MIDI import and Godot playback separately; the player remains a useful example host, not a required engine dependency.
Do not maintain a second hand-copied implementation of the engine in a separate export folder.

Acceptance: copy the documented folder into a fresh directory outside both repos, build it there, reference it from a
minimal unrelated console host, render externally supplied musical data to a valid WAV, and run engine contract tests
without any sibling source or bank. Also test from beneath a deliberately different host's build configuration to expose
implicit assumptions. Make sure removal of the player/bank does not break it. Record the exact commands and prerequisites.

## 4. Bring selected sound improvements back into FileScape

Separate engine/API refactors from intentional audible changes. Keep reference checks proving that structural changes
alone preserve the established sound. Then integrate selected improvements from the listening comparisons as a distinct
reviewable change through the pinned snapshot workflow and explicit optional music bank.

The outcome must include improved sound/music in the game, not only new controls in a separate app. Preserve the themes,
arrangements, beat-aligned cues, reactive music, volume/mute, hazard character, and audio continuity through launches,
window moves/resizes and shutdown. Do not replace the compositions. Use reversible presets/settings if useful, avoiding
unexplained global gain increases or making all attacks percussive. Include gentle, rhythmic and tense contexts, plus the
bell/launch/landing cues. If changing expected golden output, explain each intentional change and retain the old comparison;
never update baselines merely to silence a failed test. The dormant hazard-drone change remains a separate listening
choice; do not quietly introduce it as part of the refactor.

Provide short in-game before/after audio and exact build IDs. Distinguish implemented technical changes from David's
subjective acceptance of improved sound.

## 5. Verification, publication readiness, and delivery

Use unit/contract tests for envelopes, note lifetime, overrides, timing/synchronization, dependency boundaries, and copy-
out operation. Regress relevant tempo, MIDI/controller, seek and optional-bank behavior. Use targeted desktop/audio
checks and an appropriate final integrated regression run, not a repeated full-suite loop. Record costs and rerun reasons.
Have independent reviewers inspect substantial API/lifecycle/build changes and correct substantiated findings.

Update documentation with public API examples, the engine take-away path, actual envelope semantics, formats/modules,
known limitations, and a concise getting-started path for someone who begins with the player and then adopts the engine.
Prepare the private synth repository for eventual public launch: reconcile existing publication notes, improve the README
and examples, and report concrete remaining decisions. Do not change visibility or publish packages/tags/releases.

David emphasizes getting all completed code safely to GitHub. Commit and push finished, appropriately verified work to
both existing repositories. Verify local and remote commit IDs match and report any uncommitted/unpushed work explicitly;
do not hide blockers behind a completion claim or commit unrelated/private user files. Keep the synth private until
David explicitly approves publication. Preserve exact before/after Rider review pointers and prior review branches.

Verify clean checkouts. Stage runnable updated Windows player and FileScape builds, preserve open instances/settings,
and provide exact commands/paths and build IDs. Update durable handoff documents throughout work and report every
requirement as demonstrated, implemented but unverified, deferred, or blocked. Identify anything awaiting David prominently.

Deliver a useful finished slice across both products: expressive instruments, visible music, an independently usable
engine folder, and deliberate FileScape sound improvements. Continue through integration and delivery autonomously.
