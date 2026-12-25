# uMecari (com.ayutaz.umecari)

[Scenario authoring and extended native requirements](Documentation~/scenario.md) apply to the development checkout only. The public preview uses the original ABI.

Japanese readings (furigana), pronunciations and lexical pitch accent for Unity, powered by
[Google Mecari](https://github.com/google/mecari).

> **Unofficial, community-maintained.** Not a Google product; not affiliated with or endorsed by Google.
> Preview release (`0.1.0-preview.2`): APIs may still change.

- Runs the official Mecari C++ core through a native plugin (C ABI `mecari_capi` v1, built from
  [pymecari](https://github.com/ayutaz/pymecari)). No re-implemented inference, no Sentis, CPU only.
- Unity 6000.0 or later. Native binaries for macOS (universal), Windows x64, Linux x86_64,
  Android arm64-v8a and iOS are included in the release packages; releases from `0.1.0-preview.2` on
  also include the WebGL archives (Emscripten 3.1.38 for Unity 6000.0–6000.4, 4.0.19 for 6000.5+).
- Models are not included: they are downloaded on first use and verified (size + SHA256), or loaded
  from a file, StreamingAssets or bytes.

What has been verified on which platform: [docs/STATUS.md](https://github.com/ayutaz/uMecari/blob/main/docs/STATUS.md).

## Install

**Window > Package Manager > + > Add package from git URL...**

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2
```

Or download `com.ayutaz.umecari-<version>.tgz` from
[GitHub Releases](https://github.com/ayutaz/uMecari/releases) and use **Add package from tarball...**.

## Quick start

```csharp
using UMecari;

using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch); // downloads + verifies on first use
var r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
Debug.Log(r.Pronunciation);                                                    // きょーわいーてんきですね
foreach (var p in r.AccentPhrases) Debug.Log($"{p.Text} accent={p.AccentType}"); // 0 = heiban, null = no info
```

Editor tools: **Tools > uMecari > Analyzer / Model Manager / Native Status**.
Samples: Package Manager > uMecari > **Samples**.

## Documentation

- [Package manual](Documentation~/index.md)
- [API reference](https://github.com/ayutaz/uMecari/blob/main/docs/API.md)
- [Models, cache and offline use](https://github.com/ayutaz/uMecari/blob/main/docs/MODELS.md)
- [Troubleshooting](https://github.com/ayutaz/uMecari/blob/main/docs/TROUBLESHOOTING.md)
- [All documentation](https://github.com/ayutaz/uMecari/blob/main/docs/README.md) · [Changelog](CHANGELOG.md)

## License

uMecari is licensed under the Apache License 2.0 — see [LICENSE.md](LICENSE.md).
Mecari (C++ core and models) is Copyright Google LLC, Apache License 2.0.
Third-party components of the native library are listed in [Third Party Notices.md](Third%20Party%20Notices.md).
