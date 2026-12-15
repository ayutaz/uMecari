#!/usr/bin/env bash
# Copy a WebGL static archive built by native/webgl/build_webgl.sh (or downloaded from the
# native-webgl-em<version> CI artifact) + its PluginImporter .meta into the UPM package.
# The Plugins folder is git-ignored on develop (release builds stage it, docs/DISTRIBUTION.md).
#
# Usage: native/webgl/install_webgl.sh <dir-with-libmecari_capi_webgl.a-and-build_info.json>...
#
# The archive must be built with the Emscripten of the Unity editor line, so one archive per
# line is installed side by side; PluginImporter define constraints pick the right one:
#   emscripten 3.x -> Plugins/WebGL/libmecari_capi_webgl_em3.a  (!UNITY_6000_5_OR_NEWER; 6000.0-6000.3 = 3.1.38)
#   emscripten 4.x -> Plugins/WebGL/libmecari_capi_webgl_em4.a  (UNITY_6000_5_OR_NEWER; 4.0.19)
# Set UNITY_EMSCRIPTEN (e.g. 3.1.38) to refuse an archive built with another exact version.
set -euo pipefail
[ $# -ge 1 ] || { echo "usage: $0 <build-dir>..." >&2; exit 2; }
root="$(cd "$(dirname "$0")/../.." && pwd)"
plug="$root/Packages/com.ayutaz.umecari/Runtime/Plugins"
metas="$root/native/webgl/unity-meta"

mkdir -p "$plug/WebGL"
[ -f "$plug.meta" ] || cat > "$plug.meta" <<'META'
fileFormatVersion: 2
guid: 7a9f1c3e5b2d4e6f8a0b1c2d3e4f5a6b
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
META
cp -f "$metas/WebGL.meta" "$plug/WebGL.meta"

for dir in "$@"; do
  a="$dir/libmecari_capi_webgl.a"
  [ -s "$a" ] || { echo "missing $a" >&2; exit 1; }
  [ -f "$dir/build_info.json" ] || { echo "missing $dir/build_info.json (needed to know the emscripten version)" >&2; exit 1; }
  if [ -f "$dir/SHA256SUMS" ]; then
    if command -v sha256sum >/dev/null; then (cd "$dir" && sha256sum -c SHA256SUMS >/dev/null)
    else (cd "$dir" && shasum -a 256 -c SHA256SUMS >/dev/null); fi
  fi
  em="$(sed -n 's/.*"emscripten": *"\([^"]*\)".*/\1/p' "$dir/build_info.json" | head -1)"
  case "$em" in
    3.*) variant=em3 ;;
    4.*) variant=em4 ;;
    *) echo "unsupported emscripten version '$em' in $dir/build_info.json" >&2; exit 1 ;;
  esac
  if [ -n "${UNITY_EMSCRIPTEN:-}" ] && [ "${UNITY_EMSCRIPTEN%%.*}" = "${em%%.*}" ] && [ "$em" != "$UNITY_EMSCRIPTEN" ]; then
    echo "$a was built with emscripten $em but UNITY_EMSCRIPTEN=$UNITY_EMSCRIPTEN" >&2; exit 1
  fi
  f="libmecari_capi_webgl_$variant.a"
  cp -f "$a" "$plug/WebGL/$f"
  cp -f "$metas/WebGL/$f.meta" "$plug/WebGL/$f.meta"
  echo "installed $plug/WebGL/$f (emscripten $em)"
done
