#!/usr/bin/env bash
# Build the mecari_capi shared library (pymecari C ABI v1) from the pinned
# upstream Mecari source + native/patches + native/capi overlay.
#
# Usage: scripts/build_native.sh <platform-label> [extra bazel build flags...]
#   labels: macos-arm64 macos-x86_64 linux-x86_64 linux-aarch64 windows-x64 windows-arm64
# Output: build/native/<label>/{<library>, capi_smoke[.exe], build_info.json, SHA256SUMS}
# Env:   BAZEL (default: bazelisk or bazel), UMECARI_BUILD_CLI=1 also builds the
#        official CLI //mecari:mecari_analyze_main into the output dir.
#        UMECARI_BAZEL_DISK_CACHE: passed as --disk_cache.
set -euo pipefail
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*'
label="${1:?platform label required}"; shift || true
root="$(cd "$(dirname "$0")/.." && pwd)"
if command -v cygpath >/dev/null 2>&1; then root="$(cygpath -m "$root")"; fi
# shellcheck disable=SC1091
commit="$(sed -n 's/^commit=//p' "$root/native/upstream/UPSTREAM")"
repo="$(sed -n 's/^repo=//p' "$root/native/upstream/UPSTREAM")"
up="$root/build/upstream/mecari"
ws="$root/build/ws"
out="$root/build/native/$label"
bazel="${BAZEL:-$(command -v bazelisk || command -v bazel)}"
export USE_BAZEL_VERSION="${USE_BAZEL_VERSION:-9.x}"

if [ "$(git -C "$up" rev-parse HEAD 2>/dev/null || true)" != "$commit" ]; then
  rm -rf "$up"; mkdir -p "$up"
  git -C "$up" init -q
  git -C "$up" remote add origin "$repo"
  git -C "$up" fetch -q --depth 1 origin "$commit"
  git -C "$up" -c advice.detachedHead=false checkout -q FETCH_HEAD
fi

# Fresh overlay workspace (keeps Bazel's output base, which lives elsewhere).
mkdir -p "$ws"
find "$ws" -mindepth 1 -maxdepth 1 ! -name 'bazel-*' -exec rm -rf {} +
git -C "$up" -c core.autocrlf=false archive --format=tar HEAD | tar -x -C "$ws"
# The workspace must be its own git repository: `git apply` inside the parent
# uMecari checkout would resolve paths against the parent and skip the files.
rm -rf "$ws/.git"
git -C "$ws" init -q
for p in "$root"/native/patches/*.patch; do
  echo "Applying $(basename "$p")"
  git -C "$ws" apply -p1 --whitespace=nowarn "$p"
done
if grep -q '^ *patch_cmds *=' "$ws/MODULE.bazel"; then
  echo "patches were not applied (MODULE.bazel still has patch_cmds)" >&2; exit 1
fi
mkdir -p "$ws/umecari_native/include"
cp "$root"/native/capi/* "$ws/umecari_native/"
cp -R "$root/native/include/mecari_capi" "$ws/umecari_native/include/"
echo "$USE_BAZEL_VERSION" > "$ws/.bazelversion"

case "$label" in
  macos-*)   lib=libmecari_capi.dylib; exe=capi_smoke ;;
  linux-*|android-*) lib=libmecari_capi.so; exe=capi_smoke ;;
  windows-*) lib=mecari_capi.dll; exe=capi_smoke.exe ;;
  *) echo "unknown label $label" >&2; exit 2 ;;
esac
flags=(-c opt)
case "$label" in
  macos-arm64)  flags+=(--macos_minimum_os=11.0 --platforms=@@apple_support+//platforms:macos_arm64) ;;
  macos-x86_64) flags+=(--macos_minimum_os=11.0 --platforms=@@apple_support+//platforms:macos_x86_64) ;;
  windows-arm64) flags+=(--config=windows_arm64) ;;
esac
if [ -n "${UMECARI_BAZEL_DISK_CACHE:-}" ]; then flags+=(--disk_cache="$UMECARI_BAZEL_DISK_CACHE"); fi
targets=("//umecari_native:$lib" //umecari_native:capi_smoke)
if [ "${UMECARI_BUILD_CLI:-0}" = 1 ]; then targets+=(//mecari:mecari_analyze_main); fi

cd "$ws"
t0=$(date +%s)
"$bazel" build "${flags[@]}" "$@" "${targets[@]}"
t1=$(date +%s)
rm -rf "$out"; mkdir -p "$out"
for t in "${targets[@]}"; do
  for f in $("$bazel" cquery "${flags[@]}" "$@" --output=files "$t" 2>/dev/null); do
    case "$f" in *.params|*.lib|*.exp|*.pdb|*.if.lib) continue ;; esac
    cp -f "$f" "$out/"
    chmod u+w "$out/$(basename "$f")"
  done
done
# BCR @icu: the official CLI needs icudt*.dat via runfiles; copy it alongside.
if [ "${UMECARI_BUILD_CLI:-0}" = 1 ]; then
  dat="$(find -L bazel-bin/mecari/mecari_analyze_main.runfiles -name 'icudt*.dat' 2>/dev/null | head -1 || true)"
  [ -n "$dat" ] && cp -f "$dat" "$out/"
fi
compiler="$( (clang --version 2>/dev/null || clang-cl --version 2>/dev/null || echo unknown) | head -1)"
sha() { if command -v sha256sum >/dev/null; then sha256sum "$@"; else shasum -a 256 "$@"; fi; }
(cd "$out" && sha "$lib" > SHA256SUMS)
cat > "$out/build_info.json" <<JSON
{
  "platform": "$label",
  "library": "$lib",
  "abi_version": 1,
  "upstream_repo": "$repo",
  "upstream_commit": "$commit",
  "patches": [$(cd "$root/native/patches" && ls *.patch | sed 's/.*/"&"/' | paste -sd, -)],
  "umecari_commit": "$(git -C "$root" rev-parse HEAD 2>/dev/null || echo unknown)",
  "bazel": "$("$bazel" --version 2>/dev/null | head -1)",
  "compiler": "$compiler",
  "build_seconds": $((t1-t0)),
  "sha256": "$(cut -d' ' -f1 "$out/SHA256SUMS")"
}
JSON
ls -la "$out"
