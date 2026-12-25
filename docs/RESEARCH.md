# uMecari technical research

Status: research and decision log, 2026-12-15. Everything below was checked against the sources cited.
Items marked **UNVERIFIED** could not be confirmed from a primary source and need a check before we rely on them.

How to read this file:

- Sections 1–9 are **research snapshots** of other projects (google/mecari, pymecari, mecari-csharp, Unity,
  GameCI, uPiper). Third-party state (commits, CI runs, file sizes) is as of the date given and may have changed.
- Section 10 and the Decisions record **uMecari's own verified results** and current decisions. Unless stated
  otherwise, local runs are on macOS 26.2, Apple M4 Max (Mac16,6). Legend: ✅ Verified / 🚧 In progress /
  ❌ Not supported / ⏳ Planned.
- Paragraphs marked **Historical** describe an earlier state (the removed uMecari C++ proof of concept, or the
  earlier pymecari pin `e5747941`). They are kept for context and are **not** current facts. Results labelled
  with pin `09bec65` were measured on the pin before the current `b481dc9` and have not all been redone.

Pinned references:

| Repo | Commit / tag | Notes |
|---|---|---|
| google/mecari | `8c688b865ea15adec1c7d8a7454d5dee6aa8ea95` (2026-12-14, "Fix offline PWA shell and model caching in the web demo") | Pinned by pymecari's `third_party/mecari` submodule; recorded as `upstream_commit` in `native/upstream/PYMECARI` and checked by `scripts/build_native.sh` |
| google/mecari models | release `models-20261212` | The only release so far |
| ayutaz/pymecari | **Current pin: `b481dc94e5ef91835de8b8875db15a5dc9c5ccbb`** (`native/upstream/PYMECARI`). Researched at: `develop` @ `e5747941a0ed2618bf24df0b214ec23b592e23f6` (2026-12-15, "feat: Python API …", an earlier pin); `probe/platforms` @ `6d5ecda5c8fee61d141ed4928ac367d0837ad618` | **uMecari builds its native library from pymecari at `b481dc9`.** The pin went `e5747941` → `09bec65` → `b481dc9` on 2026-12-15; the C ABI header is identical across all three and google/mecari is unchanged (`8c688b8`). `b481dc9` carries uMecari's upstream proposals (Android Bionic gloop fix, `pymecari_native_version`, phoneme conversion, Linux `start-stop-visibility`) and the Windows `subako_nlp` evaluation-order fix. §3 describes pymecari as researched at `e5747941`. Earlier snapshots: develop `2903a40` (header only), probe `d4c612d`. |
| nmori/mecari-csharp | `c078099700f93ceffb996a63cbd6491013f4be39` (2026-12-13) | Its own `origin/` submodule pins google/mecari `5faf9a6` |
| ayutaz/uPiper | `main` @ `3ede309eeef412d2f4ffcbf00daf24d891611671` (v1.4.0) | |
| ayutaz/dot-net-g2p | `b5f886f4566afdb6a1503eadbd5a45154881a83c` (v1.10.0) | |

---

## 1. Upstream Mecari

### 1.1 What it is

- Mecari is a C++20 **structured perceptron**. It finds the best path through a lattice built from:
  - a lexicon (marisa-trie plus a pronunciation codebook),
  - semiotic generators (numbers, dates, …),
  - OOV generators.
- It predicts tokenization (short-unit words) and pronunciation jointly. Some models also predict pitch accent.
- The README says explicitly that it is **not a morphological analyzer and does not predict POS**.
  - `corpus.proto` `Token.pos` exists, but released models never fill it.
- Training is online (AROW + FOBOS).
- It runs on CPU only and is thread-safe. Models can be memory-mapped.

### 1.2 Components

| Component | Source (relative to repo root) | Role |
|---|---|---|
| Analyzer, `linear` | `mecari/japanese_analyzer_linear.h:30`, `JapaneseAnalyzerLinear<JapaneseLatticeMecari>` | Linear node scorer plus linear accent scorer (`mecari/pitch_accent/`). Used by the `*_pitch` models. |
| Analyzer, `linear_pron_only` | `mecari/japanese_analyzer_linear_pron_only.h:28` | Pronunciation-only. Used by the `readings`, `prons` and `tenji` models. |
| Loader | `mecari/japanese_analyzer_file_loader.h:53-98` | `AnyJapaneseAnalyzer` variant, chosen by the FlatBuffer file identifier. `LoadJapaneseAnalyzer(path or unique_ptr<string>)` returns `StatusOr<AnyJapaneseAnalyzer>`. |
| Lattice populator | `mecari/japanese_lattice_populator.{h,cc,fbs}`, `mecari/lexicon/` | Adds lexicon, semiotic and OOV nodes to the lattice |
| Accent scorer | `mecari/pitch_accent/` | `PredictAccents(&lattice, nodes, diag)`. Its label is `JapaneseAccentLabel{bool phrase_start; uint8 type}` (`pitch_accent/japanese_accent_label.h:27`), where `type` is the mora of the downstep and 0 means heiban. |
| Semiotic classes | `mecari/semiotic/japanese_semiotic_type.h:30`, `mecari/counter_suffix/` | `JapaneseSemioticType`: NONE, INTEGER, DECIMAL, DIGITS, DIGITS_ZERO_REI/MARU, DIGITS_EN, FRACTION, TIME_OF_DAY_24/12 and more. Verbalizers cover dates (incl. regnal eras), times, fractions, ratios, money, digits and URLs. `BaseJapaneseNode::semiotic_type_string()` (`base_japanese_node.h:385`) returns the class name. |
| foreign_to_kana | `mecari/foreign_script/foreign_to_kana/` | Lattice G2P from Latin script to kana (e.g. "emperor" → えんぺらー). It predicts romaji first, then converts. **Embedded in every released model except tenji.** |
| pron_aligner | `mecari/pron_converter/` | Aligns kanji to their readings below SUW granularity (the web demo uses this for furigana). Also converts reading to pronunciation, guided by spelling. Loaded with `LoadPronAlignerDataFromFile` / `PronAlignerData::FromFlatBuffer`. |
| Normalization | `mecari/input_normalization.h` | `NormalizeAndRewrite`, built on ICU (NFKC-like plus transliteration) and re2 |
| Web demo engine | `mecari/web_demo/mecari_web_demo_core.{h,cc}` | `MecariWebDemoEngine`: model loading from bytes, `Analyze`, alignment and mora utilities. It is what both pymecari and uMecari wrap. |

The output is always hiragana. `japanese_util::ToKatakana` converts it.

The analysis API (`base_analyzer.h:28-80`) has these entry points:

- `Analyze(string_view, LatticeT*, AnalyzerDiagnostics*)`
- an n-best overload
- an overload taking an `AnnotatedSentence` with constraints
- `PopulateNodes`, `FindBestPath`, `NBest`, `PopulateAnalyzerResult`

The reference CLI is `mecari_analyze_main.cc:90-151`.

**Semiotic type gap:**

- The web demo emits only a boolean: `token.is_semiotic = node->has_semiotic_type();` (`mecari_web_demo_core.cc:271`).
- **Historical:** uMecari's earlier proof-of-concept C ABI (since removed) therefore always returned `"semiotic_type": null`.
- **Resolved:** pymecari (since `e574794`) fills the field from `node->semiotic_type_string()` in its own engine (`native/src/engine.cc:379-397` at `e574794`) when upstream provides a class, otherwise `null`. uMecari builds from pymecari.

### 1.3 Dependencies and licenses

Build system:

- bzlmod only. There is no WORKSPACE file. Bazel 8 or later is required; CI uses 9.x.
- Pins come from `MODULE.bazel` @ 8c688b8.

| Dep | Pin | License | In `mecari_web_demo_core` + `wasm_icu_init` closure? |
|---|---|---|---|
| abseil-cpp | `bazel_dep 20260817.0`, overridden by git `eff33cfb3b55efb344cd6f82cbebde6335c0175c` | Apache-2.0 | yes |
| gloop | git https://github.com/abseil/gloop @ `a6633c520b1324de046a5b55cd3662aaa20e379f`, plus `ci/gloop_emscripten.patch` and a GNU-sed `patch_cmds` | Apache-2.0 (verified via GitHub API: `LICENSE`) | yes |
| subako_nlp | git https://github.com/google/subako-nlp @ `28bdd875011570306442d9a08feae1bf45266dcf` | Apache-2.0 (verified via GitHub API: `LICENSE`) | yes |
| flatbuffers | 25.12.19.bcr.1 | Apache-2.0 | yes |
| icu (icu4c) | 78.2.bcr.3, plus an asan ODR patch | Unicode-3.0 (ICU 78 license file also carries third-party notices) | yes: `common`, `i18n` (collation/translit via `foreign_script/icu_transliterator_to_latin`), plus the data slice |
| xz (liblzma) | 5.4.5.bcr.9, plus `ci/xz_emscripten.patch` | liblzma: public domain (0BSD from 5.6) | yes |
| re2 | 2025-11-05.bcr.1 | BSD-3-Clause | yes (via `input_normalization`) |
| xxhash | 0.8.3.bcr.1 | BSD-2-Clause | yes (via the subako feature indexer) |
| marisa-trie | 0.3.1.bcr.2 | dual BSD-2-Clause OR LGPL-2.1-or-later (`COPYING.md`). **We take BSD-2-Clause.** | yes (via `japanese_feature_extractor`) |
| libunibreak | 8.0 | Zlib | yes (via subako grapheme clusters ← foreign_to_kana) |
| protobuf | 37.0 | BSD-3-Clause | yes (via `japanese_annotation_populator`) |
| zlib | 1.3.2 (transitive) | Zlib | yes (via protobuf) |
| googleapis | 0.0.0-20260716-3e4ab771 (transitive) | Apache-2.0 | yes (`google/rpc/status.proto` via gloop `util/status` ← pron_aligner) |
| tcmalloc | git `0c30c0f90303784ddcee8f7e9311bf5574f888f7`, plus GNU-sed `patch_cmds` | Apache-2.0 | `malloc_extension` only (via gloop `gtl:unique_array`); not the allocator |
| googletest | 1.18.0.bcr.1 (dev) | BSD-3-Clause | header `gtest_prod.h` only (macros, no object code) |
| emsdk | 7.0.5 | MIT / UIUC-NCSA | toolchain; its sysroot (libc++, musl) is linked into the wasm |
| rules_python, google_benchmark, protobuf-matchers, docker_toolchain | — | — | build/dev only |

