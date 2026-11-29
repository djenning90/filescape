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
