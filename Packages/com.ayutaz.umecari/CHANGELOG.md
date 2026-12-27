# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

uMecari is an unofficial, community-maintained SDK for Google Mecari. It is not affiliated with Google.

## [Unreleased]

Target version 0.1.0. The published preview still uses the earlier package contents.

- Block scenario export when the target locale changes or reviewed IDs disappear. Reuse filtered pages across repaints and reset pagination on a new search.
- Include hidden ruby starts in JSON Lines so the standalone typewriter can distinguish literal parentheses from annotations after grade filtering.
- Avoid copying the unfiltered review on each repaint and limit work per update during incremental generation.
- Keep the standalone dialogue sample's navigation accessible by scrolling long text.
- Preserve comments and explicit flat accents when promoting the same dictionary reading.

- Preserve manual ruby per span and require a choice when switching scripts. Refresh affected dictionary matches and support grade display exceptions.
- Track braille corrections and reject stale conversions on export. Expose optional asset digests through MecariOptionalModels.GetSha256.

- Accept one explicit LTSV sentence for mcorpus or LTSV output on experimental dynamic ABI 1.9. Earlier libraries reject this operation.

- Add Scenario authoring, strict CSV and TSV, separate review files, grade filtering and a standalone dialogue sample. Add optional Localization export and dynamic readings.
- Add experimental desktop bindings for native batch, markup, alignment, foreign conversion and Japanese braille. The shipping native pin remains unchanged. The preview plugins cannot run the extended calls.
- Gate NUnit assemblies on Test Framework presence. Allow callers to opt into full cache hashing with `AlwaysVerify`.

## [0.1.0-preview.2] - 2026-12-16

### Added

- WebGL: the release package ships both static archives (`Runtime/Plugins/WebGL/libmecari_capi_webgl_em3.a` for
  Unity 6000.0–6000.4, `libmecari_capi_webgl_em4.a` for 6000.5+); `MecariWebGLPluginSelector` keeps the one of
  the editor's Emscripten line. With both installed (embedded package, 2026-12-16), Unity 6000.3.19f1 linked only
  em3 and 6000.5.11f1 only em4; a build from the installed release package is not verified yet.
- Tests: `MecariWebGLPluginSelectorTests` (EditMode, 7/7 on Unity 6000.3.19f1 and 6000.5.11f1).

## [0.1.0-preview.1] - 2026-12-15

First preview of the unofficial Unity SDK for Google Mecari (models release `models-20261212`,
native layer from pymecari `b481dc9` (pinned in `native/upstream/PYMECARI`, google/mecari `8c688b8`), C ABI v1).

### Added

- `MecariAnalyzer`: `CreateAsync` (download + verify + load), `CreateFromFile(Async)`, `CreateFromBytes`;
  `Analyze`, `AnalyzeAsync`, `AnalyzeBatchAsync` (ordered results, bounded concurrency, progress, cancellation).
  Thread-safe; after `Dispose` the native engine is destroyed once in-flight native calls return.
- Result types: `MecariAnalysisResult`, `MecariToken` (UTF-16 and UTF-8 offsets into original and normalized text),
  `MecariPronPart`, `MecariAccentPhrase` with `GetPitchPattern()` (lexical H/L per mora, not F0), `MecariModelInfo`.
- Model management: `MecariModelCatalog` (5 official models with size + SHA256), `MecariModelManager`
  (cache, atomic download, retries, HTTP range resume with the HttpClient downloader, cross-process lock, offline mode via `UMECARI_OFFLINE`),
  `MecariModelSource` (validate bytes / streams).
- Unity layer: persistentDataPath cache with `UnityWebRequestModelDownloader`, `MecariStreamingAssets`,
  `MecariUnityAnalyzer`, `MecariRuntime.ShutdownAll()` on domain reload, play mode exit and quit.
- `UMecari.Phonemes.MecariPhonemizer`: phonemes and piper-plus style prosody symbols (preview).
- Editor windows: `Tools > uMecari > Analyzer`, `Model Manager`, `Native Status`.
- Samples: Basic Analysis, Pitch Accent Viewer, Furigana Demo, Batch Analysis, Offline Demo.
  uPiper Integration is listed and in progress.
- Native plugin `mecari_capi` (C ABI v1), built from pymecari's native layer — the same library as pymecari's wheels.
  uMecari does not re-implement inference.
