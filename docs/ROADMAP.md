# Roadmap

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

<!-- TODO(verify): phase definitions from project plan -->

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

"🚧" means the code or workflow exists in the repository but has not been verified end to end
(for example, CI has not produced a green run yet). Only items backed by a real run are ✅.

Current version: `0.1.0-preview.1` (unreleased). See [CHANGELOG.md](../CHANGELOG.md).

Local verification below: 2026-12-15, macOS 26.2, Apple M4 Max (Mac16,6), Unity 6000.3.19f1,
pymecari-built library at the current pin (pymecari `09bec65`, google/mecari `8c688b8`), unless
stated otherwise. Unity 6000.0.87f1 was also run on the same Mac (Editor tests, macOS Mono player,
WebGL player); IL2CPP mobile / desktop players have not been run on 6000.0.

---

## Phase 0 — Native layer (reused from pymecari)

uMecari reuses [pymecari](https://github.com/ayutaz/pymecari)'s native layer; it does not
re-implement inference. The earlier uMecari-only proof of concept (a C ABI over the upstream web
demo engine with its own overlay build and patches) has been **replaced** by this.

| Item | Status |
|---|---|
| C ABI v1 (`native/include/mecari_capi/mecari_capi.h`, shared with pymecari) | ✅ (header shared with pymecari) |
| Native library built from pymecari @ `09bec65` (pin: `native/upstream/PYMECARI`; pymecari pins google/mecari `8c688b8`) via `scripts/build_native.sh` → pymecari `scripts/build_native.py` — same binary / ABI as pymecari's wheels | ✅ macOS (local) |
| Pin bump `e5747941` → `09bec65` (Windows DLL exports via `.def` + static MSVC runtime, absolute clang on manylinux, old-kernel-header patch for the CLI; C ABI header identical) | ✅ macOS arm64 / x86_64 rebuilt with identical results; golden data byte-identical; iOS / Android rebuilt and smoke-tested |
| Staged platform patches on top of the pinned pymecari workspace (Android Bionic gloop, WebGL clang < 18), proposed upstream in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md) | ✅ local builds (see that file) |
| `mecari_build_info` version string | 🚧 reports `pymecari_native_version: 0.0.0+unknown` (pymecari limitation; requested upstream) |
| macOS arm64: build (5,208,248 B, 12 exports, minimum macOS 11.0), smoke (`scripts/smoke_native.sh` → `scripts/compat/smoke.py`) | ✅ local |
| macOS x86_64: build (5,413,984 B) + smoke under Rosetta; universal dylib via `lipo` (10,631,352 B) installed in `Runtime/Plugins/macOS` | ✅ local |
| `mecari_engine_analyze_corpus` (official CLI output formats) vs the official CLI (`scripts/compat/compare.py`, corpus `tests/golden/test_sentences.tsv`, all 4 models) | ✅ local, Linux aarch64 in a manylinux_2_28 Docker container on the Mac: 379 compared, 14 skipped by design (newline / empty); pron, accent nucleus, phrase boundary, normalized text 379/379; tokenization 379/379 with 2 tolerated normalization-expanded merges (`㈱`), exact tokenization 377/379. ✅ `compatibility.yml` on GitHub (Linux x86_64, manylinux_2_28, pin `09bec65`, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)): same numbers for all 4 models, 0 differences |
| `semiotic_type` in results | ✅ filled in the regenerated golden data (e.g. `INTEGER`) |
| Golden data (`tests/golden/`) regenerated with the pymecari-built library | ✅ macOS arm64, 4 models × 359 sentences; byte-identical between the previous pin and `09bec65` |

## Phase 1 — Core C# API

