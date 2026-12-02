# Synth 0.6 acceptance review

Codex review, 2026-12-01. Checked against the original brief, the musical-range/instrument/documentation addendum,
and [the complete acceptance inventory](synth-expression-acceptance.md). Implementation checkpoint: FileScape
`2362d2f`, synth `8787af8`; both clean and matching origin/main when checked, before this documentation commit.

## Conclusion

The submitted evidence accounts for every major requested engineering outcome. Source and artifact spot checks support
that assessment, and the engine copy-out acceptance test was independently rerun successfully. This is not a full
independent audit or a repetition of every reported test. Convincing/improved sound remains unaccepted: no listening
has been performed. Speaker alignment and actual Godot visualizer memory usage are not demonstrated.

## Review evidence and scope

- Read Claude's report and the detailed requirement/evidence checklist, including limitations and decisions.
- Inspected the engine's csproj/local build guards, public envelope/override/audition implementation, piano-roll
  indexing code, developer README, adoption guide, and timing/limits guide.
- Viewed exported-player captures `07-roll-zoom-close.png` and `14-sound-tab.png`: notes/bars/drum strip/playhead,
  zoom/follow, track controls, ADSR sliders/graph and auditions are visibly present. Static captures do not prove sync.
- Independently ran `tools/check-copy-out.sh`: all 13 steps passed, including unrelated-host WAV rendering, contract
  checks, hostile parent configurations, and negative controls. The first invocation could not find dotnet because
  this shell's PATH omitted the installed SDK; rerun with `/home/david/.dotnet` and DOTNET_ROOT explicitly set passed.
  This was an execution-environment issue, not an engine failure. Native command output is retained in
  `/tmp/codex-synth06-copy-out.log` (local temporary evidence).
- Verified both origin/main IDs, before/after review pointers, and presence of the named player/game executables.
- Did not rerun the full suites, execute the new player interactively, measure speaker latency/memory, or audition audio.

## Requirement reconciliation

"Reported" means Claude's documented tests/artifacts, not an independently rerun check. "Inspected" identifies source
or images examined in this review. Do not merge those levels of confidence.

| Outcome | Assessment and evidence | Outstanding acceptance |
| --- | --- | --- |
| Diagnose muted attacks | Plausible candidates identified; engine already had ADSR. New voicing implemented. | Root perceptual cause/improvement requires listening; avoid declaring it proved. |
| Public ADSR, units/curves/defaults | Implemented; envelope code/API and documentation inspected; validation and curve tests reported. | Audition usability and resulting sound. |
| Override precedence and per-track/instrument control | Source inspected: lane > note > instrument > preset; allocation-free resolution. | Owner experience. |
| Graph and note/chord/32nd audition | Visible in exported-player image; API inspected; smoke/tests reported. | Interactive playtest. |
| Short/overlapping notes, note-off, sustain, seek/stop | Lifecycle tests reported with relevant cases. | Not independently reproduced here. |
| Instrument articulation improvement | Expressive preset, onset layers, velocity/filter/reverb changes; 410/433 scenarios change. | No listening: "better" and default selection remain open. |
| Before/after comparisons | Dry/wet instruments, MIDI, world/cue and in-game pairs documented. | Listen to the supplied pairs. |
| Visible pitches/durations/tracks/dynamics | Piano-roll source and screenshot inspected. | Human readability across real pieces. |
| Bars/beats and missing meter | Meter/source-grid tests and explicit assumed-meter text reported. | No new omission identified. |
| Playback/tempo/seek synchronization | Clock implementation and tests reported; capture shows playhead. | Actual alignment at speakers unmeasured. |
| Zoom/pan/follow/drum strip | Visible in screenshots; smoke and view tests reported. | Human usability. |
| Dense/long music responsiveness | Indexed/virtualized query source inspected; stress queries reported. | Memory use inside Godot explicitly unverified. |
| No-bank and adaptive visualization | Removal smoke and live scheduled-note tap reported/documented. | Acoustic/live visual acceptance pending. |
| Staff notation | Investigation and unwired prototype only. | Not a required delivery in this slice; future choice. |
| Independent copyable engine folder | Independently demonstrated, all 13 copy-out checks passed. | None for the tested Linux/WSL environment; SDK remains prerequisite. |
| Included build material/licensing | Folder contents and guards inspected; no packages restored in isolated check. | No new omission identified. |
| Player/import/network/Godot/bank independent | Dependencies documented and architecture tests reported; engine-only check independently passed. | Not a new OS-port claim. |
| No duplicated export implementation | Copy-out derives tracked engine source; inspected script output. | No new omission identified. |
| Structural refactor equivalence | Per-OS Classic golden equivalence reported; Classic remains selectable. | No full independent rerun here. |
| Intentional sound changes in FileScape | New dependency/preset integrated; Settings rollback and in-game recordings reported. | Game sound acceptance needs listening. |
| Preserve composition/reactive cues/audio continuity | Notes/arrangements preserved by report, relevant game journeys pass. | Human listening/playtest; dormant drone remains separate. |
| 32nds/tuplets/dotted/off-grid timing | Public helpers and timing guide inspected; sample-exact demonstrations/tests reported. | Audibly convincing short notes need listening. |
| Other library limits audited | Limits guide and counters/refusals delivered. | Purposeful limits remain, not unlimited capability. |
| Expanded orchestral strings | Seven differentiated string instruments and mapping reported/catalogued. | Realism/section distinctness unaccepted. |
| Electronic instrument set | Ten electronic/kit sounds reported/catalogued. | Musical quality unaccepted; mappings remain approximations. |
| Source-aware mapping/overrides | Register/orchestration/kit guesses reported visibly and overridable. | Default inference choices need owner judgment. |
| Instrument catalogue/dry/mix examples | Catalogue and generated-guide equality check reported; listening assets listed. | Listen for distinctness and mix balance. |
| Developer README and linked guides | Inspected: purpose, adoption, API, modules, examples, limitations, tools. | No major requested topic omitted; examples' tests are reported. |
| Fresh checkouts and pinned FileScape dependency | Recorded with commit/environment/count detail. | No new omission identified. |
| Independent review/cost reporting | Two rounds and outcomes/costs documented. | Those reviews do not substitute for sound acceptance. |
| Commits pushed and clean trees | Independently verified at checkpoint. | No publishing authority inferred. |
| Runnable player/game delivery | Executables present at reported paths. | Owner playtest of exact builds. |
| Rider review pointers retained/correct | Whole-milestone pointers independently verified in both repos. | Detailed per-slice pointers not all independently rechecked. |
| Publication preparation | Guides updated; synth remains private by report. | Name/defaults/platform claims/licensing/release choices remain open. |

## Next action

Prioritize a short owner listening/playtest session of the exact delivered player and game, rather than another broad
refactor/test cycle. Decide Expressive vs Classic and inference defaults after hearing comparisons. Keep the clock/
memory limitations explicit; use focused measurements if the visualizer is wrong, drifts, or grows unbounded.
No new major engineering omission was established by this review. This is conditional technical delivery, not final
aesthetic acceptance or an assertion that every reported test was independently reproduced.
