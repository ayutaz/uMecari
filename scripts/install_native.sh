#!/usr/bin/env bash
# Copy a built library into the UPM package Plugins folder.
# Usage: scripts/install_native.sh <platform-label> <dir-with-library>
set -euo pipefail
label="$1"; dir="$2"
root="$(cd "$(dirname "$0")/.." && pwd)"
plug="$root/Packages/com.ayutaz.umecari/Runtime/Plugins"
case "$label" in
  macos-*|macos-universal) dst="$plug/macOS"; f=libmecari_capi.dylib ;;
  linux-x86_64) dst="$plug/Linux/x86_64"; f=libmecari_capi.so ;;
  windows-x64) dst="$plug/Windows/x86_64"; f=mecari_capi.dll ;;
  windows-arm64) dst="$plug/Windows/ARM64"; f=mecari_capi.dll ;;
  android-arm64) dst="$plug/Android/arm64-v8a"; f=libmecari_capi.so ;;
  *) echo "unknown label $label" >&2; exit 2 ;;
esac
mkdir -p "$dst"
cp -f "$dir/$f" "$dst/$f"
echo "installed $dst/$f"
