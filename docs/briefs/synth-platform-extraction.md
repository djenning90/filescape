# Screenshot finishing pass, standalone synth, and platform preparation

Status: ready to assign, 2026-11-29. This is a compound autonomous implementation brief, not a completion report.

## Mission and authority

Complete three coordinated milestones: finish screenshot/controls polish; extract the synthesizer into an independent,
usable project and integrate it back into FileScape; investigate and implement a platform layer that makes native Linux
and macOS ports approachable. David welcomes a substantial workload and will be away for several hours. Own design,
implementation, verification, documentation, integration, and delivery; proceed beyond an audit or scaffold.

Read CLAUDE.md, docs/development-methodology.md, docs/long-term-direction.md, docs/playtest-feedback.md,
docs/code-documentation.md, and the relevant architecture, requirements, decisions, and latest status. Codex authored
the roadmap/brief/feedback and GitHub documentation commits; those are intentional collaborator changes.

Use separate commits and a request-to-evidence checklist. Commit and push finished, verified milestones to the existing
origin. Use the cleaned public history and configured noreply identity; never merge the private history archive into it.
Create a separate private repository under djenning90 for the synth, with the provisional name filescape-synth (choose
a clearly reported available variant if occupied), and push its completed work. Keep David Jennings's MIT copyright
and attribution. Do not change public visibility, publish release tags/releases or packages to a public registry, delete
repositories, or rewrite FileScape's published history. Preserve open applications, user settings, and unrelated work.

## Milestone A — close screenshot and controls feedback

David's quick manual check passed file saving, pasting into Paint, and capturing during an interplanetary transfer.
Preserve that success. Finish these focused items:

- Replace the tiny ambiguous camera emoji with a recognizable appropriately sized icon. Choose its placement based
  on toolbar readability and fit; a right-corner location is an option, not a fixed demand. Make its tooltip legible.
- Let the user bring back the same compact startup controls strip on demand through a discoverable Help action and
  dismiss it again. Full Help and the Key/colour legend are different features. Apply this consistently across relevant
  views, keep current controls accurate, respect input ownership, and hide it in clean captures. A persistent pin is optional.
- Hide floating informational labels such as Documents / counts in clean captures. Preserve actual scene objects and
  physical signs. This is Codex's proposed clarification of clean scenic capture; explain the policy and keep it consistent.
- Resolve the known four-capture 4K burst versus two-second shutdown-drain mismatch. Preserve the accepted captures
  in that real scenario and normal application exit. Measure faster PNG compression if useful; do not solve it by an
  indefinite blocking wait or claim unfinished files are saved. Handle stalled/failing I/O with bounded, truthful recovery.
- Demonstrate default destination resolution in a real run, file access through the actual Show in folder action, District
  capture, and the revised clipboard cleanup. Use owned clipboard test data and restore the prior contents without logging
  private content. Do not rerun the whole desktop suite for these few checks.

Update the original screenshot checklist with the new evidence and any remaining limits.

## Milestone B — an independent, usable synth project

The synth currently lives in FileScape.Core/Audio, with Godot playback in SkyAudio. Audit the actual dependencies,
then extract cleanly rather than copying the entire Core library. Preserve relevant development history where practical
in the separate repository, deriving it only from FileScape's cleaned history. Record extraction provenance.

Establish understandable boundaries among:

- Engine-independent synthesis, instruments, voices, envelopes, mixing/effects, musical scheduling, and output buffers.
- Authored scores, themes, modes, arrangements, and expressive transitions/cues.
- Host playback adapters, including the existing Godot integration and offline rendering.
- FileScape's translation from folder/world/gameplay meaning into musical intent.

The reusable synth must not depend on FileScape.Core, filesystem nodes, planet/world types, or Godot. Move game-specific
mapping to FileScape and keep generic music concepts in the library. Decide where the existing compositions belong so
both the standalone demo and FileScape can use them without accidental duplication. Avoid a large speculative framework.
Use the existing language/runtime unless a demonstrated requirement warrants another choice.

Preserve the music David likes, the instruments and arrangements, musical modes and melodies, reactive cues, beat-aligned
transitions, volume/mute behavior, and the fixes that stopped audio glitches during startup/window operations. Separate
creative additions from the extraction baseline. Maintain useful diagnostics and keep real-time rendering free of disk/UI work.

