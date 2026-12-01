# General music import, live tempo, and optional repertoire

Ready to assign, 2026-11-30. This supersedes any requirement to author a new composition for the standalone synth.

## Mission

Make the synth useful for performing existing music supplied by a developer or user. Deliver a general-purpose
playground that opens standard MIDI files from disk and direct download URLs, preserves their musical information,
and plays them through the synth. Correct tempo behavior. Make FileScape's compositions optional and easy to remove.

David found the Canon arrangement mediocre and insufficiently energetic compared with Tiesto's Adagio for Strings.
Do not solve this by writing another imitation, recomposing a classical work, or generating replacement note data.
Use existing authored musical data and preserve its arrangement and expression. Source material and instrument quality
both affect the result; do not claim that importing MIDI reproduces a commercial recording's voices, production, or mix.

Work in /home/david/src/filescape-synth, with coordinated FileScape integration in /home/david/src/filescape. Read each
repo's instructions and the current API, publication notes, hardening checklist, and FileScape playtest feedback.
Complete implementation, tests, documentation, clean-checkout verification, and runnable delivery autonomously.

## 1. Predictable tempo and palette behavior

Reproduce David's report: changing palette speeds music up and switching back does not restore its tempo; the tempo
slider seems ineffective during playback. The current TempoScale intentionally waits for a new generated score and
does not affect PlayScore. Treat that as a public control/API limitation to address, not an explanation that closes the issue.

Define a coherent transport/tempo policy for generated music, supplied scores, imported MIDI, playback, and export.
The tempo control must audibly affect music already playing promptly at a documented musical boundary, without pitch
shift, arbitrary restart, cumulative speed changes, dropped/stuck notes, or unstable scheduling. Display the effective
BPM/speed and distinguish the source tempo map from the user's playback multiplier. Palette/instrument changes must
not silently alter tempo or arrangement. Returning to prior settings restores their defined behavior.
Preserve existing FileScape audio at default settings. Regress palette A -> B -> A, successive tempo changes, pause/
resume, piece changes, tempo-map changes, and live/export agreement. Explain any unavoidable transition policy.

## 2. Genuine optional FileScape compositions

Today the library has no FileScape dependency, but its engine and built-in arrangements still compile into one assembly.
Remove that remaining repertoire coupling. Put the game's adaptive scores, themes, named cues and their mappings in
an optional module/bank/project that uses a genuinely general synthesis/scheduling API.

David's ideal is that another developer can remove one file and remove all FileScape music without breaking anything.
Deliver the simplest practical removal boundary: ideally one optional bank/module file; a single optional package or
module reference is acceptable if literal deletion is inappropriate for the existing source structure. Document the exact
operation and demonstrate it. Do not consolidate many source files into a giant file, merely hide menu entries, or
leave the supposedly removed music compiled into the engine. Do not require developers to hunt through switches,
enum members, startup defaults, tests, and public APIs.

The general player/library must build and run, open imported music, and render WAV without the optional bank. An
absent bank is normal, not an error; no FileScape music starts implicitly. Retain an available FileScape repertoire in
the playground as an optional example bank. FileScape itself explicitly includes the bank and retains its music.
Preserve compatibility where practical with an optional compatibility facade; document actual API changes and version
appropriately rather than promising incompatible APIs stayed identical. Keep the mechanism small and explainable.

## 3. Standard MIDI File import

Implement a documented importer for Standard MIDI Files (.mid/.midi), formats 0 and 1. SketchWriter is a code-authoring
API, not an existing MIDI parser. Inspect standards and established parser libraries before selecting an approach;
justify dependencies and licensing. An optional import assembly may depend on a parser without forcing it into the
synthesis engine. Never embed the imported pieces as hand-transcribed C# note arrays.

Preserve original notes, durations, simultaneous parts, track/channel identity, tempo changes, velocity, and useful
metadata such as title/track/instrument names, meter, markers, copyright/source text, and key signatures when present.
Handle sparse metadata with explicit sensible defaults. Keep source timing/metadata distinct from synthesis mappings
and user overrides. Do not silently infer a new arrangement, groove, tempo, or musical mode.

Support PPQN timing and clearly define treatment of SMPTE timing, format 2, SysEx, and other unsupported constructs.
Report unsupported features rather than silently dropping consequential content. Respect program changes, channel 10
percussion, sustain pedal, channel volume/expression/pan, pitch bend and its range where supported; list exact supported
controllers and limitations. Implement reasonable support for common files and identify remaining gaps honestly.

