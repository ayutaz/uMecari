# uMecari

[日本語版 README はこちら / Japanese README](README_ja.md)

[![.NET Tests](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml)
[![Native Build](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml)
[![Unity Tests](https://github.com/ayutaz/uMecari/actions/workflows/unity-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/unity-tests.yml)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/ayutaz/uMecari?include_prereleases&sort=semver)](https://github.com/ayutaz/uMecari/releases)

> [!IMPORTANT]
> **uMecari is an unofficial, community-maintained Unity SDK for
> [Google Mecari](https://github.com/google/mecari).
> It is not an official Google product and is not affiliated with, sponsored by or endorsed by Google.**
> "Mecari" refers to the upstream project only to describe what this SDK wraps.

uMecari lets Unity (and plain .NET) code call the **official Mecari C++ core** in-process
through a small, stable C ABI. You get Mecari's readings, pronunciations and lexical pitch
accent as C# objects, with no re-implementation of the model, no subprocess and no server.

**uMecari reuses pymecari's native layer; it does not re-implement inference.** The native library
is built from the C ABI implementation of the sibling Python binding
[pymecari](https://github.com/ayutaz/pymecari) at a pinned commit, so it is the same binary and ABI
as pymecari's wheels. uMecari adds the C# / Unity side.

> **Status: pre-release (`0.1.0-preview.1`), work in progress.** The tag `v0.1.0-preview.1` exists; its GitHub
> Release is still a **draft** (not published), and no `upm` branch exists yet.
> Rows marked 🚧 or ⏳ below are not supported yet and must not be read as working.
> <!-- TODO(verify): remove this banner once the first release (upm/v* tag + .tgz) is published. -->

Legend used in all uMecari docs: ✅ Verified · 🚧 In progress · ❌ Not supported · ⏳ Planned

## What is Mecari?

[Mecari](https://github.com/google/mecari) is a C++20 Japanese text analyzer developed at Google
(Copyright Google LLC, Apache License 2.0). Given Japanese text it predicts:

- the **reading** of each word, as used for furigana / ruby (東京 → とうきょう, は → は),
- the **pronunciation** as spoken, as used for speech synthesis (東京 → とーきょー, は → わ),
- the **lexical pitch accent** (accent phrase boundaries and the accent nucleus, Tokyo dialect),
- input normalization (numbers, dates, symbols, full-width / half-width forms, …).

Mecari does **not** output part-of-speech or lemma, so uMecari has no such fields.
The pitch accent is the **lexical** (dictionary-style) accent, **not** an acoustic F0 contour.

## Features

- Runs the official Mecari C++ core in-process via the `mecari_capi` C ABI v1, built from
  [pymecari](https://github.com/ayutaz/pymecari)'s native layer (same library as pymecari's wheels).
- One async-first C# API: `MecariAnalyzer.CreateAsync` → `Analyze` / `AnalyzeAsync` / `AnalyzeBatchAsync`.
  An analyzer is thread-safe; batches run in parallel with bounded concurrency.
- All five official models: `readings`, `readings_pitch`, `prons`, `prons_pitch`, `tenji`.
- Model download from the official upstream release on demand, **SHA256 + size verification**,
  local cache, retries / resume, offline mode — or load a model from a file, StreamingAssets,
  Addressables or raw bytes. Models are never bundled in the package.
- Structured results: tokens, pronunciation parts, accent phrases with mora-level H/L pattern,
  C# string offsets (UTF-16) **and** UTF-8 byte offsets into both the original and the normalized text.
- Phoneme / prosody helpers (`UMecari.Phonemes.MecariPhonemizer`) for TTS front-ends such as piper-plus / uPiper. 🚧
- Editor tools: `Tools > uMecari > Analyzer`, `Model Manager`, `Native Status`.
- CPU only. No Sentis / ONNX dependency. `UMecari.Core` has no UnityEngine reference and also runs on .NET 8.
- IL2CPP-oriented design (blittable P/Invoke, no `System.Text.Json`, no reflection, `link.xml`) — IL2CPP verified on iOS Simulator, Android emulator and WebGL (headless Chrome) players; desktop IL2CPP 🚧.
- WebGL backend (`MecariWebGLBackend`) that links the same C ABI as a static wasm archive into the player — real inference
  verified in Unity WebGL builds in headless Chrome (✅ 6000.0.87f1 / 6000.3.19f1; other browsers, devices and model download 🚧) —
  see [docs/WEBGL.md](docs/WEBGL.md).

## Status

### What has been verified

The current pin is pymecari `b481dc9` (which pins google/mecari `8c688b8`; see `native/upstream/PYMECARI`;
the C ABI header is unchanged from the previous pin `09bec65`). Everything below was run on 2026-12-15 or
2026-12-16, either locally on macOS 26.2 (Apple M4 Max) — "local" means the maintainer's machine, not CI — or on
GitHub-hosted runners where a run is linked. Items marked **(b481dc9)** were run on the current pin; everything
else, unless stated otherwise, was run with a library built from an earlier pin (mostly `09bec65`) and has not been
repeated on `b481dc9` yet.

**Native library**

- ✅ **macOS arm64 (b481dc9):** `libmecari_capi.dylib` 5,208,552 B (local), exactly the 12 ABI v1 exports, minimum
  macOS 11.0, smoke test OK; its output is byte-identical to `tests/golden` (4 models × 391 sentences) and its
  `mcorpus` output to pymecari's `tests/data/golden` (4 models × 391).
- ✅ **macOS x86_64 / universal (b481dc9):** local `macos-x86_64` 5,414,288 B and universal dylib (`lipo`) 10,631,656 B;
  output byte-identical to `tests/golden` for all 4 models × 391 sentences, for x86_64 under Rosetta and for the
  universal dylib (arm64 slice).
- ✅ **Linux aarch64:** built locally in Docker (`manylinux_2_28_aarch64` container on the Mac, clang 22.1.8 with
  gcc-toolset-15 libstdc++, statically linked C++ runtime) at the earlier pin `e574794` (the C ABI header
  is identical): `libmecari_capi.so` 5,990,992 B, 12 exports, requires GLIBC 2.27 / GLIBCXX 3.4.21, smoke test OK.
  **(b481dc9)** Rebuilt and verified on GitHub Actions (see below); not rebuilt locally.
- ✅ **Android arm64-v8a** (earlier pins, local; built with uMecari's former staging patch for gloop on Bionic, which
  pymecari `b481dc9` now carries itself): `.so` 4,117,216 B (stripped; NDK 28.2, API 24, 16 KB LOAD alignment,
  12 exports), smoke test on an emulator. **iOS** (earlier pins, local): device and simulator static libraries and an
  xcframework; C smoke test in the iOS Simulator. See [docs/MOBILE.md](docs/MOBILE.md).
  **(b481dc9)** GitHub Actions *Native Mobile*
  ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)) built both without the removed
  0200 staging patch: Android arm64-v8a `.so` passed the ELF checks with every LOAD segment aligned to at least 16 KB
  (static checks only, not run); iOS arm64 device + simulator libraries built and `capi_smoke` ran in the iOS Simulator
  with the real model (`engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → ^きょ!ー).
  The `b481dc9` libraries from the release workflow ran in Unity IL2CPP players on an Android emulator and in the iOS
  Simulator (see *Players* below).
  <!-- TODO(verify): local Android / iOS rebuild on b481dc9. -->
- ✅ **WebGL static archive:** built with upstream emsdk 3.1.38 (for Unity 6000.0–6000.3; 6000.0.87f1 and 6000.3.19f1
  bundle Emscripten 3.1.39-git, upstream `a2ee372` with a Unity clang 17 fork; the 3.1.38 archive links fine) and 4.0.19;
  in a node test its output is byte-identical to the native library (16/16: 4 models × 4 sentences) (earlier pin
  `09bec65`). **(b481dc9)** The 3.1.38 archive was rebuilt locally on the current pin (`libmecari_capi_webgl.a`
  19,217,190 B); node smoke OK (今朝の気温は-5度まで下がった。 → けさのきおんわまいなすごどまでさがった). GitHub Actions
  *Native WebGL* ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) built the 3.1.38 and
  4.0.19 archives (with both subako_nlp patches) and passed the node smoke test and the `UCaseMap` symbol check.
  Unity WebGL players: see *Players* below and [docs/WEBGL.md](docs/WEBGL.md).
  <!-- TODO(verify): the 16/16 node comparison (3.1.38 and 4.0.19 archives) repeated locally on b481dc9. -->
- ✅ **GitHub Actions *Native Build* (b481dc9)** (GitHub-hosted runners, 2026-12-15,
  [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`): every label built
  and verified — exactly the 12 ABI v1 exports (strict; Linux exports nothing else), dependency check, a real-model
  smoke test (`scripts/compat/smoke.py`, ctypes) and `scripts/compat/check_golden.py` (the library's `prons_pitch`
  analysis JSON must be byte-identical to `tests/golden/prons_pitch.jsonl`). `mecari_build_info` reports
  `pymecari_native_version` `0.1.dev1+gb481dc9` on every label.
  - **Linux x86_64** and **Linux aarch64** (`manylinux_2_28`): `libmecari_capi.so` 5,818,824 B / 5,991,768 B,
    requires at most GLIBC_2.27 / GLIBCXX_3.4.21; golden 391/391.
  - **Windows x64** (clang-cl 22.1.3, static CRT): `mecari_capi.dll` 4,761,088 B; golden 391/391.
  - **macOS arm64** 5,177,128 B and **macOS x86_64** 5,399,384 B, golden 391/391 each; **universal** dylib (`lipo`)
    10,600,232 B, golden 391/391 (arm64 slice).
  - **Windows arm64** (opt-in label, [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942),
    commit `6502d36`, same pin): `mecari_capi.dll` 4,412,928 B, 12 exports, smoke OK, golden 359/359 (the corpus had
    359 sentences at that commit, including the sentences that exposed the Windows bug below).
  - History — **Windows DLLs of the previous pin `09bec65` produced wrong output for a few sentences** (fixed).
    subako_nlp's `EntryDecoder` depended on the order in which function arguments are evaluated; with clang-cl (MSVC
    ABI, right to left) secondary dictionary entries were decoded from the wrong offset. The golden comparison on
    Windows x64 ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549), pin `09bec65`) found
    354/359 `prons_pitch` sentences identical, e.g. 今朝の気温は-5度まで下がった。 gave のごど instead of まいなすごど,
    `03-1234-5678` lost its pauses, ™ was read とれーどまーく instead of とーろくしょーひょー, 東京―大阪 gave no
    pron. pymecari `b481dc9` contains the fix (its `patches/0005`); on `b481dc9` Windows x64 is 391/391 and Windows
    arm64 359/359. Linux, macOS, Android, iOS and WebGL (Itanium C++ ABI) were not affected.
  - On the previous pin the Linux libraries also exported `__start_pb_defaults` / `__stop_pb_defaults` (lld section
    symbols), tolerated with a warning. pymecari `b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`; the
    verify job no longer tolerates them, and on `b481dc9` Linux exports exactly the 12 functions.

  On Linux and Windows only the native library was run (Python ctypes smoke and golden check; .NET tests and the
  CLI comparison on Linux x86_64) — no Unity Editor or player.

**Correctness**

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
  [docs/PHONEMES.md](docs/PHONEMES.md#differences-from-pymecari)).
- ✅ The SHA256 values of the four required model files (release `models-20261212`) match `MecariModelCatalog`.

**Tests**

- ✅ **.NET (b481dc9)** (net8.0, real library + models, macOS arm64): 2,141 tests, 2,139 passed, 2 skipped (opt-in real
  download test; missing-library test when `UMECARI_NATIVE_LIB` is set), 0 failed.
- ✅ **GitHub Actions *.NET Tests* (b481dc9)** ([run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869),
  commit `ff728ea`): all jobs green. *Test (ubuntu-24.04)*: 2,141 tests, 2,094 passed, 47 skipped (no native library /
  models in that job), 0 failed. *Native-backed tests (linux-x86_64)* — the `UMecari.Core` NUnit tests against the
  CI-built Linux x86_64 library with real models — green; only the real-download test was skipped.
- ✅ **Unity 6000.3.19f1 Editor (b481dc9)** (macOS arm64, Mono, real models, `macos-arm64` library built from
  `b481dc9`): EditMode 4/4, PlayMode 34/34 (including `NativeBackendTests` 4/4 with real native inference),
  0 skipped, no `error CS`. The 5 code samples compile without errors or warnings (checked on the previous pin; not run).
- ✅ **Unity 6000.0.87f1 Editor (b481dc9)** (same setup): EditMode 4/4, PlayMode 34/34 (including `NativeBackendTests`
  4/4), 0 skipped, no `error CS`. On the previous pin: 0 compile errors / 0 warnings for the project, the tests and the
  5 samples (samples not run).

**Players (b481dc9)** (2026-12-16, macOS 26.2, Apple M4 Max; Unity 6000.3.19f1 unless stated, smoke runner, real
`prons_pitch` model, native backend except on WebGL, `IsRealInference == true`). The native libraries are the
artifacts of the `v0.1.0-preview.1` draft release (checked against its `SHA256SUMS`, `0.1.dev1+gb481dc9`); the
WebGL players used the local em3 (emsdk 3.1.38) archive built on `b481dc9`. Each returned
`今日はいい天気ですね。` → `きょーわいーてんきですね`, accent phrases 今日は (1, HLL) · いい (1, HL) · 天気ですね (1, HLLLLL):

- ✅ macOS standalone player, Mono, universal library: 6000.3.19f1 and 6000.0.87f1, each run on arm64 and on
  x86_64 under Rosetta.
- ✅ iOS **IL2CPP** player in the iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1). No device run.
- ✅ Android **IL2CPP** player (arm64-v8a) on an arm64 emulator (API 36, 4 KB pages). No physical device; no
  16 KB-page device.
- ✅ **Unity WebGL** players (IL2CPP, no threads, compression disabled) built with Unity 6000.0.87f1 and
  6000.3.19f1, run in headless Chrome 159 on macOS from a local server (127.0.0.1): `webgl` backend, model loaded
  from StreamingAssets. Other browsers, real devices, Unity-side gzip / brotli builds, model download on WebGL,
  Unity 6000.5 (Emscripten 4) and the GitHub `webgl.yml` workflow are 🚧. Sizes and timings:
  [docs/WEBGL.md](docs/WEBGL.md).
- ✅ **Release tarball** (`com.ayutaz.umecari-0.1.0-preview.1.tgz` from the draft release, checked against its
  `SHA256SUMS`) installed into a fresh project on 6000.0.87f1 and 6000.3.19f1, package tests with real models:
  EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, no `error CS`.

IL2CPP overall is 🚧: outside WebGL it is verified only in the two mobile runs above. Steps and pitfalls:
[docs/MOBILE.md](docs/MOBILE.md).

**Not verified yet:** non-WebGL IL2CPP players other than the two mobile runs above, mobile players and devices on
Unity 6000.0.x (only the Editor, the macOS Mono player and the WebGL player were run there), standalone IL2CPP on
macOS / Windows / Linux, any Windows or Linux player or Editor, physical iOS / Android devices, 16 KB-page Android
devices, WebGL in browsers other than headless Chrome and on real devices, Unity 6000.5, any Unity workflow on CI
(see [CI](#ci)), compatibility with OpenJTalk full-context labels.

Known limitations: the official Mecari CLI does not build on macOS (gloop fibers). (Since `b481dc9`,
`mecari_build_info` reports a real `pymecari_native_version`, e.g. `0.1.dev1+gb481dc9`, instead of `0.0.0+unknown`.)

### Platforms

"GHA" = GitHub Actions on GitHub-hosted runners. "golden" = output byte-identical to `tests/golden` (`prons_pitch`).

| Platform | Native library build | Native smoke / real inference | Unity Editor | Player (Mono) | Player (IL2CPP) |
|---|---|---|---|---|---|
| macOS arm64 | ✅ local, GHA (`b481dc9`) | ✅ smoke + golden 4 × 391 (local) / 391 (GHA) (`b481dc9`) | ✅ 6000.0.87f1, 6000.3.19f1 (`b481dc9`) | ✅ 6000.0.87f1, 6000.3.19f1 (`b481dc9`) | 🚧 not run |
| macOS x86_64 / universal | ✅ local, GHA (`b481dc9`) | ✅ golden (`b481dc9`: 4 × 391 locally, x86_64 under Rosetta; 391/391 in GHA) | 🚧 | ✅ 6000.0.87f1, 6000.3.19f1 universal player, x86_64 under Rosetta (`b481dc9`) | 🚧 |
| Linux aarch64 | ✅ GHA (`b481dc9`); local Docker (`e574794`) | ✅ smoke + golden 391/391 (GHA, `b481dc9`); CLI comparison (local, `e574794`) | ⏳ | ⏳ | ⏳ |
| Linux x86_64 | ✅ GHA (`b481dc9`) | ✅ smoke + golden 391/391, .NET tests, CLI comparison 411/411 (GHA, `b481dc9`) | 🚧 | 🚧 | 🚧 |
| Windows x64 | ✅ GHA (`b481dc9`, clang-cl) | ✅ smoke + golden 391/391 (GHA, `b481dc9`; was 354/359 on `09bec65`, evaluation-order bug, fixed) | 🚧 | 🚧 | 🚧 |
| Windows arm64 | ✅ GHA (`b481dc9`, opt-in) | ✅ smoke + golden 359/359 (GHA, `b481dc9`, corpus of 359 at that commit) | ⏳ | ⏳ | ⏳ |
| Android arm64-v8a | ✅ GHA (`b481dc9`, static ELF / 16 KB checks); local (earlier pins) | ✅ emulator (earlier pins); IL2CPP player on the emulator (`b481dc9`) | – | 🚧 | ✅ emulator (API 36, 4 KB pages; `b481dc9`) |
| iOS (static library) | ✅ GHA (`b481dc9`); local (earlier pins) | ✅ Simulator (GHA `b481dc9`; local earlier pins) | – | – | ✅ Simulator (iOS 26.0; `b481dc9`) |
| WebGL (static wasm archive) | ✅ local (emsdk 3.1.38) and GHA (3.1.38 + 4.0.19) on `b481dc9` | ✅ node (smoke on `b481dc9`; 16/16 comparison on `09bec65`); ✅ headless Chrome 159 (macOS, `b481dc9`) | – | – | ✅ 6000.0.87f1, 6000.3.19f1 in headless Chrome (`b481dc9`); 🚧 other browsers, devices, 6000.5 |

Per-OS build notes: [docs/BUILDING.md](docs/BUILDING.md). Android / iOS: [docs/MOBILE.md](docs/MOBILE.md).
WebGL: [docs/WEBGL.md](docs/WEBGL.md). Plan: [docs/ROADMAP.md](docs/ROADMAP.md).

<!-- TODO(verify): Unity Editor / players (Mono, IL2CPP) on Linux x86_64 / aarch64, Windows x64 / arm64 and macOS x86_64; standalone IL2CPP players (macOS / Windows / Linux). -->
<!-- TODO(verify): WebGL in other browsers / on devices, WebGL model download, Unity 6000.5 (Emscripten 4) WebGL build; iOS / Android physical-device runs (including a 16 KB-page Android device). -->

### CI

Every push and pull request runs license-free checks only (.NET tests with the real native library,
Unity Compile, native builds). The Unity Editor workflows (tests, player builds, IL2CPP, WebGL) are
**manual-only**: the Unity Editor cannot start on any runner without an activated license, so they run
when started by hand with the license secrets set, and fail (never pass silently) without them. The
Unity-side checks are run locally before each release ([docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md)).
No Unity license secret is configured (maintainer's decision), so no Unity Editor workflow has run on GitHub.

Green on GitHub-hosted runners on the current pin **`b481dc9`** (2026-12-15, commit `ff728ea`):
[*Native Build*](https://github.com/ayutaz/uMecari/actions/runs/49530652185) (Linux x86_64 / aarch64, Windows x64,
macOS arm64 / x86_64 / universal, each with the golden check 391/391; Windows arm64 in
[an opt-in run](https://github.com/ayutaz/uMecari/actions/runs/49529555942) at commit `6502d36`, golden 359/359),
[*.NET Tests*](https://github.com/ayutaz/uMecari/actions/runs/49530651869) (including the native-backed job on Linux x86_64),
[*Unity Compile*](https://github.com/ayutaz/uMecari/actions/runs/49530651853) (license-free),
[*Compatibility*](https://github.com/ayutaz/uMecari/actions/runs/49530652146) (library vs official CLI on Linux x86_64:
411/411 on all 4 models, 0 differences),
[*Native WebGL*](https://github.com/ayutaz/uMecari/actions/runs/49530809245) (emsdk 3.1.38 + 4.0.19 archives, node smoke test) and
[*Native Mobile*](https://github.com/ayutaz/uMecari/actions/runs/49530804362) (iOS arm64 + simulator with a Simulator
smoke test, Android arm64-v8a with static checks). See [docs/CI_SETUP.md](docs/CI_SETUP.md).
On the previous pin `09bec65`, the Windows x64 verify with the golden comparison
([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)) found the evaluation-order bug
described above (354/359); it is fixed in `b481dc9`.

## Requirements

- Unity **6000.0** or later (C# 9). Tested on Unity 6000.0.87f1 and 6000.3.19f1 (macOS; see [Status](#status)).
  Plain .NET: .NET 8 (used by the tests).
- A platform with a `mecari_capi` native binary (see [Platforms](#platforms)).
- Network access the first time a model is used — unless you provide the model file yourself.
- Memory: a pitch model is about 26 MB compressed and is decompressed in native memory
  (bounded by `MecariSettings.MaxDecompressedBytes`, default 512 MiB). Measured on macOS arm64 (.NET):
  loading adds about 103 MiB RSS for `readings` / `prons` and about 148 MiB for the pitch models
  (2026-12-15, Apple M4 Max — see [docs/BENCHMARKS.md](docs/BENCHMARKS.md)). Mobile devices are not measured yet.

## Installation

> [!NOTE]
> Native binaries are **not** committed to `main` / `develop`. They are built by CI and are
> included only in the release artifacts (`upm` branch / `upm/vX.Y.Z` tags and the GitHub Release `.tgz`).
> **No `upm` branch exists and the `v0.1.0-preview.1` GitHub Release is still a draft**, so options A and B do not
> work until the first release is published. Until then use option C and build the native library yourself.
> See [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md).

### Option A — Git URL with binaries (recommended, ⏳ after the first release)

In Unity: **Window > Package Manager > + > Add package from git URL…**

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1
```

This URL resolves only after the first release has published the `upm` branch and the
`upm/v0.1.0-preview.1` tag. The `upm` branch contains the package at its root (with native binaries),
so no `?path=` is needed. Or in `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1"
  }
}
```

A local release dry run (nothing published) staged the package with macOS universal, Android and iOS
(device + simulator) plugins (178 files) and installed it into fresh Unity 6000.3.19f1 projects via a `file:`
folder, a `git+file://` `upm/v*` tag and the `.tgz` (19.06 MB): 0 errors, real inference, package tests
EditMode 4/4 and PlayMode 21/21 (before later test additions). See [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md).

<!-- TODO(verify): first upm/v* tag published and installed in a fresh project; keep the URL in sync with release.yml. -->

### Option B — Tarball from GitHub Releases (⏳ after the first release)

Download `com.ayutaz.umecari-<version>.tgz` from [Releases](https://github.com/ayutaz/uMecari/releases),
then **Package Manager > + > Add package from tarball…**.

The `0.1.0-preview.1` tarball of the draft release (built by the Release workflow,
[run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) was installed into fresh projects on
Unity 6000.0.87f1 and 6000.3.19f1 (macOS arm64, 2026-12-16): package tests with real models EditMode 4/4,
PlayMode 34/34, 0 skipped, no `error CS`.

### Option C — Git URL of the source tree (developers)

```
https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari
```

After a release you can pin a version with its tag, e.g. `…?path=/Packages/com.ayutaz.umecari#v0.1.0-preview.1`
(the tag `v0.1.0-preview.1` exists on `main`).
This installs the C# sources **without native binaries**: build the library yourself and copy it
into `Runtime/Plugins/<platform>/` ([docs/BUILDING.md](docs/BUILDING.md)). Otherwise
`MecariAnalyzer` throws `MecariNativeException` ("native library could not be loaded").

OpenUPM: ⏳ planned.

## Quick start

```csharp
using UMecari;
using UnityEngine;

public sealed class MecariQuickStart : MonoBehaviour
{
    private async void Start()
    {
        // First run downloads ~26 MB from the official release, verifies SHA256 and caches it
        // under Application.persistentDataPath/uMecari.
        using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);

        var r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
        Debug.Log(r.Pronunciation);

        foreach (var t in r.Tokens)
            Debug.Log($"{t.Surface} [{t.Start},{t.End}) → {t.Pronunciation}");

        foreach (var p in r.AccentPhrases)
            Debug.Log($"{p.Text}: {p.Pronunciation} accent={p.AccentType?.ToString() ?? "n/a"}");
    }
}
```

Example of what the native library returns for this sentence with `prons_pitch`, from
[`tests/golden/prons_pitch.jsonl`](tests/golden/prons_pitch.jsonl), generated with the pymecari-built
library on macOS arm64 (✅):

| Surface | pron | phrase_start | accent_type | special |
|---|---|---|---|---|
| 今日 | きょー | ✔ | 1 | |
| は | わ | | 0 | |
| いい | いー | ✔ | 1 | |
| 天気 | てんき | ✔ | 1 | |
| です | です | | 0 | |
| ね | ね | | 0 | |
| 。 | sil-m | | 0 | ✔ |

So `r.Pronunciation` is the concatenation of the non-special parts, `きょーわいーてんきですね`.
The C# result was checked end to end in the player smoke tests (✅, Unity 6000.3.19f1: macOS Mono, iOS Simulator
IL2CPP, Android emulator IL2CPP, WebGL in headless Chrome; Unity 6000.0.87f1: macOS Mono, WebGL in headless
Chrome): `Pronunciation` = `きょーわいーてんきですね`, accent phrases
今日は (1, HLL) · いい (1, HL) · 天気ですね (1, HLLLLL).

For a `readings` model the same sentence gives `きょう / は / いい / てんき / です / ね`
(furigana-style: no vowel elongation, particles as written).

## Usage

### Synchronous analysis

`Analyze` runs on the calling thread. It is fine for short texts after the model is loaded;
`CreateFromFile` blocks while loading, so prefer the async variants on the main thread.

```csharp
using var analyzer = MecariAnalyzer.CreateFromFile("/path/to/mecari_prons_pitch.bin.xz");
MecariAnalysisResult r = analyzer.Analyze("東京に行きます。");
```

### Batch (parallel) analysis

```csharp
var progress = new Progress<MecariBatchProgress>(p => Debug.Log($"{p.Completed}/{p.Total}"));
IReadOnlyList<MecariAnalysisResult> results =
    await analyzer.AnalyzeBatchAsync(lines, maxConcurrency: 4, progress: progress, cancellationToken: ct);
// Results keep the input order. 0 = MecariSettings.DefaultMaxConcurrency (ProcessorCount).
```

A native call that has already started cannot be interrupted; cancellation stops new items from starting.

### Download progress, cache and offline mode

```csharp
var progress = new Progress<MecariDownloadProgress>(p => Debug.Log($"{p.Model}: {p.Fraction:P0}"));
using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.Readings, progress: progress);

MecariModelManager.Default.OfflineMode = true;   // or environment variable UMECARI_OFFLINE=1
```

Cache layout, mirrors, retries and every error kind: [docs/MODELS.md](docs/MODELS.md).

### Local file, StreamingAssets, bytes

```csharp
// A file on disk (.bin.xz or raw .bin), loaded on a background thread
using var a1 = await MecariAnalyzer.CreateFromFileAsync(path);

// StreamingAssets (works on Android/WebGL too, via UnityWebRequest)
using var a2 = await UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(
    "uMecari/mecari_prons_pitch.bin.xz");

// Raw bytes (Addressables, your own download, …) — verify them first
var spec = MecariModelCatalog.Get(MecariModel.PronsPitch);
MecariModelSource.Validate(bytes, spec);              // size + SHA256
using var a3 = MecariAnalyzer.CreateFromBytes(bytes, modelName: spec.Name);
```

On **WebGL**, ship the model in StreamingAssets and load it with `CreateFromStreamingAssetsAsync`: this is the
path verified in headless Chrome (✅). Downloading a model inside a WebGL player has not been verified (🚧).

### Accent phrases and pitch pattern

```csharp
using System.Linq;

foreach (var phrase in r.AccentPhrases)
{
    IReadOnlyList<bool> highLow = phrase.GetPitchPattern(); // true = High, per mora
    Debug.Log($"{phrase.Pronunciation} [{string.Join("", highLow.Select(h => h ? "H" : "L"))}]");
}
```

- `AccentType == 0` means **heiban** (flat). `AccentType == null` means **no accent information**
  (non-pitch model or unknown). Never treat `null` as `0`.
- `MecariPronPart.AccentType` is part-local as predicted; `MecariAccentPhrase.AccentType` is the phrase-level nucleus.

### Phonemes / prosody (TTS front-end) 🚧

```csharp
using UMecari.Phonemes;

IReadOnlyList<string> phonemes = MecariPhonemizer.ToPhonemes(r);        // phoneme sequence
IReadOnlyList<string> prosody  = MecariPhonemizer.ToProsodySymbols(r);  // phonemes + piper-plus style accent symbols
IReadOnlyList<string> fromKana = MecariPhonemizer.KanaToPhonemes("キョーワ");
```

Use a `prons_pitch` model. Phoneme set, prosody symbols and the verification status are in
[docs/PHONEMES.md](docs/PHONEMES.md).
<!-- TODO(verify): phoneme / prosody output checked against the piper-plus / uPiper reference; add a verified example output here. -->

### Kana helpers

```csharp
MecariKana.ToKatakana(r.Pronunciation);   // きょーわ… → キョーワ…
```

## Models

uMecari does not ship any model. It downloads them from the official release
[`models-20261212`](https://github.com/google/mecari/releases/tag/models-20261212) and checks
size + SHA256 compiled into `MecariModelCatalog`.

| `MecariModel` | Key | Size | Output | Pitch accent | Use it for |
|---|---|---:|---|---|---|
| `Readings` | `readings` | 15.0 MB | readings (furigana-style) | – | ruby / furigana |
| `ReadingsPitch` | `readings_pitch` | 25.9 MB | readings (furigana-style) | ✔ | furigana with accent marks |
| `Prons` | `prons` | 15.0 MB | pronunciations (TTS-style) | – | kana for TTS, smaller |
| `PronsPitch` | `prons_pitch` | 25.9 MB | pronunciations (TTS-style) | ✔ | TTS, phonemes + prosody |
| `Tenji` | `tenji` | 12.6 MB | Braille-oriented | – | Japanese Braille (optional; 🚧 not verified) |

- **readings** = furigana style: no vowel elongation, particles as written (東京 = とうきょう, は = は).
- **prons** = TTS style: vowel elongation, particles as pronounced (東京 = とーきょー, は = わ).
- Full table with SHA256, cache locations per platform, offline use and redistribution rules:
  [docs/MODELS.md](docs/MODELS.md).

The models are published by Google under the Apache License 2.0. If you **redistribute** a model
inside your app (StreamingAssets, Addressables, …) you must follow its license and keep the attribution.

## Editor tools

| Menu | What it does |
|---|---|
| **Tools > uMecari > Analyzer** | Type text, pick a model, and see tokens (UTF-16 / UTF-8 offsets), moras, accent phrases (H/L), phonemes / prosody, timing, backend and build info. **Copy JSON** copies the raw native output. |
| **Tools > uMecari > Model Manager** | Download / verify / delete cached models, toggle offline mode, see the cache folder. |
| **Tools > uMecari > Native Status** | Shows whether the native library loads, its ABI version, `build_info` JSON and which `Plugins/<platform>` binaries exist. Paste this into bug reports. |

The menu items are registered in Unity 6000.0.87f1 and 6000.3.19f1 (EditMode smoke test, ✅).
<!-- TODO(verify): Editor windows operated by hand with the native library. -->

## Samples

Import from **Package Manager > uMecari > Samples**.

| Sample | Shows |
|---|---|
| Basic Analysis | Download a model, analyze text, show pronunciation, tokens, accent phrases. |
| Pitch Accent Viewer | Mora-level H/L boxes of the lexical pitch accent; switch pitch models. |
| Furigana Demo | Ruby / furigana as plain text, HTML `<ruby>` and TextMeshPro rich text, from token offsets. |
| Batch Analysis | `AnalyzeBatchAsync` with progress bar, cancel and timing. |
| Offline Demo | Load a model from StreamingAssets without network access. |
| uPiper Integration | 🚧 Use uMecari as the Japanese phonemizer front-end for uPiper (adapter shipped as `.cs.txt`; needs uPiper). |

The first five samples compile without errors or warnings on Unity 6000.0.87f1 and 6000.3.19f1 (✅); they have
not been run yet.
<!-- TODO(verify): run the samples in Play Mode with the native library. -->

## Architecture

```
 Your code (Unity / .NET)
        │
        ▼
 UMecari  ─ Public API: MecariAnalyzer, MecariModelManager, results, MecariPhonemizer
        │
        ▼
 UMecari.Backend.IMecariBackend
        ├── NativeBackend         P/Invoke → mecari_capi (C ABI v1)        desktop / mobile
        ├── MecariWebGLBackend    DllImport("__Internal") → static wasm      WebGL (headless Chrome ✅)
        └── MockBackend           fake output, TESTS ONLY, never selected implicitly
        │
        ▼
 mecari_capi (libmecari_capi.dylib / .so / mecari_capi.dll; static .a on iOS and WebGL)
   = pymecari's C ABI implementation, built at the commit pinned in native/upstream/PYMECARI (b481dc9)
        │
        ▼
 Official Mecari C++ core (google/mecari @ 8c688b8, pinned by pymecari):
 NormalizeAndRewrite → Analyze → PredictAccents → token extraction; ICU data embedded
```

Assemblies: `UMecari.Core` (no UnityEngine; also compiled by the .NET tests), `UMecari.Runtime`
(Unity glue: download via UnityWebRequest, StreamingAssets, lifecycle), `UMecari.Editor`.
Details — threading, memory ownership, offsets, error mapping, Unity lifecycle, how the native
layer is reused from pymecari: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Related projects

- **[pymecari](https://github.com/ayutaz/pymecari)** — sibling, unofficial Python binding. uMecari builds its
  native library from pymecari's C ABI implementation at a pinned commit (`native/upstream/PYMECARI`), so both
  projects share the same binary, the same C ABI v1 (`native/include/mecari_capi/mecari_capi.h` is a copy of
  pymecari's header) and the same test corpus. Changes to the native layer are made in pymecari first.
  Platform patches that pymecari does not carry yet (currently WebGL only; the Android patch was adopted in pymecari
  `b481dc9`) are staged in this repository and listed as proposals for pymecari in [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md).
- **[uPiper](https://github.com/ayutaz/uPiper)** — Unity TTS based on piper / piper-plus. uMecari can provide
  its Japanese pronunciations and prosody symbols (🚧).
- **[google/mecari](https://github.com/google/mecari)** — the upstream project. Report model or analysis
  quality issues there; report uMecari issues here.

## Documentation

| Document | Content |
|---|---|
| [docs/API.md](docs/API.md) | API reference |
| [docs/MODELS.md](docs/MODELS.md) | Models, cache, offline use, integrity, errors |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Design, threading, memory, lifecycle, native overlay |
| [docs/PHONEMES.md](docs/PHONEMES.md) | Phonemes and prosody symbols |
| [docs/BUILDING.md](docs/BUILDING.md) | Building the native library, running tests |
| [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) | Common errors and fixes |
| [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md) | How binaries are distributed |
| [docs/CI_SETUP.md](docs/CI_SETUP.md) | CI workflows and secrets |
| [docs/ROADMAP.md](docs/ROADMAP.md) | Roadmap and known issues |
| [CHANGELOG.md](CHANGELOG.md) | Changes |

## Contributing and security

Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).
Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), not in public issues.

## License and attribution

uMecari is licensed under the [Apache License 2.0](LICENSE).
Maintainers: ayutaz, yousan.

- **Mecari** (C++ core and models) — Copyright Google LLC, Apache License 2.0,
  <https://github.com/google/mecari>. The native library is built from a pinned upstream commit
  and does not modify Mecari's inference logic.
- **pymecari** — native layer (C ABI implementation, build scripts, portability patches) and C ABI header,
  Apache License 2.0, used at the commit pinned in `native/upstream/PYMECARI`.
- The native library statically links upstream dependencies (e.g. Abseil, ICU, FlatBuffers, XZ);
  their notices are shipped with the release packages.
  <!-- TODO(verify): complete third-party notice list for the statically linked dependencies. -->

"Google" and "Mecari" are used only to identify the upstream project. This project is not endorsed by Google.
