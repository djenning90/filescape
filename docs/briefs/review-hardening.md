# Independent review and hardening of the synth extraction and platform layer

Status: assigned 2026-11-30 by David (agreed with Codex). This is the brief as received, with the addendum. The
living handoff (checklist, findings, evidence, review ranges) is [its checklist](review-hardening-checklist.md).

## Assignment (as received)

Undertake an independent review and hardening pass on the recent FileScape synth extraction and platform-layer
refactors. Carry it through investigation, review, corrections, verification, documentation and delivery. The goal
is to establish that the new boundaries hold, demonstrate that the synth is useful independently, resolve outstanding
test failures, and prepare the synth for eventual public release. Reduce the amount of code David must personally
inspect by producing focused evidence and a concise review guide.

1. **Independent review of both refactors.** Fresh reviewer agents inspect the synth library, compositions, Godot
   playback adapter, playground, CLI, FileScape mapping, pinned dependency/update process; the platform interfaces,
   Windows implementations, composition point, capability reporting and remaining OS assumptions; initialization,
   threading, synchronization, audio-path allocations, resource ownership, disposal, shutdown, failure recovery,
   reproducibility; whether tests enforce useful boundaries or merely recognize names; whether docs distinguish tested
   behaviour from assumptions. Every finding names a concrete issue, its consequence and evidence; findings are
   separated into defects, architectural risks, documentation gaps and optional improvements. The implementer assesses
   findings, fixes substantiated problems and explains disagreement. No manufactured findings, no cosmetic rewrites.
2. **Resolve the outstanding test failures:** the parallel-journey focus interference (planets-ui1.0,
   planets-overview-sample) and project-ui1.0 "P again unpins it" (not assumed to share a cause). Classify each as an
   instrument defect, product defect or unresolved; focused reproductions and regression checks; fix established
   causes; coordinate native-input checks if they cannot run concurrently, keeping independent work parallel. No
   weakened assertions, silent skips, or repeated passes as proof.
3. **Demonstrate the synth as an outside developer:** a small independent host/example with no dependency on
   FileScape, its world model, Godot or FileScape's compositions; defines a passage, chooses/configures sounds,
   schedules notes, renders a WAV, offers a straightforward way to hear it (an installed OS player is fine), builds
   and runs from documented commands in a clean checkout. Evaluate the real API; if it cannot express this cleanly,
   add a proportionate reusable interface. Preserve FileScape's sound. Document engine vs musical scheduling vs the
   bundled example compositions.
   - **Addendum (existing music welcome):** the example may perform an existing piece (David suggested the direction
     of Tiësto's "Adagio for Strings": expressive strings, electronic instrumentation, a pulse, a dramatic build). For
     committed examples choose music whose composition and particular transcription permit redistribution (a verified
     public-domain classical piece); no commercial recording; synthesized instruments; credit the composition and
     document the source and redistribution basis of any musical data. Demonstrate notes, timing, instrumentation and
     expressive controls through a reusable interface. A short recognizable passage suffices; no MIDI importer.
4. **Verify reproducibility and integration:** clean-checkout builds of both repositories; FileScape builds without
   a sibling synth checkout or credentials; exercise the snapshot update in an isolated checkout (revision and version
   recorded accurately; the manifest detects modified or missing content; the intended files are selected with
   licence/provenance; a failed update leaves the working checkout untouched; one authoritative synth
   implementation). Check audio continuity, init/disposal, capture/shutdown, shell actions, capability behaviour after
   corrections. Preserve Windows; no native Linux/macOS port claims. Fast tests in development, targeted integration
   checks, one final broad regression; reruns only when warranted, with timings and reasons. Listen to representative
   audio and look at visual results.
5. **Prepare the synth for public review:** README, examples, playground instructions, API docs, contributing, MIT,
   attribution, provenance. Audit all refs intended for publication for credentials, personal contact information,
   private content, machine-specific assumptions and historical references; locate and assess the private-project
   folder reference (an identifying name vs a credential or private file); recommend the smallest justified cleanup;
   no history rewrite without approval; do not copy sensitive content into public FileScape docs. A public-facing
   introduction and a concrete publication checklist; no promises of unsupported features or unverified platforms.
   Keep the repository private; no packages, releases, tags or visibility changes.
6. **Delivery and human review:** commit and push verified work to both repositories; preserve open applications and
   running builds; stage and verify the corrected FileScape and playground executables where their code changed
   (not for docs-only changes); exact paths and build IDs. Durable handoff documents. For Rider: exact before/after
   commits and named local review branch pointers per meaningful change, each verified against its documented
   endpoint; keep the previous pointers; separate substantive, mechanical and documentation changes. Finish with a
   concise human review guide (findings; fixed / rejected / unresolved; coupling exposed by the example; evidence and
   limits; commits and ranges; commands and paths; the decisions David must make before publication).