| Item | Status |
|---|---|
| `UMecari.Core` assembly (no Unity dependency, C# 9, `#nullable enable`), compiled by `tests/dotnet` | ✅ |
| P/Invoke layer (`NativeMethods`, `MecariEngineSafeHandle`, `NativeBackend`), ABI check, actionable load errors | ✅ .NET 8 + Unity Mono, macOS arm64; IL2CPP ✅ in the iOS Simulator and on an Android arm64 emulator (desktop IL2CPP not run) |
| IL2CPP-safe JSON reader + ABI v1 parser → `MecariAnalysisResult`, accent phrase builder | ✅ against the golden data on .NET 8; under IL2CPP via the iOS Simulator / Android emulator player smoke tests (desktop IL2CPP not run) |
| UTF-8 byte ↔ UTF-16 offsets (`Utf8Offsets`), `MecariKana` | ✅ .NET tests |
| `MecariAnalyzer` (sync, async, batch with bounded concurrency), `MecariRuntime` | ✅ .NET tests with the real library (macOS arm64) |
| Backend abstraction (`IMecariBackend`, `MecariBackends`), test-only `MockBackend` | 🚧 |
| Phonemes / prosody for TTS front-ends (`UMecari.Phonemes`, see [PHONEMES.md](PHONEMES.md)) | ✅ parity with pymecari's Python conversion on 1443 cases (pymecari unit data 4 + golden 359 × 4: tokens, offsets, pron parts, accent phrases, nucleus, pitch, phonemes, prosody symbols, mora prosody), .NET, macOS arm64. Documented deviations (unknown accent → `null`, extra kana, marks of silent moras) are proposed upstream. OpenJTalk full-context label compatibility is **not** verified |
| .NET tests incl. native-backed tests against golden data (`dotnet-tests.yml`) | ✅ local macOS arm64 (net8.0) with real library + models: 1980 tests, 1978 passed, 2 skipped (opt-in real download test; missing-library test skipped when `UMECARI_NATIVE_LIB` is set), 0 failed. ✅ GitHub Actions ".NET Tests" all green on commit `6f04201` ([run 49497091090](https://github.com/ayutaz/uMecari/actions/runs/49497091090)): `dotnet format`, AOT analyzers, `Test (ubuntu-24.04)` (1981 tests, 1934 passed, 47 skipped, 0 failed) and **Native-backed tests (linux-x86_64)** against the CI-built linux-x86_64 library with real models (1981 tests, 1979 passed, 2 skipped, 0 failed). 🚧 Windows / macOS matrix (`main` / manual) not run <!-- TODO(verify): dotnet-tests on windows / macos runners --> |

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
| Unity EditMode / PlayMode tests | ✅ local: Unity 6000.3.19f1 Editor, macOS arm64, Mono — EditMode 4/4, PlayMode 34/34 (incl. native inference), 0 skipped |
| Unity 6000.0.x | ✅ local: Unity 6000.0.87f1 Editor, macOS arm64, Mono (test-framework 1.6.0) — compile 0 errors / 0 warnings, EditMode 4/4, PlayMode 34/34 (incl. native inference), 0 skipped; macOS standalone Mono player (OSXUniversal) real inference on arm64 and x86_64 (Rosetta); WebGL player in headless Chrome (Phase 6). IL2CPP mobile / desktop players not run on 6000.0 |
| Unity tests on CI (`unity-tests.yml`) | 🚧 not run — the Unity workflows fail on purpose until the maintainers configure `UNITY_EMAIL`, `UNITY_PASSWORD` and `UNITY_LICENSE` or `UNITY_SERIAL` ([CI_SETUP.md](CI_SETUP.md)) <!-- TODO(verify): unity-tests CI run URL --> |

## Phase 4 — Desktop native builds + CI

| Item | Status |
|---|---|
| CI native build + verification (`native-build.yml`): macOS arm64 / x86_64, Linux x86_64 / aarch64 (manylinux_2_28), Windows x64 (clang-cl), Windows arm64 (opt-in) | ✅ pin `09bec65`, GitHub-hosted runners, 2026-12-15: Build + Verify (12 exports, dependencies, real-model smoke) green for Linux x86_64 / aarch64, Windows x64 and macOS x86_64 in [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980); macOS arm64 Verify and `macos-universal` in [run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974); Windows arm64 (opt-in) in [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593). Linux libraries also export `__start_pb_defaults` / `__stop_pb_defaults` (lld section symbols), tolerated with a warning until the pin bump with pymecari's accepted fix |
| Linux aarch64: build in a `manylinux_2_28_aarch64` Docker container on the Mac (clang 22.1.8 + gcc-toolset-15 libstdc++, `--config pymecari_static_cxx`) | ✅ local at the previous pin `e5747941`: `libmecari_capi.so` 5,990,992 B, max GLIBC 2.27, GLIBCXX 3.4.21, CXXABI 1.3.11, 12 exports, smoke OK; official CLI built too. At `09bec65` ✅ built and verified by CI instead ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980): 5,990,992 B, max GLIBC 2.27, GLIBCXX 3.4.21, smoke OK); not rebuilt locally |
| Linux x86_64, Windows x64, Windows arm64 builds | ✅ CI, pin `09bec65` (not built locally): linux-x86_64 `libmecari_capi.so` 5,818,264 B, max GLIBC 2.27, GLIBCXX 3.4.21; windows-x64 `mecari_capi.dll` 4,760,576 B, deps KERNEL32 / ADVAPI32 / dbghelp (static CRT) — both [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980); windows-arm64 4,412,416 B, deps KERNEL32 / dbghelp ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)). 12 exports and real-model smoke OK on each |
| macOS standalone player (OSXPlayer, Mono, 6000.3.19f1) smoke: `UMECARI_SMOKE_OK`, native backend, real inference | ✅ local |
| Mono player builds + headless Linux player run (`unity-build.yml`) | 🚧 not run on CI (license secrets) <!-- TODO(verify): unity-build CI run URL --> |
| Compatibility with the official CLI on Linux (`compatibility.yml`) | ✅ local (Linux aarch64 Docker, see Phase 0); ✅ CI (Linux x86_64, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)) |
| Benchmarks (`benchmark.yml`, [BENCHMARKS.md](BENCHMARKS.md)) | ✅ local results measured on the Mac above with the pymecari-built library (`benchmarks/results/*20261215*`); 🚧 `benchmark.yml` not run on CI |
| macOS universal binary (`lipo`) | ✅ local; ✅ `macos-universal` job in `native-build.yml` ([run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974): 10,599,928 B, smoke OK) |
| Windows / Linux players | 🚧 not run <!-- TODO(verify): Windows / Linux player smoke --> |

