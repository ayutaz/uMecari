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

> **現状：リリース前（`0.1.0-preview.1`）の開発中です。** タグ `v0.1.0-preview.1` は作成済みですが、GitHub Release は
> まだ**下書き**（未公開）で、`upm` ブランチもまだありません。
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

現在の固定コミットは pymecari `b481dc9` です（pymecari 側で google/mecari `8c688b8` を固定しています。
`native/upstream/PYMECARI` を参照。C ABI のヘッダは、ひとつ前の固定コミット `09bec65` から変わっていません）。
下の確認はどれも 2026-12-15 か 2026-12-16 に行いました。場所は、macOS 26.2（Apple M4 Max）のローカル（「ローカル」はメンテナの手元のマシンで、
CI ではありません）か、実行へのリンクを付けた GitHub ホストのランナーです。**（b481dc9）** と書いた項目は現在の固定コミットで
確かめたものです。それ以外は、特に断りがなければ、以前の固定コミット（主に `09bec65`）からビルドしたライブラリで確かめたもので、
`b481dc9` ではまだやり直していません。

**ネイティブライブラリ**

- ✅ **macOS arm64（b481dc9）**：`libmecari_capi.dylib` は 5,208,552 バイト（ローカル）、ABI v1 の 12 関数だけを公開、最小 macOS 11.0、
  smoke テストも通りました。出力は `tests/golden`（4 モデル × 391 文）とバイト単位で一致し、`mcorpus` 形式の出力も
  pymecari の `tests/data/golden`（4 モデル × 391 文）と一致しました。
- ✅ **macOS x86_64 / universal（b481dc9）**：ローカルの `macos-x86_64` は 5,414,288 バイト、`lipo` でまとめた universal 版は
  10,631,656 バイトです。Rosetta 上の x86_64 版と universal 版（arm64 のスライス）の両方で、4 モデル × 391 文の出力が
  `tests/golden` とバイト単位で一致しました。
- ✅ **Linux aarch64**：Mac 上の Docker（`manylinux_2_28_aarch64` コンテナ、clang 22.1.8 と gcc-toolset-15 の libstdc++、
  C++ ランタイムは静的リンク）で、以前の固定コミット `e574794` からローカルでビルドしました（C ABI のヘッダは同一です）。
  `libmecari_capi.so` は 5,990,992 バイト、12 関数を公開、必要なのは GLIBC 2.27 / GLIBCXX 3.4.21 で、smoke テストも通りました。
  **（b481dc9）** GitHub Actions でビルドし直して検証しました（下を参照）。ローカルではまだビルドし直していません。
- ✅ **Android arm64-v8a**（以前の固定コミット、ローカル。Bionic 上の gloop 用に uMecari が置いていた仮のパッチを使ってビルドしました。
  このパッチと同じ修正は pymecari `b481dc9` に入っています）：`.so` は 4,117,216 バイト（strip 済み。NDK 28.2、API 24、
  LOAD セグメントは 16 KB 境界、12 関数を公開）で、エミュレータで smoke テストが通りました。**iOS**（以前の固定コミット、ローカル）：
  実機用とシミュレータ用の静的ライブラリ、xcframework をビルドし、iOS シミュレータで C の smoke テストが通りました。
  [docs/MOBILE.md](docs/MOBILE.md) を見てください。
  **（b481dc9）** GitHub Actions の *Native Mobile*（[実行 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)）で、
  削除した 0200 の仮のパッチなしで両方をビルドしました。Android arm64-v8a の `.so` は ELF の検査を通り、すべての LOAD セグメントが
  16 KB 以上の境界にそろっていました（静的な検査だけで、実行はしていません）。iOS は実機用とシミュレータ用のライブラリをビルドし、
  iOS シミュレータで実モデルを使った `capi_smoke` が通りました（`engine_create` 5039.5 ms、解析 11.24 ms、今日 → ^きょ!ー）。
  リリースのワークフローがビルドした `b481dc9` のライブラリは、Android エミュレータと iOS シミュレータの Unity IL2CPP プレイヤーで
  動かしました（下の「プレイヤー」を参照）。
  <!-- TODO(verify): b481dc9 で Android / iOS をローカルでビルドし直す。 -->
