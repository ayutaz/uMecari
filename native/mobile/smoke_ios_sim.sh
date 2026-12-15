#!/usr/bin/env bash
# Link native/mobile/capi_smoke.c against the iOS-simulator static archive and run
# it inside an iOS Simulator (xcrun simctl spawn) with a real model.
#
# Usage: native/mobile/smoke_ios_sim.sh <model.bin.xz> [archive] [text]
#   archive defaults to build/native/ios-simulator-arm64/libmecari_capi.a
# Env: UMECARI_SIM_DEVICE  simulator UDID to use (default: first available iPhone;
#      it is booted if needed and shut down again afterwards).
set -euo pipefail
model="$(cd "$(dirname "${1:?model path required}")" && pwd)/$(basename "$1")"
root="$(cd "$(dirname "$0")/../.." && pwd)"
lib="${2:-$root/build/native/ios-simulator-arm64/libmecari_capi.a}"
text="${3:-}"
ios_min="${UMECARI_IOS_MIN:-13.0}"
out="$(dirname "$lib")"
exe="$out/capi_smoke_sim"

# Same link line a Unity/Xcode app uses for this archive: libc++ and the
# CoreFoundation framework (Abseil's time zone lookup) are the only external
# dependencies besides libSystem.
xcrun --sdk iphonesimulator clang -O2 -target "arm64-apple-ios${ios_min}-simulator" \
  -I "$root/native/include" "$root/native/mobile/capi_smoke.c" "$lib" \
  -lc++ -framework CoreFoundation -Wl,-dead_strip \
  -o "$exe"
codesign -s - -f "$exe" >/dev/null 2>&1 || true
ls -la "$exe"

dev="${UMECARI_SIM_DEVICE:-}"
if [ -z "$dev" ]; then
  dev="$(xcrun simctl list devices available -j | python3 -I -c '
import json, sys
d = json.load(sys.stdin)["devices"]
c = [x["udid"] for rt, xs in sorted(d.items(), reverse=True) if "iOS" in rt for x in xs if x["name"].startswith("iPhone")]
print(c[0] if c else "")')"
fi
[ -n "$dev" ] || { echo "no iOS simulator device available" >&2; exit 1; }
state="$(xcrun simctl list devices -j | python3 -I -c '
import json, sys
u = sys.argv[1]
for xs in json.load(sys.stdin)["devices"].values():
    for x in xs:
        if x["udid"] == u: print(x["state"])' "$dev")"
booted_here=0
if [ "$state" != Booted ]; then
  xcrun simctl boot "$dev"
  booted_here=1
fi
trap '[ "$booted_here" = 1 ] && xcrun simctl shutdown "$dev" || true' EXIT
xcrun simctl bootstatus "$dev" -b >/dev/null
# Stage the executable and the model outside TCC-protected folders (Desktop,
# Documents, ...): simulator processes cannot ask for that permission and would
# block in open(2) forever.
stage="$(mktemp -d "${UMECARI_SIM_STAGE:-${TMPDIR:-/tmp}}/umecari-sim.XXXXXX")"
cp "$exe" "$stage/capi_smoke_sim"
cp "$model" "$stage/$(basename "$model")"
trap '[ "$booted_here" = 1 ] && xcrun simctl shutdown "$dev" || true; rm -rf "$stage"' EXIT
echo "Running in simulator $dev"
if [ -n "$text" ]; then
  xcrun simctl spawn "$dev" "$stage/capi_smoke_sim" "$stage/$(basename "$model")" "$text"
else
  xcrun simctl spawn "$dev" "$stage/capi_smoke_sim" "$stage/$(basename "$model")"
fi
