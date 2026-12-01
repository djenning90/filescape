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
# the code); it refuses to overwrite uncommitted changes to the snapshot; it never leaves external/filescape-synth half
# replaced: the new snapshot is assembled and checked in a staging folder beside it (same filesystem) and swapped in by
# two renames at the end, so any failure before that leaves the old snapshot exactly as it was (review-hardening, 2026-11-30).
# A commit fetched from a local clone must be on one of that clone's remote-tracking branches of the published upstream
# (it is recorded under the upstream's URL); SYNTH_ALLOW_UNPUBLISHED=1 vendors it anyway and says so in PROVENANCE.md.
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
DEST="$REPO/external/filescape-synth"
UPSTREAM_URL="https://github.com/djenning90/filescape-synth"
UPSTREAM="${SYNTH_UPSTREAM:-$UPSTREAM_URL.git}"
SNAPSHOT_PATHS=(LICENSE CREDITS.md Directory.Build.props src/FileScape.Synth banks/FileScapeMusic/src banks/FileScapeMusic/README.md godot/SynthPlayer.cs)

ref="${1:-}"
[[ -n "$ref" && "$ref" != -* ]] || { sed -n '2,4p' "$0"; exit 2; }

if [[ -d "$DEST" ]] && [[ -n "$(git -C "$REPO" status --porcelain -- external/filescape-synth)" ]]; then
  echo "update-synth: external/filescape-synth has uncommitted changes; commit or discard them first" >&2
  exit 1
fi

tmp="$(mktemp -d)"
# The staging folder lives beside the snapshot so the final swap is a rename on one filesystem.
stage="$REPO/external/.filescape-synth.update-$$"
trap 'rm -rf "$tmp" "$stage" "$stage.old"' EXIT
git clone --quiet --no-checkout "$UPSTREAM" "$tmp/upstream"
# A branch other than the default exists only as origin/<name> in a fresh clone (SI-1).
sha="$(git -C "$tmp/upstream" rev-parse --quiet --verify "$ref^{commit}" || git -C "$tmp/upstream" rev-parse --quiet --verify "origin/$ref^{commit}" || true)"
[[ -n "$sha" ]] || { echo "update-synth: '$ref' is not a commit, tag or branch of the upstream ($UPSTREAM)" >&2; exit 1; }

# SI-3: from a local clone, the commit must be published (on a remote-tracking branch of the upstream in that clone),
# because PROVENANCE.md records it under the upstream's URL.
unpublished=""
case "$UPSTREAM" in
  http*://*|git@*|ssh://*) ;;
  *)
    origin_url="$(git -C "$UPSTREAM" remote get-url origin 2>/dev/null || true)"
    if [[ "${origin_url%.git}" != "$UPSTREAM_URL" ]] || [[ -z "$(git -C "$UPSTREAM" branch -r --contains "$sha" 2>/dev/null | grep -E '^\s*origin/' || true)" ]]; then
      if [[ "${SYNTH_ALLOW_UNPUBLISHED:-}" == 1 ]]; then
        unpublished=" (not on the published upstream when vendored: SYNTH_ALLOW_UNPUBLISHED)"
      else
        echo "update-synth: $sha is not on a remote-tracking branch of $UPSTREAM_URL in that clone (push it first, or set SYNTH_ALLOW_UNPUBLISHED=1)" >&2
        exit 1
      fi
    fi
    ;;