- ✅ **WebGL の静的アーカイブ**：上流の emsdk 3.1.38 と 4.0.19 でビルドしました。3.1.38 版は Unity 6000.0〜6000.3 向けです
  （6000.0.87f1 と 6000.3.19f1 が同梱する Emscripten は 3.1.39-git（上流 `a2ee372`、Unity 版の clang 17）ですが、3.1.38 のアーカイブで
  問題なくリンクできます）。node でのテストでは、出力がネイティブ版とバイト単位で一致しました（16/16：4 モデル × 4 文、
  以前の固定コミット `09bec65`）。**（b481dc9）** 3.1.38 版のアーカイブは現在の固定コミットでローカルにビルドし直しました
  （`libmecari_capi_webgl.a` 19,217,190 バイト）。node の smoke テストも通りました（今朝の気温は-5度まで下がった。 →
  けさのきおんわまいなすごどまでさがった）。GitHub Actions の *Native WebGL*
  （[実行 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)）では、3.1.38 版と 4.0.19 版のアーカイブ
  （subako_nlp 用の 2 つのパッチ入り）をビルドし、node の smoke テストと `UCaseMap` のシンボル検査が通りました。
  Unity の WebGL プレイヤーは、下の「プレイヤー」と [docs/WEBGL.md](docs/WEBGL.md) を見てください。
  <!-- TODO(verify): b481dc9 で、node での 16/16 の比較（3.1.38 版と 4.0.19 版）をローカルでやり直す。 -->
- ✅ **GitHub Actions の *Native Build*（b481dc9）**（GitHub ホストのランナー、2026-12-15、
  [実行 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)、コミット `ff728ea`）：すべてのラベルでビルドと検証が
  通りました。検証の内容は、ABI v1 の 12 関数だけを公開していること（厳密な検査。Linux 版もほかには何も公開していません）、
  依存ライブラリの確認、実モデルでの smoke テスト（`scripts/compat/smoke.py`、ctypes）、`scripts/compat/check_golden.py`
  （ライブラリが出す `prons_pitch` の解析結果の JSON が `tests/golden/prons_pitch.jsonl` とバイト単位で一致すること）です。
  `mecari_build_info` の `pymecari_native_version` は、どのラベルでも `0.1.dev1+gb481dc9` でした。
  - **Linux x86_64** と **Linux aarch64**（`manylinux_2_28`）：`libmecari_capi.so` は 5,818,824 バイト / 5,991,768 バイト、
    必要なのは最大で GLIBC_2.27 / GLIBCXX_3.4.21、golden は 391/391 です。
  - **Windows x64**（clang-cl 22.1.3、CRT は静的リンク）：`mecari_capi.dll` は 4,761,088 バイト、golden は 391/391 です。
  - **macOS arm64** は 5,177,128 バイト、**macOS x86_64** は 5,399,384 バイトで、golden はどちらも 391/391 です。`lipo` でまとめた
    **universal** 版は 10,600,232 バイトで、golden は 391/391（arm64 のスライス）です。
  - **Windows arm64**（opt-in のラベル、[実行 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)、
    コミット `6502d36`、同じ固定コミット）：`mecari_capi.dll` は 4,412,928 バイト、12 関数を公開、smoke テストは通過、
    golden は 359/359 です（このコミットの時点ではコーパスが 359 文でした。下の Windows のバグが出た文も含みます）。
  - これまでの経緯：**ひとつ前の固定コミット `09bec65` の Windows 版 DLL は、一部の文で誤った結果を返していました**（修正済み）。
    subako_nlp の `EntryDecoder` が関数の引数を評価する順番に依存していて、clang-cl（MSVC ABI、右から左へ評価）では、辞書の
    2 つ目以降のエントリを誤った位置から読んでいました。Windows x64 で golden データと比べた
    [実行 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)（固定コミット `09bec65`）では、
    `prons_pitch` の 359 文のうち一致したのは 354 文でした。例：今朝の気温は-5度まで下がった。 が まいなすごど ではなく のごど に
    なる、`03-1234-5678` のポーズが消える、™ が とーろくしょーひょー ではなく とれーどまーく と読まれる、東京―大阪 の読みが空になる。
    pymecari `b481dc9` には修正が入っており（pymecari の `patches/0005`）、`b481dc9` では Windows x64 が 391/391、Windows arm64 が
    359/359 です。Linux、macOS、Android、iOS、WebGL（Itanium C++ ABI）は影響を受けていませんでした。
  - ひとつ前の固定コミットでは、Linux 版のライブラリが `__start_pb_defaults` / `__stop_pb_defaults`（lld のセクション用シンボル）も
    公開しており、CI では警告にとどめていました。pymecari `b481dc9` は `-Wl,-z,start-stop-visibility=hidden` でリンクするので、
    検証ジョブはもうこれらを許しません。`b481dc9` の Linux 版が公開するのは、ちょうど 12 関数です。

  Linux と Windows で動かしたのはネイティブライブラリだけです（Python の ctypes での smoke テストと golden との比較、Linux x86_64 での
  .NET テストと CLI との比較）。Unity エディタやプレイヤーは動かしていません。

