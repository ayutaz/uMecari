#!/usr/bin/env bash
# CI entry point of the uMecari benchmark suite.
#
# Usage:
#   bash benchmarks/run_ci.sh <path to libmecari_capi.{dylib,so,dll}> <models-dir>
#
# Writes:
#   $BENCH_OUT_DIR/<platform>-<yyyymmdd>.{json,md}          UMecari.Benchmarks (C# API, all models)
#   $BENCH_OUT_DIR/compare-<platform>-<yyyymmdd>.{json,md}  native C / Python ctypes / uMecari side by side
#   and appends both Markdown reports to $GITHUB_STEP_SUMMARY when it is set.
#
# Environment (all optional):
#   BENCH_OUT_DIR       output directory (default: benchmarks/results)
#   BENCH_ITERATIONS    measured passes over the corpus (default: 3)
#   BENCH_WARMUP        warm-up passes (default: 1)
#   BENCH_MODELS        comma list (default: readings,readings_pitch,prons,prons_pitch)
#   BENCH_QUICK=1       1 iteration, concurrency up to 4, no raw-JSON pass (smoke)
#   BENCH_COMPARE=0     skip the comparison runners (native C, Python ctypes)
#   BENCH_EXTERNAL=1    also run dot-net-g2p and mecari-csharp (clones + downloads; slow)
#   DOTNET, PYTHON      executables (default: dotnet, python3)
# Requirements: .NET SDK 8+ (net8.0, RollForward=Major), python3, a C compiler for the
# native runner (clang/cc; skipped on Windows). Exit code != 0 only if the C# benchmark fails.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
[ $# -ge 2 ] || { echo "usage: $0 <libmecari_capi> <models-dir>" >&2; exit 2; }
lib="$1"; models_dir="$2"
[ -f "$lib" ] || { echo "run_ci.sh: native library not found: $lib" >&2; exit 1; }
[ -d "$models_dir" ] || { echo "run_ci.sh: models dir not found: $models_dir" >&2; exit 1; }

out="${BENCH_OUT_DIR:-$root/benchmarks/results}"
iterations="${BENCH_ITERATIONS:-3}"
warmup="${BENCH_WARMUP:-1}"
models="${BENCH_MODELS:-readings,readings_pitch,prons,prons_pitch}"
dotnet="${DOTNET:-dotnet}"
python="${PYTHON:-python3}"
mkdir -p "$out"

case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) is_windows=1 ;;
  *) is_windows=0 ;;
esac

echo "::group::build UMecari.Benchmarks"
"$dotnet" build "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj" -c Release --nologo -v q
echo "::endgroup::"

args=(--lib "$lib" --models-dir "$models_dir" --out-dir "$out" --iterations "$iterations"
      --warmup "$warmup" --models "$models" --package-dir "$root/Packages/com.ayutaz.umecari")
[ "${BENCH_QUICK:-0}" = 1 ] && args+=(--quick)

echo "::group::UMecari.Benchmarks"
bench_json="$("$dotnet" run --project "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj" -c Release --no-build -- "${args[@]}" | tail -1)"
echo "::endgroup::"
bench_md="${bench_json%.json}.md"
echo "result: $bench_json"

compare_md=""
if [ "${BENCH_COMPARE:-1}" = 1 ] && [ "$is_windows" = 0 ]; then
  echo "::group::comparison runners"
  cargs=(--iterations "$iterations" --warmup "$warmup" --models "$models" --umecari-json "$bench_json")
  if [ "${BENCH_EXTERNAL:-0}" != 1 ]; then cargs+=(--skip-dotnet-g2p --skip-mecari-csharp); fi
  if compare_md="$(bash "$here/compare/run_compare.sh" "$lib" "$models_dir" "$out/compare" "${cargs[@]}" | tail -1)"; then
    cp "$compare_md" "${compare_md%.md}.json" "$out/" 2>/dev/null || true
    compare_md="$out/$(basename "$compare_md")"
  else
    echo "run_ci.sh: comparison runners failed (non-fatal)" >&2
    compare_md=""
  fi
  echo "::endgroup::"
fi

if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    cat "$bench_md"
    echo
    [ -n "$compare_md" ] && [ -f "$compare_md" ] && cat "$compare_md"
    echo
    echo "> GitHub-hosted runners are shared VMs: absolute numbers are noisy and not comparable to local runs. Use them for trends and regressions only."
  } >> "$GITHUB_STEP_SUMMARY"
fi
echo "markdown: $bench_md ${compare_md}"