esac
date="$(git -C "$tmp/upstream" show -s --format=%cI "$sha")"
# The version: from 0.6 the engine folder's own Directory.Build.props carries it (the copy-out engine folder; the root
# file only imports it); older commits kept it in the root file.
version_of() { git -C "$tmp/upstream" show "$sha:$1" 2>/dev/null | sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' | head -1; }
version="$(version_of src/FileScape.Synth/Directory.Build.props)"
[[ -n "$version" ]] || version="$(version_of Directory.Build.props)"
[[ -n "$version" ]] || { echo "update-synth: no <Version> in the upstream's src/FileScape.Synth/Directory.Build.props or Directory.Build.props at $sha" >&2; exit 1; }

rm -rf "$stage"; mkdir -p "$stage"
git -C "$tmp/upstream" archive --format=tar "$sha" -- "${SNAPSHOT_PATHS[@]}" | tar -x -C "$stage"
for p in "${SNAPSHOT_PATHS[@]}"; do
  [[ -e "$stage/$p" ]] || { echo "update-synth: $p is missing upstream at $sha" >&2; exit 1; }
done

# SI-4: the licence row comes from the vendored LICENSE itself; anything but an MIT licence stops the update.
head -1 "$stage/LICENSE" | grep -qx 'MIT License' || { echo "update-synth: the upstream LICENSE at $sha is not the MIT licence; stopping" >&2; exit 1; }
copyright="$(grep -m1 -E '^Copyright' "$stage/LICENSE" || true)"
[[ -n "$copyright" ]] || { echo "update-synth: no Copyright line in the upstream LICENSE at $sha" >&2; exit 1; }

# Where it was fetched from is printed, never recorded: the commit identifies the content (a machine path would also
# leak into the repository).
case "$UPSTREAM" in
  http*://*|git@*|ssh://*) source_note="$UPSTREAM" ;;
  *) source_note="a local clone of the upstream (SYNTH_UPSTREAM)" ;;
esac

paths_md="$(printf '`%s` ' "${SNAPSHOT_PATHS[@]}")"; paths_md="${paths_md% }"
cat > "$stage/PROVENANCE.md" <<EOF
# FileScape Synth: vendored snapshot

This folder is a read-only copy of [FileScape Synth]($UPSTREAM_URL) (private while it is unpublished), the
standalone synthesizer extracted from FileScape. FileScape builds it from here, so a public FileScape checkout needs
no credentials, no sibling checkout and no prebuilt binaries. **Do not edit these files**: fix the upstream, then run
\`tools/update-synth.sh <ref>\`, which replaces this folder and rewrites this file and \`SHA256SUMS\`.
\`tests/FileScape.Core.Tests/SynthSnapshotTests.cs\` fails when a file differs from the manifest.

| | |
|---|---|
| Upstream | $UPSTREAM_URL |
| Commit | \`$sha\`$unpublished |
| Commit date | $date |
| Version | $version |
| Paths | $paths_md |
| Licence | MIT (\`LICENSE\`), $copyright |
| Manifest | \`SHA256SUMS\`: every file here except itself |

How FileScape uses it: \`src/FileScape.Core/FileScape.Core.csproj\` references the engine,
\`src/FileScape.Synth/FileScape.Synth.csproj\`, and FileScape's own music, the optional bank
\`banks/FileScapeMusic/src/FileScape.Synth.FileScapeMusic.csproj\` (FileScape includes it explicitly; see its README);
\`app/FileScape.App.csproj\` compiles \`godot/SynthPlayer.cs\` into the app (Godot C# nodes compile inside the Godot project).
The synth's own build settings apply here, not FileScape's root ones: the engine folder carries its own
\`Directory.Build.props\` (with guards against a host's targets, central package management and editorconfig), which the
snapshot's root \`Directory.Build.props\` imports for the bank. When the synth is published as a
package, FileScape switches to a \`PackageReference\` with a lock file and this folder and the script are removed.
EOF

(cd "$stage" && find . -type f ! -name SHA256SUMS -printf '%P\n' | LC_ALL=C sort | xargs -d '\n' sha256sum > SHA256SUMS)
(cd "$stage" && sha256sum --quiet -c SHA256SUMS) || { echo "update-synth: the new manifest does not verify; stopping" >&2; exit 1; }

# The swap: two renames on one filesystem. Until the first, the old snapshot is untouched.
[[ ! -e "$DEST" ]] || mv "$DEST" "$stage.old"
mv "$stage" "$DEST"
rm -rf "$stage.old"
echo "update-synth: external/filescape-synth is now $UPSTREAM_URL at $sha (version $version, $(wc -l < "$DEST/SHA256SUMS") files; fetched from $source_note)"
echo "update-synth: next: tools/fs.sh build && tools/fs.sh test-wsl, review the diff, commit it as one change"