## Phase 5 — IL2CPP and mobile

| Item | Status |
|---|---|
| IL2CPP standalone players (Linux / Windows / macOS), stripping (`link.xml`) (`unity-il2cpp.yml`) | 🚧 not run (Mac IL2CPP module not installed on the dev Mac; CI not run) <!-- TODO(verify): IL2CPP desktop player results per platform --> |
| Android arm64-v8a: native build at `09bec65` (NDK 28.2, API 24, 16 KB-aligned LOAD segments, 12 exports, stripped `.so` 4,117,216 B) + smoke on an arm64 emulator | 🚧 native ✅ locally; Unity **IL2CPP** player ✅ on an arm64 emulator (Unity 6000.3.19f1, API 36, 4 KB pages, APK arm64-v8a only 19,095,589 B, minSdk 25 / targetSdk 36); no 16 KB-page device, no physical device — see [MOBILE.md](MOBILE.md) <!-- TODO(verify): native-mobile.yml CI run; 16 KB-page device; physical device --> |
| iOS: static library (`__Internal`) + XCFramework at `09bec65`; C smoke on the iOS Simulator (arm64) | 🚧 native ✅ locally; Unity **IL2CPP** player ✅ in the iOS Simulator (Unity 6000.3.19f1, iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1); no device run — see [MOBILE.md](MOBILE.md) <!-- TODO(verify): native-mobile.yml CI run; device run --> |

## Phase 6 — WebGL

Design: approach A — pymecari's C ABI + all dependencies compiled into one wasm32 static archive
(`libmecari_capi_webgl.a`) linked into the Unity player, called by `MecariWebGLBackend` through
`[DllImport("__Internal")]`. Details: [WEBGL.md](WEBGL.md).

| Item | Status |
|---|---|
| Static archive built with upstream Emscripten 3.1.38 (for Unity 6000.0–6000.3, which bundle Emscripten 3.1.39-git; 19,214,148 B) and 4.0.19 (Unity 6000.5+, 19,392,198 B) | ✅ local (macOS arm64) |
| Archive linked into a node test with the real model: output byte-identical to the native library | ✅ 16/16 (4 models × 4 sentences); one archive works with all 3 exception link modes |
| Unity WebGL player build linking the 3.1.38 archive (IL2CPP, no threads) | ✅ local: Unity 6000.3.19f1 and 6000.0.87f1 (after three fixes: ICU `UCaseMap` rename, `await` continuations on the WebGL main thread, `MecariWebGLPluginSelector` keeping only the matching `em3` / `em4` archive) |
| `MecariWebGLBackend` in a browser, model from StreamingAssets | ✅ local: headless Chrome 159 on macOS, local server — backend `webgl`, `IsRealInference == true`, output identical to the golden data for the sentence tested |
| Unity 6000.5+ (Emscripten 4.x, `em4` archive) | 🚧 not run <!-- TODO(verify): Unity 6000.5 WebGL build --> |
| Other browsers, real devices, Unity-side gzip / Brotli builds | 🚧 not run <!-- TODO(verify): other browsers / devices --> |
| In-browser model download (CORS, IndexedDB quotas) and other Core async paths with real async work | 🚧 not verified <!-- TODO(verify): model download on WebGL --> |
| CI `native-webgl.yml` | 🚧 not run |
| CI `webgl.yml` (Unity WebGL build + Playwright) | 🚧 never run on GitHub |

## Phase 7 — Release and distribution

