#!/usr/bin/env bash
# Static checks of an Android arm64-v8a libmecari_capi.so:
#   - ELF machine AArch64, every PT_LOAD aligned to >= 16 KB (Android 15+ 16 KB pages)
#   - exactly the 12 mecari_* functions exported (native/capi/exported_symbols.txt)
#   - DT_NEEDED limited to Bionic system libraries (no libc++_shared.so)
# Optional: with --adb <model>, build native/mobile/capi_smoke.c against the .so,
# push both and the model to a connected arm64 device/emulator and run it.
#
# Usage: native/mobile/verify_android.sh <out-dir> [--adb <model.bin.xz>]
# Env:   ANDROID_NDK_HOME (llvm-readelf/llvm-nm), ADB (default: adb)
set -euo pipefail
out="${1:?out dir required}"; shift
root="$(cd "$(dirname "$0")/../.." && pwd)"
so="$out/libmecari_capi.so"
if [ -z "${ANDROID_NDK_HOME:-}" ]; then
  sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Library/Android/sdk}}"
  ANDROID_NDK_HOME="$(ls -d "$sdk"/ndk/* 2>/dev/null | sort -V | tail -1 || true)"
fi
bin="$(ls -d "$ANDROID_NDK_HOME"/toolchains/llvm/prebuilt/*/bin | head -1)"
readelf="$bin/llvm-readelf"; nm="$bin/llvm-nm"
export LC_ALL=C
fail=0

echo "== header"
hdr="$("$readelf" -h "$so")"
echo "$hdr" | grep -E 'Class|Machine|Type'
# Match on a captured string: `readelf | grep -q` can fail under pipefail
# (grep exits early, readelf gets SIGPIPE).
case "$hdr" in *AArch64*) ;; *) echo "FAIL: not AArch64"; fail=1 ;; esac

echo "== program headers (LOAD alignment)"
"$readelf" -lW "$so" | grep -E '^ *LOAD'
bad=""
for a in $("$readelf" -lW "$so" | awk '$1 == "LOAD" { print $NF }'); do
  [ $((a)) -ge 16384 ] || bad="$bad $a"
done
if [ -n "$bad" ]; then echo "FAIL: LOAD segment aligned below 16 KB"; fail=1; else echo "OK: all LOAD segments >= 16 KB aligned"; fi

echo "== dynamic section (NEEDED/SONAME)"
"$readelf" -dW "$so" | grep -E 'NEEDED|SONAME'
allowed='^(libc|libm|libdl|liblog|libandroid)\.so$'
while read -r lib; do
  if ! echo "$lib" | grep -Eq "$allowed"; then echo "FAIL: unexpected dependency $lib"; fail=1; fi
done < <("$readelf" -dW "$so" | sed -n 's/.*(NEEDED).*\[\(.*\)\]/\1/p')

echo "== exported symbols"
"$nm" -D --defined-only "$so" | awk '{print $3}' | sort > "$out/.exports"
sort "$root/native/capi/exported_symbols.txt" | sed '/^$/d' > "$out/.expected"
cat "$out/.exports"
if diff -u "$out/.expected" "$out/.exports"; then
  echo "OK: exactly $(wc -l < "$out/.expected" | tr -d ' ') mecari_* symbols"
else
  echo "FAIL: exported symbols differ from native/capi/exported_symbols.txt"; fail=1
fi
rm -f "$out/.exports" "$out/.expected"
# __cxa_atexit/__cxa_finalize@LIBC come from Bionic's libc and are expected.
if "$nm" -D --undefined-only "$so" | grep -v '@LIBC' | grep -E '_ZNSt|_ZSt|__cxa_|_ZTVN10__cxxabiv|__gxx_personality' >/dev/null; then
  echo "FAIL: imports C++ runtime symbols (libc++ not static)"; fail=1
else
  echo "OK: no C++ runtime imports (c++_static)"
fi

if [ "${1:-}" = --adb ]; then
  # Link native/mobile/capi_smoke.c against the shipped (stripped) .so and run
  # it on a connected arm64 device/emulator, loading the library like an app
  # does (dynamic linker, LD_LIBRARY_PATH instead of the APK's lib/ dir).
  model="${2:?model required}"
  adb="${ADB:-adb}"
  api="$(python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1]))["android_api_level"])' "$out/build_info.json" 2>/dev/null || echo 24)"
  "$bin/clang" --target="aarch64-linux-android$api" -O2 -I "$root/native/include" \
    "$root/native/mobile/capi_smoke.c" -L "$out" -lmecari_capi \
    -Wl,-z,max-page-size=16384 -o "$out/capi_smoke"
  dir=/data/local/tmp/umecari
  "$adb" shell "mkdir -p $dir"
  "$adb" push "$out/capi_smoke" "$so" "$model" "$dir/" >/dev/null
  echo "== smoke on device: $("$adb" shell getprop ro.product.model) API $("$adb" shell getprop ro.build.version.sdk) page_size=$("$adb" shell getconf PAGE_SIZE)"
  "$adb" shell "cd $dir && chmod 755 capi_smoke && LD_LIBRARY_PATH=$dir ./capi_smoke $dir/$(basename "$model")" || fail=1
  "$adb" shell "rm -rf $dir"
fi
exit $fail
