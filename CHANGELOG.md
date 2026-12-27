# Changelog

All notable changes to this repository are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow
[Semantic Versioning](https://semver.org/).

uMecari is an unofficial, community-maintained Unity SDK for Google Mecari; it is not affiliated with Google.
The UPM package has its own changelog: [Packages/com.ayutaz.umecari/CHANGELOG.md](Packages/com.ayutaz.umecari/CHANGELOG.md).
This file also covers repository-level changes (native build, CI, docs, tests).

## [Unreleased]

Target 0.1.0. Publication and native host checks are pending.

- Block scenario export when the target locale changes or reviewed IDs disappear. Reuse filtered pages across repaints and reset pagination on a new search.
- Include hidden ruby starts in JSON Lines so the standalone typewriter can distinguish literal parentheses from annotations after grade filtering.
- Reuse unfiltered reviews during repaint. Yield during cached scans and avoid an additional Editor update after asynchronous analysis. Keep checkpoint intervals intact on sparse changes.
- Scroll long dialogue independently of navigation in the SDK-free sample.
- Check an exact local archive through upgrade, rollback and sample reimport. Sample managed and Unity allocations across repeated localization refreshes.

- Preserve TSV comments and explicit accent values when promoting an unchanged reading. Append changed readings after preview and keep controls reachable in narrow Scenario windows.
- Exercise cache contention, catalog recovery, repeated localization requests and constrained TMP layouts.

- Keep the last verified model if replacing a download fails. When atomic replacement is unavailable, choose a new model directory.
- Match scenario dictionary changes only in eligible text. Recompute earlier row fingerprints and keep IVS and combining marks with their bases. Reject blank column names.
- Improve typewriter handling of joined emoji and halfwidth kana. Report complex Smart String fallbacks in the optional Localization sample.
- Add desktop consumer checks, interrupted-save probes and phrase-level temperature regression checks. See [authoring acceptance](docs/AUTHORING_ACCEPTANCE.md).

- Preserve manual ruby per span and require a choice when switching scripts. Refresh affected dictionary matches and support grade display exceptions.
- Track braille corrections and reject stale conversions on export. Expose optional asset digests through MecariOptionalModels.GetSha256.

- Accept one explicit LTSV sentence for mcorpus or LTSV output on experimental dynamic ABI 1.9. Earlier libraries reject this operation.

- Add Scenario authoring, strict CSV and TSV, separate review files, grade filtering and a standalone dialogue sample. Add optional Localization export and dynamic readings.
- Add experimental desktop bindings for native batch, markup, alignment, foreign conversion and Japanese braille. The shipping native pin remains unchanged. The preview plugins cannot run the extended calls.
- Gate NUnit assemblies on Test Framework presence. Allow callers to opt into full cache hashing with `AlwaysVerify`.
- Verify release archives, fixed Git trees, native revisions, result identities and optional expected UPM digest.

## [0.1.0-preview.2] - 2026-12-16

### Added

- **Release**: `release.yml` builds the WebGL static archives (Emscripten 3.1.38 and 4.0.19, through
  `native-webgl.yml`), checks each `build_info.json` (pymecari pin, ABI 1, exact Emscripten version, archive
  SHA256) and ships both in the package (`Runtime/Plugins/WebGL/libmecari_capi_webgl_em{3,4}.a`) and as
  `umecari-native-webgl-em<version>-v<version>.zip`. Not run on GitHub yet.
- **CI**: `upm-publish.yml` publishes the `upm` branch and `upm/v<version>` tag from an existing release's tarball
  (or the `release-assets` artifact of a release run) without rebuilding; the push logic is shared with
  `release.yml` in `scripts/ci/publish_upm_branch.sh` (refuses an existing tag, never force-pushes). Not run yet.
- **CI**: `player-run.yml` (manual, no Unity license) runs locally built Windows / Linux players from a
  `player-check-*` draft release on GitHub-hosted runners; `scripts/ci/stage_player.sh`,
  `scripts/ci/player_run.py`, [docs/PLAYER_CHECKS.md](docs/PLAYER_CHECKS.md).
- **Benchmarks**: `benchmarks/run_local_formal.sh` (1 warm-up + 5 passes, best of 3 rounds, load check,
  environment record); the harness records the library's SHA256 and `build_info.json`; `umecari-runner/1` schema
  for Unity runners. First formal results on pin `b481dc9`: `benchmarks/results/*-20261216.*`
  ([docs/BENCHMARKS.md](docs/BENCHMARKS.md)).
- **Demo**: bench mode for the Unity smoke runner (`MecariBenchRunner`; `-umecariBench <corpus.tsv>` on desktop,
  `?umecariBench=1` on WebGL, a trigger file on Android / iOS); optional bench input in `webgl.yml`.
- **Tests**: EditMode tests for `MecariWebGLPluginSelector` (7).

### Fixed

- `benchmark.yml` runs the real harness (`benchmarks/run_ci.sh`); it passed BenchmarkDotNet arguments that the
  custom runner rejects.
- `native-webgl.yml`: the build log artifact is `log-native-webgl-em<version>`, so it no longer matches
  `release.yml`'s `native-*` download pattern.
- `player-run.yml`: files are hashed through stdin (Windows `sha256sum` escaping); Linux players run under
  `xvfb-run`.

### Verified

2026-12-16, macOS 26.2, Apple M4 Max, pin `b481dc9`, develop `a6f81e1`, embedded package, the
`v0.1.0-preview.1` native libraries. Details: [docs/STATUS.md](docs/STATUS.md).

- Unity 6000.3.19f1 Editor: EditMode 11/11, PlayMode 34/34, 0 skipped.
- Unity 6000.5.11f1 (first run): import with 0 `error CS` and 0 API Updater changes; EditMode 11/11, PlayMode 34/34;
  macOS Mono and IL2CPP players (arm64, x86_64 under Rosetta); WebGL with the em4 archive (Emscripten 4.0.20-git,
  *WebAssembly 2023* on and off) in headless Chromium.
- macOS IL2CPP players on 6000.3.19f1 (arm64, x86_64 under Rosetta).
- WebGL with both archives installed: 6000.3.19f1 linked only em3, 6000.5.11f1 only em4.
- Windows x64 Mono, Linux x86_64 Mono and Linux x86_64 IL2CPP players (6000.3.19f1, built on macOS) run on
  GitHub-hosted runners with `player-run.yml` ([run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768)).
- Not verified yet: WebGL from an installed `.tgz` / Git URL (checked before publishing this release; see
  [docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md)).

## [0.1.0-preview.1] - 2026-12-15

### Added

- **Native**: the `mecari_capi` shared library (C ABI v1, `native/include/mecari_capi/mecari_capi.h`) is
  built from pymecari's native layer at the commit pinned in `native/upstream/PYMECARI`
  (pymecari `b481dc9`, which pins `google/mecari@8c688b8`). uMecari reuses pymecari's native layer and
  does not re-implement inference; the library is the same as in pymecari's wheels.
- **Scripts**: `scripts/build_native.sh` (fetches the pinned pymecari, checks its upstream pin and runs
  pymecari's `scripts/build_native.py` per platform label; writes `build_info.json` and `SHA256SUMS`),
  `scripts/smoke_native.sh` (exports, dependencies, then `scripts/compat/smoke.py` via ctypes with a real model),
  `scripts/install_native.sh` (copy into `Runtime/Plugins/<platform>`), `scripts/compat/*`
  (golden data generation, comparison with the official CLI, `check_golden.py`: the library's analysis JSON must be
  byte-identical to `tests/golden/prons_pitch.jsonl`; run in every Native Build verify job and in macos-universal).
- **Golden data**: `tests/golden/` — shared corpus from pymecari and JSON output of the pymecari-built native
  library for `readings`, `readings_pitch`, `prons`, `prons_pitch` (391 sentences per model, macOS arm64; corpus
  synced with pymecari `b481dc9`).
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
- **Staged platform patch** for pymecari (subako_nlp with clang < 18, WebGL) and one WebGL build
  flag (`-DUCaseMap=UMecariUCaseMap`), listed as proposals in
  [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md). The Android gloop/Bionic patch staged
  earlier (`native/mobile/patches/0200-android-gloop-bionic.patch`) was removed: pymecari `b481dc9` carries it.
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

On 2026-12-15 / 2026-12-16, locally on macOS 26.2 (Apple M4 Max) or on GitHub-hosted runners where a run is linked.
Items marked **(b481dc9)** were run with the library built from the current pin, pymecari `b481dc9` (google/mecari
`8c688b8`); the others with the previous pin `09bec65`, unless stated otherwise. Full list: [docs/STATUS.md](docs/STATUS.md).

- **(b481dc9)** Native library `macos-arm64` (5,208,552 B, 12 exports, minimum macOS 11.0) + smoke test; output
  byte-identical to `tests/golden` (4 models × 391) and its `mcorpus` output to pymecari's `tests/data/golden`
  (4 models × 391).
- **(b481dc9)** Native library `macos-x86_64` (5,414,288 B) and universal dylib (`lipo`, 10,631,656 B): output
  byte-identical to `tests/golden` (4 models × 391), x86_64 under Rosetta and the universal dylib's arm64 slice.
- **(b481dc9)** GitHub Actions *Native Build* ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185),
  commit `ff728ea`): every label built and verified — exactly the 12 exports (strict; Linux exports nothing else),
  dependency check, real-model ctypes smoke and `check_golden.py` (`prons_pitch` byte-identical to `tests/golden`,
  391/391): Linux x86_64 5,818,824 B / aarch64 5,991,768 B (`manylinux_2_28`, at most GLIBC_2.27 / GLIBCXX_3.4.21),
  Windows x64 4,761,088 B (clang-cl 22.1.3, static CRT), macOS arm64 5,177,128 B, macOS x86_64 5,399,384 B,
  universal 10,600,232 B (arm64 slice checked). Windows arm64 (opt-in,
  [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`, same pin):
  4,412,928 B, 12 exports, smoke OK, golden 359/359 (the corpus had 359 sentences then). `mecari_build_info` reports
  `0.1.dev1+gb481dc9` on every label.
- Native library, Linux aarch64, locally (Docker `manylinux_2_28_aarch64` on the Mac, earlier pin `e574794`):
  5,990,992 B, 12 exports, GLIBC 2.27 / GLIBCXX 3.4.21, smoke test OK.
- Android arm64-v8a `.so` (4,117,216 B, NDK 28.2, API 24, 16 KB alignment) emulator smoke test; iOS device / simulator
  static libraries + xcframework, iOS Simulator C smoke test (earlier pins, local). **(b481dc9)** GitHub Actions
  *Native Mobile* ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)), the first build
  without the removed 0200 staging patch: Android arm64-v8a `.so` ELF checks with every LOAD segment aligned to at
  least 16 KB (static checks only); iOS arm64 device + simulator, `capi_smoke` in the iOS Simulator with the real model
  (`engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → ^きょ!ー). Not rebuilt locally on `b481dc9`.
- **(b481dc9)** Golden data: 4 models × 391 sentences (+32 number / dash sentences); the first 359 records are
  unchanged from the previous pin.
- **(b481dc9)** Compatibility with the official CLI (GitHub Actions *Compatibility*,
  [run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146), Linux x86_64, 391-sentence corpus):
  all 4 models, 411 comparison units per model, 0 differences; tokenization / pronunciation / accent nucleus / phrase
  boundaries / normalized text 411/411, exact tokenization 409/411 (2 tolerated normalization-expanded merges, `㈱`),
  14 skipped. Earlier (Linux aarch64, Docker, pin `e574794`): 379/379, exact tokenization 377/379.
- **(b481dc9)** Parity with pymecari's Python conversion: 1,584 cases identical (pymecari unit data 4 + golden
  391 × 4 models + 16 accent-information edge cases); the only difference left is representational
  ([docs/PHONEMES.md](docs/PHONEMES.md#differences-from-pymecari)).
- **(b481dc9)** .NET tests (real library + models): 2,141 tests, 2,139 passed, 2 skipped, 0 failed. GitHub Actions
  *.NET Tests* ([run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869)): green; *Test
  (ubuntu-24.04)* 2,141 total, 2,094 passed, 47 skipped (no native library / models), 0 failed; *Native-backed tests
  (linux-x86_64)* against the CI-built library with real models green (only the real-download test skipped).
  *Unity Compile* ([run 49530651853](https://github.com/ayutaz/uMecari/actions/runs/49530651853)) green.
- **(b481dc9)** Unity 6000.3.19f1 and 6000.0.87f1 Editor (macOS arm64, Mono, real models, `macos-arm64` library
  from `b481dc9`): EditMode 4/4, PlayMode 34/34 (including `NativeBackendTests` 4/4 with real native inference),
  0 skipped, no `error CS`. On the previous pin: five code samples compile without errors or warnings on both
  editors (not run); Test Framework 1.6.0 on 6000.0.87f1.
- **(b481dc9)** Release workflow ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506),
  tag `v0.1.0-preview.1`): every native label built and verified, package built, license-free package verification,
  draft GitHub Release created. Its Unity install test was skipped (no Unity license secret). After the manual checks
  below, the release was published as a GitHub **pre-release** on 2026-12-16 with the artifacts of that run unchanged.
  The `upm` branch / `upm/v0.1.0-preview.1` tag were pushed by hand from that run's staged package (artifact
  `upm-package`, identical to the `.tgz` content) instead of re-running the workflow.
- **(b481dc9)** Players (2026-12-16) with the release's native artifacts (checked against its `SHA256SUMS`,
  `0.1.dev1+gb481dc9`), real `prons_pitch` model, native backend, `isRealInference` true: macOS standalone Mono
  player (universal) on Unity 6000.3.19f1 and 6000.0.87f1, each on arm64 and on x86_64 under Rosetta; on 6000.3.19f1
  iOS IL2CPP in the iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1) and Android IL2CPP (arm64-v8a) on an
  arm64 emulator (API 36, 4 KB pages). Each returned `今日はいい天気ですね。` → `きょーわいーてんきですね`, accent phrases
  今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL). See [docs/MOBILE.md](docs/MOBILE.md).
