# Long-term direction

Established with David Jennings on November 28–29, 2026. This document preserves the direction across agent
handoffs and context compaction. These are product intentions and a proposed sequence, not completed features
(except §1, now implemented).
Read it alongside requirements, architecture, decisions, and implementation status.
Pending observations to include in future assignments are in [playtest feedback](playtest-feedback.md).

## Guiding intent

FileScape should be a useful filesystem explorer that is beautiful, joyful, playful, and welcoming. Preserve the
successful Planets experience, the traveller's warm lantern, responsive movement, original music, and useful developer
workflows while exploring ambitious alternatives. David supplies product direction, taste, and hands-on acceptance;
Codex is technical manager and design partner; Claude Code implements substantial autonomous assignments.

Treat feedback consistently across comparable views, dialogs, and inputs. Explicitly account for every requested
outcome. Use focused unit/contract tests where possible and a proportionate set of desktop checks; avoid repeatedly
running the full integration suite without a new reason. Keep durable decisions in repository documents and use
copy-and-paste conversation for routine agent handoffs.

## 1. Integrated screenshot capture — implemented (2026-11-29)

Implemented as SHOT-01..13 (AD-100, AD-101); status and evidence in
[implementation status](implementation-status.md), "Screenshot capture (2026-11-29)". The intent below is kept as
agreed.

A button and keyboard shortcut capture the current scene with the interface hidden, including the screenshot button,
menus, labels drawn as interface, previous success/error notifications, and other screen overlays. Temporarily pause
movement and camera motion at the capture instant. Save the same image to a PNG file and as an actual image on the
system clipboard, then restore the prior interface and movement state promptly, including after failures.

