# Checklist: a living surface sky (celestial motion, second pass)

The delivery record for [the brief](living-surface-sky.md) of 2026-12-04, delivered 2026-12-05. Requirements:
`docs/requirements.md`, LSKY-1..23. Decision: AD-107 (`docs/decisions.md`). Evidence folder:
`%LOCALAPPDATA%\FileScape\evidence\2026-12-04-sky\` (README per subfolder; `clips\README.txt` for the recordings).

**Build to run** (staged, not promoted; nothing installed or published):
`C:\Users\David\AppData\Local\FileScape\staging-20261205-074851-3615847\FileScape.exe -- --root=sample --vis=planets`
(commit `3b3dcb1`, the final app code; later commits change documents only). Its smoke log says "PASS every FileScape
assembly in a release export is optimised".

**Compare in Rider:** `review/sky-before` (`4c7047b`; main `ad66c5b` adds only the brief) to `review/sky-after`.

Status words: **demonstrated** = built and shown by a test or in the staged app; **provisional** = built, with evidence that
does not settle it (arithmetic, stills, a stand-in); **failed** = checked and not met; **unknown** = needs David watching at
normal speed, or was not checked; **investigated** = looked into and answered, nothing built; **done** = a delivery step.

How anything looks or feels in motion is **unknown**: Claude cannot watch video continuously. No clip was watched; the
rates were chosen by measurement and by still frames.

## Opening

| The brief says | Status | Evidence |
|---|---|---|
| Please implement the next FileScape celestial-motion and surface-sky pass autonomously. | done | Slices F, M, U, N built in parallel worktrees and integrated on `sky/integration` (this record) |
| Read the current project instructions, celestial-motion implementation, AD-106, and delivery checklist first. | done | The design's section 1 traces AD-106's code paths with file and line references |
| Preserve the successful current build and establish before/after review refs for Rider. | done | Nothing promoted or exported over the installed build; only staged builds. `review/sky-before` = `4c7047b` (pushed earlier); `review/sky-after` = the final docs commit on `sky/integration` (local branch, not pushed: this run may not push) |

## David's playtest and design decisions

| The brief says | Status | Evidence |
|---|---|---|
| Overview motion is accepted. … Preserve its current speed and character. | demonstrated (speed) / unknown (character) | Orbits untouched: `CelestialNow`, `CelestialMotion.OrbitRadians` and `OrbitingUniverse` unchanged (slice M); planets-overview-sample, -controls, -navigate, -enter pass on the final build. Globes spin 12-24 min instead of 30-60 with a pattern tilt (ladder D2: globe-centre motion unchanged, 1.21 max / 0.50 mean px/s). Whether the faster globe spin keeps the calm: unknown (David, ladder-D2 clips) |
| From the ground, movement is too subtle. … visibly alive within a second or two … calm and beautiful. | failed in part / unknown | The swing is gone; the sky wheels at 12°/min about the world above; crown worlds drift and spin. Every 2 s window moves ≥ 2 px in the middle of the view (2.4-4.6 px, all 21 cases); the forward-horizon backdrop is 0.28-0.95 px/s, under the 1 px/s aim (LSKY-1, decision for David). Calm caps all held (LSKY-2). Beauty and "alive": unknown, nobody has watched |
| Surface and overview do NOT need to advance at the same rate. … | demonstrated | Two readings of one clock: `SurfaceSeconds` (surface, held while the overview is open) and `Seconds` (overview, 1x always) (AD-107; transition part: 604.0 s of overview time for a 600 s stay open 4.0 s) |
| The ground, character and camera should remain stable and comfortable. Apparent planetary rotation should come from celestial bodies and the backdrop … | demonstrated (stability) / unknown (comfort) | The occupied node stays the identity; feet and camera 0.000 mm over 10 min (CMOT-6 kept; tidal part); the day turns the backdrop and the far beyond halo |
| Neighboring planets should also visibly rotate on their own axes. | demonstrated (in stills) / unknown (visibly, in motion) | Tidal spin 3-6 min, rims ≤ 4 px/s (calm part: rims 2.2-3.6 px/s); landmark tips shift in 2 s frames (spinning-neighbours 14/16 s) |
| The surface sky currently shows far fewer bodies than overview. … distant planets visible and interactive … labels on hover, selection or keyboard focus. | demonstrated | Far layer from `SurfaceLayout` (LSKY-11): Starter Sky 82 far bodies, towards the world above 48 globes and 12 hazes in view; Vast root 1,321-1,375 drawn one by one. Labels only on hover, selection, focus or a trip (labels part: 0 idle) |

## 1. Improve surface motion

| The brief says | Status | Evidence |
|---|---|---|
| Trace the existing sources of movement first … Explain what currently produces the apparent rotation David observes. | investigated | Design section 1.1 (crown swing 0.15-0.33 px/s with 2-3 min rests, the world above on the parent's phase, belt, backdrop 1°/min about a tilted axis, invisible globe spin); AD-107 context. The camera stood almost on the swing axis, so the crown read as a slow drift of the view |
| Increase surface motion until it is gently noticeable after watching for a second or two. A multiplier around four … Explore several rates and choose by inspecting the actual scenes. | provisional | Ladder A: day 4, 6, 8, 12, 16°/min recorded at normal speed; 12 chosen (12× the old 1°/min backdrop, the swing replaced): mean 1.45 px/s in view; 16 hit the 3.5 px/s cap. Chosen by measurement and stills; not watched |
| Consider amplitude as well as speed … obvious oscillation, synchronized pauses or repetitive reversals … slowly rotating world beneath a living sky. | demonstrated (no rest, no reversal) / unknown (impression) | Constant day turn, never-resting loops (speed ≥ 0.5× peak), periods and phases spread by rank (LSKY-3: 0 still 10 s windows over 30 min) |
| You may revise the surface motion model … Continuous apparent rotation is welcome if it can preserve understandable navigation. | done | AD-107: continuous wheel about the world above; pads keep their worlds (LSKY-4) |
| Do not retain an ineffective motion model solely to keep worlds aligned with stationary launch pads; solve the presentation and navigation together. | done, with a decision for David | The swing was removed. The crown keeps station over its pads (drift + spin) while the sky wheels. Amendment b: drift 3-5 min was tried to give the crown more life; it broke the 2 px/s cap (2.31) and was reverted; spin is already at its rim cap. Whether this reads as depth or as layers slipping, and whether the crown should turn with the sky instead (D5), is David's call |
| Make neighboring bodies and the backdrop contribute coherently … preserve useful depth and relative motion … | provisional | Backdrop and beyond halo wheel together (sense check: +60.0° and +59.7° to +71.3° in 5 min); crown keeps station with its own drift and spin; family halos ride their crown world |
| Check small, crowded, nested, repository and hazard worlds. Look for unnatural synchronization, long periods of apparent stillness, excessive speed, clipping and uncomfortable movement. | demonstrated (numbers, stills) / unknown (comfort) | Pace, calm, rest and pads parts on Starter Sky, Constellations (crowded), Lantern Workshop (repository), Event Horizon and Debris Field (hazard), Meadow Gate (nested), Glowing Spring (small); stills viewed (see the end). Clipping: Core over 6 h, no closer pairs (Debris Field composes an overlap of −0.59 m before any motion) |

## 2. Preserve overview and mode continuity

| The brief says | Status | Evidence |
|---|---|---|
| Keep the overview's accepted orbital speed and character unchanged. | demonstrated (speed) / unknown (character with faster globe spin) | See above |
| Surface and overview may use different clocks, rates or representations. | demonstrated | AD-107 decision 1 |
| Switching modes should remain visually deliberate and continuous. Avoid abrupt phase resets, large unexplained jumps, or a universe that advances at accelerated speed in overview … | demonstrated | Transition part on the final build: after a 10-min overview stay the first surface frame has the same surface time, O, all 29 composed bodies and 8 belt moons (0.000 px); far bodies 0.000 px (clock held, camera back); the overview's time advanced exactly stay + time open. The clock part: in every overview frame the frozen surface is never on screen |
| Choose a coherent transition strategy and document it. | done | AD-107: the surface pauses while hidden and resumes exactly; the overview always runs at 1x (D8) |
| Preserve Off/Subtle settings and reduced-motion behavior. Off must stop the relevant animation gracefully without disrupting navigation. | demonstrated | Off stops everything, stars included, in 2.02 s with no growing step; travel works under Off; reduced motion → Off when not chosen (unchanged code) (LSKY-19) |
| Avoid introducing a complicated set of user-facing tuning controls; keep detailed artistic parameters in a documented tuning surface. | done | No new settings. `SurfaceSkyTuning` (motion, far, interaction records) with units and purposes; `--test-sky=` for diagnostics only |

## 3. Rotate visible planets

| The brief says | Status | Evidence |
|---|---|---|
| Ensure all visible planetary bodies can show slow decorative axial rotation, including those rendered in the surface sky and overview. | demonstrated (crown, overview) / provisional (far globes) / not done (belt moons) | Crown seats spin; overview globes spin with pattern tilt; far globes spin in `far_world.gdshader` (visible only above about 15 px); belt moons are plain spheres and are not spun (documented: invisible without art) |
| Make rotation discernible through existing surface features, rings or suitable decoration … no expensive new artwork. | provisional | Path stars, landmarks, Hazard islands and the terminator; the overview's pattern tilt (≤ 20°). No new art |
| Walkable terrain must remain stable beneath the player. Represent the apparent rotation of the occupied world through movement of the surrounding celestial scene. | demonstrated | Occupied identity; the sky turns about the pole |
| Ensure decorative spin does not detach labels, distort landing locations, move collision geometry unexpectedly, or make flight arrival orientation inconsistent. Distinguish decorative transforms from navigational transforms. | demonstrated | Landing identity over θ × drift × time (LSKY-9, 0.055 mm); spin about the centre leaves pick and label anchors; collision only on the occupied world; decorative time frozen while approached (LSKY-7). AD-107 lists which transforms are navigational |

## 4. Show the broader discovered universe from the surface

| The brief says | Status | Evidence |
|---|---|---|
| Investigate why surface rendering currently exposes only a small subset of the bodies available in overview. | investigated | Design 1.2: the surface drew only the occupied folder's composition (≤ 28 crown, 1 parent, ≤ 48 belt, the rest counted) |
| David's intended experience: from his Ubuntu home world … the larger population of worlds he can see in overview … | provisional | Shown on the Vast fixture and the sample; David's home could not be tested (private folders are never scanned) |
| Use the same discovered-universe data as overview, or a shared equivalent source. This is not a request to recursively scan … | demonstrated | `OverviewAttention.SurfaceLayout`, pure; the overview's next layout unchanged (FarSkyTests); no listing triggered by the far layer |
| Render distant systems with appropriate apparent size, brightness and level of detail. Maintain the beautiful nebula backdrop and a sense of depth and abundance. Avoid … an opaque swarm of equally prominent planets. | demonstrated (size, luminance) / unknown (beauty) | True angular size within 0.0 %; emission ramp; greedy 12 px level of detail with hazes; nebula luminance 100-103 % of without. Vast stills: arcs and glows; on bright nebula many dots read as grey specks (for David) |
| Physical occlusion is appropriate … not visible or selectable through it. | demonstrated (selection) / provisional (drawing) | Depth buffer draws; candidates use the pick's own ground and sphere tests; occlusion part 0 of 8 tries reached a hidden body |
| Distance-based detail, batching, projected-size culling and sensible rendering budgets … An arbitrary surface-only population cutoff should not determine which nearby or prominent destinations the user can discover. | demonstrated | Two MultiMeshes; caps 1,500 globes / 300 hazes ranked by size and attention; omitted children in the own group (LSKY-12). The haze cap is reached at the Vast root (216-245 clusters undrawn, counted) |
| If some overview bodies are too small to distinguish individually, represent them appropriately and make them discoverable as they become resolvable. Prioritize visual significance and interaction relevance rather than discovery order. | demonstrated | Clusters pickable as their system root; resolve threshold with hysteresis; pins for hover, selection, focus, trip |
| Handle asynchronous discovery without conspicuous rearrangement, flicker or disappearing hover targets. Preserve immediate child launchers and existing useful navigation guidance. | demonstrated / one failed check | Append-only merges, 0.000 px for existing bodies (transition part), ≤ 0.017 px a frame during forced merges, pinned hover never dropped. Launchers and pad names unchanged in code; one regression check fails: walking on Constellations, a drifting crown world's name takes The Pinwheel pad name's place for one step (planets-near-far-sample, see "Failures") |

## 5. Make sky bodies interactive without label clutter

| The brief says | Status | Evidence |
|---|---|---|
| Hover identification with its name and enough path context to distinguish repeated names. | demonstrated (in-app) / Core only (namesakes) | "Drafts — Letters · G: go (via Letters)"; namesakes by `PathContextTests` (none in view in the sample) |
| A clear, restrained hover highlight. | demonstrated (present) / unknown (restrained) | Warm white ring, 55 % opacity, 1.5 px, centred 0.00 px (rings part) |
| Click selection and the existing relevant destination/navigation actions. | demonstrated | Click selects; card with path; Face it (F); G (travel-far part) |
| Keyboard/controller focus where supported … | demonstrated (keyboard) / N/A (controller) | `]`/`[` (focus part); no joypad support exists |
| Ordinary distant-body labels should appear on hover, selection or keyboard focus … Preserve necessary labels for active routes, tutorial objectives … | demonstrated (far) / provisional (tutorial) | 0 far names idle; trip destination keeps its name. Tutorial targets are composed worlds, whose naming is unchanged |
| Use stable picking that matches the rendered bodies, their motion, occlusion and apparent size. Resolve overlapping candidates predictably, and prevent labels or hit regions from activating hidden bodies. | demonstrated | One rule (`SkyPick`); pick part on the real layer 6 of 6 now and 4 of 4 after 7 min (2 had left the view); occlusion part. Integration fixed a mismatch: far candidates used a 0.3 m inset ground while the click uses the full radius |
| Distinguish click from drag … UI overlays must continue to consume input appropriately. | demonstrated | A drag across a far world selects nothing; `]` inert under a panel |
| For destinations beyond immediate child folders, reuse normal filesystem navigation, history and route semantics. Do not create a second incompatible travel system. Clearly distinguish selecting a destination from initiating travel … | demonstrated | G → `LaunchToSelection` → departure planner (Toward / WayOut) → history; Backspace returns (travel-far part); `TravelRoutes` untouched |
| Show enough identity information for a user to know where a selected world leads. Do not turn a single incidental click into an unexpected long journey. | demonstrated | Card path line, detail line, prompt "G · go to … (via …)"; a click or double-click on a far world never departs (D2) |

## 6. Verify visual quality, navigation and performance

| The brief says | Status | Evidence |
|---|---|---|
| This pass is about visible results. Numeric transform tests alone are insufficient. | done, limited | Stills viewed (list below) and clips provided; Claude cannot watch motion |
| Inspect normal-speed motion from the ground and confirm that a person deliberately watching can notice it within a second or two. Accelerated diagnostic recordings may help … | unknown | Normal-speed clips exist (no rate flag anywhere); nobody has watched them. Measured: ≥ 2 px in every 2 s window |
| Provide short recordings of: the surface sky and backdrop; several neighbouring planets rotating; a populated surface sky; hover/selection of distant destinations; surface-to-overview transitions and return; flight and landing. | done; watched: unknown | `clips\final\`: sky-backdrop, spinning-neighbours, populated-sky, far-hover-select, overview-round-trip, flight-landing (`clips\README.txt`) |
| Use focused unit tests for clocks, transforms, continuity, picking, label state and navigation calculations. | done | CelestialClockTests, SkyFrameTests, SkyOcclusionTests, SurfaceSkyMotionTests, DecorativeClocksTests, FarSky*Tests, SkyPickTests, PathContextTests, SelectionActionsTests (area `sky`: 151) |
| Use bounded real-app checks for actual input, visual alignment, screenshots, flights and landings. | done (injected input) / unknown (real OS input) | planets-living-sky (18 parts) and the regression set; `os-planets-probe.ps1 -SkyFar` written, not run (moves the real mouse on a shared desktop) |
| Check performance on the FINAL optimized exported build. … Measure representative populated scenes and stress cases, distinguishing supported runtime populations from diagnostic extremes. | partly met (see LSKY-22) | on the final build (`evidence\perf-after\README.txt`, two rounds, load logged; three runs under another project's load): walk p50/p95 within +0.5/+1.0 ms of before (worst +0.3/+0.5 on Constellations); celestial+far sections median 0.06-0.27, p95 0.11-0.38 ms (met), but single frames of 6.5-20 ms in the far section once or twice per 20 s walk (cause unknown; failed against the 3 ms largest); merges 0.34-0.89 ms, the first layer of a session 5.7-6.9 ms (failed, one-off with first-use compilation); GPU as shipped within +0.8 ms except one noisy round; overview bodies within noise in the quiet round; vast route frames of 72-135 ms lie outside FileScape's frame code (provisional). Stress: 6,000 (supported) p50 4.2-4.3 / p95 5.2-5.7 ms, far section 0.26 ms median; 20,000 (diagnostic) p50 4.4 / p95 5.7-5.9 ms |
| Preserve audio continuity, existing music, movement, screenshot capture, settings and successful gameplay. Check screenshots capture one coherent instant of bodies, labels and paths. | demonstrated | Smoke tier 16 of 16 including audio gaps and sound; baseline identical; planets-screenshot 181/0 with the extended one-instant check (surface time, sky orientation, a spinning crown seat, a route bead, a far globe as uploaded, a belt moon; in the overview the surface time holds); settings and Off journeys pass |
| Do not repeatedly run entire successful integration suites without new changes or unresolved evidence. Report remaining failures and limitations honestly. | done | Each suite once; the failing journeys rerun once after fixes (see "Verification") |

## 7. Delivery and completeness

| The brief says | Status | Evidence |
|---|---|---|
| Keep a requirement-by-requirement checklist. Apply shared fixes consistently across relevant views and input paths. | done | This file; requirements LSKY-1..23. Shared: the hover ring in both views; one pick for hover, click, telescope click and labels |
| Update architecture, tuning documentation, implementation status and the earlier checklist … overview motion accepted; rates may differ; stronger visibility; broader universe; contextual labels. | done | architecture, units, decisions (AD-107, AD-106 note), requirements (LSKY, CMOT notes, PLANET-60), implementation-status, planets-playthrough, windows-workflow, player-usability-celestial-motion-checklist ("Changed by the living surface sky") |
| Preserve running applications and real user preferences. Use isolated test profiles. Stage rather than forcing replacement … | done | Only `tools/fs.sh stage`; probes use isolated settings; no real OS input; launches under the shared lock |
| Commit and push verified changes … Do not publish a release or change repository visibility. | committed, not pushed | This run was instructed not to push: the branch `sky/integration` is committed locally for the integrator |
| Finish with: build path and launch command; owner walkthrough; review refs; commit and push status; performance; incomplete requirements and decisions. | done | Top of this file; planets-playthrough "A living sky"; below |

## Verification on the final build

- **Core:** WSL 1,367 passed, 0 failed, 23 skipped (66 s); Windows 1,365 passed, 0 failed, 25 skipped (100 s); in the smoke
  tier again: Windows 1,368 / 0 / 23, WSL 1,367 / 0 / 23. Load averages 4-12 (other projects' tests shared the machine).
- **Behaviour baseline** (`FILESCAPE_BASELINE_OUT`): byte-identical with main `ad66c5b` (819,177 bytes, `cmp`). Intended sky
  differences are not in it: the baseline covers composition, which this work does not change (the sky's motion, the far
  layer and picking are outside it).
- **Smoke tier:** 16 of 16 steps pass (353 s), including planets-audio-gaps (9/0) and planets-sound (35/0).
- **Regression set** (design 6.3, 23 journeys, 549 s): 17 pass, 6 fail on first run (`evidence\sliceI-regression`). After
  fixes, the six rerun once (`evidence\sliceI-final-rerun`): planets-celestial 208/0, planets-screenshot 181/0 pass;
  planets-living-sky 216/21 (only LSKY-1's forward-horizon checks); three fail as below.
- **Doc coverage:** 769 of 771 types with a header (ClipboardUse and FsTree.ReadLease, missing before this work).

## Failures and limits

1. **LSKY-1, forward horizon (failed; decision for David).** With the world above as the pole, the forward horizon lies near the
   anti-pole: 0.28-0.95 px/s at 12°/min in all 21 scene × minute cases. Every 2 s window still moves ≥ 2 px. Options: accept
   the window measure, or another axis (breaks the beyond halo's anchoring round the world above).
2. **planets-near-far-sample (failed, 1 of 19).** Walking towards Candle Stub on Constellations, at 12.9 m The Pinwheel's pad
   name is not shown: the crown world Cocoa Mug, drifted over that spot, has its name there and the sign layer keeps the crown
   name; 2.8 m later both show. The existing name arbitration meets moving sky names; not changed (a choice for David whether
   pad names must always win).
3. **planets-lookouts (failed, 1 of 80; instrument).** "the eye at the eyepiece: lens 50.4°": the lens eases toward a target
   clamped at 50° (`ScopeMaxFovDegrees`), so `< 50` passes only when the first framed world needs a lens under 50°; which world
   comes first now depends on the sky's motion. Pre-existing check design; bound not loosened.
4. **planets-selection-actions (failed, 1 of 45; unknown cause).** Root C:\ is now drawn in the far layer, so "Face it (F)" is
   enabled for it (it was not before). After the button faced it, the probe's reset turned to a fixed heading, and F then took
   the toggle's "turn back" branch instead of facing again. Not investigated further.
5. **OS real input** (`tools/os-planets-probe.ps1 -SkyFar`): written by slice N, parse-checked, **not run**: it moves the real
   mouse and takes focus on a shared desktop.
6. **Not built:** choosing the sky's roll at a fresh arrival so the beyond halo's densest part is above the horizon (design
   2.5); far bodies can set below the horizon as the sky turns (by design; the overview, Destinations and Ctrl+L remain).
7. **Belt moons are not spun** (plain spheres). **Cluster cap** (300) reached at the Vast root: 216-245 clusters undrawn (counted).
8. **Discovery-order invariance** holds for list order on one map, not for a tree discovered in another order (the layout
   hashes ids; LSKY-12 as worded is impossible).
9. **Found and fixed at integration:** a duplicate `_farPinned` field (N and U) that would have made `FarPin` never rebuild;
   far candidates offered near the horizon that a click could not reach (ground inset mismatch); the belt-pick check counting
   moons behind a nearer crown world as misses; the grove-label check failing when the turning nebula sat behind the label;
   an instrument error of mine (acos near 1) that first read as far bodies stepping 0.26-0.37 px at a merge.

## Decisions for David

1. **D1, the rates:** day 12°/min, crown spin 3-6 min (rim ≤ 4 px/s), drift 2.5° over 4-7 min, belt 1.5°/min, overview globes
   12-24 min. Chosen by measurement and stills; watch `clips\final` and the ladders.
2. **LSKY-1's forward horizon** (above).
3. **D5 / amendment b:** the crown keeps station over its pads while the sky wheels. If it reads as layers slipping, the
   alternative is a crown that turns with the sky (pads lose their worlds; flights become sideways arcs).
4. **D2:** a double-click on a far world selects and faces it; only G travels (the overview's double-click lands).
5. **D3:** Off now stops the stars too.
6. **D4:** overview globe spin 12-24 min with a pattern tilt (orbits untouched; one value each reverts it).
7. **D8:** surface time pauses while the overview is open (exact return) rather than living on.
8. **D9:** far worlds hang as halos round the body that leads to them, at true angular size; on bright nebula the small ones
   read as grey specks. Abundance or clutter?
9. **D7:** whether "Subtle" is still the right name for the livelier setting.
10. Pad names against moving crown names (failure 2).

## Stills and frames viewed (Read)

- Final build, planets-living-sky (`evidence\sliceI-final-rerun`): 08 Lantern Workshop, 10 Debris Field, 11 Meadow Gate,
  12 Glowing Spring (pace part, forward views), 25 Starter Sky towards the world above (far halos, a hovered far name, the
  selection ring).
- `evidence\sliceI-regression`: planets-living-sky-vast 03 (turned view) and its close-up 1; planets-celestial 19 (belt);
  planets-near-far-sample 03 (13.0 m); planets-screenshot (iter2) 17 grove label; planets-living-sky (iter2) 39 transition-back.
- Earlier on this branch: `evidence\sliceI-iter1` planets-celestial 19.
- Clips: see `clips\README.txt` (frames of all six final clips).
- Not viewed: the other stills of these runs. Frames do not establish comfort or beauty.
