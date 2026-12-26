# Roadmap

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

Where uMecari stands and what comes next. Each phase lists its parts with a one-line status; the
runs, environments and numbers behind each ✅ are in [STATUS.md](STATUS.md).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned.
🚧 means the code or workflow exists but has not been verified end to end. Only items backed by a
real run are ✅.

**Published version:** `0.1.0-preview.2` —
[published as a pre-release](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2) on
2026-12-16; Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2`. Native library:
pymecari `b481dc9` (google/mecari `8c688b8`). See [CHANGELOG.md](../CHANGELOG.md).

<!-- TODO(verify): phase definitions from project plan -->

**Contents:** [Phase 0](#phase-0--native-layer-reused-from-pymecari) ·
[Phase 1](#phase-1--core-c-api) · [Phase 2](#phase-2--model-management) ·
[Phase 3](#phase-3--unity-integration) · [Phase 4](#phase-4--desktop-native-builds--ci) ·
[Phase 5](#phase-5--il2cpp-and-mobile) · [Phase 6](#phase-6--webgl) ·
[Phase 7](#phase-7--release-and-distribution) · [Known issues and open work](#known-issues-and-open-work)

---

## Three release milestones

The source manifest targets 0.1.0. The release is pending.
See [desktop acceptance](AUTHORING_ACCEPTANCE.md) for the latest Windows checks and remaining native host work.
The phases below document individual subsystems. Development follows three release milestones.

| Target | Outcome | Acceptance |
|---|---|---|
| 0.1.0 | Desktop stability and fixed dialogue | [Desktop and authoring checks](AUTHORING_ACCEPTANCE.md) including translation, grade filters and an SDK-free Player |
| 0.2.0 | Native upgrade, constrained analysis, Japanese braille and dynamic speech | A single verified native pin across desktop, mobile and WebGL. Verify all four braille paths and optional speech on target Players. |
| 1.0.0 | Stable API and distribution | Verify upgrades, rollback, performance and redistribution. Run all four user journeys on the final artifacts before publication. |

## Phase 0 — Native layer (reused from pymecari)

uMecari reuses [pymecari](https://github.com/ayutaz/pymecari)'s native layer; it does not
re-implement inference. (An earlier uMecari-only proof of concept was replaced by this.)

| Item | Status |
|---|---|
| C ABI v1 (`native/include/mecari_capi/mecari_capi.h`, a copy of pymecari's header) | ✅ |
| Library built from the pinned pymecari (`native/upstream/PYMECARI`) by `scripts/build_native.sh` — same binary / ABI as pymecari's wheels | ✅ every desktop label in CI; macOS also locally |
| Pin bump `09bec65` → `b481dc9` (C ABI unchanged; Android, build-info, phoneme, Linux export and Windows fixes — [BUILDING.md](BUILDING.md#current-pin-and-why-it-moved)) | ✅ rebuilt and re-verified; 🚧 Android / iOS not rebuilt locally <!-- TODO(verify): local Android / iOS rebuild + emulator / simulator smoke on b481dc9 --> |
| Staged platform patches ([UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)) | ✅ only the WebGL clang < 18 patch remains; the Android patch moved into pymecari |
| `mecari_build_info` version string | ✅ `0.1.dev1+gb481dc9` (was `0.0.0+unknown`) |
| `semiotic_type` in results | ✅ filled (e.g. `INTEGER`) |
| Golden data (`tests/golden/`, 4 models × 391 sentences) from the real library | ✅ macOS arm64; `mcorpus` output identical to pymecari's `tests/data/golden` |
| Golden check in CI (`check_golden.py`, every Native Build verify job) | ✅ 391/391 on every desktop label |
| `mecari_engine_analyze_corpus` vs the official CLI (`compatibility.yml`, Linux) | ✅ 4 models, 0 differences |

## Phase 1 — Core C# API

| Item | Status |
|---|---|
| `UMecari.Core` (no Unity dependency, C# 9, `#nullable enable`), compiled by `tests/dotnet` | ✅ |
| P/Invoke layer (`NativeMethods`, `MecariEngineSafeHandle`, `NativeBackend`), ABI check, actionable load errors | ✅ .NET 8, Unity Mono; IL2CPP in macOS players, the iOS Simulator and the Android emulator (Windows and Linux IL2CPP player checks recorded in STATUS) |
| IL2CPP-safe JSON reader + ABI v1 parser, accent phrase builder | ✅ against the golden data |
| UTF-8 ↔ UTF-16 offsets (`Utf8Offsets`), `MecariKana` | ✅ .NET tests |
| `MecariAnalyzer` (sync, async, batch with bounded concurrency), `MecariRuntime` | ✅ .NET tests with the real library |
| Backend abstraction (`IMecariBackend`, `MecariBackends`), test-only `MockBackend` | 🚧 |
| Phonemes / prosody for TTS front-ends ([PHONEMES.md](PHONEMES.md)) | ✅ parity with pymecari `b481dc9`'s Python conversion (1584 cases). OpenJTalk full-context label compatibility is **not** verified |
| .NET tests incl. native-backed tests (`dotnet-tests.yml`) | ✅ local and Linux CI; 🚧 Windows / macOS runner matrix not run <!-- TODO(verify): dotnet-tests on windows / macos runners --> |