It works without configuration. Default to a FileScape screenshot subfolder of the OS-resolved user Pictures location
(or the platform's appropriate screenshots/pictures location); expose a persistent setting to change it. Create the
folder as needed. Give files unique names, never overwrite a rapid previous capture, and show where each image went.
Do not hardcode David's profile, a drive letter, or the repository as the default destination.

Rapid captures are a first-class requirement: an earlier notification must disappear before the next captured frame,
and an earlier asynchronous completion must not introduce a new notification into a capture already in progress.
Each accepted request produces its own file; clipboard order is deterministic, ending with the latest successful
capture. Pause only for the frame acquisition, not slow PNG encoding or disk/clipboard operations. This initial slice
is instant capture, not a requirement to build a free-camera editor or full photo-mode UI.

The detailed implementation brief is [screenshot capture](briefs/screenshot-capture.md).

## 2. Independent synthesizer project — next substantial project

Extract the existing synthesizer into its own open-source repository, preserve useful development history and credit,
and make FileScape a consumer of versioned releases. This is a distinct project with its own identity and development
cadence. Continue building richer synthesis, compositions, musical modes, instrumentation, transitions, and effects
there, then adopt improvements deliberately in FileScape.

Investigate separating the engine-independent audio/scheduling library, authored compositions/arrangements, and host
adapters. Today synthesis is plain C# without Godot types, but it still depends on FileScape world themes, character,
and quantity types; Godot playback and its carefully established thread/buffering behavior live in SkyAudio.
Preserve the music and glitch-free playback through extraction. A standalone musical playground should let people
listen, explore instrumentation/modes/tempo, trigger expressive cues, and render audio offline. Godot integration
must remain straightforward. Precise API, packaging, naming, license, and standalone UI choices remain open.
Do not start extraction or create the new repository as part of the screenshot assignment.

### Current synth follow-up (2026-11-30)

Extraction and hardening have been delivered. The next proposed assignment is [general music import, live tempo,
and optional repertoire](briefs/synth-standard-music-import.md). David wants to perform existing artists' music from
external standard files, rather than commission another AI-authored arrangement. Make FileScape's repertoire optional
and easy to remove, correct tempo behavior, and deliver local/direct-URL MIDI import in the general playground.
The original extraction description above records its starting point; current implementation status and the synth's
architecture describe the delivered boundaries. This follow-up was delivered on 2026-12-01 (synth 0.5.0; see its
[checklist](briefs/synth-standard-music-import-checklist.md)): MIDI import from files and direct links, live tempo, the
general player, and FileScape's music as an optional bank that FileScape includes explicitly (AD-104).

### Expression, visible music, and engine adoption (2026-12-01)

The next proposed substantive assignment is [expressive sound, live visualization, and a take-away engine](briefs/synth-expression-visualization-portability.md).
David wants convincing articulation, visible notes/bars, and a developer adoption path where one self-contained engine
folder can be copied into an unrelated project. The player, MIDI import, Godot adapter and FileScape repertoire must
remain separable. Integrate selected audible improvements back into FileScape and push completed verified work to both
repositories. The synth is intended for eventual public launch; visibility/release/package publishing still awaits approval.
The brief is ready to assign, not a claim of implementation or listening acceptance.
FileScape's part (FSND, 2026-12-01): synth 0.6 is vendored and the game plays its Expressive voicing by default, with
Classic one click away in Settings → Music (AD-105); in-game before/after clips are in the evidence folder. Whether it
sounds better is David's call: nobody has listened yet.

## 3. Revive the surface world and explore nature

Reimagine the dated Classic/District/Places experiences with the care, charm, musical identity, useful interactions,
and delight achieved in Planets. David described this as the two-dimensional version: clarify viewpoint and movement
when scoping, since the existing flat-layout experiences include 3D scenes. Preserve filesystem/navigation semantics
and avoid treating the old city/building representation as a constraint.

Explore continuous landscapes of forests, pastures, meadows, clearings, gardens, and other beautiful natural places.
Folders should be recognizable destinations with legible connections. Files and filesystem actions must remain useful
and discoverable. Nature may be the first coherent revival of the surface world; that sequencing is a proposal,
not a restriction. Use it to test whether presentation and world geometry can vary without duplicating the explorer.

## 4. Realistic worlds and architectural flexibility

Explore a hyper-realistic visual treatment for Planets and/or the surface world. Determine through a playable visual
experiment how much can change through assets, materials, lighting, terrain, and presentation, and where architecture
or rendering needs to change. Do not assume either a complete rewrite or a simple texture swap. Keep engine choices
open pending evidence; the current Godot implementation is the starting point, not a permanent constraint.

A small but convincing functional environment can test appearance, readable destinations, traversal, file interaction,
performance, and asset production. Convincing natural environments can coexist with the whimsical traveller and
lantern. Preserve the successful current style as an available experience.

## 5. Portability investigation and preparation for community ports

Added by David on November 29, 2026. Investigate how portable FileScape actually is, then make focused refactors
that let contributors develop native Linux and macOS ports without untangling Windows behavior throughout the app.
This work prepares ports; it does not implement, package, or claim support for those ports. WSL access from the
Windows application and tests running under WSL do not establish a working native Linux desktop application.

Begin with an evidence-based dependency and capability audit: separate portable filesystem/game/music logic,
Godot integration, Windows-specific services, and build/test/distribution assumptions. Assess path and identity
semantics (case sensitivity, volumes/mounts, UNC paths, symlinks and permissions), filesystem discovery, shell/file
opening and reveal, terminal/editor launch, thumbnails/previews, clipboard images, screenshot/user-data directories,
native dialogs, input/window integration, and any direct platform interop or external tool dependencies.

Create the right interfaces at demonstrated OS boundaries, reusing existing abstractions where they fit. Keep
Windows implementations behind adapters and compose the appropriate services at the application boundary. Make
portable code buildable/testable without loading Windows-only APIs; define explicit capability reporting and
understandable fallback behavior where an OS feature has no equivalent. Keep OS portability distinct from renderer
or engine replacement: making Linux/macOS ports approachable must not require an engine migration or a generalized
plugin framework. Preserve the current Windows experience, performance, shutdown behavior, and audio reliability.

Deliver a contributor-facing portability assessment and porting guide: architecture boundaries and adapter contracts,
the concrete Linux/macOS work remaining, platform-specific assumptions and unknowns, build/export prerequisites,
and how a contributor can start and verify an implementation. Use contract tests and fakes to exercise the boundaries
without pretending that mocks prove native OS behavior. Document which checks actually ran on each host, and provide
clear follow-up validation steps for maintainers with Linux and macOS machines.

Success: an outside contributor can identify the services to implement and the remaining host-specific work, reuse
the explorer and world logic, and validate progress without redesigning the application. The audit must drive the
refactor; do not add speculative interfaces for every class. Scope and scheduling remain open; screenshot capture
is done and the independent synth project is the immediate priority.

## Sequence and authority

The next compound assignment combines the screenshot finishing pass, synth extraction, and platform preparation:
[autonomous implementation brief](briefs/synth-platform-extraction.md). It is ready to assign; it is not a completion claim.

Done: screenshot capture (2026-11-29). Next: scope and undertake the separate synth project with David. Then develop the
surface/nature and realistic-world experiments as separately reviewable work. The portability investigation and
preparation is an additional long-term track, with timing to be agreed. Independent streams can run in parallel
where ownership and shared interfaces are clear; David welcomes ambitious workloads and substantial autonomy.

Standing authorization, November 29, 2026: Claude may commit and push completed, appropriately verified work to the
existing GitHub repository after finishing an assignment, without asking again for routine pushes. Prefer the normal
integration workflow and report the commits and verification. Do not push incomplete or unrelated working-tree edits.
Publishing new releases/tags, rewriting published history, deleting repositories, or changing visibility remains a
separate decision. Keep the original-history archive separate from the cleaned public history.
