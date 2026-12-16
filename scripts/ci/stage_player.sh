#!/usr/bin/env bash
# Stage a locally built Unity player for .github/workflows/player-run.yml (run on the maintainer's
# machine, e.g. the Mac that built the player). It only zips and prints commands: it runs no `gh`
# command, uploads nothing and creates no release or tag.
#
#   bash scripts/ci/stage_player.sh --player-dir build/players/linux-mono \
#     --os linux-x86_64 --backend mono --unity 6000.3.19f1 [--out-dir build/players/upload] \
#     [--tag player-check-YYYYMMDD] [--repo ayutaz/uMecari] [--ref develop] [--model prons_pitch]
#
#   --os       linux-x86_64 | windows-x64   (the targets player-run.yml can run)
#   --backend  mono | il2cpp
#   --unity    the editor version that built the player, e.g. 6000.3.19f1 (checked against the
#              player's smoke report on CI)
#
# Writes <out-dir>/umecari-player-<os>-<backend>-<unity>.zip and adds / replaces its line in
# <out-dir>/SHA256SUMS (several players can be staged into the same out-dir), then prints the
# `gh` commands to create the temporary draft release, upload, run the workflow and delete the draft.
#
# Models are never uploaded: the script fails if the player contains *.bin / *.bin.xz files
# (e.g. a model copied into StreamingAssets). The workflow downloads the model itself.
# IL2CPP "*_BackUpThisFolder_ButDontShipItWithYourGame" and "*_BurstDebugInformation_DoNotShip"
# folders are left out of the zip.
#
# The native library inside the player is whatever was in Packages/com.ayutaz.umecari/Runtime/Plugins
# when the player was built (scripts/install_native.sh); the script prints its SHA-256, and the
# workflow reports its mecari_build_info (pin) next to the result.
set -euo pipefail

usage() { sed -n '2,25p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-2}"; }
die() { echo "error: $*" >&2; exit 1; }

player_dir="" os="" backend="" unity="" out_dir="build/players/upload"
tag="player-check-$(date +%Y%m%d)" repo="ayutaz/uMecari" ref="develop" model="prons_pitch"
while [ $# -gt 0 ]; do
  case "$1" in
    --player-dir) player_dir="${2:-}"; shift 2 ;;
    --os) os="${2:-}"; shift 2 ;;
    --backend) backend="${2:-}"; shift 2 ;;
    --unity) unity="${2:-}"; shift 2 ;;
    --out-dir) out_dir="${2:-}"; shift 2 ;;
    --tag) tag="${2:-}"; shift 2 ;;
    --repo) repo="${2:-}"; shift 2 ;;
    --ref) ref="${2:-}"; shift 2 ;;
    --model) model="${2:-}"; shift 2 ;;
    -h|--help) usage 0 ;;
    *) echo "error: unknown argument: $1" >&2; usage ;;
  esac
done

# Same rules as player-run.yml / scripts/ci/player_run.py.
[[ "$os" =~ ^(linux-x86_64|windows-x64)$ ]] || die "--os must be linux-x86_64 or windows-x64 (got '$os')"
[[ "$backend" =~ ^(mono|il2cpp)$ ]] || die "--backend must be mono or il2cpp (got '$backend')"
[[ "$unity" =~ ^6000\.[0-9]{1,2}\.[0-9]{1,3}[abfp][0-9]{1,3}$ ]] || die "--unity must look like 6000.3.19f1 (got '$unity')"
[[ "$tag" =~ ^player-check-[A-Za-z0-9._-]{1,80}$ ]] || die "--tag must start with player-check- (got '$tag')"
[[ "$repo" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || die "--repo must be owner/name (got '$repo')"
[[ "$ref" =~ ^[A-Za-z0-9._/-]{1,100}$ ]] || die "--ref is not a valid branch name (got '$ref')"
[[ "$model" =~ ^(readings|readings_pitch|prons|prons_pitch)$ ]] || die "--model must be readings, readings_pitch, prons or prons_pitch"
[ -n "$player_dir" ] || die "--player-dir is required"
[ -d "$player_dir" ] || die "player directory not found: $player_dir"
command -v zip >/dev/null || die "zip not found"
if command -v sha256sum >/dev/null; then sha() { sha256sum "$1" | cut -d' ' -f1; }; else sha() { shasum -a 256 "$1" | cut -d' ' -f1; }; fi

player_dir="$(cd "$player_dir" && pwd)"
asset="umecari-player-$os-$backend-$unity.zip"

# Never upload models.
models="$(find "$player_dir" -type f \( -iname '*.bin' -o -iname '*.bin.xz' \) | sort)"
if [ -n "$models" ]; then
  echo "$models" >&2
  die "model files (*.bin / *.bin.xz) found in the player; remove them (e.g. Assets/StreamingAssets/uMecari) and rebuild. Models are never uploaded."
fi
links="$(find "$player_dir" -type l | sort)"
[ -z "$links" ] || { echo "$links" >&2; die "symbolic links in the player directory (the workflow rejects them)"; }

# Sanity checks of the player layout.
excl_backup='*_BackUpThisFolder_ButDontShipItWithYourGame*'
excl_burst='*_BurstDebugInformation_DoNotShip*'
case "$os" in
  linux-x86_64)
    exe="$(find "$player_dir" -maxdepth 1 -type f -name '*.x86_64')"
    lib_name=libmecari_capi.so ;;
  windows-x64)
    exe="$(find "$player_dir" -maxdepth 1 -type f -name '*.exe' ! -name 'UnityCrashHandler*.exe')"
    lib_name=mecari_capi.dll ;;
