#!/usr/bin/env bash
# Formal local benchmark: the protocol behind the numbers in docs/BENCHMARKS.md.
#
# Usage (macOS / Linux, from the repository root, on a quiet machine):
#   bash benchmarks/run_local_formal.sh <libmecari_capi> <models-dir>
#   e.g. bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models
#
# Protocol:
#   - 1 warm-up pass over the corpus (excluded) + 5 measured passes, single thread, per model and runner;
#   - 3 rounds, run one after another (never in parallel):
#       C#:          UMecari.Benchmarks 3 times; the round with the lowest sum of per-model p50 is kept;
#       comparison:  run_compare.sh --rounds 3 (native C incl. 8 threads, Python ctypes; per
#                    runner/model the round with the lowest p50 is kept by aggregate.py);
#   - the 1-minute load average is checked before starting (and recorded per round), together
#     with OS, CPU, the native library's pin and sha256, the model sha256s and tool versions.
#
# Output ($BENCH_OUT_DIR, default benchmarks/results):
#   <platform>-<yyyymmdd>.{json,md}           selected C# round + "formal" block (rounds, environment)
#   compare-<platform>-<yyyymmdd>.{json,md}   comparison table (best of 3 rounds per row)
#   Raw rounds stay in $BENCH_WORK_DIR (default build/bench-formal/<timestamp>); they are not committed.
#
# Environment (optional):
#   BENCH_ROUNDS (3), BENCH_ITERATIONS (5), BENCH_WARMUP (1), BENCH_MODELS (all four),
#   BENCH_THREADS_NATIVE (8; empty = no multi-thread native row),
#   BENCH_MAX_LOAD (default: logical CPUs / 4, at least 2) - refuse to start above this 1-minute load,
#   BENCH_FORCE=1 to start anyway (the load is still recorded), BENCH_EXTERNAL=1 to also run
#   mecari-csharp and dot-net-g2p (clones + downloads), BENCH_OUT_DIR, BENCH_WORK_DIR, DOTNET, PYTHON.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
die() { echo "run_local_formal.sh: $*" >&2; exit 1; }
log() { echo "run_local_formal.sh: $*" >&2; }

[ $# -ge 2 ] || die "usage: $0 <libmecari_capi> <models-dir>"
[ -f "$1" ] || die "native library not found: $1"
[ -d "$2" ] || die "models dir not found: $2"
lib="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
models_dir="$(cd "$2" && pwd)"
case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) die "Windows is not supported by this script (bench_capi.c is POSIX-only); use run_ci.sh with BENCH_COMPARE=0" ;; esac

rounds="${BENCH_ROUNDS:-3}"
iterations="${BENCH_ITERATIONS:-5}"
warmup="${BENCH_WARMUP:-1}"
models="${BENCH_MODELS:-readings,readings_pitch,prons,prons_pitch}"
threads_native="${BENCH_THREADS_NATIVE-8}"
dotnet="${DOTNET:-dotnet}"
python="${PYTHON:-python3}"
out="${BENCH_OUT_DIR:-$root/benchmarks/results}"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
work="${BENCH_WORK_DIR:-$root/build/bench-formal/$stamp}"
mkdir -p "$out" "$work/csharp" "$work/compare"

ncpu="$(getconf _NPROCESSORS_ONLN 2>/dev/null || sysctl -n hw.ncpu)"
max_load="${BENCH_MAX_LOAD:-$(( ncpu / 4 > 2 ? ncpu / 4 : 2 ))}"
load1() { "$python" -c 'import os; print(f"{os.getloadavg()[0]:.2f}")'; }

# Preflight: every requested model must exist.
IFS=',' read -r -a model_list <<< "$models"
for m in "${model_list[@]}"; do
  [ -f "$models_dir/mecari_$m.bin.xz" ] || die "model missing: $models_dir/mecari_$m.bin.xz"
done

l="$(load1)"
log "1-minute load average $l (limit $max_load, $ncpu logical CPUs)"
if "$python" -c "import sys; sys.exit(0 if float('$l') <= float('$max_load') else 1)"; then :; else
  [ "${BENCH_FORCE:-0}" = 1 ] || die "load average $l is above $max_load: close other heavy work and retry (BENCH_FORCE=1 to run anyway; the load is recorded)"
  log "BENCH_FORCE=1: running with load $l"
fi

# Environment record (written next to the raw rounds, merged into the final JSON).
"$python" -I - "$root" "$lib" "$models_dir" "$work/environment.json" "$models" <<'PY'
import hashlib, json, os, platform, subprocess, sys, datetime
root, lib, models_dir, out, models = sys.argv[1:6]
def sh(*c):
    try: return subprocess.check_output(c, stderr=subprocess.DEVNULL, timeout=20).decode().strip()
    except Exception: return None
def sha(p):
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""): h.update(b)
    return h.hexdigest()
pin = {}
for line in open(os.path.join(root, "native/upstream/PYMECARI"), encoding="utf-8"):
    if "=" in line and not line.startswith("#"):
        k, v = line.strip().split("=", 1); pin[k] = v
