# uMecari benchmarks

Measured results and their interpretation live in [`docs/BENCHMARKS.md`](../docs/BENCHMARKS.md).
This folder holds the tools.

| Path | What |
|---|---|
| `UMecari.Benchmarks/` | .NET 8 console (RollForward Major, C# 9) that compiles `Runtime/Core/**` like the unit tests and measures the public C# API against the real native library. |
| `native/bench_capi.c` | Baseline in plain C over the same C ABI (no managed layer). |
| `compare/` | Runners that push the same corpus through other stacks, plus `run_compare.sh` / `aggregate.py`. |
| `run_ci.sh` | CI entry point (used by `.github/workflows/benchmark.yml`). |
| `run_local_formal.sh` | The formal local protocol (warm-up 1 + 5 measured passes, best of 3 rounds, load check, environment record). |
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

### Common runner JSON schema (`umecari-runner/1`)

Every runner other than `UMecari.Benchmarks` writes **one JSON object per runner × model** in this
shape; `compare/aggregate.py` reads them (`--runs <dir>` recursively, or `--runner-json <file>`
repeatedly) and converts `UMecari.Benchmarks` results (`--umecari-json`) into the same rows.
A file may also hold a JSON array of such objects.

```json
{"schema": "umecari-runner/1",
 "runner": "native-c", "label": "...", "output_scope": "mecari-analysis (...)", "model": "prons_pitch",
 "threads": 1, "corpus_sentences": 391, "iterations": 5, "warmup_passes": 1, "measured_calls": 1955,
 "init_ms": 547.0, "first_call_ms": 1.2, "file_read_ms": 2.1,
 "latency_us": {"p50": 0, "p95": 0, "p99": 0, "mean": 0, "min": 0, "max": 0},
 "cpu_us": {"p50": 0, "p95": 0, "p99": 0, "mean": 0},
 "throughput_sentences_per_s": 0, "loadavg_1m": 0,
 "rss_kb": {"before_init": 0, "after_init": 0, "after_run": 0},
 "errors": 0, "runtime": "...", "notes": "..."}
```

| Field | Required | Meaning |
|---|---|---|
| `schema` | optional | `umecari-runner/1`. |
| `runner` | yes | Runner id. `native-c`, `native-c-t<N>`, `umecari-csharp`, `umecari-csharp-raw`, `python-ctypes`, `python-ctypes-parse`, `mecari-csharp`, `dot-net-g2p`, and `unity-<scripting backend>-<platform>` for Unity players (below). |
| `model` | yes | Model name without prefix / extension (`readings`, `readings_pitch`, `prons`, `prons_pitch`). |
| `latency_us` | yes | Per-sentence wall clock of one analysis call over every measured call, µs: `p50`, `p95`, `p99` (nearest rank), `mean`, and optionally `min`, `max`. |
| `label`, `output_scope` | recommended | Human-readable description; what the call returns. `output_scope` starting with `g2p` puts the row in the "different task" table. |
| `threads` | recommended (default 1) | Concurrent callers. |
| `corpus_sentences`, `iterations`, `warmup_passes`, `measured_calls` | recommended | `measured_calls` = sentences × iterations. Warm-up passes are excluded from latency. |
| `init_ms` | recommended | Model load (engine creation from the `.bin.xz` bytes), excluded from latency. Not download time. |
| `first_call_ms` | optional | First analysis call right after init (cold caches). |
| `file_read_ms`, `cpu_us`, `throughput_sentences_per_s`, `loadavg_1m`, `rss_kb`, `notes` | optional | |
| `errors` | recommended (default 0) | Calls that returned an error. |
| `runtime` | recommended | Runtime / build description (e.g. `mecari_build_info()`, `.NET 10.0.10`, `Unity 6000.3.19f1 IL2CPP`). |
| `is_real_inference` | optional | Must not be `false`: aggregate.py rejects such rows (MockBackend numbers are never reported). |

Aliases accepted by aggregate.py (normalized on load): `latency_ms` (same keys, converted to µs)
for `latency_us`, and `model_load_ms` for `init_ms`. New runners should write `latency_us` / `init_ms`.

#### Unity player runners

A Unity player (Mono, IL2CPP or WebGL) that runs the corpus writes the same schema with:

| Field | Value |
|---|---|
| `runner` | `unity-<scripting backend, lower case: mono / il2cpp>-<player platform>`, e.g. `unity-il2cpp-android-arm64`, `unity-mono-macos-arm64`, `unity-il2cpp-ios-sim-arm64`, `unity-il2cpp-webgl` |
| `output_scope` | `mecari-analysis (parsed MecariAnalysisResult with tokens/accent phrases)` (the call is `MecariAnalyzer.Analyze`) |
| `init_ms` | `MecariAnalyzer.CreateFromBytes` (model bytes already in memory; download and file read excluded) |
| `first_call_ms` | first `Analyze` after init |
| `latency_us` | every `Analyze` over the corpus × `iterations`, after `warmup_passes` |
| `platform` | player platform id (as in `runner`) |
| `unity_version` | e.g. `6000.3.19f1` |
| `scripting_backend` | `Mono` or `IL2CPP` |
| `mecari_backend` | `native` or `webgl` |
| `is_real_inference` | `true` (the analyzer's `IsRealInference`) |
| `native_build_info`, `device`, `date_utc` | optional: `mecari_build_info()`, device / simulator / browser description, run time |

aggregate.py puts these rows in a separate "Unity players" table with platform, Unity version and
scripting backend, because they are measured on their own device, not on the machine that aggregates.

## CI

```bash
bash benchmarks/run_ci.sh <libmecari_capi> <models-dir>
```

Builds and runs `UMecari.Benchmarks` and the native C / Python ctypes runners, writes reports to
`$BENCH_OUT_DIR` (default `benchmarks/results`) with a `status.txt` (what ran, what was skipped and
why) and appends both to `$GITHUB_STEP_SUMMARY`.
Environment: `BENCH_ITERATIONS` (3), `BENCH_WARMUP` (1), `BENCH_MODELS`, `BENCH_QUICK=1` (1 measured pass;
reports are marked as a quick smoke run, not benchmark results), `BENCH_COMPARE=0` (C# only),
`BENCH_EXTERNAL=1` (also dot-net-g2p and mecari-csharp), `BENCH_PLATFORM`, `BENCH_TAG`, `DOTNET`, `PYTHON`.
On Windows (Git Bash) only the C# benchmark runs; the comparison runners are reported as skipped
(`bench_capi.c` is POSIX-only). The exit code is non-zero if the C# benchmark fails or if requested
comparison runners fail.

`.github/workflows/benchmark.yml` runs it weekly (Monday 03:17 UTC) and on manual dispatch
(inputs `quick`, `models`) on `ubuntu-24.04` (linux-x86_64), `macos-15` (macos-arm64) and
`windows-2025` (windows-x64), with the library from `native-build.yml` (checked against the pin in
`native/upstream/PYMECARI`) and the four models (sha256-verified). Results are uploaded as the
`benchmark-<label>` artifacts (90 days). GitHub-hosted runners are shared VMs: use their numbers
for trends, not as absolute performance; the workflow is never a gate.

## Formal local run

The numbers in `docs/BENCHMARKS.md` come from this protocol. Run it on a quiet machine:

```bash
bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models
```

- 1 warm-up pass + 5 measured passes per runner and model, single thread (plus native C with 8 threads);
- 3 rounds one after another: `UMecari.Benchmarks` 3 times (the round with the lowest sum of
  per-model p50 is kept), and `run_compare.sh --rounds 3` (best p50 per runner / model);
- refuses to start when the 1-minute load average is above `BENCH_MAX_LOAD` (default: logical
  CPUs / 4, at least 2; `BENCH_FORCE=1` runs anyway); load per round and at the end is recorded;
- records OS, CPU, uMecari commit, the checkout's pin, the library's `build_info.json` and sha256,
  model sha256s and tool versions in the `formal` block of the JSON (and warns if the library was
  not built from the checkout's pin);
- writes `benchmarks/results/<platform>-<yyyymmdd>.{json,md}` and
  `compare-<platform>-<yyyymmdd>.{json,md}`; raw rounds stay in `build/bench-formal/<timestamp>/`.

Options: `BENCH_ROUNDS`, `BENCH_ITERATIONS`, `BENCH_WARMUP`, `BENCH_MODELS`, `BENCH_THREADS_NATIVE`
(8), `BENCH_EXTERNAL=1` (also mecari-csharp and dot-net-g2p), `BENCH_OUT_DIR`, `BENCH_WORK_DIR`.

## Reading the numbers

- On a busy machine, wall-clock tails (p95/p99) are dominated by scheduling. Check `loadavg_1m`
  and compare **CPU** percentiles, which are not inflated by waiting for a core.
- A handful of long sentences (`long-*`, up to 6.5 KB) dominate the mean; use p50 for typical
  sentence cost and the per-category table for the rest.