esac
[ -n "$exe" ] && [ "$(printf '%s\n' "$exe" | wc -l | tr -d ' ')" = 1 ] \
  || die "expected exactly one player executable at the top of $player_dir for $os, found: ${exe:-none}"
libs="$(find "$player_dir" -type f -name "$lib_name" ! -path "$excl_backup" ! -path "$excl_burst")"
[ -n "$libs" ] && [ "$(printf '%s\n' "$libs" | wc -l | tr -d ' ')" = 1 ] \
  || die "expected exactly one $lib_name in the player (from Packages/com.ayutaz.umecari/Runtime/Plugins at build time), found: ${libs:-none}"
case "$backend" in
  il2cpp) find "$player_dir" -maxdepth 1 -name 'GameAssembly.*' | grep -q . \
            || die "--backend il2cpp but no GameAssembly.so / GameAssembly.dll at the top of the player" ;;
  mono) if find "$player_dir" -maxdepth 1 -name 'GameAssembly.*' | grep -q .; then
          die "--backend mono but the player has GameAssembly.* (an IL2CPP build)"
        fi ;;
esac

mkdir -p "$out_dir"
out_dir="$(cd "$out_dir" && pwd)"
case "$out_dir/" in "$player_dir"/*) die "--out-dir must not be inside the player directory" ;; esac
rm -f "$out_dir/$asset"
# Zip the directory content (no top-level folder); -X drops macOS extra attributes, unix modes
# (the executable bit of the Linux player) are kept.
(cd "$player_dir" && zip -q -r -X "$out_dir/$asset" . \
  -x "$excl_backup" -x "$excl_burst" -x '*.DS_Store' -x '__MACOSX/*')

# Double check the archive itself.
if unzip -Z1 "$out_dir/$asset" | grep -Eiq '(\.bin|\.bin\.xz)$'; then
  rm -f "$out_dir/$asset"
  die "the zip contains a model file; not staged"
fi

sum="$(sha "$out_dir/$asset")"
sums="$out_dir/SHA256SUMS"
touch "$sums"
tmp="$(mktemp "$out_dir/.SHA256SUMS.XXXXXX")"
awk -v a="$asset" '{ n = $2; sub(/^\*/, "", n); if (n != a) print }' "$sums" > "$tmp"
printf '%s  %s\n' "$sum" "$asset" >> "$tmp"
sort -k2 "$tmp" > "$sums"
rm -f "$tmp"

echo "staged:  $out_dir/$asset ($(wc -c < "$out_dir/$asset" | tr -d ' ') bytes)"
echo "sha256:  $sum"
echo "player:  ${exe#"$player_dir"/}"
echo "native:  ${libs#"$player_dir"/} sha256 $(sha "$libs")"
echo "sums:    $sums"
cat "$sums"

# Print (do not run) the commands. Quote each value for the shell.
q() {
  case "$1" in
    *[!A-Za-z0-9._/:=,@+-]*|"") printf "'%s'" "${1//\'/\'\\\'\'}" ;;
    *) printf '%s' "$1" ;;
  esac
}
uploads=""
while read -r _ name; do
  name="${name#\*}"
  [ -f "$out_dir/$name" ] && uploads="$uploads $(q "$out_dir/$name")"
done < "$sums"
cat <<EOF

# ---------------------------------------------------------------------------------------------
# Commands to run yourself (nothing has been uploaded). The draft release is visible only to
# people with write access and creates no tag until it is published. NEVER publish it.
# ---------------------------------------------------------------------------------------------

# 1. Create the temporary draft release (once per tag; skip if it already exists)
gh release view $(q "$tag") --repo $(q "$repo") >/dev/null 2>&1 || \\
  gh release create $(q "$tag") --repo $(q "$repo") --draft \\
    --title $(q "Player check $tag (temporary draft, delete after use)") \\
    --notes $(q "Temporary draft used by .github/workflows/player-run.yml to run locally built Unity players on GitHub-hosted runners. Not a release. Delete it after the check (gh release delete $tag --yes).")

# 2. Upload every staged player and SHA256SUMS (--clobber replaces assets of the same name)
gh release upload $(q "$tag") --repo $(q "$repo") --clobber$uploads $(q "$sums")

# 3. Run the players (this one, or omit -f assets=... to run every player in the draft)
gh workflow run player-run.yml --repo $(q "$repo") --ref $(q "$ref") \\
  -f release_tag=$(q "$tag") -f assets=$(q "$asset") -f model=$(q "$model") -f bench=false
#    with the benchmark:  add  -f bench=true -f bench_iterations=5
gh run list --repo $(q "$repo") --workflow player-run.yml --limit 1
#    then: gh run watch <run id> --repo $(q "$repo")

# 4. REQUIRED after the check: delete the draft (and its assets)
gh release delete $(q "$tag") --repo $(q "$repo") --yes
EOF
