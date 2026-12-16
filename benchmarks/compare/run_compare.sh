#!/usr/bin/env bash
# Runs the same corpus through every comparison runner and aggregates the results.
#
# Usage:
#   benchmarks/compare/run_compare.sh <libmecari_capi> <models-dir> <out-dir> [options]
# Options:
#   --iterations N        measured passes over the corpus (default 5)
#   --warmup N            warm-up passes, excluded (default 1)
#   --models a,b          models for the Mecari runners (default: all four)
#   --umecari-json FILE   a UMecari.Benchmarks result to include as the "uMecari (C#)" rows
#   --skip-dotnet-g2p     do not run dot-net-g2p
#   --skip-mecari-csharp  do not run mecari-csharp
#   --threads-native T    extra native-c run with T threads (default: none)
#   --rounds R            repeat every runner R times (interleaved); the report keeps, per
#                         runner/model/threads, the round with the lowest p50 (default 1)
#   --umecari-json may be given several times (one per UMecari.Benchmarks run).
#   --quick               mark the aggregated report as a quick smoke run (not benchmark results)
#
# Conditions shared by all runners: same sentences (tests/golden/test_sentences.tsv),
# model/dictionary load excluded from per-sentence latency, warm-up passes excluded,
# single thread. Each runner writes one JSON in the common schema (benchmarks/README.md);
# aggregate.py turns them into <out-dir>/compare-<platform>-<date>.{json,md}.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
die() { echo "run_compare.sh: $*" >&2; exit 1; }
log() { echo "run_compare.sh: $*" >&2; }

[ $# -ge 3 ] || die "usage: $0 <libmecari_capi> <models-dir> <out-dir> [--iterations N] [--warmup N] [--models a,b] [--umecari-json F] [--skip-dotnet-g2p] [--skip-mecari-csharp] [--threads-native T]"
lib="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
models_dir="$(cd "$2" && pwd)"
out="$3"; shift 3
iterations=5; warmup=1; models="readings,readings_pitch,prons,prons_pitch"; umecari_json=(); rounds=1
skip_g2p=0; skip_mcs=0; threads_native=""; quick=0
while [ $# -gt 0 ]; do
  case "$1" in
    --iterations) iterations="$2"; shift 2 ;;
    --warmup) warmup="$2"; shift 2 ;;
    --models) models="$2"; shift 2 ;;
    --umecari-json) umecari_json+=("$2"); shift 2 ;;
    --rounds) rounds="$2"; shift 2 ;;
    --skip-dotnet-g2p) skip_g2p=1; shift ;;
    --skip-mecari-csharp) skip_mcs=1; shift ;;
    --threads-native) threads_native="$2"; shift 2 ;;
    --quick) quick=1; shift ;;
    *) die "unknown option $1" ;;
  esac
done
[ -f "$lib" ] || die "native library not found: $lib"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
work="$out/work"; runs="$out/runs"
mkdir -p "$work" "$runs"
rm -rf "$runs"; mkdir -p "$runs"
python="${PYTHON:-python3}"

"$python" "$here/prepare_corpus.py" --out "$work/corpus.lp"

# (a) native C benchmark, linked against the same library.
libdir="$(dirname "$lib")"
cc="${CC:-$(command -v clang || command -v cc)}"
case "$(uname -s)" in
  Darwin) rpath="-Wl,-rpath,$libdir"; extra="" ;;
  *) rpath="-Wl,-rpath,$libdir"; extra="-lpthread" ;;
esac
# Link against the exact file (the library may be named libmecari_capi.dylib/.so).
"$cc" -O2 -std=c11 -I "$root/native/include" "$root/benchmarks/native/bench_capi.c" \
  -L "$libdir" -lmecari_capi $rpath $extra -o "$work/bench_capi"

IFS=',' read -r -a model_list <<< "$models"
for round in $(seq 1 "$rounds"); do
  rdir="$runs/round$round"; mkdir -p "$rdir"
  log "round $round/$rounds"
  for m in "${model_list[@]}"; do
    mp="$models_dir/mecari_$m.bin.xz"
    [ -f "$mp" ] || { log "skip $m (no $mp)"; continue; }
    log "native-c $m"
    "$work/bench_capi" --model "$mp" --name "$m" --corpus "$work/corpus.lp" \
      --iterations "$iterations" --warmup "$warmup" --out "$rdir/native-c-$m.json"
    if [ -n "$threads_native" ]; then
      "$work/bench_capi" --model "$mp" --name "$m" --corpus "$work/corpus.lp" --threads "$threads_native" \
        --iterations "$iterations" --warmup "$warmup" --out "$rdir/native-c-t$threads_native-$m.json"
    fi
    # (b) the same library through Python ctypes (raw JSON string, and with json.loads)
    log "python-ctypes $m"
    "$python" "$here/bench_python_ctypes.py" --lib "$lib" --model "$mp" --name "$m" --corpus "$work/corpus.lp" \
      --iterations "$iterations" --warmup "$warmup" --out "$rdir/python-ctypes-$m.json"
    "$python" "$here/bench_python_ctypes.py" --lib "$lib" --model "$mp" --name "$m" --corpus "$work/corpus.lp" \
      --iterations "$iterations" --warmup "$warmup" --parse --out "$rdir/python-ctypes-parse-$m.json"
  done

  # (c) dot-net-g2p (different task: dictionary-based G2P)
  if [ "$skip_g2p" = 0 ]; then
    log "dot-net-g2p"
    if ! bash "$here/dotnet_g2p/run.sh" "$work/corpus.lp" "$rdir/dot-net-g2p.json" \
        --iterations "$iterations" --warmup "$warmup" > "$work/dotnet_g2p.log" 2>&1; then
      log "dot-net-g2p failed (see $work/dotnet_g2p.log); continuing"
      tail -5 "$work/dotnet_g2p.log" >&2 || true
    fi
  fi

  # (d) mecari-csharp (pure C# port of Mecari)
  if [ "$skip_mcs" = 0 ]; then
    log "mecari-csharp"
    if ! BENCH_ITERATIONS="$iterations" BENCH_WARMUP="$warmup" \
        bash "$here/mecari_csharp/run.sh" "$work/corpus.lp" "$models_dir" "$rdir" "${model_list[@]}" \
        > "$work/mecari_csharp.log" 2>&1; then
      log "mecari-csharp failed (see $work/mecari_csharp.log); continuing"
      tail -5 "$work/mecari_csharp.log" >&2 || true
    fi
  fi
done

agg_args=(--runs "$runs" --out-dir "$out")
for u in ${umecari_json[@]+"${umecari_json[@]}"}; do agg_args+=(--umecari-json "$u"); done
[ "$quick" = 1 ] && agg_args+=(--quick)
"$python" "$here/aggregate.py" "${agg_args[@]}"
