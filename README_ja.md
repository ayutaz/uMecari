# uMecari

[English](README.md)

[![.NET Tests](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml)
[![Native Build](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml)
[![Release](https://img.shields.io/github/v/release/ayutaz/uMecari?include_prereleases&sort=semver)](https://github.com/ayutaz/uMecari/releases)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

[Google Mecari](https://github.com/google/mecari) を Unity から使うための SDK です。
日本語の文から、**読み・発音・アクセント**を C# のオブジェクトとして受け取れます。

> [!IMPORTANT]
> 有志による**非公式**のプロジェクトです。Google の製品ではなく、Google との提携や承認の関係もありません。

> [!NOTE]
> プレビュー版（[`0.1.0-preview.2`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2)）です。API は今後変わることがあります。

開発ブランチの `package.json` は未公開の 0.1.0 用です。公開プレビューで解析を試すには次の Git URL を使います。固定台詞の制作は、デスクトップ用プラグインを含む 0.1.0 の検証用パッケージで[制作手順](docs/SCENARIO_ja.md)に従ってください。

## 最初の台詞を試す

1. Unity の Package Manager で `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2` を追加します。
2. **Tools > uMecari > Model Manager** で Readings を Download し、Verify SHA256 を実行します。取得後は Offline mode を選べます。
3. **Tools > uMecari > Analyzer** で Readings を選び、「今日、本を読む」を解析します。実行時は非同期メソッドで `using var a = await MecariAnalyzer.CreateAsync(MecariModel.Readings);` としてから `var line = await a.AnalyzeAsync("今日、本を読む");` を呼びます。複数行では解析器を再利用してください。

**開発版限定**　[台詞制作の手順](docs/SCENARIO_ja.md)では CSV から「今日(きょう)、本(ほん)を読(よ)む」を作り、推論を含まない別のゲームで表示します。公開プレビューには Scenario と点字変換は含まれません。
[環境別の確認状況](docs/VALIDATION.md)と[任意の音声連携](Packages/com.ayutaz.umecari/Samples~/uPiperIntegration/README.md)も参照してください。

## 特徴

- **公式の Mecari C++ 本体をそのまま実行**します。推論処理は作り直していません。
  ネイティブライブラリは [pymecari](https://github.com/ayutaz/pymecari) と同じものです。
- **読み**（ふりがな向け：東京 → とうきょう）、**発音**（音声合成向け：東京 → とーきょー）、
  **アクセント句**（モーラごとの高低）を取得できます。
- 非同期を基本にした API です。1 つの analyzer を複数のスレッドから同時に使えます。
- モデルは初回に公式リリースから取得し、SHA256（ファイルが正しいかを確かめるハッシュ値）を照合してキャッシュします。
  オフラインでも使えます。
- 音声合成の前段向けに、音素とアクセント記号への変換があります（🚧 作業中）。
- CPU だけで動きます。Sentis や ONNX は不要です。IL2CPP と WebGL に対応しています。
- エディタ拡張があります：**Tools > uMecari > Analyzer / Model Manager / Native Status**

## 動作環境

- Unity **6000.0** 以降
- 初回のモデル取得時のみ、ネットワーク接続が必要です（モデルファイルを自分で用意する場合は不要）。
- メモリ：アクセント付きモデルを読み込むと、約 150 MiB 増えます（macOS arm64 での実測）。

## インストール

### Git URL（おすすめ）

**Window > Package Manager > + > Add package from git URL…** を開き、次を入力します。

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2
```

`Packages/manifest.json` に直接書く場合は、次のとおりです。

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2"
  }
}
```

### tarball

[Releases](https://github.com/ayutaz/uMecari/releases) から `com.ayutaz.umecari-<version>.tgz` をダウンロードし、
**Package Manager > + > Add package from tarball…** で追加します。

どちらの方法でも、ネイティブライブラリ（macOS、Windows x64、Linux x86_64、Android arm64、iOS、WebGL）が入っています。
開発者向けのソースツリーの URL（ネイティブライブラリなし）については、[docs/DISTRIBUTION.md](docs/DISTRIBUTION.md) を見てください。

## クイックスタート

```csharp
using UMecari;
using UnityEngine;

public sealed class MecariQuickStart : MonoBehaviour
{
    private async void Start()
    {
        // 初回はモデル（約 26 MB）をダウンロードしてキャッシュします
        using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);

        var result = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
        Debug.Log(result.Pronunciation); // きょーわいーてんきですね

        foreach (var phrase in result.AccentPhrases)
            Debug.Log($"{phrase.Text}: {phrase.Pronunciation} アクセント核={phrase.AccentType}");
        // 今日は: きょーわ アクセント核=1
        // いい: いー アクセント核=1
        // 天気ですね: てんきですね アクセント核=1
    }
}
```

## 使い方

```csharp
// 同期で解析する（モデルの読み込み後なら、短い文に向いています）
MecariAnalysisResult r = analyzer.Analyze("東京に行きます。");

// まとめて並列で解析する（結果は入力と同じ順）
var results = await analyzer.AnalyzeBatchAsync(lines, maxConcurrency: 4, cancellationToken: ct);

// オフラインにする（ダウンロードしない）
MecariModelManager.Default.OfflineMode = true;

// ファイルや StreamingAssets から読み込む
using var a1 = await MecariAnalyzer.CreateFromFileAsync(path);
using var a2 = await UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(
    "uMecari/mecari_prons_pitch.bin.xz");

// アクセント句の高低（モーラごと。true = 高）
IReadOnlyList<bool> highLow = r.AccentPhrases[0].GetPitchPattern();

// 音素とアクセント記号（🚧）
var phonemes = UMecari.Phonemes.MecariPhonemizer.ToPhonemes(r);
```

- `AccentType == 0` は**平板型**です。`AccentType == null` は**アクセント情報なし**を表します。この 2 つは区別してください。
- WebGL では、モデルを StreamingAssets に入れてアプリと一緒に配る方法をおすすめします。

詳しくは [docs/API.md](docs/API.md) を見てください。

## 対応プラットフォーム

| プラットフォーム | バックエンド | 状況 |
|---|---|---|
| macOS（arm64 / x86_64） | Mono / IL2CPP | ✅ Mono（6000.0 / 6000.3 / 6000.5）、IL2CPP（6000.3 / 6000.5） |
| Windows x64 | Mono / IL2CPP | ✅ Windows 上で実行（6000.3.19f1、公開 DLL の実モデル試験） |
| Linux x86_64 | Mono / IL2CPP | ✅ Mono / IL2CPP プレイヤー（6000.3、GitHub のランナーで実行） |
| iOS（arm64） | IL2CPP | ✅ シミュレーター（実機は 🚧） |
| Android（arm64-v8a） | IL2CPP | ✅ エミュレーター（実機・16 KB ページは 🚧） |
| WebGL | IL2CPP | ✅ headless Chrome / Chromium（6000.0 / 6000.3 / 6000.5。ほかのブラウザーは 🚧。アーカイブは `0.1.0-preview.2` からパッケージに同梱） |
| エディタ | Mono | ✅ macOS（6000.0.87f1 / 6000.3.19f1 / 6000.5.11f1）、Windows x64（6000.3.19f1） |

✅ 確認済み ・ 🚧 作業中 ・ ❌ 非対応 ・ ⏳ 予定

どこで、どのように確かめたかは [docs/STATUS.md](docs/STATUS.md)（英語）にまとめています。

## モデル

モデルはパッケージに含まれません。Google の公式リリース
[`models-20261212`](https://github.com/google/mecari/releases/tag/models-20261212) から取得します。

| `MecariModel` | 出力 | アクセント | サイズ |
|---|---|---|---:|
| `Readings` | 読み（ふりがな向け） | – | 15.0 MB |
| `ReadingsPitch` | 読み（ふりがな向け） | ✔ | 25.9 MB |
| `Prons` | 発音（音声合成向け） | – | 15.0 MB |
| `PronsPitch` | 発音（音声合成向け） | ✔ | 25.9 MB |
| `Tenji` | 点字向け（🚧） | – | 12.6 MB |

キャッシュの場所、オフラインでの使い方、再配布の決まりは [docs/MODELS.md](docs/MODELS.md) を見てください。

## ドキュメント

文書の一覧は [docs/README.md](docs/README.md) にあります（英語）。よく使うもの：

- [API リファレンス](docs/API.md)
- [モデル](docs/MODELS.md)
- [トラブルシューティング](docs/TROUBLESHOOTING.md)
- [設計](docs/ARCHITECTURE.md)
- [変更履歴](CHANGELOG.md)

## コントリビュート

Issue や Pull Request を歓迎します。[CONTRIBUTING.md](CONTRIBUTING.md) を見てください。
脆弱性は公開の Issue にせず、[SECURITY.md](SECURITY.md) の手順で報告してください。
解析結果やモデルの品質に関する問題は、上流の [google/mecari](https://github.com/google/mecari) へお願いします。

## ライセンス

[Apache License 2.0](LICENSE)。メンテナ：ayutaz、yousan。

- **Mecari**（C++ 本体とモデル）：Copyright Google LLC、Apache License 2.0。
  <https://github.com/google/mecari>
- **pymecari**（ネイティブ層と C ABI）：Apache License 2.0。
- 静的にリンクしている依存ライブラリのライセンス表記は、パッケージに同梱しています。
