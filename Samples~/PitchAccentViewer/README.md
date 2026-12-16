# Pitch Accent Viewer

Draws Mecari's **lexical pitch accent** as H/L boxes, one per mora, for every accent phrase.

> This is the lexical (dictionary, Tokyo-dialect rule) accent predicted by the model. It is
> **not** an acoustic F0 / intonation contour.

## Import

1. Open **Window > Package Manager**, select **uMecari**, open the **Samples** tab.
2. Click **Import** next to **Pitch Accent Viewer**.

## Run

1. Create an empty GameObject and add the **Pitch Accent Viewer Sample** component
   (`UMecari.Samples.PitchAccent.PitchAccentViewerSample`). No other setup is needed.
2. Enter Play Mode.

## Models

The toolbar switches between the two pitch-accent models:

| Button | Model | File | Size |
|---|---|---|---|
| ReadingsPitch | `MecariModel.ReadingsPitch` | `mecari_readings_pitch.bin.xz` | ~26 MB |
| PronsPitch | `MecariModel.PronsPitch` | `mecari_prons_pitch.bin.xz` | ~26 MB |

Each model is downloaded on first use and cached under `Application.persistentDataPath/uMecari/`.
When you switch, the previous analyzer is disposed before the next one is created, so only
one model is held in memory. Readings models give ruby-style readings (は → は), prons models
give TTS pronunciations (は → わ, とうきょう → とーきょー); the moras differ accordingly.

## What to expect

For each accent phrase:

- A header with the text, its pronunciation, the accent type and the H/L string.
- Two rows of boxes: **orange = H (high)**, **blue = L (low)**; the moras are written below.
- A **red bar** after the accent nucleus: the pitch falls after that mora.
  - `0` 平板 heiban: no fall inside the phrase (no red bar).
  - `1` 頭高 atamadaka, `n` 中高 nakadaka, `n == mora count` 尾高 odaka (the fall lands on the
    following particle; the bar is drawn after the last mora).
- **Unknown** (`AccentType == null`): grey boxes and no pattern. `null` is never treated as 0.

Try 「橋を渡る」「箸で食べる」「端に座る」 (はし with different accents).

The pattern comes from `MecariAccentPhrase.GetPitchPattern()` / `MecariPitch.Pattern()`:
the first mora is low unless the nucleus is on it.

## Japanese fonts

The default IMGUI font may not render Japanese on every platform. Assign a font with Japanese
glyphs to the **Japanese Font** field if you see boxes instead of kana.
