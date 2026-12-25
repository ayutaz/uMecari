# Benchmarks

How fast uMecari is with real Mecari inference (the official Mecari C++ core behind the C ABI v1,
the four official models). The formal benchmark is from one macOS arm64 laptop under .NET, on the
current pin `b481dc9` with the 391-sentence corpus (2026-12-16). The earlier run on pin `e574794`
(359 sentences) is kept as [history](#history-macos-arm64-net-pin-e574794-359-sentences). Unity players
have corpus runs from a busy machine (indicative only) and single-call smoke timings.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

| Environment | What exists | Status |
|---|---|---|
| macOS arm64, .NET (CoreCLR) | formal benchmark with the tools in [`benchmarks/`](../benchmarks/README.md) | ✅ pin `b481dc9`, 391 sentences (2026-12-16; [below](#macos-arm64-net-pin-b481dc9-391-sentences)); history: pin `e574794`, 359 sentences (2026-12-15) |
| Unity players: macOS Mono / IL2CPP (arm64), WebGL in headless Chromium | corpus run of the smoke runner's bench mode (391 sentences × 5) | 🚧 indicative only: one run each on a shared, busy machine ([Unity players](#unity-players-indicative)) |
| Unity players: iOS Simulator, Android emulator, x86_64 under Rosetta | one `Analyze` call per smoke run (single-call timings) | 🚧 no benchmark |
| Linux x86_64 / Windows x64 / macOS arm64 on GitHub-hosted runners (`benchmark.yml`) | workflow rewritten 2026-12-16 (weekly + manual) | 🚧 no CI run yet |
| Android / iOS devices, real browsers | – | 🚧 not measured |

## Results by environment

`prons_pitch` model. Host for every local row: macOS 26.2, Apple M4 Max. The first row is the formal
benchmark; the Unity corpus rows are indicative (busy machine, one run); the smoke rows are one call of
`今日はいい天気ですね。` each, in simulators, emulators or headless Chrome — **single-call timings, not
benchmarks and not device numbers**.

| Environment | Runtime | Pin | Create analyzer | Analyze | Source |
|---|---|---|---:|---:|---|
| macOS arm64 | .NET 10 CoreCLR, `MecariAnalyzer` | `b481dc9` | 580 ms | p50 442 µs over the corpus (391 sentences); 8,658 sentences/s with 8 threads | this page (formal benchmark) |
| macOS arm64 player | Unity 6000.3.19f1 / 6000.5.11f1, IL2CPP | `b481dc9` | 564 ms / 566 ms | p50 462 µs / 475 µs over the corpus | bench mode, indicative ([below](#unity-players-indicative)) |
| macOS arm64 player | Unity 6000.5.11f1, Mono | `b481dc9` | 565 ms | p50 477 µs over the corpus | bench mode, indicative |
| WebGL, headless Chromium 160 (SwiftShader, local server) | Unity 6000.3.19f1 (em3) / 6000.5.11f1 (em4), IL2CPP | `b481dc9` | 931 ms / 768 ms | p50 600 µs over the corpus (100 µs timer steps) | bench mode, indicative |
| macOS arm64 | .NET 10 CoreCLR, `MecariAnalyzer` | `e574794` | 547 ms | p50 455 µs over the corpus (359 sentences); 8,702 sentences/s with 8 threads | [history](#history-macos-arm64-net-pin-e574794-359-sentences) |
| macOS arm64 player | Unity 6000.3.19f1 / 6000.0.87f1, Mono | `b481dc9` | – | 4.66 ms / 5.1 ms (single call) | smoke |
| macOS arm64 player | Unity 6000.3.19f1 / 6000.5.11f1, IL2CPP | `b481dc9` | – | 2.2 ms / 2.2 ms (single call) | smoke |
| macOS x86_64 player (Rosetta) | Unity 6000.3.19f1 / 6000.0.87f1, Mono | `b481dc9` | – | 34.8 ms / 42.0 ms (single call) | smoke |
| macOS x86_64 player (Rosetta) | Unity 6000.3.19f1 / 6000.5.11f1, IL2CPP | `b481dc9` | – | 4.2 ms / 4.1 ms (single call) | smoke |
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
| macOS arm64, .NET | `benchmarks/run_local_formal.sh` (C# API + native C + Python ctypes) | maintainer laptop | ✅ `b481dc9` (below); history `e574794` |
| Linux x86_64, Windows x64, macOS arm64, .NET | `benchmarks/run_ci.sh` via `.github/workflows/benchmark.yml` | GitHub-hosted runners (`ubuntu-24.04`, `windows-2025`, `macos-15`) | ⏳ first run pending. Windows: C# only (`bench_capi.c` is POSIX-only; reported as skipped) |
| Unity players (Mono / IL2CPP / WebGL), simulators, emulators, devices | the smoke runner's bench mode (`-umecariBench`; WebGL `?umecariBench=1`), writes `umecari-runner/1` (`runner` = `unity-<backend>-<platform>`) | local | 🚧 macOS and WebGL runs on a busy machine ([Unity players](#unity-players-indicative)); simulators, emulators and devices not run |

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
- **Unity bench mode**: 1 warm-up + 5 measured passes of the synchronous `MecariAnalyzer.Analyze` on the
  main thread, one frame yielded between passes (outside the timings), one run. No rounds and no load check.

### How to run

```bash
# Formal local run (quiet machine; writes benchmarks/results/<platform>-<date>.{json,md} and compare-*.{json,md})
bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# What CI runs (BENCH_QUICK=1 for a smoke)
bash benchmarks/run_ci.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# On GitHub: Actions → Benchmark → Run workflow (inputs: quick, models); results in the
# benchmark-<label> artifacts and the job summary.
```

## macOS arm64 (.NET), pin `b481dc9`, 391 sentences

Raw reports of this run:
[`benchmarks/results/macos-arm64-20261216.md`](../benchmarks/results/macos-arm64-20261216.md) (C# API, all metrics) and
[`benchmarks/results/compare-macos-arm64-20261216.md`](../benchmarks/results/compare-macos-arm64-20261216.md) (runners side by side), with JSON next to them.

### Machine and setup

| | |
|---|---|
| Machine | MacBook Pro `Mac16,6`, Apple M4 Max, 16 cores (12 performance + 4 efficiency), 64 GiB |
| OS | macOS 26.2 (25C56), arm64 |
| .NET | `UMecari.Benchmarks` (net8.0, `RollForward=Major`) on .NET 10.0.10 (CoreCLR, workstation GC) |
| Python | CPython 3.14.5 (ctypes runner; this is not pymecari) |
| Native library | `build/native/macos-arm64/libmecari_capi.dylib` (5,208,552 B, arm64, sha256 `66d9a016dddf…`), built locally from pymecari `b481dc9` over google/mecari `8c688b8`, Apple clang 17; `pymecari_native_version` `0.1.dev1+gb481dc9` |
| Date / commit | 2026-12-16 (06:05–06:10 UTC), uMecari `a6f81e1` (clean checkout) |
| Models | `mecari_{readings,readings_pitch,prons,prons_pitch}.bin.xz` (release `models-20261212`, sha256-verified) |
| Corpus | `tests/golden/test_sentences.tsv`: 391 sentences in 23 categories, 26,533 UTF-8 bytes (incl. 2 empty strings and 4 long texts) |
| Protocol | `benchmarks/run_local_formal.sh`: 1 warm-up pass (excluded) + 5 measured passes (1,955 calls) per runner and model, single thread unless stated, best of 3 rounds. Model load measured separately and excluded from latency. The external runners (mecari-csharp, dot-net-g2p) were not included. |

**Load.** The machine was not idle: the 1-minute load average was 3.98 / 4.21 / 4.10 at the start of the
three C# rounds (selected round `r2`; 3.9–4.6 before each model, 4.05 at the end) and 3.4–5.2 during the
comparison runs, on 16 logical CPUs. The `e574794` run had 2.6–3.8.

### Headline numbers

Wall-clock p50 per sentence over the corpus, in µs (lower is better). All rows run the same native
engine; only the layer on top differs. Latency columns: best of 3 rounds per runner and model
([compare report](../benchmarks/results/compare-macos-arm64-20261216.md)); init, RSS and 8-thread
columns: C# round `r2` ([C# report](../benchmarks/results/macos-arm64-20261216.md)).

| Model | Init (ms)¹ | RSS +init (MiB)² | native C | uMecari `Analyze` | uMecari raw JSON³ | Python ctypes raw | uMecari, 8 threads (sent/s)⁴ | native C, 8 threads (sent/s) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| readings | 370.2 | 102.6 | 166 | 194 | 164 | 168 | 19,535 | 20,891 |
| readings_pitch | 577.5 | 147.9 | 409 | 450 | 431 | 413 | 8,494 | 9,048 |
| prons | 350.5 | 102.5 | 169 | 178 | 177 | 172 | 18,696 | 20,571 |
| prons_pitch | 579.7 | 147.7 | 394 | 434 | 402 | 401 | 8,658 | 9,180 |

¹ `MecariAnalyzer.CreateFromBytes`: XZ decompression, FlatBuffer verification, engine build. Reading the
file is separate (1.4–2.5 ms). The native C runner needs 365–590 ms for the same step.
² RSS increase of `CreateFromBytes` in a fresh process per model.
³ `IMecariEngineHandle.AnalyzeJson`: P/Invoke and UTF-8 marshalling only, no JSON parsing.
⁴ Dedicated threads sharing one analyzer.

What the numbers say:

- **P/Invoke costs little.** The C# raw path is within about 5% of the native C runner at p50
  (164–431 µs vs 166–409 µs).
- **The full `Analyze` path is 5–17% above native C at p50** (9–41 µs per sentence: JSON parsing and
  result objects). Python's `json.loads` on the same JSON adds 11–21 µs.
- **Pitch models cost about 2.3–2.4× more per sentence** than the plain models, load about 1.6× slower
  and use about 45 MiB more memory.
- **Throughput scales to 8 threads** on one shared analyzer at 5.9–6.3× (dedicated threads) and
  6.1–6.5× (`AnalyzeBatchAsync`).

The numbers are close to the `e574794` run, but the corpus (391 vs 359 sentences), the library and the
load differ, so the two runs are not a like-for-like comparison.

### Details (uMecari C# API, round `r2`)

#### Latency distribution (µs, one thread, warm)

| Model | p50 | p95 | p99 | mean | CPU p50 | single-thread sent/s | load avg |
|---|---:|---:|---:|---:|---:|---:|---:|
| readings | 194 | 381 | 3,893 | 336 | 194 | 2,973 | 4.2 |
| readings_pitch | 450 | 786 | 9,780 | 739 | 450 | 1,352 | 3.9 |
| prons | 186 | 360 | 3,930 | 317 | 187 | 3,155 | 4.4 |
| prons_pitch | 442 | 773 | 10,105 | 740 | 443 | 1,351 | 4.6 |

p99 and the mean come almost entirely from the four `long` texts (readings: p50 6.2 ms, mean 13.8 ms for
those). Typical sentences take about 140–380 µs (`normal` p50 223 µs, `context_reading` 236 µs, `date` 376 µs).
Whitespace-only and emoji inputs take about 100 µs or less. Cost grows with input length, so a game that
analyzes long texts should use `AnalyzeAsync` / `AnalyzeBatchAsync` off the main thread.

#### First call, allocations, GC

| Model | First `Analyze` after init (ms) | Managed bytes / `Analyze` | bytes / input char | GCs in 1,955 calls (gen0/1/2) | raw `AnalyzeJson` bytes/call |
|---|---:|---:|---:|---:|---:|
| readings | 3.6 | 27,771 | 1,150 | 3 / 1 / 0 | 10,148 |
| readings_pitch | 2.5 | 32,081 | 1,328 | 6 / 2 / 0 | 10,105 |
| prons | 0.5 | 27,757 | 1,149 | 3 / 1 / 0 | 10,152 |
| prons_pitch | 0.8 | 32,062 | 1,327 | 6 / 2 / 0 | 10,104 |

15.1 tokens per sentence on average; no gen2 collections.

#### Throughput scaling (sentences/s, best of N runs; speedup vs 1 worker)

| Model | API | 1 | 2 | 4 | 8 |
|---|---|---:|---:|---:|---:|
| readings | `AnalyzeBatchAsync(maxConcurrency)` | 3,166 | 6,269 (1.98×) | 11,432 (3.61×) | 19,240 (6.08×) |
| readings | dedicated threads, shared analyzer | 3,190 | 6,372 (2.00×) | 11,452 (3.59×) | 19,535 (6.12×) |
| readings_pitch | `AnalyzeBatchAsync` | 1,333 | 2,729 (2.05×) | 4,957 (3.72×) | 8,592 (6.45×) |
| readings_pitch | dedicated threads | 1,380 | 2,780 (2.01×) | 5,010 (3.63×) | 8,494 (6.16×) |
| prons | `AnalyzeBatchAsync` | 3,056 | 6,075 (1.99×) | 11,312 (3.70×) | 19,320 (6.32×) |
| prons | dedicated threads | 3,154 | 6,268 (1.99×) | 11,397 (3.61×) | 18,696 (5.93×) |
| prons_pitch | `AnalyzeBatchAsync` | 1,344 | 2,595 (1.93×) | 4,817 (3.58×) | 8,584 (6.39×) |
| prons_pitch | dedicated threads | 1,368 | 2,801 (2.05×) | 5,024 (3.67×) | 8,658 (6.33×) |

#### Memory and sizes

| Model | File read (ms) | RSS before init | + `CreateFromBytes` | after one corpus pass | after `Dispose` |
|---|---:|---:|---:|---:|---:|
| readings | 1.4 | 42.8 MiB | +102.6 MiB | 160.8 MiB | 160.8 MiB |
| readings_pitch | 2.5 | 42.9 MiB | +147.9 MiB | 206.9 MiB | 206.9 MiB |
| prons | 1.4 | 42.8 MiB | +102.5 MiB | 160.7 MiB | 160.7 MiB |
| prons_pitch | 2.3 | 42.9 MiB | +147.7 MiB | 207.2 MiB | 207.2 MiB |

Fresh child process per model (`--memory-probe`); RSS does not drop after `Dispose` on macOS (see the
[history section](#memory) for why this is not a leak). Native library load (dlopen + ABI check): 1.3 ms.
Sizes measured by this run: `libmecari_capi.dylib` (arm64) 5.0 MiB; the package folder 0.6 MiB without
native plugins and 10.8 MiB (174 files) with `Plugins/macOS` (10.1 MiB, universal dylib) installed.

### Comparison runners

Full table: [`compare-macos-arm64-20261216.md`](../benchmarks/results/compare-macos-arm64-20261216.md).
Runners: native C (`benchmarks/native/bench_capi.c`, the floor for every binding), uMecari C# (`Analyze`
and raw `AnalyzeJson`), Python ctypes over the same `.dylib` (raw and with `json.loads`; **not
pymecari**). mecari-csharp and dot-net-g2p were not run this time; their numbers exist only for the
`e574794` run below.

## Unity players (indicative)

The smoke runner's bench mode in Unity players, 2026-12-16, macOS 26.2, Apple M4 Max, pin `b481dc9`
(desktop: the `v0.1.0-preview.1` release's universal dylib; WebGL: em3 / em4 archives of `b481dc9`),
`prons_pitch`, 391 sentences, 1 warm-up + 5 measured passes (1,955 calls), synchronous
`MecariAnalyzer.Analyze` on the main thread, 0 errors, `is_real_inference` true. **Indicative only:** the
machine was shared with other heavy work while these ran, each player ran once, and the formal protocol
(rounds, load check) was not used. Desktop players ran in batch mode; WebGL in headless Chromium 160.0.8195.19
(Playwright 1.66.0, SwiftShader) from a local server, where the timer has 100 µs resolution (per-call values
come in 0.1 ms steps).

| Player | Unity | Init (ms)¹ | First call (ms) | p50 (µs) | p95 (µs) | p99 (µs) | mean (µs) | sent/s |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| macOS arm64, IL2CPP | 6000.3.19f1 | 564.3 | 0.75 | 462 | 840 | 9,555 | 761 | 1,314 |
| macOS arm64, IL2CPP | 6000.5.11f1 | 566.5 | 0.55 | 475 | 851 | 9,451 | 778 | 1,285 |
| macOS arm64, Mono | 6000.5.11f1 | 565.2 | 0.82 | 477 | 843 | 9,569 | 760 | 1,316 |
| WebGL (em3), IL2CPP | 6000.3.19f1 | 930.8 | 0.9 | 600 | 1,100 | 12,000 | 985 | 1,014 |
| WebGL (em4), IL2CPP | 6000.5.11f1 | 767.7 | 1.1 | 600 | 1,100 | 11,600 | 982 | 1,018 |

¹ `CreateFromBytes`; reading the model file is separate (desktop 2.4 ms; WebGL StreamingAssets fetch 216 ms /
211 ms).

Under these conditions the macOS players' p50 is in the range of the formal .NET run (`prons_pitch` p50
442 µs), and the WebGL players are about 1.3× the desktop players at p50 and mean. The raw JSON of these runs is
not committed. <!-- TODO(verify): Unity player corpus runs under the formal protocol on a quiet machine; iOS / Android / Windows / Linux players. -->

## History: macOS arm64 (.NET), pin `e574794`, 359 sentences

The first full benchmark, kept for reference. It used the library built from an earlier pin and the
corpus of that time; the current numbers are [above](#macos-arm64-net-pin-b481dc9-391-sentences).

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
- **Load during the formal run.** The 1-minute load average was about 4 (3.4–5.2) on 16 logical CPUs, higher
  than in the `e574794` run (2.6–3.8). Numbers on an idle machine may be somewhat lower.
- **Unity runtimes: indicative only.** The formal numbers use CoreCLR (.NET 10, tiered JIT + PGO). The
  Unity player runs above (Mono, IL2CPP, WebGL) were single runs on a busy machine. Measure in a player
  build for your target.
- **Thread-pool QoS.** `AnalyzeBatchAsync` runs on thread-pool threads, which keep the default macOS
  QoS. Only the benchmark's own threads ask for performance cores.
- **Corpus.** The corpus is a functional test set, not a natural-text sample. It is heavy on edge
  cases (numbers, dates, emoji, Unicode). Its p50 represents short UI and dialogue strings well. Long
  texts are only 4 samples.
- **Only macOS arm64 was benchmarked formally.** No Linux, Windows, Android, iOS or device benchmark exists
  yet. `benchmark.yml` ran once on GitHub in `quick` mode
  ([run 49747325095](https://github.com/ayutaz/uMecari/actions/runs/49747325095), 2026-12-16: Linux x86_64,
  macOS arm64, Windows x64, 4 models × 391 sentences, 0 errors), which checks the harness only; its numbers
  (1 measured pass on shared 3–4 vCPU runners) are not benchmark results. Device runs have not been done.
  <!-- TODO(verify): benchmark.yml CI results (Linux / Windows) and on-device numbers (Android / iOS / WebGL). -->

## Reproduce

```bash
# prerequisites: scripts/build_native.sh (native library) and the four models in build/models
# the formal protocol (see Methodology): 3 rounds, load check, environment record
bash benchmarks/run_local_formal.sh build/native/macos-arm64/libmecari_capi.dylib build/models

# the pieces, by hand (this is how the e574794 run in the history section was made)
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

## Scenario throughput

[Windows development measurements](VALIDATION.md) use the opt-in `UMECARI_PROFILE` fixture. Retain the individual trials and process peaks. These are CPU-side repeated-line measurements with no Unity frame budget attached.