bi = os.path.join(os.path.dirname(lib), "build_info.json")
env = {
    "date_utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "os": platform.platform(), "os_version": (("macOS " + (sh("sw_vers", "-productVersion") or "?") + " (" + (sh("sw_vers", "-buildVersion") or "?") + ")") if sys.platform == "darwin" else sh("sh", "-c", ". /etc/os-release && echo $PRETTY_NAME")),
    "arch": platform.machine(), "logical_cpus": os.cpu_count(),
    "cpu": sh("sysctl", "-n", "machdep.cpu.brand_string") if sys.platform == "darwin" else sh("sh", "-c", "grep -m1 'model name' /proc/cpuinfo | cut -d: -f2"),
    "model": sh("sysctl", "-n", "hw.model") if sys.platform == "darwin" else None,
    "loadavg_at_start": list(os.getloadavg()),
    "umecari_commit": sh("git", "-C", root, "rev-parse", "HEAD"),
    "umecari_dirty": bool(sh("git", "-C", root, "status", "--porcelain")),
    "repo_pin": pin,
    "library": os.path.basename(lib), "library_sha256": sha(lib),
    "library_build_info": json.load(open(bi, encoding="utf-8")) if os.path.exists(bi) else None,
    "models": {m: {"file": f"mecari_{m}.bin.xz", "sha256": sha(os.path.join(models_dir, f"mecari_{m}.bin.xz"))} for m in models.split(",")},
    "dotnet": sh("dotnet", "--version"), "python": platform.python_version(),
    "cc": (sh("sh", "-c", "${CC:-$(command -v clang || command -v cc)} --version") or "").splitlines()[:1],
}
b = env["library_build_info"] or {}
if b.get("pymecari_commit") and b["pymecari_commit"] != pin.get("commit"):
    print(f"WARNING: library built from pymecari {b['pymecari_commit'][:7]}, checkout pins {pin.get('commit','?')[:7]}", file=sys.stderr)
json.dump(env, open(out, "w", encoding="utf-8"), indent=1)
PY

log "building UMecari.Benchmarks"
"$dotnet" build "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj" -c Release --nologo -v q

# C# rounds
csharp_json=()
for r in $(seq 1 "$rounds"); do
  log "C# round $r/$rounds (load $(load1))"
  j="$("$dotnet" run --project "$here/UMecari.Benchmarks/UMecari.Benchmarks.csproj" -c Release --no-build -- \
        --lib "$lib" --models-dir "$models_dir" --out-dir "$work/csharp" --iterations "$iterations" \
        --warmup "$warmup" --models "$models" --tag "r$r" | tail -1)"
  csharp_json+=("$j")
done

# Comparison runners (rounds interleaved inside run_compare.sh)
cargs=(--iterations "$iterations" --warmup "$warmup" --models "$models" --rounds "$rounds")
[ -n "$threads_native" ] && cargs+=(--threads-native "$threads_native")
[ "${BENCH_EXTERNAL:-0}" = 1 ] || cargs+=(--skip-dotnet-g2p --skip-mecari-csharp)
for j in "${csharp_json[@]}"; do cargs+=(--umecari-json "$j"); done
log "comparison runners, $rounds rounds (load $(load1))"
compare_md="$(bash "$here/compare/run_compare.sh" "$lib" "$models_dir" "$work/compare" "${cargs[@]}" | tail -1)"
cp "$compare_md" "${compare_md%.md}.json" "$out/"

# Select the C# round and write the final report.
"$python" -I - "$work/environment.json" "$out" "$(load1)" "${csharp_json[@]}" <<'PY'
import json, sys, pathlib
env_path, out, load_end, *rounds = sys.argv[1:]
env = json.load(open(env_path, encoding="utf-8"))
env["loadavg_1m_at_end"] = float(load_end)
runs = []
for p in rounds:
    run = json.load(open(p, encoding="utf-8"))
    ms = [m for m in run["models"] if not m.get("skipped")]
    runs.append((sum(m["latency_us"]["p50"] for m in ms), p, run))
runs.sort(key=lambda x: x[0])
best_sum, best_path, best = runs[0]
best["formal"] = {
    "protocol": f"{best['options']['warmup_passes']} warm-up + {best['options']['iterations']} measured passes; "
                f"best of {len(runs)} rounds (lowest sum of per-model p50)",
    "selected_round": best["options"].get("tag"),
    "p50_sum_us_by_round": {r[2]["options"].get("tag"): round(r[0], 1) for r in sorted(runs, key=lambda x: x[1])},
    "loadavg_1m_by_round": {r[2]["options"].get("tag"): r[2]["machine"]["load_avg1m_at_start"] for r in sorted(runs, key=lambda x: x[1])},
    "environment": env,
}
stem = pathlib.Path(best_path).stem.rsplit("-", 1)[0]  # drop the -rN tag
o = pathlib.Path(out)
(o / f"{stem}.json").write_text(json.dumps(best, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
md = pathlib.Path(best_path).with_suffix(".md").read_text(encoding="utf-8")
f = best["formal"]
md += ("\n## Protocol and rounds\n\n"
       f"{f['protocol']}. Selected round: `{f['selected_round']}`.\n\n"
       "| Round | Sum of per-model p50 (µs) | Load avg (1 min) at start |\n|---|---:|---:|\n"
       + "".join(f"| {k} | {v:,.1f} | {f['loadavg_1m_by_round'][k]:.2f} |\n" for k, v in f["p50_sum_us_by_round"].items())
       + f"\nLoad average at the end: {env['loadavg_1m_at_end']:.2f}. Library sha256 `{env['library_sha256'][:12]}…`, "
       f"checkout pin `{env['repo_pin'].get('commit','?')[:7]}`, uMecari `{(env['umecari_commit'] or '?')[:7]}`"
       + (" (dirty tree)" if env["umecari_dirty"] else "") + ".\n")
(o / f"{stem}.md").write_text(md, encoding="utf-8")
print(o / f"{stem}.md")
print(o / f"{stem}.json")
PY
log "comparison: $out/$(basename "$compare_md")"
log "raw rounds: $work"
