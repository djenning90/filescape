# Brief: a living surface sky (celestial motion, second pass)

Received 2026-12-04 from David, verbatim.

Please implement the next FileScape celestial-motion and surface-sky pass autonomously.

Read the current project instructions, celestial-motion implementation, AD-106, and delivery checklist first. Preserve the successful current build and establish before/after review refs for Rider.

DAVID’S PLAYTEST AND DESIGN DECISIONS

Overview motion is accepted. David describes it as perfect: perceptible, gently animated, and comfortable for selection. Preserve its current speed and character.

From the ground, movement is too subtle. David sees both neighboring bodies and the backdrop moving, but has to watch for tens of seconds or minutes to notice the change. He wants the sky to feel visibly alive within a second or two of deliberate observation, while remaining calm and beautiful.

Surface and overview do NOT need to advance at the same rate. Tune their presentation independently. Do not compromise the accepted overview motion merely to keep their clocks identical.

The ground, character and camera should remain stable and comfortable. Apparent planetary rotation should come from celestial bodies and the backdrop moving relative to the ground. Neighboring planets should also visibly rotate on their own axes.

The surface sky currently shows far fewer bodies than overview. David wants access to the same discovered universe from the surface, with distant planets visible and interactive. Avoid clutter by showing ordinary destination labels on hover, selection or keyboard focus.

1. IMPROVE SURFACE MOTION

Trace the existing sources of movement first: surface swing, backdrop/star motion, decorative spin and any related transforms. Explain what currently produces the apparent rotation David observes.

Increase surface motion until it is gently noticeable after watching for a second or two. A multiplier around four is a reasonable first trial, not an acceptance requirement. Explore several rates and choose by inspecting the actual scenes.

Consider amplitude as well as speed. Simply accelerating the existing narrow back-and-forth swing could produce an obvious oscillation, synchronized pauses or repetitive reversals. Aim for the impression of a slowly rotating world beneath a living sky, rather than scenery rocking mechanically.

You may revise the surface motion model if needed. Continuous apparent rotation is welcome if it can preserve understandable navigation. Do not retain an ineffective motion model solely to keep worlds aligned with stationary launch pads; solve the presentation and navigation together.

Make neighboring bodies and the backdrop contribute coherently to this effect. They need not move identically: preserve useful depth and relative motion rather than making the sky look like one flat rotating image.

Check small, crowded, nested, repository and hazard worlds. Look for unnatural synchronization, long periods of apparent stillness, excessive speed, clipping and uncomfortable movement.

2. PRESERVE OVERVIEW AND MODE CONTINUITY

Keep the overview’s accepted orbital speed and character unchanged.

Surface and overview may use different clocks, rates or representations. This is an explicit product decision, superseding any earlier requirement for identical rates or literal positional equivalence.

However, switching modes should remain visually deliberate and continuous. Avoid abrupt phase resets, large unexplained jumps, or a universe that advances at accelerated speed in overview because the player spent time on the surface.

Choose a coherent transition strategy and document it. Consistency means recognizable destinations, reliable navigation and understandable transitions; exact astronomical equivalence is unnecessary.

Preserve Off/Subtle settings and reduced-motion behavior. Off must stop the relevant animation gracefully without disrupting navigation. Avoid introducing a complicated set of user-facing tuning controls; keep detailed artistic parameters in a documented tuning surface.

3. ROTATE VISIBLE PLANETS

Ensure all visible planetary bodies can show slow decorative axial rotation, including those rendered in the surface sky and overview.

Make rotation discernible through existing surface features, rings or suitable decoration where possible. Do not introduce expensive new artwork merely to prove a transform exists.

Walkable terrain must remain stable beneath the player. Represent the apparent rotation of the occupied world through movement of the surrounding celestial scene.

Ensure decorative spin does not detach labels, distort landing locations, move collision geometry unexpectedly, or make flight arrival orientation inconsistent. Distinguish decorative transforms from navigational transforms.

4. SHOW THE BROADER DISCOVERED UNIVERSE FROM THE SURFACE

Investigate why surface rendering currently exposes only a small subset of the bodies available in overview.

David’s intended experience: from his Ubuntu home world, he should be able to look into the sky and discover the larger population of worlds he can see in overview, rather than only a few immediate destinations.

Use the same discovered-universe data as overview, or a shared equivalent source. This is not a request to recursively scan the entire computer before drawing the sky.