How the closure was obtained:

- `bazel query --noimplicit_deps --notool_deps 'deps(//mecari/web_demo:mecari_web_demo_core + //mecari/web_demo:wasm_icu_init)'` was run in a scratch copy, not in `build/ws`.
- The query is unconfigured, so it is a superset that includes every `select()` branch.
- The per-target `licenses` attributes were not inspected.

**ICU data slicing** (`mecari/bazel/icu_wasm_data.bzl`, `icu_wasm_data_builder.cc:68-90`):

- The full `icudt78l.dat` is about 33 MB.
- The slice keeps:
  - `translit/*`, `uemoji`, `ulayout`
  - `nfkc`, `nfkc_cf`, `nfkc_scf`
  - `keyTypeData`, `langInfo`, `likelySubtags`, `timezoneTypes`
- The slice is xz-compressed and embedded as `kEmbeddedIcuDataXz`.
- At startup, `wasm_icu_init.cc` decompresses it, aligns it to 16 bytes, and calls `udata_setCommonData` plus `UDATA_NO_FILES`.
- pymecari reuses the same upstream macro (`build_icu_wasm_data(name = "pymecari_icu_data", …)` in `native/BUILD`, plus `PYMECARI_EMBED_ICU_DATA=1`) and registers the slice with `udata_setCommonData()`. The native library therefore needs **no ICU data file on disk and no OS ICU on any platform**.

Sizes of the pymecari-built library (measured 2026-12-15 on macOS 26.2, Apple M4 Max, unless the notes name a
GitHub Actions run; see §10 for the full list):

| Label | File | Size | Notes |
|---|---|---:|---|
| macos-arm64 | `libmecari_capi.dylib` | 5,208,248 B | `minos 11.0`, exactly the 12 ABI v1 exports; rebuilt on pin `09bec65` with identical results |
| macos-x86_64 | `libmecari_capi.dylib` | 5,413,984 B | smoke OK under Rosetta |
| macOS universal (`lipo`) | `libmecari_capi.dylib` | 10,631,352 B | |
| linux-aarch64 | `libmecari_capi.so` | 5,990,992 B | Docker manylinux_2_28_aarch64 on the Mac, **previous pin `e5747941`**; the CI build on `09bec65` ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)) has the same size |
| linux-x86_64 | `libmecari_capi.so` | 5,818,264 B | GitHub Actions Native Build, manylinux_2_28, pin `09bec65` ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)); max `GLIBC_2.27`, `GLIBCXX_3.4.21` |
| windows-x64 | `mecari_capi.dll` | 4,760,576 B | GitHub Actions Native Build, clang-cl, static CRT, pin `09bec65` ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)) |
| windows-arm64 | `mecari_capi.dll` | 4,412,416 B | GitHub Actions Native Build, opt-in label, pin `09bec65` ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)) |

**Historical:** the removed uMecari proof-of-concept build (web-demo based) produced a 5,609,280 B single-arch
x86_64 dylib. That number is not a property of the current library.

### 1.4 Platform support

- Upstream CI is **Linux only**: `.github/workflows`, ubuntu-24.04 with container `gcr.io/google.com/absl-177019/oss-linux-latest`. The matrix is opt/dbg/asan/ubsan/msan/tsan. The opt job also builds the wasm and smoke-tests it under node.
- There is no macOS, Windows, iOS or Android CI.
- The README says it "requires a C++20 Clang toolchain; clang-only due to Gloop".
- `.bazelrc` flags:
  - `-std=c++20 -fsized-deallocation -funsigned-char -fno-exceptions` (marisa gets `-fexceptions`)
  - `--define=absl=1`
- libstdc++ needs `GLOOP_I_ACKNOWLEDGE_THAT_GLOOP_DOES_NOT_SUPPORT_LIBSTDCXX`.
- **The macOS build fails as shipped.** The gloop and tcmalloc `patch_cmds` use GNU `sed -i 's/…/'`, which BSD sed rejects with "extra characters at the end of g command". Fixes:
  - GNU sed first in `PATH`, or
  - pymecari's `patches/0001-portable-module-overrides.patch`, which pymecari's `scripts/build_native.py` applies. uMecari does not vendor it; `scripts/build_native.sh` runs pymecari's build script at the pin.
