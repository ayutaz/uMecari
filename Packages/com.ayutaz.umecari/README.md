# uMecari (com.ayutaz.umecari)

**Unofficial, community-maintained Unity SDK for [Google Mecari](https://github.com/google/mecari).
Not an official Google product; not affiliated with or endorsed by Google.**

uMecari runs the official Mecari C++ core through a native plugin (C ABI `mecari_capi` v1) and gives
you Japanese readings (furigana), pronunciations and lexical pitch accent as C# objects.
The native plugin is built from [pymecari](https://github.com/ayutaz/pymecari)'s native layer;
uMecari does not re-implement inference (native source: pymecari `b481dc9`, google/mecari `8c688b8`).
CPU only, no Sentis dependency. Unity 6000.0 or later (tested on 6000.0.87f1 and 6000.3.19f1, macOS).

> Pre-release (`0.1.0-preview.1`), nothing published yet. Verified so far (real inference): macOS arm64
> Editor on Unity 6000.0.87f1 and 6000.3.19f1 (EditMode / PlayMode, re-run on the current pin `b481dc9`);
> macOS standalone player (Mono) on both versions (the 6000.0.87f1 universal player also on x86_64 under Rosetta);
> IL2CPP players in the iOS Simulator and on an Android arm64 emulator (6000.3.19f1); Unity WebGL players in headless
> Chrome 159 on macOS (6000.0.87f1 and 6000.3.19f1, model from StreamingAssets). The players were run on the
> previous pin (pymecari `09bec65`) and not yet re-run on `b481dc9`. Native library only (no Unity run): Linux
> x86_64 / aarch64 and Windows x64 / arm64 built on GitHub Actions on `b481dc9` and verified with a real-model smoke
> test and the golden data (byte-identical; the Windows argument-evaluation-order bug of the previous pin is fixed).
> Still 🚧: Unity Editor and players on Windows and Linux, desktop IL2CPP, physical devices,
> WebGL in other browsers / on devices and model download on WebGL, non-WebGL IL2CPP and mobile on 6000.0 — see the
> status table in the [repository README](https://github.com/ayutaz/uMecari#status).

## Quick start

```csharp
using UMecari;

using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch); // downloads + verifies on first use
var r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
Debug.Log(r.Pronunciation);
foreach (var t in r.Tokens) Debug.Log($"{t.Surface} → {t.Pronunciation}");
foreach (var p in r.AccentPhrases) Debug.Log($"{p.Text} accent={p.AccentType}");  // 0 = heiban, null = no info
```

## Contents

| Folder | Assembly | Content |
|---|---|---|
| `Runtime/Core` | `UMecari.Core` | Public API, results, model management, P/Invoke (no UnityEngine reference) |
| `Runtime/Unity` | `UMecari.Runtime` | Unity glue: persistentDataPath cache, UnityWebRequest download, StreamingAssets, lifecycle |
| `Runtime/Plugins/<platform>` | – | Native `mecari_capi` binaries (only in release packages; see below) |
| `Editor` | `UMecari.Editor` | `Tools > uMecari > Analyzer / Model Manager / Native Status` |
| `Samples~` | – | Basic Analysis, Pitch Accent Viewer, Furigana Demo, Batch Analysis, Offline Demo, uPiper Integration (adapter as `.cs.txt`) |
| `Tests` | `UMecari.Tests.*` | EditMode / PlayMode tests |

## Native binaries and models

- Native binaries are included only in release packages (`upm/vX.Y.Z` tags and the GitHub Release `.tgz`).
  No release exists yet, so `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` works only after
  the first release. When you install from the source tree, build them yourself:
  [docs/BUILDING.md](https://github.com/ayutaz/uMecari/blob/main/docs/BUILDING.md),
  [docs/DISTRIBUTION.md](https://github.com/ayutaz/uMecari/blob/main/docs/DISTRIBUTION.md).
- Models are **not** included. They are downloaded on demand from the official release
  (`models-20261212`) and verified by size + SHA256, or loaded from a file / StreamingAssets / bytes:
  [docs/MODELS.md](https://github.com/ayutaz/uMecari/blob/main/docs/MODELS.md).

## Documentation

- Package manual: [Documentation~/index.md](Documentation~/index.md)
- API reference: [docs/API.md](https://github.com/ayutaz/uMecari/blob/main/docs/API.md)
- Troubleshooting: [docs/TROUBLESHOOTING.md](https://github.com/ayutaz/uMecari/blob/main/docs/TROUBLESHOOTING.md)
- Changes: [CHANGELOG.md](CHANGELOG.md)

## License

Apache License 2.0 — see [LICENSE.md](LICENSE.md).
Mecari (C++ core and models) is Copyright Google LLC, Apache License 2.0.
