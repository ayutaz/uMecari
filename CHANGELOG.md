# Changelog

All notable changes to this repository are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow
[Semantic Versioning](https://semver.org/).

uMecari is an unofficial, community-maintained Unity SDK for Google Mecari; it is not affiliated with Google.
The UPM package has its own changelog: [Packages/com.ayutaz.umecari/CHANGELOG.md](Packages/com.ayutaz.umecari/CHANGELOG.md).
This file also covers repository-level changes (native build, CI, docs, tests).

## [Unreleased]

## [0.1.0-preview.1] - Unreleased

### Added

- **Native**: the `mecari_capi` shared library (C ABI v1, `native/include/mecari_capi/mecari_capi.h`) is
  built from pymecari's native layer at the commit pinned in `native/upstream/PYMECARI`
  (pymecari `09bec65`, which pins `google/mecari@8c688b8`). uMecari reuses pymecari's native layer and
  does not re-implement inference; the library is the same as in pymecari's wheels.
- **Scripts**: `scripts/build_native.sh` (fetches the pinned pymecari, checks its upstream pin and runs
  pymecari's `scripts/build_native.py` per platform label; writes `build_info.json` and `SHA256SUMS`),
  `scripts/smoke_native.sh` (exports, dependencies, then `scripts/compat/smoke.py` via ctypes with a real model),
  `scripts/install_native.sh` (copy into `Runtime/Plugins/<platform>`), `scripts/compat/*`
  (golden data generation, comparison with the official CLI).
- **Golden data**: `tests/golden/` — shared corpus from pymecari and JSON output of the pymecari-built native
  library for `readings`, `readings_pitch`, `prons`, `prons_pitch` (359 sentences per model, macOS arm64).
- **UPM package** `com.ayutaz.umecari` `0.1.0-preview.1`: see the
  [package changelog](Packages/com.ayutaz.umecari/CHANGELOG.md).
- **Tests**: `tests/dotnet/UMecari.Core.Tests` (.NET 8, NUnit) compiling `Runtime/Core`; Unity EditMode / PlayMode tests.
- **CI** (GitHub Actions): native build (macOS / Linux manylinux_2_28 / Windows clang-cl, macOS universal via lipo),
  .NET tests, Unity tests / builds / IL2CPP, WebGL, compatibility with the official CLI, benchmarks, release.
- **WebGL**: `MecariWebGLBackend` (registered automatically in WebGL players) and `native/webgl/` building the
  same C ABI as a static wasm archive linked into the Unity player ([docs/WEBGL.md](docs/WEBGL.md)).
- **Mobile**: `native/mobile/` builds for iOS (device + simulator static libraries / xcframework) and Android
  arm64-v8a ([docs/MOBILE.md](docs/MOBILE.md)). `release.yml` also ships `android-arm64`, `ios-arm64` and
  `ios-simulator-arm64` (via `native-mobile.yml`) and its install test fails if the native backend tests are skipped.
- **Staged platform patches** for pymecari (Android gloop/Bionic, subako_nlp with clang < 18) and one WebGL build
  flag (`-DUCaseMap=UMecariUCaseMap`), listed as proposals in
  [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md).
- **WebGL fixes found by the first Unity WebGL build** ([docs/WEBGL.md](docs/WEBGL.md) §6):
  - `native/webgl/build_webgl.sh` compiles the archive with `-DUCaseMap=UMecariUCaseMap`: Unity's WebGL player
    links its own ICU 73, and ICU's unversioned C++ struct `UCaseMap` caused `wasm-ld: duplicate symbol`.
  - Unity glue: awaits resume on the captured context in WebGL players
    (`MecariMainThread.ContinueOnCapturedContext`); `CreateFromStreamingAssetsAsync` hung there because a
    `ConfigureAwait(false)` continuation was queued to the ThreadPool, which never runs on WebGL.
  - `MecariWebGLPluginSelector` (Editor) includes only the em3 or em4 archive that matches the editor's
    Emscripten line; PluginImporter define constraints are ignored for static libraries, and both archives
    reaching `emar` failed the build.
  - `native/webgl/install_webgl.sh`: `UNITY_EMSCRIPTEN=X.Y.Z-git` (Unity's upstream snapshot) maps to release
    `X.Y.(Z-1)`, so `3.1.39-git` accepts the archive built with 3.1.38.
- **Docs**: README (en / ja), CONTRIBUTING, SECURITY, CLAUDE.md, `docs/` (API, architecture, models, phonemes,
  building, mobile, WebGL, troubleshooting, distribution, CI setup, benchmarks, roadmap).

### Verified

Locally on 2026-12-15, macOS 26.2, Apple M4 Max, library built from pymecari `09bec65` (google/mecari `8c688b8`),
unless stated otherwise. Full list: [README — Status](README.md#status).

- Native library: `macos-arm64` (5,208,248 B, 12 exports, minimum macOS 11.0) + smoke test; `macos-x86_64`
  (5,413,984 B) + smoke test under Rosetta; universal dylib (`lipo`, 10,631,352 B). Identical results after the pin bump.
- Native library, Linux aarch64 (Docker `manylinux_2_28_aarch64` on the Mac, previous pin `e574794`):
  5,990,992 B, 12 exports, GLIBC 2.27 / GLIBCXX 3.4.21, smoke test OK.
- Android arm64-v8a `.so` (4,117,216 B, NDK 28.2, API 24, 16 KB alignment) emulator smoke test; iOS device / simulator
  static libraries + xcframework, iOS Simulator C smoke test.
- Golden data: 4 models × 359 sentences, byte-identical between the previous and the current pin.
- Compatibility with the official CLI (Linux aarch64, Docker): all 4 models, 379 lines compared, pronunciation /
  accent nucleus / phrase boundaries / normalized text 379/379, exact tokenization 377/379 (2 tolerated
  normalization-expanded merges, `㈱`).
- Parity with pymecari's Python conversion: 1,443 cases identical.
- .NET tests (real library + models): 1,980 tests, 1,978 passed, 2 skipped, 0 failed. GitHub Actions ".NET Tests"
  (ubuntu-24.04) and `dotnet format` succeeded once (commit `4ea2797`).
- Unity 6000.3.19f1 Editor (macOS arm64, Mono): EditMode 4/4, PlayMode 34/34 (including real native inference),
  0 skipped. Five code samples compile without errors or warnings (not run).
- Unity 6000.0.87f1 Editor (macOS arm64, Mono; Test Framework 1.6.0): project, tests and five samples compile with
  0 errors / 0 warnings (samples not run); EditMode 4/4, PlayMode 34/34 (including real native inference), 0 skipped.
  macOS standalone Mono player (universal) on arm64 and on x86_64 under Rosetta: native backend, real inference,
  same output as on 6000.3.19f1.
- Players (Unity 6000.3.19f1, real `prons_pitch` model, native backend): macOS standalone (Mono), iOS IL2CPP in the
  iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64), Android IL2CPP (APK 19,095,589 B, arm64-v8a, minSdk 25 / target 36)
  on an arm64 emulator (API 36, 4 KB pages): `今日はいい天気ですね。` → `きょーわいーてんきですね`.
  See [docs/MOBILE.md](docs/MOBILE.md).
- WebGL static wasm archive (upstream Emscripten 3.1.38 / 4.0.19): node output byte-identical to native (16/16).
- Unity WebGL players (IL2CPP, no threads, em3 archive, compression disabled) on Unity 6000.3.19f1 and 6000.0.87f1,
  served locally and run in headless Chrome 159 on macOS: backend `webgl`, real inference, output identical to the
  native golden data; model loaded from StreamingAssets. Both editors bundle Emscripten 3.1.39-git (not
  "3.1.38-unity" as earlier docs said); the archive built with upstream emsdk 3.1.38 links. Sizes and timings:
  [docs/WEBGL.md](docs/WEBGL.md) §6.
- Local release dry run (nothing published): the staged package (macOS universal + Android + iOS device / simulator
  plugins, 178 files) installed into fresh Unity 6000.3.19f1 projects via a `file:` folder, a `git+file://` `upm/v*`
  tag and the `.tgz` (19.06 MB) with 0 errors, real inference and package tests EditMode 4/4, PlayMode 21/21
  (before later test additions).

### Changed

- The native pin moved from pymecari `e5747941` to `09bec65` (Windows support; the C ABI header is identical;
  google/mecari stays at `8c688b8`).
- The earlier uMecari-only proof-of-concept native library was removed before any release and replaced by
  pymecari's native layer. With it, `mecari_engine_analyze_corpus` is implemented and `semiotic_type` is
  reported when upstream provides it. Golden data was regenerated with the pymecari-built library.

### Known limitations

- The official Mecari CLI does not build on macOS (gloop fibers).
- `mecari_build_info` reports `pymecari_native_version: 0.0.0+unknown` (pymecari limitation).
- Not built yet: Linux x86_64, Windows x64, Windows arm64; Linux aarch64 not rebuilt on `09bec65`.
- CI: the Unity Editor workflows are manual-only (they need the Unity license secrets, not configured); push / PR
  run license-free checks only;
  Native Build, Compatibility and Native Mobile have not completed on GitHub yet.
- Not verified yet: IL2CPP players other than WebGL on Unity 6000.0.x, standalone IL2CPP (macOS / Windows / Linux),
  Windows / Linux Editor and players, physical iOS / Android devices, 16 KB-page Android devices,
  compatibility with OpenJTalk full-context labels.
- WebGL, not verified yet: browsers other than headless Chrome, mobile browsers and real devices, Unity-side gzip /
  Brotli builds, model download and caching through the model manager in a browser (ship the model in
  StreamingAssets), Unity 6000.5+ (em4 archive), and `webgl.yml` on GitHub (not run yet; needs the Unity license secrets).
  <!-- TODO(verify): fill in the CI run URLs and any newly verified platforms before tagging the release. -->

[Unreleased]: https://github.com/ayutaz/uMecari/compare/v0.1.0-preview.1...HEAD
[0.1.0-preview.1]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1