- **(b481dc9)** The release's `com.ayutaz.umecari-0.1.0-preview.1.tgz` (checked against `SHA256SUMS`) installed
  into fresh Unity 6000.0.87f1 and 6000.3.19f1 projects (2026-12-16): package tests with real models EditMode 4/4,
  PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, no `error CS`. The Git URL
  `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` installed from GitHub into a fresh 6000.0.87f1
  project: same results.
- WebGL static wasm archive (upstream Emscripten 3.1.38 / 4.0.19): node output byte-identical to native (16/16)
  (previous pin). **(b481dc9)** 3.1.38 archive rebuilt locally (`libmecari_capi_webgl.a` 19,217,190 B), node smoke OK
  (今朝の気温は-5度まで下がった。 → けさのきおんわまいなすごどまでさがった). GitHub Actions *Native WebGL*
  ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) built the 3.1.38 and 4.0.19 archives
  and passed the node smoke test and the `UCaseMap` symbol check. The 16/16 comparison was not repeated on `b481dc9`.
- **(b481dc9)** Unity WebGL players (2026-12-16; IL2CPP, no threads, the local em3 archive built on `b481dc9`,
  compression disabled) on Unity 6000.3.19f1 and 6000.0.87f1, served from 127.0.0.1 and run in headless Chrome 159 on
  macOS: backend `webgl`, `isRealInference` true, same output as the players above; model loaded from StreamingAssets. Both editors bundle Emscripten 3.1.39-git (not
  "3.1.38-unity" as earlier docs said); the archive built with upstream emsdk 3.1.38 links. Sizes and timings:
  [docs/WEBGL.md](docs/WEBGL.md) §6.