Render distant systems with appropriate apparent size, brightness and level of detail. Maintain the beautiful nebula backdrop and a sense of depth and abundance. Avoid turning the sky into an opaque swarm of equally prominent planets.

Physical occlusion is appropriate: bodies behind the occupied planet or another opaque body should not be visible or selectable through it. Distance-based detail, batching, projected-size culling and sensible rendering budgets are appropriate engineering tools. An arbitrary surface-only population cutoff should not determine which nearby or prominent destinations the user can discover.

If some overview bodies are too small to distinguish individually, represent them appropriately and make them discoverable as they become resolvable. Prioritize visual significance and interaction relevance rather than discovery order.

Handle asynchronous discovery without conspicuous rearrangement, flicker or disappearing hover targets. Preserve immediate child launchers and existing useful navigation guidance.

5. MAKE SKY BODIES INTERACTIVE WITHOUT LABEL CLUTTER

Every individually discernible visible destination body should support:
- Hover identification with its name and enough path context to distinguish repeated names.
- A clear, restrained hover highlight.
- Click selection and the existing relevant destination/navigation actions.
- Keyboard/controller focus where supported by the application’s established interaction model.

Ordinary distant-body labels should appear on hover, selection or keyboard focus rather than all being permanently visible. Preserve necessary labels for active routes, tutorial objectives and other intentional navigation guidance.

Use stable picking that matches the rendered bodies, their motion, occlusion and apparent size. Resolve overlapping candidates predictably, and prevent labels or hit regions from activating hidden bodies.

Distinguish click from drag so looking around does not accidentally select or travel. UI overlays must continue to consume input appropriately.

For destinations beyond immediate child folders, reuse normal filesystem navigation, history and route semantics. Do not create a second incompatible travel system. Clearly distinguish selecting a destination from initiating travel, consistent with current controls.

Show enough identity information for a user to know where a selected world leads. Do not turn a single incidental click into an unexpected long journey.

6. VERIFY VISUAL QUALITY, NAVIGATION AND PERFORMANCE

This pass is about visible results. Numeric transform tests alone are insufficient.

Inspect normal-speed motion from the ground and confirm that a person deliberately watching can notice it within a second or two. Accelerated diagnostic recordings may help investigate, but cannot replace normal-speed evaluation.

Provide short recordings of:
- The surface sky and backdrop at normal speed.
- Several neighboring planets with discernible decorative rotation.
- A populated surface sky showing the broader discovered universe.
- Hover/selection of distant destinations.
- Surface-to-overview transitions and return.
- Flight and landing with the revised motion.

Use focused unit tests for clocks, transforms, continuity, picking, label state and navigation calculations. Use bounded real-app checks for actual input, visual alignment, screenshots, flights and landings.

Check performance on the FINAL optimized exported build. The previous pass did not remeasure after the optimization merge; close that gap. Measure representative populated scenes and stress cases, distinguishing supported runtime populations from diagnostic extremes.

Preserve audio continuity, existing music, movement, screenshot capture, settings and successful gameplay. Check screenshots capture one coherent instant of bodies, labels and paths.

Do not repeatedly run entire successful integration suites without new changes or unresolved evidence. Report remaining failures and limitations honestly.

7. DELIVERY AND COMPLETENESS

Keep a requirement-by-requirement checklist. Apply shared fixes consistently across relevant views and input paths.

Update architecture, tuning documentation, implementation status and the earlier checklist where this assignment changes the agreed design. In particular:
- Overview motion is accepted.
- Surface and overview rates may differ intentionally.
- Surface motion needs stronger perceptual visibility.
- The surface should expose the broader discovered universe.
- Ordinary distant labels should be contextual.

Preserve running applications and real user preferences. Use isolated test profiles. Stage rather than forcing replacement of a locked installation.

Commit and push verified changes to the existing FileScape repository under our standing authorization. Do not publish a release or change repository visibility.

Finish with:
- Exact runnable build path and Command Prompt launch command.
- A short owner playtest walkthrough.
- Before/after review refs for Rider.
- Commit and push status.
- Final-build performance measurements and verification results.
- Any incomplete requirements, design compromises or decisions needing David.

Be precise about what was inspected. If you cannot watch recordings continuously, say so and provide the recordings for David; do not claim that still frames establish beautiful or comfortable motion.

Use initiative and iterate substantially. The desired outcome is a gorgeous, visibly living sky that is also a useful way to discover and navigate the filesystem.
