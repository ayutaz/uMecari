# Comparison (macos-arm64, 2026-12-15T03:49:30Z)

Machine: Mac16,6 Apple M4 Max, 16 logical CPUs, macOS 26.2. Same corpus for every runner; init excluded from latency; warm-up excluded; single thread unless `threads` > 1. Latency in µs (wall clock); CPU = per-thread CPU time of the call. Each row is the best (lowest p50) of 3 round(s).

## Mecari analysis (same task)

| Model | Runner | Threads | Init (ms) | p50 | p95 | p99 | mean | CPU p50 | sent/s | RSS after init (MiB) | RSS Δ init (MiB) | errors |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| prons | mecari_capi C ABI v1 (C, direct) | 1 | 349.7 | 156 | 322 | 3,381 | 284 | 156 | 3,514 | 107.4 | 100.7 | 0 |
| prons | mecari_capi C ABI v1 (C, direct) | 8 | 350.3 | 172 | 353 | 3,644 | 310 | 172 | 20,202 | 107.3 | 100.7 | 0 |
| prons | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 339.2 | 172 | 346 | 3,673 | 308 | 173 | 3,241 | 145.3 | 102.6 | 0 |
| prons | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 343.0 | 161 | 325 | 3,432 | 292 | 161 | 3,422 | 145.4 | 102.7 | 0 |
| prons | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 351.9 | 161 | 324 | 3,414 | 289 | 161 | 3,455 | 123.8 | 100.6 | 0 |
| prons | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 350.7 | 178 | 353 | 3,712 | 315 | 178 | 3,171 | 123.7 | 100.3 | 0 |
| prons | mecari-csharp c078099 (pure C#, .NET 10.0.10) | 1 | 671.8 | 257 | 1,356 | 5,557 | 659 | - | 1,517 | 179.5 | 138.3 | 0 |
| prons_pitch | mecari_capi C ABI v1 (C, direct) | 1 | 563.4 | 374 | 670 | 8,459 | 650 | 374 | 1,537 | 152.4 | 145.8 | 0 |
| prons_pitch | mecari_capi C ABI v1 (C, direct) | 8 | 561.4 | 405 | 716 | 8,752 | 698 | 405 | 9,011 | 152.4 | 145.7 | 0 |
| prons_pitch | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 547.0 | 455 | 791 | 10,066 | 786 | 455 | 1,272 | 190.4 | 147.7 | 0 |
| prons_pitch | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 547.0 | 379 | 678 | 8,361 | 658 | 379 | 1,521 | 190.4 | 147.7 | 0 |
| prons_pitch | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 564.5 | 376 | 673 | 8,343 | 655 | 376 | 1,527 | 170.5 | 147.3 | 0 |
| prons_pitch | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 565.4 | 396 | 704 | 8,738 | 681 | 396 | 1,467 | 168.9 | 145.6 | 0 |
| prons_pitch | mecari-csharp c078099 (pure C#, .NET 10.0.10) | 1 | 1,066.4 | 571 | 1,373 | 11,148 | 1,072 | - | 932 | 203.3 | 162.1 | 0 |
| readings | mecari_capi C ABI v1 (C, direct) | 1 | 368.2 | 153 | 316 | 3,329 | 278 | 153 | 3,595 | 107.3 | 100.6 | 0 |
| readings | mecari_capi C ABI v1 (C, direct) | 8 | 347.6 | 170 | 344 | 3,546 | 303 | 170 | 20,610 | 107.4 | 100.8 | 0 |
| readings | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 334.6 | 187 | 369 | 4,156 | 332 | 187 | 3,011 | 145.3 | 102.6 | 0 |
| readings | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 334.6 | 152 | 311 | 3,331 | 276 | 152 | 3,626 | 145.3 | 102.6 | 0 |
| readings | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 348.3 | 157 | 317 | 3,356 | 281 | 157 | 3,547 | 123.9 | 100.6 | 0 |
| readings | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 349.2 | 175 | 342 | 3,687 | 309 | 175 | 3,228 | 123.7 | 100.3 | 0 |
| readings | mecari-csharp c078099 (pure C#, .NET 10.0.10) | 1 | 667.2 | 254 | 1,276 | 5,474 | 651 | - | 1,535 | 179.2 | 137.9 | 0 |
| readings_pitch | mecari_capi C ABI v1 (C, direct) | 1 | 565.2 | 381 | 670 | 8,453 | 659 | 381 | 1,517 | 152.7 | 146.0 | 0 |
| readings_pitch | mecari_capi C ABI v1 (C, direct) | 8 | 589.0 | 413 | 724 | 8,871 | 711 | 413 | 8,861 | 153.5 | 146.8 | 0 |
| readings_pitch | uMecari MecariAnalyzer.Analyze (C#, P/Invoke) | 1 | 532.0 | 447 | 777 | 10,071 | 774 | 447 | 1,292 | 190.7 | 148.0 | 0 |
| readings_pitch | uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse) | 1 | 532.0 | 378 | 670 | 8,334 | 654 | 378 | 1,530 | 190.7 | 148.0 | 0 |
| readings_pitch | C ABI via Python ctypes, raw JSON (CPython 3.14.5; not pymecari) | 1 | 565.7 | 384 | 672 | 8,415 | 660 | 385 | 1,513 | 169.2 | 145.9 | 0 |
| readings_pitch | C ABI via Python ctypes, + json.loads (CPython 3.14.5; not pymecari) | 1 | 564.7 | 403 | 694 | 8,911 | 690 | 403 | 1,449 | 169.0 | 145.7 | 0 |
| readings_pitch | mecari-csharp c078099 (pure C#, .NET 10.0.10) | 1 | 1,053.0 | 539 | 2,482 | 10,808 | 1,141 | - | 876 | 206.9 | 165.8 | 0 |

## Different output scope (not directly comparable)

dot-net-g2p is a dictionary-based (naist-jdic) Japanese G2P; it produces phonemes, not Mecari tokens/readings/accents. Listed for order-of-magnitude context only.

| Model | Runner | Threads | Init (ms) | p50 | p95 | p99 | mean | CPU p50 | sent/s | RSS after init (MiB) | RSS Δ init (MiB) | errors |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| naist-jdic (open_jtalk_dic_utf_8-1.11) | dot-net-g2p 1.10.0-local (Japanese G2P, G2PEngine.ToPhonemes + MeCabTokenizer) | 1 | 14.8 | 264 | 307 | 1,071 | 287 | - | 3,487 | 146.6 | 108.0 | 0 |

1-minute load average during runs: 2.6–3.8 (machine has 16 logical CPUs).

- **dot-net-g2p** (naist-jdic (open_jtalk_dic_utf_8-1.11)): dot-net-g2p referenced from source via ProjectReference (DotNetG2P.Core + DotNetG2P.MeCab), Release build @ b5f886f. Pipeline per call: TextNormalizer -> pure-C# MeCab-compatible tokenizer (double-array trie + lattice/Viterbi over naist-jdic) -> OpenJTalk NJD rules (pronunciation, digits, accent phrase/type, vowel devoicing) -> space-separated phoneme string. Output is OpenJTalk-style phonemes, not Mecari tokens/POS; not comparable as an accuracy measure. init_ms = MeCabTokenizer(dictPath) + G2PEngine construction only; the first call (lazy lattice/Viterbi construction + JIT) took 22.608 ms and is excluded. Throughput = measured calls / wall time of the measured loop. Per-iteration wall ms: 108.5, 113.0, 104.3, 94.6, 94.4. Known upstream perf issue (dot-net-g2p 1.10.0-local): LatticeBuilder reuses its endNodes buffer sized to the longest input seen so far and does not clear entries past the current text, and ViterbiDecoder.Decode iterates endNodes.Length (not textLength+2), so after one long input every later call re-relaxes the stale lattice; steady-state latencies here include that cost (a corpus without the long-* sentences runs ~3x faster per call). 8 empty/whitespace-only sentence(s) are included (ToPhonemes returns "" without analysis). dict=<tmp>; checksum(output chars)=222408.
- **native-c** (prons): model load = mecari_engine_create (XZ decompress + FlatBuffer verify); latency = analyze_json + free
- **python-ctypes** (prons): same native library as native-c; adds ctypes marshalling + UTF-8 encode/decode
- **python-ctypes-parse** (prons): same native library as native-c; adds ctypes marshalling + UTF-8 encode/decode
- **mecari-csharp** (prons): init breakdown: file_read_ms=1.442, xz_decompress_ms=593.927 (managed SharpCompress), model_build_ms=76.415; model file 15010172 B -> 17263472 B. latency = wall time of one Analyze(string) call incl. UTF-16->UTF-8 conversion and result construction; total measured 1.183 s; tokens produced=28090. Runtime: workstation GC, tiered JIT/PGO defaults, macOS 26.2.0 Arm64; ICU from the OS (macOS libicucore). Warm-up passes excluded from stats.
- **mecari-csharp** (prons_pitch): init breakdown: file_read_ms=2.352, xz_decompress_ms=966.381 (managed SharpCompress), model_build_ms=97.670; model file 25876900 B -> 29374808 B. latency = wall time of one Analyze(string) call incl. UTF-16->UTF-8 conversion and result construction; total measured 1.925 s; tokens produced=28070. Runtime: workstation GC, tiered JIT/PGO defaults, macOS 26.2.0 Arm64; ICU from the OS (macOS libicucore). Warm-up passes excluded from stats.
- **mecari-csharp** (readings): init breakdown: file_read_ms=1.466, xz_decompress_ms=589.589 (managed SharpCompress), model_build_ms=76.105; model file 14992092 B -> 17265192 B. latency = wall time of one Analyze(string) call incl. UTF-16->UTF-8 conversion and result construction; total measured 1.169 s; tokens produced=28075. Runtime: workstation GC, tiered JIT/PGO defaults, macOS 26.2.0 Arm64; ICU from the OS (macOS libicucore). Warm-up passes excluded from stats.
- **mecari-csharp** (readings_pitch): init breakdown: file_read_ms=2.514, xz_decompress_ms=953.522 (managed SharpCompress), model_build_ms=96.973; model file 25918132 B -> 29469600 B. latency = wall time of one Analyze(string) call incl. UTF-16->UTF-8 conversion and result construction; total measured 2.048 s; tokens produced=28075. Runtime: workstation GC, tiered JIT/PGO defaults, macOS 26.2.0 Arm64; ICU from the OS (macOS libicucore). Warm-up passes excluded from stats.
