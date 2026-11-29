# Screenshot capture implementation brief

Status: implemented (2026-11-29); see [implementation status](../implementation-status.md), "Screenshot capture
(2026-11-29)", and requirements SHOT-01..13. Owner: David Jennings. Date: 2026-11-29.

## Outcome

David can compose a view in FileScape, press a visible screenshot button or keyboard shortcut, and get a clean image
on the clipboard and as a PNG file without configuring anything. The experience supports rapid successive captures.

## Required behavior

1. A discoverable, compact screenshot control and a documented, nonconflicting shortcut. Respect the existing input
   ownership rules: typing in a field or using a modal must not accidentally trigger game commands.
2. Capture the rendered application viewport at its current output resolution. Exclude desktop/window borders.
   Hide the complete interface for the captured frame: toolbar, screenshot control, HUD, screen-space labels, panels,
   menus, tooltips, old toasts, and capture feedback. Keep scene objects, traveller, lighting, and scenery unchanged.
3. Pause player movement and camera movement for the capture instant; obtain a fully rendered clean frame. Restore
   the previous interface, input ownership, movement/pause state, and camera state promptly, even on failure. Do not
   freeze the application while files are encoded or the clipboard is busy. Do not deliberately interrupt music.
4. Send the same captured image to a unique PNG file and the clipboard as an actual pasteable image, not a filename,
   file attachment, or text path. Clipboard access should use the platform's appropriate thread/apartment.
5. Default to a FileScape screenshot subfolder in the OS-resolved Pictures/Screenshots location. Create it lazily.
   Add a saved setting showing the resolved destination, a folder chooser, and a reset-to-default action. Handle
   redirected Pictures folders and Unicode paths; never hardcode a user profile. If the platform location is unavailable,
   choose and disclose a sensible writable user location. Do not silently redirect an explicitly configured invalid path.
6. A short, unobtrusive result message reports saved/copied status and offers a useful way to open the output folder.
   Report partial success accurately: a clipboard failure must not lose a saved file, or vice versa. Preserve settings.
7. For each new capture, suppress all earlier capture notifications before acquiring its frame. Prevent stale async
   completions from restoring notifications during a later capture. Support a rapid burst with distinct output files,
   deterministic clipboard ordering, and no dropped requests hidden behind a success message. Serialize or queue as
   appropriate; never overwrite a file or retain an unbounded queue of full-resolution image buffers.
8. Apply the same capture service across Planets, Overview, and the retained legacy views. Keep this first slice small
   enough to understand: a free-camera photo editor, image filters, and a full photo-mode UI are deferred.

## Implementation and evidence

Follow CLAUDE.md, development-methodology.md, code-documentation.md, and long-term-direction.md. Allocate stable
requirement IDs using the repository's conventions. Document what changed and why, settings, and the controls.

Use unit tests for naming/collision behavior, destination resolution, queue/notification ordering, and restoration
policy where those rules can be tested without rendering. Keep desktop checks targeted: an actual image pasted into
an ordinary image-capable application, matching PNG content/dimensions, a rapid burst with a notification already
visible, captures with a panel open, Planets/Overview/one legacy view, a changed Unicode output path retained after
restart, and file/clipboard failures. Ensure closing while work is pending still exits normally. Test on sample data
and owned fixtures. Avoid repeated whole-suite runs without a new impact-based reason.

Commit completed work and push it to origin under David's standing authorization. Stage and verify a playable build
through the existing delivery workflow, preserve running user instances, and report any installation blockage with
the exact staged path. Do not publish a new GitHub release or tag in this assignment. Return a checklist that accounts
for every requirement, distinguishes implementation from demonstration, and calls out anything unfinished.
