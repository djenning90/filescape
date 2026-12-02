# Synth timbre, mapping clarity and piano-roll corrections

## Owner feedback — 2026-12-01

David likes the synth's sound, examples and musical note renderer. He hears little difference between Classic (0.5) and Expanded (0.6), and the numbers look like a scale rather than release labels. Some beautiful Classic bells/chimes sound string-like in Expanded. He expected improved articulation/dynamics while preserving instrument identity. A reported notice that Expanded is louder adds confusion. Changing the piano roll's time scale sometimes shifts the content right and leaves a large blank area on the left. He tested the player, not this iteration in FileScape. These are owner observations, not independently reproduced defects.

## Assignment for Claude Code

Work autonomously in the synth repository, coordinating any necessary FileScape integration. Preserve the sound and capabilities David likes. Read current instructions, delivery checklist and outstanding work before making changes; establish review refs before and after. Maintain a requirement checklist covering every item below.

### 1. Diagnose and correct timbre changes

Reproduce on existing examples and short controlled fixtures. Compare the same passage at the same position, tempo, velocity, mixer and effects settings. Test mapping edition and rendering voicing independently, including all four combinations. Trace source program changes, resolved per-note instrument, inference, overrides, envelope, filters and effects. Include the built-in FileScape bank if its comparison controls differ from imported MIDI. Do not presume string inference is the cause.

Bells/chimes should retain their struck, ringing identity when articulation is improved. Check Bell, Glass, related presets and their MIDI mappings across registers, velocities and note lengths. Fix unintended substitution, state leakage, or a rendering regression; retain intentional expanded string/electronic coverage. If a source part was historically approximated by a bell and now deliberately maps elsewhere, explain that distinction and provide an obvious per-track choice to retain the preferred sound. Do not silently rewrite a correctly specified source instrument to force the old approximation. Reconsider new approximations that discard a source sound's essential character.

Distinguish instrument mapping from render voicing clearly throughout the player and docs. 0.5/0.6 are release editions, not strength values; avoid labels that imply an adjustable numeric scale or higher-is-better fidelity. Make it clear what each control changes, and expose the source program and resolved instrument where useful. Preserve compatibility where relevant without making release history the main UX.

### 2. Make loudness comparisons meaningful

Find the reported louder notice or its equivalent in previous delivery notes. Explain actual behavior and remove misleading blanket claims. Attack/transient changes can affect peak level, average level and perceived loudness differently. Compare matched perceived loudness and report uncompensated measurements separately, including peaks/headroom and clipping/limiter behavior. Do not boost gain merely to make the new sound seem better or flatten expressive dynamics. Preserve normal transport, tempo, mixer and overrides during comparisons. Provide short dry-note and musical A/B examples; state honestly whether you could listen to them.

### 3. Stabilize piano-roll time zoom

Reproduce toolbar/time-scale zoom and pointer zoom while playing and paused, with follow on/off, near the beginning/middle/end, and on both imported and live-generated music. Establish a consistent anchor (pointer for pointer zoom; playhead or a clear stable anchor for toolbar zoom). Reconcile follow with zoom so they do not fight or reposition twice. Avoid disproportionate empty pre-roll and surprising jumps. Keep playback position and timing unchanged. Verify resize, fit and subsequent pan/follow still work.

### 4. Complete and deliver

Use focused unit tests for mapping identity, override/inference boundaries, state transitions and viewport math; perform a bounded real-player check and save useful before/after audio and screenshots. Preserve Classic compatibility checks. Run broader tests only as justified by changed shared code; stop repeating successful full integration runs without new evidence. Account for every request, distinguish diagnosis from hypotheses and human listening from automated verification.

Update developer/user docs and the checklist. Build a runnable player and provide the exact command/path. Update and verify FileScape's dependency only if shared sound behavior changed; player-only fixes need no game rebuild. Preserve running apps and existing settings, use temporary test profiles, and stage rather than disrupting a locked installation. Commit and push completed verified work to the existing remotes, retaining human-readable history and before/after review refs. Publishing the private synth repo, releases or packages is outside this assignment. Report fixed items, remaining limitations and any owner decisions explicitly.