- `UMecari.Unity.WebGL.MecariWebGLBackend`: WebGL backend over the same C ABI, linked as a static wasm archive
  and registered automatically in WebGL players (preview). Built and run with real inference in Unity 6000.0.87f1
  and 6000.3.19f1 WebGL players in headless Chrome 159 on macOS (see `docs/WEBGL.md` in the repository).
- `MecariWebGLPluginSelector` (Editor): includes only the WebGL archive that matches the editor's Emscripten line
  (`libmecari_capi_webgl_em3.a` before Unity 6000.5, `_em4.a` from 6000.5). PluginImporter define constraints are
  ignored for static libraries, and a build with both archives failed in `emar`.

### Fixed

- WebGL players: awaits in the Unity layer resume on the captured `UnitySynchronizationContext`
  (`MecariMainThread.ContinueOnCapturedContext`, `true` only in WebGL players). With `ConfigureAwait(false)` the
  continuation went to the ThreadPool, which never runs on WebGL, and `CreateFromStreamingAssetsAsync` hung after
  fetching the model.
- Windows native library: with clang-cl, subako_nlp decoded secondary dictionary entries from the wrong offset
  (it depended on the evaluation order of function arguments), so the DLLs built from the previous pin `09bec65`
  gave wrong pronunciations for a few sentences (354/359 identical to the golden data, e.g. 今朝の気温は-5度まで
  下がった。 → のごど instead of まいなすごど). Fixed in pymecari `b481dc9`: the Windows DLLs built from it are
  byte-identical to the golden data on GitHub Actions (windows-x64 391/391, windows-arm64 359/359). Other platforms
  were not affected.

### Changed

- Native layer: pymecari `b481dc9` (was `09bec65`; C ABI unchanged). `mecari_build_info` now reports a real
  `pymecari_native_version` (e.g. `0.1.dev1+gb481dc9`, was `0.0.0+unknown`). pymecari's phonemes now follow the
  same unknown-accent and kana rules as `MecariPhonemizer`.
- Golden test data: 391 sentences per model (was 359).

### Known limitations

- Verified (locally, 2026-12-15 / 2026-12-16, macOS 26.2, Apple M4 Max, real inference, library built from `b481dc9`):
  - Editor: Unity 6000.3.19f1 and 6000.0.87f1 macOS arm64 Editor (Mono; EditMode 4/4, PlayMode 34/34 including
    `NativeBackendTests` 4/4, 0 skipped, no `error CS`), in the repository project and with the release
    `com.ayutaz.umecari-0.1.0-preview.1.tgz` installed into fresh projects; the Git URL
    `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` installed into a fresh 6000.0.87f1 project (same results).
  - Players (native libraries from the release, `0.1.dev1+gb481dc9`): macOS standalone Mono player (universal)
    on Unity 6000.3.19f1 and 6000.0.87f1, each on arm64 and on x86_64 under Rosetta; on 6000.3.19f1 IL2CPP players in
    the iOS Simulator (iOS 26.0, arm64) and on an Android arm64 emulator (API 36, 4 KB pages); WebGL players (local em3
    archive) in headless Chrome 159 on 6000.0.87f1 and 6000.3.19f1.
  - The five code samples compile on both editors (0 errors / warnings on 6000.0.87f1; checked on the previous pin;
    not run).
- WebGL: ship the model in StreamingAssets and load it with `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`
  (the verified path). Model download through `MecariModelManager` has not been run in a browser.
- `MecariToken.SemioticType` is filled when Mecari reports a semiotic class (e.g. `INTEGER`), otherwise `null`.
- Not verified yet: Windows and Linux (native libraries built and verified — smoke test and golden data — only on
  GitHub Actions, on `b481dc9`; no Unity Editor or player), standalone IL2CPP, IL2CPP players
  other than WebGL on Unity 6000.0.x, physical iOS / Android devices, 16 KB-page Android devices; for WebGL:
  browsers other than headless Chrome, real devices, Unity-side compression, Unity 6000.5+ (em4 archive; the
  archive builds on GitHub Actions, but no Unity 6000.5 player has run).

[Unreleased]: https://github.com/ayutaz/uMecari/compare/v0.1.0-preview.2...HEAD
[0.1.0-preview.2]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2
[0.1.0-preview.1]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1
