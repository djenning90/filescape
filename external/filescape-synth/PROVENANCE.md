# FileScape Synth: vendored snapshot

This folder is a read-only copy of [FileScape Synth](https://github.com/djenning90/filescape-synth) (private while it is unpublished), the
standalone synthesizer extracted from FileScape. FileScape builds it from here, so a public FileScape checkout needs
no credentials, no sibling checkout and no prebuilt binaries. **Do not edit these files**: fix the upstream, then run
`tools/update-synth.sh <ref>`, which replaces this folder and rewrites this file and `SHA256SUMS`.
`tests/FileScape.Core.Tests/SynthSnapshotTests.cs` fails when a file differs from the manifest.

| | |
|---|---|
| Upstream | https://github.com/djenning90/filescape-synth |
| Commit | `1f7437cc6accf09555852e4abdc0809f1ba39778` |
| Commit date | 2026-12-01T11:45:23-08:00 |
| Version | 0.6.0 |
| Paths | `LICENSE` `CREDITS.md` `Directory.Build.props` `src/FileScape.Synth` `banks/FileScapeMusic/src` `banks/FileScapeMusic/README.md` `godot/SynthPlayer.cs` |
| Licence | MIT (`LICENSE`), Copyright (c) 2026 David Jennings |
| Manifest | `SHA256SUMS`: every file here except itself |

How FileScape uses it: `src/FileScape.Core/FileScape.Core.csproj` references the engine,
`src/FileScape.Synth/FileScape.Synth.csproj`, and FileScape's own music, the optional bank
`banks/FileScapeMusic/src/FileScape.Synth.FileScapeMusic.csproj` (FileScape includes it explicitly; see its README);
`app/FileScape.App.csproj` compiles `godot/SynthPlayer.cs` into the app (Godot C# nodes compile inside the Godot project).
The synth's own build settings apply here, not FileScape's root ones: the engine folder carries its own
`Directory.Build.props` (with guards against a host's targets, central package management and editorconfig), which the
snapshot's root `Directory.Build.props` imports for the bank. When the synth is published as a
package, FileScape switches to a `PackageReference` with a lock file and this folder and the script are removed.
