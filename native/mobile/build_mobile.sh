#!/usr/bin/env bash
# Build libmecari_capi (pymecari C ABI v1) for mobile targets. Like
# scripts/build_native.sh, it reuses pymecari's native sources at the commit
# pinned in native/upstream/PYMECARI: pymecari's own prepare_workspace()
# (upstream Mecari + pymecari patches + //pymecari_native) creates the Bazel
# workspace, then this script overlays:
#   native/mobile/patches/*.patch   mobile portability fixes (e.g. Bionic)
#   native/mobile/BUILD.bazel       -> //umecari_mobile (static archive / .so)
#   native/mobile/module_android.bazel  NDK toolchain (Android only)
#
# Usage: native/mobile/build_mobile.sh <label> [extra bazel build flags...]
#   ios-arm64            libmecari_capi.a (iPhoneOS, device)
#   ios-simulator-arm64  libmecari_capi.a (iPhoneSimulator, Apple silicon)
#   ios                  both of the above + build/native/ios/MecariCapi.xcframework
#   android-arm64        libmecari_capi.so (arm64-v8a, stripped) + symbols/arm64-v8a/ (unstripped)
# Output: build/native/<label>/{<library>, build_info.json, SHA256SUMS}
# Env:
#   BAZEL                  bazel binary (default: bazelisk or bazel)
#   PYTHON                 python3 used to run pymecari's prepare_workspace()
#   UMECARI_PYMECARI_SRC   pymecari checkout (default: build/pymecari, shared
#                          with scripts/build_native.sh; fetched if not at the pin)
#   UMECARI_MOBILE_WS      Bazel workspace (default: build/ws-mobile-<ios|android>)
#   ANDROID_NDK_HOME       Android NDK r27+ (default: newest under
#                          $ANDROID_HOME/ndk or ~/Library/Android/sdk/ndk)
#   UMECARI_IOS_MIN        iOS deployment target (default 13.0, Unity 6 minimum)
#   UMECARI_BAZEL_DISK_CACHE  passed as --disk_cache
set -euo pipefail
label="${1:?label required: ios-arm64|ios-simulator-arm64|ios|android-arm64}"; shift || true
root="$(cd "$(dirname "$0")/../.." && pwd)"
here="$root/native/mobile"
ios_min="${UMECARI_IOS_MIN:-13.0}"

if [ "$label" = ios ]; then
  "$0" ios-arm64 "$@"
  "$0" ios-simulator-arm64 "$@"
  out="$root/build/native/ios"
  rm -rf "$out"; mkdir -p "$out"
  hdr="$root/build/native/.ios-headers"; rm -rf "$hdr"; mkdir -p "$hdr"
  cp -R "$root/native/include/mecari_capi" "$hdr/"
  xcodebuild -create-xcframework \
    -library "$root/build/native/ios-arm64/libmecari_capi.a" -headers "$hdr" \
    -library "$root/build/native/ios-simulator-arm64/libmecari_capi.a" -headers "$hdr" \
    -output "$out/MecariCapi.xcframework"
  rm -rf "$hdr"
  cp "$root/build/native/ios-arm64/build_info.json" "$out/build_info.json"
  ls -la "$out/MecariCapi.xcframework"
  exit 0
fi

case "$label" in
  ios-arm64|ios-simulator-arm64) family=ios ;;
  android-arm64) family=android ;;
  *) echo "unknown label $label" >&2; exit 2 ;;
esac

pin="$root/native/upstream/PYMECARI"
repo="$(sed -n 's/^repo=//p' "$pin")"
commit="$(sed -n 's/^commit=//p' "$pin")"
up_commit="$(sed -n 's/^upstream_commit=//p' "$pin")"
src="${UMECARI_PYMECARI_SRC:-$root/build/pymecari}"
ws="${UMECARI_MOBILE_WS:-$root/build/ws-mobile-$family}"
out="$root/build/native/$label"
py="${PYTHON:-$(command -v python3 || command -v python)}"
export USE_BAZEL_VERSION="${USE_BAZEL_VERSION:-9.x}"
bazel="${BAZEL:-$(command -v bazelisk || command -v bazel)}"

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

# 1. pymecari's workspace preparation (same as its build_native.py).
mkdir -p "$ws"
"$py" -I - "$src/scripts" "$ws" <<'PY'
import sys
from pathlib import Path
sys.path.insert(0, sys.argv[1])
import build_native  # pymecari/scripts/build_native.py
build_native.prepare_workspace(Path(sys.argv[2]).resolve())
PY

