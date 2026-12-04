# Checklist: synth timbre, mapping clarity and piano-roll corrections

This is the delivery record for [the brief](synth-timbre-mapping-zoom-corrections.md), dated 2026-12-01.

**Work and refs:**
- The work is in the private synth repository: `review/tm-before` (8787af8) → `review/tm-after` (a4c1c10, main, pushed). Per-slice branches are `review/tm-map`, `review/tm-player` and `review/tm-zoom`.
- FileScape is unchanged apart from this record. The fixes touch only the MIDI performer, the player, the CLI text and the docs. The engine (`src/FileScape.Synth`) and the bank are byte-identical, so FileScape's pin, golden file and builds need no update: `git diff 8787af8..a4c1c10 -- src/FileScape.Synth banks` is empty.

**Evidence and verification:**
- Evidence is in `%LOCALAPPDATA%\FileScape\evidence\2026-12-01-timbre\`; start with `README.md`.
- **Listening:** nobody has listened to any clip. All statements below come from tests, hashes, metrics or screenshots, and are labelled demonstrated, provisional or unknown.
- **Runnable player:** `C:\Users\David\AppData\Local\FileScape-synth\playground-20261202-023501\FileScapeSynthPlayground.exe`. To rebuild it: `tools/playground.sh export` in the synth repository.
  - Its smoke run passed 92 checks with 0 failures (`smoke-20261202-023637`).
  - An earlier run of the same exe failed one timing check under machine load: a frame read 57 ms against a 50 ms limit. The rerun passed.

## Diagnosis (what was established, and how)

**Bells and chimes heard as string-like (demonstrated by tables and metrics, not by ear):**
- Across all 128 programs and 47 drum keys in both editions, one bell-like part changed character: GM 94 *Pad 6 (metallic)* (code program 93), used by *Gods of Trance* tracks 4–5.
- Classic played it on Glass, a struck bell. Expanded moved it to SawPad: stacked saws that swell over 294 ms with 12 harmonics, which plausibly reads as string-like.
- Every dedicated bell program plays the same instrument in both editions: Celesta, Glockenspiel, Music Box, Vibraphone, Tubular Bells and Tinkle Bell.
- String inference and the Auto kit were ruled out. Constructed files with program switches within a channel, shared channels and orchestral mixes never changed a non-strings lane.

**Second cause (demonstrated):** imported bells played darker under the Expressive voicing.
- Its velocity-brightness curve is centred on FileScape's generator velocity of 0.8.
- Imported MIDI velocity is squared, (v/127)², so typical MIDI velocities fall well below that centre.
- As a result, Glass's strike measured 16–25% darker, with half the shimmer.

**Third path (demonstrated as a code path; whether David hit it is unknown):** a per-track shape set while a track played one instrument stayed active after a mapping change gave the track another.

**Loudness (demonstrated):**
- The "louder" claim was a stale paragraph in the synth's `docs/midi-import.md`. It was written before the strings were rebalanced: "0 to +3.3 LU louder ... no headroom left".
- Measured instead, Classic+Classic against Expanded+Expressive:
  - 30 s excerpts: −0.8 to +1.1 LU, in both directions.
  - Voicing alone: about ±0.4 LU.
  - On the electronic files, Auto choosing the electronic kit explains the rise.
- The limiter never engaged; the highest peak was −3.15 dBFS. The new strings peak 3.4–5.7 dB lower at the same loudness.
- Some replaced instruments are louder per note: synth basses +5.4 and +5.6 LU, synth pads +4 LU.

**Piano-roll jump (demonstrated in a harness and in the real player):**
1. The left edge was allowed to go a quarter of the window before 0 s, so zooming in near the start left a blank band.
2. The toolbar zoom re-followed after anchoring, and the per-frame follow re-pinned the view even while paused.
3. Follow gave up once the window was as long as the piece, so the hidden end stayed hidden.
4. In live music, a zoom-out pushed the playhead off the right edge.

## Requirements

| # | Requirement (brief) | Status | Evidence |
|---|---|---|---|
| 1.1 | Reproduce on examples and controlled fixtures; same position, tempo, velocity, mixer and effects | Demonstrated | CLI renders at fixed gain, seed and voice pool; `bells-pad6`, `bells-dynamics`, `hashes.txt` |
| 1.2 | Mapping and voicing tested independently, all four combinations | Demonstrated | Four-combination renders of every fixture (`bells-pad6/hashes.txt`, `loudness-ab`) |
| 1.3 | Trace programs, resolved instrument, inference, overrides, envelope, filters and effects | Demonstrated | Diagnosis in the delivery notes, above |
| 1.4 | Include the FileScape bank | Demonstrated | Its only comparison control is the voicing. Its bells keep a 5 ms rise and their T60 (4.97 s toll), with no added layers |
| 1.5 | Bells keep their struck, ringing identity | Demonstrated (metrics) | Pad 6 now plays Glass held like a pad: 10 ms rise, metallic onset at 1.4× plain glass. Imported bells are centred so MIDI 90 is within ±5% of Classic's onset brightness. `MappingIdentityTests` (a struck or ringing Classic part stays struck or ringing) and `StruckBrightnessCentringTests` |
| 1.6 | Keep intentional string and electronic coverage; don't rewrite correct sources | Demonstrated | Only program 93 changed. 89, 90 and 95 stay SawPad (saw sources), and 92 (bowed glass) stays bowed; the reasons are in `midi-import.md` |
| 1.7 | A per-track choice to keep the preferred sound | Demonstrated (unit tests and smoke) | A track whose other mapping differs shows "(Classic: …)". Play on offers "Classic mapping's instrument (…)", which re-performs that track exactly as the other mapping plays it; exact-render tests run both directions under both voicings |
| 1.8 | Mapping vs voicing distinguished; no release numbers as labels | Demonstrated (screenshots and tests) | Labels "Instrument mapping: Expanded (newer instruments) / Classic (original stand-ins)" and "Render voicing: Expressive / Classic (original)". Info and the CLI report them on separate lines, and the tooltips say what each control changes. The enum names and CLI flags are unchanged |
| 1.9 | Expose the source program and resolved instrument | Demonstrated | Track rows, tooltips and the Sound tab's track list |
| 1.10 | Fix state leakage | Demonstrated (unit tests) | A track shape remembers its instrument ("kept for Saw pad, not applied to Glass", with Apply or Reset). The voicing is a player preference and no longer resets on each piece. A voicing change re-performs the piece and re-plans the voice pool |
| 2.1 | Find the louder claim and correct blanket claims | Demonstrated | The `midi-import.md` Gain section is rewritten with measured tables. `sound-tips.md` gains "Comparing mappings and voicings fairly" |
| 2.2 | Matched loudness compared, uncompensated reported separately, including peaks and the limiter | Demonstrated | `loudness-ab` (gain on B only) and its CSVs. The limiter result is shown for the CLI path only; the player at user gain is not measured |
| 2.3 | No gain boost and no flattened dynamics | Demonstrated | No level was changed. Centring keeps 127 > 90 > 40 |
| 2.4 | Short dry and musical A/B clips; say whether listened | Delivered; **not listened** | `loudness-ab/notes`, `loudness-ab/music` |
| 3.1 | Reproduce toolbar and pointer zoom: playing and paused, follow on and off, start, middle and end, imported and live | Demonstrated | `RollZoomFollowTests` (18 cases). Smoke checks on the exported player: a zoom near the start while playing, a zoom while paused with follow on, and zoomed out fully |
| 3.2 | Consistent anchors; follow and zoom don't fight; no large pre-roll | Demonstrated | The toolbar anchors at the playhead (or the middle if it is out of view) and the pointer at the pointer. One move per zoom; follow never moves a still playhead. The edge margin is 2%. Screenshots before and after `06` |
| 3.3 | Playback position and timing unchanged | Demonstrated | The roll model changes only the view; the smoke timing and seek checks pass |
| 3.4 | Resize, fit, pan and follow still work | Demonstrated | Unit tests and smoke |
| 4.1 | Focused unit tests | Demonstrated | Full synth suite: 1489 passed and 4 failed of 1505. The 4 are the known load-sensitive cost and allocation tests, which also fail on unchanged main and pass when run alone. **Corrected 2026-12-04:** only two were load-sensitive (timing). The other two were real allocations, because a solution build compiled the bank as Debug; both kinds are fixed in the synth at `416c679` |
| 4.2 | Bounded real-player check, audio and screenshots | Demonstrated | Smoke run 92/0 on the exported exe; `screenshots` |
| 4.3 | Classic compatibility | Demonstrated | Whole-piece Classic+Classic renders of all 7 fixtures are byte-identical to 8787af8 |
| 4.4 | Docs and checklist | Done | Synth `docs/midi-import.md`, `sound-tips.md`, `player.md`, `playground/README.md`, CHANGELOG "Unreleased (after 0.6.0)"; this file |
| 4.5 | FileScape dependency only if shared sound changed | Not needed | Engine and bank unchanged |
| 4.6 | Commit and push; review refs | Done | Synth main a4c1c10 pushed with `review/tm-*`; FileScape main pushed with this record |

## Behaviour changes to know about

- **Play on re-performs the piece.** On an imported piece, choosing an instrument in Play on now performs the piece again, as a mapping change does. This keeps the chosen instrument's brightness exact. The engine switches at once, and the re-performed notes follow a moment later.
- **Instrument-wide brightness does not reach imported bells at Expressive.** At Expressive, imported Bell, Glass and Marimba notes carry their own brightness (the centring), so the Sound tab's "this instrument, everywhere" Brightness no longer reaches them. A track's Brightness still works. This is documented in the tooltip and guides, and pinned by a test.
- **A zoom that hides the playhead turns Follow off.** Otherwise the next frame would undo the zoom.

## Decisions for David

1. **Listen.** Compare *Gods of Trance* tracks 4–5 (`bells-pad6`) and the bell dynamics clips. The held glass for Pad 6 is louder per note than the struck glass (+3.9 LU dry; the whole piece is +1.1 LU over Classic+Classic). Lowering its sustain (0.4 → 0.3) is the remedy if it is too loud.
2. **Loud replacements.** Should the louder-per-note Expanded replacements (synth basses 38/39, synth pads 89/90/95) be balanced to the instruments they replace, as the strings were? No levels were changed.
3. **Follow after zoom.** Confirm that a zoom which hides the playhead should turn Follow off.
4. **Live window.** At a 60 s live window early in a session, most of the roll is empty to the right. Should it be capped at "music so far + 2 s"?
5. **Release and reverb.** The Expressive Bell and Glass also ring shorter (T60 −20 to −27% on short notes) and get less reverb send. This is unchanged here; keep it or restore Classic's release after listening.
