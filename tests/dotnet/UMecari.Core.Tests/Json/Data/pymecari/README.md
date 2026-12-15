# pymecari unit test data

Copied verbatim from pymecari (Apache-2.0, Copyright 2026 pymecari authors),
develop @ e5747941a0ed2618bf24df0b214ec23b592e23f6, `tests/unit/data/` (byte-identical at
b481dc94e5ef91835de8b8875db15a5dc9c5ccbb, the current pin):

- `native_outputs.json`: real `mecari_engine_analyze_json` outputs (models `prons_pitch`, `readings`).
- `split_moras.json`: matching `mecari_split_moras_json` outputs.

Used by `Json/PymecariConvertPortTests.cs`, a port of pymecari `tests/unit/test_convert.py`.
