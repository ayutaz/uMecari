# Roadmap

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

<!-- TODO(verify): phase definitions from project plan -->

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

"🚧" means the code or workflow exists in the repository but has not been verified end to end
(for example, CI has not produced a green run yet). Only items backed by a real run are ✅.

Current version: `0.1.0-preview.1` (tag `v0.1.0-preview.1`; GitHub Release [published as a prerelease](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1) on 2026-12-16, Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1`). See [CHANGELOG.md](../CHANGELOG.md).

Local verification below: 2026-12-15, macOS 26.2, Apple M4 Max (Mac16,6), Unity 6000.3.19f1,
pymecari-built library at the previous pin (pymecari `09bec65`, google/mecari `8c688b8`), unless
stated otherwise. On the current pin `b481dc9` (google/mecari unchanged) the following have been
redone: locally (same Mac) the macOS arm64 / x86_64 (Rosetta) / universal libraries (build, smoke,
golden check 4 models × 391), golden data, the WebGL 3.1.38 archive + node smoke, the .NET tests and
the Unity 6000.0.87f1 / 6000.3.19f1 Editor tests (EditMode 4/4, PlayMode 34/34); on GitHub Actions
(commit `ff728ea`) Native Build on every label with the golden check, .NET Tests, Compatibility,
Native Mobile and Native WebGL (see [CI_SETUP.md](CI_SETUP.md)); on 2026-12-16 the release workflow
([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) and, with its release
libraries, the Unity players (macOS Mono on 6000.0.87f1 / 6000.3.19f1, iOS Simulator and Android
emulator IL2CPP on 6000.3.19f1, WebGL in headless Chrome on both editors) and the `.tgz` install test
([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)). Still 🚧 on `b481dc9`: local Android / iOS rebuilds,
the local em4 archive and its 16/16 node comparison.
Unity 6000.0.87f1 was also run on the same Mac (Editor tests, macOS Mono player, WebGL player);
IL2CPP mobile / desktop players have not been run on 6000.0.
<!-- TODO(verify): local Android / iOS / em4 rebuilds on b481dc9 -->

---

## Phase 0 — Native layer (reused from pymecari)

uMecari reuses [pymecari](https://github.com/ayutaz/pymecari)'s native layer; it does not
re-implement inference. The earlier uMecari-only proof of concept (a C ABI over the upstream web
demo engine with its own overlay build and patches) has been **replaced** by this.

| Item | Status |
|---|---|
| C ABI v1 (`native/include/mecari_capi/mecari_capi.h`, shared with pymecari) | ✅ (header shared with pymecari) |
| Native library built from pymecari @ `b481dc9` (pin: `native/upstream/PYMECARI`; pymecari pins google/mecari `8c688b8`) via `scripts/build_native.sh` → pymecari `scripts/build_native.py` — same binary / ABI as pymecari's wheels | ✅ macOS arm64 / x86_64 / universal (local); ✅ every Native Build label on GitHub Actions ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) |
| Pin bump `09bec65` → `b481dc9` (pymecari carries uMecari's proposals: Android Bionic gloop fix, `pymecari_native_version` outside wheels, phoneme conversion changes, Linux `-Wl,-z,start-stop-visibility=hidden`; plus the Windows `subako_nlp` evaluation-order fix; C ABI header identical) | ✅ local: macOS arm64 rebuilt (5,208,552 B, 12 exports, smoke OK, output byte-identical to `tests/golden`, 4 models × 391), macOS x86_64 (5,414,288 B, Rosetta) and universal (10,631,656 B) identical too. ✅ GitHub Actions (commit `ff728ea`): Native Build on linux-x86_64 / linux-aarch64 / windows-x64 / macos-arm64 / macos-x86_64 / macos-universal, golden check 391/391 on each ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)); windows-arm64 359/359 on the 359-sentence corpus of commit `6502d36` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)); Android / iOS built by Native Mobile ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)). 🚧 Android / iOS not rebuilt locally <!-- TODO(verify): local Android / iOS rebuild + emulator / simulator smoke on b481dc9 --> |
| Previous pin bump `e5747941` → `09bec65` (Windows DLL exports via `.def` + static MSVC runtime, absolute clang on manylinux, old-kernel-header patch for the CLI; C ABI header identical) | ✅ macOS arm64 / x86_64 rebuilt with identical results; golden data byte-identical; iOS / Android rebuilt and smoke-tested |
| Staged platform patches on top of the pinned pymecari workspace, proposed upstream in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md): on `b481dc9` only the WebGL clang < 18 patch (`native/webgl/patches/subako_nlp_clang17.patch`) remains; the Android Bionic gloop patch (`0200`) was removed because pymecari carries the fix | ✅ WebGL 3.1.38 archive rebuilt locally on `b481dc9`; ✅ both WebGL archives built by `native-webgl.yml` ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)); ✅ Android arm64-v8a built **without** `0200` by `native-mobile.yml` ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362); ELF checks and ≥ 16 KB `LOAD` alignment only — static checks). 🚧 Android not rebuilt locally and not run on the emulator on `b481dc9` <!-- TODO(verify): local Android build + emulator smoke on b481dc9 without the 0200 patch --> |
| `mecari_build_info` version string | ✅ since `b481dc9` `pymecari_native_version` is set outside wheels (for example `0.1.dev1+gb481dc9`); the previous pin reported `0.0.0+unknown` |
| macOS arm64: build (5,208,552 B on `b481dc9`; 5,208,248 B on the previous pin; 12 exports, minimum macOS 11.0), smoke (`scripts/smoke_native.sh` → `scripts/compat/smoke.py`) | ✅ local |
| macOS x86_64: build (5,414,288 B on `b481dc9`; 5,413,984 B on the previous pin) + smoke under Rosetta; universal dylib via `lipo` (10,631,656 B on `b481dc9`; 10,631,352 B on the previous pin) installed in `Runtime/Plugins/macOS` | ✅ local on `b481dc9`: `check_golden.py` identical for all 4 models × 391 on x86_64 (Rosetta) and on the universal dylib (arm64 slice) |
| `mecari_engine_analyze_corpus` (official CLI output formats) vs the official CLI (`scripts/compat/compare.py`, corpus `tests/golden/test_sentences.tsv`, all 4 models) | ✅ local, Linux aarch64 in a manylinux_2_28 Docker container on the Mac: 379 compared, 14 skipped by design (newline / empty); pron, accent nucleus, phrase boundary, normalized text 379/379; tokenization 379/379 with 2 tolerated normalization-expanded merges (`㈱`), exact tokenization 377/379. ✅ `compatibility.yml` on GitHub (Linux x86_64, manylinux_2_28, previous pin `09bec65`, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)): same numbers for all 4 models, 0 differences. Both on the previous 359-sentence corpus. ✅ `compatibility.yml` on `b481dc9` with the 391-sentence corpus (Linux x86_64, commit `ff728ea`, [run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)): all 4 models, 411 compared per model (CLI comparison units), 14 skipped, 0 differences; tokenization / pron / accent nucleus / phrase boundary / normalized text 411/411, exact tokenization 409/411 (2 tolerated merges, as before) |
| `semiotic_type` in results | ✅ filled in the regenerated golden data (e.g. `INTEGER`) |
| Golden data (`tests/golden/`) regenerated with the pymecari-built library | ✅ macOS arm64, pin `b481dc9`, 4 models × 391 sentences (corpus synced with pymecari; +32 number / dash sentences); the first 359 records are unchanged from the previous pin; pymecari-built `mcorpus` output byte-identical to pymecari's `tests/data/golden` (4 × 391) |
| Golden check in CI (`scripts/compat/check_golden.py` in every Native Build verify job and `macos-universal`: `prons_pitch` output byte-identical to `tests/golden/prons_pitch.jsonl`) | ✅ `b481dc9`, commit `ff728ea` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 391/391 identical on linux-x86_64, linux-aarch64, windows-x64, macos-arm64, macos-x86_64 and macos-universal; opt-in windows-arm64 359/359 on the then 359-sentence corpus ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`). History: on the previous pin the windows-x64 check gave 354/359 identical ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)), see Phase 4 |

