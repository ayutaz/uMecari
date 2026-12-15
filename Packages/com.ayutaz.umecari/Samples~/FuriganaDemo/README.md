# Furigana Demo

Builds furigana (ruby) from a uMecari analysis and outputs it in three formats:

- **(a) Plain text**: `東京(とうきょう)駅(えき)で…`
- **(b) HTML**: `<ruby>東京<rp>(</rp><rt>とうきょう</rt><rp>)</rp></ruby>`
- **(c) TextMeshPro rich text**: an approximation using `<voffset>`, `<size>`, `<space>` and
  `<nobr>` tags (TextMeshPro has no native ruby).

An IMGUI preview draws the readings above the text.

## Import

1. Open **Window > Package Manager**, select **uMecari**, open the **Samples** tab.
2. Click **Import** next to **Furigana Demo**.

## Run

1. Create an empty GameObject and add the **Furigana Demo Sample** component
   (`UMecari.Samples.Furigana.FuriganaDemoSample`). No other setup is needed.
2. Enter Play Mode. Use the toggles (kanji only / split okurigana / katakana) to change the
   output without re-analyzing.

## Model

`MecariModel.Readings` (`mecari_readings.bin.xz`, about 15 MB), downloaded on first use and
cached under `Application.persistentDataPath/uMecari/`. `ReadingsPitch` also works.

Use a **readings** model for furigana: it outputs readings as written in ruby
(東京 → とうきょう, particle は → は). Prons models output TTS pronunciations
(とーきょー, わ), which are wrong as furigana.

## Reusing the builder

`FuriganaBuilder` (in `FuriganaBuilder.cs`) is a pure static C# class with no UnityEngine and
no TextMeshPro dependency:

```csharp
MecariAnalysisResult result = await analyzer.AnalyzeAsync(text);
List<FuriganaSegment> segments = FuriganaBuilder.Build(result, new FuriganaOptions { KanjiOnly = true });
string plain = FuriganaBuilder.ToParenthesized(segments);
string html  = FuriganaBuilder.ToHtmlRuby(segments);
string tmp   = FuriganaBuilder.ToTmpRichText(segments, rubySizePercent: 50, rubyOffsetEm: 1, lineHeightPercent: 150);
```

How segments are built:

- Text is cut from the **original** input with the token offsets `MecariToken.Start` / `End`
  (UTF-16 indices), so text between tokens (`LeadingWhitespace`) and after the last token
  (`TrailingWhitespace`) is kept exactly. Concatenating all segment texts gives back the input.
- The reading is `MecariToken.Pronunciation` (special parts such as `∅` are excluded).
- No ruby for tokens whose reading is empty (punctuation, symbols), whose surface is already
  all kana, or whose surface equals the reading.
- With `SplitOkurigana` (default on), kana shared by surface and reading is moved out of the
  ruby: 食べる → 食(た)べる, お茶 → お茶(ちゃ).
- `KanjiOnly` limits ruby to tokens containing kanji (otherwise Latin letters and digits get
  readings too, e.g. `Unity`, `5月`).

## TextMeshPro (optional)

TextMeshPro is **not** a dependency. `ToTmpRichText` only builds a string. Notes:

- Widths are estimated (full-width = 1em, others = 0.5em), so the ruby is only approximately
  centred, and a reading wider than its base overlaps the neighbouring text slightly.
- Give the text enough line spacing for the ruby line (`lineHeightPercent`, e.g. 150).

`FuriganaTmpLabel.cs` contains a ready-made TMP component, compiled only when enabled:

1. Add the scripting define symbol `UMECARI_TMP` (**Project Settings > Player > Scripting
   Define Symbols**).
2. Add `Unity.TextMeshPro` to the references of `UMecari.Samples.FuriganaDemo.asmdef`
   (Unity 6 ships TextMeshPro in the `com.unity.ugui` package).
3. Then `FuriganaDemoSample` also gets a **Tmp Target** field that receives the rich text.

## Japanese fonts

The default IMGUI font may not render Japanese on every platform. Assign a font with Japanese
glyphs to the **Japanese Font** field if you see boxes instead of kana.
