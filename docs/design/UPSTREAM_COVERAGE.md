# Native coverage and release gates

The shipping pin stays at b481dc94 (Google 8c688b86, models-20261212).
The machine-readable function inventory in ../../scripts/ci/upstream.json
records each immutable revision and header SHA-256. The v0.3 and v0.4 headers
are identical. Candidate 4c65e4b is a development merge (Google e6e47b6,
models-20261223). Its tree matches the PR test merge 7ae5af3 used by
wheel-windows-x64 in run 51663298851. The build uses icu_data.bzl, embeds
ICU and links Google Tenji in the same library. Never install two Mecari
libraries together. No release pin change until all target builds pass.

|ID and target|Minimum ABI|Managed route / test|Scope and gate|
|---|---|---|---|
|CORE 0.1|1.0|NativeMethods, GoldenTests|Required, existing 12 symbols including native and WebGL. Legacy XZ, file and byte sources|
|READ 0.2|1.0|CandidateTests.FiveModels|Required, four standard and optional Tenji reading. No pitch on Tenji|
|FORMAT 0.2|1.1|AnalyzePronunciation, compact and batch|Required. Preserve full JSON and managed ordered fallback|
|COPY 0.2|1.2|engine_create_ex intentionally unused|16-byte alignment in candidate. Keep copying until measured|
|DICT 0.2|1.3|engine_analyze_markup and markup_corpus|Separate plain, partial and CLI literal semantics. Full Python override parity pending|
|ALIGN 0.2|1.4|pron_aligner_create/align/to_pron/destroy|Optional data. Cost is not a probability|
|FOREIGN 0.2|1.4 / 1.8|engine_foreign_to_kana / foreign_to_kana_create/convert/destroy|Embedded and standalone are distinct|
|KANA 0.2|1.5|tenji_kana_to_tenji / CandidateTests.Rules|No models. Reject unsupported initial match and dropped edit runs|
|REVERSE 0.2|1.5|tenji_to_hiragana / CandidateTests.Rules|No models. Mixed text survives, original spelling unavailable|
|SPACE 0.2|1.5|tenji_japanese_to_kana / CandidateTests.Japanese|Tenji and Google Tenji whitespace models, optional aligner|
|BRAILLE 0.2|1.5|tenji_japanese_to_tenji / CandidateTests.Japanese|Same inputs as SPACE. Check two-stage equivalence|
|OPTIONS 0.2|1.6|engine_analyze_ex|Plain or corpus only. Normalization and accent prediction flags|
|LTSV 0.2|1.9|LtsvToCorpus / CandidateTests.ExplicitLtsv|One complete block in memory. Explicit input 3, outputs 3 and 4. No automatic format detection|
|DIAGNOSTICS 0.2|1.7|engine_analyze_diagnostics|Internal bounded response. Editor diagnostics UI pending|
|CANCEL 0.2|1.8|cancel_flag_store|Only with matching batch. No unmanaged concurrent plain stores|
|TOOLS|outside SDK|CPython, training, Parquet, model generation|Reference only|

For all four braille operations the candidate uses UTF-8 pointer and size_t,
status and owned JSON and error buffers freed by mecari_free. Edit runs
map byte boundaries to UTF-16 half-open intervals. Serialize calls per
tenji_create adapter, destroy with tenji_destroy after the final call.
The Windows x64 development DLL ran in .NET, Unity Editor and both Win64 Players. See [validation](../VALIDATION.md) for the tests run in each environment. Static iOS and wasm imports are excluded pending relink.
The preview lacks the minor query and all four conversions. Never fall back
to applying kana rules to the output of a general reading model.

The [1.9 development header](https://github.com/ayutaz/pymecari/blob/e7354d1e5048a1e2f4c0c69832d2aa4ad023f8cf/native/include/pymecari/mecari_capi.h) retains all 37 symbols of 1.8. It changes the accepted inputs to `mecari_engine_analyze_ex`. Always check the minor version even if export parity holds. The Windows and Linux fixtures were built by [upstream run 51709441395](https://github.com/ayutaz/pymecari/actions/runs/51709441395). These fixtures are development test inputs only. The Google revision and models match the 1.8 experiment. Check `scripts/ci/upstream.json` for all header digests.