## Phase 2 — Model management

| Item | Status |
|---|---|
| Model catalog for release `models-20261212` (5 models, sizes, SHA256) | ✅ SHA256 of the 4 required models match the official release |
| Download with SHA256 verification, retries, resume, cache, locking, offline mode (`MecariModelManager`) | 🚧 |
| Loading from file, bytes, stream, StreamingAssets | 🚧 |
| `tenji` model | ✅ optional reading smoke on Windows and WSL Players. See [coverage](design/UPSTREAM_COVERAGE.md) for the separate braille operations. |

Details: [MODELS.md](MODELS.md).

## Phase 3 — Unity integration

| Item | Status |
|---|---|
| Bootstrap (`persistentDataPath` cache, `UnityWebRequest` downloader), main-thread dispatcher | 🚧 |
| Lifecycle: dispose native engines on domain reload, Play Mode exit, quit | 🚧 |
| StreamingAssets loading (incl. Android `jar:file://`) | 🚧 |
| Editor windows: **Tools > uMecari > Analyzer**, **Model Manager**, **Native Status** | 🚧 |
| Samples: Basic Analysis, Batch Analysis, Furigana Demo, Pitch Accent Viewer, Offline Demo | 🚧 compile without errors or warnings on 6000.0.87f1 and 6000.3.19f1; not run |
| Unity EditMode / PlayMode tests (real models) | ✅ macOS: 6000.0.87f1 4/4 and 34/34 (release); 6000.3.19f1 and 6000.5.11f1 11/11 and 34/34 (develop, incl. `MecariWebGLPluginSelectorTests`) |
| Unity 6000.5 | ✅ 6000.5.11f1: import with 0 `error CS` and 0 API Updater changes, Editor tests, macOS Mono / IL2CPP players, WebGL (em4); 🚧 mobile players; 6000.6+ not run |
| Unity tests on CI (`unity-tests.yml`) | 🚧 not run — manual-only, needs the Unity license secrets ([CI_SETUP.md](CI_SETUP.md)) <!-- TODO(verify): unity-tests CI run URL --> |

## Phase 4 — Desktop native builds + CI

