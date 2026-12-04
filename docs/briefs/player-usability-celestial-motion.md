# Brief: synth-player usability and celestial motion

David's assignment of 2026-12-03, as given.

We have two substantive workstreams: synth-player usability and a FileScape celestial-motion experiment. Complete both autonomously, using parallel agents where useful, then reconcile the results into a coherent delivery.

David’s latest FileScape playtest was strongly positive: the game feels the best it ever has, and the music sounds good. Preserve this successful baseline. This assignment builds on it.

Read the current instructions, implementation status, outstanding checklists and relevant architecture in both repositories. Check whether any requested work has already been completed before duplicating it. Establish before/after review refs for Rider in each repository.

Maintain a complete requirement checklist. Apply fixes consistently across equivalent controls and interaction paths. Do not quietly omit requests: distinguish implemented, verified, investigated, deferred and awaiting owner judgment.

WORKSTREAM A — SYNTH PLAYER USABILITY

1. Fix controls becoming unclickable after resizing

David reported that after enlarging/stretching the piano section, the instrument mapping, percussion kit and string-section controls stopped responding.

Reproduce this in the real exported player. Investigate layout bounds, overlapping controls, clipping, mouse filters, focus and event routing. Fix the underlying issue wherever the same pattern occurs.

Verify enlarging and shrinking the piano section, narrow/wide windows, and relevant display scaling. Controls must remain visible, clickable and keyboard-accessible. Interacting with a panel must not accidentally operate controls behind it.

2. Make pitch-range fitting useful and discoverable

David expected a larger piano section to reveal more keys, but it stretched the same pitch range and left some of the song’s notes out of view.

Inspect existing fit, pitch zoom and time zoom behavior. Provide a clear way to fit all relevant pitches, independently of fitting the song’s duration. Reuse or improve existing functionality where appropriate.

Make the resize behavior deliberate and understandable. Consider selected/visible tracks and percussion separately so an isolated outlier or drum lane does not make the melodic display useless.

Preserve manual zoom/pan choices where sensible; avoid unexpected automatic refitting. Explain how to use the resulting controls.

3. Improve playhead framing without regressing recent zoom fixes

David reported seeing too much played music and too little upcoming music. Investigate the actual current behavior: the earlier implementation already had follow rules, and recent corrections changed them.

During ordinary scrolling playback, aim to keep the playhead roughly one-quarter to one-third from the left, leaving generous space for upcoming notes. Use judgment rather than changing a working value merely to match that description.

Keep a uniform time scale across the display. Verify start/end boundaries, pause/resume, seek, resize, fit, toolbar zoom, pointer zoom and Follow on/off. Follow and zoom must not fight each other or reposition the view twice.

Avoid disproportionate empty space early in live-generated music, while keeping the viewport stable rather than continually rescaling it. Clearly show when manual navigation disables Follow.

4. Restore consistent brightness-control behavior

The previous MIDI brightness correction preserved imported bells’ character, but its per-note compensation bypasses the Sound tab’s instrument-wide brightness control for imported Bell, Glass and Marimba under Expressive voicing.

Investigate and resolve this inconsistency while preserving the improved default sound. Keep compensation, user overrides and their precedence understandable. Do not solve it by silently changing unrelated envelope controls or discarding the bell correction.

Verify applicable instrument-wide and per-track controls across imported music and auditions. Document the resulting precedence and cover it with focused tests.

5. Investigate modes and variations for imported MIDI

The adaptive FileScape music offers modes and variation controls that are not exposed equivalently for imported MIDI.

Explain which controls belong to generation, which existing transformations could apply to imported music, and which require new musical analysis. Distinguish straightforward transposition from changing mode or reharmonizing a multitrack arrangement.

Describe effects on melody, harmony, bass, percussion and program/controller data. MIDI may not contain a reliable key or enough information to infer one.

Recommend a small, reversible experiment with an obvious reset to the original. This item is investigation and a concrete proposal: do not build a large transformation system before David reviews the options.

6. Preserve the current musical balance

David listened to all three Gods of Trance bass-balancing trials and could not hear a meaningful improvement. He likes the current mix.

Decision: keep Track 8’s current 1.00 level. Do not apply the trial’s 0.64 or 0.85 gains as defaults, and do not use that experiment to justify blanket rebalancing of other instruments. Retain useful comparison evidence and record the decision.

WORKSTREAM B — FILESCAPE CELESTIAL MOTION

Goal: add extremely gentle, beautiful celestial movement that makes the sky feel alive from the surface and makes overview feel like a living universe.

This is an artistic orbital-motion experiment, not a request for an N-body gravity simulation. Preserve the filesystem relationships, navigation utility, existing visual beauty, music, character movement and successful gameplay.

1. Explore coherent hierarchical motion

Investigate how the current world/overview layout represents parent-child systems. Build on that architecture rather than layering unrelated motion over each view.

