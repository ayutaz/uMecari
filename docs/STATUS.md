# Verification status

**0.1.0 development build** · [Scope, measurements and open release checks](AUTHORING_ACCEPTANCE.md#candidate-regression-tests). The current public release is still preview.2.

**2026-12-26** · [Desktop and authoring acceptance follow-up](AUTHORING_ACCEPTANCE.md#follow-up-on-2026-12-26).

**2026-12-25** · [Windows Editor and Player checks, native comparisons and remaining release gates](VALIDATION.md). The tables below retain the original run dates.

What has been run, where, and with which native library. The README shows only the summary; this page
keeps the evidence.

- **Previous snapshot:** 2026-12-16 · **native pin:** pymecari `b481dc9` (which pins google/mecari `8c688b8`; see
  `native/upstream/PYMECARI`). The C ABI header is unchanged from the previous pin `09bec65`.
- **Legend:** ✅ Verified · 🚧 In progress · ❌ Not supported · ⏳ Planned
- **Where:** "local" = the maintainer's machine, macOS 26.2 (Apple M4 Max). "GHA" = GitHub Actions on
  GitHub-hosted runners (a run is linked). "golden" = output byte-identical to `tests/golden` (`prons_pitch`).
- Items marked **(b481dc9)** were run on the current pin. Anything else says which earlier pin it ran on
  (mostly `09bec65`) and has not been repeated on `b481dc9`.

Contents: [Summary](#summary) · [Native library](#native-library) · [Correctness](#correctness) ·
[Tests and Unity Editor](#tests-and-unity-editor) · [Players](#players) ·
[Package installation](#package-installation) · [CI](#ci) · [Not verified yet](#not-verified-yet) ·
[History](#history)

## Summary

| Platform | Native library build | Native smoke / real inference | Unity Editor | Player (Mono) | Player (IL2CPP) |
|---|---|---|---|---|---|
| macOS arm64 | ✅ local, GHA (`b481dc9`) | ✅ smoke + golden 4 × 391 (local) / 391 (GHA) (`b481dc9`) | ✅ 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 (`b481dc9`) | ✅ 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 (`b481dc9`) | ✅ 6000.3.19f1, 6000.5.11f1 (`b481dc9`) |
| macOS x86_64 / universal | ✅ local, GHA (`b481dc9`) | ✅ golden (`b481dc9`: 4 × 391 locally, x86_64 under Rosetta; 391/391 in GHA) | 🚧 | ✅ 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 universal player, x86_64 under Rosetta (`b481dc9`) | ✅ 6000.3.19f1, 6000.5.11f1 universal player, x86_64 under Rosetta (`b481dc9`) |
| Linux aarch64 | ✅ GHA (`b481dc9`); local Docker (`e574794`) | ✅ smoke + golden 391/391 (GHA, `b481dc9`); CLI comparison (local, `e574794`) | ⏳ | ⏳ | ⏳ |
| Linux x86_64 | ✅ GHA (`b481dc9`) | ✅ smoke + golden 391/391, .NET tests, CLI comparison 411/411 (GHA, `b481dc9`) | 🚧 | ✅ 6000.3.19f1 player (built on macOS) run on `ubuntu-24.04` under `xvfb-run` (GHA, `b481dc9`) | ✅ 6000.3.19f1 player (built on macOS) run on `ubuntu-24.04` under `xvfb-run` (GHA, `b481dc9`) |
| Windows x64 | ✅ GHA (`b481dc9`, clang-cl) | ✅ smoke + golden 391/391 (GHA, `b481dc9`; was 354/359 on `09bec65`, evaluation-order bug, fixed — see [History](#history)) | ✅ 6000.3.19f1, local tarball and Git consumers | ✅ 6000.3.19f1 hosted and local | ✅ 6000.3.19f1 local Win64 development demo, preview DLL |
| Windows arm64 | ✅ GHA (`b481dc9`, opt-in) | ✅ smoke + golden 359/359 (GHA, `b481dc9`, corpus of 359 at that commit) | ⏳ | ⏳ | ⏳ |
| Android arm64-v8a | ✅ GHA (`b481dc9`, static ELF / 16 KB checks); local (earlier pins) | ✅ emulator (earlier pins); IL2CPP player on the emulator (`b481dc9`) | – | 🚧 | ✅ emulator (API 36, 4 KB pages; `b481dc9`) |
| iOS (static library) | ✅ GHA (`b481dc9`); local (earlier pins) | ✅ Simulator (GHA `b481dc9`; local earlier pins) | – | – | ✅ Simulator (iOS 26.0; `b481dc9`) |
| WebGL (static wasm archive) | ✅ local (emsdk 3.1.38) and GHA (3.1.38 + 4.0.19) on `b481dc9` | ✅ node (smoke on `b481dc9`; 16/16 comparison on `09bec65`); ✅ headless Chrome 159 (macOS, `b481dc9`) | – | – | ✅ 6000.0.87f1, 6000.3.19f1 (em3) and 6000.5.11f1 (em4) in headless Chrome / Chromium (`b481dc9`); 🚧 other browsers, devices |

IL2CPP outside WebGL is verified in the macOS standalone players (6000.3.19f1, 6000.5.11f1) and the two mobile
runs (iOS Simulator, Android emulator). In the December 16 snapshot the Linux and Windows checks covered native libraries (Python ctypes smoke
and golden check; .NET tests and the CLI comparison on Linux x86_64) and the Unity 6000.3.19f1 players below: Windows
x64 Mono, Linux x86_64 Mono and Linux x86_64 IL2CPP, built on macOS and run headless on GitHub-hosted runners
([run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768), [PLAYER_CHECKS.md](PLAYER_CHECKS.md#last-result)). The December 25 local Windows results are listed [separately](VALIDATION.md). Linux Editor remains open.

Per-OS build notes: [BUILDING.md](BUILDING.md). Android / iOS: [MOBILE.md](MOBILE.md). WebGL: [WEBGL.md](WEBGL.md).
Plan: [ROADMAP.md](ROADMAP.md).

<!-- TODO(verify): Unity Editor on Linux; Linux aarch64, Windows arm64, Intel Mac. -->
<!-- TODO(verify): WebGL in other browsers / on devices, WebGL model download, Unity 6000.4 and 6000.6+; iOS / Android physical-device runs (including a 16 KB-page Android device). -->

## Native library

### GitHub Actions *Native Build* (b481dc9)

GitHub-hosted runners, 2026-12-15, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185),
commit `ff728ea`. Every label built and verified — exactly the 12 ABI v1 exports (strict; Linux exports nothing
else), dependency check, a real-model smoke test (`scripts/compat/smoke.py`, ctypes) and
`scripts/compat/check_golden.py` (the library's `prons_pitch` analysis JSON must be byte-identical to
`tests/golden/prons_pitch.jsonl`). `mecari_build_info` reports `pymecari_native_version` `0.1.dev1+gb481dc9` on
every label.

| Label | File | Size | Notes |
|---|---|---:|---|
| Linux x86_64 (`manylinux_2_28`) | `libmecari_capi.so` | 5,818,824 B | requires at most GLIBC_2.27 / GLIBCXX_3.4.21; golden 391/391 |
| Linux aarch64 (`manylinux_2_28`) | `libmecari_capi.so` | 5,991,768 B | requires at most GLIBC_2.27 / GLIBCXX_3.4.21; golden 391/391 |
| Windows x64 (clang-cl 22.1.3, static CRT) | `mecari_capi.dll` | 4,761,088 B | golden 391/391 |
| macOS arm64 | `libmecari_capi.dylib` | 5,177,128 B | golden 391/391 |
| macOS x86_64 | `libmecari_capi.dylib` | 5,399,384 B | golden 391/391 |
| macOS universal (`lipo`) | `libmecari_capi.dylib` | 10,600,232 B | golden 391/391 (arm64 slice) |
| Windows arm64 (opt-in label) | `mecari_capi.dll` | 4,412,928 B | [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`, same pin: 12 exports, smoke OK, golden 359/359 (the corpus had 359 sentences at that commit, including the sentences that exposed the [Windows bug](#windows-dlls-of-09bec65-wrong-output-fixed)) |

### Local builds

- ✅ **macOS arm64 (b481dc9):** `libmecari_capi.dylib` 5,208,552 B, exactly the 12 ABI v1 exports, minimum
  macOS 11.0, smoke test OK; its output is byte-identical to `tests/golden` (4 models × 391 sentences) and its
  `mcorpus` output to pymecari's `tests/data/golden` (4 models × 391).
- ✅ **macOS x86_64 / universal (b481dc9):** `macos-x86_64` 5,414,288 B and universal dylib (`lipo`) 10,631,656 B;
  output byte-identical to `tests/golden` for all 4 models × 391 sentences, for x86_64 under Rosetta and for the
  universal dylib (arm64 slice).
- ✅ **Linux aarch64** (earlier pin `e574794`, the C ABI header is identical): built in Docker
  (`manylinux_2_28_aarch64` container on the Mac, clang 22.1.8 with gcc-toolset-15 libstdc++, statically linked C++
  runtime): `libmecari_capi.so` 5,990,992 B, 12 exports, requires GLIBC 2.27 / GLIBCXX 3.4.21, smoke test OK.
  **(b481dc9)** Rebuilt and verified on GitHub Actions (above); not rebuilt locally.

### Android and iOS

- ✅ **Android arm64-v8a** (earlier pins, local; built with uMecari's former staging patch for gloop on Bionic,
  which pymecari `b481dc9` now carries itself): `.so` 4,117,216 B (stripped; NDK 28.2, API 24, 16 KB LOAD
  alignment, 12 exports), smoke test on an emulator.
- ✅ **iOS** (earlier pins, local): device and simulator static libraries and an xcframework; C smoke test in the
  iOS Simulator.
- ✅ **(b481dc9)** GitHub Actions *Native Mobile*
  ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)) built both without the removed
  0200 staging patch: Android arm64-v8a `.so` passed the ELF checks with every LOAD segment aligned to at least
  16 KB (static checks only, not run); iOS arm64 device + simulator libraries built and `capi_smoke` ran in the iOS
  Simulator with the real model (`engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → ^きょ!ー).
- The `b481dc9` libraries from the release workflow ran in Unity IL2CPP players on an Android emulator and in the
  iOS Simulator (see [Players](#players)).
- Details: [MOBILE.md](MOBILE.md).

<!-- TODO(verify): local Android / iOS rebuild on b481dc9. -->

### WebGL static archive

- ✅ Built with upstream emsdk 3.1.38 (for Unity 6000.0–6000.3; 6000.0.87f1 and 6000.3.19f1 bundle Emscripten
  3.1.39-git, upstream `a2ee372` with a Unity clang 17 fork; the 3.1.38 archive links fine) and 4.0.19. In a node
  test its output is byte-identical to the native library (16/16: 4 models × 4 sentences) (earlier pin `09bec65`).
- ✅ **(b481dc9)** The 3.1.38 archive was rebuilt locally on the current pin (`libmecari_capi_webgl.a`
  19,217,190 B); node smoke OK (今朝の気温は-5度まで下がった。 → けさのきおんわまいなすごどまでさがった).
- ✅ **(b481dc9)** GitHub Actions *Native WebGL*
  ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) built the 3.1.38 and 4.0.19
  archives (with both subako_nlp patches) and passed the node smoke test and the `UCaseMap` symbol check.
- Unity WebGL players: see [Players](#players) and [WEBGL.md](WEBGL.md).

<!-- TODO(verify): the 16/16 node comparison (3.1.38 and 4.0.19 archives) repeated locally on b481dc9. -->

## Correctness

- ✅ **Golden data (b481dc9):** 4 models × 391 sentences (corpus synced with pymecari `b481dc9`, +32 number / dash
  sentences) generated with the pymecari-built library on macOS arm64; the first 359 records are unchanged from the
  previous pin.
- ✅ **Compatibility with the official CLI (b481dc9)** (GitHub Actions *Compatibility*,
  [run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146), Linux x86_64, library vs
  `mecari_analyze_main`, 391-sentence corpus, all 4 models): 411 comparison units per model, 0 differences;
  tokenization, pronunciation, accent nucleus, phrase boundaries and normalized text 411/411; exact tokenization
  409/411 (the 2 tolerated cases are the CLI printing one line per pronunciation part of a normalization-expanded
  token, e.g. `㈱` → `(株)`); 14 empty / newline lines skipped by design. Earlier, locally on Linux aarch64 (Docker,
  pin `e574794`, `scripts/compat/compare.py`, 379 lines): the same result, 379/379 and exact tokenization 377/379.
- ✅ **Parity with pymecari's Python conversion (b481dc9):** 1,584 cases identical (pymecari unit data 4 + golden
  391 × 4 models + 16 accent-information edge cases; tokens, offsets, pronunciation parts, accent phrases, pitch,
  phonemes, prosody symbols, mora prosody). pymecari `b481dc9` adopted uMecari's rules for unknown accent and extra
  kana; the only remaining difference is representational (see
  [PHONEMES.md](PHONEMES.md#differences-from-pymecari)).
- ✅ The SHA256 values of the four required model files (release `models-20261212`) match `MecariModelCatalog`.
- ✅ Example output for `今日はいい天気ですね。` with `prons_pitch`, from
  [`tests/golden/prons_pitch.jsonl`](../tests/golden/prons_pitch.jsonl) (pymecari-built library, macOS arm64):

  | Surface | pron | phrase_start | accent_type | special |
  |---|---|---|---|---|
  | 今日 | きょー | ✔ | 1 | |
  | は | わ | | 0 | |
  | いい | いー | ✔ | 1 | |
  | 天気 | てんき | ✔ | 1 | |
  | です | です | | 0 | |
  | ね | ね | | 0 | |
  | 。 | sil-m | | 0 | ✔ |

  `Pronunciation` is the concatenation of the non-special parts, `きょーわいーてんきですね`. With a `readings`
  model the same sentence gives `きょう / は / いい / てんき / です / ね`.

## Tests and Unity Editor

- ✅ **.NET (b481dc9)** (net8.0, real library + models, macOS arm64, local): 2,141 tests, 2,139 passed, 2 skipped
  (opt-in real download test; missing-library test when `UMECARI_NATIVE_LIB` is set), 0 failed.
- ✅ **GitHub Actions *.NET Tests* (b481dc9)**
  ([run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869), commit `ff728ea`): all jobs
  green. *Test (ubuntu-24.04)*: 2,141 tests, 2,094 passed, 47 skipped (no native library / models in that job),
  0 failed. *Native-backed tests (linux-x86_64)* — the `UMecari.Core` NUnit tests against the CI-built Linux x86_64
  library with real models — green; only the real-download test was skipped.
- ✅ **Unity 6000.3.19f1 Editor (b481dc9)** (macOS arm64, Mono, real models, `macos-arm64` library built from
  `b481dc9`): EditMode 4/4, PlayMode 34/34 (including `NativeBackendTests` 4/4 with real native inference),
  0 skipped, no `error CS`. The 5 code samples compile without errors or warnings (checked on the previous pin;
  not run).
- ✅ **Unity 6000.0.87f1 Editor (b481dc9)** (same setup): EditMode 4/4, PlayMode 34/34 (including
  `NativeBackendTests` 4/4), 0 skipped, no `error CS`. On the previous pin: 0 compile errors / 0 warnings for the
  project, the tests and the 5 samples (samples not run).
- ✅ **Unity 6000.3.19f1 Editor, develop `a6f81e1` (b481dc9)** (2026-12-16, macOS arm64, Mono, real models,
  release `v0.1.0-preview.1` macOS universal dylib, sha256 `649a7a51…`): EditMode 11/11 (including the new
  `MecariWebGLPluginSelectorTests` 7/7), PlayMode 34/34 (`NativeBackendTests` 4/4), 0 skipped, 0 `error CS`.
- ✅ **Unity 6000.5.11f1 Editor, develop `a6f81e1` (b481dc9)** (first run on 6000.5; same setup): the first import
  (batchmode, `-accept-apiupdate`) gave 0 `error CS` and 0 API Updater changes. Unity moved
  `com.unity.test-framework` from 1.4.6 to 1.7.0 in the project manifest (not committed). EditMode 11/11,
  PlayMode 34/34 (`NativeBackendTests` 4/4), 0 skipped.
- ✅ Editor menu items (**Tools > uMecari > Analyzer / Model Manager / Native Status**) are registered in Unity
  6000.0.87f1, 6000.3.19f1 and 6000.5.11f1 (EditMode smoke test).
  <!-- TODO(verify): Editor windows operated by hand with the native library. -->
- ✅ The first five samples (Basic Analysis, Pitch Accent Viewer, Furigana Demo, Batch Analysis, Offline Demo)
  compile without errors or warnings on Unity 6000.0.87f1 and 6000.3.19f1; they have not been run yet. The uPiper
  Integration sample is 🚧.
  <!-- TODO(verify): run the samples in Play Mode with the native library. -->
- Memory (.NET, macOS arm64, Apple M4 Max, formal benchmark on `b481dc9`, 2026-12-16): loading adds about
  103 MiB RSS for `readings` / `prons` and about 148 MiB for the pitch models — see [BENCHMARKS.md](BENCHMARKS.md).
  Mobile devices are not measured yet.

## Players

**(b481dc9)** 2026-12-16, macOS 26.2, Apple M4 Max; Unity 6000.3.19f1 unless stated, smoke runner, real
`prons_pitch` model, native backend except on WebGL, `IsRealInference == true`. The native libraries are the
artifacts of the `v0.1.0-preview.1` release (checked against its `SHA256SUMS`, `0.1.dev1+gb481dc9`); the WebGL
players used the local em3 (emsdk 3.1.38) archive built on `b481dc9`. Each returned `今日はいい天気ですね。` →
`きょーわいーてんきですね`, accent phrases 今日は (1, HLL) · いい (1, HL) · 天気ですね (1, HLLLLL).

| Player | Unity | Result |
|---|---|---|
| macOS standalone, Mono, universal library | 6000.3.19f1, 6000.0.87f1 | ✅ each run on arm64 and on x86_64 under Rosetta |
| iOS **IL2CPP**, iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1) | 6000.3.19f1 | ✅ no device run |
| Android **IL2CPP** (arm64-v8a), arm64 emulator (API 36, 4 KB pages) | 6000.3.19f1 | ✅ no physical device; no 16 KB-page device |
| **WebGL** (IL2CPP, no threads, compression disabled), headless Chrome 159 on macOS, local server (127.0.0.1), model from StreamingAssets | 6000.0.87f1, 6000.3.19f1 | ✅ `webgl` backend |

### Later runs on develop (2026-12-16)

**(b481dc9)** Same machine and smoke runner, develop `a6f81e1`, the same release libraries (macOS universal dylib
sha256 `649a7a51…`), the embedded package of the repository project (not an installed `.tgz` / Git URL). Every
player: `IsRealInference == true` and the same output as above. Times are one smoke call, not benchmarks.

| Player | Unity | Result |
|---|---|---|
| macOS standalone, **IL2CPP** (`OSXUniversal`) | 6000.3.19f1 | ✅ arm64 (2.2 ms), x86_64 under Rosetta (4.2 ms) |
| macOS standalone, **IL2CPP** (`OSXUniversal`) | 6000.5.11f1 | ✅ arm64 (2.2 ms), x86_64 under Rosetta (4.1 ms) |
| macOS standalone, Mono (`OSXUniversal`) | 6000.5.11f1 | ✅ arm64 (4.8 ms), x86_64 under Rosetta (34.9 ms) |
| **WebGL** with the em3 **and** em4 archives installed, *WebAssembly 2023* off | 6000.3.19f1 | ✅ only `libmecari_capi_webgl_em3.a` linked, no `llvm-ar` / relocation error; backend `webgl` (10.1 ms) |
| **WebGL**, em4 archive (Unity bundles Emscripten `4.0.20-git`), both archives installed | 6000.5.11f1 | ✅ only `libmecari_capi_webgl_em4.a` linked; built and run with *WebAssembly 2023* on (the default) and off; backend `webgl` (7.9 ms with it on, 8.6 ms off) |
| Windows x64 Mono, Linux x86_64 Mono, Linux x86_64 IL2CPP (built on macOS; Linux IL2CPP with Unity's cross toolchain) | 6000.3.19f1 | ✅ run headless on `windows-2022` / `ubuntu-24.04` (Linux under `xvfb-run`; without an X display the Linux players crashed at startup), [run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768): `isRealInference` true, backend `native`, きょーわいーてんきですね, 今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL); libraries `0.1.dev1+gb481dc9` |

WebGL runs: headless Chromium (Playwright 1.66.0, Chromium headless shell 160.0.8195.19, SwiftShader), local
HTTP server, model from StreamingAssets. The two archives are the `native-webgl-em3.1.38` / `native-webgl-em4.0.19`
artifacts of [run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245) (`b481dc9`, checked against their `SHA256SUMS`). Which archive was linked was read from the build graph
(`Library/Bee/Player*.dag.json`; `Editor.log` does not show the link command); the runtime `mecari_build_info`
agrees (clang 17 for the em3 player, clang 22 for the em4 player). With *WebAssembly 2023* on, Unity 6000.5.11f1
linked with `-fwasm-exceptions -sWASM_LEGACY_EXCEPTIONS=1 -sSUPPORT_LONGJMP=wasm -msimd128 -mbulk-memory
-mnontrapping-fptoint`. Unity 6000.4 and 6000.6+ were not run.

The Linux IL2CPP build made Unity add `com.unity.sdk.linux-x86_64` 1.1.1 and
`com.unity.toolchain.macos-arm64-linux` 1.1.1 to `Packages/manifest.json` (not committed). The `libmecari_capi.dylib`
inside the macOS IL2CPP `.app` (6000.3.19f1) had a different sha256 (`1adb940f…`) from the package's
(`649a7a51…`), probably because the build re-signs it (unconfirmed).
<!-- TODO(verify): cause of the dylib hash change in the .app. -->

WebGL built from the installed release `.tgz` (`0.1.0-preview.2`) is ✅ on 6000.0.87f1, 6000.3.19f1 (em3) and
6000.5.11f1 (em4) ([Package installation](#package-installation)). WebGL in other browsers, real devices,
Unity-side gzip / brotli builds, model download on WebGL and the GitHub `webgl.yml` workflow are 🚧. Sizes and timings:
[WEBGL.md](WEBGL.md). IL2CPP steps and pitfalls: [MOBILE.md](MOBILE.md). Corpus timings of some of these players
(indicative): [BENCHMARKS.md](BENCHMARKS.md#unity-players-indicative).

## Package installation

All with package tests on real models, macOS 26.2, Apple M4 Max, 2026-12-16
([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md#last-run-v010-preview2-2026-12-16)).

- ✅ **Release tarball** `com.ayutaz.umecari-0.1.0-preview.2.tgz` (built by
  [run 49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340), checked against its
  `SHA256SUMS`) installed into fresh projects on Unity 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1: EditMode 11/11,
  PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, no `error CS`.
- ✅ **WebGL from the installed `.tgz`** (immutable package, IL2CPP, headless Chromium 160): 6000.0.87f1 and
  6000.3.19f1 linked only the em3 archive, 6000.5.11f1 only em4; the archives' SHA256 match the release zips'
  `build_info.json`; backend `webgl`, `isRealInference` true.
- ✅ **Git URL** `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2` installed from GitHub into fresh
  projects on 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1: same results; lock file `"source": "git"`, hash `7879f2b`
  (the `upm` commit made by `upm-publish.yml`, content identical to the `.tgz`). Not tried on Windows / Linux
  Editors.
- Earlier: `0.1.0-preview.1` (`.tgz` on 6000.0.87f1 / 6000.3.19f1, Git URL on 6000.0.87f1; EditMode 4/4,
  PlayMode 34/34). See [DISTRIBUTION.md](DISTRIBUTION.md).

## CI

Every push and pull request runs license-free checks only (.NET tests with the real native library,
Unity Compile, native builds). The Unity Editor workflows (tests, player builds, IL2CPP, WebGL) are
**manual-only**: the Unity Editor cannot start on any runner without an activated license, so they run
when started by hand with the license secrets set, and fail (never pass silently) without them. The
Unity-side checks are run locally before each release ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)).
No Unity license secret is configured (maintainer's decision), so no Unity Editor workflow has run on GitHub.

Green on GitHub-hosted runners on the current pin **`b481dc9`** (2026-12-15, commit `ff728ea`):

- [*Native Build*](https://github.com/ayutaz/uMecari/actions/runs/49530652185) — Linux x86_64 / aarch64, Windows
  x64, macOS arm64 / x86_64 / universal, each with the golden check 391/391; Windows arm64 in
  [an opt-in run](https://github.com/ayutaz/uMecari/actions/runs/49529555942) at commit `6502d36`, golden 359/359.
- [*.NET Tests*](https://github.com/ayutaz/uMecari/actions/runs/49530651869) — including the native-backed job on
  Linux x86_64.
- [*Unity Compile*](https://github.com/ayutaz/uMecari/actions/runs/49530651853) — license-free.
- [*Compatibility*](https://github.com/ayutaz/uMecari/actions/runs/49530652146) — library vs official CLI on Linux
  x86_64: 411/411 on all 4 models, 0 differences.
- [*Native WebGL*](https://github.com/ayutaz/uMecari/actions/runs/49530809245) — emsdk 3.1.38 + 4.0.19 archives,
  node smoke test.
- [*Native Mobile*](https://github.com/ayutaz/uMecari/actions/runs/49530804362) — iOS arm64 + simulator with a
  Simulator smoke test, Android arm64-v8a with static checks.

See [CI_SETUP.md](CI_SETUP.md).

## Not verified yet

- Mobile players and devices on Unity 6000.0.x (only the Editor, the macOS Mono player and the WebGL player were
  run there); mobile players on 6000.5.
- Windows Editors outside 6000.3.19f1, Linux Unity Editor (the Windows x64 Mono and Linux x86_64 Mono / IL2CPP players ran on
  GitHub-hosted runners; Linux aarch64 / Windows arm64 players did not).
- Physical iOS / Android devices; 16 KB-page Android devices.
- WebGL in browsers other than headless Chrome / Chromium and on real devices; model download on WebGL.
- Unity 6000.4 and 6000.6+; on 6000.5 only the Editor tests, macOS players and WebGL above.
- Any Unity workflow on CI (see [CI](#ci)).
- The `tenji` model.
- Phoneme / prosody output checked against the piper-plus / uPiper reference (see [PHONEMES.md](PHONEMES.md)).
  <!-- TODO(verify): phoneme / prosody output checked against the piper-plus / uPiper reference; add a verified example output. -->
- Compatibility with OpenJTalk full-context labels.

Known limitation: the official Mecari CLI does not build on macOS (gloop fibers); CLI comparisons run on Linux.

## History

### Windows DLLs of `09bec65`: wrong output (fixed)

The Windows DLLs of the previous pin `09bec65` produced wrong output for a few sentences. subako_nlp's
`EntryDecoder` depended on the order in which function arguments are evaluated; with clang-cl (MSVC ABI, right to
left) secondary dictionary entries were decoded from the wrong offset. The golden comparison on Windows x64
([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549), pin `09bec65`) found 354/359
`prons_pitch` sentences identical, e.g. 今朝の気温は-5度まで下がった。 gave のごど instead of まいなすごど,
`03-1234-5678` lost its pauses, ™ was read とれーどまーく instead of とーろくしょーひょー, 東京―大阪 gave no pron.
pymecari `b481dc9` contains the fix (its `patches/0005`); on `b481dc9` Windows x64 is 391/391 and Windows arm64
359/359. Linux, macOS, Android, iOS and WebGL (Itanium C++ ABI) were not affected.

### Other changes since the previous pin

- On the previous pin the Linux libraries also exported `__start_pb_defaults` / `__stop_pb_defaults` (lld section
  symbols), tolerated with a warning. pymecari `b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`; the
  verify job no longer tolerates them, and on `b481dc9` Linux exports exactly the 12 functions.
- Since `b481dc9`, `mecari_build_info` reports a real `pymecari_native_version`, e.g. `0.1.dev1+gb481dc9`, instead
  of `0.0.0+unknown`.
