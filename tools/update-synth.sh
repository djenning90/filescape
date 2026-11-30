#!/usr/bin/env bash
# Replaces the vendored FileScape Synth snapshot (external/filescape-synth/) with the upstream repository at REF.
#   tools/update-synth.sh REF          REF: a commit, tag or branch of the upstream (a full commit SHA is recorded)
#   SYNTH_UPSTREAM=URL-or-path tools/update-synth.sh REF   fetch from somewhere else (a local clone works)
#
# What it does: clones the upstream into a temporary folder (no credentials of its own: a private upstream needs the
# maintainer's git credentials), exports only the snapshot paths below at REF with `git archive`, replaces
# external/filescape-synth/ with them, and writes PROVENANCE.md (upstream, commit, date, version, paths) and SHA256SUMS
# (every file's SHA-256). tests/FileScape.Core.Tests/SynthSnapshotTests.cs checks the manifest, so a hand edit to the
# snapshot fails the tests: fixes go upstream first and come back through this script, one reviewed commit each.
#
# Why it exists (AD for the synth extraction, 2026-11-29): FileScape's public build must not need the private upstream,
# a sibling checkout, credentials or committed binaries, and there must be one synth implementation. A normal build or
# test never runs this script; only a maintainer updating the pin does. When the synth is published as a package, this
# script and the snapshot are replaced by a PackageReference with a lock file.
#
# What a change must preserve: the snapshot holds only SNAPSHOT_PATHS (library source, the Godot adapter's source, the
# licence, credits and the synth's own Directory.Build.props, which keeps FileScape's root build settings out of it);
# PROVENANCE.md is a pure function of the upstream commit (no wall-clock time, and not where it was fetched from: a
# URL and a local clone at the same commit give the same bytes, so the manifest and the snapshot diff change only with
# the code); it refuses to overwrite uncommitted changes to the snapshot.
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
DEST="$REPO/external/filescape-synth"
UPSTREAM_URL="https://github.com/djenning90/filescape-synth"
UPSTREAM="${SYNTH_UPSTREAM:-$UPSTREAM_URL.git}"
SNAPSHOT_PATHS=(LICENSE CREDITS.md Directory.Build.props src/FileScape.Synth godot/SynthPlayer.cs)

ref="${1:-}"
[[ -n "$ref" && "$ref" != -* ]] || { sed -n '2,4p' "$0"; exit 2; }

if [[ -d "$DEST" ]] && [[ -n "$(git -C "$REPO" status --porcelain -- external/filescape-synth)" ]]; then
  echo "update-synth: external/filescape-synth has uncommitted changes; commit or discard them first" >&2
  exit 1
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
git clone --quiet --no-checkout "$UPSTREAM" "$tmp/upstream"
sha="$(git -C "$tmp/upstream" rev-parse --verify "$ref^{commit}")"
date="$(git -C "$tmp/upstream" show -s --format=%cI "$sha")"
version="$(git -C "$tmp/upstream" show "$sha:Directory.Build.props" | sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' | head -1)"
[[ -n "$version" ]] || { echo "update-synth: no <Version> in the upstream's Directory.Build.props at $sha" >&2; exit 1; }

mkdir "$tmp/snapshot"
git -C "$tmp/upstream" archive --format=tar "$sha" -- "${SNAPSHOT_PATHS[@]}" | tar -x -C "$tmp/snapshot"
for p in "${SNAPSHOT_PATHS[@]}"; do
  [[ -e "$tmp/snapshot/$p" ]] || { echo "update-synth: $p is missing upstream at $sha" >&2; exit 1; }
done

# Where it was fetched from is printed, never recorded: the commit identifies the content (a machine path would also
# leak into the repository).
case "$UPSTREAM" in
  http*://*|git@*|ssh://*) source_note="$UPSTREAM" ;;
  *) source_note="a local clone of the upstream (SYNTH_UPSTREAM)" ;;
esac

paths_md="$(printf '`%s` ' "${SNAPSHOT_PATHS[@]}")"; paths_md="${paths_md% }"
cat > "$tmp/snapshot/PROVENANCE.md" <<EOF
# FileScape Synth: vendored snapshot

This folder is a read-only copy of [FileScape Synth]($UPSTREAM_URL) (private while it is unpublished), the
standalone synthesizer extracted from FileScape. FileScape builds it from here, so a public FileScape checkout needs
no credentials, no sibling checkout and no prebuilt binaries. **Do not edit these files**: fix the upstream, then run
\`tools/update-synth.sh <ref>\`, which replaces this folder and rewrites this file and \`SHA256SUMS\`.
\`tests/FileScape.Core.Tests/SynthSnapshotTests.cs\` fails when a file differs from the manifest.

| | |
|---|---|
| Upstream | $UPSTREAM_URL |
| Commit | \`$sha\` |
| Commit date | $date |
| Version | $version |
| Paths | $paths_md |
| Licence | MIT (\`LICENSE\`), Copyright (c) 2026 David Jennings |
| Manifest | \`SHA256SUMS\`: every file here except itself |

How FileScape uses it: \`src/FileScape.Core/FileScape.Core.csproj\` references \`src/FileScape.Synth/FileScape.Synth.csproj\`;
\`app/FileScape.App.csproj\` compiles \`godot/SynthPlayer.cs\` into the app (Godot C# nodes compile inside the Godot project).
The synth's own \`Directory.Build.props\` applies here, not FileScape's root one. When the synth is published as a
package, FileScape switches to a \`PackageReference\` with a lock file and this folder and the script are removed.
EOF

(cd "$tmp/snapshot" && find . -type f ! -name SHA256SUMS -printf '%P\n' | LC_ALL=C sort | xargs -d '\n' sha256sum > SHA256SUMS)

rm -rf "$DEST"
mkdir -p "$(dirname "$DEST")"
mv "$tmp/snapshot" "$DEST"
echo "update-synth: external/filescape-synth is now $UPSTREAM_URL at $sha (version $version, $(wc -l < "$DEST/SHA256SUMS") files; fetched from $source_note)"
echo "update-synth: next: tools/fs.sh build && tools/fs.sh test-wsl, review the diff, commit it as one change"
