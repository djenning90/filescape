# Checklist: synth player usability and celestial motion

The delivery record for [the brief](player-usability-celestial-motion.md) of 2026-12-03, delivered 2026-12-04.

**Builds to run** (nothing installed or published):

- Synth player: `C:\Users\David\AppData\Local\FileScape-synth\playground-20261204-071430\FileScapeSynthPlayground.exe` (synth `fb66886`).
- FileScape: `C:\Users\David\AppData\Local\FileScape\staging-20261204-093054-2320334\FileScape.exe -- --root=sample --vis=planets`
  (`e575ff9b0bcd`: celestial motion and the optimised exports together; later commits change documents only). Add
  `--test-celestial=off` for the still sky, or `--test-celestial-rate=60` for an hour of motion in a minute.

**Compare in Rider:** synth `review/pu-before..review/pu-after`; FileScape `review/cm-before..review/cm-after`.

**Final checks of the merged FileScape build** (2026-12-04, each run once, 0 failures):

- Smoke tier, 441 s: Windows Core 1286 passed, 23 skipped; WSL Core 1285 passed, 23 skipped; 13 journeys
  (`evidence\checks\smoke-20261204-092825`).
- Six more journeys, 365 s: planets-celestial 254 passed, -screenshot 179, -navigation 47, -travel 26, -overview-discovery 25,
  -overview-enter 13 (`evidence\checks\journeys-20261204-093512`).
- The behaviour baseline and the golden audio are identical with main before the merge (`068776a`).
- Frame times were not measured again on the merged build; the celestial performance numbers below come from unoptimised builds.

**Not judged by anyone:** how the motion feels, and how the brightness change sounds. Only stills and single frames were looked at.

## Checklist: WORKSTREAM A, synth player usability

Brief: `docs/briefs/player-usability-celestial-motion.md` (2026-12-03). Repository: `/home/david/src/filescape-synth`
(private). Merged into its main and pushed. Review range: `a4c1c10..fb66886` (`review/pu-before` to `review/pu-after`).

Final build: `C:\Users\David\AppData\Local\FileScape-synth\playground-20261204-071430\FileScapeSynthPlayground.exe`,
exported from `fb66886` (which changes only the view a piece opens with, its checks and its documentation).

Evidence short names:

- **smoke**: the full smoke run on the final build, 127 checks, 0 failed, 0 audible underruns. `smoke-20261204-071630`. It walks every
  control at content scale 1.
- **layout smoke**: every control walked at four content scales, 69 checks, 0 failed. `smoke-20261204-070508`, on the build
  before the last commit (`416c679`); not repeated.
- **before**: the layout smoke on an export of the old player plus the probe (`playground-20261204-055905`, from `e5d95a5`),
  37 of 65 checks failed. `smoke-20261204-060017`.