**正しさ**

- ✅ **golden データ（b481dc9）**：4 モデル × 391 文を、macOS arm64 の pymecari 版ライブラリで作りました（コーパスは
  pymecari `b481dc9` に合わせ、数字とダッシュの文を 32 文足しました）。最初の 359 件は、ひとつ前の固定コミットのものと同じです。
- ✅ **公式 CLI との互換（b481dc9）**（GitHub Actions の *Compatibility*、
  [実行 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)、Linux x86_64、ライブラリと `mecari_analyze_main` を比較、
  391 文のコーパス、4 モデルすべて）：モデルごとに 411 単位を比べ、違いは 0 でした。トークン分割・発音・アクセント核・アクセント句の
  区切り・正規化後の文は 411/411 で一致し、トークン分割の完全一致は 409/411 です（許容している 2 件は、正規化で展開されるトークン
  （例：`㈱` → `(株)`）を CLI が発音パーツごとに別の行で出すための違いです）。空行・改行だけの 14 行は仕様どおり対象外です。
  それ以前には、ローカルの Linux aarch64（Docker、固定コミット `e574794`、`scripts/compat/compare.py`、379 行）でも同じ結果
  （379/379、トークン分割の完全一致は 377/379）でした。
- ✅ **pymecari の Python 側の変換との一致（b481dc9）**：1,584 件がすべて同じでした（pymecari のユニットテストのデータ 4 件、
  golden 391 文 × 4 モデル、アクセント情報の境界のケース 16 件。トークン、位置、発音パーツ、アクセント句、高低、音素、韻律記号、
  モーラごとの韻律）。pymecari `b481dc9` は、アクセント不明と追加のかなについて uMecari と同じ規則を採り入れました。残る違いは
  表し方だけです（[docs/PHONEMES.md](docs/PHONEMES.md#differences-from-pymecari) を参照）。
- ✅ 必須の 4 モデル（リリース `models-20261212`）の SHA256 は、`MecariModelCatalog` に埋め込んだ値と一致しています。

**テスト**

- ✅ **.NET（b481dc9）**（net8.0、実ライブラリとモデルを使用、macOS arm64）：2,141 件中 2,139 件が成功、2 件スキップ
  （opt-in の実ダウンロードのテストと、`UMECARI_NATIVE_LIB` を指定したときのライブラリ欠落のテスト）、失敗 0。
- ✅ **GitHub Actions の *.NET Tests*（b481dc9）**（[実行 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869)、
  コミット `ff728ea`）：すべてのジョブが成功しました。*Test (ubuntu-24.04)* は 2,141 件中 2,094 件が成功、47 件スキップ
  （このジョブにはネイティブライブラリとモデルがありません）、失敗 0。*Native-backed tests (linux-x86_64)*（CI でビルドした
  Linux x86_64 のライブラリと実モデルを使って `UMecari.Core` の NUnit テストを動かすジョブ）も成功し、スキップは実ダウンロードの
  テストだけでした。
- ✅ **Unity 6000.3.19f1 エディタ（b481dc9）**（macOS arm64、Mono、実モデル、`b481dc9` からビルドした `macos-arm64` のライブラリ）：
  EditMode 4/4、PlayMode 34/34（実際のネイティブ推論を行う `NativeBackendTests` 4/4 を含む）、スキップ 0、`error CS` なし。
  コードを含むサンプル 5 つは、エラーも警告もなくコンパイルできます（ひとつ前の固定コミットで確認。実行はまだです）。
- ✅ **Unity 6000.0.87f1 エディタ（b481dc9）**（同じ条件）：EditMode 4/4、PlayMode 34/34（`NativeBackendTests` 4/4 を含む）、
  スキップ 0、`error CS` なし。ひとつ前の固定コミットでは、プロジェクト、テスト、サンプル 5 つのコンパイルがエラー 0・警告 0 でした
  （サンプルは実行していません）。

**プレイヤー（b481dc9）**（2026-12-16、macOS 26.2、Apple M4 Max。特に書かない限り Unity 6000.3.19f1、smoke 用のランナー、
実モデル `prons_pitch`、WebGL 以外はネイティブバックエンド、`IsRealInference == true`）。ネイティブライブラリは
`v0.1.0-preview.1` の下書きリリースの成果物です（`SHA256SUMS` と照合済み、版は `0.1.dev1+gb481dc9`）。WebGL だけは、
`b481dc9` でローカルにビルドした em3（emsdk 3.1.38）のアーカイブを使いました。どれも `今日はいい天気ですね。` →
`きょーわいーてんきですね`、アクセント句は今日は（1, HLL）・いい（1, HL）・天気ですね（1, HLLLLL）でした。

- ✅ macOS のスタンドアロンプレイヤー（Mono、universal のライブラリ）。6000.3.19f1 と 6000.0.87f1 のそれぞれで、
  arm64 と x86_64（Rosetta）の両方で実行しました。
- ✅ iOS の **IL2CPP** プレイヤーを iOS シミュレータで実行（iPhone 17 Pro、iOS 26.0、arm64、Xcode 26.0.1）。実機ではまだです。
- ✅ Android の **IL2CPP** プレイヤー（arm64-v8a）を arm64 エミュレータで実行（API 36、4 KB ページ）。
  実機と 16 KB ページの端末ではまだです。
- ✅ **Unity の WebGL** プレイヤー（IL2CPP、スレッドなし、圧縮なし）を Unity 6000.0.87f1 と 6000.3.19f1 でビルドし、
  macOS 上の headless Chrome 159 でローカルのサーバー（127.0.0.1）から実行しました。バックエンドは `webgl`、モデルは
  StreamingAssets から読みました。ほかのブラウザ、実機、Unity 側での gzip / brotli 圧縮ビルド、WebGL でのモデルのダウンロード、
  Unity 6000.5（Emscripten 4）、GitHub の `webgl.yml` ワークフローは 🚧 です。サイズと時間は [docs/WEBGL.md](docs/WEBGL.md) にあります。
- ✅ **リリースの tarball**（下書きリリースの `com.ayutaz.umecari-0.1.0-preview.1.tgz`、`SHA256SUMS` と照合済み）を、
  6000.0.87f1 と 6000.3.19f1 の新規プロジェクトに入れ、実モデルでパッケージのテストを実行しました：EditMode 4/4、
  PlayMode 34/34、スキップ 0、`NativeBackendTests` 4/4、`error CS` なし。

IL2CPP 全体としては 🚧 です。WebGL 以外で確認できているのは、上のモバイルの 2 つだけです。手順と注意点は [docs/MOBILE.md](docs/MOBILE.md) にあります。

**まだ確認していないこと**：上のモバイルの 2 つ以外の（WebGL 以外の）IL2CPP プレイヤー、Unity 6000.0.x での WebGL 以外の IL2CPP プレイヤーとモバイルのプレイヤー・実機
（6000.0 で動かしたのは、エディタ、macOS の Mono プレイヤー、WebGL だけです）、macOS / Windows / Linux のスタンドアロンでの IL2CPP、
Windows と Linux のプレイヤーとエディタ、iOS / Android の実機、16 KB ページの Android 端末、headless Chrome 以外のブラウザと実機での WebGL、
Unity 6000.5、CI 上の Unity ワークフロー（[CI](#ci) を参照）、OpenJTalk のフルコンテキストラベルとの互換。

既知の制限：公式の Mecari CLI は macOS ではビルドできません（gloop のファイバーが原因）。（`b481dc9` からは、`mecari_build_info` が
`0.0.0+unknown` ではなく、`0.1.dev1+gb481dc9` のような実際の `pymecari_native_version` を返します。）

### プラットフォーム

「GHA」は GitHub ホストのランナーでの GitHub Actions、「golden」は出力が `tests/golden`（`prons_pitch`）とバイト単位で一致したことを表します。

| プラットフォーム | ネイティブのビルド | ネイティブの smoke / 実推論 | Unity エディタ | プレイヤー（Mono） | プレイヤー（IL2CPP） |
|---|---|---|---|---|---|
| macOS arm64 | ✅ ローカル、GHA（`b481dc9`） | ✅ smoke と golden。ローカルは 4 × 391、GHA は 391（`b481dc9`） | ✅ 6000.0.87f1、6000.3.19f1（`b481dc9`） | ✅ 6000.0.87f1、6000.3.19f1（`b481dc9`） | 🚧 未実行 |
| macOS x86_64 / universal | ✅ ローカル、GHA（`b481dc9`） | ✅ golden（`b481dc9`。ローカルは x86_64 を Rosetta で 4 × 391、GHA は 391/391） | 🚧 | ✅ 6000.0.87f1、6000.3.19f1 の universal プレイヤー、x86_64 は Rosetta で（`b481dc9`） | 🚧 |
| Linux aarch64 | ✅ GHA（`b481dc9`）、ローカルの Docker（`e574794`） | ✅ smoke と golden 391/391（GHA、`b481dc9`）、CLI との比較（ローカル、`e574794`） | ⏳ | ⏳ | ⏳ |
| Linux x86_64 | ✅ GHA（`b481dc9`） | ✅ smoke と golden 391/391、.NET テスト、CLI との比較 411/411（GHA、`b481dc9`） | 🚧 | 🚧 | 🚧 |
| Windows x64 | ✅ GHA（`b481dc9`、clang-cl） | ✅ smoke と golden 391/391（GHA、`b481dc9`。`09bec65` では引数の評価順のバグで 354/359、修正済み） | 🚧 | 🚧 | 🚧 |
| Windows arm64 | ✅ GHA（`b481dc9`、opt-in） | ✅ smoke と golden 359/359（GHA、`b481dc9`。このコミットの時点のコーパスは 359 文） | ⏳ | ⏳ | ⏳ |
| Android arm64-v8a | ✅ GHA（`b481dc9`、ELF と 16 KB 境界の静的な検査）、ローカル（以前の固定コミット） | ✅ エミュレータ（以前の固定コミット）。エミュレータ上の IL2CPP プレイヤー（`b481dc9`） | – | 🚧 | ✅ エミュレータ（API 36、4 KB ページ。`b481dc9`） |
| iOS（静的ライブラリ） | ✅ GHA（`b481dc9`）、ローカル（以前の固定コミット） | ✅ シミュレータ（GHA は `b481dc9`、ローカルは以前の固定コミット） | – | – | ✅ シミュレータ（iOS 26.0。`b481dc9`） |
| WebGL（wasm の静的アーカイブ） | ✅ `b481dc9` でローカル（emsdk 3.1.38）と GHA（3.1.38 と 4.0.19） | ✅ node（`b481dc9` で smoke、16/16 の比較は `09bec65`）、✅ headless Chrome 159（macOS、`b481dc9`） | – | – | ✅ 6000.0.87f1、6000.3.19f1 を headless Chrome で（`b481dc9`）。🚧 ほかのブラウザ、実機、6000.5 |

OS ごとのビルド手順は [docs/BUILDING.md](docs/BUILDING.md)、Android / iOS は [docs/MOBILE.md](docs/MOBILE.md)、
WebGL は [docs/WEBGL.md](docs/WEBGL.md)、今後の予定は [docs/ROADMAP.md](docs/ROADMAP.md) にあります（いずれも英語）。

<!-- TODO(verify): Linux x86_64 / aarch64、Windows x64 / arm64、macOS x86_64 での Unity エディタとプレイヤー（Mono、IL2CPP）。macOS / Windows / Linux のスタンドアロン IL2CPP プレイヤー。 -->
<!-- TODO(verify): ほかのブラウザ・実機での WebGL、WebGL でのモデルのダウンロード、Unity 6000.5（Emscripten 4）での WebGL ビルド。iOS / Android の実機での実行（16 KB ページの Android 端末を含む）。 -->

### CI

push と pull request で動くのは、ライセンスの要らない検査だけです（実ネイティブライブラリでの .NET テスト、
Unity Compile、ネイティブビルド）。Unity エディタを使うワークフロー（テスト、プレイヤービルド、IL2CPP、WebGL）は
**手動実行専用**です。Unity エディタはどのランナーでもライセンスの有効化なしには起動できないため、ライセンス用の
シークレットを設定したうえで手動で動かします。シークレットが無いと失敗します（黙って成功にはなりません）。
Unity 側の確認は、リリースのたびにローカルで行います（[docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md)）。
Unity のライセンス用シークレットは設定していない（メンテナの判断です）ため、Unity エディタを使うワークフローは GitHub 上で一度も動いていません。

GitHub ホストのランナーで、現在の固定コミット **`b481dc9`** で成功したもの（2026-12-15、コミット `ff728ea`）：
[*Native Build*](https://github.com/ayutaz/uMecari/actions/runs/49530652185)（Linux x86_64 / aarch64、Windows x64、
macOS arm64 / x86_64 / universal。どれも golden との比較が 391/391。Windows arm64 はコミット `6502d36` での
[opt-in の実行](https://github.com/ayutaz/uMecari/actions/runs/49529555942) で、golden は 359/359）、
[*.NET Tests*](https://github.com/ayutaz/uMecari/actions/runs/49530651869)（Linux x86_64 で実ネイティブライブラリを使うジョブを含む）、
[*Unity Compile*](https://github.com/ayutaz/uMecari/actions/runs/49530651853)（ライセンス不要）、
[*Compatibility*](https://github.com/ayutaz/uMecari/actions/runs/49530652146)（Linux x86_64 でライブラリと公式 CLI を比較。4 モデルすべてで
411/411、違いは 0）、
[*Native WebGL*](https://github.com/ayutaz/uMecari/actions/runs/49530809245)（emsdk 3.1.38 と 4.0.19 のアーカイブ、node での smoke テスト）、
[*Native Mobile*](https://github.com/ayutaz/uMecari/actions/runs/49530804362)（iOS arm64 とシミュレータ。シミュレータでの smoke テスト付き。
Android arm64-v8a は静的な検査）。[docs/CI_SETUP.md](docs/CI_SETUP.md) を見てください。
ひとつ前の固定コミット `09bec65` では、Windows x64 の検証に golden との比較を足した
[実行 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549) で、上に書いた引数の評価順のバグ（354/359）が見つかりました。
`b481dc9` で修正されています。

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
> **`upm` ブランチはまだなく、`v0.1.0-preview.1` の GitHub Release もまだ下書きです。** そのため方法 A と B は、最初のリリースを公開するまで使えません。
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

下書きリリースの `0.1.0-preview.1` の tarball（リリースのワークフローがビルドしたもの。
[実行 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)）は、Unity 6000.0.87f1 と 6000.3.19f1 の
新規プロジェクトに入れて確かめました（macOS arm64、2026-12-16）。実モデルでのパッケージのテストは EditMode 4/4、
PlayMode 34/34、スキップ 0、`error CS` なしでした。

### 方法 C：ソースツリーの Git URL（開発者向け）

```
https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari
```

リリース後は、`…?path=/Packages/com.ayutaz.umecari#v0.1.0-preview.1` のようにタグで版を固定できます（タグ `v0.1.0-preview.1` は `main` にあります）。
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
   = pymecari の C ABI 実装を、native/upstream/PYMECARI のコミット（b481dc9）でビルドしたもの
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
  （現在は WebGL のみ。Android 向けは pymecari `b481dc9` に取り込まれました）はこのリポジトリに置き、pymecari への提案として [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md) に一覧しています。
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
