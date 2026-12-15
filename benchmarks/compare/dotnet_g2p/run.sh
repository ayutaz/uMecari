#!/usr/bin/env bash
# Build (Release) and run the dot-net-g2p comparison benchmark.
#
# Usage:
#   benchmarks/compare/dotnet_g2p/run.sh <corpus.lp> <out.json> [extra DotNetG2PBench args...]
#   e.g. run.sh /tmp/corpus.lp /tmp/dotnet_g2p.json --iterations 5 --warmup 1
#
# Environment:
#   DOTNET_G2P_ROOT  dot-net-g2p source checkout. Default: `git clone --depth 1
#                    https://github.com/ayutaz/dot-net-g2p` into $BENCH_EXT_DIR/dotnet_g2p/src/dot-net-g2p
#                    (reused on later runs).
#   DOTNET_G2P_DICT  naist-jdic dictionary dir (sys.dic, matrix.bin, char.bin, unk.dic).
#                    Default: $BENCH_EXT_DIR/dotnet_g2p/dict/open_jtalk_dic_utf_8-1.11, downloaded
#                    if absent from the same URL that dot-net-g2p's tools/install_naist_jdic.ps1 uses.
#   BENCH_EXT_DIR    cache root for clones/dictionaries/build outputs (kept out of the repo).
#                    Default: ${TMPDIR:-/tmp}/umecari-bench-ext
#   DOTNET           dotnet executable (default: dotnet)
#   BENCH_TFM        target framework for the runner (default: net8.0, RollForward=Major)
set -euo pipefail

die() { echo "run.sh (dotnet_g2p): error: $*" >&2; exit 1; }
log() { echo "run.sh (dotnet_g2p): $*" >&2; }