# 2. uMecari mobile overlay.
for p in "$here"/patches/*.patch; do
  [ -e "$p" ] || continue
  echo "Applying $(basename "$p")"
  GIT_CEILING_DIRECTORIES="$(dirname "$ws")" git -C "$ws" apply -p1 --whitespace=nowarn "$p"
done
mkdir -p "$ws/umecari_mobile"
cp "$here/BUILD.bazel" "$ws/umecari_mobile/"

flags=(--config=opt)
case "$label" in
  ios-arm64)
    flags+=(--platforms=@@apple_support+//platforms:ios_arm64 --ios_minimum_os="$ios_min")
    targets=(//umecari_mobile:mecari_capi_static) ;;
  ios-simulator-arm64)
    flags+=(--platforms=@@apple_support+//platforms:ios_sim_arm64 --ios_minimum_os="$ios_min")
    targets=(//umecari_mobile:mecari_capi_static) ;;
  android-arm64)
    if [ -z "${ANDROID_NDK_HOME:-}" ]; then
      sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Library/Android/sdk}}"
      ANDROID_NDK_HOME="$(ls -d "$sdk"/ndk/* 2>/dev/null | sort -V | tail -1 || true)"
    fi
    [ -d "${ANDROID_NDK_HOME:-}" ] || { echo "ANDROID_NDK_HOME not found" >&2; exit 1; }
    export ANDROID_NDK_HOME
    cat "$here/module_android.bazel" >> "$ws/MODULE.bazel"
    flags+=(--platforms=//umecari_mobile:android_arm64 --repo_env=ANDROID_NDK_HOME="$ANDROID_NDK_HOME")
    # BCR xz's config.lzma-android.h sets ENABLE_NLS, but Bionic has no
    # libintl.h/gettext; disable it as BCR xz already does for Windows.
    flags+=('--per_file_copt=external/xz.*/src/common/.*@-DTUKLIB_GETTEXT=0')
    targets=(//umecari_mobile:libmecari_capi.so) ;;
esac
if [ -n "${UMECARI_BAZEL_DISK_CACHE:-}" ]; then flags+=(--disk_cache="$UMECARI_BAZEL_DISK_CACHE"); fi

cd "$ws"
t0=$(date +%s)
"$bazel" build "${flags[@]}" "$@" "${targets[@]}"
t1=$(date +%s)
rm -rf "$out"; mkdir -p "$out"
for t in "${targets[@]}"; do
  for f in $("$bazel" cquery "${flags[@]}" "$@" --output=files "$t" 2>/dev/null); do
    case "$f" in *.params|*.txt|*.lds) continue ;; esac
    cp -f "$f" "$out/"
    chmod u+w "$out/$(basename "$f")"
  done
done

case "$family" in
  ios)
    mv "$out/libmecari_capi_static.a" "$out/libmecari_capi.a"
    lib=libmecari_capi.a
    compiler="$(xcrun clang --version | head -1)"
    extra="\"ios_minimum_os\": \"$ios_min\", \"sdk\": \"$(xcrun --sdk iphoneos --show-sdk-version)\","
    ;;
  android)
    lib=libmecari_capi.so
    # Ship a stripped library; keep the unstripped one (debug info) in the
    # layout of a Google Play native debug symbols zip.
    strip="$(ls -d "$ANDROID_NDK_HOME"/toolchains/llvm/prebuilt/*/bin/llvm-strip | head -1)"
    mkdir -p "$out/symbols/arm64-v8a"
    mv "$out/$lib" "$out/symbols/arm64-v8a/$lib"
    "$strip" --strip-unneeded -o "$out/$lib" "$out/symbols/arm64-v8a/$lib"
    compiler="NDK $(sed -n 's/^Pkg.Revision *= *//p' "$ANDROID_NDK_HOME/source.properties")"
    extra="\"android_api_level\": $(sed -n 's/.*configure(api_level = \([0-9]*\)).*/\1/p' "$here/module_android.bazel"), \"android_abi\": \"arm64-v8a\","
    ;;
esac
sha() { if command -v sha256sum >/dev/null; then sha256sum "$@"; else shasum -a 256 "$@"; fi; }
(cd "$out" && sha "$lib" > SHA256SUMS)
cat > "$out/build_info.json" <<JSON
{
  "platform": "$label",
  "library": "$lib",
  "abi_version": 1,
  $extra
  "native_source": "pymecari",
  "pymecari_repo": "$repo",
  "pymecari_commit": "$commit",
  "upstream_commit": "$up_commit",
  "mobile_patches": [$( (cd "$here/patches" 2>/dev/null && ls ./*.patch 2>/dev/null) | sed 's|^\./||; s/.*/"&"/' | paste -sd, -)],
  "umecari_commit": "$(git -C "$root" rev-parse HEAD 2>/dev/null || echo unknown)",
  "bazel": "$("$bazel" --version 2>/dev/null | head -1)",
  "compiler": "$compiler",
  "build_seconds": $((t1-t0)),
  "sha256": "$(cut -d' ' -f1 "$out/SHA256SUMS")"
}
JSON
ls -la "$out"