- All smoke folders are under `C:\Users\David\AppData\Local\FileScape-synth\`. Unit test names are in
  `tests/FileScape.Synth.Tests`.

Status words: **implemented** (built, no separate check of its own), **verified** (built and checked by a test or in the
exported player), **investigated** (studied and written down), **deferred**, **awaiting David**.
No agent can hear audio. Nothing here is a judgment of sound or of how the roll feels to use.

### 1. Controls unclickable after resizing

| Request | Status | Evidence |
|---|---|---|
| David's report: after enlarging the piano section the instrument mapping, kit and string sections stopped responding | verified, as reproduced; awaiting David's confirmation | See "What was reproduced" below |
| Reproduce this in the real exported player | verified | **before**: pointer events pushed into the exported player's window. From a roll of 360 px at 1280 x 800, 0 px of the three controls was in view |
| Investigate layout bounds, overlapping controls, clipping, mouse filters, focus and event routing | investigated | Three layout causes, below. Overlap and event routing: each walk asks Godot what is under the pointer at each control. Focus: lost when the track rows were rebuilt (fixed) |
| Fix the underlying issue wherever the same pattern occurs | verified | The tabs keep three rows, rows wrap, the library narrows, tabs scroll. Menu placement, slider wheel and arrow keys are applied to every control as it joins the window (`Playground.Layout.cs`), the FileScape tab included |
| Verify enlarging and shrinking the piano section | verified | **layout smoke**: smallest, opening and largest roll; the divider is dragged with the pointer, in steps |
| ... narrow and wide windows | verified | 800 x 620, 1280 x 800 and 1800 x 900 |
| ... relevant display scaling | verified for a 150 % display; 125 % and 200 % not run | The smoke ran on a screen that reports 144 DPI (150 %). The player sets no content scale, so there it draws its own pixels, unscaled; the controls all answer. Walks at content scales 1.25, 1.5 and 2 also pass, but the player never enters that state by itself. An earlier text called those display scaling; corrected. See the decision below |
| Controls must remain visible, clickable and keyboard-accessible | verified | 36 walks, 95 controls clicked and 95 reached with Tab and operated in each, 0 problems. The divider and the roll itself are for the pointer only (the toolbar does the same by keyboard, except the divider) |
| Interacting with a panel must not operate controls behind it | verified | Smoke: a click and a wheel in an open menu change nothing behind it; a wheel over a tab's controls scrolls the tab |

**What was reproduced, and what was not.** A control that is fully visible and does not respond was **not** reproduced.
What was reproduced, and is fixed:

1. Dragging the divider down squeezed the tabs to their bar; the controls were cut off or gone.
2. Below about 1240 px of window width the right side was outside the window: String sections, Mute, Solo, Level.
3. A menu with no room below its button opened over the button. The release of the same click then chose an item at once or
   closed the menu. This can look like a visible control that does not work, and it happens more the lower the control sits.

If David still meets a visible control that does not respond, his window size, the screen he used and the control are needed.

### 2. Pitch-range fitting

| Request | Status | Evidence |
|---|---|---|
| A larger piano section stretched the same pitches and left notes out of view | verified | Cause: a resize kept the number of rows, and there was no pitch-only fit |
| Inspect existing fit, pitch zoom and time zoom | investigated | Recorded in CHANGELOG and the `RollViewport` header |
| A clear way to fit all relevant pitches, independently of the duration | verified | **Fit pitches**, **Fit time** and **Fit all**. `Time_and_pitches_are_fitted_independently`; smoke: the time span is unchanged |
| Reuse or improve existing functionality | implemented | Fit became Fit all; the zoom buttons are unchanged |
| Make the resize deliberate and understandable | verified; awaiting David by use | A taller roll shows more keys of the same height once keys are 5 px tall; thinner keys grow to that first. A piece just opened has all its notes in view on thinner keys, so enlarging it first makes those taller. **Fixed in the final review:** Fit pitches after enlarging now fills the new height (smoke: 6.00 to 9.31 px a key). It used to bring the stray notes back and shrink the music |
| Consider selected/visible tracks and percussion separately | verified | Only the tracks heard (mute, solo) count; drums have their own strip. `Only_the_tracks_heard_are_fitted_or_all_of_them_when_none_is`; smoke with a soloed track |
| An isolated outlier or drum lane must not make the display useless | verified | Stray notes are left out only when the keys would be too thin; the roll counts them and one click shows them. `RollPitchFitTests`; smoke |
| Preserve manual zoom and pan; no unexpected refitting | verified | Only opening a piece or pressing a fit button fits. Muting, solo, mapping and instrument changes leave the view. Exception by design: live music widens by octaves until you touch the keys. **Fixed in the final review:** performing a piece again with a track muted made Fit pitches need a third press |
| Explain how to use the controls | implemented | Tooltips, `docs/player.md`, `playground/README.md`, the walkthrough. The tooltips were not viewed on screen |

### 3. Playhead framing

| Request | Status | Evidence |
|---|---|---|
| Investigate the actual behaviour, given the earlier follow rules | investigated | Follow kept the playhead wherever a zoom left it: 50 % across after a zoom at 30 s of 60 s, 82 % at 50 s. Live music sat at 75 % with nothing known to its right |
| Playhead a quarter to a third from the left in ordinary scrolling | verified; awaiting David by use | A piece just opened, nothing zoomed: smoke measured 0.250 at 6 s and at 7 s, the window moving with the music, 224 notes to come in view; the same in mid-song after a seek (548 notes). After a zoom in mid-piece: 0.43 just after four Time +, 0.250 three seconds later |
| A piece opens at a scale that scrolls (it opened fitted to its whole length, so it never scrolled until zoomed: the case David sees) | verified; awaiting David by use | A piece longer than 20 s opens with its first 20 s (`RollViewport.OpeningSpanSeconds`), all its pitches and Follow on: about 5 s played and 15 s to come. At 1280 x 800 that is 42 px a second (a sixteenth at 120 BPM is 5 px, a bar 85 px). Shorter pieces open whole. `RollZoomFollowTests` (the opening section); smoke |
| Fits, manual zoom and a piece performed again keep working as before | verified | Fit all and Fit time show everything; nothing returns to the opening window. `The_opening_window_never_replaces_a_persons_zoom_or_the_view_of_a_piece_performed_again`; smoke |
| Use judgment rather than changing a working value | implemented | The 25 % lead is unchanged; the missing return to it was added, and the opening view now reaches it |
| Uniform time scale across the display | verified | Nothing but a zoom or fit changes the scale. `RollZoomFollowTests`; live smoke: one scale throughout |
| Start and end boundaries, pause/resume, seek, resize, fit, toolbar zoom | verified | `RollZoomFollowTests` for each; smoke for seek, pause, resume, zoom, fit and drag |
| Pointer zoom | verified in the view model only | Ctrl + wheel was not driven in the real player |
| Follow on and off | verified | Unit tests; smoke by pointer and by keyboard |
| Follow and zoom must not fight or reposition twice | verified | One rule decides both; unit tests count the view's moves |
| No disproportionate empty space early in live music, viewport stable | verified; awaiting David by use | Six-second window, playhead 85 % across. Generated notes are not known ahead, so there is nothing to show further right |
| Clearly show when manual navigation disables Follow | verified | The toggle goes dark and "Follow is off: resume" appears over the notes |

### 4. Brightness

| Request | Status | Evidence |
|---|---|---|
| Resolve the inconsistency for imported Bell, Glass and Marimba under Expressive | verified | The importer's correction is now a factor (`NoteShape.BrightnessScale`) that multiplies, so it no longer hides the instrument's brightness. `StruckBrightnessPrecedenceTests`. Glass is rendered from imported music; bell and marimba share the code |
| Preserve the improved default sound | verified | 28 renders (7 files x 2 mappings x 2 voicings) identical to main; all 3679 golden lines identical |
| Keep compensation, overrides and precedence understandable | implemented | (track's, else note's own, else instrument's, else 1) x the factors, held to 0.125 to 4 |
| Do not change unrelated envelope controls or discard the bell correction | verified | Only brightness combines; same tests |
| Verify instrument-wide and per-track controls across imported music and auditions | verified by samples, not by ear | Unit tests and smoke (export changes, Reset gives back an identical file, audition carries the factor). **Fixed in the final review:** a code example's track switched to another instrument auditioned without its written factor (`A_code_examples_track_on_another_instrument_auditions_with_its_written_factor`) |
| Document the precedence, cover with focused tests | verified | `docs/envelopes.md`, tooltip, `docs/player.md`, `StruckBrightnessPrecedenceTests`, `EnvelopeTests` |

Found on the way and fixed: very bright glass could stop the audio thread (`OscillatorLimitTests`).

### 5. Modes and variations for imported MIDI

All in `docs/imported-music-modes.md`. Nothing was built.

| Request | Status | Evidence |
|---|---|---|
| Explain which controls belong to generation, which transformations could apply, which need analysis | investigated | Sections with those names |
| Distinguish transposition from changing mode or reharmonising | investigated | "Three different operations" |
| Effects on melody, harmony, bass, percussion and program/controller data | investigated | "What each part would go through" |
| MIDI may not contain a reliable key | investigated | Measured on seven files: Bach has none, Gods of Trance says C major but its notes fit F minor |
| Recommend a small, reversible experiment with an obvious reset | investigated; awaiting David | Option 2: transposition and a scale change, with an Original button, about 3.5 days |
| Do not build a large transformation system before David reviews | respected | No code for it |

### 6. Musical balance

| Request | Status | Evidence |
|---|---|---|
| Keep Track 8 at 1.00 | verified | No default level changed |
| Do not apply 0.64 or 0.85 as defaults | verified | No such default in the code |
| Do not use the experiment to justify rebalancing others | verified | Nothing rebalanced |
| Retain the comparison evidence and record the decision | implemented | `docs/midi-import.md` ("Gain"), `docs/sound-tips.md`, CHANGELOG, and the trial's README; the WAV files are kept |

### Verification requests that concern this workstream

| Request | Status | Evidence |
|---|---|---|
| Focused unit tests first; bounded real-player checks | verified | Ordinary suite on the final code: 1552 passed, 0 failed, 12 skipped (opt-in renders), 101 s, on the code committed as `fb66886` |
| Account for the four earlier failures | verified | Two were real allocations (the bank was built as Debug in a solution build), fixed. Two were timing tests disturbed by the rest of the suite; they now run last, one at a time. Not all four were load, as reported before |
| Do not loosen thresholds, conceal failures or rerun until it passes | respected | No bound changed; each final run passed the first time |
| Performance and allocation run | verified on `b0308b3`, not repeated | 24 passed. `416c679` and `fb66886` change no engine or bank code. The same holds for the golden comparison and `tools/check-without-bank.sh` |
| Preserve running apps, settings and imports | respected | Each smoke writes its settings and recent list inside its own folder; every export goes to a new folder |
| Integrate into FileScape only when shared changes affect the game | verified | The engine and bank did change (below), so FileScape is pinned to `416c679`; `fb66886` changes only the player. The golden samples are identical |

### Behaviour changes

- Toolbar: **Fit** is now **Fit all**; **Fit time** and **Fit pitches** are new.
- A taller roll shows more keys; a shorter one keeps the same keys, thinner. The largest roll at 1280 x 800 is 316 px (it was
  412), because the tabs keep three rows. The window's smallest size is 800 x 620.
- A piece longer than 20 s opens with its first 20 s instead of its whole length, and scrolls from about 5 s in. Fit all or Fit
  time shows the whole length.
- Follow glides back to a quarter across while playing. Notices over the notes: "Follow is off: resume", "N notes above/below: show".
- Live music: a six-second window with the playhead at 85 % (it was 75 %); keys start at C2 to B6.
- The Import row is first on the Tracks tab; the explanation is one line. Menus open clear of their button.
- The wheel over a slider in a tab scrolls the tab instead of changing the slider. Arrow keys move Sound and seek sliders 2 %.
- Brightness for an instrument or track multiplies with the notes' own factor. A track's audition now sounds as bright as the track.
- Mapping or instrument changes keep the roll's view and the keyboard's place.
- Engine and bank: `NoteShape.BrightnessScale`, the bright-glass fix, optimised code in Godot exports. For a host: a lane
  brightness of 1 no longer cancels a mapped factor.

### Decisions for David

1. **Dead controls:** does the reported case still happen? A fully visible control that does not respond was not reproduced (above).
2. **Text size on scaled displays:** his main screen is at 150 % and another at 125 %, where the player's text is drawn
   unscaled, so small. It was always so, and it was left alone because scaling would change the size of everything. Scale it to the display?
3. **Opening view:** a piece opens at 20 s; say if you prefer the whole piece.
4. **By use:** the two-second glide, the notices lying over the notes, live music at 85 %, the 316 px largest roll, the wheel over sliders.
5. **By ear:** brightness on imported bells, glass and marimba. Nobody has listened.
6. **Modes:** choose an option and answer the six questions at the end of `docs/imported-music-modes.md`.
7. **Other louder Expanded instruments:** unchanged; still open whether any should be quieter.

### Known limits

- Ctrl + wheel zoom was not driven in the real player. The live stray-note check uses notes put into the roll's display.
- At 800 x 620 the Sound tab is cramped and the notices cover much of the very low roll. Everything can be reached.
- The final smoke's longest frame was 135 ms (bound 250); the build before it had 58 ms. The cause was not investigated: other
  work was using the machine, and a long piece now redraws its notes every frame from about 5 s in, as it did when zoomed.
- Near the ends of the brightness slider a note with its own factor stops changing before the slider does. An imported note's
  own envelope or reverb send still wins over the instrument's.
- A track menu that is open when the piece finishes being performed again closes.
- FileScape's own projects had the same unoptimised-export defect; fixed on 2026-12-04 (see [implementation-status.md](../implementation-status.md)).

### Screenshots viewed

Final build (`smoke-20261204-071630`), gods-of-trance.mid at 1280 x 800 with nothing zoomed: 05 (just opened: bars 1 to 13, the
playhead near the left, the notes to come filling the rest), 06 (7 s in: the playhead a quarter across, bars 3 to 15), 07
(mid-song after a seek: the playhead a quarter across at bar 51, notes up to bar 61). Bars are numbered and single notes can be
told apart in time; the pitch rows are thin (all 73 pitches in view, under 2 px each) until Fit pitches, Pitch + or a taller
roll. Also 61 (Canon in D, 67 s, opened the same way: bars 1 to 7).

The build before it (`smoke-20261204-070324`, `416c679`): 16 (playhead settled), 47 (Tracks tab, largest roll, 1280 x 800), 61 and
62 (enlarged roll before and after Fit pitches). Earlier builds during the merge: the three notices, the Sound tab, the 800 x 620 window, the
FileScape tab, live music at 9 s and glass brightness. Other screenshots were not viewed.

## Delivery checklist, WORKSTREAM B: FileScape celestial motion

Built on branch `cm/integrated` from main `bcddbdf`. Requirements: `docs/requirements.md`, CMOT-1..21. Decisions: AD-106.
The numbers below were measured on the branch before it was merged with the optimised exports; the merged build's path and checks are at the top of this file.
Evidence folder: `%LOCALAPPDATA%\FileScape\evidence\2026-12-03-celestial\` (README.txt says which build, what was measured and which pictures were opened).

Status words: **implemented** = in the code, with no measurement that could settle it; **verified** = implemented and checked, by a test or in the exported app; **investigated** = looked into, answered, nothing built; **deferred** = not done, with the reason; **awaiting David** = only a person can settle it.

### Goal

| The brief says | Status | Evidence |
|---|---|---|
| Add extremely gentle, beautiful celestial movement that makes the sky feel alive from the surface and makes overview feel like a living universe. | implemented; "gentle" verified in numbers; "beautiful" awaiting David | Surface: fastest world 0.33 px/s, a star 0.24. Overview framed on the hub: median 0.36, fastest 0.95 px/s. Stills and frames looked at; nobody has watched the motion |
| This is an artistic orbital-motion experiment, not a request for an N-body gravity simulation. | verified | One angle per ring from a clock (`CelestialMotion`); no forces, no integration of bodies |
| Preserve the filesystem relationships, navigation utility, existing visual beauty, music, character movement and successful gameplay. | verified, beauty awaiting David | Behaviour baseline byte-identical with main `bcddbdf` (819,177 bytes, `cmp`); composer, walker and audio untouched; smoke tier and 15 further journeys 0 failures. One visual change also with Off: worlds in the sky cast no shadows |

### 1. Explore coherent hierarchical motion

| The brief says | Status | Evidence |
|---|---|---|
| Investigate how the current world/overview layout represents parent-child systems. | investigated | Overview: `UniverseLayout`, a folder's child folders on one tilted ring. Surface: worlds above their pads, in name order. The two arrangements are unrelated (AD-106) |
| Build on that architecture rather than layering unrelated motion over each view. | verified | The overview turns the layout's own rings about their own normals (`OrbitingUniverse`); the surface turns the composed sky; at time zero both are the old places (Core tests) |
| Explore slow rotation of child systems around their parent. | verified | A ring turns once in 60 to 90 minutes (`CelestialTuning`) |
| Move each child's subtree coherently so its own arrangement remains intelligible. | verified | Subtrees are carried, not turned: `CelestialUniverseTests`; stills at 0, 2, 5, 10 and 40 min |
| Keep orbital distances and stable underlying layout relationships where practical. | verified | Distances to the parent and between siblings constant; order round the ring constant |
| Use varied periods, phases and restrained orbital-plane differences if they improve the scene. | verified for periods and planes; phases not varied | Periods by a hash, 60 to 90 min; planes are the layout's 12 to 34°. Every system starts at the composed place at time zero, so "Off from the start" is today's sky; the layout's start angles already differ. Consequence below (decision 4) |
| Avoid synchronized mechanical movement, excessive intersections or accumulating nested motion that makes distant descendants move too quickly. | verified | No two worlds of the sample overlap at 5 times over 6 h; 4 to 6° a minute also twenty levels down |
| Choose sensible world-unit/time-unit parameters and document their artistic purpose. | verified | `CelestialTuning`: periods as `TimeSpan`, swings as `Degrees`, each with its purpose; `docs/units.md` |
| Expose a small, understandable tuning surface rather than scattering unexplained constants. | verified | One record with nine values; the surface's and the globes' part each switches off alone (test). How near a world may come to the overview's camera is a framing rule and stands in `OverviewFraming` |
| The intended effect is almost imperceptible over seconds but noticeable over a few minutes. | verified in numbers, with a rest; feel awaiting David | 28 to 59 px in the first three minutes. **At each end of a swing the sky rests:** the most a world moves in three minutes falls to 3 px, under 25 px for about a quarter of the time, first about 7 to 11 min after the start |
| Tune by examining the actual scene, not just validating numeric transforms. | verified | Four changes came from looking or measuring in the app: swing 8° to 5°, no shadows from the sky, the belt swings with the sky, close worlds shrink. Every named world's stills at 0 and 5 min were opened |

### 2. Preserve a comfortable local frame

| The brief says | Status | Evidence |
|---|---|---|
| Keep the player's current ground stable and controls predictable. | verified | The ground's transform is the identity on every world visited; nothing in the sky casts a shadow on it (checked on every world, also right after a flight) |
| Do not unintentionally carry the character sideways, rotate the camera, or introduce motion sickness. | verified for character and camera; sickness awaiting David | Ten minutes standing: feet 0.000 mm, camera 0.000 mm and 0.000°. Overview, 40 min: camera 0.0 mm, not turned |
| Initially favor decorative rotation (clouds, atmosphere, rings or suitable details) over rotating walkable terrain beneath the player. | verified; clouds and atmosphere investigated and deferred | No terrain turns. The overview's globes spin. The atmosphere is a featureless rim glow, so turning it shows nothing; there are no clouds, and new cloud art was not made |
| Avoid counter-rotation tricks that create confusing inconsistencies. | verified | A world's basis never turns; only centres move |
| Treat decorative spin and actual orbital position as separate concepts. | verified | `SpinRadians` is read only for the overview's globes |

### 3. Make surface and overview agree

| The brief says | Status | Evidence |
|---|---|---|
| Use a shared authoritative motion model or equivalent consistent transforms. | verified | `CelestialMotion` and one reading of one clock a frame (`CelestialNow`) |
| Surface skies and overview must represent the same moving systems at the same time. | verified, with a choice for David | Measured in one frame on six worlds at 0, 5 and 23 min: within 0.001°. The overview goes round, the surface swings a few degrees by the same phase, so for half of each swing they move in opposite senses (decision 3) |
| Keep labels, selection indicators, launchers, destination directions, connection lines, illustrated glide paths and any relevant culling/picking bounds aligned with moving bodies. | verified | Names 0.00 px off (few stand over worlds on the meadow); clicks at every world in view; belt moons read back from what is drawn, within 0.1 mm of where they are picked; overview marks 0.00 mm, leaders within 0.58 px; trails end 0.0 to 1.5 cm from the touchdown point. Worlds stay within 5° of their pad's bearing; pads do not move |
| Ensure bodies across different hierarchy levels remain spatially coherent. | verified | Child and parent see one geometry from both surfaces (Core test and landings); everything in a sky turns by one angle |
| Repeatedly entering/leaving overview or changing folders must not reset phases, introduce visible jumps, or lose the player's place. | verified | Time runs through all of them; after ten minutes in the overview the feet were 0.00 mm away and the first two surface frames differed by 0.06 % of the height |

### 4. Navigation must work with moving destinations

| The brief says | Status | Evidence |
|---|---|---|
| Check launch planning, flight animation, landing, return navigation, camera framing, telescope/overlook views, selection and overview travel. | verified, one limit | planets-ui1.0, -flows, -route, -travel, -navigation, -lookouts, -hazard, -near-far (2), and overview -sample, -hub, -controls, -navigate, -enter, -attention: 0 failures. The telescope stayed 0.0° off its world over ten minutes. Limit: a world low over the overlook's horizon can set while the telescope is open |
| A flight must arrive smoothly at its moving destination. | verified | Landing step 0.5 to 0.7 % of the height (limit 4 %), up error 0.00°, also at 60 times the speed |
| Choose an appropriate strategy, and explain why it fits this system. | verified | The end of the flight is read from the target as drawn, every frame; not predicted. The world moves about 0.02 m/s in a 1 to 2.5 s flight, the drawn transform is right for any motion, and landing re-expresses that same instant (AD-106) |
| Do not let paths detach, landings teleport, or characters miss their destination. | verified | As above; the world you left is drawn where it was in the landing frame |
| Check asynchronous discovery and new bodies appearing while time advances. | verified | planets-overview-discovery, also started 20 min in: 25 passed, 0 failed each |
| Existing destinations should not jump or rearrange unnecessarily as scanning proceeds. | verified | Core: relayouts at 30 min and in the middle of a glide continuous to 2 mm. Surface: worlds that a listing moves 13.5 m go there with no step over 0.28 m a frame |

### 5. Controls, accessibility and screenshots

| The brief says | Status | Evidence |
|---|---|---|
| Provide a clear Celestial motion setting with at least Off and Subtle. | verified | Settings, Display, Celestial motion; by mouse and by keys in the exported app; also in a 1280×720 window at UI 1.0 and 1.25 |
| Honor an existing reduced-motion preference if one exists; otherwise ensure celestial motion can readily be disabled. | verified in Core; not tried on a system that asks for it | FileScape had none. Windows' wish is honoured for someone who has not chosen; this PC answers "no" |
| Use Subtle as the experimental default only if inspection shows it is comfortable and useful. | awaiting David | Subtle is the default, **provisional**. The pictures show nothing that speaks against it; comfort cannot be seen in pictures. One line changes it (`CelestialMotionSettings.GameDefault`) |
| Report that choice for David's review. | done here | Decision 1 |
| Off should stop the motion without disrupting navigation or causing a sudden scene reset. | verified | Eases to a stop in 2 s where things are, at most 0.02 px a frame; with Off chosen seven minutes in, a flight out, the way back and the overview and its way back work and the worlds hang exactly where they were (now part of the journey) |
| Keep phases and settings behavior predictable. | verified | Subtle goes on from where Off stopped. Started with Off: every world at its usual place |
| Respect pause, background/minimized behavior and the existing screenshot feature. | verified; a really minimised window unknown | There is no pause in FileScape. The window in the background holds the time (journey, with the engine's own message). Dialogs do not, so Settings shows what the choice does |
| A clean screenshot must capture a coherent instant of the moving scene; no mismatched body, label or flight-path frames. | verified | planets-screenshot 179 passed, 0 failed: time, a world, its trail's last bead and its overview place are the same bits at request and at read |

### 6. Evaluate visual quality and performance

| The brief says | Status | Evidence |
|---|---|---|
| Inspect the exported application from the surface of several worlds and in overview, including nested systems, a crowded folder, a repository world, a hazard world and sample data. | verified | Starter Sky (sample), Constellations (crowded), Lantern Workshop (repository), Event Horizon and Debris Field (hazard; the second nested), Long Way Down\Meadow Gate (nested): each from the surface, towards the world above, and in the overview, at 0 and 5 min. All opened, see the README |
| Provide useful short recordings or time-separated screenshots demonstrating the movement. | done | 59 stills, 8 clips |
| A static screenshot alone cannot establish that the motion looks good. | awaiting David | Nobody has watched a clip; single frames of them were looked at |
| Check performance with large discovered systems. | verified at the game's budget; not met at 20,000 | 6,000 worlds: 0 to 0.7 ms a frame more than before this work, the spread between rounds being 0.5 ms. 20,000 (more than the game ever lays out): 0.7 to 1.4 ms more (three rounds). Walking: median 0.04 to 0.09 ms, at most 0.29 ms |
| Use shared transforms, appropriate levels of detail and bounded work where useful. | verified | One sine and cosine per ring; 0.06 to 0.08 ms for 6,000 places; batches as before |
| Do not add independent per-body simulation overhead without justification. | verified | None: no nodes, no state per body beyond its place and fades |
| Keep a way to compare against the current stationary experience. | verified | `--test-celestial=off`, or Off and a restart |
| If an approach looks unattractive or compromises orientation, iterate or disable that aspect rather than treating animation alone as success. | verified | The four changes under section 1 |

### Verification and delivery (the sentences that concern this workstream)

| The brief says | Status | Evidence |
|---|---|---|
| Use focused unit tests first for pure logic (layout transforms, hierarchical motion, time continuity, moving-target navigation calculations, viewport math, state). | verified | `Celestial*Tests`, `OverviewFramingTests` |
| Use a bounded set of real-player/game checks for actual input, visual alignment, flight/landing and rendering. Reuse existing probes where suitable. | verified | One new journey, planets-celestial; the rest are existing ones. With the fixes broken on purpose it fails on each (`variants\broken-on-purpose`) |
| Do not simply loosen thresholds, conceal failures, or rerun the entire suite repeatedly until it happens to pass. | verified | No limit was raised for the motion. One planets-screenshot failure ("Hide quick controls", 2026-12-04 07:28 UTC) in six runs: cause unknown, did not come back |
| Run broader regression checks where shared changes justify them, then stop once sufficient evidence is obtained. Summarize test duration and any remaining qualifications. | verified | On the final app code (`b484aaffaef5`; later commits change documents only): smoke tier once, 336 s, Windows Core 1286 and WSL Core 1285 passed, 0 failed; 15 further journeys once; planets-celestial 254 passed, 0 failed |
| Preserve running apps, user settings and imports. Use isolated fixtures/test profiles. Stage builds if the installed folder is locked. | verified | Staged only; nothing promoted; probes never write preferences; no real desktop input |
| Update durable documentation, implementation status, requirement checklists and pending owner decisions. | done | requirements, decisions (AD-106), architecture, units, playthrough, windows-workflow, implementation-status |
| Retain useful before/after review refs and provide exact Rider comparison ranges. | done | `review/cm-before` (`bcddbdf`) to `review/cm-after` |
| Commit and push completed, verified changes. | done | Merged with the optimised exports and pushed to main |

### What behaves differently for a player

1. The worlds in the sky move, all together, a few degrees there and back; the world above you too, and the belt of small moons.
2. The overview's rings turn. Its order, tilts and distances stay; after ten minutes a ring stands 40 to 60° further round. The world you look at holds still. Small globes turn on their own axis.
3. Settings, Display: Celestial motion (Subtle, Off). Settings scrolls in windows too short for it.
4. Only the world you stand on casts shadows (also with Off).
5. In the overview a world that comes within about six of its own radii of the camera shrinks away, also when you move the view past it.
6. Very deep folder chains draw their worlds in the overview again (names without worlds before).
7. Trails, names, clicks, the telescope and flights follow the moving worlds.

### For David to decide

1. **Subtle as the default?** Look up at the Starter Sky from Lantern Workshop: the largest moving thing in the game.
2. **The overview is no longer a fixed map.** If you miss it, its rings can swing a few degrees as the surface does.
3. **The surface swings there and back while the overview goes round**, so half the time they move in opposite senses. A full turn on the surface would carry worlds away from their pads.
4. **The sky rests for some minutes at each end of a swing**, and all skies rest together 7 to 11 minutes after the start. Spreading the rests is possible, but a launch with Off would then no longer show the usual places.
5. **The belt of small moons** no longer circles by itself: from a world below it passed four times too fast.
6. **A large folder tree:** beside a small world in the overview a neighbour can pass faster than the limit at moments (4.6 px/s in the worst of 59 views of a made-up tree; limit 3). Longer periods would slow everything.
7. **New cloud art**, if you want more to turn.

### Changed by the living surface sky (2026-12-04, [brief](living-surface-sky.md), AD-107)

David's playtest of this build changed the agreed design. The rows above stand as the record of what was delivered then;
where they conflict with the list below, the list wins. The new delivery record is [living-surface-sky-checklist.md](living-surface-sky-checklist.md).

| Agreed design now | Replaces above |
|---|---|
| **The overview's motion is accepted** ("perfect": perceptible, gently animated, comfortable for selection). Its orbits are kept bit for bit; only its globes spin faster (12-24 min instead of 30-60, with a pattern tilt so the turn shows), and its starry backdrop holds still while it is open (it turned 1°/min on its own; found in review, D10 of the living-sky checklist). | Goal row 1 for the overview; decision 2 (the overview stays a moving map) |
| **Surface and overview rates may differ on purpose.** The surface has its own reading of the clock (`SurfaceSeconds`), held while the overview is open; the overview runs at 1x whether shown or not. | Section 3, "Surface skies and overview must represent the same moving systems at the same time" and its CMOT-8 measurement; decision 3 |
| **Surface motion needs stronger perceptual visibility:** visibly alive within a second or two of deliberate watching, still calm. The swing (5°, there and back, with rests) is gone: the sky wheels about the world above at 12°/min, crown worlds keep station on small never-resting loops and spin on their own axes. | Section 1, "almost imperceptible over seconds"; CMOT-4's surface limits (≤ 0.45 px/s, 25 px after 3 min); decision 4 (the rests) and 5 (the belt now orbits its own ring when it clears the crown) |
| **The surface exposes the broader discovered universe:** the overview's layout of what is discovered hangs in the sky as halos round the bodies that lead to it, at true angular size, with level of detail and clusters. | The far scatter of up to 120 unnamed spheres (removed) |
| **Ordinary distant labels are contextual:** a far world is named only on hover, selection, `]`/`[` focus or as a trip's destination. Pad names, the way back and the crown's look-at names are unchanged. | — (new) |
| **Off stops the stars too.** | Section 5, "Off should stop the motion": the stars kept their own turn under Off (PLANET-60) |
| A double-click on a world in the sky acts on the first click's world for 0.6 s. | "A double-click on a world's disc in the sky picks again at the second click" (below): fixed |

### Seen on the way, older than this work, not changed

- Faint rectangles (32-pixel blocks) on ground and worlds near or behind a small lamp: the traveller's lantern, the telescope's light. `app/Shaders/planet_toon.gdshader` adds its shade for every lamp of a screen tile, also beyond the lamp's reach (line 62 lacks `ATTENUATION` for lamps). Cause read from the code; a fix was not tried.
- A Hazard World's caution text stays over the overview, and over the next world, if you leave within seconds of arriving.
- A double-click on a world's disc in the sky picks again at the second click.
