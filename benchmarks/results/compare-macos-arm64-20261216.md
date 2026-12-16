# Comparison (macos-arm64, 2026-12-16T06:10:09Z)

Machine: Mac16,6 Apple M4 Max, 16 logical CPUs, macOS 26.2. Same corpus for every runner; init excluded from latency; warm-up excluded; single thread unless `threads` > 1. Latency in µs (wall clock); CPU = per-thread CPU time of the call. Each row is the best (lowest p50) of 3 round(s).

## Mecari analysis (same task)

| Model | Runner | Threads | Init (ms) | p50 | p95 | p99 | mean | CPU p50 | sent/s | RSS after init (MiB) | RSS Δ init (MiB) | errors |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| prons | mecari_capi C ABI v1 (C, direct) | 1 | 366.8 | 169 | 331 | 3,469 | 287 | 170 | 3,478 | 107.3 | 100.6 | 0 |
| prons | mecari_capi C ABI v1 (C, direct) | 8 | 365.3 | 181 | 364 | 3,592 | 307 | 181 | 20,571 | 107.3 | 100.7 | 0 |
| prons | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 344.7 | 178 | 347 | 3,639 | 302 | 178 | 3,304 | 145.5 | 102.7 | 0 |
| prons | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 352.1 | 177 | 349 | 3,625 | 303 | 177 | 3,298 | 145.4 | 102.5 | 0 |
| prons | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 364.5 | 172 | 337 | 3,547 | 293 | 172 | 3,409 | 123.8 | 100.5 | 0 |
| prons | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 365.1 | 193 | 368 | 3,884 | 324 | 193 | 3,081 | 123.7 | 100.4 | 0 |
| prons_pitch | mecari_capi C ABI v1 (C, direct) | 1 | 585.2 | 394 | 696 | 8,577 | 660 | 394 | 1,515 | 154.4 | 147.7 | 0 |
| prons_pitch | mecari_capi C ABI v1 (C, direct) | 8 | 587.8 | 417 | 744 | 8,877 | 699 | 417 | 9,180 | 152.4 | 145.8 | 0 |
| prons_pitch | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 573.4 | 434 | 769 | 9,784 | 730 | 434 | 1,369 | 192.0 | 149.1 | 0 |
| prons_pitch | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 577.6 | 402 | 706 | 8,692 | 675 | 402 | 1,481 | 190.3 | 147.5 | 0 |
| prons_pitch | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 586.2 | 401 | 700 | 8,689 | 669 | 402 | 1,494 | 170.7 | 147.3 | 0 |
| prons_pitch | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 587.3 | 412 | 717 | 8,953 | 687 | 412 | 1,455 | 168.9 | 145.5 | 0 |
| readings | mecari_capi C ABI v1 (C, direct) | 1 | 364.8 | 166 | 327 | 3,463 | 284 | 166 | 3,523 | 107.4 | 100.7 | 0 |
| readings | mecari_capi C ABI v1 (C, direct) | 8 | 364.8 | 176 | 377 | 3,591 | 306 | 177 | 20,891 | 107.4 | 100.7 | 0 |
| readings | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 370.2 | 194 | 381 | 3,893 | 336 | 194 | 2,973 | 145.4 | 102.6 | 0 |
| readings | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 372.4 | 164 | 324 | 3,444 | 283 | 164 | 3,538 | 145.4 | 102.5 | 0 |
| readings | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 364.9 | 168 | 327 | 3,487 | 288 | 169 | 3,471 | 125.6 | 102.2 | 0 |
| readings | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 364.8 | 185 | 355 | 3,816 | 314 | 185 | 3,184 | 123.7 | 100.4 | 0 |
| readings_pitch | mecari_capi C ABI v1 (C, direct) | 1 | 589.8 | 409 | 707 | 8,708 | 672 | 410 | 1,488 | 152.8 | 146.1 | 0 |
| readings_pitch | mecari_capi C ABI v1 (C, direct) | 8 | 587.5 | 431 | 762 | 8,998 | 708 | 431 | 9,048 | 152.7 | 146.0 | 0 |
| readings_pitch | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 577.5 | 450 | 786 | 9,780 | 739 | 450 | 1,352 | 190.8 | 147.9 | 0 |
| readings_pitch | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 565.9 | 431 | 750 | 8,745 | 718 | 431 | 1,393 | 190.7 | 147.9 | 0 |
| readings_pitch | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 589.6 | 413 | 709 | 8,734 | 676 | 413 | 1,477 | 169.1 | 145.8 | 0 |
| readings_pitch | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 589.8 | 431 | 745 | 9,207 | 709 | 431 | 1,410 | 171.0 | 147.7 | 0 |

1-minute load average during runs: 3.4–5.2 (machine has 16 logical CPUs).

- **native-c** (prons): model load = mecari_engine_create (XZ decompress + FlatBuffer verify); latency = analyze_json + free
- **python-ctypes** (prons): same native library as native-c; adds ctypes marshalling + UTF-8 encode/decode
- **python-ctypes-parse** (prons): same native library as native-c; adds ctypes marshalling + UTF-8 encode/decode