Explore slow rotation of child systems around their parent. Move each child’s subtree coherently so its own arrangement remains intelligible. Keep orbital distances and stable underlying layout relationships where practical.

Use varied periods, phases and restrained orbital-plane differences if they improve the scene. Avoid synchronized mechanical movement, excessive intersections or accumulating nested motion that makes distant descendants move too quickly.

Choose sensible world-unit/time-unit parameters and document their artistic purpose. Expose a small, understandable tuning surface rather than scattering unexplained constants.

The intended effect is almost imperceptible over seconds but noticeable over a few minutes. Tune by examining the actual scene, not just validating numeric transforms.

2. Preserve a comfortable local frame

Keep the player’s current ground stable and controls predictable. Do not unintentionally carry the character sideways, rotate the camera, or introduce motion sickness.

Initially favor decorative rotation—clouds, atmosphere, rings or suitable details—over rotating walkable terrain beneath the player. Avoid counter-rotation tricks that create confusing inconsistencies.

Treat decorative spin and actual orbital position as separate concepts.

3. Make surface and overview agree

Use a shared authoritative motion model or equivalent consistent transforms. Surface skies and overview must represent the same moving systems at the same time.

Keep labels, selection indicators, launchers, destination directions, connection lines, illustrated glide paths and any relevant culling/picking bounds aligned with moving bodies.

Ensure bodies across different hierarchy levels remain spatially coherent. Repeatedly entering/leaving overview or changing folders must not reset phases, introduce visible jumps, or lose the player’s place.

4. Navigation must work with moving destinations

Check launch planning, flight animation, landing, return navigation, camera framing, telescope/overlook views, selection and overview travel.

A flight must arrive smoothly at its moving destination. Choose an appropriate strategy—predicting destination position, using moving frames, or another coherent approach—and explain why it fits this system. Do not let paths detach, landings teleport, or characters miss their destination.

Check asynchronous discovery and new bodies appearing while time advances. Existing destinations should not jump or rearrange unnecessarily as scanning proceeds.

5. Controls, accessibility and screenshots

Provide a clear Celestial motion setting with at least Off and Subtle. Honor an existing reduced-motion preference if one exists; otherwise ensure celestial motion can readily be disabled.

Use Subtle as the experimental default only if inspection shows it is comfortable and useful. Report that choice for David’s review.

Off should stop the motion without disrupting navigation or causing a sudden scene reset. Keep phases and settings behavior predictable.

Respect pause, background/minimized behavior and the existing screenshot feature. A clean screenshot must capture a coherent instant of the moving scene; no mismatched body, label or flight-path frames.

6. Evaluate visual quality and performance

Inspect the exported application from the surface of several worlds and in overview, including nested systems, a crowded folder, a repository world, a hazard world and sample data.

Provide useful short recordings or time-separated screenshots demonstrating the movement. A static screenshot alone cannot establish that the motion looks good.

Check performance with large discovered systems. Use shared transforms, appropriate levels of detail and bounded work where useful. Do not add independent per-body simulation overhead without justification.

Keep a way to compare against the current stationary experience. If an approach looks unattractive or compromises orientation, iterate or disable that aspect rather than treating animation alone as success.

VERIFICATION AND DELIVERY

Use focused unit tests first for pure logic: layout transforms, hierarchical motion, time continuity, moving-target navigation calculations, viewport math, event/control state and override precedence.

Use a bounded set of real-player/game checks for actual input, visual alignment, flight/landing and rendering. Reuse existing probes where suitable.

The last synth suite had four timing/allocation failures reported as load-sensitive and reproducible on unchanged code. Account for them explicitly. Separate deterministic correctness from performance measurements and isolate interference where justified. Do not simply loosen thresholds, conceal failures, or rerun the entire suite repeatedly until it happens to pass.

Run broader regression checks where shared changes justify them, then stop once sufficient evidence is obtained. Summarize test duration and any remaining qualifications.

Preserve running apps, user settings and imports. Use isolated fixtures/test profiles. Stage builds if the installed folder is locked; do not close David’s applications to force installation.

Integrate synth changes into FileScape only when shared engine/bank changes actually affect the game. Player-only fixes do not require a dependency update. Keep the game independent of a sibling synth checkout.

Update durable documentation, implementation status, requirement checklists and pending owner decisions. Retain useful before/after review refs and provide exact Rider comparison ranges.

Commit and push completed, verified changes to the existing repositories under our standing authorization. Do not change repository visibility or publish releases/packages.

Finish with a concise but complete report:
- What changed in each workstream.
- Exact runnable build paths and launch commands.
- A short walkthrough for David to evaluate the results.
- Verification results and unresolved failures.
- Which controls/settings changed.
- Every unfinished requirement or decision needing David.
- Before/after review refs, commits and confirmation of push status.

Be explicit about what you actually viewed or heard. Automated audio metrics do not establish musical preference, and coordinate tests do not establish visual delight.
