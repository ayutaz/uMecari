#!/usr/bin/env bash
# Build the pymecari C ABI v1 (mecari_capi) and every transitive dependency as
# ONE wasm32 static archive for Unity WebGL (linked by Unity's own emscripten;
# C# calls it with DllImport("__Internal")). Then link + run a node smoke test.
#
# Usage: native/webgl/build_webgl.sh <out-dir>
# Env:
#   EM_VERSION   emscripten version (default 3.1.38 = Unity 6000.0-6000.4;
#                4.0.19 = Unity 6000.5+; per Unity's "Web native plug-ins for Emscripten" manual).
#   EH_MODE      exception mode of the only C++ dependency built with exceptions
#                (marisa-trie, via upstream .bazelrc):
#                  portable (default) -fignore-exceptions: throw -> __cxa_throw,
#                           no landing pads / invoke_* imports, so the archive
#                           links with any Unity "Enable Exceptions" setting.
#                  js       Emscripten JS exception handling (invoke_* imports).
#                  wasm     -fwasm-exceptions (needs a -fwasm-exceptions link).
#   EMSDK_DIR    emsdk checkout (default build/emsdk; cloned/installed if needed).
#   WEBGL_WS     Bazel workspace (default build/webgl-ws).
#   PYMECARI_SRC pymecari checkout (default build/pymecari, shared with
#                scripts/build_native.sh; cloned at native/upstream/PYMECARI pin).
#   UMECARI_BAZEL_DISK_CACHE  passed as --disk_cache.
#   MODEL        optional .bin(.xz) model: run the node smoke test and fail on error.
# Outputs (<out-dir>): libmecari_capi_webgl.a, build_info.json, SHA256SUMS,
#   capi_smoke.js, capi_smoke.wasm, include/pymecari/mecari_capi.h
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out_arg="${1:?usage: build_webgl.sh <out-dir>}"
mkdir -p "$out_arg"; out="$(cd "$out_arg" && pwd)"
em_version="${EM_VERSION:-3.1.38}"
eh="${EH_MODE:-portable}"
emsdk="${EMSDK_DIR:-$root/build/emsdk}"
ws="${WEBGL_WS:-$root/build/webgl-ws}"
src="${PYMECARI_SRC:-$root/build/pymecari}"
export USE_BAZEL_VERSION="${USE_BAZEL_VERSION:-9.x}"
bazel="${BAZEL:-$(command -v bazelisk || command -v bazel)}"
py="${PYTHON:-$(command -v python3 || command -v python)}"
case "$eh" in portable|js|wasm) ;; *) echo "EH_MODE must be portable|js|wasm" >&2; exit 2 ;; esac
t_start=$(date +%s)

# --- 1. emsdk -----------------------------------------------------------------
case "$(uname -s)" in
  Darwin) export EMSDK_OS=macos ;;  # emsdk's platform.mac_ver() check fails in some sandboxes
  Linux)  export EMSDK_OS=linux ;;
  *) echo "unsupported host OS $(uname -s)" >&2; exit 2 ;;
esac
case "$(uname -s)-$(uname -m)" in
  Darwin-arm64) host=mac_arm64 ;; Darwin-*) host=mac ;;
  Linux-aarch64|Linux-arm64) host=linux_arm64 ;; Linux-*) host=linux ;;
esac
if [ ! -x "$emsdk/emsdk" ]; then
  rm -rf "$emsdk"; git clone -q --depth 1 https://github.com/emscripten-core/emsdk "$emsdk"
fi
cur="$(tr -d '"\n' < "$emsdk/upstream/emscripten/emscripten-version.txt" 2>/dev/null || true)"
if [ "$cur" != "$em_version" ]; then
  "$emsdk/emsdk" install "$em_version"
  "$emsdk/emsdk" activate "$em_version" >/dev/null
fi
up="$emsdk/upstream"

# The @emsdk Bazel module (7.0.5) downloads emscripten as wasm-binaries*.tar.xz;
# 3.x releases only exist as .tbz2 (404). For those, expose the emsdk-installed
# toolchain as the repository instead (BUILD = @emsdk's template + the top-level
# emscripten/*.py modules 3.x still has).
override=()
if [ "${em_version%%.*}" -lt 4 ]; then
  "$py" - "$up" <<'PY'
