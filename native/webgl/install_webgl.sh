#!/usr/bin/env bash
# Copy a WebGL static archive built by native/webgl/build_webgl.sh (or downloaded from the
# native-webgl-em<version> CI artifact) + its PluginImporter .meta into the UPM package.
# The Plugins folder is git-ignored on develop (release builds stage it, docs/DISTRIBUTION.md).
#
# Usage: native/webgl/install_webgl.sh <dir-with-libmecari_capi_webgl.a-and-build_info.json>...
#
# The archive must be built with the Emscripten of the Unity editor line, so one archive per
# line is installed side by side; Editor/MecariWebGLPluginSelector.cs keeps the right one in a
# player build (PluginImporter define constraints are not applied to static libraries):
#   emscripten 3.x -> Plugins/WebGL/libmecari_capi_webgl_em3.a  (!UNITY_6000_5_OR_NEWER; 6000.0-6000.4 = 3.1.38 per Unity docs)
#   emscripten 4.x -> Plugins/WebGL/libmecari_capi_webgl_em4.a  (UNITY_6000_5_OR_NEWER; 4.0.19)
# Set UNITY_EMSCRIPTEN to the editor's Emscripten version (the content of
#   <Editor>/PlaybackEngines/WebGLSupport/BuildTools/Emscripten/emscripten/emscripten-version.txt)
# to refuse an archive of the same major line built with another release. Unity ships upstream
# development snapshots: X.Y.Z-git is a commit after release X.Y.(Z-1), so 3.1.39-git (Unity
# 6000.0.87f1 and 6000.3.19f1, upstream a2ee372) expects an archive built with 3.1.38. Any other
# suffix (e.g. 4.0.19-unity) is dropped; a plain X.Y.Z must match exactly.
set -euo pipefail
[ $# -ge 1 ] || { echo "usage: $0 <build-dir>..." >&2; exit 2; }
root="$(cd "$(dirname "$0")/../.." && pwd)"
plug="$root/Packages/com.ayutaz.umecari/Runtime/Plugins"
metas="$root/native/webgl/unity-meta"

# Upstream release an editor's Emscripten version corresponds to (see above); empty if unknown.
unity_em_release() {
  local v="${1//[\"[:space:]]/}" base sfx a b c
  base="${v%%-*}"; sfx="${v#"$base"}"
  case "$base" in [0-9]*.[0-9]*.[0-9]*) ;; *) return 0 ;; esac
  if [ "$sfx" = "-git" ]; then
    IFS=. read -r a b c <<<"$base"
    [ "$c" -gt 0 ] || return 0
    base="$a.$b.$((c - 1))"
  fi
  echo "$base"
}
unity_em=""
if [ -n "${UNITY_EMSCRIPTEN:-}" ]; then
  unity_em="$(unity_em_release "$UNITY_EMSCRIPTEN")"
  [ -n "$unity_em" ] || { echo "cannot map UNITY_EMSCRIPTEN=$UNITY_EMSCRIPTEN to an Emscripten release; set it to the exact release (e.g. 3.1.38)" >&2; exit 1; }
fi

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
  if [ -n "$unity_em" ] && [ "${unity_em%%.*}" = "${em%%.*}" ] && [ "$em" != "$unity_em" ]; then
    echo "$a was built with emscripten $em but UNITY_EMSCRIPTEN=$UNITY_EMSCRIPTEN expects $unity_em" >&2; exit 1
  fi
  f="libmecari_capi_webgl_$variant.a"
  cp -f "$a" "$plug/WebGL/$f"
  cp -f "$metas/WebGL/$f.meta" "$plug/WebGL/$f.meta"
  echo "installed $plug/WebGL/$f (emscripten $em)"
done
