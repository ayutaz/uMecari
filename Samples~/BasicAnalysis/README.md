# Basic Analysis

The smallest end-to-end uMecari sample: load a model, analyze a sentence, and show the
pronunciation, the tokens and the accent phrases.

## Import

1. Open **Window > Package Manager**, select **uMecari**, open the **Samples** tab.
2. Click **Import** next to **Basic Analysis**. The files are copied to
   `Assets/Samples/uMecari/<version>/Basic Analysis/`.

## Run

1. Create an empty scene (or use any scene).
2. Create an empty GameObject and add the **Basic Analysis Sample** component
   (`UMecari.Samples.Basic.BasicAnalysisSample`). No other setup is needed: the UI is drawn
   in code with IMGUI.
3. Enter Play Mode.

## Model

`MecariModel.PronsPitch` (`mecari_prons_pitch.bin.xz`, about 26 MB, release `models-20261212`).

`MecariAnalyzer.CreateAsync` downloads the model on first use, verifies its SHA256 and caches it
under `Application.persistentDataPath/uMecari/` (set up by the uMecari Unity layer at startup).
Later runs load it from the cache without network access. A progress bar is shown while
downloading. You can change the model in the Inspector (`Model` field).

## What to expect

- **Hiragana / Katakana**: the pronunciation of the whole text. Prons models give TTS-style
  pronunciations (東京 → とーきょー, particle は → わ). `MecariKana.ToKatakana` /
  `ToHiragana` convert between the two scripts.
- **Tokens**: surface, pronunciation, UTF-16 offsets `[Start, End)` into the original text,
  semiotic class (numbers, dates, ...) and pronunciation parts. Mecari does not predict
  part-of-speech or lemma.
- **Accent phrases**: moras, phrase accent type and the lexical H/L pattern
  (`MecariAccentPhrase.GetPitchPattern()`). `accent=unknown` means `AccentType == null`; it is
  never the same as 0 (heiban). This is the lexical (dictionary) accent, not an acoustic F0
  contour.

The analyzer is disposed in `OnDestroy`. If an analysis is still running at that time, it is
disposed as soon as that call returns.

## Requirements

- Unity 6000.0 or later.
- The `mecari_capi` native plugin for the current platform (bundled with the package under
  `Runtime/Plugins/`). If it is missing, a "Native error" is shown.

## Japanese fonts

The default IMGUI font may not render Japanese on every platform (missing glyphs show as
boxes, typically on Android, WebGL and some Linux setups). Import a font with Japanese glyphs
(for example Noto Sans JP) and assign it to the component's **Japanese Font** field.
`UI Scale` (0 = automatic) enlarges the UI on high-DPI screens.
