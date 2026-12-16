# uMecari

uMecari is an **unofficial, community-maintained** Unity SDK for
[Mecari](https://github.com/google/mecari), Google's Japanese reading, pronunciation and
lexical pitch-accent predictor. It wraps the official Mecari C++ core through a small C ABI
(`mecari_capi`) and exposes a C# API for Unity.

- uMecari is **not** an official Google product and is not endorsed by Google.
- The Mecari models are published by the Mecari project in its GitHub releases
  (release `models-20261212`). They are **not redistributed** in this package: uMecari
  downloads them on demand (or you ship them yourself, see [Offline use](#offline-use-and-streamingassets)).
- Mecari predicts **lexical** pitch accent (where the accent nucleus is in a word / accent
  phrase, Tokyo dialect rules). It is **not** an F0 (acoustic pitch contour) estimator.
- Mecari does not predict part-of-speech or lemma; uMecari therefore has no such fields.

## Requirements

- Unity **6000.0** or later. Tested on Unity 6000.0.87f1 and 6000.3.19f1 (macOS; see [Platforms](#platforms)).
- A platform with a native `mecari_capi` binary (see [Platforms](#platforms)).
- Network access the first time a model is used, unless you provide the model files yourself.

## Installation

> Native binaries are **not** in the source tree. They are shipped only in release packages
> (the `upm` branch / `upm/vX.Y.Z` tags and the GitHub Release `.tgz`), for macOS (universal), Windows x64,
> Linux x86_64, Android arm64-v8a and iOS (device + simulator).
> See [DISTRIBUTION.md](https://github.com/ayutaz/uMecari/blob/main/docs/DISTRIBUTION.md).

### Git URL with native binaries (✅ `0.1.0-preview.1`)

1. Open **Window > Package Manager**.
2. Click **+ > Add package from git URL...**.
3. Enter:

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1
```

Or add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1"
  }
}
```

Installed from GitHub into a fresh Unity 6000.0.87f1 project (macOS 26.2, Apple M4 Max, 2026-12-16): package tests
with real models EditMode 4/4, PlayMode 34/34, 0 skipped, no `error CS`. Other Unity versions not tried from GitHub yet.

### Tarball (✅ `0.1.0-preview.1`)

Download `com.ayutaz.umecari-<version>.tgz` from the
[GitHub Releases](https://github.com/ayutaz/uMecari/releases) and use **+ > Add package from tarball...**.
The `0.1.0-preview.1` tarball was installed into fresh Unity 6000.0.87f1 and 6000.3.19f1 projects (macOS, 2026-12-16):
EditMode 4/4, PlayMode 34/34, 0 skipped, no `error CS`.

### Source tree (developers, no native binaries)

```
https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari
```

This installs only the C# sources. Build the native library and copy it into `Runtime/Plugins/<platform>/`
([BUILDING.md](https://github.com/ayutaz/uMecari/blob/main/docs/BUILDING.md)); otherwise creating an analyzer
throws `MecariNativeException`.

### OpenUPM (planned)

OpenUPM distribution is **planned** (⏳) and not available yet.

## Quick start

```csharp
using UMecari;
using UnityEngine;

public sealed class MecariQuickStart : MonoBehaviour
{
    private MecariAnalyzer _analyzer;

    private async void Start()
    {
        // Downloads (first run only), verifies (SHA256) and loads the model.
        _analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);

        // Runs off the main thread.
        MecariAnalysisResult result = await _analyzer.AnalyzeAsync("今日はいい天気ですね。");

        Debug.Log(result.Pronunciation);                       // hiragana
        Debug.Log(MecariKana.ToKatakana(result.Pronunciation)); // katakana

        foreach (MecariToken token in result.Tokens)
            Debug.Log($"{token.Surface} -> {token.Pronunciation}");

        foreach (MecariAccentPhrase phrase in result.AccentPhrases)
            Debug.Log($"{phrase.Text}: {phrase.Pronunciation} accent={phrase.AccentType}");
    }

    private void OnDestroy()
    {
        _analyzer?.Dispose();
    }
}
```

### Readings vs. pronunciations

Choose the model according to what you need:

| Model | Key | Output | Pitch accent | Typical use |
|---|---|---|---|---|
| `MecariModel.Readings` | `readings` | Readings (東京 = とうきょう, は = は) | No | Furigana / ruby |
| `MecariModel.ReadingsPitch` | `readings_pitch` | Readings | Yes | Furigana with accent marks |
| `MecariModel.Prons` | `prons` | Pronunciations (東京 = とーきょー, は = わ) | No | TTS front-end |
| `MecariModel.PronsPitch` | `prons_pitch` | Pronunciations | Yes | TTS front-end with prosody |
| `MecariModel.Tenji` | `tenji` | Braille-oriented pronunciations (partial elongation) | No | Japanese Braille (optional model) |

All output kana are **hiragana**, as produced by Mecari. Use `MecariKana.ToKatakana` /
`MecariKana.ToHiragana` to convert.

## API overview

All public types live in the `UMecari` namespace (phonemes in `UMecari.Phonemes`,
backends in `UMecari.Backend`).

### MecariAnalyzer

| Member | Description |
|---|---|
| `CreateAsync(MecariModel, MecariSettings?, IProgress<MecariDownloadProgress>?, CancellationToken)` | Ensures the model is cached (download + SHA256 verification) and loads it. |
| `CreateFromFileAsync(string path, ...)` / `CreateFromFile(string path, ...)` | Loads a model file (`.bin.xz` or raw `.bin`). |
| `CreateFromBytes(byte[] / ReadOnlySpan<byte>, MecariSettings?, string? modelName)` | Loads a model from memory (bytes are copied). |
| `Analyze(string)` | Synchronous analysis. Thread-safe. |
| `AnalyzeAsync(string, CancellationToken)` | Analysis on a worker thread. |
| `AnalyzeBatchAsync(IEnumerable<string>, int maxConcurrency, IProgress<MecariBatchProgress>?, CancellationToken)` | Parallel analysis; results keep the input order. `MecariBatchProgress` has `Completed` / `Total`. |
| `ModelInfo` | `MecariModelInfo`: `Name`, `Release`, `Sha256`, `Path`, `PronType`, `ModelKind`, `HasPitchAccent`. |
| `Backend` | The `IMecariBackend` in use (`Name`, `IsRealInference`, `AbiVersion`, ...). |
| `IsDisposed`, `Dispose()` | Releases the native engine. |

### MecariSettings

| Property | Default | Description |
|---|---|---|
| `MaxDecompressedBytes` | `0` (native default, 512 MiB) | Upper bound for decompressing a `.bin.xz` model. |
| `KeepRawJson` | `false` | Keep the raw native JSON in `MecariAnalysisResult.RawJson` (debugging). |
| `DefaultMaxConcurrency` | `Environment.ProcessorCount` | Used by `AnalyzeBatchAsync` when `maxConcurrency` is 0. |
| `Backend` | `null` (platform default) | Backend override. The test-only `MockBackend` is never selected implicitly. |
| `ModelManager` | `null` (`MecariModelManager.Default`) | Model cache/downloader to use. |

### MecariModelManager and MecariModelCatalog

`MecariModelCatalog` lists the five official models of release **`models-20261212`**
(`MecariModelCatalog.Release`). Four are *required* (`readings`, `readings_pitch`, `prons`,
`prons_pitch`); `tenji` is optional. Each `MecariModelSpec` has `Model`, `Name`, `FileName`,
`Sha256`, `SizeBytes`, `Url`, `Release`, `PronType`, `HasPitchAccent`, `IsRequired`.

| Model | File | Size |
|---|---|---|
| readings | `mecari_readings.bin.xz` | ~15.0 MB |
| readings_pitch | `mecari_readings_pitch.bin.xz` | ~25.9 MB |
| prons | `mecari_prons.bin.xz` | ~15.0 MB |
| prons_pitch | `mecari_prons_pitch.bin.xz` | ~25.9 MB |
| tenji | `mecari_tenji.bin.xz` | ~12.6 MB |

`MecariModelManager` downloads, caches and verifies these files:

```csharp
MecariModelManager manager = MecariModelManager.Default;
bool cached = manager.IsCached(MecariModel.PronsPitch);          // cheap: file exists with expected size
string path = await manager.EnsureModelAsync(MecariModel.PronsPitch, progress);
bool ok = await manager.VerifyAsync(MecariModel.PronsPitch);    // full SHA256 check
manager.Delete(MecariModel.PronsPitch);
```

Downloads are written to a `.partial` file, checked against the expected size and SHA256,
and only then moved into place, so a cached model file is never half-written.

### Results

`MecariAnalysisResult`

| Field | Description |
|---|---|
| `Text` | The original input. |
| `NormalizedText`, `HasNormalizationChanges` | Text after Mecari's input normalization. |
| `HasPitchAccent` | Whether the model predicts pitch accent. |
| `Tokens` | `IReadOnlyList<MecariToken>`. |
| `AccentPhrases` | `IReadOnlyList<MecariAccentPhrase>`; **empty** for models without pitch accent. |
| `Pronunciation` | Concatenated reading/pronunciation (hiragana, special parts skipped). |
| `TrailingWhitespace` | Original text after the last token. |
| `Model` | `MecariModelInfo` of the producing model. |
| `RawJson` | Raw native JSON when `KeepRawJson` is enabled. |

`MecariToken`: `Index`, `Surface`, `NormalizedSurface`, `LeadingWhitespace`, `Start`/`End`,
`Utf8Start`/`Utf8End`, `NormalizedStart`/`NormalizedEnd`,
`NormalizedUtf8Start`/`NormalizedUtf8End`, `IsSemiotic`, `SemioticType` (e.g. `INTEGER`),
`PronParts`, `Pronunciation`.

`MecariPronPart`: `Pronunciation`, `Moras`, `IsSpecial` (`∅`, `*`, `sil*`),
`IsForeignScript`, `HasAccent`, `PhraseStart`, `AccentType` (part-local nucleus; `0` = heiban,
`null` = no information — never treat `null` as `0`).

`MecariAccentPhrase`: `Index`, `Text`, `Pronunciation`, `Moras`, `MoraCount`, `AccentType`
(1-based mora after which the pitch falls; `0` = heiban; `null` = unknown), `Start`/`End`,
`TokenIndices`, `Parts`, and `GetPitchPattern()` (lexical high/low per mora, Tokyo rule).

#### Offsets: UTF-16 vs. UTF-8

- `Start` / `End` (tokens and accent phrases) are **UTF-16 code unit indices** into
  `Text`, i.e. ordinary C# string indices: `token.Surface == result.Text.Substring(token.Start, token.End - token.Start)`.
- `Utf8Start` / `Utf8End` are the **UTF-8 byte offsets** reported by the native library,
  useful when interoperating with native or Python tooling.
- The `Normalized*` variants refer to `NormalizedText`.

### MecariPhonemizer (`UMecari.Phonemes`)

| Method | Description |
|---|---|
| `ToPhonemes(MecariAnalysisResult)` | Phoneme sequence for a (prons) result. |
| `KanaToPhonemes(string kana)` | Phonemes for a kana string. |
| `ToProsodySymbols(MecariAnalysisResult)` | Phonemes with prosody marks (accent phrase / nucleus), in the piper-plus symbol style. Accent marks need a `*_pitch` model. |

Use a **prons** model for phonemization; readings models spell particles as written
(は instead of わ) and do not elongate vowels.

### MecariRuntime

| Member | Description |
|---|---|
| `LiveAnalyzerCount` | Number of analyzers that are not disposed yet. |
| `ShutdownAll()` | Disposes every live analyzer. The Unity layer calls it on application quit and when exiting play mode / before domain reload, so native engines are not leaked in the Editor. |

### Exceptions

All derive from `MecariException`.

| Exception | When |
|---|---|
| `MecariNativeException` (`Status`) | Native library missing / failed to load, ABI mismatch, native call failure. |
| `MecariModelException` (`Kind`: `NotFound`, `DownloadFailed`, `IntegrityMismatch`, `LoadFailed`, `TooLarge`, `Busy`) | Model missing, download failure, hash mismatch, model rejected by the loader, cache lock timeout. |
| `MecariAnalysisException` (`Status`) | Analysis failed (e.g. invalid input reported by the native library). |
| `ObjectDisposedException` | Using a disposed analyzer. |
| `OperationCanceledException` | A cancellation token was cancelled. |

## Threading

- `Analyze` is **thread-safe**: one analyzer can be shared by many threads.
- `AnalyzeAsync` and `AnalyzeBatchAsync` run the work **off the main thread** and return
  immediately; await them (or poll `Task.IsCompleted` from a coroutine). Do **not** call
  `Task.Wait()` / `.Result` on the main thread.
- Result objects are immutable and may be passed between threads. Touch Unity objects
  (UI, GameObjects) only after returning to the main thread (`await` in a `MonoBehaviour`
  resumes on the main thread).
- `Dispose()` waits for in-flight calls on that analyzer and then releases the native engine.
  Calls after `Dispose()` throw `ObjectDisposedException`. Dispose analyzers you own (e.g. in
  `OnDestroy`); `MecariRuntime.ShutdownAll()` is a safety net, not a replacement.
- Model loading (`CreateAsync`) decompresses tens of MB; keep it off the main thread
  (use the async factories).

## Editor windows

Under **Tools > uMecari**:

| Window | Purpose |
|---|---|
| **Analyzer** | Type text, pick a model and inspect tokens, pron parts, accent phrases and pitch patterns. |
| **Model Manager** | Download, verify (SHA256) and delete cached models; shows cache location and status. |
| **Native Status** | Shows whether the native library loads on the Editor platform, its ABI version / build info and which platform binaries are present in the package. |

## Samples

Import samples from the Package Manager (**Samples** tab of uMecari):

| Sample | Shows |
|---|---|
| Basic Analysis | Create an analyzer, analyze text, print tokens and pronunciation. |
| Pitch Accent Viewer | Visualizes accent phrases and their lexical high/low pattern. |
| Furigana Demo | Ruby/furigana with a readings model and UTF-16 offsets. |
| Batch Analysis | `AnalyzeBatchAsync` with progress and cancellation. |
| Offline Demo | Loading models shipped with the app (StreamingAssets) without network access. |
| uPiper Integration | Feeding `MecariPhonemizer` output to a uPiper (piper-plus) TTS pipeline. |

Five samples (Basic Analysis, Pitch Accent Viewer, Furigana Demo, Batch Analysis, Offline Demo) were checked to
compile without errors or warnings in Unity 6000.0.87f1 and 6000.3.19f1 (macOS arm64, 2026-12-15); they have not
been run as part of verification. uPiper Integration was not part of that check.
<!-- TODO(verify): run each sample in Play Mode; check uPiper Integration with uPiper installed. -->

## Platforms

Legend: ✅ Verified · 🚧 In progress · ❌ Not supported · ⏳ Planned. The current native pin is pymecari `b481dc9`
(google/mecari `8c688b8`; C ABI unchanged). Results were measured on 2026-12-15, locally on macOS 26.2 (Apple M4 Max)
or on GitHub Actions (GitHub-hosted runners) where a run is linked. On `b481dc9`: macOS arm64 / x86_64 (Rosetta) /
universal builds with output byte-identical to the golden data (4 models × 391 sentences), the `UMecari.Core` .NET
tests (2,139 passed, 2 skipped, 0 failed), the em3 WebGL archive + node smoke, the Unity 6000.0.87f1 and 6000.3.19f1
Editor tests (EditMode 4/4, PlayMode 34/34 incl. real native inference, 0 skipped), and on GitHub Actions the native
builds of every platform ([Native Build run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185):
12 exports, real-model smoke, golden 391/391), the official-CLI comparison, Native Mobile, Native WebGL and the
Release workflow ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506); release
[`v0.1.0-preview.1`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1), published as a pre-release on
2026-12-16). On 2026-12-16 the **players** (Mono, IL2CPP, WebGL) were re-run on `b481dc9` with
the release's native artifacts (WebGL: the local em3 archive), the release `.tgz` was installed into fresh
6000.0.87f1 and 6000.3.19f1 projects, and the Git URL `#upm/v0.1.0-preview.1` into a fresh 6000.0.87f1 project
(EditMode 4/4, PlayMode 34/34, 0 skipped). Every player returned
今日はいい天気ですね。 → きょーわいーてんきですね with `isRealInference` true.

| Platform | Native backend | Verification status |
|---|---|---|
| macOS Apple silicon | `libmecari_capi.dylib` (universal) | ✅ Native build + smoke (`b481dc9`, local and GitHub Actions: output byte-identical to the golden data); Unity Editor (Mono) on 6000.0.87f1 and 6000.3.19f1: EditMode 4/4, PlayMode 34/34 incl. real native inference (`b481dc9`); standalone player (Mono) smoke with real inference on both versions (`b481dc9`). 🚧 macOS IL2CPP player not run |
| macOS Intel | `libmecari_capi.dylib` (universal) | ✅ Native build, output byte-identical to the golden data (`b481dc9`: locally under Rosetta, and on GitHub Actions); Unity 6000.0.87f1 and 6000.3.19f1 universal Mono player smoke with real inference as x86_64 under Rosetta (`b481dc9`). 🚧 Unity Editor not run as x86_64; no Intel Mac run |
| Windows x64 / arm64 | `mecari_capi.dll` | ✅ Native build + real-model smoke (Python ctypes) + golden data on GitHub Actions on `b481dc9` (x64: clang-cl 22.1.3, static CRT, golden 391/391, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185); arm64: opt-in, golden 359/359 — the corpus size at that commit —, [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). The previous pin `09bec65` decoded some dictionary entries wrongly with clang-cl (354/359 in [run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)); fixed in `b481dc9`. 🚧 Unity Editor and players not run |
| Linux x86_64 | `libmecari_capi.so` | ✅ Native build (`manylinux_2_28`, GLIBC ≤ 2.27, exactly 12 exports) + real-model smoke + golden 391/391 + `UMecari.Core` .NET tests against it + comparison with the official CLI (411/411, 4 models) on GitHub Actions, `b481dc9` ([Native Build](https://github.com/ayutaz/uMecari/actions/runs/49530652185), [.NET Tests](https://github.com/ayutaz/uMecari/actions/runs/49530651869), [Compatibility](https://github.com/ayutaz/uMecari/actions/runs/49530652146)). 🚧 Unity Editor and players not run |
| Linux aarch64 | `libmecari_capi.so` | ✅ Native build (exactly 12 exports) + real-model smoke + golden 391/391 on GitHub Actions, `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)); earlier local Docker build (pin `e574794`) + comparison with the official CLI. ⏳ Unity not run |
| Android arm64-v8a | `libmecari_capi.so` | ✅ Native build + emulator smoke (earlier pins, local); `b481dc9` built on GitHub Actions with static ELF / 16 KB-alignment checks only ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)); **IL2CPP** player ✅ on an arm64 emulator (API 36, 4 KB pages; `b481dc9`, library from the Release workflow). 🚧 No physical device, no 16 KB-page device ([MOBILE.md](https://github.com/ayutaz/uMecari/blob/main/docs/MOBILE.md)) |
| iOS | static library / xcframework (`__Internal`); simulator library needs PluginImporter CPU `ARM64Simulator` | ✅ Native build + Simulator smoke (earlier pins, local; `b481dc9` on GitHub Actions, [run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)); **IL2CPP** player ✅ in the iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64; `b481dc9`, library from the Release workflow). 🚧 No device run ([MOBILE.md](https://github.com/ayutaz/uMecari/blob/main/docs/MOBILE.md)) |
| WebGL | `MecariWebGLBackend` + static wasm archive | ✅ Archive built (upstream emsdk 3.1.38 and 4.0.19), node output byte-identical to native (16/16, `09bec65`); on `b481dc9` the 3.1.38 archive was rebuilt locally and both archives on GitHub Actions ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)), node smoke OK; Unity WebGL player (IL2CPP, no threads) built with 6000.0.87f1 and 6000.3.19f1 and run in headless Chrome 159 on macOS from a local server (`b481dc9`, em3 archive): real inference, model from StreamingAssets. 🚧 Other browsers, real devices, model download on WebGL, Unity 6000.5 (Emscripten 4) ([WEBGL.md](https://github.com/ayutaz/uMecari/blob/main/docs/WEBGL.md)) |

IL2CPP overall is 🚧: it is verified only in the iOS Simulator, on an Android arm64 emulator and in WebGL players
in headless Chrome. On Linux and Windows only the native library has run (GitHub Actions); no Unity Editor or
player. Desktop IL2CPP players, non-WebGL IL2CPP and mobile players on Unity 6000.0.x, physical devices and the
Unity Editor CI workflows (manual-only; no Unity license secret is configured) have not been verified.
<!-- TODO(verify): Unity Editor / players on Linux and Windows, desktop IL2CPP players, non-WebGL IL2CPP / mobile on Unity 6000.0.x, Unity Editor CI workflows, physical-device runs, 16 KB-page Android device, WebGL in other browsers / on devices. -->
Please report results in the issue tracker.

## Model cache location

`MecariModelManager.Default` stores models under:

```
Application.persistentDataPath/uMecari/<release>/<file>
e.g. .../uMecari/models-20261212/mecari_prons_pitch.bin.xz
```

Outside Unity (e.g. .NET tests) the default is a per-user cache directory, overridable with the
`UMECARI_CACHE_DIR` environment variable. You can also assign your own manager:

```csharp
MecariModelManager.Default = new MecariModelManager("/path/to/cache");
```

## Offline use and StreamingAssets

To run without network access:

1. Download the model files once (Model Manager window, or from the Mecari GitHub release
   `models-20261212`).
2. Ship them with your app, e.g. under `Assets/StreamingAssets/uMecari/`.
3. Load them directly instead of `CreateAsync`:

```csharp
// Desktop / iOS: StreamingAssets is a normal directory.
string path = System.IO.Path.Combine(Application.streamingAssetsPath, "uMecari", "mecari_prons_pitch.bin.xz");
MecariAnalyzer analyzer = await MecariAnalyzer.CreateFromFileAsync(path);
```

On Android, StreamingAssets lives inside the APK and cannot be opened as a file: read the
bytes with `UnityWebRequest` and use `MecariAnalyzer.CreateFromBytes(bytes, settings, "prons_pitch")`,
or copy the file to `Application.persistentDataPath/uMecari/models-20261212/` once so that
`CreateAsync` finds it in the cache.

On WebGL, ship the model in StreamingAssets and load it with
`UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync("uMecari/mecari_prons_pitch.bin.xz")`.
This is the path verified in Unity WebGL players in headless Chrome (✅); downloading a model inside a WebGL
player has not been verified (🚧).

Offline mode forbids downloads; a missing model then throws
`MecariModelException` (`Kind == NotFound`) instead of hitting the network:

```csharp
MecariModelManager.Default.OfflineMode = true;
```

or set the environment variable `UMECARI_OFFLINE=1` (also accepts `true` / `yes`).

Shipping the models in your app means redistributing them: follow the model license
(see [License and attribution](#license-and-attribution)).

## Troubleshooting

**`DllNotFoundException` / `MecariNativeException` when creating an analyzer**

- The native library for the current platform is missing. Open
  **Tools > uMecari > Native Status** to see which binaries are present.
- Check the plugin import settings of `Runtime/Plugins/<platform>/` (CPU / OS).
- macOS: a downloaded, unsigned `libmecari_capi.dylib` may be blocked by Gatekeeper.
- WebGL: inference goes through `MecariWebGLBackend` and the static archive linked into the player
  (✅ verified in Unity 6000.0.87f1 / 6000.3.19f1 WebGL players in headless Chrome); `NativeBackend` itself is
  never available on WebGL. See [WEBGL.md](https://github.com/ayutaz/uMecari/blob/main/docs/WEBGL.md).

**`MecariModelException` with `Kind == IntegrityMismatch` (hash mismatch)**

- The downloaded or shipped file does not match the expected SHA256 of release
  `models-20261212` (truncated download, proxy rewriting, or a model from another release).
- Delete it (Model Manager window or `MecariModelManager.Delete`) and download again.
  The manager already retries once with a fresh download.
- When shipping models yourself, make sure you use the files of the release listed in
  `MecariModelCatalog.Release`.

**`MecariModelException` with `Kind == NotFound` while offline**

- Offline mode (`OfflineMode` or `UMECARI_OFFLINE`) is on and the model is not cached.

**`MecariModelException` with `Kind == Busy`**

- Another process (or Editor instance) holds the cache lock for that model for too long.

**Accent phrases are empty**

- The model has no pitch accent. Use `ReadingsPitch` or `PronsPitch`.

**The Editor slows down / memory keeps growing after entering play mode repeatedly**

- Dispose analyzers you create. `MecariRuntime.ShutdownAll()` runs on play mode exit as a
  safety net; check `MecariRuntime.LiveAnalyzerCount`.

## License and attribution

- uMecari is licensed under the **Apache License 2.0**.
- uMecari is an unofficial project and is not affiliated with or endorsed by Google.
- Mecari (code and models) is developed by Google and published at
  <https://github.com/google/mecari> under its own license terms (Apache-2.0 at the time of
  writing). Check the upstream repository and release `models-20261212` for the authoritative
  license of the models, and include the required notices when you redistribute the models
  with your application.
- The native library (`mecari_capi`, C ABI v1) is built from the pymecari project (Apache-2.0) at the commit
  pinned in `native/upstream/PYMECARI` (`b481dc9`); uMecari does not re-implement inference.
- Third-party components linked into the native library (e.g. Abseil) are distributed under
  their own licenses; see the notices shipped with the native binaries.
