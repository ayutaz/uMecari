# uPiper Integration (sample)

Use Mecari's pronunciations and pitch-accent phrases as the Japanese front end of
[uPiper](https://github.com/ayutaz/uPiper), instead of uPiper's dot-net-g2p (OpenJTalk-compatible) phonemizer.

uMecari does not depend on uPiper and does not modify it. The adapter is shipped as
`MecariUPiperPhonemizer.cs.txt` so that it does not compile in projects without uPiper.

## Setup

1. Install uPiper and uMecari in the same project. For the optional Windows Unity 6000.3.19f1 probe, use uPiper 3ede309, its eight dot-net-g2p v1.8.2 packages, Unity Inference Engine 2.5.0, Newtonsoft JSON 3.2.2, UGUI 2.0.0 and the built-in Audio module. Use uPiper's setup for StreamingAssets and its Japanese dictionary when comparing the default voice path. These dependencies apply only to this integration.
2. Import this sample (Package Manager > uMecari > Samples > uPiper Integration).
3. Rename `MecariUPiperPhonemizer.cs.txt` to `MecariUPiperPhonemizer.cs`.
4. If the folder has an assembly definition, it must reference `UMecari.Core` and uPiper's runtime
   assembly (the one that contains `uPiper.Core.Phonemizers.IPhonemizer`). Without an asmdef the
   script compiles into `Assembly-CSharp`, which sees both packages automatically.

Written against uPiper commit `3ede309` (`IPhonemizer`, `PhonemeResult`, `CacheStatistics`,
`PhonemeEncoder`, `InferenceAudioGenerator`). If uPiper changes those types, adjust the adapter.

## Usage

```csharp
using UMecari.Samples.UPiperIntegration;

using var phonemizer = await MecariUPiperPhonemizer.CreateAsync(); // prons_pitch, downloaded on first use

// Run in PlayMode with initialized components on the Unity main thread.
float[] speech = await phonemizer.GenerateAsync("今日はいい天気ですね。", phonemeEncoder, generator);

// IPhonemizer path (phonemes only):
var r = await phonemizer.PhonemizeAsync("今日はいい天気ですね。");
int[] ids = phonemeEncoder.Encode(r.Phonemes);
float[] audio = await generator.GenerateAudioAsync(ids);

// Prosody models (A1/A2/A3):
var p = phonemizer.PhonemizeWithProsody("今日はいい天気ですね。");
var enc = phonemeEncoder.EncodeWithProsody(p.Phonemes, p.ProsodyA1, p.ProsodyA2, p.ProsodyA3);
float[] audio2 = await generator.GenerateAudioWithProsodyAsync(
    enc.PhonemeIds, enc.ExpandedProsodyA1, enc.ExpandedProsodyA2, enc.ExpandedProsodyA3);
```

`phonemeEncoder` is `uPiper.Core.AudioGeneration.PhonemeEncoder` (built from the voice's
`PiperVoiceConfig`) and `generator` is an initialized `InferenceAudioGenerator`.

`PiperTTS.GenerateAudioAsync` (commit `3ede309`) only uses A1/A2/A3 when its phonemizer *is* a
`DotNetG2PPhonemizer`, and it creates that phonemizer itself. To get prosody with Mecari, call
`PhonemeEncoder` and `InferenceAudioGenerator` directly as above.

The development template exposes `await adapter.GenerateAsync(text, encoder, generator, cancellationToken)`.
Supply the initialized encoder and generator for the same voice. The helper checks phoneme and expanded ID lengths separately. Display the source before requesting speech and discard stale audio after a text change. Synthesis with a licensed voice is still unverified.

## Output format

The adapter mirrors uPiper's `DotNetG2PPhonemizer` so that `PhonemeEncoder` handles it unchanged:

| | uPiper DotNetG2PPhonemizer | MecariUPiperPhonemizer |
|---|---|---|
| Source of kana / accent | OpenJTalk-compatible dictionary (dot-net-g2p) | Mecari `prons_pitch` predictions, converted with the pymecari spec (`MecariProsody.ComputeMoras`) |
| Pause | `_` | `_` (Mecari `sil*` and `*` prons) |
| `ky ch ts sh cl ...` | PUA (`U+E005`..`U+E015`) | same PUA |
| `ん` | `N_m` / `N_n` / `N_ng` / `N_uvular` (raw strings) | same |
| End | `$` / `?` / `?!` / `?.` / `?~` appended | same (piper-plus rule; see below) |
| `^` | added by `PhonemeEncoder` | same |
| Prosody | A1/A2/A3 arrays, 0 on `_` and the end marker | same |
| Leading/trailing `_` in `PhonemizeWithProsody` | yes (from `sil`) | yes (`PadWithSilence`, default true) |
| Devoiced vowels (`U`, `I`) | yes (OpenJTalk rules with POS) | only with `Devoice = true` (pymecari `devoice_vowels` heuristic) |

The N variants and the PUA encoding are uPiper / piper-plus specifics; uMecari's own `ToPhonemes` keeps plain
`N` and no PUA (as pymecari does), so the adapter applies `MecariPhonemizer.ApplyNVariants` and
`MecariPhonemeEncoding.Encode` itself.

Known intentional differences:

- **N before PUA consonants.** uPiper applies its N rule after the PUA conversion, so `ん` before
  `ch`/`ts`/`ky`/`gy`/`ny`/`py`/`by`/`my`/`ty`/`dy`/`kw`/`gw` becomes `N_uvular`. The adapter applies the
  rule before the conversion, as the canonical piper-plus `_apply_n_phoneme_rules` does
  (e.g. `ほんちょう` gives `N_n`).
- **Question markers.** The adapter uses piper-plus `GetQuestionType` (`?!` for `?!`/`！？`/`？！`, etc.).
  uPiper additionally accepts `!?`, `.?`, `~?`. Set `BasicQuestionMarkersOnly` for models that only know `?`.
- **No inline `[ ] #`.** Like uPiper, prosody is passed through A1/A2/A3. If your model was trained on the
  piper-plus inline symbol stream instead, use `MecariPhonemizer.ToProsodySymbols` (and
  `MecariPhonemeEncoding.Encode` for PUA) and encode those tokens.

See `docs/PHONEMES.md` in the uMecari repository for the phoneme inventory and the A1/A2/A3 definitions.

The helper checks cancellation before analysis, before generation and after synthesis. Use a new cancellation token for each request and cancel the previous one before playback. Keep subtitles independent of synthesis. Run in PlayMode or a Player so the audio dispatcher receives frame updates. A voice must support the input phonemes. Check uPiper logs for skipped symbols.

## Caveats

- Use `prons_pitch` (or `prons`). Readings models output ruby readings: は/へ/を are not converted to
  わ/え/お and long vowels are not elongated, which is wrong for speech.
- Mecari predicts lexical pitch accent per accent phrase. It does not predict devoicing, phrase-final
  intonation or pause lengths (`sil-s`/`sil-m`/`sil-l` all become one `_`).
- Quality depends on the voice model: voices trained on OpenJTalk phonemes will hear Mecari's differences
  (accent, readings, devoicing) as input shift.
