# Benchmarks

How fast uMecari is with real Mecari inference (the official Mecari C++ core behind the C ABI v1,
the four official models). The only full benchmark so far is from one macOS arm64 laptop under .NET,
made with the library from an earlier pin (`e574794`) and the 359-sentence corpus of that time.
Unity players have single-call smoke timings only; those are not benchmarks.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

| Environment | What exists | Status |
|---|---|---|
| macOS arm64, .NET (CoreCLR) | full benchmark with the tools in [`benchmarks/`](../benchmarks/README.md) | ✅ pin `e574794`, 359 sentences (2026-12-15); 🚧 formal re-run on `b481dc9` (391 sentences) pending — only a quick smoke of the harness ran on it ([Methodology](#methodology)) |
| Unity players (Mono, IL2CPP, WebGL) on macOS, iOS Simulator, Android emulator, headless Chrome | one `Analyze` call per smoke run (single-call timings) | 🚧 no benchmark |
| Linux x86_64 / Windows x64 / macOS arm64 on GitHub-hosted runners (`benchmark.yml`) | workflow rewritten 2026-12-16 (weekly + manual) | 🚧 no CI run yet |
| Android / iOS devices, real browsers | – | 🚧 not measured |

## Results by environment

`prons_pitch` model, one short sentence (`今日はいい天気ですね。`) unless stated. Smoke timings are one call
each as reported by the smoke runner, in simulators, emulators or headless Chrome — **single-call
timings, not benchmarks and not device numbers**. Host for every local row: macOS 26.2, Apple M4 Max.
The first row is the only benchmark; it is from pin `e574794` with the 359-sentence corpus.

| Environment | Runtime | Pin | Create analyzer | Analyze | Source |
|---|---|---|---:|---:|---|
| macOS arm64 | .NET 10 CoreCLR, `MecariAnalyzer` | `e574794` | 547 ms | p50 455 µs over the corpus (359 sentences); 8,702 sentences/s with 8 threads | this page (benchmark) |
| macOS arm64 player | Unity 6000.3.19f1 / 6000.0.87f1, Mono | `b481dc9` | – | 4.66 ms / 5.1 ms (single call) | smoke |
| macOS x86_64 player (Rosetta) | Unity 6000.3.19f1 / 6000.0.87f1, Mono | `b481dc9` | – | 34.8 ms / 42.0 ms (single call) | smoke |
| iOS Simulator (iPhone 17 Pro, iOS 26.0) | Unity 6000.3.19f1, IL2CPP | `b481dc9` | – | 34.4 ms (single call) | smoke |
| Android emulator (arm64, API 36) | Unity 6000.3.19f1, IL2CPP | `b481dc9` | – | 39.2 ms (single call) | smoke |
| WebGL, headless Chrome 159 (SwiftShader, local server) | Unity 6000.3.19f1 / 6000.0.87f1, IL2CPP | `b481dc9` | – | 10.5 ms / 11.2 ms (single call) | smoke, [WEBGL.md](WEBGL.md) §6 |
| WebGL, headless Chrome 159 | Unity 6000.3.19f1 | `09bec65` | ≈1.0 s (`CreateFromBytes`) | ≈10 ms | smoke, [WEBGL.md](WEBGL.md) §6 |
| iOS Simulator, C `capi_smoke` | C ABI | `b481dc9` | 5039.5 ms | 11.24 ms | GitHub-hosted runner, [MOBILE.md](MOBILE.md) |
| iOS Simulator / Android emulator, C `capi_smoke` | C ABI | previous pin | 827 ms / 713–1075 ms | 0.26 ms / 0.39–1.45 ms (warm) | local, [MOBILE.md](MOBILE.md) |

## Methodology

### Environments

| Environment | Runner | Where | Status |
|---|---|---|---|
| macOS arm64, .NET | `benchmarks/run_local_formal.sh` (C# API + native C + Python ctypes) | maintainer laptop, quiet window | ✅ `e574794` (below); ⏳ re-run on `b481dc9` |
| Linux x86_64, Windows x64, macOS arm64, .NET | `benchmarks/run_ci.sh` via `.github/workflows/benchmark.yml` | GitHub-hosted runners (`ubuntu-24.04`, `windows-2025`, `macos-15`) | ⏳ first run pending. Windows: C# only (`bench_capi.c` is POSIX-only; reported as skipped) |
| Unity players (Mono / IL2CPP / WebGL), simulators, emulators, devices | a player-side corpus runner that writes the common JSON schema (`runner` = `unity-<backend>-<platform>`) | local | ⏳ planned; today only single-call smoke timings exist |

### Metrics

- **Model load** (`init_ms`): engine creation from the `.bin.xz` bytes (XZ decompression, FlatBuffer
  verification, engine build). File read and download are reported separately or excluded.
- **First call** (`first_call_ms`): the first analysis right after init.
- **Per-sentence latency** (`latency_us`): wall clock of each call over the corpus
  (`tests/golden/test_sentences.tsv`), p50 / p95 / p99 (nearest rank) / mean / min / max, after warm-up.
  The .NET and C runners also record thread CPU time.
- **Throughput and scaling** (.NET, C): sentences/s with 1–8 workers sharing one analyzer.
- **Memory**: RSS before / after init / after a corpus pass (fresh child process per model).
- **Allocations / GC** (.NET), **sizes** (library, models, package).
- Recorded with every run: OS, CPU, logical cores, 1-minute load average, runtime, uMecari commit,
  the library's pymecari commit (`build_info.json`) and sha256, and the checkout's pin.

The JSON schemas (C# result `umecari-bench/1`, per-runner rows `umecari-runner/1`, Unity runner
fields) are in [`benchmarks/README.md`](../benchmarks/README.md#common-runner-json-schema-umecari-runner1).

### Protocol

- **Formal (local)**: 1 warm-up pass + 5 measured passes per runner and model, single thread (plus
  native C with 8 threads), 3 rounds one after another, best round kept (C#: lowest sum of per-model
  p50; comparison runners: lowest p50 per runner and model). The script refuses to start when the
  1-minute load average is above logical CPUs / 4, and records the load of every round.
- **CI**: 1 warm-up + 3 measured passes, one round, on shared VMs. Numbers vary by 10–30% between
  runs; use them for trends only. The workflow is never a gate.
- **Quick smoke** (`--quick`, `BENCH_QUICK=1`, workflow input `quick`): 1 measured pass. It shows that
  the harness works; its reports are marked as such and are not benchmark results.

### Harness check on the current pin

On 2026-12-16 the harness ran end to end as a **quick smoke** on macOS 26.2, Apple M4 Max, with the
pin `b481dc9` library (`build/native/macos-arm64`, sha256 `66d9a016dddf…`) and the 391-sentence corpus:
`run_ci.sh` with `BENCH_QUICK=1` (UMecari.Benchmarks, `bench_capi.c`, Python ctypes; all four models,
391 calls each, 0 errors) and `run_local_formal.sh` with reduced settings (2 rounds × 1 pass, one model).
The machine was busy (1-minute load average 4.4–8.9 on 16 cores), so no numbers from these runs are
reported here. <!-- TODO(verify): formal run on b481dc9 (391 sentences) in a quiet window. -->

### How to run

```bash
# Formal local run (quiet machine; writes benchmarks/results/<platform>-<date>.{json,md} and compare-*.{json,md})
bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# What CI runs (BENCH_QUICK=1 for a smoke)
bash benchmarks/run_ci.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# On GitHub: Actions → Benchmark → Run workflow (inputs: quick, models); results in the
# benchmark-<label> artifacts and the job summary.
```

The rest of this page is the macOS arm64 .NET benchmark on pin `e574794` (359-sentence corpus).

## macOS arm64 (.NET), pin `e574794`, 359 sentences

Raw reports of this run:
[`benchmarks/results/macos-arm64-20261215.md`](../benchmarks/results/macos-arm64-20261215.md) (C# API, all metrics) and
[`benchmarks/results/compare-macos-arm64-20261215.md`](../benchmarks/results/compare-macos-arm64-20261215.md) (runners side by side), with JSON next to them.

### Machine and setup

| | |
|---|---|
| Machine | MacBook Pro `Mac16,6`, Apple M4 Max, 16 cores (12 performance + 4 efficiency), 64 GiB |
| OS | macOS 26.2 (25C56), arm64 |
| .NET | `UMecari.Benchmarks` targets net8.0 with `RollForward=Major`; it ran on .NET 10.0.10 (CoreCLR, workstation GC, tiered PGO) because only the .NET 10 SDK is installed |
| Python | CPython 3.14.5 |
| Native library | `build/native/macos-arm64/libmecari_capi.dylib` (5,208,248 B, arm64), built from pymecari `e574794` (an earlier pin, two before the current `b481dc9`; same C ABI header) over upstream Mecari `8c688b8`, Apple clang 17, ICU data embedded. `build_info`: `pymecari_native_version` `0.0.0+unknown` (a limitation of that pymecari version) |
| Date / commit | 2026-12-15 (03:44 UTC), uMecari `4ea2797` |
| Models | `mecari_{readings,readings_pitch,prons,prons_pitch}.bin.xz` (release `models-20261212`, sha256-verified) |
| Corpus | `tests/golden/test_sentences.tsv` as of that run (it has 391 sentences since pin `b481dc9`): 359 sentences in 22 categories, 25,411 UTF-8 bytes (incl. 2 empty strings and 4 long texts of 1.1–6.5 KB) |
| Protocol | 1 warm-up pass over the corpus (excluded), then 5 measured passes (1,795 calls) per runner and model, single thread unless stated. Model load measured separately and excluded from latency. |

#### Measurement conditions (important)

The machine was shared with several heavy builds (Bazel, Android NDK, Emscripten). During the
first runs the 1-minute load average was 50–185 on 16 cores, and the p50 latencies came out up to
**2× higher** than on an idle machine. Thread CPU time went up too, because threads landed on
efficiency cores or competed for caches. So:

- the numbers below come only from a **quiet window (load average 2.6–3.8)**;
- every runner asks macOS for QoS user-interactive (prefers performance cores);
- the comparison table keeps, for each runner/model, the **best of 3 rounds** (uMecari: best of 2
  full runs) by p50. Rounds were run one after another, never in parallel.

### Headline numbers

Single-sentence latency is the wall-clock p50 over the corpus, in µs (lower is better). All Mecari
rows run the same native engine. The only difference is the layer on top of it.

| Model | Init (ms)¹ | RSS +init (MiB)² | native C | uMecari `Analyze` | uMecari raw JSON³ | Python ctypes raw | mecari-csharp (pure C#) | uMecari, 8 threads (sent/s) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| readings | 335 | 102.6 | 153 | 187 | 152 | 157 | 254 (init 667 ms) | 19,485 |
| readings_pitch | 532 | 148.0 | 381 | 447 | 378 | 384 | 539 (init 1,053 ms) | 8,551 |
| prons | 343 | 102.7 | 156 | 172 | 161 | 161 | 257 (init 672 ms) | 18,887 |
| prons_pitch | 547 | 147.7 | 374 | 455 | 379 | 376 | 571 (init 1,066 ms) | 8,702 |

¹ `MecariAnalyzer.CreateFromBytes`: XZ decompression, FlatBuffer verification, engine build. Reading
the file is separate (1.4–2.6 ms). The native C runner needs 350–565 ms for the same step, so the
managed wrapper adds no measurable init cost.
² RSS increase of `CreateFromBytes` in a fresh process per model. The native C runner: 100.6 / 146.0 / 100.7 / 145.8 MiB.
³ `IMecariEngineHandle.AnalyzeJson`: P/Invoke and UTF-8 marshalling only, no JSON parsing.

What the numbers say:

- **P/Invoke costs nothing measurable.** The C# raw path (152–379 µs) equals the C runner (153–381 µs)
  within run-to-run noise.
- **Building C# result objects adds 10–22% at p50.** Parsing the ABI JSON into
  `MecariAnalysisResult` (tokens, pron parts, accent phrases) adds 11–35 µs for the plain models and
  70–76 µs for the pitch models (accent-phrase building). For comparison, Python's `json.loads` on
  the same JSON adds 17–20 µs.
- **Pitch models cost about 2.5× more per sentence** than the plain models (accent prediction),
  load about 60% slower, and use about 45 MiB more memory.
- **Compared with mecari-csharp** (an independent pure-C# port of Mecari, same models, same output
  for the spot-checked sentence): uMecari is 1.2–1.5× faster at p50, initializes about 2× faster
  (its managed XZ decoder takes 0.6–1.3 s), and uses 15–36 MiB less memory per model. mecari-csharp's
  p95 is also 1.7–3.9× higher (1.3–2.5 ms vs 0.35–0.8 ms).
- **Throughput scales well up to 8 threads** on one shared analyzer, at 5.0–6.0×
  (native C 8 threads: 20.6k sentences/s for readings). This confirms the ABI's thread-safety
  contract and shows no lock contention in the wrapper.

### Details (uMecari C# API)

From [`macos-arm64-20261215.md`](../benchmarks/results/macos-arm64-20261215.md) (run r4, load average 2.6–3.8).

#### Latency distribution (µs, one thread, warm)

| Model | p50 | p95 | p99 | mean | CPU p50 | single-thread sent/s |
|---|---:|---:|---:|---:|---:|---:|
| readings | 187 | 369 | 4,156 | 332 | 187 | 3,011 |
| readings_pitch | 447 | 777 | 10,071 | 774 | 447 | 1,292 |
| prons | 181 | 369 | 3,938 | 324 | 181 | 3,087 |
| prons_pitch | 455 | 791 | 10,066 | 786 | 455 | 1,272 |

p99 and the mean come almost entirely from the four `long-*` texts (readings: p50 5.4 ms, mean
13 ms for those). Typical sentences of 10–40 characters take 150–350 µs (`normal` p50 214 µs,
`context_reading` 231 µs, `date` 349 µs). Whitespace-only and emoji inputs take under 100 µs. Cost
grows with input length, so a game that analyzes long texts should use `AnalyzeAsync` /
`AnalyzeBatchAsync` off the main thread.

#### First call, allocations, GC

| Model | First `Analyze` after init (ms) | Managed bytes / `Analyze` | bytes / input char | GCs in 1,795 calls (gen0/1/2) | raw `AnalyzeJson` bytes/call |
|---|---:|---:|---:|---:|---:|
| readings | 3.2 | 28,575 | 1,142 | 4 / 1 / 0 | 10,467 |
| readings_pitch | 1.8 | 33,002 | 1,319 | 4 / 2 / 0 | 10,423 |
| prons | 0.4 | 28,595 | 1,143 | 4 / 1 / 0 | 10,472 |
| prons_pitch | 1.2 | 32,972 | 1,318 | 4 / 2 / 0 | 10,422 |

About a third of the allocations is the JSON string returned by the ABI. The rest is the result
object graph (15.6 tokens per sentence on average). There were no gen2 collections.

#### Throughput scaling (sentences/s, best of 3; speedup vs 1 worker)

| Model | API | 1 | 2 | 4 | 8 |
|---|---|---:|---:|---:|---:|
| readings | `AnalyzeBatchAsync(maxConcurrency)` | 3,475 | 6,494 (1.87×) | 10,968 (3.16×) | 17,243 (4.96×) |
| readings | dedicated threads, shared analyzer | 3,495 | 6,626 (1.90×) | 11,639 (3.33×) | 19,485 (5.57×) |
| readings_pitch | `AnalyzeBatchAsync` | 1,502 | 2,877 (1.92×) | 5,025 (3.35×) | 8,595 (5.72×) |
| readings_pitch | dedicated threads | 1,509 | 2,839 (1.88×) | 5,048 (3.35×) | 8,551 (5.67×) |
| prons | `AnalyzeBatchAsync` | 3,181 | 6,161 (1.94×) | 11,211 (3.52×) | 19,161 (6.02×) |
| prons | dedicated threads | 3,247 | 6,238 (1.92×) | 11,238 (3.46×) | 18,887 (5.82×) |
| prons_pitch | `AnalyzeBatchAsync` | 1,478 | 2,777 (1.88×) | 5,082 (3.44×) | 8,702 (5.89×) |
| prons_pitch | dedicated threads | 1,494 | 2,872 (1.92×) | 5,156 (3.45×) | 8,702 (5.83×) |

Workload: the corpus ×5 (1,795 sentences) per point. The single-worker rows are faster than the
single-thread latency loop because they have no per-call timing and their caches are warmer.
Scaling stays below 8× because the long texts are unevenly spread across workers and the 4
efficiency cores are slower.

#### Memory

| Model | RSS before init | + `CreateFromBytes` | after one corpus pass | after `Dispose` |
|---|---:|---:|---:|---:|
| readings | 42.7 MiB | +102.6 MiB | 160.7 MiB | 160.8 MiB |
| readings_pitch | 42.7 MiB | +148.0 MiB | 208.8 MiB | 208.8 MiB |
| prons | 42.7 MiB | +102.7 MiB | 160.7 MiB | 160.7 MiB |
| prons_pitch | 42.7 MiB | +147.7 MiB | 206.5 MiB | 206.5 MiB |

Each model is measured in a fresh child process (`--memory-probe`). In one process, the RSS deltas
of later models come out too small, because the allocator reuses memory freed by earlier models.
The engine uses 5–6× the size of the decompressed model (16.5 / 28 MiB). The first pass over the
corpus adds another 15–18 MiB of working memory. RSS does not drop after `Dispose`, because macOS does not return
freed pages to the OS immediately. This is not a leak: creating the next model in the same process
reuses those pages, as the in-process deltas show. 42.7 MiB is the .NET runtime itself.

#### Sizes

| Item | Size |
|---|---:|
| `libmecari_capi.dylib` (macOS arm64, pin `e574794`) | 5.0 MiB |
| `Runtime/Plugins/macOS/libmecari_capi.dylib` (universal arm64 + x86_64; 10,600,232 B in the `v0.1.0-preview.1` release, pin `b481dc9`) | 10.1 MiB |
| `mecari_readings.bin.xz` / `mecari_prons.bin.xz` | 14.3 MiB each (16.5 MiB decompressed) |
| `mecari_readings_pitch.bin.xz` / `mecari_prons_pitch.bin.xz` | 24.7 MiB each (28.1 / 28.0 MiB decompressed) |
| UPM package `.tgz`, no native plugins | 148 KB |
| UPM package `.tgz`, macOS universal plugin only | 4.45 MB |
| UPM package `.tgz`, macOS universal + Android + iOS (device + simulator) plugins (local release dry run before the release, 178 files) | 19.06 MB |
| UPM package `.tgz` of the `v0.1.0-preview.1` release (desktop + Android + iOS plugins, pin `b481dc9`) | 24,234,384 B |
| One Android smoke-test APK (Unity 6000.3.19f1, IL2CPP, arm64-v8a only; includes the Unity runtime, not the model) | 19,069,693 B on `b481dc9` (19,095,589 B on `e574794`) |

Models are not in the package. They are downloaded on demand and cached.

### Comparison with other stacks

Full table: [`compare-macos-arm64-20261215.md`](../benchmarks/results/compare-macos-arm64-20261215.md).

| Runner | What it measures | Status |
|---|---|---|
| native C (`benchmarks/native/bench_capi.c`) | Official Mecari C++ core through the C ABI: `mecari_engine_analyze_json` + `mecari_free` | Measured: floor for every binding |
| uMecari C# | `MecariAnalyzer.Analyze` and raw `AnalyzeJson` | Measured |
| Python ctypes | Same `.dylib` called through ctypes (`scripts/compat/mecari_ctypes.py`), raw string and with `json.loads` | Measured. **This is not pymecari**: pymecari's Python binding is not released yet, so it could not be benchmarked. |
| mecari-csharp (commit `c078099`) | Independent pure-C# port, `MecariAnalyzer.Analyze`, same `.bin.xz` models | Measured. Output spot-checked against the native engine (identical readings for `今日はいい天気ですね。`). The benchmark does not check full output equivalence. |
| dot-net-g2p 1.10.0 (commit `b5f886f`) | `G2PEngine.ToPhonemes` with its MeCab-compatible tokenizer over naist-jdic (OpenJTalk dictionary) | Measured, but it is a **different task** (dictionary G2P to phonemes, not Mecari analysis). p50 264 µs, 3,487 sent/s, init 15 ms, +108 MiB. Listed for context only. |

Notes on the external runners:

- mecari-csharp's p50 is 1.2–1.5× uMecari's and its p95 is 1.7–3.9× higher. Most of its init time is
  managed XZ decompression (SharpCompress, 0.6–1.3 s).
- dot-net-g2p has an upstream lattice-buffer issue. After one long input, every later call
  re-relaxes stale lattice nodes, so a corpus without the `long-*` texts runs about 3× faster per
  call. Its numbers include that cost.
- The "official Mecari CLI" (`mecari_analyze_main`) was not timed separately. The native C runner
  runs the same official C++ core through the C ABI, but without the CLI's text I/O and process
  start-up.

## Caveats

- **One laptop.** Apple M4 Max is a fast desktop-class CPU. Expect several times higher latency on
  mobile SoCs, and noisy, slower numbers on shared CI runners.
- **Unity runtimes were not measured.** These runs use CoreCLR (.NET 10, tiered JIT + PGO). The
  native part (most of the time) is the same under Unity. The managed result-building part (11–70 µs
  here) will be slower under Mono, and different again under IL2CPP. Measure in a player build for
  your target.
- **Thread-pool QoS.** `AnalyzeBatchAsync` runs on thread-pool threads, which keep the default macOS
  QoS. Only the benchmark's own threads ask for performance cores.
- **Corpus.** The corpus is a functional test set, not a natural-text sample. It is heavy on edge
  cases (numbers, dates, emoji, Unicode). Its p50 represents short UI and dialogue strings well. Long
  texts are only 4 samples.
- **Only macOS arm64 was benchmarked.** No Linux, Windows, Android, iOS or WebGL benchmark exists
  yet: the rewritten `benchmark.yml` has not run on GitHub yet, and device runs have not been done. The
  Unity player timings in [Results by environment](#results-by-environment) are single smoke-test calls.
- **Library version.** The run used the library built from an earlier pin (`e574794`). It was not
  repeated with libraries built from the later pins (`09bec65`, then the current `b481dc9`) or with
  the 391-sentence corpus; only a quick smoke of the harness ran on `b481dc9` (see [Methodology](#methodology)).
  <!-- TODO(verify): rerun on the current pin b481dc9 (391-sentence corpus). -->
  <!-- TODO(verify): benchmark.yml CI results (Linux / Windows) and on-device numbers (Android / iOS / WebGL). -->

## Reproduce

```bash
# prerequisites: scripts/build_native.sh (native library) and the four models in build/models
# the formal protocol (see Methodology): 3 rounds, load check, environment record
bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# the pieces, by hand (this is how the e574794 run above was made)
dotnet run --project benchmarks/UMecari.Benchmarks -c Release -- \
  --lib build/native/macos-arm64/libmecari_capi.dylib --models-dir build/models --iterations 5 --warmup 1

bash benchmarks/compare/run_compare.sh build/native/macos-arm64/libmecari_capi.dylib build/models /tmp/umecari-compare \
  --iterations 5 --warmup 1 --threads-native 8 --rounds 3 \
  --umecari-json benchmarks/results/<platform>-<date>.json
# mecari-csharp: needs the .NET 10 SDK; set MECARI_CSHARP_ROOT to a clone (with its origin/ submodule)
#                or let the script clone it (MECARI_CSHARP_REF=c078099 for the version measured here). dot-net-g2p: set DOTNET_G2P_ROOT or let it clone,
#                the naist-jdic dictionary is downloaded into $BENCH_EXT_DIR.
#                Skip them with --skip-mecari-csharp / --skip-dotnet-g2p (run_local_formal.sh: BENCH_EXTERNAL=1 to include them).

# CI entry point (what .github/workflows/benchmark.yml runs)
bash benchmarks/run_ci.sh <libmecari_capi> <models-dir>
```

Close other heavy processes first, and check `loadavg_1m` in the JSON. If it is well above the
number of performance cores, rerun.