- **Windows is not supported upstream.** pymecari's probe at the time showed gloop failing under clang-cl (§3.4). pymecari `09bec65` (the previous uMecari pin) adds Windows support (DLL exports through a `.def` file and a static MSVC runtime); ✅ uMecari's GitHub Actions Native Build built both on that pin and verified them (12 exports, system-DLL dependencies only, real-model smoke): windows-x64 in [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), windows-arm64 in [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593). A later golden comparison found that those DLLs give wrong readings for some sentences (windows-x64: 354/359 identical, [run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549); `subako_nlp` argument evaluation order under clang-cl's MSVC ABI); the fix is in the current pin `b481dc9`: ✅ windows-x64 391/391 identical to the golden data ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), windows-arm64 359/359 on the corpus of commit `6502d36` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). No Unity Editor or player has run on Windows yet (🚧). <!-- TODO(verify): Unity Editor / player on Windows -->

### 1.5 WASM web demo

**Toolchain and link options**

- Toolchain: `bazel_dep(name = "emsdk", version = "7.0.5")`, so **Emscripten 7.0.5**.
- Rule: `wasm_cc_binary(name = "mecari_wasm", cc_target = ":mecari_wasm_wrapper")`.
- linkopts:
  - `--bind -fexceptions`
  - `-sMODULARIZE=1 -sEXPORT_NAME=loadMecariWasm`
  - `-sEMBIND_STD_STRING_IS_UTF8=1`
  - `-sINITIAL_MEMORY=64MiB -sALLOW_MEMORY_GROWTH=1`
  - `-sEXPORTED_RUNTIME_METHODS=HEAPU8`
- It is single-threaded wasm32.

**Embind API** (`mecari/web_demo/mecari_wasm_wrapper.cc:65-270`)

Buffers and status:

- `AllocBuffer(n)`, `FreeBuffer(ptr)`
- `Status`, `StatusOr{ok,status,value}`
- `IcuEdits.getFineIterator`

Value types:

- `WebDemoPronPart{pronunciation, hasAccent, phraseStart, accentType, isForeignScript}`
- `WebDemoToken{leadingWhitespace, surface, normalizedSurface, offsets, isSemiotic, pronParts}`
- `WebDemoAnalysisResult{normalizedText, normalizationEdits, hasNormalizationChanges, hasPitchAccent, tokens, trailingWhitespace, latticeJson, accentLatticeJson}`
- `PronCompareOptions`, `WebDemoAlignedSpan`

Decompressor:

- `StreamingXzDecompressor().feedChunkPtr(ptr, len)`

`MecariWebDemoEngine`:

- `loadModelFromDecompressor(id, dec)`
- `loadPronAlignerBytesPtr`
- `hasModel`, `hasPronAligner`
- `analyze(id, text)`
- `alignPronunciation`, `alignTokenPronunciation`
- static: `splitIntoMorasForRuby`, `countMoras`, `isSpecialPronunciation`, `toKatakana`

**Model loading** (`index.ts`)

- Fetches `./models/mecari_*.bin.xz` (overridable with `?models_base_url=`).
- Streams it with `ReadableStream.getReader()` → `feedChunkPtr` → `loadModelFromDecompressor`.
- Limits: 256 MiB output, 128 MiB decoder memory.
- Cache: CacheStorage `mecari-models-v1`, with a HEAD freshness check (ETag, Last-Modified, Content-Length).
- `pron_aligner.bin` is loaded uncompressed. foreign_to_kana is never fetched, because it is embedded in the models.

**PWA**

- `sw.ts` precaches the app shell into `mecari-shell-v1`.
- `pages.yml` copies the release models into `_site/models`.

**Size**, measured at https://google.github.io/mecari/ (deployed 2026-12-14):

| File | Size |
|---|---|
| `.wasm` | **3,898,477 B** (1,616,121 B gzip on the wire) |
| wrapper `.js` | 122,851 B |
| `index_js.js` | 64,514 B |
| `sw.js` | 2,875 B |

---

## 2. Model release `models-20261212`

- URL: https://github.com/google/mecari/releases/tag/models-20261212
- Published 2026-12-12T11:53:45Z. It is the only release.
- All 7 sha256 values match `SHA256SUMS.txt` (631 B).
- `docs/MODELS.md` holds the same table with full hashes, and `MecariModelCatalog` compiles them in.

| File | Bytes | sha256 | Analyzer | Use |
|---|---:|---|---|---|
| `mecari_readings.bin.xz` | 14,992,092 | `2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca` | linear_pron_only | Readings (furigana) |
| `mecari_readings_pitch.bin.xz` | 25,918,132 | `dfc832f0590f326f6d24915411004bd76af33cee17eac738635e97c1dd1bbfb8` | linear | Readings + pitch accent |
| `mecari_prons.bin.xz` | 15,010,172 | `c013b553e07ad08162434b6b8ae463d26247989891f819c89e9ad13f37e5bad5` | linear_pron_only | TTS pronunciation (とーきょー, は→わ) |
| `mecari_prons_pitch.bin.xz` | 25,876,900 | `43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3` | linear | TTS pronunciation + pitch accent |
| `mecari_tenji.bin.xz` | 12,631,480 | `f1babe0c5485d2df452e35390e4ceded6cd8b7457612b8beac3858b14745cb2e` | linear_pron_only | Braille (tenji) readings; no foreign_to_kana |
| `mecari_pron_aligner.bin` | 556,696 | prefix `f6a09e04` (full value in `SHA256SUMS.txt`) | — | Kanji ↔ reading alignment (furigana at sub-SUW granularity) |
| `mecari_foreign_to_kana.bin` | 1,885,512 | prefix `1e84189d` (full value in `SHA256SUMS.txt`) | — | Standalone Latin → kana model. Already embedded in all models except tenji. |

About the models:

- They target Tokyo Standard Japanese.
- They use 8-bit codebook quantization with 25 % of weights pruned. The README says this has "almost no impact on accuracy".
- The training data is not open.

**Model license:** Apache-2.0. The release body and the README both say so. There is no separate `MODEL_LICENSE` file. uMecari does not redistribute models; it downloads them from the release URL on demand.

---

## 3. pymecari

### 3.1 State (research snapshot: develop @ `e5747941a0ed2618bf24df0b214ec23b592e23f6`, 2026-12-15)

pymecari went from header-only (`2903a40`, earlier that day) to a full implementation in one push. uMecari pinned this commit first, then bumped to **`09bec65`** for Windows DLL exports (`.def`) + static MSVC runtime, an absolute clang path on manylinux, and the old-kernel-header patch for the CLI build. The C ABI header is identical between the two commits. The current pin is **`b481dc9`** (header still identical). The tables below describe `e5747941`.

**What exists now**

| Area | Contents |
|---|---|
| Native | `native/BUILD`, `native/src/{engine.h,engine.cc,mecari_capi.cc,build_info.h}`, `native/tests/capi_test.cc` (gtest), `native/mecari_capi.lds`, `native/exported_symbols_macos.txt`, `native/pymecari.bazelrc` |
| Build | `scripts/build_native.py`: `git archive` of the `third_party/mecari` submodule (8c688b8) → `patches/0001-0003` → copy `native/` → `bazelisk build -c opt` |
| Python | `pyproject.toml`, `src/pymecari/*`: ctypes binding, `Analyzer`, analyze/reading/pronunciation/accent/g2p, structured types, `phonemes.py` (kana → OpenJTalk-style phonemes and piper-plus prosody symbols) |
| Benchmarks | `benchmarks/` (`bench_pymecari.py`, `compare_openjtalk.py`, `eval_accuracy.py`, `jsut_label.py`) and `docs/BENCHMARKS.md` with measured numbers (§9) |
| Docs | `docs/BENCHMARKS.md` and `docs/PIPER_PLUS.md` now exist. `docs/BUILDING.md` still has TODO(verify) for the manylinux tag, macOS target and Windows toolchain. |
| Workflows | `ci.yml`, `build-wheels.yml` (linux-x86_64/aarch64 on manylinux_2_28, macos-arm64/x86_64 with `MACOSX_DEPLOYMENT_TARGET=11.0`, windows-x64/arm64), `release.yml` (wheels + `SHA256SUMS.txt` → draft release → PyPI), `benchmark.yml`, `compatibility.yml` |

**Native targets in `native/BUILD`**

- `libmecari_capi.so` (Linux), `libmecari_capi.dylib` (macOS) and `mecari_capi.dll` (Windows), selected by the `:mecari_capi` alias.
- There is **no iOS, Android or wasm target**. uMecari adds those in its own build overlays (`native/mobile/`, `native/webgl/`), with the platform patches staged in [`docs/design/UPSTREAM_PROPOSALS.md`](design/UPSTREAM_PROPOSALS.md).

**Historical — pymecari CI status** at the time of writing (2026-12-15 ~03:10 UTC; not re-checked since):

- The develop runs (`CI` 49449120103 / 49452093526, `Build wheels` 49449119968 / 49452093575) were queued or pending. The latest commit on develop is a follow-up "ci: call clang by absolute path on manylinux".
- No CI result for the native library on develop is available yet (UNVERIFIED).
- There is no GitHub Release or tag.
- Local evidence: the benchmark numbers in `docs/BENCHMARKS.md` were measured with a `libmecari_capi.dylib` built on macOS arm64.

**Patches** (identical in `patches/` on develop):

- `0001` portable module overrides: replaces the GNU-sed `patch_cmds`; gloop and tcmalloc portable and Windows patches; exposes `local_config_cc`.
- `0002` platform-specific bazelrc: `gcc_like` for linux and macos; clang-cl for `windows` and `windows_arm64`.
- `0003` build tool without `InitGoogle`.

### 3.2 C ABI v1

The header is `native/include/pymecari/mecari_capi.h` in pymecari. uMecari's C# P/Invoke layer is written against the same header.

**Functions**

- `mecari_capi_abi_version()`
- `mecari_build_info()` (static JSON; not freed)
- `mecari_engine_create(data, len, max_decompressed_bytes, &engine, &err)`
- `mecari_engine_destroy`
- `mecari_engine_info_json`
- `mecari_engine_analyze_json`
- `mecari_engine_analyze_corpus(…, "mcorpus"|"ltsv", …)`
- `mecari_normalize(text, len, for_braille, …)`
- `mecari_split_moras_json`, `mecari_count_moras`, `mecari_is_special_pron`
- `mecari_free`

**Contract**

- Status codes mirror absl (0 OK … 13 INTERNAL).
- Errors go through `char** err_msg`, freed with `mecari_free`.
- No exceptions cross the boundary, there is no stdout/stderr output, and the library never aborts.
- Inputs are UTF-8 with an explicit length.
- Models are passed as memory buffers only. xz is detected by magic bytes. Buffers are copied and checked with `flatbuffers::Verifier`.
- Engines are immutable after creation, so concurrent `const` calls are safe. `destroy` must not race with them.

**JSON v1**

- Top level: `normalized_text`, `has_normalization_changes`, `has_pitch_accent`, `trailing_whitespace`, `tokens[]`.
- Token:
  - `surface`, `normalized_surface`, `leading_whitespace`
  - `orig_byte_begin/end`, `norm_byte_begin/end`
  - `is_semiotic`, `semiotic_type`
  - `pron_parts[]`
- `pron_part`: `pron`, `is_special`, `is_foreign_script`, `has_accent`, `phrase_start`, `accent_type`.
- Readers must ignore unknown fields.

**Implementation status at `e574794`** (research snapshot; the ABI header is unchanged at `09bec65`)

| Item | Status | Evidence |
|---|---|---|
| `semiotic_type` | **Implemented** (string class name or `null`) | `native/src/engine.cc:379-397`, `node->semiotic_type_string()` |
| `analyze_corpus` | **Implemented** (mcorpus / ltsv, one input per call) | `native/src/mecari_capi.cc:190` |
| Batch API | None in C; batching is done in the binding over one shared engine | Python `analyze_batch` |
| Symbol visibility | `-fvisibility=hidden` default copt (not on clang-cl), Linux version script, macOS exported-symbols list, `__declspec(dllexport)` on Windows | `native/BUILD:37-41,130-160` |
| Static C++ runtime | **Linux only, opt-in**: `--config=pymecari_static_cxx` → `-static-libstdc++ -static-libgcc`. macOS uses system libc++ (fine). Windows CRT linkage is unspecified. | `native/pymecari.bazelrc`, `native/BUILD:136-140` |
| Embedded ICU | **Implemented** (`pymecari_icu_data` + `udata_setCommonData`) | `native/BUILD:43-50` |
| Android 16 KB pages | Not in pymecari (no Android target) | — |
| Minimum OS | macOS `11.0` (wheels); Linux `manylinux_2_28` (glibc 2.28) | `build-wheels.yml:122,140,76,93` |
| SHA256 | `release.yml` writes `SHA256SUMS.txt` for the **wheels** only | `release.yml:103-108` |

### 3.3 Test corpus `tests/data/test_sentences.tsv`

- UTF-8 without BOM, LF line endings.
- Header `id\tcategory\ttext`, exactly 3 columns. Lines starting with `#` are comments.
- Escapes: `\\ \n \r \t \u{HEX}`.
- **359 data rows** in 22 categories, for example: context_reading 45, normal 44, counter 23, special_unicode 23, number 16, …, empty 2.
- Provenance: `tests/data/README.md` says the sentences are **self-written** (not copied from news, books or the web). There is no separate license, so the repo's Apache-2.0 applies. Added in pymecari commit `2903a40`.
- There are no golden outputs. pymecari compares live against the official CLI: byte-exact mcorpus/ltsv plus a structural JSON check.
- uMecari's copy is at `tests/golden/test_sentences.tsv`.

### 3.4 Platform probe CI (`.github/workflows/probe.yml`, branch `probe/platforms`)

**Historical snapshot (2026-12-15),** taken before pymecari's Windows support landed in `09bec65` (the pin before the current `b481dc9`).

Latest completed run at that time: **49446110087** (commit `d4c612d`): https://github.com/ayutaz/pymecari/actions/runs/49446110087

| Job | Result | Cause / note |
|---|---|---|
| macOS arm64 (macos-15, Apple clang 17) | success | In-process inference correct (prons_pitch); model load about 1.1 s in the earlier run 49443156321 |
| macOS x86_64 (macos-15-intel) | success | |
| Linux x86_64 (manylinux_2_28) | success | Earlier run 49442100317 failed with `rc=127` (no bazel in the container) |
| Linux aarch64 (manylinux_2_28, clang 22) | success | Earlier failure: `absolute path inclusion(s) found … /lib/clang/22/include/stdint.h`, fixed in d4c612d |
| Windows x64 (windows-2025, VS 18 clang-cl) | **failure** | gloop fiber: `gloop/thread/thread.h(46,10): fatal error: 'pthread.h' file not found`, `'sys/resource.h'`, `'sys/time.h'` not found. Earlier: `posix_memalign` undeclared, `ext/hash_map` not found. |
| Windows arm64 (windows-11-arm) | **failure** | Same gloop errors |
| Linux x86_64 (upstream CI image, CLI reference) | failure | Builds the official CLI as a reference (failure tolerated by design). Earlier macOS CLI builds failed in gloop `cpu_utils.h:32: CPU_ALLOC_SIZE`, `signal_util_subtle.h:243: timer_t`. |

Notes:

- Run **49451171140** (commit `6d5ecda`, "strcasecmp on Windows, old-kernel ioprio fallback …") was queued. Its result is UNVERIFIED.
- There are **no iOS, Android or WebGL/Emscripten jobs** in pymecari.

### 3.5 What uMecari needs from pymecari

Moved to [`docs/NATIVE_REQUIREMENTS.md`](NATIVE_REQUIREMENTS.md).

---

## 4. mecari-csharp (nmori/mecari-csharp)

**History:** 3 commits, all on 2026-12-13: `4eab598`, `7f09a08` "Mecari for C# (.NET 10)", `c078099`. It is a single code drop. Apache-2.0, with the Google LLC headers kept.

**Architecture** (`csharp/Mecari.slnx`)

| Project | Contents |
|---|---|
| `Mecari` | Analyzers, lattice, populator, feature extractors, trainer, importers |
| `Subako.Nlp` | |
| `Mecari.Deps` | farmhash, xxhash, Elias-Fano, marisa, an RE2 facade over .NET Regex, an ICU P/Invoke layer |
| `Mecari.Cli` | |
| `Mecari.MeCabCompat` | |

- About 450 `.cs` files, about 138k LOC including about 1480 xUnit tests.
- Models load unchanged:
  - xz via SharpCompress 0.50.12 `XZStream`
  - FlatBuffers via Google.FlatBuffers 25.2.10
  - protobuf 3.37 generated from upstream `.proto` files
- Ported: the linear and pron-only analyzers, lattice, accent Viterbi, semiotic, counter suffixes, foreign_to_kana, pron converter and pron-aligner data, the trainer and importers.

**Unity 6 blockers** (Unity 6 = C# 9, .NET Standard 2.1)

Target and features:

- `net10.0`, `LangVersion latest`, `AllowUnsafeBlocks`, SDK 10.0.100.
- C# features newer than C# 9 (approximate counts):

| Feature | Count |
|---|---|
| File-scoped namespaces | 412 files |
| `u8` literals | 455 |
| Collection expressions | ~327 |
| Primary constructors | 79 |
| `params ReadOnlySpan` | 12 |
| `required` | 6 |
| `[InlineArray]` | 2 |
| static abstract interface member | 1 |
| `System.Threading.Lock` | 2 |

BCL gaps against netstandard2.1:

| API | Count |
|---|---|
| `delegate* unmanaged` | 156 |
| `BitOperations` | 31 |
| `CollectionsMarshal` | 23 |
| `ArgumentNullException.ThrowIfNull` | 14 |
| `NativeLibrary` | |
| X86 intrinsics | 1 file |

- It is Span-heavy (about 1081 `Span<`), but that is fine in netstandard2.1 apart from a few APIs.

**ICU is the main blocker**

- It uses neither `string.Normalize` nor ICU4N.
- `Mecari.Deps/Icu/IcuNative.cs` P/Invokes the **operating system's ICU**:
  - `icu.dll` / `icuucNN` on Windows
  - `libicuuc` / `libicui18n` on Linux
- That layer provides Normalizer2 (NFKC), UnicodeSet, **Transliterator**, break iterators, character properties and case mapping. Only `icu::Edits` is managed.
- ICU sits on the analysis hot path in about 17 files: input normalization, char category, lattice populator, semiotic, ICU transliterator to Latin.
- The README itself admits drift: system ICU 72 vs upstream ICU 78.
- On WebGL, iOS and Android there is no usable system ICU for P/Invoke. Unity's `string.Normalize` under IL2CPP/WebGL and its Unicode version are UNVERIFIED, and there is no managed Transliterator.

**AOT / IL2CPP**

- `Activator.CreateInstance` in 3 places, plus the protobuf descriptor API (131 uses). These can be handled with `link.xml` and factories.
- No System.Text.Json, Expression trees, `Reflection.Emit` or `dynamic`.

**Parity and benchmarks**

- It claims bit-exact hashes and binary formats.
- `tests/Mecari.Tests/WebDemo/OracleComparisonTests.cs` compares against the WASM demo, but the golden `.jsonl` files are not committed, so **the test skips**.
- Further known deviations: .NET Regex vs RE2 semantics, and hash iteration order.
- **No benchmark numbers are published.**

**Cost estimate for a Unity managed backend**

- Roughly **4–8 engineer-weeks** (estimate, not measured), plus continuing manual re-sync with upstream:
  1. Downgrade the syntax in about 400 files.
  2. Add BCL polyfills.
  3. Remove function pointers, intrinsics and NativeLibrary.
  4. **Replace ICU** with managed NFKC tables plus a Transliterator subset. This is the largest piece and the main parity risk.
  5. Check that SharpCompress, Google.FlatBuffers and Google.Protobuf work under IL2CPP/WebGL (UNVERIFIED).
  6. Strip the trainer, importers and CLI.

**Conclusion:** not worth it now. See the Decisions section.

---

## 5. Unity native plugin practices (Unity 6.0–6.3)

### 5.1 Platform baselines

Sources: Unity system requirements, 6000.0 and 6000.3. https://docs.unity.com/en-us/engine/6000.3/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements

| Platform | 6000.0 | 6000.3 |
|---|---|---|
| Windows Editor | x64, Arm64 (Win 11 21H2+) | same |
| Windows Player | x86, x64, Arm64 | same |
| macOS Editor min | Big Sur 11 | Ventura 13 (Player: Monterey 12) |
| Linux Editor / Player | Ubuntu 22.04 / 24.04, x64 only | same |
| Android min | API 23 | API 25 |
| iOS min | 13 | 15 |

- Unity does not state a glibc version. Ubuntu 22.04 ships **glibc 2.35**, so target glibc ≤ 2.35. Building on manylinux_2_28 (glibc 2.28) is safely below that.
- Link the C++ runtime statically into the Linux `.so`.

### 5.2 PluginImporter settings

These values are seen in real `.meta` files, e.g. asus4/onnxruntime-unity @ `917b716ebf1c`, `Plugins/Windows/arm64/onnxruntime.dll.meta`.

| Binary | Editor | Player |
|---|---|---|
| macOS universal `.dylib` (`lipo` arm64+x86_64) | `OS: OSX`, `CPU: AnyCPU` | `OSXUniversal: CPU: AnyCPU` |
| Windows x64 `.dll` | `OS: Windows`, `CPU: x86_64` | `Win64: CPU: x86_64` |
| Windows ARM64 `.dll` | `OS: Windows`, `CPU: ARM64` | `Win64: CPU: ARM64` |
| Linux x86_64 `.so` | `OS: Linux`, `CPU: x86_64` | `Linux64: CPU: x86_64` |
| Android `.so` | excluded | `Android: CPU: ARM64` (arm64-v8a only) |
| iOS `.xcframework` / `.a` | excluded | `iOS: CPU: AnyCPU`, `AddToEmbeddedBinaries: false` |
| WebGL `.a` / `.bc` / `.jslib` | excluded | `WebGL` |

- Set every `.meta` explicitly. Folder-name auto-mapping for `arm64` reportedly assumes macOS (UNVERIFIED forum report).
- File-type notes: `.bundle`, `.framework` and `.xcframework` are folder-type plugins; `.dylib` is a file plugin (https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/plug-ins/plug-in-inspector).

### 5.3 Android 16 KB page size

Google's rule (https://developer.android.com/guide/practices/page-sizes):

- Apps targeting Android 15+ must support 16 KB pages on 64-bit devices.
- On 2026-12-15 the page said: "Starting **February 1, 2027**, if your app updates don't support 16 KB memory page sizes, you won't be able to release these updates."
- Earlier dates quoted on forums (Nov 2025, May 2026) appear to have been superseded.

Build requirements:

- NDK r28+ aligns to 16 KB by default. Older NDKs and custom toolchains such as ours need `-Wl,-z,max-page-size=16384` (and `-Wl,-z,common-page-size=16384`).
- Do not hard-code `PAGE_SIZE`.

Verification:

- `llvm-objdump -p libmecari_capi.so | grep LOAD` should show `align 2**14`.
- `zipalign -c -P 16` on the APK.

Unity side:

- Supports 16 KB from **6000.0.38f1**, and warns at build time about 4 KB-aligned plugins (https://docs.unity.com/en-us/engine/6000.0/manual/platform-specific/android/introducing/requirements-and-compatibility).
- uMecari's Android overlay (`native/mobile/BUILD.bazel`) passes `-Wl,-z,max-page-size=16384`. The Android arm64-v8a `.so` built with NDK 28.2 (API 24) on pin `09bec65` has 16 KB LOAD alignment (verified 2026-12-15, see [MOBILE.md](MOBILE.md)). A 16 KB-page device or emulator has not been tested (🚧).

### 5.4 iOS

- Use a static `.a` or `.xcframework` (device arm64 + simulator arm64/x86_64) with `[DllImport("__Internal")]`. A `.dylib` works for the simulator only. https://docs.unity3d.com/6000.0/Documentation/Manual/ios-native-plugin-create.html
- Files in `Plugins/iOS` are added to the `UnityFramework` target.
- libc++: Unity's generated Xcode project links C++ because IL2CPP output is C++ and clang++ drives the link. Unity documents no explicit `-lc++`, so this is UNVERIFIED. Mitigation: add `-lc++` in a `PostProcessBuild` step, or use an xcframework with a module map.
- Keep ICU's versioned symbol renaming (`u_foo_78`), so there are no clashes with the system `libicucore`.
- Bitcode is unnecessary (deprecated since Xcode 14).

### 5.5 WebGL (Web)

**Emscripten versions bundled with Unity**

Source: https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/webgl/develop/native-plugins-with-emscripten, and the 6000.0 page.

| Unity | Emscripten (as read from the docs at research time) |
|---|---|
| 6000.0, 6000.1, 6000.2, 6000.3 | ~~3.1.38-unity~~ — see the correction below |
| 6000.4 | UNVERIFIED |
| 6000.5+ | 4.0.19-unity (UNVERIFIED in an installed editor) |

> **Correction (2026-12-15, checked in installed editors):** Unity **6000.0.87f1** and **6000.3.19f1**
> both bundle Emscripten **3.1.39-git** (upstream commit `a2ee372`, after the 3.1.38 release; clang 17
> Unity fork), not a "3.1.38-unity" release. The uMecari archive built with upstream emsdk **3.1.38**
> links and runs with both (Unity WebGL build + headless Chrome, §10). 6000.1 / 6000.2 / 6000.4 / 6000.5
> were not installed. `native/webgl/install_webgl.sh` maps `UNITY_EMSCRIPTEN=X.Y.Z-git` to release
> `X.Y.(Z-1)` (3.1.39-git → 3.1.38).

- The exact version string is in `PlaybackEngines/WebGLSupport/BuildTools/Emscripten/emscripten/emscripten-version.txt`.

**Static linking**

- A static `.a` (wasm objects) or `.bc` in a `Plugins/Web` folder is linked into the player.
- The docs say the plugin's Emscripten version must match Unity's. LLVM gives no binary-compatibility guarantee, so we would rebuild for every Unity Emscripten bump.

Flags have to match the project settings:

- Exceptions "None" → `-fno-exceptions`.
- WebAssembly 2023 → `-msimd128 -fwasm-exceptions -mbulk-memory -mnontrapping-fptoint -sWASM_BIGINT -sSUPPORT_LONGJMP=wasm`.
- Multithreading → `-pthread`.
- wasm64 is documented only from 6.6.

**The problem for Mecari**

- Upstream builds with **Emscripten 7.0.5** (much newer LLVM), C++20, abseil 20260817 and gloop.
- Building that tree with **Emscripten 3.1.38** (LLVM 17 era) is untested and likely to need source patches: C++20 library features, abseil's minimum compiler, and the `ci/*_emscripten.patch` files written for 7.x.
- This is a real risk (UNVERIFIED either way until tried).

**Alternative: two wasm modules**

- Load a second wasm module through a `.jslib` bridge, built with upstream's emsdk 7.0.5 and independent of Unity's Emscripten.
- Only instantiation and model download are async. **Once the module is loaded, calls into it from a jslib function are synchronous JS calls.** A synchronous `Analyze` is therefore still possible, by copying UTF-8 in and JSON out between the two heaps.
- Cost: an extra download of about 1.6 MB gzip for the wasm.
- Memory: two separate heaps. The decompressed model lives in the second heap.

### 5.6 macOS signing and quarantine

- On Apple silicon all arm64 code must be signed, and **ad-hoc is enough**. ld64 and lld ad-hoc sign arm64 output by default (https://reviews.llvm.org/D97994). After `lipo` or `strip`, run `codesign -s - -f` again.
- `com.apple.quarantine` is set by the app that writes the file (LSFileQuarantineEnabled). **CLI `git` does not set it** (https://developer.apple.com/forums/thread/773965, https://eclecticlight.co/2025/12/08/who-decides-to-quarantine-files/), so UPM git-URL installs are clean.
- Zips or `.unitypackage` files downloaded in a browser are quarantined. Loading such a dylib fails with "library load disallowed by system policy". Fix: `xattr -dr com.apple.quarantine <dir>`.
- Release artifacts should preferably be Developer ID signed and notarized.
- Whether files downloaded by UnityWebRequest inside the Editor are quarantined is UNVERIFIED.

---

## 6. UPM distribution of native binaries

**Facts**

UPM git dependencies (https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/upm-git):

- `?path=` comes before `#rev`, and a commit revision must be the full SHA.
- Git ≥ 2.14 is required.
- Git dependencies are allowed only in a project's `manifest.json`, not in a package's dependencies.
- **Git LFS needs git-lfs on the client.** Without it, UPM checks out the pointer files "without any error or warning". Avoid LFS.

GitHub (https://docs.github.com/en/repositories/working-with-files/managing-large-files/about-large-files-on-github):

- Warns at 50 MiB per file and blocks at 100 MiB.
- Recommends keeping a repo under 1 GB (strongly under 5 GB).
- Release assets have no total-size limit.

OpenUPM (https://openupm.com/docs/adding-upm-package):

- Package < 512 MB.
- Builds from git tags with `npm pack`, with no custom build step.
- `trackingMode: githubRelease` republishes a `.tgz` attached to the GitHub Release unchanged.

**Prior art**

| Project | Native distribution |
|---|---|
| asus4/onnxruntime-unity @ `917b716ebf1c` | Repo holds only `.meta` files (`.gitignore` excludes binaries). CI downloads the natives and publishes to the **npm** scoped registry `com.github.asus4`; the tgz files are also attached to Releases. |
| Macoron/whisper.unity @ `529a628a915a` | **Binaries committed to the repo**, no LFS (largest about 26 MB). Installed via git URL `?path=/Packages/com.whisper.unity`. |
| undreamai/LLMUnity @ `2c30b44020c7` | **Editor-time download** with `[InitializeOnLoadMethod]` of the LlamaLib zip from GitHub Releases, cached per user. |
| Ponyu-dev/Unity-Sherpa-ONNX @ `ebfccf15158d` | OpenUPM package plus a Project Settings installer that downloads natives per platform. k2-fsa/sherpa-onnx itself has no Unity package. |
| ayutaz/uPiper @ `3ede309` | OpenUPM + git `?path=Assets/uPiper`. **No native binaries in the package**; only `.jslib`. The dictionary ships as a Sample. |

**Our sizes** (measured 2026-12-15 with the pymecari-built library; see §10)

- Native files: macOS universal dylib 10,631,352 B; Android arm64-v8a `.so` 4,117,216 B (stripped); iOS device `.a` 19,691,136 B and simulator `.a` 19,721,768 B; WebGL static archive 19,214,148 B (Emscripten 3.1.38) / 19,392,198 B (4.0.19) (Unity WebGL player sizes: [WEBGL.md](WEBGL.md)); linux-aarch64 `.so` 5,990,992 B (previous pin locally; same size from CI on `09bec65`). From GitHub Actions Native Build on `09bec65`: linux-x86_64 `.so` 5,818,264 B and windows-x64 `.dll` 4,760,576 B ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)), windows-arm64 `.dll` 4,412,416 B ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)).
- Staged package `.tgz` (dry run): 19.06 MB with macOS + Android + iOS plugins, 4.45 MB macOS only, 148 KB without plugins.
- Release `.tgz` `com.ayutaz.umecari-0.1.0-preview.1.tgz` (pin `b481dc9`, built by the release workflow, [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)): 24,234,384 B with macOS universal (10,600,232 B), Linux x86_64 (5,818,824 B), Windows x64 (4,761,088 B), Android arm64-v8a (3,974,112 B), iOS device (19,541,728 B) and simulator (19,527,728 B) plugins.
- Every file is below GitHub's 50 MiB warning; the package is far below the OpenUPM limit.

---

## 7. uPiper integration

**`IPhonemizer`** (`Assets/uPiper/Runtime/Core/Phonemizers/IPhonemizer.cs`):

```csharp
public interface IPhonemizer : IDisposable {
  Task<PhonemeResult> PhonemizeAsync(string text, string language = "ja", CancellationToken cancellationToken = default);
  void ClearCache();
  CacheStatistics GetCacheStatistics();
}
```

`PhonemeResult` fields:

- `OriginalText`, `Phonemes[]`, `PhonemeIds[]`, `Language`, `Success`, `Error`
- `Stresses`, `Durations`, `Pitches`, `WordBoundaries`
- **`ProsodyA1/A2/A3`**
- `Backend`, `ProcessingTime`, `FromCache`, `Metadata`

`IPhonemizerBackend` adds `InitializeAsync(PhonemizerBackendOptions, ct)`.

**`DotNetG2PPhonemizer`** (`Implementations/DotNetG2PPhonemizer.cs`, `[Preserve]`):

- Uses dot-net-g2p `G2PEngine` with `MeCabTokenizer` and naist-jdic. On WebGL the dictionary zip is downloaded from StreamingAssets.
- Output is OpenJTalk phonemes, then:
  1. `OpenJTalkToPiperMapping` (pau/sil → `_`, `a:` → `a`, `ty` → `ch`);
  2. N is split into `N_m/N_n/N_ng/N_uvular` by context (piper-plus #210);
  3. a question marker is added (`?`, `?!`, `?.`, `?~`).
- `PhonemeIds` are filled later by `PhonemeEncoder` (PUA mapping).
- Prosody is available only through the non-interface method `PhonemizeWithProsody(text)` → `ProsodyResult{Phonemes, ProsodyA1/A2/A3}`.

**Selection is hard-coded**

- `PiperTTS.cs:1205-1217` news up `DotNetG2PPhonemizer` for `ja`.
- `PiperTTS.cs:656` uses prosody only if `_phonemizer is DotNetG2PPhonemizer`.
- `MultilingualPhonemizer.cs:137-140,332` also creates it directly.
- There is no factory or registry.

**How a `MecariPhonemizer` plugs in**

1. Implement `IPhonemizer`, and produce OpenJTalk-style phonemes (`a i u e o N cl k ky … pau`) so the same post-processing applies.
2. Produce per-phoneme HTS-style prosody:
   - A1 = mora position relative to the accent nucleus
   - A2 = 1-based mora index in the accent phrase
   - A3 = mora index from the phrase end
   These come from Mecari `pron_parts` (`phrase_start`, `accent_type`) plus mora splitting. This is the `UMecari.Phonemes` work stream.
3. uPiper needs a small upstream change: an `IProsodyPhonemizer` interface (or a factory) instead of the `is DotNetG2PPhonemizer` checks. Until then, uMecari can expose a `PhonemizeWithProsody`-shaped method so the adapter is trivial.

**uPiper CI**

- Workflows: `unity-tests.yml`, `unity-build.yml`, `unity-build-matrix.yml`, `unity-il2cpp-build.yml`, `deploy-webgl.yml`, `dotnet-format.yml`.
- Actions: `game-ci/unity-test-runner@v4` (`testMode: all`) and `game-ci/unity-builder@v4` for Win64, OSX, Linux64 and WebGL (IL2CPP).
- Android is disabled for licensing reasons.
- Unity 6000.0.58f2 only.
- **Secret names:** `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD` (plus `GITHUB_TOKEN`). No `UNITY_SERIAL`.

---

## 8. GameCI images

Checked with the Docker Hub API on 2026-12-15.

- Current image generation: **v4.0.0** (game-ci/docker, released 2026-11-17).
  - Ubuntu 24.04 base (glibc 2.39).
  - The `-3.x` tags stay on Ubuntu 22.04.

**Latest patches with every needed module** (linux-il2cpp, windows-mono, mac-mono, android, ios, webgl)

| Line | Latest with all modules | Example tag | Latest `-3.x` tag |
|---|---|---|---|
| 6000.0 | **6000.0.87f1** (88f1 → 404) | `unityci/editor:ubuntu-6000.0.87f1-webgl-4.0.0` (aliases `-4`, `-4.0`) | 6000.0.86f1 (`-3.2.2`) |
| 6000.3 | **6000.3.30f1** (31f1 → 404) | `unityci/editor:ubuntu-6000.3.30f1-android-4.0.0` | 6000.3.28f1 (`-3.2.2`) |

- Tag format: `ubuntu-<unityVersion>-<module>-<imageVersion>`. Windows images use `windows-<ver>-<module>-4.0.0`.

**Actions**

- `game-ci/unity-builder` **v6.0.1** (2026-12-11). It is a thin wrapper over game-ci/cli and falls back from generation-3 to generation-4 tags.
- `game-ci/unity-test-runner` **v4.4.1** (2026-12-11).
- `unity-activate` / `unity-return-license` v2.0.0.

**Do not build the distributable Linux `.so` inside the v4 images.** glibc 2.39 is above Unity's Ubuntu 22.04 floor. Build natives on manylinux_2_28 or ubuntu-22.04 instead.

---

## 9. Benchmark comparability

**Upstream Mecari**

- The repository publishes **no speed or accuracy numbers**.
- The README only claims that quantization and pruning have "almost no impact on accuracy", and that it is CPU-only, thread-safe and mmap-able.
- Background: NLP2024 JLR slides https://jedworkshop.github.io/JLR2024/materials/b-2.pdf (contents UNVERIFIED).

**pymecari**

pymecari's own `docs/BENCHMARKS.md` @ `e574794` has measured numbers (pymecari's measurements, not uMecari's; uMecari's numbers are in [BENCHMARKS.md](BENCHMARKS.md)). They come from a single local run on an Apple M4 Max (macOS arm64) with models-20261212, not from CI. The doc warns of up to about 40 % variance for multi-thread batches.

| Model | Init (xz decode + load) | Single sentence p50 / p95 | Sentences/s, 1 thread → 8 threads | RSS after init |
|---|---|---|---|---|
| `prons` | 394 ms | 0.206 / 1.363 ms | 2,437 → 10,138 | about 132 MiB |
| `prons_pitch` | 622 ms | 0.473 / 3.022 ms | 1,233 → 7,360 | about 178 MiB |
| `readings` | 390 ms | 0.231 / 1.479 ms | 2,448 → 10,097 | about 131 MiB |
| `readings_pitch` | 647 ms | 0.511 / 3.335 ms | 1,084 → 6,708 | about 176 MiB |

- Decompressed model sizes: about 16.5 MiB (pron-only) and about 28 MiB (pitch).
- Compared with OpenJTalk (text → katakana): pymecari `prons` p50 0.233 ms, pyopenjtalk 0.019 ms, pyopenjtalk-plus 0.155 ms. Init: 401 / 34 / 95 ms. RSS: 131 / 38 / 88 MiB.
- Accuracy on JSUT basic5000:
  - Reading sentence exact match (strict): pymecari 91–92 %, pyopenjtalk 72 %, pyopenjtalk-plus 76 %.
  - Accent, counting a phrase-final nucleus as heiban: phrase-boundary F1 98.7 / 86.6 / 91.3; nucleus F1 96.6 / 72.4 / 79.6.
  - The doc itself warns that JSUT sentences may overlap Mecari's undisclosed training data.
  - On 165 self-written hard-reading sentences, pymecari scores lowest: 86–87 % vs 89 % and 92 %.
- What this means for Unity:
  - Init of about 0.4–0.65 s plus 130–180 MB RSS argues for one shared analyzer per model, loaded off the main thread (`CreateAsync`).
  - Per-sentence cost under 1 ms is fine for runtime furigana and TTS.
  - Mobile and WebGL numbers are mostly unmeasured. The only one so far: the C smoke test in the iOS Simulator took about 0.55 ms per analyze call (simulator, not a device). uMecari's own measurements are in [BENCHMARKS.md](BENCHMARKS.md).

**mecari-csharp:** no published benchmarks.

**dot-net-g2p** (Apache-2.0, netstandard2.1, UPM git URL / NuGet)

- A pure-C# **OpenJTalk front-end** reimplementation:
  - MeCab-compatible tokenizer (Darts-clone + Viterbi) over naist-jdic, which is required at runtime;
  - NJD stages: pronunciation, digits, accent phrase, accent type, devoicing.
- API (`G2PEngine`):

| Method | Output |
|---|---|
| `ToPhonemes` | `"k o N n i ch i w a"` |
| `ToKana` | katakana |
| `ToProsody` | ESPnet `^ … [ … $` |
| `ToAccentPhrases` | VOICEVOX-style accent phrases |
| `ToFullContextLabels` | HTS labels |
| `ToProsodyFeatures` | phonemes + A1/A2/A3 |
| `*Batch` variants | batch versions |

- BenchmarkDotNet scenarios exist (`tests/DotNetG2P.Benchmarks`), but no numbers are published.
- Accuracy reference: 18 pyopenjtalk cases (`tests/TestData/expected_phonemes.json`).

**Metrics we can compare** (all need our own runs on a shared corpus, e.g. `tests/golden/test_sentences.tsv`; a gold accent corpus such as JSUT/ITA has UNVERIFIED availability and licence)

1. Reading character error rate and sentence exact match: Mecari `prons` vs `ToKana`, after long-vowel normalization.
2. Phoneme error rate after converting Mecari kana to OpenJTalk phonemes.
3. Accent-phrase boundary F1, accent-nucleus accuracy, per-mora H/L agreement.
4. Number and symbol verbalization coverage.
5. Speed: ms/sentence, init time, peak memory. Measure inside Unity on the same device, for both IL2CPP and Mono.

Of these, the comparisons against the official CLI and pymecari have been run (§10). Comparisons against
OpenJTalk / dot-net-g2p have **not** been run for uMecari; uMecari does **not** claim compatibility with
OpenJTalk full-context labels.

---

## 10. Verified comparisons (uMecari, 2026-12-15)

All results below use the **real pymecari-built native library** and the four analysis models of
`models-20261212` (readings, readings_pitch, prons, prons_pitch). `MockBackend` was not used.

| Comparison | Environment | Result | Status |
|---|---|---|---|
| uMecari library vs official CLI (`scripts/compat/compare.py`, corpus `tests/golden/test_sentences.tsv`) | Linux aarch64, Docker manylinux_2_28 container on the Mac (library and CLI built on the previous pin `e5747941`; golden output is byte-identical across pins) | All 4 models: 379 compared, 14 skipped (newline / empty inputs, by design). `pron`, `accent_nucleus`, `phrase_boundary`, `normalized_text`: 379/379. Tokenization: 379/379 with 2 tolerated normalization-expanded merges ("㈱": the CLI prints 3 lines for "(株)", the C ABI returns one token with 3 `pron_parts`); exact tokenization 377/379. | ✅ (local Docker). ✅ GitHub Actions `Compatibility` (linux-x86_64, manylinux_2_28, library and CLI built on pin `09bec65`, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)): the same numbers for all 4 models, 0 differences. ✅ GitHub Actions `Compatibility` on pin `b481dc9` with the 391-sentence corpus ([run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)): all 4 models, 411 CLI comparison units compared, 14 skipped, 0 differences; tokenization / pron / accent nucleus / phrase boundary / normalized text 411/411, exact tokenization 409/411 (the same 2 tolerated merges) |
| uMecari C# conversion vs pymecari's Python conversion | .NET tests, macOS arm64, pymecari `b481dc9` | 1584 cases (pymecari unit data 4 + golden 391 × 4 + 16 accent-information edge cases) identical: tokens, offsets, pron parts, accent phrases, nucleus, pitch, phonemes, prosody symbols, mora prosody | ✅ |
| Golden data across pins | macOS arm64 | `tests/golden/` regenerated from the pymecari-built library (4 models × 359 sentences); byte-identical between pin `e5747941` and pin `09bec65`. On `b481dc9`: corpus synced to 391 sentences and regenerated; the first 359 records unchanged. CI checks it on every Native Build label (`check_golden.py`, 391/391 on `b481dc9`, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) | ✅ |
| WebGL static archive vs native library | node, macOS host | Byte-identical output 16/16 (4 models × 4 sentences), Emscripten 3.1.38 and 4.0.19 | ✅ (node) |
| Unity WebGL player (3.1.38 archive, IL2CPP, no threads, model from StreamingAssets) vs golden data | Unity 6000.3.19f1 and 6000.0.87f1 WebGL builds, headless Chrome 159 on macOS, local server; pin `b481dc9` (2026-12-16) and `09bec65` | backend `webgl`, `IsRealInference == true`; 「今日はいい天気ですね。」 → `きょーわいーてんきですね`, phrases 今日は (1, HLL) / いい (1, HL) / 天気ですね (1, HLLLLL), identical to the golden data for that sentence | ✅ (one sentence; other browsers, devices and Unity 6000.5+ not run) |

Deliberate deviations from pymecari's Python conversion (documented in [PHONEMES.md](PHONEMES.md) and
proposed upstream in [`docs/design/UPSTREAM_PROPOSALS.md`](design/UPSTREAM_PROPOSALS.md)): unknown accent
is `null` (never 0), including `MecariMoraProsody.HasAccentInfo`, with no `[` / `]` marks; `ヵ ヷ ヸ ヹ ヺ` are
in the kana table; marks of 0-phoneme moras are kept.

Rows without a pin were measured on the previous pin `09bec65` with the 359-sentence corpus. On the
current pin `b481dc9` the golden data was regenerated (4 models × 391 sentences, first 359 records
unchanged) and the parity data regenerated against pymecari `b481dc9`; pymecari now carries the
deviations listed above (see [PHONEMES.md](PHONEMES.md) for what remains).
`mecari_build_info` reported `pymecari_native_version: 0.0.0+unknown` on the previous pin; since
`b481dc9` it is set outside wheels (for example `0.1.dev1+gb481dc9`).

---

## Decisions

### D1. Primary backend: reuse pymecari's native layer (C ABI v1)

**Decision (current)**

- uMecari's primary backend is pymecari's native library, exposing the **pymecari C ABI v1** (`mecari_capi.h`). It is the same implementation and ABI as pymecari's Python wheels.
- It is built from pymecari at the pinned commit **`b481dc9`** (`native/upstream/PYMECARI`), which pins `google/mecari` `8c688b8`. `scripts/build_native.sh` runs pymecari's own `scripts/build_native.py`.
- **uMecari has no C/C++ inference code of its own** (only test and benchmark harnesses). It does not vendor or patch pymecari or google/mecari sources in the repository.
- Platform ports pymecari does not carry yet (on `b481dc9`: the clang < 18 fix for Emscripten 3.1.38; the Android Bionic gloop fix was adopted by pymecari and its staged patch deleted) are **staged patches** applied on top of the pinned workspace, each listed with its verification in [`docs/design/UPSTREAM_PROPOSALS.md`](design/UPSTREAM_PROPOSALS.md) and proposed to pymecari. When pymecari ships an equivalent, the pin is bumped and the staged patch is deleted.
- It is called from C# with P/Invoke, and JSON crosses the boundary.

**Rationale**

- Output is identical to upstream by construction: same ICU 78, same RE2, same hashing. No parity drift.
- There is no ICU data file to ship.
- Using the same ABI as pymecari gives shared tests (`test_sentences.tsv`, CLI comparison) and lets one native build serve both projects.
- JSON keeps the ABI small and stable, and the C# side has an IL2CPP-safe reader (`UMecari.Core/Json`).

**History.** uMecari first had its own proof-of-concept C++ wrapper around `MecariWebDemoEngine`. It was removed; results measured with it are not current. On 2026-12-15 uMecari switched to pymecari's `native/` at `e5747941`, which gives `semiotic_type`, `analyze_corpus`, embedded ICU and the symbol-visibility setup from the same source as the Python wheels, and then bumped to `09bec65` for Windows (`.def` exports, static MSVC runtime), an absolute clang path on manylinux and the old-kernel-header patch for the CLI. The bump was verified by rebuilding macOS arm64 / x86_64, iOS and Android, and regenerating golden data (byte-identical, §10). It then bumped to `b481dc9`, which carries uMecari's upstream proposals and the Windows evaluation-order fix; on that pin macOS arm64 was rebuilt and the golden data (corpus synced with pymecari, 4 models × 391 sentences; the first 359 records unchanged) regenerated, other platforms are 🚧. uMecari only adds build overlays for the targets pymecari lacks: iOS static library / xcframework, Android arm64-v8a and WebGL.

**Follow-ups**

1. Always build Linux with `--config=pymecari_static_cxx` — done in `scripts/build_native.sh` (`linux-*` labels). Verified for linux-aarch64 on the previous pin (max GLIBC 2.27, GLIBCXX 3.4.21), and on pin `09bec65` by GitHub Actions for both linux-x86_64 and linux-aarch64 (max GLIBC 2.27, GLIBCXX 3.4.21, smoke OK; [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)). On `09bec65` the Linux libraries also exported the lld section symbols `__start_pb_defaults` / `__stop_pb_defaults`; pymecari `b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`, and the Native Build verify jobs now fail if the symbols appear. ✅ On `b481dc9` both Linux libraries export exactly the 12 `mecari_*` functions and need at most GLIBC 2.27 / GLIBCXX 3.4.21 (linux-x86_64 5,818,824 B, linux-aarch64 5,991,768 B; golden 391/391; [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)).
2. 16 KB page alignment in the Android overlay — done (`-Wl,-z,max-page-size=16384`; 16 KB LOAD alignment verified on the built `.so`).
3. Still requested from pymecari ([NATIVE_REQUIREMENTS.md](NATIVE_REQUIREMENTS.md), [UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)): prebuilt release artifacts with SHA256, official Android / iOS / WebGL targets, (`pymecari_native_version` is filled outside wheels since `b481dc9`), so that uMecari can eventually consume release artifacts instead of building.

### D2. Managed backend: no, keep the seam

**Decision:** we will not port mecari-csharp now. The `IMecariBackend` abstraction stays, so a managed backend can be added later.

**Rationale**

- The port costs roughly 4–8 engineer-weeks: C# 9 / netstandard2.1 downgrade, BCL polyfills, IL2CPP checks.
- The hard part is replacing the OS-ICU P/Invoke layer (NFKC plus **Transliterator**) with managed code. That is exactly where outputs would drift.
- The project is a 3-commit code drop with no committed parity goldens and no benchmarks.
- WebGL, the only platform where a managed backend would help, is better served by D3.

**Revisit if** a maintained netstandard2.1 port with committed parity goldens appears, or if both WebGL options in D3 fail.

**Interim use:** mecari-csharp is a reference for reading the C++ code only.

### D3. WebGL approach

| | A: static `.a` linked by Unity's Emscripten | B: separate wasm module + `.jslib` bridge |
|---|---|---|
| Toolchain | Must match Unity's Emscripten line: 3.x for 6000.0–6000.3 (assumed "3.1.38-unity" at research time; the editors actually bundle 3.1.39-git, and an upstream 3.1.38 archive links), 4.0.19 for 6000.5+; one build per Unity Emscripten line | Upstream emsdk 7.0.5, independent of Unity |
| Build risk | **High**: C++20 + abseil 2026 + gloop on an LLVM-17-era Emscripten is untested; patches likely | Low: upstream CI already builds `mecari_wasm` |
| Settings coupling | Exceptions, WASM2023 and threads flags must match each user's project settings (several variants) | None |
| API | Same P/Invoke and C ABI as native; synchronous after load | Async load/instantiate; analyze can be **synchronous** through jslib after load; JSON copied between heaps |
| Payload | Adds about 4 MB (uncompressed) to the Unity wasm | Extra wasm about 1.6 MB gzip plus loader JS, fetched separately (cacheable) |
| Memory | One heap | Two heaps; the model sits in the second (no double copy if JS fetches the model straight into it) |
| Parity | Same C ABI JSON | Same JSON if module B is **our C ABI compiled to wasm** (not the embind demo API) |

> **Decision update (2026-12-15):** option **A** was chosen and implemented after this analysis:
> the static archive builds with Emscripten 3.1.38 and 4.0.19, and its output is byte-identical to the
> native library in a node smoke test (16/16). On 2026-12-15 the 3.1.38 archive was linked into Unity
> 6000.3.19f1 and 6000.0.87f1 WebGL builds that ran real inference in headless Chrome 159 on macOS (✅);
> other browsers, devices, Unity 6000.5+ (em4) and model download on WebGL are 🚧. The "Payload" row
> above is a research-time estimate: no Unity WebGL build without uMecari was made, so the size uMecari
> adds has not been measured. See [WEBGL.md](WEBGL.md). The original recommendation is kept below for
> context.

**Historical — recommendation at the time of research: ship B first** (superseded by the decision update above).

- Build B as pymecari's `mecari_capi` compiled with upstream emsdk 7.0.5 into a standalone MODULARIZE wasm that exports the C functions. The bridge is a `.jslib`, and the model is fetched straight into that module.
- The official embind demo API stays a fallback if our own wasm build stalls.
- Keep A as an experiment: try one `3.1.38` build in CI. Promote it only if it builds without invasive patches, because it would let WebGL share the exact P/Invoke path.
- `MecariAnalyzer.CreateAsync` already exists, so the async load fits the public API.

### D4. Distribution

**Decision**

- The `main` branch holds source plus `.meta` files.
- On each release tag, CI does the following:
  1. builds all natives (macOS universal dylib, signed; Linux x86_64 `.so` on manylinux_2_28 or ubuntu-22.04; Windows x64/ARM64 DLLs; Android arm64-v8a `.so`, 16 KB checked; iOS static xcframework; WebGL wasm and jslib);
  2. commits them into `Packages/com.ayutaz.umecari/Runtime/Plugins/**` on a **release commit or orphan `upm` branch**, with no LFS and every file under 50 MiB;
  3. tags it `vX.Y.Z`;
  4. attaches the same package `.tgz` plus `SHA256SUMS.txt` to the GitHub Release.
- Users install with `https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari#vX.Y.Z`.
- Add OpenUPM later with `trackingMode: githubRelease`, reusing the same tgz.

**Rationale**

- No LFS pitfalls.
- No network access at Editor time, and no quarantine issue, since UPM uses CLI git.
- It works offline and in CI, and every tag pins its binaries reproducibly.
- The total stays far below the GitHub and OpenUPM limits.

> **Implementation status (2026-12-15, dry run; nothing published):** `release.yml` builds desktop natives
> (`native-build.yml`) and android-arm64, ios-arm64 and ios-simulator-arm64 (`native-mobile.yml` via
> `workflow_call`), stages them into the package, writes `SHA256SUMS`, install-tests the tarball with
> `testMode: all` (the job fails if `NativeBackendTests` are skipped or not run), and creates a **draft**
> release. Pushing the `upm` branch and the `upm/v<version>` tag is opt-in. The install URL differs from the
> plan above: `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` (it exists only after a release; no
> release or tag exists yet). WebGL is not part of the release yet. A locally staged package (macOS universal +
> Android + iOS device + simulator, 178 files, unique GUIDs) installed into fresh Unity 6000.3.19f1 projects
> via `file:`, a `git+file://` upm tag and `.tgz` with 0 errors and real inference; see
> [DISTRIBUTION.md](DISTRIBUTION.md). Developer ID signing / notarization is not done.
> **Update (2026-12-16):** `v0.1.0-preview.1` was released as a prerelease
> ([release](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1)); the Git URL
> `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` now exists (the `upm` branch was pushed from
> the release run's `upm-package` artifact) and was install-tested from GitHub on Unity 6000.0.87f1.

**Fallback:** switch to an Editor-time setup download (the LLMUnity / Unity-Sherpa-ONNX pattern) only if per-platform binaries grow past about 100 MB.

**Models are never in the package.** They are downloaded from the upstream release with sha256 checks (`docs/MODELS.md`).

### D5. CI baseline

- Unity versions: **6000.0.87f1** (minimum line) and **6000.3.30f1** (latest LTS line) on GameCI v4 images.
- Actions: `game-ci/unity-test-runner@v4.4.1` and `game-ci/unity-builder@v6.0.1`.
- Secrets: `UNITY_EMAIL`, `UNITY_PASSWORD`, and `UNITY_LICENSE` or `UNITY_SERIAL`. They are **not configured yet**, so the Unity workflows fail on purpose until the maintainers add them ([CI_SETUP.md](CI_SETUP.md)).
- Native builds run outside the Unity images (manylinux_2_28 containers for Linux).
- Status: no Unity job has run on GitHub Actions yet. Locally (macOS arm64, Mono), Unity **6000.3.19f1** and **6000.0.87f1** both passed EditMode 4/4 and PlayMode 34/34 (6000.0.87f1: compile 0 errors / 0 warnings, test-framework 1.6.0; macOS Mono player real inference on arm64 and under Rosetta). IL2CPP players have not been run on 6000.0.

## Blocking risks

1. **Windows**: at research time gloop did not build with clang-cl (pymecari probe run 49446110087: `pthread.h`, `sys/resource.h`, `sys/time.h` in `gloop/thread/fiber`). pymecari `09bec65`, the previous pin, brings Windows support (`.def` exports, static MSVC runtime). *Update 2026-12-15:* resolved at library level — uMecari's GitHub Actions Native Build built and smoke-tested windows-x64 ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)) and windows-arm64 ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)) on that pin, but those DLLs have the `subako_nlp` evaluation-order bug (golden 354/359, [run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)), fixed in the current pin `b481dc9` (✅ windows-x64 golden 391/391, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185); windows-arm64 359/359, [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). At the time of this snapshot, Windows Editor and Player validation was pending. See [later verification](VALIDATION.md).
2. **WebGL option A** (Emscripten 3.1.38): resolved at archive level — builds with 3.1.38 and 4.0.19 (one staged patch, see `docs/design/UPSTREAM_PROPOSALS.md`), node output identical to native. *Update 2026-12-15:* Unity 6000.3.19f1 and 6000.0.87f1 WebGL builds ran real inference in headless Chrome 159 on macOS, after three uMecari-side fixes (ICU `UCaseMap` rename, `await` continuations on the WebGL main thread, one em3/em4 archive per build). Still open: other browsers, devices, Unity 6000.5+ (em4), model download on WebGL ([WEBGL.md](WEBGL.md)).
3. **iOS and Android** builds of Mecari have never been attempted by anyone: there are no bazel platform or toolchain configs for them in upstream or pymecari. Expect patch work in gloop and tcmalloc, as for Windows.
   *Update 2026-12-15:* uMecari's `native/mobile/` overlay now builds both (iOS Simulator smoke and Android arm64 emulator smoke passed). Unity 6000.3.19f1 IL2CPP players also ran real inference in the iOS Simulator (iPhone 17 Pro, iOS 26.0) and on an Android arm64 emulator (API 36, 4 KB pages); no physical device run yet — see [MOBILE.md](MOBILE.md). *Update 2026-12-16:* both IL2CPP players re-run on pin `b481dc9` with the `v0.1.0-preview.1` release libraries.
4. **pymecari is moving fast**:
   - It gained its full native implementation on 2026-12-15 (`e5747941`); uMecari bumped the same day to `09bec65` (header identical, golden byte-identical) and then to `b481dc9` (header identical; golden corpus grown to 391 sentences, first 359 records unchanged).
   - pymecari has no GitHub Release with prebuilt `mecari_capi` binaries, so uMecari builds them itself.
   - uMecari bumps the pin only deliberately (one commit, then rebuild, smoke test and golden regeneration). Confirm a green pymecari CI run at the pinned commit before the first uMecari release. <!-- TODO(verify): pymecari CI status at b481dc9 -->
5. **uMecari's own GitHub Actions**: the license-free workflows (Native Build, Compatibility, Native Mobile, Native WebGL, .NET Tests incl. native-backed tests on linux-x86_64, Unity Compile) were green on the previous pin `09bec65` and are green again on `b481dc9` (commit `ff728ea`; Native Build with the golden check on every label, Compatibility on the 391-sentence corpus, .NET Tests 2141 tests; run links in [CI_SETUP.md](CI_SETUP.md)). The Unity Editor workflows are manual-only and have never run on GitHub (no Unity license secret, by maintainer decision); all Unity results in §10 are local runs.