- Local release dry run (nothing published): the staged package (macOS universal + Android + iOS device / simulator
  plugins, 178 files) installed into fresh Unity 6000.3.19f1 projects via a `file:` folder, a `git+file://` `upm/v*`
  tag and the `.tgz` (19.06 MB) with 0 errors, real inference and package tests EditMode 4/4, PlayMode 21/21
  (before later test additions).

### Changed

- The native pin moved from pymecari `e5747941` to `09bec65` (Windows support) and then to `b481dc9`
  (the C ABI header is identical; google/mecari stays at `8c688b8`). pymecari `b481dc9` contains uMecari's
  proposals ([docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md)): the Android gloop/Bionic fix,
  `pymecari_native_version` filled outside wheels, the phoneme rules for unknown accent / extra kana / marks of
  phoneme-less moras, and `-Wl,-z,start-stop-visibility=hidden` on Linux (the `__start_pb_defaults` /
  `__stop_pb_defaults` exports are gone; the Native Build verify no longer tolerates them).
- `native/webgl/build_webgl.sh` adds its `subako_nlp_clang17.patch` to the subako_nlp `git_override` patch list
  that pymecari `b481dc9` already sets (its `patches/0005`) instead of adding a second `patches` keyword.
- `tests/golden` corpus synced with pymecari `b481dc9` (359 → 391 sentences) and regenerated from the real
  library; pymecari parity data regenerated.