import sys
up = sys.argv[1]
open(up + "/REPO.bazel", "w").write("")
open(up + "/BUILD.bazel", "w").write(r'''package(default_visibility = ["//visibility:public"])
filegroup(name = "all", srcs = glob(["**"]))
filegroup(name = "includes", srcs = glob([
    "emscripten/cache/sysroot/include/c++/v1/**",
    "emscripten/cache/sysroot/include/compat/**",
    "emscripten/cache/sysroot/include/**",
    "lib/clang/**/include/**",
]))
filegroup(name = "builtin_cache", srcs = glob(["emscripten/cache/**"]))
filegroup(name = "emcc_common", srcs = [
    "emscripten/emcc.py", "emscripten/em++.py", "emscripten/embuilder.py",
    "emscripten/emscripten-version.txt", "emscripten/cache/sysroot_install.stamp",
    "emscripten/src/settings.js", "emscripten/src/settings_internal.js",
] + glob(
    include = ["emscripten/*.py", "emscripten/third_party/**", "emscripten/tools/**"],
    exclude = ["emscripten/emcc.py", "emscripten/em++.py", "emscripten/embuilder.py", "**/__pycache__/**"],
))
filegroup(name = "compiler_files", srcs = ["bin/clang", "bin/clang++", ":emcc_common", ":includes"])
filegroup(name = "linker_files", srcs = [
    "bin/clang", "bin/llvm-ar", "bin/llvm-dwarfdump", "bin/llvm-nm", "bin/llvm-objcopy",
    "bin/wasm-ctor-eval", "bin/wasm-emscripten-finalize", "bin/wasm-ld", "bin/wasm-metadce",
    "bin/wasm-opt", "bin/wasm-split", "bin/wasm2js", ":emcc_common",
] + glob(["emscripten/cache/sysroot/lib/**", "emscripten/node_modules/**", "emscripten/src/**"])
  + glob(["emscripten/dist/**"], allow_empty = True))
filegroup(name = "ar_files", srcs = [
    "bin/llvm-ar", "emscripten/emar.py", "emscripten/emscripten-version.txt",
    "emscripten/src/settings.js", "emscripten/src/settings_internal.js",
] + glob(
    include = ["emscripten/*.py", "emscripten/tools/**"],
    exclude = ["emscripten/emar.py", "**/__pycache__/**"],
))
''')
PY
  override=("--override_repository=emsdk++emscripten_deps+emscripten_bin_${host}=$up")
fi

# --- 2. workspace (pymecari's own prepare step) --------------------------------
pin="$root/native/upstream/PYMECARI"
commit="$(sed -n 's/^commit=//p' "$pin")"
repo="$(sed -n 's/^repo=//p' "$pin")"
up_commit="$(sed -n 's/^upstream_commit=//p' "$pin")"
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
"$py" - "$src" "$ws" <<'PY'
import sys
from pathlib import Path
sys.path.insert(0, str(Path(sys.argv[1]) / "scripts"))
import build_native
build_native.prepare_workspace(Path(sys.argv[2]))
PY

# --- 3. WebGL overlay ----------------------------------------------------------
cp "$here/patches/subako_nlp_clang17.patch" "$ws/ci/"
"$py" - "$ws" "$em_version" <<'PY'
import sys
from pathlib import Path
ws, ver = Path(sys.argv[1]), sys.argv[2]
m = ws / "MODULE.bazel"
s = m.read_text(encoding="utf-8")
old = ('    module_name = "subako_nlp",\n'
       '    commit = "28bdd875011570306442d9a08feae1bf45266dcf",\n')
if old not in s:
    sys.exit("subako_nlp git_override changed upstream; update native/webgl/build_webgl.sh")
start = s.index(old)
end = s.index("\n)\n", start)
block = s[start:end]
if "patches = [" in block:
    # pymecari >= b481dc9 already patches subako_nlp (patches/0005, EntryDecoder evaluation order);
    # add ours to its list. The two patches touch different files.
    if "patch_strip = 1," not in block:
        sys.exit("subako_nlp git_override has patches without patch_strip = 1; update native/webgl/build_webgl.sh")
    block = block.replace("patches = [", 'patches = ["//ci:subako_nlp_clang17.patch", ', 1)
    s = s[:start] + block + s[end:]
else:
    s = s.replace(old, old + '    patch_strip = 1,\n    patches = ["//ci:subako_nlp_clang17.patch"],\n')
s += ('\n# uMecari WebGL: emscripten pinned to the Unity WebGL toolchain version.\n'
      'emscripten_deps = use_extension("@emsdk//:emscripten_deps.bzl", "emscripten_deps")\n'
      f'emscripten_deps.config(version = "{ver}")\n')
m.write_text(s, encoding="utf-8")
b = ws / "pymecari_native" / "BUILD"
s = b.read_text(encoding="utf-8")
anchor = 'load("@rules_cc//cc:cc_library.bzl", "cc_library")'
assert anchor in s
s = s.replace(anchor, anchor + '\nload("@rules_cc//cc:cc_static_library.bzl", "cc_static_library")')
s += ('\n# uMecari WebGL: one static archive with every transitive dependency.\n'
      'cc_static_library(\n    name = "mecari_capi_webgl",\n    deps = [":capi_impl"],\n)\n')
b.write_text(s, encoding="utf-8")
PY

