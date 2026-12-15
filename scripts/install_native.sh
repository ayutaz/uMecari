#!/usr/bin/env bash
# Copy a built library + its PluginImporter .meta (native/unity-meta/) into the
# UPM package Plugins folder. On develop these files are gitignored; release
# builds stage all platforms and publish them (see docs/DISTRIBUTION.md).
# Usage: scripts/install_native.sh <platform-label> <dir-with-library>
#   labels: macos-arm64 | macos-x86_64 | macos-universal | linux-x86_64 | windows-x64 | android-arm64
#           ios-arm64 (device, CPU ARM64) | ios-simulator-arm64 (CPU ARM64Simulator; Unity 6000.3 drops a
#           CPU: ARM64 plugin from Simulator SDK builds without an error)
set -euo pipefail
label="$1"; dir="$2"
root="$(cd "$(dirname "$0")/.." && pwd)"
plug="$root/Packages/com.ayutaz.umecari/Runtime/Plugins"
metas="$root/native/unity-meta"
case "$label" in
  macos-*) rel="macOS"; f=libmecari_capi.dylib ;;
  linux-x86_64) rel="Linux/x86_64"; f=libmecari_capi.so ;;
  windows-x64) rel="Windows/x86_64"; f=mecari_capi.dll ;;
  android-arm64) rel="Android/arm64-v8a"; f=libmecari_capi.so ;;
  ios-arm64) rel="iOS"; f=libmecari_capi.a ;;
  ios-simulator-arm64) rel="iOS/Simulator"; f=libmecari_capi.a ;;
  *) echo "unknown label $label" >&2; exit 2 ;;
esac
mkdir -p "$plug/$rel"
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
cp -f "$dir/$f" "$plug/$rel/$f"
cp -f "$metas/$rel/$f.meta" "$plug/$rel/$f.meta"
# folder metas (e.g. Linux.meta and Linux/x86_64.meta)
d="$rel"
while [ "$d" != "." ] && [ -n "$d" ]; do
  cp -f "$metas/$d.meta" "$plug/$d.meta"
  d="$(dirname "$d")"
done
echo "installed $plug/$rel/$f"
