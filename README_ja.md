# uMecari

[English README](README.md)

[![.NET Tests](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/dotnet-tests.yml)
[![Native Build](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/native-build.yml)
[![Unity Tests](https://github.com/ayutaz/uMecari/actions/workflows/unity-tests.yml/badge.svg)](https://github.com/ayutaz/uMecari/actions/workflows/unity-tests.yml)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/ayutaz/uMecari?include_prereleases&sort=semver)](https://github.com/ayutaz/uMecari/releases)

> [!IMPORTANT]
> **uMecari は [Google Mecari](https://github.com/google/mecari) を Unity から使うための、有志による非公式 SDK です。
> Google の公式製品ではなく、Google との提携・後援・承認の関係もありません。**
> 「Mecari」の名前は、この SDK が何をラップしているかを示すためだけに使っています。

uMecari は、**公式の Mecari C++ 本体**を小さく安定した C ABI 経由でプロセス内から呼び出します。
モデルを作り直したり、別プロセスやサーバーを立てたりせずに、Mecari の読み・発音・語彙アクセントを
C# のオブジェクトとして受け取れます。Unity だけでなく、素の .NET からも使えます。

**uMecari は pymecari のネイティブ層をそのまま使い、推論を作り直してはいません。** ネイティブライブラリは、
兄弟プロジェクトの Python バインディング [pymecari](https://github.com/ayutaz/pymecari) の C ABI 実装を、
固定したコミットからビルドしたものです。pymecari の wheel と同じバイナリ・同じ ABI になります。
uMecari が受け持つのは C# と Unity の側です。

> **現状：リリース前（`0.1.0-preview.1`）の開発中です。** まだ何も公開していません。
> 下の表で 🚧 や ⏳ が付いている項目は、まだ動作を保証していません。
> <!-- TODO(verify): 最初のリリース（upm/v* タグと .tgz）を公開したら、この注意書きを消す。 -->

uMecari の文書では、次の記号で状態を示します：✅ 確認済み ・ 🚧 作業中 ・ ❌ 非対応 ・ ⏳ 予定

## Mecari とは

[Mecari](https://github.com/google/mecari) は Google が開発した、C++20 製の日本語テキスト解析器です
（Copyright Google LLC、Apache License 2.0）。日本語の文を入れると、次を予測します。

- 単語の**読み**。ふりがな・ルビ向けです（東京 → とうきょう、は → は）。
- 実際の**発音**。音声合成向けです（東京 → とーきょー、は → わ）。
- **語彙アクセント**。アクセント句の区切りとアクセント核の位置です（東京方言）。
- 入力の正規化。数字・日付・記号・全角半角などを整えます。

Mecari は品詞や原形を出力しません。そのため uMecari にも、それらの項目はありません。
アクセントは辞書的な**語彙アクセント**で、音声の F0（音の高さの実測値）では**ありません**。

## 特長

- 公式の Mecari C++ 本体を、C ABI v1（`mecari_capi`）経由でプロセス内から実行します。
  ネイティブ層は [pymecari](https://github.com/ayutaz/pymecari) のもので、pymecari の wheel と同じライブラリです。
- 非同期を基本にした C# API：`MecariAnalyzer.CreateAsync` で読み込み、`Analyze` / `AnalyzeAsync` / `AnalyzeBatchAsync` で解析します。
  1 つの analyzer を複数スレッドから同時に使えます。バッチは並列数を抑えて並行実行します。
- 公式の 5 モデル（`readings`・`readings_pitch`・`prons`・`prons_pitch`・`tenji`）を切り替えられます。
- モデルは必要になったときに公式リリースから取得し、**サイズと SHA256 を照合**してからキャッシュします。
  再試行・途中からの再開・オフラインモードにも対応します。ファイル・StreamingAssets・Addressables・
  バイト列から読み込むこともできます。パッケージにモデルは同梱しません。
- 結果は構造化されています。トークン、発音パーツ、モーラごとの高低付きのアクセント句、
  元の文と正規化後の文それぞれへの C# 文字列位置（UTF-16）と UTF-8 バイト位置が取れます。
- piper-plus / uPiper のような音声合成の前段向けに、音素・韻律記号への変換（`UMecari.Phonemes.MecariPhonemizer`）があります。🚧
- エディタ拡張：`Tools > uMecari > Analyzer`・`Model Manager`・`Native Status`。
- CPU のみで動きます。Sentis や ONNX には依存しません。`UMecari.Core` は UnityEngine を参照しないので、.NET 8 でも動きます。
- IL2CPP を前提に設計しています（blittable な P/Invoke、`System.Text.Json` もリフレクションも使わない、`link.xml`）。
  IL2CPP は iOS シミュレータ、Android エミュレータ、WebGL（headless Chrome）のプレイヤーで確認済みです。デスクトップの IL2CPP は 🚧 です。
- WebGL 向けには、同じ C ABI を wasm の静的アーカイブとしてプレイヤーにリンクする `MecariWebGLBackend` があります。
  Unity の WebGL ビルドを headless Chrome で動かし、実推論を確かめました（✅ 6000.0.87f1 / 6000.3.19f1。
  ほかのブラウザ・実機・モデルのダウンロードは 🚧）（[docs/WEBGL.md](docs/WEBGL.md)）。

## 現状

### 確認できていること

特に断りがなければ、2026-12-15 に macOS 26.2（Apple M4 Max）上で、pymecari `09bec65` からビルドしたライブラリで
確かめました（pymecari 側で google/mecari `8c688b8` を固定しています。`native/upstream/PYMECARI` を参照）。
「ローカル」は、メンテナの手元のマシンで行ったという意味で、CI ではありません。

**ネイティブライブラリ**

- ✅ **macOS**：`macos-arm64`（5,208,248 バイト、ABI v1 の 12 関数だけを公開、最小 macOS 11.0）と
  `macos-x86_64`（5,413,984 バイト、Rosetta 上で smoke テスト）。`lipo` でまとめた universal 版は 10,631,352 バイトです。
  現在の固定コミットでビルドし直しても、結果は同じでした。
- ✅ **Linux aarch64**：Mac 上の Docker（`manylinux_2_28_aarch64` コンテナ、clang 22.1.8 と gcc-toolset-15 の libstdc++、
  C++ ランタイムは静的リンク）で、**ひとつ前の**固定コミット `e574794` からビルドしました（C ABI のヘッダは同一です）。
  `libmecari_capi.so` は 5,990,992 バイト、12 関数を公開、必要なのは GLIBC 2.27 / GLIBCXX 3.4.21 で、smoke テストも通りました。
  `09bec65` では GitHub Actions でビルドし直しました（下を参照）。ローカルではまだビルドし直していません。
- ✅ **Android arm64-v8a**：`.so` は 4,117,216 バイト（strip 済み。NDK 28.2、API 24、LOAD セグメントは 16 KB 境界、12 関数を公開）で、
  エミュレータで smoke テストが通りました。**iOS**：実機用とシミュレータ用の静的ライブラリ、xcframework をビルドし、
  iOS シミュレータで C の smoke テストが通りました。[docs/MOBILE.md](docs/MOBILE.md) を見てください。
- ✅ **WebGL の静的アーカイブ**：上流の emsdk 3.1.38 と 4.0.19 でビルドしました。3.1.38 版は Unity 6000.0〜6000.3 向けです
  （6000.0.87f1 と 6000.3.19f1 が同梱する Emscripten は 3.1.39-git（上流 `a2ee372`、Unity 版の clang 17）ですが、3.1.38 のアーカイブで
  問題なくリンクできます）。node でのテストでは、出力がネイティブ版とバイト単位で一致しました（16/16：4 モデル × 4 文）。
  Unity の WebGL プレイヤーは、下の「プレイヤー」と [docs/WEBGL.md](docs/WEBGL.md) を見てください。
- ✅ **GitHub Actions の *Native Build***（GitHub ホストのランナー、固定コミット `09bec65`、2026-12-15、
  [実行 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)、コミット `6f04201`）：ビルドと検証が通りました。
  検証の内容は、ABI v1 の 12 関数だけを公開していること、依存ライブラリの確認、実モデルでの smoke テスト
  （`scripts/compat/smoke.py`、ctypes、`prons_pitch`：今日はいい天気ですね → きょー わ いー てんき です ね）です。
  - **Linux x86_64** と **Linux aarch64**（`manylinux_2_28`）：`libmecari_capi.so` は 5,818,264 バイト / 5,990,992 バイト、
    必要なのは最大で GLIBC_2.27 / GLIBCXX_3.4.21 です。
  - **Windows x64**（clang-cl）：`mecari_capi.dll` は 4,760,576 バイト、依存は KERNEL32、ADVAPI32、dbghelp だけです（CRT は静的リンク）。
  - **Windows arm64**（opt-in のラベル、[実行 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)）：
    `mecari_capi.dll` は 4,412,416 バイト、依存は KERNEL32 と dbghelp です。
  - **macOS x86_64**：5,399,072 バイト。`macos-arm64` も同じ実行でビルドしました。その検証と universal 版は、同じ固定コミットの
    [実行 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974) で通っています。
  - Linux 版のライブラリは、`__start_pb_defaults` / `__stop_pb_defaults`（lld のセクション用シンボル）も公開しています。CI では
    警告にとどめています。修正（`-Wl,-z,start-stop-visibility=hidden`）は pymecari に受け入れられており、固定コミットの更新待ちです。

  Linux と Windows で動かしたのはネイティブライブラリだけです（Python の ctypes での smoke テストと、Linux x86_64 での .NET テスト）。
  Unity エディタやプレイヤーは動かしていません。

**正しさ**

- ✅ **golden データ**：4 モデル × 359 文を pymecari 版のライブラリで作りました。ひとつ前の固定コミットと現在の固定コミットで、
  バイト単位で同じです。
- ✅ **公式 CLI との互換**（Linux aarch64、Docker、`scripts/compat/compare.py`）：4 モデルすべてで 379 行を比べました
  （空行・改行だけの 14 行は仕様どおり対象外）。発音・アクセント核・アクセント句の区切り・正規化後の文は 379/379 で一致しました。
  トークン分割は 377/379 が完全に一致し、残る 2 件は、正規化で展開されるトークン（`㈱` → `(株)`）を CLI が発音パーツごとに
  別の行で出すための違いだけです。
- ✅ **pymecari の Python 側の変換との一致**：1,443 件がすべて同じでした（トークン、位置、発音パーツ、アクセント句、高低、
  音素、韻律記号）。uMecari が意図して変えている点（例：アクセント不明は `null` で、`0` にはしない）は
  [docs/PHONEMES.md](docs/PHONEMES.md) にまとめています。
- ✅ 必須の 4 モデル（リリース `models-20261212`）の SHA256 は、`MecariModelCatalog` に埋め込んだ値と一致しています。

**テスト**

- ✅ **.NET**（net8.0、実ライブラリとモデルを使用、macOS arm64）：1,980 件中 1,978 件が成功、2 件スキップ
  （opt-in の実ダウンロードのテストと、`UMECARI_NATIVE_LIB` を指定したときのライブラリ欠落のテスト）、失敗 0。
- ✅ **GitHub Actions の *.NET Tests***（[実行 49497091090](https://github.com/ayutaz/uMecari/actions/runs/49497091090)、
  コミット `6f04201`）：すべてのジョブが成功しました。*Native-backed tests (linux-x86_64)* も含みます。これは、CI でビルドした
  Linux x86_64 のライブラリと実モデルを使って、`UMecari.Core` の NUnit テストを動かすジョブです。
- ✅ **Unity 6000.3.19f1 エディタ**（macOS arm64、Mono）：EditMode 4/4、PlayMode 34/34（実際のネイティブ推論を含む）、スキップ 0。
  コードを含むサンプル 5 つは、エラーも警告もなくコンパイルできます（実行はまだです）。
- ✅ **Unity 6000.0.87f1 エディタ**（macOS arm64、Mono）：コンパイルはエラー 0・警告 0（プロジェクト、テスト、サンプル 5 つ。
  サンプルは実行していません）、EditMode 4/4、PlayMode 34/34（実際のネイティブ推論を含む）、スキップ 0。

**プレイヤー**（特に書かない限り Unity 6000.3.19f1、smoke 用のランナー、実モデル `prons_pitch`、WebGL 以外は
ネイティブバックエンド、`IsRealInference == true`）。どれも `今日はいい天気ですね。` → `きょーわいーてんきですね`、アクセント句は
今日は（1, HLL）・いい（1, HL）・天気ですね（1, HLLLLL）でした。

- ✅ macOS のスタンドアロンプレイヤー（Mono）。6000.3.19f1 に加え、6000.0.87f1 でも universal のプレイヤーを作り、
  arm64 と x86_64（Rosetta）の両方で実行しました。
- ✅ iOS の **IL2CPP** プレイヤーを iOS シミュレータで実行（iPhone 17 Pro、iOS 26.0、arm64、Xcode 26.0.1）。実機ではまだです。
- ✅ Android の **IL2CPP** プレイヤー（arm64-v8a の APK 19,095,589 バイト、minSdk 25 / target 36）を arm64 エミュレータで実行
  （API 36、4 KB ページ）。実機と 16 KB ページの端末ではまだです。
- ✅ **Unity の WebGL** プレイヤー（IL2CPP、スレッドなし、圧縮なし）を Unity 6000.0.87f1 と 6000.3.19f1 でビルドし、
  macOS 上の headless Chrome 159 でローカルのサーバーから実行しました。バックエンドは `webgl`、モデルは StreamingAssets から読み、
  出力はネイティブ版の golden データと一致しました。ほかのブラウザ、実機、Unity 側での gzip / brotli 圧縮ビルド、WebGL での
  モデルのダウンロード、Unity 6000.5（Emscripten 4）、GitHub の `webgl.yml` ワークフローは 🚧 です。
  サイズと時間は [docs/WEBGL.md](docs/WEBGL.md) にあります。

IL2CPP 全体としては 🚧 です。WebGL 以外で確認できているのは、上のモバイルの 2 つだけです。手順と注意点は [docs/MOBILE.md](docs/MOBILE.md) にあります。

**まだ確認していないこと**：Unity 6000.0.x での WebGL 以外の IL2CPP プレイヤーとモバイルのプレイヤー・実機（6000.0 で動かしたのは、エディタ、
macOS の Mono プレイヤー、WebGL だけです）、macOS / Windows / Linux のスタンドアロンでの IL2CPP、Windows と Linux の
プレイヤーとエディタ、iOS / Android の実機、16 KB ページの Android 端末、headless Chrome 以外のブラウザと実機での WebGL、
CI 上の Unity ワークフロー（[CI](#ci) を参照）、OpenJTalk のフルコンテキストラベルとの互換。

既知の制限：公式の Mecari CLI は macOS ではビルドできません（gloop のファイバーが原因）。`mecari_build_info` は
`pymecari_native_version: 0.0.0+unknown` を返します（pymecari 側の制限です）。

### プラットフォーム

| プラットフォーム | ネイティブのビルド | ネイティブの smoke / 実推論 | Unity エディタ | プレイヤー（Mono） | プレイヤー（IL2CPP） |
|---|---|---|---|---|---|
| macOS arm64 | ✅ ローカル、GitHub Actions | ✅ | ✅ 6000.0.87f1、6000.3.19f1 | ✅ 6000.0.87f1、6000.3.19f1 | 🚧 未実行 |
| macOS x86_64 / universal | ✅ ローカル、GitHub Actions | ✅ x86_64 は Rosetta で | 🚧 | ✅ 6000.0.87f1 の universal プレイヤー、x86_64 は Rosetta で | 🚧 |
| Linux aarch64 | ✅ GitHub Actions（`09bec65`）、ローカルの Docker（ひとつ前の固定コミット `e574794`） | ✅ smoke（CI とローカル）、CLI との比較（ローカル） | ⏳ | ⏳ | ⏳ |
| Linux x86_64 | ✅ GitHub Actions（`09bec65`） | ✅ smoke と .NET テスト（CI） | 🚧 | 🚧 | 🚧 |
| Windows x64 | ✅ GitHub Actions（`09bec65`、clang-cl） | ✅ smoke（CI） | 🚧 | 🚧 | 🚧 |
| Windows arm64 | ✅ GitHub Actions（`09bec65`、opt-in） | ✅ smoke（CI） | ⏳ | ⏳ | ⏳ |
| Android arm64-v8a | ✅ ローカル | ✅ エミュレータ | – | 🚧 | ✅ エミュレータ（API 36、4 KB ページ） |
| iOS（静的ライブラリ） | ✅ ローカル | ✅ シミュレータ | – | – | ✅ シミュレータ（iOS 26.0） |
| WebGL（wasm の静的アーカイブ） | ✅ ローカル（emsdk 3.1.38 / 4.0.19） | ✅ node、✅ headless Chrome 159（macOS） | – | – | ✅ 6000.0.87f1、6000.3.19f1 を headless Chrome で。🚧 ほかのブラウザ、実機、6000.5 |

OS ごとのビルド手順は [docs/BUILDING.md](docs/BUILDING.md)、Android / iOS は [docs/MOBILE.md](docs/MOBILE.md)、
WebGL は [docs/WEBGL.md](docs/WEBGL.md)、今後の予定は [docs/ROADMAP.md](docs/ROADMAP.md) にあります（いずれも英語）。

<!-- TODO(verify): macos-arm64 の検証と universal 版を、ほかのターゲットと同じ Native Build の実行で通す。pymecari の固定コミットを更新したあと、Linux 版から pb_defaults のセクション用シンボルが消えたことを確かめる。 -->
<!-- TODO(verify): Linux x86_64 / aarch64、Windows x64 / arm64、macOS x86_64 での Unity エディタとプレイヤー（Mono、IL2CPP）。macOS / Windows / Linux のスタンドアロン IL2CPP プレイヤー。 -->
<!-- TODO(verify): ほかのブラウザ・実機での WebGL、WebGL でのモデルのダウンロード、Unity 6000.5（Emscripten 4）での WebGL ビルド。iOS / Android の実機での実行（16 KB ページの Android 端末を含む）。 -->

### CI

push と pull request で動くのは、ライセンスの要らない検査だけです（実ネイティブライブラリでの .NET テスト、
Unity Compile、ネイティブビルド）。Unity エディタを使うワークフロー（テスト、プレイヤービルド、IL2CPP、WebGL）は
**手動実行専用**です。Unity エディタはどのランナーでもライセンスの有効化なしには起動できないため、ライセンス用の
シークレットを設定したうえで手動で動かします。シークレットが無いと失敗します（黙って成功にはなりません）。
Unity 側の確認は、リリースのたびにローカルで行います（[docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md)）。
Unity のライセンス用シークレットは設定していない（メンテナの判断です）ため、Unity エディタを使うワークフローは GitHub 上で一度も動いていません。

GitHub ホストのランナーで成功したもの（2026-12-15、固定コミット `09bec65`）：
[*Native Build*](https://github.com/ayutaz/uMecari/actions/runs/49497090980)（Linux x86_64 / aarch64、Windows x64、macOS。
Windows arm64 は [opt-in の実行](https://github.com/ayutaz/uMecari/actions/runs/49480540593)）、
[*.NET Tests*](https://github.com/ayutaz/uMecari/actions/runs/49497091090)（Linux x86_64 で実ネイティブライブラリを使うジョブを含む）、
[*Unity Compile*](https://github.com/ayutaz/uMecari/actions/runs/49497091001)（ライセンス不要）、
[*Native WebGL*](https://github.com/ayutaz/uMecari/actions/runs/49494350269)（wasm のアーカイブと node での smoke テスト）。
同じ固定コミットで、[*Compatibility*](https://github.com/ayutaz/uMecari/actions/runs/49474627027)（Linux x86_64 でライブラリと公式 CLI を比較。4 モデルすべてで、読み・アクセント・句境界が 379/379 一致）と
[*Native Mobile*](https://github.com/ayutaz/uMecari/actions/runs/49474627087)（iOS arm64 とシミュレーター、Android arm64-v8a）も成功しています（コミット `e0179eb`）。[docs/CI_SETUP.md](docs/CI_SETUP.md) を見てください。

## 動作要件

- Unity **6000.0** 以降（C# 9）。Unity 6000.0.87f1 と 6000.3.19f1 で試しています（macOS。[現状](#現状) を参照）。
  素の .NET なら .NET 8（テストで使っています）。
- `mecari_capi` のネイティブバイナリがあるプラットフォーム（[プラットフォーム](#プラットフォーム)を参照）。
- 初めてモデルを使うときのネットワーク接続。モデルファイルを自分で用意する場合は不要です。
- メモリ：アクセント付きモデルは圧縮時で約 26 MB あり、ネイティブ側のメモリに展開されます
  （上限は `MecariSettings.MaxDecompressedBytes`、既定 512 MiB）。macOS arm64（.NET）での実測では、読み込みで
  RSS が `readings` / `prons` は約 103 MiB、アクセント付きモデルは約 148 MiB 増えます
  （2026-12-15、Apple M4 Max。[docs/BENCHMARKS.md](docs/BENCHMARKS.md)）。
  モバイル端末ではまだ測っていません。

## インストール

> [!NOTE]
> ネイティブバイナリは `main` / `develop` ブランチには置いていません。CI でビルドし、
> リリース成果物（`upm` ブランチと `upm/vX.Y.Z` タグ、GitHub Release の `.tgz`）にだけ含めます。
> **リリース・`upm` ブランチ・タグは、まだ 1 つもありません。** そのため方法 A と B は、最初のリリースを公開するまで使えません。
> それまでは方法 C を使い、ネイティブライブラリを自分でビルドしてください。
> 詳しくは [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md) を見てください。

### 方法 A：バイナリ入りの Git URL（おすすめ。⏳ 最初のリリース後）

Unity で **Window > Package Manager > + > Add package from git URL…** を開き、次を入力します。

```
https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1
```

この URL は、最初のリリースで `upm` ブランチと `upm/v0.1.0-preview.1` タグを公開してはじめて使えるようになります。
`upm` ブランチはパッケージを（ネイティブバイナリごと）ルートに置いているので、`?path=` は要りません。
`Packages/manifest.json` に直接書く場合は次のとおりです。

```json
{
  "dependencies": {
    "com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1"
  }
}
```

ローカルでのリリース予行演習（公開はしていません）では、macOS universal・Android・iOS（実機用とシミュレータ用）の
プラグインを入れたパッケージ（178 ファイル）を、新規の Unity 6000.3.19f1 プロジェクトへ `file:` のフォルダ、
`git+file://` の `upm/v*` タグ、`.tgz`（19.06 MB）の 3 通りで入れました。エラーは 0 件で、実推論が動き、
パッケージのテストは EditMode 4/4・PlayMode 21/21 でした（その後にテストを追加する前の数です）。
[docs/DISTRIBUTION.md](docs/DISTRIBUTION.md) を見てください。

<!-- TODO(verify): 最初の upm/v* タグを公開し、新規プロジェクトへ入れて確認する。URL は release.yml と揃える。 -->

### 方法 B：GitHub Releases の tarball（⏳ 最初のリリース後）

[Releases](https://github.com/ayutaz/uMecari/releases) から `com.ayutaz.umecari-<version>.tgz` を取得し、
**Package Manager > + > Add package from tarball…** で追加します。

### 方法 C：ソースツリーの Git URL（開発者向け）

```
https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari
```

リリース後は、`…?path=/Packages/com.ayutaz.umecari#v0.1.0-preview.1` のようにタグで版を固定できます（タグはまだありません）。
この方法では C# のソースだけが入り、**ネイティブバイナリは入りません**。ライブラリを自分でビルドし、
`Runtime/Plugins/<platform>/` へ置いてください（[docs/BUILDING.md](docs/BUILDING.md)）。置かないと、
`MecariAnalyzer` が `MecariNativeException`（ネイティブライブラリを読み込めない）を投げます。

OpenUPM での配布は ⏳ 予定です。

## クイックスタート

```csharp
using UMecari;
using UnityEngine;

public sealed class MecariQuickStart : MonoBehaviour
{
    private async void Start()
    {
        // 初回は公式リリースから約 26 MB を取得し、SHA256 を照合して
        // Application.persistentDataPath/uMecari にキャッシュします。
        using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);

        var r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
        Debug.Log(r.Pronunciation);

        foreach (var t in r.Tokens)
            Debug.Log($"{t.Surface} [{t.Start},{t.End}) → {t.Pronunciation}");

        foreach (var p in r.AccentPhrases)
            Debug.Log($"{p.Text}: {p.Pronunciation} アクセント={p.AccentType?.ToString() ?? "なし"}");
    }
}
```

この文を `prons_pitch` で解析したときに、ネイティブライブラリが返す内容の例です
（[`tests/golden/prons_pitch.jsonl`](tests/golden/prons_pitch.jsonl) より）。この golden データは、pymecari 版のライブラリで
macOS arm64 上に作ったものです（✅）。

| 表層 | pron | phrase_start | accent_type | 特殊 |
|---|---|---|---|---|
| 今日 | きょー | ✔ | 1 | |
| は | わ | | 0 | |
| いい | いー | ✔ | 1 | |
| 天気 | てんき | ✔ | 1 | |
| です | です | | 0 | |
| ね | ね | | 0 | |
| 。 | sil-m | | 0 | ✔ |

`r.Pronunciation` は特殊パーツを除いた発音をつないだもので、`きょーわいーてんきですね` になります。
C# の結果までは、プレイヤーの smoke テスト（✅、Unity 6000.3.19f1：macOS の Mono、iOS シミュレータの IL2CPP、
Android エミュレータの IL2CPP、headless Chrome での WebGL。Unity 6000.0.87f1：macOS の Mono、headless Chrome での WebGL）で
確かめました。`Pronunciation` は `きょーわいーてんきですね`、アクセント句は
今日は（1, HLL）・いい（1, HL）・天気ですね（1, HLLLLL）です。

`readings` モデルでは、同じ文が `きょう / は / いい / てんき / です / ね` になります
（ふりがな向けなので、長音にせず、助詞も表記どおりです）。

## 使い方

### 同期で解析する

`Analyze` は呼び出したスレッドで実行します。モデルを読み込んだ後なら、短い文には十分です。
`CreateFromFile` は読み込みの間ブロックするので、メインスレッドでは非同期版を使ってください。

```csharp
using var analyzer = MecariAnalyzer.CreateFromFile("/path/to/mecari_prons_pitch.bin.xz");
MecariAnalysisResult r = analyzer.Analyze("東京に行きます。");
```

### まとめて（並列で）解析する

```csharp
var progress = new Progress<MecariBatchProgress>(p => Debug.Log($"{p.Completed}/{p.Total}"));
IReadOnlyList<MecariAnalysisResult> results =
    await analyzer.AnalyzeBatchAsync(lines, maxConcurrency: 4, progress: progress, cancellationToken: ct);
// 結果は入力と同じ順に並びます。0 を渡すと MecariSettings.DefaultMaxConcurrency（ProcessorCount）。
```

始まったネイティブ呼び出しは途中で止められません。キャンセルすると、まだ始まっていない項目が実行されなくなります。

### 取得の進み具合・キャッシュ・オフラインモード

```csharp
var progress = new Progress<MecariDownloadProgress>(p => Debug.Log($"{p.Model}: {p.Fraction:P0}"));
using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.Readings, progress: progress);

MecariModelManager.Default.OfflineMode = true;   // 環境変数 UMECARI_OFFLINE=1 でも同じ
```

キャッシュの置き場所、ミラー、再試行、エラーの種類は [docs/MODELS.md](docs/MODELS.md) にまとめています。

### ファイル・StreamingAssets・バイト列から読み込む

```csharp
// ディスク上のファイル（.bin.xz または展開済みの .bin）。読み込みはバックグラウンドスレッドで行います
using var a1 = await MecariAnalyzer.CreateFromFileAsync(path);

// StreamingAssets（Android と WebGL では UnityWebRequest で読みます）
using var a2 = await UMecari.Unity.MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(
    "uMecari/mecari_prons_pitch.bin.xz");

// バイト列（Addressables や独自の取得処理など）。先に中身を照合します
var spec = MecariModelCatalog.Get(MecariModel.PronsPitch);
MecariModelSource.Validate(bytes, spec);              // サイズと SHA256
using var a3 = MecariAnalyzer.CreateFromBytes(bytes, modelName: spec.Name);
```

**WebGL** では、モデルを StreamingAssets に入れてアプリと一緒に配り、`CreateFromStreamingAssetsAsync` で読み込むことを
おすすめします。headless Chrome で確かめたのはこの方法です（✅）。WebGL のプレイヤー内でモデルをダウンロードする方法は、
まだ確かめていません（🚧）。

### アクセント句と高低パターン

```csharp
using System.Linq;

foreach (var phrase in r.AccentPhrases)
{
    IReadOnlyList<bool> highLow = phrase.GetPitchPattern(); // モーラごと。true = 高
    Debug.Log($"{phrase.Pronunciation} [{string.Join("", highLow.Select(h => h ? "H" : "L"))}]");
}
```

- `AccentType == 0` は**平板型**です。`AccentType == null` は**アクセント情報なし**です
  （アクセントのないモデル、または不明）。`null` を `0` と同じに扱わないでください。
- `MecariPronPart.AccentType` は予測そのままのパーツ単位の値です。`MecariAccentPhrase.AccentType` はアクセント句単位の核の位置です。

### 音素・韻律記号（音声合成の前段）🚧

```csharp
using UMecari.Phonemes;

IReadOnlyList<string> phonemes = MecariPhonemizer.ToPhonemes(r);        // 音素列
IReadOnlyList<string> prosody  = MecariPhonemizer.ToProsodySymbols(r);  // 音素 + piper-plus 形式のアクセント記号
IReadOnlyList<string> fromKana = MecariPhonemizer.KanaToPhonemes("キョーワ");
```

`prons_pitch` モデルを使ってください。音素の一覧、韻律記号、確認状況は [docs/PHONEMES.md](docs/PHONEMES.md) にあります。
<!-- TODO(verify): 音素・韻律記号の出力を piper-plus / uPiper の基準と照合し、確認済みの出力例をここに載せる。 -->

### かなの変換

```csharp
MecariKana.ToKatakana(r.Pronunciation);   // きょーわ… → キョーワ…
```

## モデル

uMecari はモデルを同梱しません。公式リリース
[`models-20261212`](https://github.com/google/mecari/releases/tag/models-20261212) から取得し、
`MecariModelCatalog` に埋め込んだサイズと SHA256 で照合します。

| `MecariModel` | キー | サイズ | 出力 | アクセント | 用途 |
|---|---|---:|---|---|---|
| `Readings` | `readings` | 15.0 MB | 読み（ふりがな向け） | – | ルビ・ふりがな |
| `ReadingsPitch` | `readings_pitch` | 25.9 MB | 読み（ふりがな向け） | ✔ | アクセント記号付きのふりがな |
| `Prons` | `prons` | 15.0 MB | 発音（音声合成向け） | – | 音声合成用のかな。小さめ |
| `PronsPitch` | `prons_pitch` | 25.9 MB | 発音（音声合成向け） | ✔ | 音声合成。音素と韻律記号 |
| `Tenji` | `tenji` | 12.6 MB | 点字向け | – | 日本語点字（任意。🚧 未確認） |

- **readings** はふりがな向けです。長音にせず、助詞も表記どおりです（東京 = とうきょう、は = は）。
- **prons** は音声合成向けです。長音にし、助詞は発音どおりです（東京 = とーきょー、は = わ）。
- SHA256 を含む全項目、プラットフォームごとのキャッシュの場所、オフラインでの使い方、再配布の決まりは
  [docs/MODELS.md](docs/MODELS.md) にあります。

モデルは Google が Apache License 2.0 で公開しています。アプリにモデルを**同梱して再配布する**場合
（StreamingAssets や Addressables など）は、そのライセンスに従い、帰属表示を残してください。

## エディタ拡張

| メニュー | できること |
|---|---|
| **Tools > uMecari > Analyzer** | 文を入れてモデルを選ぶと、トークン（UTF-16 / UTF-8 位置）、モーラ、アクセント句（高低）、音素・韻律記号、処理時間、バックエンドとビルド情報を表示します。**Copy JSON** でネイティブの生の出力をコピーできます。 |
| **Tools > uMecari > Model Manager** | キャッシュ済みモデルの取得・照合・削除、オフラインモードの切り替え、キャッシュフォルダの確認ができます。 |
| **Tools > uMecari > Native Status** | ネイティブライブラリが読み込めるか、ABI バージョン、`build_info` の JSON、どの `Plugins/<platform>` にバイナリがあるかを表示します。不具合報告に貼り付けてください。 |

メニューが登録されることは、Unity 6000.0.87f1 と 6000.3.19f1 の EditMode の smoke テストで確かめています（✅）。
<!-- TODO(verify): ネイティブライブラリを入れた状態でエディタ拡張を手で操作して確かめる。 -->

## サンプル

**Package Manager > uMecari > Samples** から取り込めます。

| サンプル | 内容 |
|---|---|
| Basic Analysis | モデルを取得して文を解析し、発音・トークン・アクセント句を表示します。 |
| Pitch Accent Viewer | 語彙アクセントの高低をモーラごとの箱で描きます。アクセント付きモデルを切り替えられます。 |
| Furigana Demo | トークンの位置から、プレーンテキスト・HTML の `<ruby>`・TextMeshPro のリッチテキストでふりがなを作ります。 |
| Batch Analysis | `AnalyzeBatchAsync` を、進み具合の表示・キャンセル・時間計測つきで動かします。 |
| Offline Demo | ネットワークを使わず、StreamingAssets のモデルを読み込みます。 |
| uPiper Integration | 🚧 uMecari を uPiper の日本語音素化の前段として使います（アダプタは `.cs.txt` で同梱。uPiper が必要）。 |

上の 5 つは、Unity 6000.0.87f1 と 6000.3.19f1 でエラーも警告もなくコンパイルできます（✅）。まだ実行はしていません。
<!-- TODO(verify): ネイティブライブラリを入れて、サンプルを Play Mode で実行する。 -->

## 構成

```
 アプリのコード（Unity / .NET）
        │
        ▼
 UMecari  ─ 公開 API：MecariAnalyzer、MecariModelManager、結果の型、MecariPhonemizer
        │
        ▼
 UMecari.Backend.IMecariBackend
        ├── NativeBackend         P/Invoke → mecari_capi（C ABI v1）       デスクトップ・モバイル
        ├── MecariWebGLBackend    DllImport("__Internal") → wasm の静的版   WebGL（headless Chrome ✅）
        └── MockBackend           偽の出力。テスト専用で、暗黙に選ばれることはない
        │
        ▼
 mecari_capi（libmecari_capi.dylib / .so / mecari_capi.dll。iOS と WebGL は静的な .a）
   = pymecari の C ABI 実装を、native/upstream/PYMECARI のコミット（09bec65）でビルドしたもの
        │
        ▼
 公式 Mecari C++ 本体（google/mecari 8c688b8。pymecari 側で固定）：
 NormalizeAndRewrite → Analyze → PredictAccents → トークン抽出。ICU データは埋め込み
```

アセンブリは 3 つです。`UMecari.Core`（UnityEngine を参照しない。.NET のテストでもビルドする）、
`UMecari.Runtime`（Unity との橋渡し：UnityWebRequest での取得、StreamingAssets、ライフサイクル）、`UMecari.Editor`。
スレッド、メモリの所有、位置の変換、エラーの対応、Unity のライフサイクル、pymecari のネイティブ層の使い方は
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) に詳しく書いています。

## 関連プロジェクト

- **[pymecari](https://github.com/ayutaz/pymecari)**：兄弟プロジェクトの、非公式の Python バインディングです。
  uMecari は pymecari の C ABI 実装を固定コミット（`native/upstream/PYMECARI`）からビルドして使うので、
  バイナリ・C ABI v1（`native/include/mecari_capi/mecari_capi.h` は pymecari のヘッダの写しです）・テスト用コーパスが共通です。
  ネイティブ層を変えるときは、先に pymecari を直します。pymecari にまだ入っていないプラットフォーム向けのパッチ
  （Android、WebGL）はこのリポジトリに置き、pymecari への提案として [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md) に一覧しています。
- **[uPiper](https://github.com/ayutaz/uPiper)**：piper / piper-plus をもとにした Unity 向け音声合成です。
  uMecari は、その日本語の発音と韻律記号を提供できます（🚧）。
- **[google/mecari](https://github.com/google/mecari)**：上流のプロジェクトです。モデルや解析の品質に関する問題は上流へ、
  uMecari 自体の問題はこのリポジトリへ報告してください。

## 文書

| 文書 | 内容 |
|---|---|
| [docs/API.md](docs/API.md) | API リファレンス |
| [docs/MODELS.md](docs/MODELS.md) | モデル、キャッシュ、オフライン、照合、エラー |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 設計、スレッド、メモリ、ライフサイクル、ネイティブ構成 |
| [docs/PHONEMES.md](docs/PHONEMES.md) | 音素と韻律記号 |
| [docs/BUILDING.md](docs/BUILDING.md) | ネイティブライブラリのビルド、テストの実行 |
| [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) | よくあるエラーと対処 |
| [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md) | バイナリの配布方法 |
| [docs/CI_SETUP.md](docs/CI_SETUP.md) | CI のワークフローとシークレット |
| [docs/ROADMAP.md](docs/ROADMAP.md) | ロードマップと既知の課題 |
| [CHANGELOG.md](CHANGELOG.md) | 変更履歴 |

docs/ 以下の文書は英語です。

## 貢献とセキュリティ

貢献を歓迎します。[CONTRIBUTING.md](CONTRIBUTING.md) を見てください。
脆弱性は公開の Issue ではなく、[SECURITY.md](SECURITY.md) の手順で非公開で報告してください。

## ライセンスと帰属表示

uMecari は [Apache License 2.0](LICENSE) で公開しています。
メンテナ：ayutaz、yousan。

- **Mecari**（C++ 本体とモデル）：Copyright Google LLC、Apache License 2.0、
  <https://github.com/google/mecari>。ネイティブライブラリは上流の固定コミットからビルドし、
  Mecari の推論の処理には手を加えていません。
- **pymecari**：ネイティブ層（C ABI の実装、ビルドスクリプト、移植用パッチ）と C ABI のヘッダ。Apache License 2.0。
  `native/upstream/PYMECARI` に固定したコミットを使います。
- ネイティブライブラリは、上流が依存するライブラリ（Abseil、ICU、FlatBuffers、XZ など）を静的にリンクしています。
  それらのライセンス表記はリリースパッケージに同梱します。
  <!-- TODO(verify): 静的リンクしている依存ライブラリのライセンス表記一覧を完成させる。 -->

「Google」と「Mecari」の名前は、上流のプロジェクトを示すためだけに使っています。このプロジェクトは Google の承認を受けていません。
