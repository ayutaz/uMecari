# uMecari

[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE) [![Unity 6000.0+](https://img.shields.io/badge/Unity-6000.0%2B-black.svg?logo=unity)](https://unity.com/releases/editor/archive) [![Release](https://img.shields.io/github/v/release/ayutaz/uMecari?include_prereleases&sort=semver)](https://github.com/ayutaz/uMecari/releases) [![.NET Tests](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml)

[日本語](README_ja.md)

A Unity SDK for [Google Mecari](https://github.com/google/mecari): predict the **reading**, **pronunciation**
and **lexical pitch accent** of Japanese text, on device, by calling the official Mecari C++ core.

> uMecari is an unofficial, community-maintained project. It is not a Google product.
> Preview release ([`0.1.0-preview.2`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2)); APIs may still change.

## Start with one line

Install `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2` in Unity Package Manager.
In **Tools > uMecari > Model Manager**, download and verify **Readings**. Enable offline mode after caching it.
Try **今日、本を読む** in **Tools > uMecari > Analyzer**. In an async method, use `using var a = await MecariAnalyzer.CreateAsync(MecariModel.Readings);` and `var line = await a.AnalyzeAsync("今日、本を読む");`. Reuse the analyzer across lines.

The source manifest targets **0.1.0**. Use the published preview above for analysis.
To test authoring, use a local build with the desktop plugin and import **Scenario Authoring**.
The [unreleased authoring workflow](Packages/com.ayutaz.umecari/Documentation~/scenario.md) produces
**今日(きょう)、本(ほん)を読(よ)む** for a separate game without inference.
See [verification by platform](docs/VALIDATION.md) before using extended features. Voice integration is an optional sample.

## Features

- **Official engine, in-process** — the Mecari C++ core through a small C ABI, built from
  [pymecari](https://github.com/ayutaz/pymecari). No re-implementation, no server, no Python.
- **Simple async API** — `MecariAnalyzer.CreateAsync` → `Analyze` / `AnalyzeAsync` / `AnalyzeBatchAsync` (thread-safe).
- **Rich results** — tokens, pronunciations, accent phrases with a per-mora High/Low pattern, UTF-16 and UTF-8 offsets.
- **Model management** — downloads the official models on demand with SHA256 checks, caches them and works offline.
  Or load from a file, StreamingAssets or bytes.
- **TTS helpers** — phonemes and prosody symbols for front-ends such as uPiper (🚧).
- **Editor tools** — `Tools > uMecari > Analyzer`, `Model Manager`, `Native Status`.
- **CPU only, IL2CPP-friendly** — no Sentis / ONNX; `UMecari.Core` also runs on plain .NET 8.

## Requirements

- Unity **6000.0** or later.
- A supported platform (see [Platforms](#platforms)).
- Network access the first time a model is used, unless you ship the model file yourself.

## Installation

**Git URL (recommended).** In Unity: **Window > Package Manager > + > Add package from git URL…**

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2
```

Or add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2"
  }
}
```

**Tarball.** Download `com.ayutaz.umecari-<version>.tgz` from
[Releases](https://github.com/ayutaz/uMecari/releases), then **Package Manager > + > Add package from tarball…**

Both include the native libraries for macOS, Windows x64, Linux x86_64, Android, iOS and WebGL. The source tree
(`…/uMecari.git?path=/Packages/com.ayutaz.umecari`) has no native libraries — see
[docs/DISTRIBUTION.md](docs/DISTRIBUTION.md).

## Quick start

```csharp
using UMecari;
using UnityEngine;

public sealed class MecariQuickStart : MonoBehaviour
{
    private async void Start()
    {
        // The first run downloads the model (~26 MB), verifies it and caches it.
        using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);

        var r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
        Debug.Log(r.Pronunciation);   // きょーわいーてんきですね

        foreach (var p in r.AccentPhrases)
            Debug.Log($"{p.Text}: {p.Pronunciation} accent={p.AccentType?.ToString() ?? "n/a"}");
        // 今日は: きょーわ accent=1 / いい: いー accent=1 / 天気ですね: てんきですね accent=1
    }
}
```

## Usage

**Synchronous and batch** — `Analyze` runs on the calling thread; `AnalyzeBatchAsync` runs in parallel and
keeps the input order.

```csharp
using var analyzer = MecariAnalyzer.CreateFromFile("/path/to/mecari_prons_pitch.bin.xz");
MecariAnalysisResult r = analyzer.Analyze("東京に行きます。");
var results = await analyzer.AnalyzeBatchAsync(lines, maxConcurrency: 4, cancellationToken: ct);
```

**Models, cache and offline mode**

```csharp
var progress = new Progress<MecariDownloadProgress>(p => Debug.Log($"{p.Model}: {p.Fraction:P0}"));
using var a = await MecariAnalyzer.CreateAsync(MecariModel.Readings, progress: progress);
MecariModelManager.Default.OfflineMode = true;   // or UMECARI_OFFLINE=1

// From StreamingAssets (also on Android and WebGL)
using var b = await UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync("uMecari/mecari_prons_pitch.bin.xz");
```

**Pitch accent** — `GetPitchPattern()` returns High/Low per mora. `AccentType == 0` means flat (heiban);
`null` means the model has no accent information.

```csharp
foreach (var phrase in r.AccentPhrases)
    Debug.Log(string.Concat(phrase.GetPitchPattern().Select(h => h ? "H" : "L")));   // HLL, HL, HLLLLL
```

**Phonemes (🚧)** — for TTS front-ends; use a `prons_pitch` model.

```csharp
var phonemes = UMecari.Phonemes.MecariPhonemizer.ToPhonemes(r);
var prosody  = UMecari.Phonemes.MecariPhonemizer.ToProsodySymbols(r);
```

Full reference: [docs/API.md](docs/API.md). Phonemes: [docs/PHONEMES.md](docs/PHONEMES.md).

## Platforms

| Platform | Backend | Status |
|---|---|---|
| macOS (arm64, x86_64) | Native (`.dylib`) | ✅ Mono player (Unity 6000.0, 6000.3, 6000.5); IL2CPP player (6000.3, 6000.5) |
| Windows x64 | Native (`.dll`) | ✅ Mono and IL2CPP smoke on Windows (6000.3.19f1, preview DLL) |
| Linux x86_64 | Native (`.so`) | ✅ Mono and IL2CPP players (Unity 6000.3, on a GitHub-hosted runner) |
| iOS | Native (static `.a`) | ✅ IL2CPP in the iOS Simulator; devices 🚧 |
| Android (arm64-v8a) | Native (`.so`) | ✅ IL2CPP on an emulator; devices 🚧 |
| WebGL | WebGL (wasm archive) | ✅ headless Chrome / Chromium (Unity 6000.0, 6000.3, 6000.5); archives ship in the package from `0.1.0-preview.2` ([docs/WEBGL.md](docs/WEBGL.md)) |
| Editor | Native | ✅ macOS (Unity 6000.0, 6000.3, 6000.5); Windows x64 (6000.3.19f1) ✅, Linux 🚧 |

✅ Verified · 🚧 In progress. Where and how each item was verified: [docs/STATUS.md](docs/STATUS.md).

## Models

uMecari ships no model. It downloads them from the official Mecari release
[`models-20261212`](https://github.com/google/mecari/releases/tag/models-20261212) and checks their SHA256.

| `MecariModel` | Output | Pitch accent | Size |
|---|---|---|---:|
| `Readings` | readings, furigana style (東京 = とうきょう, は = は) | – | 15.0 MB |
| `ReadingsPitch` | readings, furigana style | ✔ | 25.9 MB |
| `Prons` | pronunciations, TTS style (東京 = とーきょー, は = わ) | – | 15.0 MB |
| `PronsPitch` | pronunciations, TTS style | ✔ | 25.9 MB |
| `Tenji` | Japanese Braille (🚧) | – | 12.6 MB |

Cache locations, offline use and redistribution: [docs/MODELS.md](docs/MODELS.md).

## Documentation

- [Documentation index](docs/README.md)
- [API reference](docs/API.md) · [Models](docs/MODELS.md) · [Phonemes](docs/PHONEMES.md)
- [Architecture](docs/ARCHITECTURE.md) · [Building the native library](docs/BUILDING.md)
- [Verification status](docs/STATUS.md) · [Troubleshooting](docs/TROUBLESHOOTING.md) · [Changelog](CHANGELOG.md)

## Related projects

- [google/mecari](https://github.com/google/mecari) — the upstream engine and models.
- [pymecari](https://github.com/ayutaz/pymecari) — Python binding; uMecari builds its native library from it.
- [uPiper](https://github.com/ayutaz/uPiper) — Unity TTS that can use uMecari as its Japanese front-end (🚧).

## Contributing

Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).
Report security issues privately as described in [SECURITY.md](SECURITY.md).

## License

uMecari is licensed under the [Apache License 2.0](LICENSE). Maintainers: ayutaz, yousan.

- **Mecari** (C++ core and models): Copyright Google LLC, Apache License 2.0.
- **pymecari** (native layer and C ABI header): Apache License 2.0.
- Statically linked dependencies (Abseil, ICU, FlatBuffers, XZ, …):
  [Third Party Notices](Packages/com.ayutaz.umecari/Third%20Party%20Notices.md).
  <!-- TODO(verify): complete third-party notice list for the statically linked dependencies. -->

"Google" and "Mecari" are used only to identify the upstream project. This project is not endorsed by Google.
