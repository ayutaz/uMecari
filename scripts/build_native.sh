#!/usr/bin/env bash
# Build libmecari_capi (pymecari C ABI v1) for one platform by reusing
# pymecari's native sources and build script at the pinned commit in
# native/upstream/PYMECARI. uMecari does not carry its own inference code.
#
# Usage: scripts/build_native.sh <platform-label> [extra bazel args...]
#   labels: macos-arm64 macos-x86_64 linux-x86_64 linux-aarch64 windows-x64 windows-arm64
# Output: build/native/<label>/{<library>, [mecari_analyze_main], build_info.json, SHA256SUMS}
# Env: UMECARI_BUILD_CLI=1   also build the official CLI (Linux only upstream-wise)
#      UMECARI_BAZEL_DISK_CACHE  passed as --disk_cache
#      PYTHON (default python3), BAZEL (default bazelisk)
set -euo pipefail
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*'
label="${1:?platform label required}"; shift || true
root="$(cd "$(dirname "$0")/.." && pwd)"
if command -v cygpath >/dev/null 2>&1; then root="$(cygpath -m "$root")"; fi
pin="$root/native/upstream/PYMECARI"
repo="$(sed -n 's/^repo=//p' "$pin")"
commit="$(sed -n 's/^commit=//p' "$pin")"
up_commit="$(sed -n 's/^upstream_commit=//p' "$pin")"
src="$root/build/pymecari"
ws="$root/build/pymecari-ws"
out="$root/build/native/$label"
py="${PYTHON:-$(command -v python3 || command -v python)}"
export USE_BAZEL_VERSION="${USE_BAZEL_VERSION:-9.x}"
user_bazel="${BAZEL:-}"
bazel_sh="${user_bazel:-$(command -v bazelisk || command -v bazel || echo bazelisk)}"
if command -v cygpath >/dev/null 2>&1; then
  # Git Bash: `command -v bazelisk` yields an MSYS path to npm's sh shim
  # (/c/npm/prefix/bazelisk) that Python's CreateProcess cannot start. Leave BAZEL
  # unset so build_native.py resolves bazelisk.CMD/.exe itself (shutil.which).
  if [ -n "$user_bazel" ]; then BAZEL="$(cygpath -w "$user_bazel")"; export BAZEL; else unset BAZEL; fi
else
  export BAZEL="$bazel_sh"
fi

if [ "$(git -C "$src" rev-parse HEAD 2>/dev/null || true)" != "$commit" ]; then
  rm -rf "$src"; mkdir -p "$src"
  git -C "$src" init -q
  git -C "$src" config core.autocrlf false
  git -C "$src" remote add origin "$repo"
  git -C "$src" fetch -q --depth 1 origin "$commit"
  git -C "$src" -c advice.detachedHead=false checkout -q FETCH_HEAD
fi
git -C "$src" -c core.autocrlf=false submodule update --init --depth 1 third_party/mecari 2>/dev/null \
  || git -C "$src" -c core.autocrlf=false submodule update --init third_party/mecari
actual_up="$(git -C "$src/third_party/mecari" rev-parse HEAD)"
[ "$actual_up" = "$up_commit" ] || { echo "upstream pin mismatch: $actual_up != $up_commit" >&2; exit 1; }

args=(--out-dir "$out" --bin-dir "$out" --ws-dir "$ws")
case "$label" in
  macos-arm64)  args+=(--macos-min 11.0 --bazel-arg=--platforms=@@apple_support+//platforms:macos_arm64) ;;
  macos-x86_64) args+=(--macos-min 11.0 --bazel-arg=--platforms=@@apple_support+//platforms:macos_x86_64) ;;
  linux-*)      args+=(--extra-config pymecari_static_cxx) ;;
  windows-x64)  ;;
  windows-arm64) args+=(--extra-config windows_arm64) ;;
  *) echo "unknown label $label" >&2; exit 2 ;;
esac
[ "${UMECARI_BUILD_CLI:-0}" = 1 ] && args+=(--with-cli)
[ -n "${UMECARI_BAZEL_DISK_CACHE:-}" ] && args+=("--bazel-arg=--disk_cache=$UMECARI_BAZEL_DISK_CACHE")
for a in "$@"; do args+=("--bazel-arg=$a"); done

rm -rf "$out"; mkdir -p "$out"
t0=$(date +%s)
"$py" "$src/scripts/build_native.py" "${args[@]}"
t1=$(date +%s)
case "$label" in
  macos-*) lib=libmecari_capi.dylib ;;
  linux-*) lib=libmecari_capi.so ;;
  windows-*) lib=mecari_capi.dll ;;
esac
[ -f "$out/$lib" ] || { echo "missing $out/$lib" >&2; ls -la "$out"; exit 1; }
sha() { if command -v sha256sum >/dev/null; then sha256sum "$@"; else shasum -a 256 "$@"; fi; }
(cd "$out" && sha "$lib" > SHA256SUMS)
compiler="$( (clang --version 2>/dev/null || clang-cl --version 2>/dev/null || echo unknown) | head -1 | tr -d '"')"
cat > "$out/build_info.json" <<JSON
{
  "platform": "$label",
  "library": "$lib",
  "abi_version": 1,
  "native_source": "pymecari",
  "pymecari_repo": "$repo",
  "pymecari_commit": "$commit",
  "upstream_commit": "$up_commit",
  "umecari_commit": "$(git -C "$root" rev-parse HEAD 2>/dev/null || echo unknown)",
  "bazel": "$("$bazel_sh" --version 2>/dev/null | head -1)",
  "compiler": "$compiler",
  "build_seconds": $((t1-t0)),
  "sha256": "$(cut -d' ' -f1 "$out/SHA256SUMS" | tr -d '\\')"
}
JSON
ls -la "$out"