Deliver a standalone musical playground that can be run independently of FileScape. Include play/stop, composition/arrangement
and mode selection, tempo and useful instrument/effect controls, a few interactive cues/transitions, and WAV export. It should
be enjoyable and understandable, with clear startup instructions and sensible defaults. Choose a suitable demo host; using Godot
for its UI is acceptable while the library stays independent. Include a simple command-line offline render example as well.
Existing musical content is sufficient; a new composition catalogue is not a prerequisite.

Integrate FileScape with the extracted library through a pinned, reproducible version. No sibling checkout assumptions,
uncommitted DLLs, absolute local paths, or private credentials in the normal public FileScape build. While the new repo is private,
a documented versioned source/package snapshot is an acceptable bridge: upstream remains authoritative, updates are explicit,
and there are no two independently maintained synth implementations. Explain how this changes when public distribution is approved.

A clean checkout of the synth must build, test, run the playground, and render a WAV without FileScape installed. A clean FileScape
checkout must still build and use it. Provide both repository commit IDs, version/dependency provenance, examples, README, MIT
license/credits, architecture/API notes, and contribution guidance. Do not stop at a library scaffold without integration and a demo.

## Milestone C — platform layer and a concrete path for community ports

Investigate actual portability first. Then implement the appropriate boundaries and migrate current Windows behavior behind them.
Do not implement or claim complete Linux/macOS desktop ports in this assignment.

Audit OS assumptions in shell/file opening and reveal, process/terminal/editor launch, clipboard, screenshot/user-data directories,
volume/mount and WSL discovery, path identity/case sensitivity, link/reparse behavior, permissions, hidden/cloud files, thumbnails,
native dialogs/window integration, and build/export/test tooling. Include direct interop and external executables, not just obvious
Windows class names. Distinguish OS-specific concerns from Godot integration and engine-independent product policy.

Reuse existing contracts where suitable. Introduce small meaningful service interfaces with a clear application composition point,
Windows implementations, and explicit capability/result semantics. Keep portable code buildable/testable without invoking or loading
Windows-only APIs. Preserve native filesystem semantics rather than forcing Windows rules onto every platform. Prefer engine or .NET
portable services when they already meet the requirement; not every system call needs a new interface. Avoid one huge platform object,
OS checks scattered throughout gameplay, and a generalized plugin framework.

Preserve existing Windows/WSL navigation, shell actions, image previews, audio, capture, launch/exit behavior, and file safety. Unsupported
capabilities must be reported deliberately and understandably. Fakes establish contracts, not proof of a working OS implementation.

Deliver a portability assessment and contributor porting guide: actual boundaries, implemented refactors, capability matrix, concrete
Linux/macOS adapters and build work remaining, known semantic differences, validation steps, and where a new contributor should begin.
Demonstrate the portable projects building/testing on available Windows and Linux/WSL hosts; identify exactly which environment was
used. Linux tests under WSL do not establish a native Linux GUI port. Do not claim macOS validation without a macOS host.

Coordinate the two refactors: define their ownership boundaries before parallel work, avoid conflicting edits to audio/playback/platform
services, and integrate after each usable slice. Existing Planets visuals and gameplay are the regression baseline.

## Verification, delivery, and completeness

Before refactoring, capture representative deterministic audio baselines and relevant behavior checks. Preserve exact samples where
meaningful and deterministic; explain any changes and justify comparisons rather than relaxing assertions until they pass. Exercise
musical cues/transitions and the Godot playback adapter as well as steady-state sound. Check responsiveness and window-operation audio.

Prefer fast unit/contract/architecture tests for policies and dependency boundaries. Use regression cases for discovered defects. Run
focused tests during each milestone, one appropriate final integrated broad regression run, and a small targeted real-input playthrough.
Repeat only affected checks after a change; do not spend the session looping through identical full integration suites. Report test/build/
desktop timings and reasons for reruns. Inspect representative screenshots and listen to representative audio; counts alone are insufficient.

Stage and verify a final playable Windows build through the established delivery workflow. Preserve running instances and give the exact
staged path if installation is blocked. Provide a runnable standalone synth demo and several short WAV examples, including a before/after
comparison. Push verified code and durable docs to both repos; no public release/package publishing in this assignment.

At the end, report every requested outcome as demonstrated, implemented but unverified, deferred, or blocked, with evidence and reasons.
Identify any decision needed from David prominently. Do not silently omit unfinished work or call an entire milestone complete because
only its easy parts work. If an external dependency blocks one stream, complete independent work and record the concrete blocker. Maintain
handoff documents so work survives context compaction. Carry the work through to usable integrated results without waiting between milestones.