[ $# -ge 2 ] || die "usage: $0 <corpus.lp> <out.json> [extra DotNetG2PBench args...]"
CORPUS=$1
OUT=$2
shift 2

[ -f "$CORPUS" ] || die "corpus file not found: $CORPUS"

SCRIPT_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
PROJECT="$SCRIPT_DIR/DotNetG2PBench/DotNetG2PBench.csproj"
[ -f "$PROJECT" ] || die "project not found: $PROJECT"

TMP_BASE=${TMPDIR:-/tmp}
TMP_BASE=${TMP_BASE%/}
BENCH_EXT_DIR=${BENCH_EXT_DIR:-$TMP_BASE/umecari-bench-ext}
CACHE="$BENCH_EXT_DIR/dotnet_g2p"
mkdir -p "$CACHE" || die "cannot create cache dir $CACHE"

DOTNET=${DOTNET:-dotnet}
command -v "$DOTNET" >/dev/null 2>&1 || die "'$DOTNET' not found on PATH (install the .NET SDK 8.0+; https://dot.net)"

# ---------------------------------------------------------------- library source
if [ -z "${DOTNET_G2P_ROOT:-}" ]; then
  if true; then
    DOTNET_G2P_ROOT="$CACHE/src/dot-net-g2p"
    if [ ! -f "$DOTNET_G2P_ROOT/src/DotNetG2P.MeCab/DotNetG2P.MeCab.csproj" ]; then
      command -v git >/dev/null 2>&1 || die "git is required to clone dot-net-g2p"
      log "cloning https://github.com/ayutaz/dot-net-g2p into $DOTNET_G2P_ROOT"
      rm -rf "$DOTNET_G2P_ROOT"
      mkdir -p "$(dirname "$DOTNET_G2P_ROOT")"
      git clone --depth 1 https://github.com/ayutaz/dot-net-g2p "$DOTNET_G2P_ROOT" \
        || die "git clone of dot-net-g2p failed (network?)"
    fi
  fi
fi
_root_abs=$(cd "$DOTNET_G2P_ROOT" 2>/dev/null && pwd) || die "DOTNET_G2P_ROOT does not exist: $DOTNET_G2P_ROOT"
DOTNET_G2P_ROOT=$_root_abs
[ -f "$DOTNET_G2P_ROOT/src/DotNetG2P.MeCab/DotNetG2P.MeCab.csproj" ] \
  || die "DOTNET_G2P_ROOT=$DOTNET_G2P_ROOT does not look like a dot-net-g2p checkout (src/DotNetG2P.MeCab missing)"
SOURCE_REV=$(git -C "$DOTNET_G2P_ROOT" rev-parse --short HEAD 2>/dev/null || echo unknown)
log "dot-net-g2p source: $DOTNET_G2P_ROOT ($SOURCE_REV)"

# ---------------------------------------------------------------- dictionary
dict_ok() {
  local d=$1 f
  for f in sys.dic matrix.bin char.bin unk.dic; do [ -f "$d/$f" ] || return 1; done
}

if [ -n "${DOTNET_G2P_DICT:-}" ]; then
  dict_ok "$DOTNET_G2P_DICT" || die "DOTNET_G2P_DICT=$DOTNET_G2P_DICT is missing one of sys.dic/matrix.bin/char.bin/unk.dic"
  DICT=$DOTNET_G2P_DICT
else
  # Mirrors dot-net-g2p tools/install_naist_jdic.ps1 (pwsh is not required here).
  DICT_VER=1.11.1
  DICT_ARCHIVE=open_jtalk_dic_utf_8-1.11.tar.gz
  DICT_URL="https://github.com/r9y9/open_jtalk/releases/download/v$DICT_VER/$DICT_ARCHIVE"
  DICT_PARENT="$CACHE/dict"
  DICT="$DICT_PARENT/open_jtalk_dic_utf_8-1.11"
  if ! dict_ok "$DICT"; then
    command -v curl >/dev/null 2>&1 || die "curl is required to download the naist-jdic dictionary"
    command -v tar >/dev/null 2>&1 || die "tar is required to extract the naist-jdic dictionary"
    mkdir -p "$DICT_PARENT"
    STAGE=$(mktemp -d "$DICT_PARENT/.dl.XXXXXX")
    trap 'rm -rf "$STAGE"' EXIT
    log "downloading $DICT_URL"
    curl -fsSL --retry 2 -o "$STAGE/$DICT_ARCHIVE" "$DICT_URL" \
      || die "failed to download naist-jdic from $DICT_URL (network?). Set DOTNET_G2P_DICT to an existing dictionary dir."
    tar -xzf "$STAGE/$DICT_ARCHIVE" -C "$STAGE" || die "failed to extract $DICT_ARCHIVE"
    dict_ok "$STAGE/open_jtalk_dic_utf_8-1.11" || die "archive did not contain a valid dictionary directory"
    rm -rf "$DICT"
    mv "$STAGE/open_jtalk_dic_utf_8-1.11" "$DICT"
    rm -rf "$STAGE"
    trap - EXIT
    log "installed naist-jdic to $DICT"
  fi
fi
DICT=$(cd "$DICT" && pwd)
log "dictionary: $DICT"

# ---------------------------------------------------------------- build
BUILD_DIR="$CACHE/build"
TFM=${BENCH_TFM:-net8.0}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
log "building (Release, $TFM) ..."
build_start=$(date +%s)
"$DOTNET" build "$PROJECT" -c Release -nologo -v quiet -clp:ErrorsOnly \
  -p:DotNetG2PRoot="$DOTNET_G2P_ROOT" \
  -p:DotNetG2PBenchBuildDir="$BUILD_DIR" \
  -p:BenchTargetFramework="$TFM" \
  >&2 || die "dotnet build failed"
build_end=$(date +%s)
log "build took $((build_end - build_start)) s"

DLL="$BUILD_DIR/bin/DotNetG2PBench/Release/$TFM/DotNetG2PBench.dll"
[ -f "$DLL" ] || die "build output not found: $DLL"

# ---------------------------------------------------------------- run
"$DOTNET" "$DLL" --corpus "$CORPUS" --out "$OUT" --dict "$DICT" --source-rev "$SOURCE_REV" "$@" \
  || die "benchmark run failed"
log "wrote $OUT"