## Phase 1 — Core C# API

| Item | Status |
|---|---|
| `UMecari.Core` assembly (no Unity dependency, C# 9, `#nullable enable`), compiled by `tests/dotnet` | ✅ |
| P/Invoke layer (`NativeMethods`, `MecariEngineSafeHandle`, `NativeBackend`), ABI check, actionable load errors | ✅ .NET 8 + Unity Mono, macOS arm64; IL2CPP ✅ in the iOS Simulator and on an Android arm64 emulator (desktop IL2CPP not run) |
| IL2CPP-safe JSON reader + ABI v1 parser → `MecariAnalysisResult`, accent phrase builder | ✅ against the golden data on .NET 8; under IL2CPP via the iOS Simulator / Android emulator player smoke tests (desktop IL2CPP not run) |
| UTF-8 byte ↔ UTF-16 offsets (`Utf8Offsets`), `MecariKana` | ✅ .NET tests |
| `MecariAnalyzer` (sync, async, batch with bounded concurrency), `MecariRuntime` | ✅ .NET tests with the real library (macOS arm64) |
| Backend abstraction (`IMecariBackend`, `MecariBackends`), test-only `MockBackend` | 🚧 |
| Phonemes / prosody for TTS front-ends (`UMecari.Phonemes`, see [PHONEMES.md](PHONEMES.md)) | ✅ parity with pymecari `b481dc9`'s Python conversion (parity data regenerated, 1584 cases: pymecari unit data 4 + golden 391 × 4 + an edge set of 16 analyses / 314 unknown-accent moras; tokens, offsets, pron parts, accent phrases, nucleus, pitch, phonemes, prosody symbols, mora prosody), .NET, macOS arm64. pymecari now carries uMecari's former deviations (unknown accent, extra kana, marks of silent moras); the only documented difference is the representation of an unknown accent (`null` ↔ `HasAccentInfo == false`). OpenJTalk full-context label compatibility is **not** verified |
| .NET tests incl. native-backed tests against golden data (`dotnet-tests.yml`) | ✅ local macOS arm64 (net8.0) with the real library built on `b481dc9` + models: 2141 tests, 2139 passed, 2 skipped, 0 failed. ✅ GitHub Actions ".NET Tests" all green on commit `6f04201` (previous pin `09bec65`) ([run 49497091090](https://github.com/ayutaz/uMecari/actions/runs/49497091090)): `dotnet format`, AOT analyzers, `Test (ubuntu-24.04)` (1981 tests, 1934 passed, 47 skipped, 0 failed) and **Native-backed tests (linux-x86_64)** against the CI-built linux-x86_64 library with real models (1981 tests, 1979 passed, 2 skipped, 0 failed). ✅ GitHub Actions on `b481dc9`, commit `ff728ea` ([run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869)): `Test (ubuntu-24.04)` 2141 tests, 2094 passed, 47 skipped (no native library / models), 0 failed; Native-backed tests (linux-x86_64) green, only the real-download test skipped. 🚧 Windows / macOS matrix (`main` / manual) not run <!-- TODO(verify): dotnet-tests on windows / macos runners --> |

## Phase 2 — Model management

| Item | Status |
|---|---|
| Model catalog for release `models-20261212` (5 models, sizes, SHA256) | ✅ SHA256 of the 4 required models match the official release |
| Download with SHA256 verification, retries, resume, cache, locking, offline mode (`MecariModelManager`) | 🚧 |
| Loading from file, bytes, stream, StreamingAssets | 🚧 |
| `tenji` model | 🚧 not verified with the native library |

Details: [MODELS.md](MODELS.md).

## Phase 3 — Unity integration

| Item | Status |
|---|---|
| Bootstrap (`persistentDataPath` cache, `UnityWebRequest` downloader), main-thread dispatcher | 🚧 |
| Lifecycle: dispose native engines on domain reload, Play Mode exit, quit | 🚧 |
| StreamingAssets loading (incl. Android `jar:file://`) | 🚧 |
| Editor windows: **Tools > uMecari > Analyzer**, **Model Manager**, **Native Status** | 🚧 |
| Samples: Basic Analysis, Batch Analysis, Furigana Demo, Pitch Accent Viewer, Offline Demo | 🚧 compile without errors or warnings on Unity 6000.3.19f1 and 6000.0.87f1; not run |
| Unity EditMode / PlayMode tests | ✅ local: Unity 6000.3.19f1 Editor, macOS arm64, Mono, real models, macos-arm64 library from `b481dc9` — EditMode 4/4, PlayMode 34/34 (incl. native inference; `NativeBackendTests` 4/4 passed), 0 skipped, 0 `error CS` |
| Unity 6000.0.x | ✅ local: Unity 6000.0.87f1 Editor, macOS arm64, Mono (test-framework 1.6.0) — EditMode 4/4, PlayMode 34/34 (incl. native inference), 0 skipped, 0 `error CS` with the `b481dc9` library (compile 0 errors / 0 warnings on the previous pin); macOS standalone Mono player (OSXUniversal) real inference on arm64 and x86_64 (Rosetta) and WebGL player in headless Chrome (Phase 6) on `b481dc9` (2026-12-16; also on `09bec65`); the `v0.1.0-preview.1` `.tgz` installed into a fresh project (EditMode 4/4, PlayMode 34/34). IL2CPP mobile / desktop players not run on 6000.0 |
| Unity tests on CI (`unity-tests.yml`) | 🚧 not run — the Unity workflows fail on purpose until the maintainers configure `UNITY_EMAIL`, `UNITY_PASSWORD` and `UNITY_LICENSE` or `UNITY_SERIAL` ([CI_SETUP.md](CI_SETUP.md)) <!-- TODO(verify): unity-tests CI run URL --> |

## Phase 4 — Desktop native builds + CI

| Item | Status |
|---|---|
| CI native build + verification (`native-build.yml`): macOS arm64 / x86_64, Linux x86_64 / aarch64 (manylinux_2_28), Windows x64 (clang-cl), Windows arm64 (opt-in) | ✅ previous pin `09bec65`, GitHub-hosted runners, 2026-12-15: Build + Verify (12 exports, dependencies, real-model smoke) green for Linux x86_64 / aarch64, Windows x64 and macOS x86_64 in [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980); macOS arm64 Verify and `macos-universal` in [run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974); Windows arm64 (opt-in) in [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593). On that pin the Linux libraries exported `__start_pb_defaults` / `__stop_pb_defaults` (tolerated with a warning); `b481dc9` hides them and the verify jobs now fail if they appear. ✅ `b481dc9`, commit `ff728ea` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): every default label built and verified — exactly the 12 `mecari_*` exports (Linux with no extra exports, strict check), dependency check, real-model smoke and the golden check (391/391 on each label); `pymecari_native_version` = `0.1.dev1+gb481dc9` everywhere. Opt-in windows-arm64 on the same pin ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`): 12 exports, smoke OK, golden 359/359 |
| Linux aarch64: build in a `manylinux_2_28_aarch64` Docker container on the Mac (clang 22.1.8 + gcc-toolset-15 libstdc++, `--config pymecari_static_cxx`) | ✅ local at the previous pin `e5747941`: `libmecari_capi.so` 5,990,992 B, max GLIBC 2.27, GLIBCXX 3.4.21, CXXABI 1.3.11, 12 exports, smoke OK; official CLI built too. At `09bec65` ✅ built and verified by CI instead ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980): 5,990,992 B, max GLIBC 2.27, GLIBCXX 3.4.21, smoke OK); not rebuilt locally. At `b481dc9` ✅ CI ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 5,991,768 B, max GLIBC 2.27, GLIBCXX 3.4.21, exactly 12 exports, golden 391/391 |
| Linux x86_64, Windows x64, Windows arm64 builds | ✅ CI, previous pin `09bec65` (not built locally): linux-x86_64 `libmecari_capi.so` 5,818,264 B, max GLIBC 2.27, GLIBCXX 3.4.21; windows-x64 `mecari_capi.dll` 4,760,576 B, deps KERNEL32 / ADVAPI32 / dbghelp (static CRT) — both [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980); windows-arm64 4,412,416 B, deps KERNEL32 / dbghelp ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)). 12 exports and real-model smoke OK on each. History: the `09bec65` DLLs have a `subako_nlp` argument evaluation-order bug (clang-cl / MSVC ABI only) that decodes some secondary dictionary entries from the wrong offset — windows-x64 golden comparison 354/359 identical ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)). ✅ Fixed in pymecari `b481dc9` and verified by CI: linux-x86_64 5,818,824 B (max GLIBC 2.27, GLIBCXX 3.4.21, exactly 12 exports) and windows-x64 4,761,088 B (clang-cl 22.1.3, static CRT), both golden 391/391 ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)); windows-arm64 4,412,928 B, golden 359/359 ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), 359-sentence corpus at commit `6502d36`). Not built locally |
| macOS standalone player (OSXPlayer, Mono, 6000.3.19f1 and 6000.0.87f1) smoke: `UMECARI_SMOKE_OK`, native backend, real inference | ✅ local on `b481dc9` (2026-12-16, macOS 26.2, Apple M4 Max, universal dylib from the `v0.1.0-preview.1` release): arm64 and x86_64 under Rosetta on both editors ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)) |
| Mono player builds + headless Linux player run (`unity-build.yml`) | 🚧 not run on CI (license secrets) <!-- TODO(verify): unity-build CI run URL --> |
| Compatibility with the official CLI on Linux (`compatibility.yml`) | ✅ local (Linux aarch64 Docker, previous pin, see Phase 0); ✅ CI (Linux x86_64) on the previous pin ([run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)) and on `b481dc9` with the 391-sentence corpus ([run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146): 411 compared per model, 0 differences) |
| Benchmarks (`benchmark.yml`, [BENCHMARKS.md](BENCHMARKS.md)) | ✅ local results measured on the Mac above with the pymecari-built library (`benchmarks/results/*20261215*`); 🚧 `benchmark.yml` not run on CI |
| macOS universal binary (`lipo`) | ✅ local on `b481dc9` (10,631,656 B, golden check identical on the arm64 slice); ✅ `macos-universal` job on `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185): 10,600,232 B, golden 391/391 on the arm64 slice); previous pin: [run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974) (10,599,928 B, smoke OK) |
| Windows / Linux players | 🚧 not run <!-- TODO(verify): Windows / Linux player smoke --> |

## Phase 5 — IL2CPP and mobile

| Item | Status |
|---|---|
| IL2CPP standalone players (Linux / Windows / macOS), stripping (`link.xml`) (`unity-il2cpp.yml`) | 🚧 not run (Mac IL2CPP module not installed on the dev Mac; CI not run) <!-- TODO(verify): IL2CPP desktop player results per platform --> |
| Android arm64-v8a: native build at the previous pin `09bec65` (NDK 28.2, API 24, 16 KB-aligned LOAD segments, 12 exports, stripped `.so` 4,117,216 B) + smoke on an arm64 emulator | 🚧 native ✅ locally; Unity **IL2CPP** player ✅ on an arm64 emulator (Unity 6000.3.19f1, API 36, 4 KB pages, APK arm64-v8a only, minSdk 25 / targetSdk 36), re-run on `b481dc9` with the `v0.1.0-preview.1` release `.so` (2026-12-16); no 16 KB-page device, no physical device — see [MOBILE.md](MOBILE.md). ✅ `native-mobile.yml` on `b481dc9` ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)): first build without the `0200` patch, ELF checks, all `LOAD` segments ≥ 16 KB aligned (static checks only). 🚧 local rebuild not re-run on `b481dc9` <!-- TODO(verify): 16 KB-page device; physical device --> <!-- TODO(verify): local Android rebuild on b481dc9 --> |
| iOS: static library (`__Internal`) + XCFramework at the previous pin `09bec65`; C smoke on the iOS Simulator (arm64) | 🚧 native ✅ locally; Unity **IL2CPP** player ✅ in the iOS Simulator (Unity 6000.3.19f1, iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1), re-run on `b481dc9` with the `v0.1.0-preview.1` release `ios-simulator-arm64` library (2026-12-16); no device run — see [MOBILE.md](MOBILE.md). ✅ `native-mobile.yml` on `b481dc9` ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)): device + simulator archives, `capi_smoke` in the iOS Simulator with the real model (`engine_create` 5039.5 ms, `analyze` 11.24 ms, 今日 → `^きょ!ー`). 🚧 local rebuild not re-run on `b481dc9` <!-- TODO(verify): device run --> <!-- TODO(verify): local iOS rebuild on b481dc9 --> |

## Phase 6 — WebGL

Design: approach A — pymecari's C ABI + all dependencies compiled into one wasm32 static archive
(`libmecari_capi_webgl.a`) linked into the Unity player, called by `MecariWebGLBackend` through
`[DllImport("__Internal")]`. Details: [WEBGL.md](WEBGL.md).

| Item | Status |
|---|---|
| Static archive built with upstream Emscripten 3.1.38 (for Unity 6000.0–6000.3, which bundle Emscripten 3.1.39-git; 19,214,148 B) and 4.0.19 (Unity 6000.5+, 19,392,198 B) | ✅ local (macOS arm64), previous pin `09bec65`. On `b481dc9`: 3.1.38 archive ✅ rebuilt locally (19,217,190 B, node smoke OK); ✅ 3.1.38 and 4.0.19 archives built and smoke-tested in CI ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)); 🚧 4.0.19 not rebuilt locally <!-- TODO(verify): local em4 archive (size, 16/16 compare_native.py) on b481dc9 --> |
| Archive linked into a node test with the real model: output byte-identical to the native library | ✅ 16/16 (4 models × 4 sentences), previous pin `09bec65`; one archive works with all 3 exception link modes. 🚧 16/16 not re-run on `b481dc9` |
| Unity WebGL player build linking the 3.1.38 archive (IL2CPP, no threads) | ✅ local on `b481dc9` (2026-12-16) and on the previous pin `09bec65`: Unity 6000.3.19f1 and 6000.0.87f1 (after three fixes: ICU `UCaseMap` rename, `await` continuations on the WebGL main thread, `MecariWebGLPluginSelector` keeping only the matching `em3` / `em4` archive) |
| `MecariWebGLBackend` in a browser, model from StreamingAssets | ✅ local on `b481dc9` (2026-12-16; em3 archive built on that pin): Unity 6000.0.87f1 and 6000.3.19f1 WebGL players in headless Chrome 159 on macOS, local server — backend `webgl`, `IsRealInference == true`, output identical to the golden data for the sentence tested ([WEBGL.md](WEBGL.md)) |
| Unity 6000.5+ (Emscripten 4.x, `em4` archive) | 🚧 not run <!-- TODO(verify): Unity 6000.5 WebGL build --> |
| Other browsers, real devices, Unity-side gzip / Brotli builds | 🚧 not run <!-- TODO(verify): other browsers / devices --> |
| In-browser model download (CORS, IndexedDB quotas) and other Core async paths with real async work | 🚧 not verified <!-- TODO(verify): model download on WebGL --> |
| CI `native-webgl.yml` | ✅ `b481dc9`, commit `ff728ea` ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)): em 3.1.38 and 4.0.19 archives, node smoke test, `UMecariUCaseMap` symbol check; previous pin `09bec65`: [run 49494350269](https://github.com/ayutaz/uMecari/actions/runs/49494350269) |
| CI `webgl.yml` (Unity WebGL build + Playwright) | 🚧 never run on GitHub |

## Phase 7 — Release and distribution

| Item | Status |
|---|---|
| Release workflow (`release.yml`): draft GitHub Release with `.tgz`, native zips (desktop from `native-build.yml`; `android-arm64`, `ios-arm64`, `ios-simulator-arm64` from `native-mobile.yml` via `workflow_call`), `SHA256SUMS`; install test in a fresh project with `testMode: all`, failing when `NativeBackendTests` are skipped or not run | ✅ GitHub Actions [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506) (tag `v0.1.0-preview.1`, pin `b481dc9`): every build / verify / package job green, draft release created; the install-test job was skipped (no Unity license secret configured) and the draft said so. The same install test was run locally with the release `.tgz` on 6000.0.87f1 and 6000.3.19f1 (EditMode 4/4, PlayMode 34/34, `NativeBackendTests` 4/4, 0 skipped) |
| Local dry run of the staged package (macOS universal + Android + iOS device/simulator plugins; 178 files, unique GUIDs) installed into fresh Unity 6000.3.19f1 projects via `file:`, `git+file://` (`upm` tag) and `.tgz` | ✅ local: 0 errors, real inference, package tests EditMode 4/4 + PlayMode 21/21 (before later test additions). Nothing published ([DISTRIBUTION.md](DISTRIBUTION.md)) |
| `upm` branch + `upm/vX.Y.Z` tags with binaries ([DISTRIBUTION.md](DISTRIBUTION.md)) | ✅ `upm/v0.1.0-preview.1` (2026-12-16, pushed by hand from the release run's `upm-package` artifact, identical to the `.tgz`; see DISTRIBUTION.md); Git URL install from GitHub tested on 6000.0.87f1 (EditMode 4/4, PlayMode 34/34, `NativeBackendTests` 4/4). The workflow's own `upm-branch` job has not pushed a release yet |
| First preview release `0.1.0-preview.1` | ✅ [published as a prerelease](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1) on 2026-12-16 (assets from [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) after the manual checks of [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) §2–§7 passed on `b481dc9`; `upm/v0.1.0-preview.1` published for Git URL installs |
| OpenUPM | ⏳ |
| Documentation (README, API, architecture, building, troubleshooting) | 🚧 |

---

## Known issues and open work

- **pymecari pin**: keep `native/upstream/PYMECARI` in sync with pymecari and bump it
  deliberately (own commit, rebuild every platform, regenerate golden data).
- **Staged platform patches**: patches pymecari does not carry yet (`native/mobile/patches/`,
  `native/webgl/patches/`) are applied on top of the pinned pymecari workspace and listed as
  proposals for pymecari in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). Delete each
  one when pymecari ships an equivalent. On `b481dc9` only the WebGL clang 17 patch (and the
  `-DUCaseMap=UMecariUCaseMap` flag) remain; the Android `0200` patch was deleted.
- **CI never run for Unity**: `unity-tests.yml`, `unity-build.yml`, `unity-il2cpp.yml` and `webgl.yml`
  are manual-only (the Unity Editor needs an activated license on any runner); push / PR run the
  license-free checks and the Unity-side checks follow docs/RELEASE_CHECKLIST.md before a release.
- **Native CI**: `native-build.yml` (all labels with the golden check, and `macos-universal`),
  `compatibility.yml`, `native-mobile.yml` and `native-webgl.yml` are green on GitHub on the current
  pin `b481dc9` (commit `ff728ea`; opt-in windows-arm64 on commit `6502d36`; run links in
  [CI_SETUP.md](CI_SETUP.md)). Linux and Windows are verified as library builds + C-level smoke
  tests + golden check only; no Unity Editor or player has run on Windows or Linux. The Windows DLLs
  from the previous pin `09bec65` gave wrong readings for some sentences (evaluation-order bug, 354/359
  identical); on `b481dc9` windows-x64 is 391/391 and windows-arm64 359/359 identical to
  `tests/golden` (see Phase 4).
- **Mobile**: Unity IL2CPP players ran in the iOS Simulator and on an Android arm64 emulator on
  `b481dc9` with the `v0.1.0-preview.1` release libraries (`native-mobile.yml` is green on `b481dc9`);
  no physical device run yet ([MOBILE.md](MOBILE.md)).
- **CLI compatibility** (`analyze_corpus` vs the official CLI) has to run on Linux, because the
  official CLI does not build on macOS (gloop fibers). Verified locally in Docker (Linux aarch64)
  on the previous pin, and on CI (Linux x86_64) on the previous pin ([run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027))
  and on `b481dc9` with the 391-sentence corpus ([run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)).
- **OpenJTalk full-context compatibility** of the phoneme / prosody output is not verified
  ([PHONEMES.md](PHONEMES.md)).
- **Unity 6000.0.x**: Editor tests, the macOS Mono player and the WebGL player ran on 6000.0.87f1;
  IL2CPP mobile / desktop players have not been run on 6000.0.
- **`tenji` model** is in the catalog but not verified with the native library.
- **macOS universal binary in CI**: the `lipo` job runs in `native-build.yml` and in the release
  workflow ("Verify macos-universal (lipo)" green in [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)); the universal dylib of the
  `v0.1.0-preview.1` release ran in Mono players on 6000.0.87f1 and 6000.3.19f1 (arm64 and Rosetta)
  and in the §7 install test ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)).
- **Code signing / notarization** of macOS binaries and attestations for release artifacts.
- **Android**: a Unity player run on a 16 KB-page device and on a physical device.
- **iOS**: a device run (device library with PluginImporter CPU `ARM64`; the simulator build is verified).
- **WebGL**: the Unity WebGL build ran in headless Chrome on Unity 6000.0.87f1 and 6000.3.19f1; other
  browsers, real devices, Unity 6000.5+ (em4), model download on WebGL and `webgl.yml` on GitHub are
  still open ([WEBGL.md](WEBGL.md)).
- **IL2CPP verification** on desktop players (macOS / Windows / Linux); mobile IL2CPP is verified only
  in the simulator / emulator.
- **OpenUPM** publication.
