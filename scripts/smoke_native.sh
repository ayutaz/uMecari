#!/usr/bin/env bash
# ABI smoke test of a built mecari_capi library.
# Usage: scripts/smoke_native.sh <dir-with-library-and-capi_smoke> <model.bin.xz>
# Checks: exported symbols (exactly the 12 ABI v1 functions on macOS/Linux),
# dependencies, and runs capi_smoke against a real model.
set -euo pipefail
dir="$1"; model="$2"
root="$(cd "$(dirname "$0")/.." && pwd)"
expected="$root/native/capi/exported_symbols.txt"
lib=""
for c in "$dir"/libmecari_capi.dylib "$dir"/libmecari_capi.so "$dir"/mecari_capi.dll; do [ -f "$c" ] && { lib="$c"; break; }; done
[ -n "$lib" ] || { echo "no library in $dir" >&2; exit 1; }
echo "library: $lib ($(wc -c < "$lib") bytes)"
case "$lib" in
  *.dylib)
    nm -gU "$lib" | awk '{print $3}' | sed 's/^_//' | sort > ${TMPDIR:-/tmp}/umecari_exports.txt || true
    otool -L "$lib"; (vtool -show-build "$lib" 2>/dev/null || otool -l "$lib" | grep -A4 LC_BUILD_VERSION) | head -8 ;;
  *.so)
    nm -D --defined-only "$lib" | awk '{print $3}' | sed 's/@.*//' | sort > ${TMPDIR:-/tmp}/umecari_exports.txt
    ldd "$lib" || true
    objdump -T "$lib" | grep -o 'GLIBC_[0-9.]*' | sort -Vu | tail -1 || true
    objdump -T "$lib" | grep -o 'GLIBCXX_[0-9.]*' | sort -Vu | tail -1 || true ;;
  *.dll)
    if command -v dumpbin >/dev/null; then dumpbin /exports "$lib"; dumpbin /dependents "$lib"; fi
    (objdump -p "$lib" 2>/dev/null || llvm-objdump -p "$lib") | sed -n '/Export Table/,/^$/p' | grep -o 'mecari_[a-z_0-9]*' | sort -u > ${TMPDIR:-/tmp}/umecari_exports.txt || true ;;
esac
sort "$expected" > ${TMPDIR:-/tmp}/umecari_expected.txt
if [ -s ${TMPDIR:-/tmp}/umecari_exports.txt ]; then
  missing="$(comm -23 ${TMPDIR:-/tmp}/umecari_expected.txt ${TMPDIR:-/tmp}/umecari_exports.txt)"
  extra="$(comm -13 ${TMPDIR:-/tmp}/umecari_expected.txt ${TMPDIR:-/tmp}/umecari_exports.txt | grep -v '^$' || true)"
  [ -z "$missing" ] || { echo "MISSING exports:"; echo "$missing"; exit 1; }
  if [ -n "$extra" ]; then echo "UNEXPECTED exports:"; echo "$extra" | head -20; case "$lib" in *.dll) ;; *) exit 1 ;; esac; fi
  echo "exports OK ($(wc -l < ${TMPDIR:-/tmp}/umecari_exports.txt))"
fi
smoke=""
for c in "$dir"/capi_smoke "$dir"/capi_smoke.exe; do [ -f "$c" ] && { smoke="$c"; break; }; done
[ -n "$smoke" ] || { echo "no capi_smoke in $dir" >&2; exit 1; }
"$smoke" "$model"
