# Pending playtest feedback

User observations to carry into future Claude assignments. These are not claims that fixes have been implemented.

## Compact controls strip — 2026-11-29

David finds the small startup legend of key commands helpful and cannot discover a way to bring it back after it
vanishes. Make that same compact strip available again on demand, rather than requiring a restart or substituting
only the full Help panel. It should remain useful while playing and be consistent across applicable experiences.

Source check: `Hud.PlanetsHintText` supplies the pictured strip. The first-run hint dismisses after 60 seconds,
after movement plus flight, or when Help opens. The toolbar's Key (K) control toggles the visual-encoding legend,
which is a different feature. F1 opens full Help, not this compact reminder.

Proposed interaction for the next assignment: a clearly named Help action such as "Show quick controls" to bring
back the strip, with a discoverable way to dismiss it again. A persistent/pinned option could be useful, but David
has not yet specified that preference. Respect input ownership and screenshot-interface hiding.

Status: recorded; implementation pending. Include in the next consolidated Claude prompt.

## Screenshot capture owner playtest — 2026-11-29

David performed a quick, superficial manual check and reports that capture looks good:

- The camera button is visible and usable.
- Screenshot files were saved in the screenshots folder.
- The capture feedback provides a useful way to reach the file quickly.
- Pasting a captured screenshot into Paint worked.
- A capture taken during a dynamic interplanetary jump/transfer worked.

These are owner-reported passes for the exercised flows, not a comprehensive acceptance run. The exact build and
save path were not stated. This does not independently establish Pictures redirection, opening a real Explorer
window, high-resolution shutdown behavior, or rapid-burst edge cases.

Optional visual polish: the camera glyph is tiny and difficult to recognize. David would welcome a larger, clearer
camera icon, potentially a proper image/vector icon rather than an emoji. Right-aligning it near a corner is another
possibility, not a settled layout requirement. David does not feel strongly about the specific treatment.
Keep this separate from functional completion and the request to summon the compact controls strip again.

## Synth playground: tempo and external music — 2026-11-30

Owner observations, not yet reproduced independently:
- Changing the palette changed the apparent tempo; returning to the original palette did not restore the original
  speed. Investigate palette transitions, tempo state, and remembered clocks rather than assuming this is intentional.
- Moving the tempo slider seemed to have no effect on the music playing. Source inspection confirms the current
  TempoScale setter preserves an active deck's clock and applies its setting when music next starts; PlayScore's
  supplied scores do not use TempoScale. This explains part of the UI mismatch, not the palette round-trip symptom.
- The playground lacks Canon in D in its music list. The Canon currently runs as a separate example; owner would
  like a more unified experience for trying music beyond the FileScape catalogue.
- Owner values a general playground that can play supplied music without requiring the FileScape compositions.
  Explore local score/MIDI import and eventually optional external sources. This is product direction to scope,
  not authorization to scrape or bundle third-party catalogues and not a requirement already implemented.

Developer-facing explanation requested: describe the independent .NET library and adapters, own-score scheduling,
per-note expression, mixer controls, offline rendering/examples, dependency checks, and reproducible integration.
Do not imply MIDI import, general live note input, or removal of bundled compositions from the assembly already exists.

Addressed 2026-12-01 (synth 0.5.0, [checklist](briefs/synth-standard-music-import-checklist.md)): the palette/tempo
report was reproduced (the slider's value reached the music only when a palette change started a new world) and fixed
(tempo reaches the music playing at its next beat; the player's palette changes the key in place); the player lists a
licensed Canon (Mutopia, CC BY 4.0) and opens MIDI files and links; the bundled compositions are an optional bank.
Not yet heard by David.

## Synth player: articulation and live music display — 2026-12-01

David's manual impression of the 0.5 player is positive: internet MIDI downloads, hierarchical lists of available/
downloaded/FileScape music, and metadata/structure views are useful. Classical dynamics are audible and make the
performance feel more realistic. He reports that note attacks sound muted/indistinct, with sustain and release more
apparent, and asks whether full ADSR is modeled. This auditory observation is not yet diagnosed.

Source inspection: SynthEngine's voices already have Attack, Decay, Sustain and Release parameters. Its state machine
has Attack/Decay/Release stages; decay approaches the sustain level, so a separately named Sustain stage is not needed.
NoteShape exposes per-note Attack and Release, brightness and reverb, but not per-note Decay or Sustain. Investigate
instrument voicing, short notes interrupted during attack, envelope routing and public controls before proposing a
replacement ADSR implementation. Preserve existing default FileScape sound unless a deliberate audible change is agreed.

Potential next milestone: useful developer-facing envelope/articulation controls with understandable units and curves,
instrument audition/short dry-note comparisons, velocity response, and real imported-music examples demonstrating the
attack. Do not claim a diagnosis or improvement from waveform tests alone; listening remains necessary.

Additional creative direction: show notes within musical bars as the music plays. David is interested in trying this,
including conventional notation if practical. A synchronized piano roll with track colors, bar/beat lines and a playhead
is a useful first representation; staff notation needs explicit handling of MIDI's missing notation information. This
is a proposal to scope, not a claim of a feature already implemented or a decision that piano roll replaces notation.

## Synth 0.6: timbre identity and time zoom — 2026-12-01

David likes the synth's sound, examples and musical note renderer. He hears little difference between Classic (0.5) and Expanded (0.6), and the numbers look like a scale rather than release labels. Some beautiful Classic bells/chimes sound string-like in Expanded. He expected improved articulation/dynamics while preserving instrument identity. A reported notice that Expanded is louder adds confusion. Changing the piano roll's time scale sometimes shifts the content right and leaves a large blank area on the left. He tested the player, not this iteration in FileScape. These are owner observations, not independently reproduced defects.


Source inspection confirms separate mapping editions (Classic/Expanded) and render voicing (Classic/Expressive). Expanded retains the explicit chromatic-percussion bell mappings; no root cause for the audible change is established. Investigate the exact source programs and resolved voices, including historical approximations. See [correction brief](briefs/synth-timbre-mapping-zoom-corrections.md).