| Item | Status |
|---|---|
| `native-build.yml`: macOS arm64 / x86_64 / universal, Linux x86_64 / aarch64 (manylinux_2_28), Windows x64 (clang-cl), Windows arm64 (opt-in) | ✅ every label: 12 exports, dependency check, real-model smoke, golden check |
| Windows reading bug of the previous pin (clang-cl evaluation order) | ✅ fixed in pymecari `b481dc9` ([BUILDING.md § 3.2](BUILDING.md#32-windows)) |
| macOS standalone player, Mono | ✅ 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1, arm64 and x86_64 (Rosetta) |
| Windows / Linux Editors and players | ✅ players: 6000.3.19f1 Windows x64 Mono, Linux x86_64 Mono / IL2CPP, built on macOS, run on GitHub-hosted runners (`player-run.yml`); Windows x64 Editor 6000.3.19f1 verified locally, Linux Editor pending |
| Mono player builds + headless Linux player (`unity-build.yml`) | 🚧 not run on CI (license secrets) <!-- TODO(verify): unity-build CI run URL --> |
| Compatibility with the official CLI (`compatibility.yml`) | ✅ Linux x86_64 CI |
| Benchmarks ([BENCHMARKS.md](BENCHMARKS.md)) | ✅ formal local run on `b481dc9` (macOS arm64, .NET, 391 sentences); 🚧 Unity players indicative only; `benchmark.yml` not run on CI |

## Phase 5 — IL2CPP and mobile

| Item | Status |
|---|---|
| IL2CPP standalone players (macOS / Windows / Linux), stripping (`unity-il2cpp.yml`) | ✅ macOS (6000.3.19f1, 6000.5.11f1; arm64 and x86_64 under Rosetta); ✅ Linux x86_64 (6000.3.19f1, built on macOS, run on a GitHub-hosted runner); ✅ Windows x64 6000.3.19f1 local smoke. Hosted Unity jobs remain separate |
| Android arm64-v8a: native build (NDK, 16 KB-aligned `LOAD` segments) | ✅ CI |
| Android: Unity IL2CPP player | ✅ arm64 emulator (6000.3.19f1, API 36, 4 KB pages); 🚧 16 KB-page device, physical device <!-- TODO(verify): 16 KB-page device; physical device --> |
| iOS: static library (`__Internal`) + XCFramework, C smoke in the Simulator | ✅ CI |
| iOS: Unity IL2CPP player | ✅ iOS Simulator (6000.3.19f1); 🚧 device run <!-- TODO(verify): device run --> |
| IL2CPP mobile players on 6000.0 | 🚧 not run |

Steps: [MOBILE.md](MOBILE.md).

## Phase 6 — WebGL

Design: pymecari's C ABI and all dependencies compiled into one wasm32 static archive
(`libmecari_capi_webgl.a`), linked into the Unity player and called by `MecariWebGLBackend` through
`[DllImport("__Internal")]`. Details: [WEBGL.md](WEBGL.md).

| Item | Status |
|---|---|
| Archives for Emscripten 3.1.38 (Unity 6000.0–6000.4) and 4.0.19 (6000.5+) | ✅ CI; 3.1.38 also local |
| Node test with the real model, byte-identical to the native library (16/16) | ✅ on the previous pin `09bec65`; 🚧 not re-run on `b481dc9` <!-- TODO(verify): local em4 archive (size, 16/16 compare_native.py) on b481dc9 --> |
| Unity WebGL player (IL2CPP, no threads) with the 3.1.38 archive, model from StreamingAssets, headless Chrome | ✅ 6000.0.87f1 and 6000.3.19f1 |
| Unity 6000.5+ (Emscripten 4.x, `em4` archive) | ✅ 6000.5.11f1 (Emscripten 4.0.20-git), *WebAssembly 2023* on and off, headless Chromium; 🚧 6000.6+ <!-- TODO(verify): Unity 6000.6+ WebGL build --> |
| Both archives in the package, `MecariWebGLPluginSelector` keeps one | ✅ embedded package on 6000.3.19f1 (em3) and 6000.5.11f1 (em4); from the installed `0.1.0-preview.2` `.tgz` on 6000.0.87f1 / 6000.3.19f1 (em3) and 6000.5.11f1 (em4) |
| Other browsers, real devices, Unity-side gzip / Brotli builds | 🚧 not run <!-- TODO(verify): other browsers / devices --> |
| In-browser model download (CORS, IndexedDB quotas) | 🚧 not verified <!-- TODO(verify): model download on WebGL --> |
| CI `native-webgl.yml` (archives, node smoke, symbol check) | ✅ |
| CI `webgl.yml` (Unity WebGL build + Playwright) | 🚧 never run on GitHub |

## Phase 7 — Release and distribution

| Item | Status |
|---|---|
| Release workflow (`release.yml`): `.tgz`, native zips, `SHA256SUMS`, license-free package check, draft release | ✅ [run 49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340) (`v0.1.0-preview.2`, with the WebGL archives) and [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506) (`v0.1.0-preview.1`); their Unity install tests were skipped (no license secret) and run locally instead |
| `upm` branch + `upm/vX.Y.Z` tags with binaries | ✅ `upm/v0.1.0-preview.2` by `upm-publish.yml` from the published release, without rebuilding ([run 49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586)); `upm/v0.1.0-preview.1` pushed by hand ([DISTRIBUTION.md](DISTRIBUTION.md)). 🚧 The `upm-branch` job of `release.yml` has not pushed a release |
| First preview release `0.1.0-preview.1` | ✅ published as a pre-release on 2026-12-16 after [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) §2–§7 passed |
| Install from Git URL / `.tgz` into a fresh project | ✅ `0.1.0-preview.2`: Git URL and `.tgz` on 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1 (macOS), WebGL built from the `.tgz` |
| OpenUPM | ⏳ |
| Documentation (README, API, architecture, building, troubleshooting) | 🚧 |

---

## Known issues and open work

**Not verified yet**

- Linux desktop Editor and native Linux and macOS host acceptance. Repeat all direct Player runs on the final release artifacts.
- **Repeat IL2CPP desktop players** on Windows / Linux for the release candidate and run IL2CPP mobile players on 6000.0 and 6000.5.
- **Devices:** physical iOS / Android devices, a 16 KB-page Android device.
- **WebGL:** browsers other than headless Chrome / Chromium, real devices, Unity 6000.4 and 6000.6+, a
  build from the Git URL package (the `.tgz` form ran), model download on WebGL, `webgl.yml` on GitHub.
- **Unity workflows on GitHub** (`unity-tests.yml`, `unity-build.yml`, `unity-il2cpp.yml`,
  `webgl.yml`): manual-only and they need the Unity license secrets; the Unity-side checks follow
  [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) before a release.
- Local Android / iOS rebuilds and the local em4 archive on `b481dc9`.
- Unity player benchmarks under the formal protocol (today's player numbers are indicative).
- **OpenJTalk full-context compatibility** of the phoneme / prosody output ([PHONEMES.md](PHONEMES.md)).
- Repeat **`tenji`** reading on every target with the release binaries.

**Planned / maintenance**

- Bump the **pymecari pin** deliberately (own commit, rebuild every platform, regenerate golden data).
- Delete each **staged platform patch** when pymecari ships an equivalent
  ([UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)); only the WebGL clang 17 patch and the
  `-DUCaseMap=UMecariUCaseMap` flag remain.
- **Code signing / notarization** of macOS binaries and attestations for release artifacts.
- **OpenUPM** publication.

## Development milestones

Track acceptance separately for desktop stabilization, native API migration, Scenario, Localization and grade rules, runtime integrations and release audit. See [current evidence](VALIDATION.md) and [native coverage](design/UPSTREAM_COVERAGE.md).

The Windows development workflow now includes a separate project dictionary, purpose-specific TSV exports, bounded generation and a restart test after removing Localization. See [the measured update gaps](VALIDATION.md#editor-cancellation-and-recovery) before assessing the 10,000-record workload. Interactive responsiveness and full multi-platform acceptance remain open.
