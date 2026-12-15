# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

uMecari is an unofficial, community-maintained SDK for Google Mecari. It is not affiliated with Google.

## [Unreleased]

## [0.1.0-preview.1] - Unreleased

First preview of the unofficial Unity SDK for Google Mecari (models release `models-20261212`,
native layer from pymecari `09bec65` (pinned in `native/upstream/PYMECARI`, google/mecari `8c688b8`), C ABI v1).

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

### Known limitations

- Verified (locally, 2026-12-15, macOS 26.2, Apple M4 Max, real inference):
  - Unity 6000.3.19f1: macOS arm64 Editor (Mono; EditMode 4/4, PlayMode 34/34) and a macOS standalone player
    (Mono); IL2CPP players in the iOS Simulator (iOS 26.0, arm64) and on an Android arm64 emulator (API 36,
    4 KB pages); a WebGL player in headless Chrome 159. The five code samples compile (not run).
  - Unity 6000.0.87f1: macOS arm64 Editor (Mono; 0 compile errors / warnings, EditMode 4/4, PlayMode 34/34);
    macOS standalone Mono player on arm64 and on x86_64 under Rosetta; a WebGL player in headless Chrome 159.
    The five code samples compile (not run).
- WebGL: ship the model in StreamingAssets and load it with `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`
  (the verified path). Model download through `MecariModelManager` has not been run in a browser.
- `MecariToken.SemioticType` is filled when Mecari reports a semiotic class (e.g. `INTEGER`), otherwise `null`.
- Not verified yet: Windows and Linux x86_64 (native libraries not built yet), standalone IL2CPP, IL2CPP players
  other than WebGL on Unity 6000.0.x, physical iOS / Android devices, 16 KB-page Android devices; for WebGL:
  browsers other than headless Chrome, real devices, Unity-side compression, Unity 6000.5+ (em4 archive).
  <!-- TODO(verify): update this list with the platforms verified before the release. -->

[Unreleased]: https://github.com/ayutaz/uMecari/compare/v0.1.0-preview.1...HEAD
[0.1.0-preview.1]: https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1