- The earlier uMecari-only proof-of-concept native library was removed before any release and replaced by
  pymecari's native layer. With it, `mecari_engine_analyze_corpus` is implemented and `semiotic_type` is
  reported when upstream provides it. Golden data was regenerated with the pymecari-built library.

### Fixed

- **Windows native library**: subako_nlp's `EntryDecoder` depended on the evaluation order of function arguments;
  with clang-cl (MSVC ABI, right to left) secondary dictionary entries were decoded from the wrong offset. The
  Windows DLLs built from the previous pin `09bec65` were affected: the golden comparison on Windows x64
  ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)) found 354/359 `prons_pitch`
  sentences identical (e.g. 今朝の気温は-5度まで下がった。 gave のごど instead of まいなすごど; `03-1234-5678` lost its
  pauses; ™ was read とれーどまーく instead of とーろくしょーひょー; 東京―大阪 gave no pron). Fixed by pymecari
  `b481dc9` (its `patches/0005`): on `b481dc9` windows-x64 is 391/391
  ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) and windows-arm64 359/359
  ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). Linux, macOS, Android, iOS and
  WebGL (Itanium C++ ABI) were not affected.

### Known limitations

- The official Mecari CLI does not build on macOS (gloop fibers).
- Linux x86_64 / aarch64 and Windows x64 / arm64 were built and verified (smoke + golden) only on GitHub Actions;
  no Unity Editor or player has run there. Android and iOS were built on `b481dc9` only on GitHub Actions and in the
  Release workflow (their artifacts then ran in the IL2CPP players above); not rebuilt locally.
  <!-- TODO(verify): local Android / iOS rebuild on b481dc9; em4 node 16/16 comparison on b481dc9. -->
- CI: the Unity Editor workflows are manual-only (they need the Unity license secrets, not configured); push / PR
  run license-free checks only.
- Not verified yet: IL2CPP players other than WebGL on Unity 6000.0.x, standalone IL2CPP (macOS / Windows / Linux),
  Windows / Linux Editor and players, physical iOS / Android devices, 16 KB-page Android devices, Unity 6000.5,
  compatibility with OpenJTalk full-context labels.
- WebGL, not verified yet: browsers other than headless Chrome, mobile browsers and real devices, Unity-side gzip /
  Brotli builds, model download and caching through the model manager in a browser (ship the model in
  StreamingAssets), Unity 6000.5+ (em4 archive), and `webgl.yml` on GitHub (not run yet; needs the Unity license secrets).

[Unreleased]: https://github.com/ayutaz/uMecari/compare/v0.1.0-preview.2...HEAD
[0.1.0-preview.2]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2
[0.1.0-preview.1]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1
