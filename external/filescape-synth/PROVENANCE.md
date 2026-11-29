# FileScape Synth: vendored snapshot

This folder is a read-only copy of [FileScape Synth](https://github.com/djenning90/filescape-synth) (private while it is unpublished), the
standalone synthesizer extracted from FileScape. FileScape builds it from here, so a public FileScape checkout needs
no credentials, no sibling checkout and no prebuilt binaries. **Do not edit these files**: fix the upstream, then run
`tools/update-synth.sh <ref>`, which replaces this folder and rewrites this file and `SHA256SUMS`.
`tests/FileScape.Core.Tests/SynthSnapshotTests.cs` fails when a file differs from the manifest.

| | |
|---|---|
| Upstream | https://github.com/djenning90/filescape-synth |
| Commit | `dcab1a3ceb67355d5119c7c15d4203238107685d` |
| Commit date | 2026-11-29T14:52:11-08:00 |
| Version | 0.1.0 |
| Fetched from | a local clone of the upstream (SYNTH_UPSTREAM), at the same commit |
| Paths | `LICENSE` `CREDITS.md` `Directory.Build.props` `src/FileScape.Synth` `godot/SynthPlayer.cs` |
| Licence | MIT (`LICENSE`), Copyright (c) 2026 David Jennings |
| Manifest | `SHA256SUMS`: every file here except itself |

How FileScape uses it: `src/FileScape.Core/FileScape.Core.csproj` references `src/FileScape.Synth/FileScape.Synth.csproj`;
`app/FileScape.App.csproj` compiles `godot/SynthPlayer.cs` into the app (Godot C# nodes compile inside the Godot project).
The synth's own `Directory.Build.props` applies here, not FileScape's root one. When the synth is published as a
package, FileScape switches to a `PackageReference` with a lock file and this folder and the script are removed.
