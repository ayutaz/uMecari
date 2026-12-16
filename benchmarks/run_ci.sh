#!/usr/bin/env bash
# CI entry point of the uMecari benchmark suite (used by .github/workflows/benchmark.yml).
#
# Usage:
#   bash benchmarks/run_ci.sh <path to libmecari_capi.{dylib,so} or mecari_capi.dll> <models-dir>
#
# Writes:
#   $BENCH_OUT_DIR/<platform>-<yyyymmdd>[-<tag>].{json,md}          UMecari.Benchmarks (C# API)
#   $BENCH_OUT_DIR/compare-<platform>-<yyyymmdd>.{json,md}          native C / Python ctypes / uMecari side by side
#   $BENCH_OUT_DIR/status.txt                                       what ran, what was skipped and why
#   and appends a summary (status lines first, then the Markdown reports) to $GITHUB_STEP_SUMMARY when set.
#
# Environment (all optional):
#   BENCH_OUT_DIR       output directory (default: benchmarks/results)
#   BENCH_ITERATIONS    measured passes over the corpus (default: 3)
#   BENCH_WARMUP        warm-up passes (default: 1)
#   BENCH_MODELS        comma list (default: readings,readings_pitch,prons,prons_pitch)
#   BENCH_QUICK=1       smoke: 1 iteration, concurrency up to 4, no raw-JSON pass; reports say "quick"
#   BENCH_COMPARE=0     skip the comparison runners (native C, Python ctypes)
#   BENCH_EXTERNAL=1    also run dot-net-g2p and mecari-csharp (clones + downloads; slow)
#   BENCH_PLATFORM      platform id used in file names (default: what the runner detects, e.g. linux-x64)
#   BENCH_TAG           suffix of the C# result file name
#   DOTNET, PYTHON      executables (default: dotnet, python3)
# Requirements: .NET SDK 8+ (net8.0, RollForward=Major), python3, a C compiler for the
# native runner (clang/cc).
#
# Windows (Git Bash): only the C# benchmark runs. The comparison runners are skipped, and the
# summary says so: benchmarks/native/bench_capi.c uses pthreads, clock_gettime and getloadavg
# (POSIX), and run_compare.sh links it with -lmecari_capi, for which the CI artifact ships no
# import library. A skip is reported as a skip, never as a result.
#
# Exit code: != 0 if the C# benchmark fails, or if the comparison runners were requested
# (non-Windows, BENCH_COMPARE != 0) and failed. The summary and status.txt are written either way.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
[ $# -ge 2 ] || { echo "usage: $0 <libmecari_capi> <models-dir>" >&2; exit 2; }
lib="$1"; models_dir="$2"
[ -f "$lib" ] || { echo "run_ci.sh: native library not found: $lib" >&2; exit 1; }
[ -d "$models_dir" ] || { echo "run_ci.sh: models dir not found: $models_dir" >&2; exit 1; }
lib="$(cd "$(dirname "$lib")" && pwd)/$(basename "$lib")"
models_dir="$(cd "$models_dir" && pwd)"

out="${BENCH_OUT_DIR:-$root/benchmarks/results}"
quick="${BENCH_QUICK:-0}"
iterations="${BENCH_ITERATIONS:-3}"
[ "$quick" = 1 ] && iterations=1
warmup="${BENCH_WARMUP:-1}"
models="${BENCH_MODELS:-readings,readings_pitch,prons,prons_pitch}"
dotnet="${DOTNET:-dotnet}"  # PYTHON is read by compare/run_compare.sh
mkdir -p "$out"
out="$(cd "$out" && pwd)"

case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) is_windows=1 ;;
  *) is_windows=0 ;;
esac
# Paths handed to native Windows programs (dotnet) must be Windows paths; paths they print
# come back as Windows paths and are converted for bash.
winpath() { if [ "$is_windows" = 1 ]; then cygpath -m "$1"; else printf '%s\n' "$1"; fi; }
unixpath() { if [ "$is_windows" = 1 ]; then cygpath -u "$1"; else printf '%s\n' "$1"; fi; }

status_csharp="not run (failed before it started)"
status_compare="not run"
bench_md=""
compare_md=""

