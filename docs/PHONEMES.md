# Phonemes and prosody (`UMecari.Phonemes`)

`UMecari.Phonemes` turns Mecari results into OpenJTalk-like phonemes and into the prosody-annotated symbol
sequences used by [piper-plus](https://github.com/ayutaz/piper-plus) (`^`, `$`/`?`, `_`, `#`, `[`, `]`), the
front end of a Japanese TTS.

```csharp
using UMecari;
using UMecari.Phonemes;

using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);
var result = analyzer.Analyze("東京へ行きます");
var symbols = MecariPhonemizer.ToProsodySymbols(result);
// ^ t o [ o ky o o e i [ k i m a ] s u $
```

**It is a C# port of pymecari `src/pymecari/phonemes.py`** at the commit pinned in
`native/upstream/PYMECARI` (`b481dc9`; spec in pymecari `docs/PIPER_PLUS.md`). The same input gives the same
output; the only difference left is how a mora of a phrase with unknown accent is represented (see
[Differences from pymecari](#differences-from-pymecari)).

Contents: [API](#api) · [Which model](#which-model) · [Kana → phonemes](#kana--phonemes) ·
[Accent phrases](#from-a-result-to-accent-phrases) · [A1 / A2 / A3](#a1--a2--a3) ·
[Prosody symbols](#prosody-symbols) · [Devoicing](#devoicing-heuristic-off-by-default) ·
[uPiper / piper-plus](#upiper--piper-plus-specifics) · [Differences from pymecari](#differences-from-pymecari) ·
[Known gaps](#known-gaps)

> uMecari does **not** claim compatibility with OpenJTalk full-context labels. Only the phoneme inventory,
> the kana table, the definitions of A1/A2/A3 and piper-plus' symbol rules are shared. Word segmentation,
> readings, accent phrases and nuclei come from Mecari, so the output differs from `pyopenjtalk`.

## API

| C# | pymecari | Notes |
|---|---|---|
| `MecariPhonemizer.KanaToPhonemes(kana)` / `(kana, extended)` | `kana_to_phonemes(kana, extended=False)` | |
| `MecariPhonemizer.SplitMoras(pron, keepNonKana)` | `split_moras` | Mecari `MoraIterator` rules |
| `MecariPhonemizer.ToPhonemes(result)` / `(result, MecariPhonemeOptions)` | `to_phonemes(result, n_variants=False, devoice=False, extended=False)` | any model |
| `MecariPhonemizer.ToProsodySymbols(result)` / `(result, MecariProsodyOptions)` | `to_prosody_symbols(result, n_variants=True, devoice=False, extended=False, style="piper-plus")` | pitch models only |
| `MecariProsody.ComputeMoras(result, extended)` → `MecariMoraProsody` | `mora_prosody` → `MoraProsody` | pitch models only |
| `MecariPhonemizer.ApplyNVariants(tokens)` | `apply_n_variants` | |
| `MecariPhonemizer.DevoiceVowels(tokens)` = `MecariDevoicing.Apply` | `devoice_vowels` | heuristic, off by default |
| `MecariPhonemizer.GetQuestionMarker(text)` | `question_marker` | `extended: false` (only `?`) is a uMecari extra |
| `MecariPhonemizer.ProsodySymbols` | `PROSODY_SYMBOLS` | |
| `MecariPhonemeEncoding.Encode/Decode` | (none; done by piper-plus `map_sequence`) | uMecari extra for uPiper / piper-plus |

Python `ValueError` (model without pitch accent) is `MecariException` in C#. `MecariProsodyStyle` is an enum,
so pymecari's "unknown style" error has no counterpart.

## Which model

Use **`prons_pitch`**. `readings` models return orthographic readings (`とうきょう`, particle `は`) instead of
pronunciations (`とーきょー`, `わ`). `ToPhonemes` works with any model; `ToProsodySymbols` and
`ComputeMoras` throw `MecariException` when `result.HasPitchAccent` is false.

## Kana → phonemes

- Table: OpenJTalk `jpcommon_mora_list` (open_jtalk 1.11, `jpcommon_rule_utf_8.h`) plus
  `ヵ` → `k a`, `ヷ` → `v a`, `ヸ` → `v i`, `ヹ` → `v e`, `ヺ` → `v o`, kana that OpenJTalk lacks but Mecari keeps
  in prons (pymecari `_KANA_ADDITIONS`, default table since `b481dc9`; `Runtime/Core/Phonemes/MecariKanaTable.cs`). Every kana of `ぁ`-`ゖ` / `ァ`-`ヺ` has phonemes (hiragana `ゕ ゖ ゔ`
  = `ヵ ヶ ヴ`; `ヶ` → `k e` as in OpenJTalk). Inventory: `a i u e o N cl k ky kw g gy gw s sh z j t ty ch ts
  d dy n ny h hy f b by p py m my y r ry w v` (devoiced `A I U E O` only from the heuristic).
- `extended = true` adds the pyopenjtalk-plus additions (`クァ` → `kw a`, `フュ` → `fy u`, `ヂャ` → `j a`, ...).
  `fy` is not in piper-plus' inventory.
- Unknown combinations fall back to the single characters (`クァ` → `k u a`).
- `ー` repeats the previous **phoneme**, even `N` / `cl` (`ンー` → `N N`, `ッー` → `cl cl`); nothing at the start
  or right after a pause.
- Mora split = Mecari `MoraIterator`: a kana followed by a small kana is one mora unless the first one is small,
  `ー`, `ッ` or `ン`. Kana are ぁ-ゖ, ァ-ヺ and ー; hiragana and katakana give the same result.
- `KanaToPhonemes`: punctuation `、。，．,.！？!?；;：:…‥` becomes `pau` between phonemes (leading, trailing and
  repeated pauses dropped); other characters are ignored.

## From a result to accent phrases

Phrases are built from the pron parts (not from `MecariAnalysisResult.AccentPhrases`):

- Special parts (`IsSpecial`, or pron `∅`, `*`, `sil*`): `sil`, `sil-s`, `sil-m`, `sil-l` and `*` (unknown; the
  upstream TTS pipeline reads it as a pause) end the phrase and put a pause before the next phrase (never
  before the first one). `∅` produces nothing, not even a pause, and does not end the phrase.
- A part with `HasAccent && PhraseStart` starts a new phrase. Parts without accent continue the phrase.
- A part that starts with a small kana joins the previous mora if Mecari would (`き` + `ゃく` → `キャ` `ク`); a
  phrase start there is ignored.
- **Accent semantics**: `MecariPronPart.AccentType` is the down-pitch mora *within the part* (1-based; 0 = no fall
  in this part). Phrase nucleus = moras of the phrase before the part + the part's accent type (for a joined
  yoon the part's mora 1 is the joined mora). The first non-zero, in-range value in the phrase wins; out-of-range
  values are ignored; no value = heiban (0).
  Example: `いき`(0) + `まし`(1) + `た`(0) → nucleus 3 (`ま`).
- **No accent information**: a phrase in which no part has accent information, or in which a regular part with
  `HasAccent == false` and kana moras comes before the nucleus was found, has an **unknown** accent
  (`MecariMoraProsody.HasAccentInfo == false`; pymecari `MoraProsody.accent_type` / `high` = `None`), not heiban.
  A nucleus found in an accented part before such a part is kept; a nucleus found only after it is not used.
  Upstream Mecari returns `has_accent == false` for regular parts of a pitch model, e.g. for a part longer than its
  accent limit (`Antidisestablishmentarianismantidisestablishmentarianism`). Same rule as
  `MecariAccentPhrase.AccentType == null`, and the same as pymecari since `b481dc9` (proposed by uMecari).

## A1 / A2 / A3

Per mora (both phonemes of a CV mora share it), same definitions as OpenJTalk's `/A:` field:

```
A1 = A2 - (AccentType != 0 ? AccentType : MoraCount)   // 0 = nucleus, or last mora of a heiban phrase
A2 = 1-based position in the phrase (forward)
A3 = MoraCount - A2 + 1                                 // backward, 1 = last mora
```

Not clipped to ±49. `MecariMoraProsody` also has `Mora` (katakana), `Phonemes`, `PhraseIndex`, `AccentType`,
`MoraCount`, `High` (Tokyo pattern), `PauseBefore` and `HasAccentInfo`.

When `HasAccentInfo` is false (unknown accent, see above) the phrase is reported as: `AccentType = 0` as a
**placeholder** (not heiban; check `HasAccentInfo` first), `A1 = A2 - MoraCount` (the heiban formula, so A1/A2/A3
arrays stay well-formed for consumers such as uPiper; pymecari uses the same placeholder `a1`), `A2`/`A3` as usual,
`High = false` for every mora. pymecari reports `accent_type = None` and `high = None` instead (see
[Differences from pymecari](#differences-from-pymecari)).

Example `東京へ行きます` = `^とーきょー え` + `^いき ます!1` (from pymecari's test):

| Mora | ト | ー | キョ | ー | エ | イ | キ | マ | ス |
|---|---|---|---|---|---|---|---|---|---|
| A1 | -4 | -3 | -2 | -1 | 0 | -2 | -1 | 0 | 1 |
| A2 | 1 | 2 | 3 | 4 | 5 | 1 | 2 | 3 | 4 |
| A3 | 5 | 4 | 3 | 2 | 1 | 4 | 3 | 2 | 1 |

## Prosody symbols

`ToProsodySymbols` = `^` + body + end marker, then optional devoicing, then N variants (default on).
The body applies piper-plus' rules once per phoneme, like one OpenJTalk label per phoneme:
`a2_next` is the same mora's A2 for a non-final phoneme of a mora, else the next mora's A2, or -1 when a pause
follows or at the end. A pause before a mora becomes `_`.

As in pymecari (since `b481dc9`): a phrase with `HasAccentInfo == false` gets no `[` / `]` (its `#` / `_`
boundaries stay), and a mora without phonemes (`ー` at the start or right after a pause) still gets its marks,
placed after the previous token (e.g. `ーか` with nucleus 1 → `^ ] [ k a $`).

| Style | Rule |
|---|---|
| `PiperPlus` (default) | independent ifs: `]` if `a1 == 0 && a2_next == a2 + 1`; `#` if `a2 == a3 && a2_next == 1`; `[` if `a2 == 1 && a2_next == a2 + 1` |
| `Espnet` | elif chain: `#` if `a3 == 1 && a2_next == 1` and last phoneme of the mora; else `]`; else `[` |

End marker (from `result.Text`): `?!` (?! ！？ ？！), `?.` (?. 。？ ？。), `?~` (?~ ～？ ？～), `?` (? ？), else `$`.

**piper-plus' `#` rarely appears**: A3 counts backward, so `a2 == a3 && a2_next == 1` only holds in a one-mora
phrase directly followed by another phrase, and then after each of its phonemes (`木と花` →
`^ k # i # t # o # h a [ n a $`). piper-plus models were trained on this, so `PiperPlus` reproduces it;
`Espnet` gives `^ k i # t o # h a [ n a $`. Atamadaka gives `] [` with `PiperPlus` but only `]` with `Espnet`.

N variants (`ApplyNVariants`, piper-plus `_apply_n_phoneme_rules`): next token that is not a prosody symbol
(`_ # [ ] ^ $ ? ?! ?. ?~`) decides: `m my b by p py` → `N_m`; `n ny t ty d dy ts ch` → `N_n`;
`k ky kw g gy gw` → `N_ng`; otherwise or at the end → `N_uvular`. `pau` is not skipped (`s a N pau p o` →
`N_uvular`), `_` is (`s a N _ p o` → `N_m`).

Examples (tests):

```
東京へ行きます                          ^ t o [ o ky o o e i [ k i m a ] s u $
今日はいい天気ですね。散歩しましょうか？   ^ ky o ] [ o w a i [ i t e ] [ N_ng k i d e s u n e _ s a [ N_m p o sh i m a sh o ] o k a ?
こんにちは (こんにちわ, heiban)          ^ k o [ N_n n i ch i w a $        (= piper-plus snapshot)
```

## Devoicing (heuristic, off by default)

Mecari does not predict devoicing. `DevoiceVowels` (pymecari `devoice_vowels`) upper-cases `i`/`u` when the
previous token is a voiceless consonant (`k ky kw s sh t ty ch ts h hy f fy p py`) and the next token is a
voiceless consonant, `cl`, `pau`, `_`, `$` or the end (not `?`), never two in a row; `[ ] # ^` are transparent.

## uPiper / piper-plus specifics

Default `ToPhonemes` / `ToProsodySymbols` follow pymecari. For uPiper, two extras are offered separately:

- **N variants** in `ToPhonemes`: `MecariPhonemeOptions.NVariants` (off by default, as in pymecari;
  `ToProsodySymbols` has them on by default, as in pymecari and piper-plus).
- **PUA** (`MecariPhonemeEncoding`): piper-plus' 29 Japanese code points (`docs/api-reference/phoneme-mapping.md`,
  data `src/python/g2p/piper_plus_g2p/data/pua.json`, dev `fdc3603`). They are baked into trained models.

| Token | PUA | Token | PUA | Token | PUA |
|---|---|---|---|---|---|
| `a:` | U+E000 | `ty` | U+E00A | `ny` | U+E013 |
| `i:` | U+E001 | `dy` | U+E00B | `my` | U+E014 |
| `u:` | U+E002 | `py` | U+E00C | `ry` | U+E015 |
| `e:` | U+E003 | `by` | U+E00D | `?!` | U+E016 |
| `o:` | U+E004 | `ch` | U+E00E | `?.` | U+E017 |
| `cl` | U+E005 | `ts` | U+E00F | `?~` | U+E018 |
| `ky` | U+E006 | `sh` | U+E010 | `N_m` | U+E019 |
| `kw` | U+E007 | `zy` | U+E011 | `N_n` | U+E01A |
| `gy` | U+E008 | `hy` | U+E012 | `N_ng` | U+E01B |
| `gw` | U+E009 | | | `N_uvular` | U+E01C |

(`fy` from the extended table has no PUA code.)

The uPiper adapter (`Packages/com.ayutaz.umecari/Samples~/uPiperIntegration/`) uses `ComputeMoras` for
phonemes and A1/A2/A3, then `ApplyNVariants` and PUA like uPiper's `DotNetG2PPhonemizer`
(commit `3ede309`): pauses `_`, consonants/`cl` as PUA, `N_*` and the end marker as raw strings, no inline
`[ ] #` (prosody goes through `ProsodyA1/A2/A3`, 0 on `_` and the end marker).

## Differences between the references

| Topic | pymecari (followed) | piper-plus | dot-net-g2p / uPiper |
|---|---|---|---|
| Kana table | OpenJTalk `jpcommon_mora_list` | OpenJTalk (pyopenjtalk-plus adds more) | jpreprocess table (same entries) |
| `ー` with no vowel before | repeats previous phoneme (`ンー` → `N N`); nothing at start / after pause | OpenJTalk | prosody path: `a`; plain path: last vowel, voiced |
| Pauses | `sil*` and `*` | `pau` from OpenJTalk breath groups | `pau` at 、？ |
| Accent phrases | from pron parts (`PhraseStart`, part-relative `AccentType`) | OpenJTalk | OpenJTalk-like NJD |
| Devoicing | simple heuristic, off | OpenJTalk rules | POS-aware rules, on |
| N variants in plain phonemes | off by default | always | uPiper: always, but applied after PUA so N before `ch ts ky ...` becomes `N_uvular` |
| Question markers | piper-plus rule | Python/C#: as pymecari; C++ also `!?` | uPiper also `!?` `.?` `~?` |
| `^` / `$` | always in `ToProsodySymbols` | Python training side: none; C# runtime: yes | added by uPiper `PhonemeEncoder` |
| Inline `[ ] #` | yes | yes | uPiper: no (A1/A2/A3 arrays) |
| `ProsodyA3` meaning | backward position | backward position | uPiper XML doc says "total morae", implementation is backward |

## Differences from pymecari

uMecari gives the same results as pymecari `phonemes.py` / `_convert.py` at `b481dc9`.
`tests/dotnet/UMecari.Core.Tests/Parity` checks this field by field on 1584 pymecari-generated cases:

- pymecari's 4 unit-test results;
- the 391 golden sentences × 4 models;
- 16 accent-information edge cases analyzed with the real `prons_pitch` / `readings_pitch` models (314 of
  their moras have unknown accent).

pymecari's `tests/unit/test_phonemes.py` is also ported verbatim to
`tests/dotnet/UMecari.Core.Tests/Phonemes/PymecariPhonemesTests.cs`. Data and regeneration:
`tests/dotnet/UMecari.Core.Tests/Parity/Data/README.md`.

The only difference left is the **representation** of a mora whose phrase has unknown accent. The values are the
same; C# keeps non-nullable fields plus a flag:

| pymecari `MoraProsody` | uMecari `MecariMoraProsody` |
|---|---|
| `accent_type` (`int`, `0` = heiban) | `AccentType` with `HasAccentInfo == true` |
| `accent_type is None` (unknown) | `HasAccentInfo == false`; `AccentType == 0` is a placeholder, not heiban |
| `high` (`bool`) | `High` with `HasAccentInfo == true` |
| `high is None` (unknown) | `HasAccentInfo == false`; `High == false` is a placeholder |
| `a1` / `a2` / `a3`, `mora_count`, `phrase_index`, `pause_before` | `A1` / `A2` / `A3`, `MoraCount`, `PhraseIndex`, `PauseBefore` (same values, including the heiban-formula placeholder `a1` of an unknown phrase) |

That is, `accent_type = HasAccentInfo ? AccentType : None` and `high = HasAccentInfo ? High : None`. Accent
phrases need no mapping: `MecariAccentPhrase.AccentType == null` is pymecari `AccentPhrase.accent_type is None`
(`MecariAccentPhrase.GetPitchPattern()` is empty then; pymecari has no per-phrase pitch pattern).

History: before `b481dc9`, pymecari treated phrases without accent information as heiban, lacked `ヵ` /
`ヷ`-`ヺ` and dropped the marks of a mora without phonemes. pymecari adopted uMecari's proposals
([UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)), so these are no longer differences. uMecari's own
tests of these cases: `Phonemes/ReviewAccentEdgeCaseTests.cs` and `Json/ReviewAccentPhraseTests.cs` under
`tests/dotnet/UMecari.Core.Tests/`.

`MecariJsonParser` also falls back to the model info (`MecariModelInfo.HasPitchAccent`, from
`mecari_engine_info_json`) when the analysis JSON has no `has_pitch_accent` field, as pymecari's `_convert.py`
does (false when no model info is given).

## Known gaps

- Not OpenJTalk: readings, accents and phrase boundaries are Mecari's.
- No devoicing by default (`d e s u`, OpenJTalk `d e s U`); the heuristic is not OpenJTalk's rule set.
- No breath groups; pause lengths (`sil-s/m/l`) are not distinguished.
- `MecariAnalysisResult.AccentPhrases` and `MecariPronPart.Moras` are not used by this module (it re-derives
  them from the prons exactly like pymecari).

## Optional voice adapter

See [uPiper Integration](../Packages/com.ayutaz.umecari/Samples~/uPiperIntegration/README.md). The development adapter checks A1/A2/A3 against the input and against expanded IDs separately. Voice inference and listening tests remain pending.