Map General MIDI program/drum identifiers to the synth's actual instruments with documented approximations and
per-track/channel overrides. Do not claim a full General MIDI sound set unless supplied. Handle overlapping/repeated
notes, note-on velocity zero, note-off pairing, long rests, and end-of-song release tails. Define voice-limit behavior
for dense files and make audible losses diagnosable; don't silently truncate a song or arbitrarily cap its track count.

Provide a structured import result with music, metadata, warnings, and meaningful errors. Keep it independent of
Godot, networking, FileScape types, and user interface code. Reject malformed inputs safely with purposeful bounds.
MusicXML, other notation formats, MIDI 2.0/UMP, and live MIDI devices are future extensions: document an appropriate
boundary without promising all of them in this assignment. MP3/WAV are recordings, not scores for the synth to perform.

## 4. A usable general-purpose player

The standalone playground must open a local MIDI file using a file picker and drag/drop, list imported pieces separately
from optional example banks, show available metadata and import warnings, and let the user play/pause/stop/restart,
seek, adjust live tempo and levels, choose track instruments, mute/solo tracks, and export a WAV of the chosen performance.
Restore controller/program/sustain state correctly after seeking; don't hang notes on stop or replacement.

Keep controls understandable and apply them consistently across supported sources. Disable unsupported controls with
an explanation. Imported music stays external user data. Remember recent imports/settings appropriately without
copying files into the repository. Avoid UI/audio-thread stalls while parsing or rendering.

Canon can be available as an optional example so its current absence is no longer confusing. Do not improve its
composition as the central task. Verify its source edition/attribution before redistributing it as an external fixture;
if unverified, keep it clearly separate and do not treat it as a licensed imported example.

Provide a CLI import/render example and a small developer example that consumes an external MIDI using public APIs,
with no FileScape repertoire or Godot required. Explain note data vs metadata vs instruments vs rendered audio.

## 5. Music from the web, without building a scraper

Add Open URL for direct HTTP(S) MIDI downloads. Share the local parser/playback path. Handle redirects, errors, misleading
content types, HTML instead of a MIDI, cancellation, bounded download size/time, and local cache/provenance. Network and
disk work stay off the audio callback. Never execute downloaded content or require accounts/credentials for the demo.
If supplied a web page rather than a MIDI download, explain how to use a direct download or local file; no general
website crawling, streaming-service integration, recording extraction, or audio-to-MIDI transcription is required.

Research and document a small set of actual usable sources of licensed MIDI material, verify the individual example
files and terms, and exercise a few contrasting pieces (sparse classical, expressive multi-part, rhythmic/percussive).
Publicly downloadable does not mean public domain or redistributable. Keep ordinary user imports out of source control,
release bundles, screenshots/logs intended for publication, and automatic uploads. Bundle/commit examples only with
clear redistribution permission, source URLs and attribution. The app need not impose a licensing approval flow for
ordinary local use or pretend it can determine rights from a file. Do not bypass source-site restrictions.

## 6. Evidence and integration

Use focused unit/contract tests for tempo policy, optional-bank removal, timing/tempo maps, tracks/controllers,
instrument mapping, seek/restoration, malformed files, sparse metadata, and download outcomes. Test core behavior
without Godot; retain meaningful before/after audio checks for FileScape. Inspect notes/timing against the imported
source and a suitable reference parser/player; do not validate only that the WAV has bytes or a loudness build.

Demonstrate real UI workflows for local import, URL import, tempo changes while playing, palette round trips, seek,
track controls, and WAV export. Listen critically to several real imported files. If audio cannot be auditioned, say so
and supply short labelled clips and the exact source files/attribution for David; measurements do not establish musical
quality. Use targeted desktop checks, not repeated complete suites. Record costs and reasons for reruns.

Integrate the corrected engine plus explicit optional FileScape bank through the existing pinned update workflow.
Verify fresh checkouts of both repos, with FileScape still building without private credentials or a sibling checkout.
Stage a runnable synth playground and an updated FileScape build when its dependency changes, preserving user instances.
Document supported formats/features and limitations, API usage, optional-bank removal, and how to obtain/load examples.

Commit and push finished verified work to both existing repos under standing authorization. Keep the synth private;
no public package, tag/release publishing or history rewrite. Preserve exact before/after Rider review refs, old review
pointers, and a concise checklist covering every outcome. Report runnable paths/build IDs, commits, tests, listening
limits, unresolved defects, and decisions for David. Complete usable end-to-end music import and playback, not only a
parser library or an audit. Do not start nature-world or OS-port implementation work in this assignment.