flags=(-c opt --platforms=@emsdk//:platform_wasm --experimental_cc_static_library ${override[@]+"${override[@]}"})
# Unity's WebGL player links its own ICU (73, TextRenderingModule). ICU renames every C function
# (u_*_78) and its C++ namespace (icu_78), but not the global C++ struct UCaseMap, whose
# constructor/destructor (_ZN8UCaseMapC1/C2/D1/D2) then clash at the Unity link:
#   wasm-ld: error: duplicate symbol: UCaseMap::UCaseMap(char const*, unsigned int, UErrorCode*)
# Renaming the struct for every translation unit keeps our ICU private. Only the C++ symbol
# name changes; the C API (ucasemap_*_78) and behaviour are untouched.
flags+=("--copt=-DUCaseMap=UMecariUCaseMap")
case "$eh" in
  portable) flags+=("--per_file_copt=external/.*marisa.*@-fignore-exceptions") ;;
  wasm)     flags+=("--per_file_copt=external/.*marisa.*@-fwasm-exceptions") ;;
esac
[ -n "${UMECARI_BAZEL_DISK_CACHE:-}" ] && flags+=("--disk_cache=$UMECARI_BAZEL_DISK_CACHE")

t0=$(date +%s)
(cd "$ws" && "$bazel" build "${flags[@]}" //pymecari_native:mecari_capi_webgl)
t1=$(date +%s)
rm -f "$out/libmecari_capi_webgl.a" "$out/capi_smoke.js" "$out/capi_smoke.wasm"
cp -f "$ws/bazel-bin/pymecari_native/libmecari_capi_webgl.a" "$out/"
chmod u+w "$out/libmecari_capi_webgl.a"
rm -rf "$out/include"; mkdir -p "$out/include"
cp -R "$ws/pymecari_native/include/." "$out/include/"

# --- 4. checks + smoke link ------------------------------------------------------
nm="$up/bin/llvm-nm"
exports="$("$nm" --defined-only "$out/libmecari_capi_webgl.a" 2>/dev/null | awk '$2=="T" && $3 ~ /^mecari_/ {print $3}' | sort -u)"
for s in mecari_capi_abi_version mecari_build_info mecari_engine_create mecari_engine_destroy \
         mecari_engine_info_json mecari_engine_analyze_json mecari_engine_analyze_corpus \
         mecari_normalize mecari_split_moras_json mecari_count_moras mecari_is_special_pron mecari_free; do
  grep -qx "$s" <<<"$exports" || { echo "missing export $s" >&2; exit 1; }
done
if [ "$eh" = portable ] && "$nm" -u "$out/libmecari_capi_webgl.a" 2>/dev/null | grep -Eq ' (invoke_|__cxa_find_matching_catch|__resumeException)'; then
  echo "portable archive still has JS exception-handling imports" >&2; exit 1
fi

# shellcheck disable=SC1091
source "$emsdk/emsdk_env.sh" >/dev/null 2>&1
link_eh=(); [ "$eh" = wasm ] && link_eh=(-fwasm-exceptions)
emcc -O2 -I "$out/include" "$here/test/capi_smoke.c" "$out/libmecari_capi_webgl.a" \
  -o "$out/capi_smoke.js" -sNODERAWFS=1 -sALLOW_MEMORY_GROWTH=1 -sMAXIMUM_MEMORY=2GB \
  -sENVIRONMENT=node -sEXIT_RUNTIME=1 "${link_eh[@]+"${link_eh[@]}"}"

sha() { if command -v sha256sum >/dev/null; then sha256sum "$@"; else shasum -a 256 "$@"; fi; }
(cd "$out" && sha libmecari_capi_webgl.a > SHA256SUMS)
fsize() { wc -c < "$1" | tr -d ' '; }
cat > "$out/build_info.json" <<JSON
{
  "platform": "webgl-wasm32",
  "library": "libmecari_capi_webgl.a",
  "abi_version": 1,
  "native_source": "pymecari",
  "pymecari_repo": "$repo",
  "pymecari_commit": "$commit",
  "upstream_commit": "$up_commit",
  "umecari_commit": "$(git -C "$root" rev-parse HEAD 2>/dev/null || echo unknown)",
  "emscripten": "$em_version",
  "exception_mode": "$eh",
  "bazel": "$("$bazel" --version 2>/dev/null | head -1)",
  "build_seconds": $((t1-t0)),
  "archive_bytes": $(fsize "$out/libmecari_capi_webgl.a"),
  "smoke_wasm_bytes": $(fsize "$out/capi_smoke.wasm"),
  "sha256": "$(cut -d' ' -f1 "$out/SHA256SUMS" | tr -d '\\')"
}
JSON

if [ -n "${MODEL:-}" ]; then
  node_bin="$(command -v node || true)"
  [ -n "$node_bin" ] || { echo "node not found for the smoke test" >&2; exit 1; }
  "$node_bin" "$out/capi_smoke.js" "$MODEL" "今日はいい天気ですね。"
fi
echo "total_seconds=$(( $(date +%s) - t_start ))"
ls -la "$out"
