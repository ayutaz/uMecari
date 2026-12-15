#!/usr/bin/env bash
# ABI smoke test of a built mecari_capi library.
# Usage: scripts/smoke_native.sh <dir-with-library> <model.bin.xz>
# Checks exported symbols (exactly the 12 ABI v1 functions on macOS/Linux),
# dependencies, then runs scripts/compat/smoke.py (ctypes) against a real model.
set -euo pipefail
dir="$1"; model="$2"
root="$(cd "$(dirname "$0")/.." && pwd)"
expected="$root/native/capi/exported_symbols.txt"
tmp="${TMPDIR:-/tmp}"
lib=""
for c in "$dir"/libmecari_capi.dylib "$dir"/libmecari_capi.so "$dir"/mecari_capi.dll; do [ -f "$c" ] && { lib="$c"; break; }; done
[ -n "$lib" ] || { echo "no library in $dir" >&2; exit 1; }
echo "library: $lib ($(wc -c < "$lib") bytes)"
: > "$tmp/umecari_exports.txt"
case "$lib" in
  *.dylib)
    nm -gU "$lib" | awk '{print $3}' | sed 's/^_//' | sort > "$tmp/umecari_exports.txt"
    otool -L "$lib"; otool -l "$lib" | grep -A4 LC_BUILD_VERSION | head -6 ;;
  *.so)
    # Skip version-definition entries (type A) and the loader's _init/_fini. lld also exports the
    # start/stop symbols of protobuf's pb_defaults section; tolerated with a warning until pymecari
    # links with -z start-stop-visibility=hidden (docs/design/UPSTREAM_PROPOSALS.md).
    nm -D --defined-only "$lib" | awk '$2 != "A" {print $3}' | sed 's/@.*//' | sort -u > "$tmp/umecari_all.txt"
    if grep -qE '^__(start|stop)_pb_defaults$' "$tmp/umecari_all.txt"; then
      echo "WARNING: exports __start_pb_defaults / __stop_pb_defaults (linker section symbols; proposed upstream fix)"
    fi
    grep -vE '^(_init|_fini|__start_pb_defaults|__stop_pb_defaults)$' "$tmp/umecari_all.txt" > "$tmp/umecari_exports.txt" || true
    ldd "$lib" || true
    echo "max GLIBC: $(objdump -T "$lib" | grep -o 'GLIBC_[0-9.]*' | sort -Vu | tail -1)"
    echo "max GLIBCXX: $(objdump -T "$lib" | grep -o 'GLIBCXX_[0-9.]*' | sort -Vu | tail -1)" ;;
  *.dll)
    # Drop the DLL's own name (mecari_capi.dll), which also matches mecari_*.
    (llvm-objdump -p "$lib" 2>/dev/null || objdump -p "$lib" 2>/dev/null || true) \
      | grep -oE 'mecari_[a-z_0-9]+(\.dll)?' | grep -v '\.dll$' | sort -u > "$tmp/umecari_exports.txt" || true ;;
esac
sort "$expected" > "$tmp/umecari_expected.txt"
if [ -s "$tmp/umecari_exports.txt" ]; then
  missing="$(comm -23 "$tmp/umecari_expected.txt" "$tmp/umecari_exports.txt")"
  extra="$(comm -13 "$tmp/umecari_expected.txt" "$tmp/umecari_exports.txt" | grep -v '^$' || true)"
  [ -z "$missing" ] || { echo "MISSING exports:"; echo "$missing"; exit 1; }
  if [ -n "$extra" ]; then echo "UNEXPECTED exports:"; echo "$extra" | head -20; exit 1; fi
  echo "exports OK ($(wc -l < "$tmp/umecari_exports.txt" | tr -d ' '))"
else
  echo "WARNING: could not list exports on this host"
fi
py="${PYTHON:-$(command -v python3 || command -v python)}"
# -X utf8: Windows pipes default to cp1252 (Japanese output); -I ignores PYTHONUTF8.
"$py" -I -X utf8 "$root/scripts/compat/smoke.py" "$lib" "$model"
