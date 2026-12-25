# uMecari manual

uMecari is an **unofficial, community-maintained** Unity SDK for
[Mecari](https://github.com/google/mecari), Google's Japanese reading, pronunciation and lexical
pitch-accent predictor. It wraps the official Mecari C++ core through a small C ABI (`mecari_capi`)
and exposes a C# API for Unity. It is **not** an official Google product and is not endorsed by Google.

- Mecari predicts **lexical** pitch accent (where the accent nucleus is, Tokyo dialect rules). It is
  **not** an F0 (acoustic pitch contour) estimator.
- Mecari does not predict part-of-speech or lemma; uMecari has no such fields.
- The models are published by the Mecari project (release `models-20261212`) and are **not
  redistributed** in this package: uMecari downloads them on demand, or you ship them yourself
  (see [Offline use](#offline-use-and-streamingassets)).

Contents: [Requirements](#requirements) · [Installation](#installation) · [Configuration](#configuration) ·
[Usage](#usage) · [Editor tools](#editor-tools) · [Samples](#samples) ·
[Troubleshooting](#troubleshooting) · [Platform status](#platform-status) · [License](#license-and-attribution)

See [Scenario authoring](scenario.md) for development-only CSV, Localization, offline display and Japanese braille.

## Requirements

- Unity **6000.0** or later (tested on 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1).
- A platform with a native `mecari_capi` binary (see [Platform status](#platform-status)).
- Network access the first time a model is used, unless you ship the model files yourself.

## Installation

Native binaries are **not** in the source tree. They ship only in the release packages (the `upm`
branch / `upm/vX.Y.Z` tags and the GitHub Release `.tgz`), for macOS (universal), Windows x64,
Linux x86_64, Android arm64-v8a, iOS (device + simulator) and WebGL (from `0.1.0-preview.2`).

### Git URL (recommended)

**Window > Package Manager > + > Add package from git URL...** and enter:

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2
```

Or in `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2"
  }
}
```

### Tarball

Download `com.ayutaz.umecari-<version>.tgz` from
[GitHub Releases](https://github.com/ayutaz/uMecari/releases) and use **+ > Add package from tarball...**.

### Source tree (developers, no native binaries)

```
https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari
```

This installs only the C# sources. Build the native library and copy it into
`Runtime/Plugins/<platform>/` ([BUILDING.md](https://github.com/ayutaz/uMecari/blob/main/docs/BUILDING.md));
otherwise creating an analyzer throws `MecariNativeException`.

OpenUPM distribution is planned (⏳).

## Configuration

### Models

| Model | Key | Output | Pitch accent | Typical use | File size |
|---|---|---|---|---|---|
| `MecariModel.Readings` | `readings` | Readings (東京 = とうきょう, は = は) | No | Furigana / ruby | ~15.0 MB |
| `MecariModel.ReadingsPitch` | `readings_pitch` | Readings | Yes | Furigana with accent marks | ~25.9 MB |
| `MecariModel.Prons` | `prons` | Pronunciations (東京 = とーきょー, は = わ) | No | TTS front-end | ~15.0 MB |
| `MecariModel.PronsPitch` | `prons_pitch` | Pronunciations | Yes | TTS front-end with prosody | ~25.9 MB |
| `MecariModel.Tenji` | `tenji` | Braille-oriented pronunciations (partial elongation) | No | Japanese Braille (optional) | ~12.6 MB |

All output kana are **hiragana**, as produced by Mecari. Use `MecariKana.ToKatakana` /
`MecariKana.ToHiragana` to convert.

`MecariModelCatalog` lists these five models of release **`models-20261212`**
(`MecariModelCatalog.Release`); four are required, `tenji` is optional. Each `MecariModelSpec` has
`Model`, `Name`, `FileName`, `Sha256`, `SizeBytes`, `Url`, `Release`, `PronType`, `HasPitchAccent`,
`IsRequired`. Details: [MODELS.md](https://github.com/ayutaz/uMecari/blob/main/docs/MODELS.md).

### Model cache

`MecariModelManager.Default` stores models under:

```
Application.persistentDataPath/uMecari/<release>/<file>
e.g. .../uMecari/models-20261212/mecari_prons_pitch.bin.xz
```

Outside Unity (e.g. .NET tests) the default is a per-user cache directory, overridable with the
`UMECARI_CACHE_DIR` environment variable. You can also assign your own manager:

```csharp
MecariModelManager.Default = new MecariModelManager("/path/to/cache");

MecariModelManager manager = MecariModelManager.Default;
bool cached = manager.IsCached(MecariModel.PronsPitch);          // cheap: file exists with expected size
string path = await manager.EnsureModelAsync(MecariModel.PronsPitch, progress);
bool ok = await manager.VerifyAsync(MecariModel.PronsPitch);    // full SHA256 check
manager.Delete(MecariModel.PronsPitch);
```

Downloads are written to a `.partial` file, checked against the expected size and SHA256, and only
then moved into place, so a cached model file is never half-written.

### Offline use and StreamingAssets

1. Download the model files once (Model Manager window, or from the Mecari GitHub release `models-20261212`).
2. Ship them with your app, e.g. under `Assets/StreamingAssets/uMecari/`.
3. Load them directly instead of `CreateAsync`:

```csharp
// Desktop / iOS: StreamingAssets is a normal directory.
string path = System.IO.Path.Combine(Application.streamingAssetsPath, "uMecari", "mecari_prons_pitch.bin.xz");
MecariAnalyzer analyzer = await MecariAnalyzer.CreateFromFileAsync(path);
```

- **Android:** StreamingAssets lives inside the APK and cannot be opened as a file. Read the bytes with
  `UnityWebRequest` and use `MecariAnalyzer.CreateFromBytes(bytes, settings, "prons_pitch")`, or copy the
  file once to `Application.persistentDataPath/uMecari/models-20261212/` so that `CreateAsync` finds it.
- **WebGL:** ship the model in StreamingAssets and load it with
  `UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync("uMecari/mecari_prons_pitch.bin.xz")`
  (✅ verified in headless Chrome). Downloading a model inside a WebGL player is not verified (🚧).

Offline mode forbids downloads; a missing model then throws `MecariModelException`
(`Kind == NotFound`) instead of hitting the network:

```csharp
MecariModelManager.Default.OfflineMode = true;   // or set UMECARI_OFFLINE=1 (also true / yes)
```

Shipping the models in your app means redistributing them: follow the model license
(see [License and attribution](#license-and-attribution)).

### MecariSettings

| Property | Default | Description |
|---|---|---|
| `MaxDecompressedBytes` | `0` (native default, 512 MiB) | Upper bound for decompressing a `.bin.xz` model. |
| `KeepRawJson` | `false` | Keep the raw native JSON in `MecariAnalysisResult.RawJson` (debugging). |
| `DefaultMaxConcurrency` | `Environment.ProcessorCount` | Used by `AnalyzeBatchAsync` when `maxConcurrency` is 0. |
| `Backend` | `null` (platform default) | Backend override. The test-only `MockBackend` is never selected implicitly. |
| `ModelManager` | `null` (`MecariModelManager.Default`) | Model cache/downloader to use. |

## Usage

### Quick start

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

All public types live in the `UMecari` namespace (phonemes in `UMecari.Phonemes`, backends in
`UMecari.Backend`). Full reference: [API.md](https://github.com/ayutaz/uMecari/blob/main/docs/API.md).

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

- `MecariToken`: `Index`, `Surface`, `NormalizedSurface`, `LeadingWhitespace`, `Start`/`End`,
  `Utf8Start`/`Utf8End`, `NormalizedStart`/`NormalizedEnd`, `NormalizedUtf8Start`/`NormalizedUtf8End`,
  `IsSemiotic`, `SemioticType` (e.g. `INTEGER`), `PronParts`, `Pronunciation`.
- `MecariPronPart`: `Pronunciation`, `Moras`, `IsSpecial` (`∅`, `*`, `sil*`), `IsForeignScript`,
  `HasAccent`, `PhraseStart`, `AccentType` (part-local nucleus; `0` = heiban, `null` = no information —
  never treat `null` as `0`).
- `MecariAccentPhrase`: `Index`, `Text`, `Pronunciation`, `Moras`, `MoraCount`, `AccentType` (1-based mora
  after which the pitch falls; `0` = heiban; `null` = unknown), `Start`/`End`, `TokenIndices`, `Parts`, and
  `GetPitchPattern()` (lexical high/low per mora, Tokyo rule).

**Offsets.** `Start` / `End` are **UTF-16 code unit indices** into `Text` (ordinary C# string indices:
`token.Surface == result.Text.Substring(token.Start, token.End - token.Start)`). `Utf8Start` / `Utf8End` are
the **UTF-8 byte offsets** reported by the native library. The `Normalized*` variants refer to `NormalizedText`.

### Phonemes (`UMecari.Phonemes`)

| Method | Description |
|---|---|
| `MecariPhonemizer.ToPhonemes(MecariAnalysisResult)` | Phoneme sequence for a (prons) result. |
| `MecariPhonemizer.KanaToPhonemes(string kana)` | Phonemes for a kana string. |
| `MecariPhonemizer.ToProsodySymbols(MecariAnalysisResult)` | Phonemes with prosody marks (accent phrase / nucleus), in the piper-plus symbol style. Accent marks need a `*_pitch` model. |

Use a **prons** model for phonemization; readings models spell particles as written (は instead of わ)
and do not elongate vowels. Details: [PHONEMES.md](https://github.com/ayutaz/uMecari/blob/main/docs/PHONEMES.md).

### Threading and lifetime

- `Analyze` is **thread-safe**: one analyzer can be shared by many threads.
- `AnalyzeAsync` and `AnalyzeBatchAsync` run the work **off the main thread**; await them (or poll
  `Task.IsCompleted` from a coroutine). Do **not** call `Task.Wait()` / `.Result` on the main thread.
- Result objects are immutable and may be passed between threads. Touch Unity objects only after
  returning to the main thread (`await` in a `MonoBehaviour` resumes on the main thread).
- `Dispose()` waits for in-flight calls on that analyzer and then releases the native engine; later
  calls throw `ObjectDisposedException`. Dispose analyzers you own (e.g. in `OnDestroy`).
- `MecariRuntime.ShutdownAll()` disposes every live analyzer; the Unity layer calls it on application quit
  and when exiting play mode / before domain reload. It is a safety net, not a replacement for `Dispose`.
  `MecariRuntime.LiveAnalyzerCount` shows how many are still alive.
- Model loading decompresses tens of MB; use the async factories to keep it off the main thread.

### Exceptions

All derive from `MecariException`.

| Exception | When |
|---|---|
| `MecariNativeException` (`Status`) | Native library missing / failed to load, ABI mismatch, native call failure. |
| `MecariModelException` (`Kind`: `NotFound`, `DownloadFailed`, `IntegrityMismatch`, `LoadFailed`, `TooLarge`, `Busy`) | Model missing, download failure, hash mismatch, model rejected by the loader, cache lock timeout. |
| `MecariAnalysisException` (`Status`) | Analysis failed (e.g. invalid input reported by the native library). |
| `ObjectDisposedException` | Using a disposed analyzer. |
| `OperationCanceledException` | A cancellation token was cancelled. |

## Editor tools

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

The first five samples were checked to compile without errors or warnings in Unity 6000.0.87f1 and
6000.3.19f1 (macOS arm64, 2026-12-15); they have not been run as part of verification. uPiper Integration
was not part of that check.
<!-- TODO(verify): run each sample in Play Mode; check uPiper Integration with uPiper installed. -->

## Troubleshooting

**`DllNotFoundException` / `MecariNativeException` when creating an analyzer**

- The native library for the current platform is missing. Open **Tools > uMecari > Native Status**
  to see which binaries are present.
- Check the plugin import settings of `Runtime/Plugins/<platform>/` (CPU / OS).
- macOS: a downloaded, unsigned `libmecari_capi.dylib` may be blocked by Gatekeeper.
- WebGL: inference goes through `MecariWebGLBackend` and a static archive linked into the player;
  `NativeBackend` itself is never available on WebGL. See
  [WEBGL.md](https://github.com/ayutaz/uMecari/blob/main/docs/WEBGL.md).

**`MecariModelException` with `Kind == IntegrityMismatch` (hash mismatch)**

- The file does not match the expected SHA256 of release `models-20261212` (truncated download, proxy
  rewriting, or a model from another release).
- Delete it (Model Manager window or `MecariModelManager.Delete`) and download again. The manager already
  retries once with a fresh download.
- When shipping models yourself, use the files of the release listed in `MecariModelCatalog.Release`.

**`MecariModelException` with `Kind == NotFound` while offline** — offline mode (`OfflineMode` or
`UMECARI_OFFLINE`) is on and the model is not cached.

**`MecariModelException` with `Kind == Busy`** — another process (or Editor instance) holds the cache
lock for that model for too long.

**Accent phrases are empty** — the model has no pitch accent. Use `ReadingsPitch` or `PronsPitch`.

**The Editor slows down / memory grows after entering play mode repeatedly** — dispose the analyzers
you create; check `MecariRuntime.LiveAnalyzerCount`.

More: [TROUBLESHOOTING.md](https://github.com/ayutaz/uMecari/blob/main/docs/TROUBLESHOOTING.md).

## Platform status

Legend: ✅ Verified · 🚧 In progress · ❌ Not supported · ⏳ Planned. Native library: pymecari `b481dc9`
(google/mecari `8c688b8`). Summary as of 2026-12-16 (`0.1.0-preview.1` and the development branch after it);
the full record with environments, dates and CI runs is in [docs/STATUS.md](https://github.com/ayutaz/uMecari/blob/main/docs/STATUS.md).

| Platform | Unity Editor | Player | Notes |
|---|---|---|---|
| macOS (Apple silicon) | ✅ 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 | ✅ Mono (all three); IL2CPP (6000.3.19f1, 6000.5.11f1) | – |
| macOS (Intel) | 🚧 | ✅ Mono and IL2CPP, x86_64 under Rosetta | No Intel Mac run |
| Windows x64 | 🚧 | ✅ Mono (6000.3.19f1, built on macOS, run on a GitHub-hosted runner) | 🚧 IL2CPP |
| Linux x86_64 | 🚧 | ✅ Mono and IL2CPP (6000.3.19f1, built on macOS, run on a GitHub-hosted runner) | Headless players need an X display (e.g. `xvfb-run`) |
| Android arm64-v8a | – | ✅ IL2CPP on an arm64 emulator (6000.3.19f1) | 🚧 physical devices, 16 KB-page devices |
| iOS | – | ✅ IL2CPP in the iOS Simulator (6000.3.19f1) | 🚧 physical devices |
| WebGL | – | ✅ 6000.0.87f1, 6000.3.19f1 (em3) and 6000.5.11f1 (em4) in headless Chrome / Chromium | Archives in the package from `0.1.0-preview.2` (not in `0.1.0-preview.1`; [WEBGL.md](https://github.com/ayutaz/uMecari/blob/main/docs/WEBGL.md)); 🚧 other browsers, devices, model download |

Please report results on other platforms in the [issue tracker](https://github.com/ayutaz/uMecari/issues).

## License and attribution

- uMecari is licensed under the **Apache License 2.0**. It is an unofficial project and is not
  affiliated with or endorsed by Google.
- Mecari (code and models) is developed by Google (Copyright Google LLC) and published at
  <https://github.com/google/mecari> under its own license terms (Apache-2.0 at the time of writing).
  Check the upstream repository and release `models-20261212` for the authoritative license of the
  models, and include the required notices when you redistribute the models with your application.
- The native library (`mecari_capi`, C ABI v1) is built from the pymecari project (Apache-2.0) at the
  commit pinned in `native/upstream/PYMECARI` (`b481dc9`); uMecari does not re-implement inference.
- Third-party components linked into the native library (e.g. Abseil) are distributed under their own
  licenses; see `Third Party Notices.md` in the package.