# shellcheck disable=SC2329 # invoked by the EXIT trap
finish() {
  rc=$?
  {
    echo "C# benchmark (UMecari.Benchmarks): $status_csharp"
    echo "Comparison runners (native C, Python ctypes): $status_compare"
  } > "$out/status.txt"
  if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
    {
      echo "## Benchmark: ${BENCH_PLATFORM:-$(uname -s)-$(uname -m)}"
      echo
      if [ "$quick" = 1 ]; then
        echo "> [!NOTE]"
        echo "> Quick smoke run (1 measured pass): checks the harness end to end. Not benchmark results."
        echo
      fi
      echo "> [!CAUTION]"
      echo "> GitHub-hosted runners are shared VMs: absolute numbers are noisy (often 10-30% between runs) and not comparable to local runs. Use them for trends only; this workflow is not a gate."
      echo
      echo "| Part | Status |"
      echo "|---|---|"
      echo "| C# benchmark (UMecari.Benchmarks) | $status_csharp |"
      echo "| Comparison runners (native C, Python ctypes) | $status_compare |"
      echo
      if [ -n "$bench_md" ] && [ -f "$bench_md" ]; then cat "$bench_md"; echo; fi
      if [ -n "$compare_md" ] && [ -f "$compare_md" ]; then cat "$compare_md"; echo; fi
    } >> "$GITHUB_STEP_SUMMARY"
  fi
  cat "$out/status.txt" >&2
  exit "$rc"
}
trap finish EXIT

echo "::group::build UMecari.Benchmarks"
"$dotnet" build "$(winpath "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj")" -c Release --nologo -v q
echo "::endgroup::"

args=(--lib "$(winpath "$lib")" --models-dir "$(winpath "$models_dir")" --out-dir "$(winpath "$out")"
      --iterations "$iterations" --warmup "$warmup" --models "$models"
      --package-dir "$(winpath "$root/Packages/com.ayutaz.umecari")"
      --corpus "$(winpath "$root/tests/golden/test_sentences.tsv")")
[ "$quick" = 1 ] && args+=(--quick)
[ -n "${BENCH_PLATFORM:-}" ] && args+=(--platform "$BENCH_PLATFORM")
[ -n "${BENCH_TAG:-}" ] && args+=(--tag "$BENCH_TAG")

echo "::group::UMecari.Benchmarks"
status_csharp="failed"
bench_json="$("$dotnet" run --project "$(winpath "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj")" -c Release --no-build -- "${args[@]}" | tail -1 | tr -d '\r')"
echo "::endgroup::"
bench_json="$(unixpath "$bench_json")"
[ -f "$bench_json" ] || { echo "run_ci.sh: UMecari.Benchmarks did not report a result file" >&2; exit 1; }
bench_md="${bench_json%.json}.md"
status_csharp="ran ($iterations measured pass(es), $warmup warm-up, models $models)"
echo "result: $bench_json"

compare_rc=0
if [ "${BENCH_COMPARE:-1}" != 1 ]; then
  status_compare="skipped (BENCH_COMPARE=0)"
elif [ "$is_windows" = 1 ]; then
  status_compare="**skipped on Windows** (bench_capi.c is POSIX-only and no import library is shipped); no native C / Python ctypes numbers for this platform"
else
  echo "::group::comparison runners"
  cargs=(--iterations "$iterations" --warmup "$warmup" --models "$models" --umecari-json "$bench_json")
  if [ "${BENCH_EXTERNAL:-0}" != 1 ]; then cargs+=(--skip-dotnet-g2p --skip-mecari-csharp); fi
  [ "$quick" = 1 ] && cargs+=(--quick)
  if compare_md="$(bash "$here/compare/run_compare.sh" "$lib" "$models_dir" "$out/compare" "${cargs[@]}" | tail -1)" \
      && [ -f "$compare_md" ]; then
    cp "$compare_md" "${compare_md%.md}.json" "$out/"
    compare_md="$out/$(basename "$compare_md")"
    status_compare="ran"
    [ "${BENCH_EXTERNAL:-0}" = 1 ] || status_compare="ran (external runners dot-net-g2p / mecari-csharp not requested)"
  else
    echo "::error::comparison runners failed (see the log above)"
    status_compare="**failed** (see the job log)"
    compare_md=""
    compare_rc=1
  fi
  echo "::endgroup::"
fi

echo "markdown: $bench_md ${compare_md}"
exit "$compare_rc"
