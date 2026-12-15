#!/usr/bin/env bash
# Benchmark mecari-csharp (pure C#/.NET 10 port of Google Mecari) as one
# comparison point of the uMecari benchmark suite.
#
# Usage:
#   run.sh <corpus.lp> <models-dir> <out-dir> [models...]
#
#   corpus.lp   length-prefixed corpus (benchmarks/compare/prepare_corpus.py --out ...)
#   models-dir  directory holding mecari_<model>.bin.xz (or mecari_<model>.bin)
#   out-dir     results go to <out-dir>/mecari-csharp-<model>.json
#   models      any of: readings readings_pitch prons prons_pitch (default: all four)
#
# Environment:
#   MECARI_CSHARP_ROOT        mecari-csharp clone (contains csharp/ and origin/).
#                             If unset or missing, the upstream repository is cloned
#                             (with submodules) into $MECARI_CSHARP_CACHE.
#   MECARI_CSHARP_CACHE       clone cache (default: ${XDG_CACHE_HOME:-$HOME/.cache}/umecari-bench/mecari-csharp)
#   MECARI_CSHARP_REF         git ref to check out when cloning (default: default branch)
#   MECARI_CSHARP_BUILD_DIR   dotnet artifacts path, kept out of the repo
#                             (default: ${TMPDIR:-/tmp}/umecari-bench/mecari-csharp-build)
#   BENCH_ITERATIONS          measured passes over the corpus (default: 5)
#   BENCH_WARMUP              warm-up passes, excluded from stats (default: 1)
#   BENCH_SHOW                if non-empty, print the analysis of this text per model (sanity check)
set -euo pipefail

UPSTREAM_URL="https://github.com/nmori/mecari-csharp.git"
DEFAULT_ROOT=""

die() { echo "run.sh (mecari-csharp): $*" >&2; exit 1; }

if [[ $# -lt 3 ]]; then
  sed -n '2,24p' "$0" | sed 's/^# \{0,1\}//' >&2
  exit 2
fi

CORPUS="$1"; MODELS_DIR="$2"; OUT_DIR="$3"; shift 3
if [[ $# -gt 0 ]]; then MODELS=("$@"); else MODELS=(readings readings_pitch prons prons_pitch); fi

[[ -f "$CORPUS" ]] || die "corpus not found: $CORPUS"
[[ -d "$MODELS_DIR" ]] || die "models dir not found: $MODELS_DIR"

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT="$HERE/MecariCSharpBench/MecariCSharpBench.csproj"
ITERATIONS="${BENCH_ITERATIONS:-5}"
WARMUP="${BENCH_WARMUP:-1}"
BUILD_DIR="${MECARI_CSHARP_BUILD_DIR:-${TMPDIR:-/tmp}/umecari-bench/mecari-csharp-build}"
BUILD_DIR="${BUILD_DIR%/}"

command -v dotnet >/dev/null 2>&1 || die "dotnet SDK not found on PATH (mecari-csharp needs the .NET 10 SDK)"
command -v git >/dev/null 2>&1 || die "git not found on PATH"
if ! dotnet --list-sdks 2>/dev/null | grep -qE '^10\.'; then
  die "no .NET 10 SDK installed (found: $(dotnet --list-sdks 2>/dev/null | tr '\n' ' '))"
fi

# ---- locate (or fetch) the mecari-csharp sources ----
ROOT="${MECARI_CSHARP_ROOT:-$DEFAULT_ROOT}"
if [[ -z "$ROOT" || ! -f "$ROOT/csharp/src/Mecari/Mecari.csproj" ]]; then
  CACHE="${MECARI_CSHARP_CACHE:-${XDG_CACHE_HOME:-$HOME/.cache}/umecari-bench/mecari-csharp}"
  if [[ ! -f "$CACHE/csharp/src/Mecari/Mecari.csproj" ]]; then
    echo "mecari-csharp not found at '$ROOT'; cloning $UPSTREAM_URL into $CACHE" >&2
    mkdir -p "$(dirname "$CACHE")"
    rm -rf "$CACHE"
    git clone --recurse-submodules "$UPSTREAM_URL" "$CACHE" >&2 \
      || die "failed to clone $UPSTREAM_URL (set MECARI_CSHARP_ROOT to an existing clone)"
    if [[ -n "${MECARI_CSHARP_REF:-}" ]]; then
      git -C "$CACHE" checkout --quiet "$MECARI_CSHARP_REF" && git -C "$CACHE" submodule update --init >&2 \
        || die "failed to check out MECARI_CSHARP_REF=$MECARI_CSHARP_REF"
    fi
  fi
  ROOT="$CACHE"
fi
ROOT="$(cd "$ROOT" && pwd)"
# The build reads .proto files and data tables from the origin/ submodule.
if [[ ! -f "$ROOT/origin/mecari/corpus.proto" ]]; then
  echo "initializing origin/ submodule in $ROOT" >&2
  git -C "$ROOT" submodule update --init >&2 || die "failed to initialize origin/ submodule in $ROOT"
fi
[[ -f "$ROOT/origin/mecari/corpus.proto" ]] || die "origin/ submodule is empty in $ROOT"
COMMIT="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo unknown)"

# ---- build (Release); bin/obj of every project go to $BUILD_DIR ----
echo "building MecariCSharpBench (mecari-csharp $COMMIT) -> $BUILD_DIR" >&2
build_start=$(date +%s)
dotnet build "$PROJECT" -c Release --nologo -v quiet \
  --artifacts-path "$BUILD_DIR" \
  -p:MecariCSharpRoot="$ROOT" >&2 \
  || die "dotnet build failed (mecari-csharp at $ROOT, commit $COMMIT)"
echo "build finished in $(( $(date +%s) - build_start )) s" >&2

DLL="$BUILD_DIR/bin/MecariCSharpBench/release/MecariCSharpBench.dll"
[[ -f "$DLL" ]] || die "built assembly not found: $DLL"

mkdir -p "$OUT_DIR"
for model in "${MODELS[@]}"; do
  case "$model" in
    readings|readings_pitch|prons|prons_pitch) ;;
    *) die "unknown model '$model' (expected readings|readings_pitch|prons|prons_pitch)" ;;
  esac
  model_path="$MODELS_DIR/mecari_${model}.bin.xz"
  [[ -f "$model_path" ]] || model_path="$MODELS_DIR/mecari_${model}.bin"
  [[ -f "$model_path" ]] || die "model not found: $MODELS_DIR/mecari_${model}.bin.xz (or .bin)"
  out="$OUT_DIR/mecari-csharp-${model}.json"
  show_args=()
  if [[ -n "${BENCH_SHOW:-}" ]]; then show_args=(--show "$BENCH_SHOW"); fi
  echo "== mecari-csharp: $model ==" >&2
  # One process per model so init time and RSS are not polluted by earlier models.
  dotnet "$DLL" --corpus "$CORPUS" --model "$model_path" --out "$out" \
    --iterations "$ITERATIONS" --warmup "$WARMUP" --commit "$COMMIT" --model-name "$model" \
    ${show_args[@]+"${show_args[@]}"}
  echo "$out"
done
