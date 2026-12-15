# pymecari parity data

Used by `Parity/PymecariParityTests.cs`, which checks that uMecari's C# conversion of the native analysis
JSON (`MecariJsonParser`, accent phrases, `MecariPhonemizer`, `MecariProsody`) gives the same results as
pymecari's Python conversion for the same raw JSON.

## Copied from pymecari

From [ayutaz/pymecari](https://github.com/ayutaz/pymecari) (Apache License 2.0, Copyright 2026 pymecari
authors) at commit `e5747941a0ed2618bf24df0b214ec23b592e23f6` (the pin in `native/upstream/PYMECARI`),
`tests/unit/data/`, copied verbatim:

- `native_outputs.json`: real `mecari_engine_analyze_json` outputs (models `prons_pitch`, `readings`).
- `split_moras.json`: matching `mecari_split_moras_json` outputs.

## Generated with pymecari

Produced by running pymecari's own code at that commit — `pymecari._convert.build_result` with the real
native mora splitter (`pymecari._native.split_moras`, `PYMECARI_NATIVE_LIB` = the pymecari-built
`libmecari_capi.dylib`, macOS arm64, upstream google/mecari `8c688b8`) and `pymecari.phonemes` — over:

- `parity_expected_native_outputs.json`: the 4 results in `native_outputs.json`;
- `golden_expected_<model>.json`: the 359 sentences of `tests/golden/<model>.jsonl` for each of
  `readings`, `readings_pitch`, `prons`, `prons_pitch` (raw JSON stays in `tests/golden/`);
- `native_split_moras.json`: the native `split_moras` output for every pron in those inputs, so the C#
  tests run without the native library (with `UMECARI_NATIVE_LIB` set, a test re-checks it live).

These files are pymecari outputs, not uMecari outputs, and never MockBackend output. Regenerate them
whenever `tests/golden/` or the pymecari pin changes (generator: `scripts/compat/make_parity_expected.py`, which imports pymecari from
`build/pymecari/src` and writes the layout below; run it with `python3 -I` and `PYMECARI_NATIVE_LIB` set).

### Layout

Each file is `{ <provenance header>, "cases": [ ... ] }`, one case per line. A case holds `id`, `text`,
`normalized_text`, `has_pitch_accent`, `trailing_whitespace`, `pron`, `question_marker`, and:

- `tokens`: `[surface, normalized_surface, leading_whitespace, start, end, byte_start, byte_end,
  norm_start, norm_end, norm_byte_start, norm_byte_end, is_semiotic, semiotic_type, pron, parts]`,
  `parts` = `[[pron, moras, is_special, is_foreign_script, has_accent, phrase_start, accent_type], ...]`;
- `accent_phrases`: `[text, pron, moras, accent_type, start, end, token_indices, pitch]`;
- `phonemes`: `to_phonemes` with defaults / `n_variants` / `devoice` / `extended` (space-separated);
- pitch models only: `prosody` (`to_prosody_symbols` default / `n_variants=False` / `devoice` /
  `extended` / `style="espnet"`) and `mora_prosody`
  (`[mora, phonemes, phrase_index, a1, a2, a3, accent_type, mora_count, high, pause_before]`).

Offsets `start`/`end`/`norm_start`/`norm_end` are pymecari's code point offsets converted to UTF-16
(uMecari's unit); byte offsets are unchanged. `pitch` is pymecari's per-mora `high` rule from
`mora_prosody` (`i == 1 ? acc == 1 : acc == 0 || i <= acc`) applied to the phrase's `accent_type` and
mora count (empty when `accent_type` is null); pymecari has no per-phrase pitch pattern of its own.