| Item | Status |
|---|---|
| Release workflow (`release.yml`): draft GitHub Release with `.tgz`, native zips (desktop from `native-build.yml`; `android-arm64`, `ios-arm64`, `ios-simulator-arm64` from `native-mobile.yml` via `workflow_call`), `SHA256SUMS`; install test in a fresh project with `testMode: all`, failing when `NativeBackendTests` are skipped or not run | 🚧 not run on GitHub yet <!-- TODO(verify): release.yml run --> |
| Local dry run of the staged package (macOS universal + Android + iOS device/simulator plugins; 178 files, unique GUIDs) installed into fresh Unity 6000.3.19f1 projects via `file:`, `git+file://` (`upm` tag) and `.tgz` | ✅ local: 0 errors, real inference, package tests EditMode 4/4 + PlayMode 21/21 (before later test additions). Nothing published ([DISTRIBUTION.md](DISTRIBUTION.md)) |
| `upm` branch + `upm/vX.Y.Z` tags with binaries ([DISTRIBUTION.md](DISTRIBUTION.md)) | ⏳ |
| First preview release `0.1.0-preview.1` (no release or tag exists yet) | ⏳ |
| OpenUPM | ⏳ |
| Documentation (README, API, architecture, building, troubleshooting) | 🚧 |

---

## Known issues and open work

- **pymecari pin**: keep `native/upstream/PYMECARI` in sync with pymecari and bump it
  deliberately (own commit, rebuild every platform, regenerate golden data).
- **Staged platform patches**: patches pymecari does not carry yet (`native/mobile/patches/`,
  `native/webgl/patches/`) are applied on top of the pinned pymecari workspace and listed as
  proposals for pymecari in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). Delete each
  one when pymecari ships an equivalent.
- **CI never run for Unity**: `unity-tests.yml`, `unity-build.yml`, `unity-il2cpp.yml` and `webgl.yml`
  are manual-only (the Unity Editor needs an activated license on any runner); push / PR run the
  license-free checks and the Unity-side checks follow docs/RELEASE_CHECKLIST.md before a release.
- **Native CI**: `native-build.yml` (all labels incl. opt-in windows-arm64, and `macos-universal`),
  `compatibility.yml`, `native-mobile.yml` and `native-webgl.yml` are green on GitHub on pin
  `09bec65` (run links in [CI_SETUP.md](CI_SETUP.md)). Linux and Windows are verified as library
  builds + C-level smoke tests only; no Unity Editor or player has run on Windows or Linux. The Linux
  libraries export two extra lld section symbols (`__start_pb_defaults` / `__stop_pb_defaults`)
  until the pin bump that brings pymecari's accepted fix.
- **Version string**: `mecari_build_info` reports `pymecari_native_version: 0.0.0+unknown`
  (requested from pymecari).
- **Mobile**: Unity IL2CPP players ran in the iOS Simulator and on an Android arm64 emulator; no physical
  device run yet ([MOBILE.md](MOBILE.md)).
- **CLI compatibility** (`analyze_corpus` vs the official CLI) has to run on Linux, because the
  official CLI does not build on macOS (gloop fibers). Verified locally in Docker (Linux aarch64)
  and on CI (Linux x86_64, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)).
- **OpenJTalk full-context compatibility** of the phoneme / prosody output is not verified
  ([PHONEMES.md](PHONEMES.md)).
- **Unity 6000.0.x**: Editor tests, the macOS Mono player and the WebGL player ran on 6000.0.87f1;
  IL2CPP mobile / desktop players have not been run on 6000.0.
- **`tenji` model** is in the catalog but not verified with the native library.
- **macOS universal binary in CI**: built and installed locally; the `lipo` job in CI and the
  `release.yml` staging have not run on GitHub yet (a local dry run of the staged package passed,
  see [DISTRIBUTION.md](DISTRIBUTION.md#platforms-in-a-release)).
- **Code signing / notarization** of macOS binaries and attestations for release artifacts.
- **Android**: a Unity player run on a 16 KB-page device and on a physical device.
- **iOS**: a device run (device library with PluginImporter CPU `ARM64`; the simulator build is verified).
- **WebGL**: the Unity WebGL build ran in headless Chrome on Unity 6000.0.87f1 and 6000.3.19f1; other
  browsers, real devices, Unity 6000.5+ (em4), model download on WebGL and `webgl.yml` on GitHub are
  still open ([WEBGL.md](WEBGL.md)).
- **IL2CPP verification** on desktop players (macOS / Windows / Linux); mobile IL2CPP is verified only
  in the simulator / emulator.
- **OpenUPM** publication.
