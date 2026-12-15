# uMecari benchmarks

Measured results and their interpretation live in [`docs/BENCHMARKS.md`](../docs/BENCHMARKS.md).
This folder holds the tools.

| Path | What |
|---|---|
| `UMecari.Benchmarks/` | .NET 8 console (RollForward Major, C# 9) that compiles `Runtime/Core/**` like the unit tests and measures the public C# API against the real native library. |
| `native/bench_capi.c` | Baseline in plain C over the same C ABI (no managed layer). |
| `compare/` | Runners that push the same corpus through other stacks, plus `run_compare.sh` / `aggregate.py`. |
| `run_ci.sh` | CI entry point (used by `.github/workflows/benchmark.yml`). |
| `results/` | Reports: `<platform>-<yyyymmdd>.{json,md}` and `compare-<platform>-<yyyymmdd>.{json,md}`. |

## Requirements

- The native library (`scripts/build_native.sh` → `build/native/<platform>/libmecari_capi.{dylib,so}`).
- The four models in one folder (`build/models/mecari_{readings,readings_pitch,prons,prons_pitch}.bin.xz`).
- .NET SDK 8 or newer, Python 3.9+, clang or cc. `xz` (optional) to report decompressed model sizes.

## UMecari.Benchmarks

```bash
dotnet run --project benchmarks/UMecari.Benchmarks -c Release -- \
  --lib build/native/macos-arm64/libmecari_capi.dylib --models-dir build/models \
  [--corpus tests/golden/test_sentences.tsv] [--iterations 5] [--warmup 1] \
  [--models readings,prons] [--concurrency 1,2,4,8] [--out-dir benchmarks/results] [--tag name] [--quick]
```

Per model it measures:

| Metric | How |
|---|---|
| File read | `File.ReadAllBytes` of the `.bin.xz` (separate from init). |
| Init | `MecariAnalyzer.CreateFromBytes` (native XZ decompression + FlatBuffer verification + engine build + info JSON parse). |
| First call | First `Analyze` after init (cold caches). |
| Memory | RSS (`Process.WorkingSet64` and, on macOS/Linux, `ps -o rss`) and managed heap before init, after init, after the run, after `Dispose`. "Native part" = RSS delta − managed heap delta. |
| Latency | `Analyze` for every sentence × `--iterations` after `--warmup` full passes; p50/p95/p99/mean/min/max (nearest rank), wall clock (`Stopwatch`) **and** thread CPU time (`clock_gettime(CLOCK_THREAD_CPUTIME_ID)`), plus the 1-minute load average. |
| Managed overhead | Same loop with `IMecariEngineHandle.AnalyzeJson` only (P/Invoke + UTF-8, no JSON parse). |
| Allocations / GC | `GC.GetAllocatedBytesForCurrentThread` delta per call and per input char; `GC.CollectionCount(0/1/2)` deltas. |
| Batch throughput | `AnalyzeBatchAsync(texts, maxConcurrency)` for each `--concurrency` value (corpus × max(2, iterations) sentences). |
| Thread scaling | N dedicated threads sharing one analyzer, same work split by an atomic counter. |
| Sizes | Native library, model files (and decompressed size via `xz --robot --list`), UPM package with/without `Runtime/Plugins` binaries. |

`--quick` = 1 iteration, concurrency ≤ 4, no raw-JSON pass (CI smoke).

## Comparison runners

```bash
bash benchmarks/compare/run_compare.sh <libmecari_capi> <models-dir> <out-dir> \
  [--iterations 5] [--warmup 1] [--models a,b] [--umecari-json <UMecari.Benchmarks result.json>] \
  [--skip-dotnet-g2p] [--skip-mecari-csharp] [--threads-native T]
```

| Runner | Output scope | Notes |
|---|---|---|
| `native-c` | Mecari analysis, raw ABI JSON | `native/bench_capi.c`, linked against the same library. The floor every binding is measured against. |
| `umecari-csharp` / `-raw` | Mecari analysis (parsed / raw JSON) | Rows taken from a `UMecari.Benchmarks` result (`--umecari-json`). |
| `python-ctypes` / `-parse` | Mecari analysis (raw JSON / `json.loads`) | `compare/bench_python_ctypes.py` over `scripts/compat/mecari_ctypes.py`. **Not pymecari** (its Python binding is not released); it is the same C ABI called through ctypes. |
| `mecari-csharp` | Mecari analysis (pure C# port) | `compare/mecari_csharp/run.sh`; clones the port (with its `origin/` submodule) when `MECARI_CSHARP_ROOT` is not set; needs .NET 10 SDK. |
| `dot-net-g2p` | **Different task**: dictionary-based G2P (naist-jdic) → phonemes | `compare/dotnet_g2p/run.sh`; downloads the dictionary into a cache dir. Context only, not a like-for-like comparison. |

Shared conditions: the same sentences (`tests/golden/test_sentences.tsv`, converted once by
`compare/prepare_corpus.py` into a length-prefixed `.lp` file so every language reads identical
bytes), model/dictionary load excluded from per-sentence latency and reported separately,
warm-up passes excluded, single thread unless `threads` says otherwise.

### Common runner JSON schema

```json
{"runner": "native-c", "label": "...", "output_scope": "...", "model": "readings", "threads": 1,
 "corpus_sentences": 359, "iterations": 5, "warmup_passes": 1, "measured_calls": 1795,
 "file_read_ms": 2.9, "init_ms": 2190.6,
 "latency_us": {"p50": 0, "p95": 0, "p99": 0, "mean": 0, "min": 0, "max": 0},
 "cpu_us": {"p50": 0, "p95": 0, "p99": 0, "mean": 0},
 "throughput_sentences_per_s": 0, "loadavg_1m": 0,
 "rss_kb": {"before_init": 0, "after_init": 0, "after_run": 0},
 "errors": 0, "runtime": "...", "notes": "..."}
```

`cpu_us`, `file_read_ms` and `loadavg_1m` are optional.

## CI

```bash
bash benchmarks/run_ci.sh <libmecari_capi> <models-dir>
```

Builds and runs `UMecari.Benchmarks` and the native C / Python ctypes runners, writes reports to
`$BENCH_OUT_DIR` (default `benchmarks/results`) and appends them to `$GITHUB_STEP_SUMMARY`.
Environment: `BENCH_ITERATIONS` (3), `BENCH_WARMUP` (1), `BENCH_MODELS`, `BENCH_QUICK=1`,
`BENCH_COMPARE=0` (C# only), `BENCH_EXTERNAL=1` (also dot-net-g2p and mecari-csharp), `DOTNET`, `PYTHON`.
On Windows only the C# benchmark runs. GitHub-hosted runners are shared VMs: use their numbers
for trends, not as absolute performance.

## Reading the numbers

- On a busy machine, wall-clock tails (p95/p99) are dominated by scheduling. Check `loadavg_1m`
  and compare **CPU** percentiles, which are not inflated by waiting for a core.
- A handful of long sentences (`long-*`, up to 6.5 KB) dominate the mean; use p50 for typical
  sentence cost and the per-category table for the rest.
