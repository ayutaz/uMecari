# Development verification on 2026-12-25

No stable release has passed acceptance. The published baseline is [v0.1.0-preview.2](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2). The source checkout began at `a737ce8c153b8d654b28995fec5f4f2fb2543429`. The working changes are unreleased. The Windows test host ran Windows 11 build 22631 on an AMD Ryzen 9 5900X with Unity 6000.3.19f1. Only the tests described below ran in this pass.

## Additional Player probes

[Reproduction commands](PLAYER_PROBES.md) distinguish the preview libraries from development-only ABI 1.9. The following smoke results used the local test archive `0.1.0-preview.3.local.8` (SHA-256 `1e2fed2a848f038038956e0229b8870d7c422e93e586986fec07ed528f7c383e`) with preview plugins and models-20261212. This archive is unpublished.

| Environment | Observation |
|---|---|
| Unity 6000.3.19f1 Linux x86_64, Windows cross-build, Ubuntu WSL | Mono and IL2CPP each passed five model smoke reports, including Tenji reading. No Linux Editor run. |
| Unity 6000.3.19f1 WebGL em3 and 6000.5.11f1 em4 | Each Player DAG selected only its expected archive. Headless Chrome and Edge passed the first load and reload for both builds. The 6000.3 Edge and 6000.5 Chrome probes also detected HTTP 404 and an HTML model response and recovered on reload. These checks used PronsPitch on loopback. |
| Unity 6000.3.19f1 Android arm64 IL2CPP | APK minSdk 25, targetSdk 36. All seven shared libraries had minimum LOAD alignment 16384. The APK passed zipalign at 16 KB. Plugin and two model payloads matched the input files. The checker rejected a missing plugin and a mismatched model inventory. |

The separate Linux x86_64 development library from e7354d1 passed Unity 6000.3.19f1 Mono and IL2CPP under WSL. Each backend ran both model-free conversions offline in a separate process, then Japanese text to spaced kana and braille with and without the aligner, five analysis models, dictionary, batch, cancellation and LTSV. The reviewed [development head](https://github.com/ayutaz/pymecari/commit/129ff52a7d936fe01c581be67c0d64988356c986) had the same header digest and 37 declarations. Its build script changed. The tested candidate remains e7354d1.

The subsequent local sample archive `0.1.0-preview.3.local.9` (SHA-256 `ea23143792ebcc0042909a02c9d6b0e19caf1f16222e8ec5bed20c5218affcea`) passed package inspection. All eight plugin files exposed the 12 baseline Mecari names. Static inspection found macOS x86_64 and arm64 slices and separate iOS device and simulator archives. Apple execution and physical mobile validation remain outstanding.

The SDK-free Localization 1.5.8 fixture on Windows 6000.3.19f1 used a real Addressables build. Its headless Player passed nine display assertions including rapid switching, a regional fallback with fallback enabled, Smart String formatting, changed source, missing entry and a key above the safe integer range for JavaScript. The fixture uses authored readings. It also disabled and destroyed a label with a pending request. Translation write-back and visual quality remain outside this check.

The same Android APK ran on two API 35 x86_64 Google APIs emulators with arm64 translation under WSL. The guest page sizes reported by getconf were 4096 and 16384. Both returned the expected Readings and PronsPitch results with correct token coordinates and accents. These tests used local model paths. The 16 KB guest showed a system process timeout dialog. The second intent initially went to the existing activity and needed a fresh launch. Count only the four completed inference reports. Stability, direct APK StreamingAssets and physical arm64 execution still need separate runs.

The local.9 Windows authoring consumer exported 107 Japanese rows. A separate SDK-free Player displayed the first line. The authoring project passed 19 EditMode and 34 PlayMode tests. The standalone Localization fixture also compiled after removal of Localization.

On Windows the separate local.9 .NET run failed `PreserveOutput` once during 32 concurrent saves. Creating the exclusive marker can fail with access denied while a previous marker is pending deletion. The lock acquisition now reports an IOException with the original cause and permission guidance. Cleanup starts only after successful acquisition. The regression checks a blocked marker and 16 rounds of 32 writers with one winner and matching bytes per round.

With the fix, local.10 (SHA-256 `8aab2b7698014d22a8a4c8d367f3efd360077c2ecd5be61af2b08804c528748a`) passed archive inspection. Windows x64 and Ubuntu x86_64 under WSL each passed the missing-library case and 2,147 desktop tests with the respective extracted preview plugin. Both runs passed the release identity checks. Earlier Player results remain tied to their original archives.

## Distribution identity

| Item | Identity |
|---|---|
| Source tag | `7d20004229a53d1e36c6b6eef375b75bd9920833` |
| Distribution commit | `7879f2bdce57d9748596901d5415cef061c339ab` |
| Release / UPM | [49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340) / [49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586). Release skipped Unity install and branch publication. UPM ran separately. |
| Published tarball SHA-256 | `d0c4f615c65d981fc64c8d790effe116f60824988898a75d5708cbf3ba8e8bee` |
| Preview Windows DLL SHA-256 | `9e0acc9e654dbcb9fd21edaa459ba975938608b013d698e6e88271fe56018e90` |
| Temporary local rehearsal | `0.1.0-preview.3.local` created in an isolated npm staging directory with preview plugins. No tag. SHA-256 `bc12822c05d5cd8ebe6f43fe86516bdb41f90dcc2e2002fdd1ae5eb616ffeda9` |
| Revised local rehearsal | `0.1.0-preview.3.local.2`, SHA-256 `c3678b1993b44f785717997a7bf6a63a752c4e305fed3e282f9088dd65a31be1`. Repeated upgrade, rollback, nine sample imports, reopen, package and compiled API checks after the font fix. No new release. |
| Bounded Windows rehearsal | `0.1.0-preview.3.local.3`, SHA-256 `c22db73ac083b4acab7aa1245707bcd8bab8baeab600650e23753d60b03ba4a5`. Same preview plugins. Verified 228 tar members, rollback, import of all nine samples and reopen. Local only. |
| Extended Windows DLL SHA-256 | `71f20cc84d781f747ac16119a88e1bc8b7fda4b7650a49a2f580072a4d38e4d4` from [pymecari test run 51663298851](https://github.com/ayutaz/pymecari/actions/runs/51663298851), artifact 17800882731. Used only for testing. |

The preview audit matched all 13 checksum entries, 12 native ZIPs and 197 package files against the distribution tag including executable modes. It matched the eight packaged plugins to their ZIPs and checked both macOS CPU records and XCFramework archives. Android arm64 ELF LOAD alignments were 16384 for all three segments. APK alignment and device execution remain open. The independent ZIPs need a redistribution notice review. Existing dependency notes describe the shipping pin, not an audited closure for the extended build.

## Tested scope

| ID / target | Input and route | Evidence | Remaining gates |
|---|---|---|---|
| DESKTOP 0.1 | Preview tarball and fixed Git URL, independent Windows x64 consumer projects | Each passed 11 EditMode and 34 PlayMode including four NativeBackendTests. Separate projects without Test Framework built and ran Mono players for both sources. Locks and player DLL digests checked. | Interactive Package Manager installation and other Windows Unity versions |
| DEMO 0.1 | Isolated embedded development snapshot with preview plugins | Windows x64 Mono and IL2CPP players emitted real native smoke results for prons_pitch. 今日はいい天気ですね。 produced きょーわいーてんきですね with 今日は 1/HLL, いい 1/HL and 天気ですね 1/HLLLLL. | Repeat after every repack. A single smoke does not establish throughput. |
| BASE 0.1 | Published Windows DLL and Linux x86_64 SO under Ubuntu WSL, models-20261212 | 391/391 byte-identical golden results per standard model per platform. .NET 8 Windows development tests with published DLL passed 2147, plus one isolated missing-DLL case. | Linux Unity and macOS reruns, current CLI reference |
| ABI 0.2 | Windows releases 0.4.0 and development 4c65e4b, matched 17 and 23 December models respectively | 413 inputs × 5 models per revision. Python pronunciation, direct C full JSON and C# results matched on Windows. Linux x86_64 development C/Python reference rows from artifact 17802641611 matched the Windows reference in all 2065 cases. | Official CLI, full constraint parity, static links, portable rebuild, independent target runs |
| TENJI 0.2 | Windows development native library, no public SDK update | 10 .NET fixture cases including five analysis models, invalid optional caches and both aligner choices. Editor, Mono and IL2CPP probes exercised rules and Japanese conversion, word alignment, dictionary override, batch, pre-cancellation and repeated initialization. Separate player runs invoked only the model-free functions. | Real-device and static targets, complex scripts, loss and cell position review, font fallback, independent upstream binary |
| SCENARIO 0.3 | Development Editor with preview plugins, included 108-row CSV | 107 Japanese records exported by a scripted Core flow. Original text, IDs, spans, display reconstruction, existing ruby, placeholders and independent manual readings checked. Separate Windows Mono project used only the component and exported text. BuildReport and 140 files (89,253,340 bytes) examined. First-line typewriter and screenshot checked. | Full human authoring walkthrough, interactive update gaps, hard interruption, disk and merge faults, curated ruby quality labels |
| LOCALE 0.4 | Localization 1.5.8 present and absent in separate authoring projects | Real ja/en StringTables, large ID, rename, Smart flag, untouched English entry. Without Localization, 13 EditMode and 34 PlayMode passed, including a review reorder/conflict test. Grade table verified as 80/160/200/202/193/191 unique entries. | Addressables runtime, fallback, full Smart String evaluation and interactive dictionary editing |
| RUNTIME 0.5 | Dynamic sample ran on Win64 Mono from the rehearsal tarball. Verified offline missing-model fallback, two cycles of 24 rapid edits, last text, clear, disable and zero registered analyzers on disable. Optional uPiper template reviewed at source level. | C# 9 / netstandard2.1 nine define sets and .NET trim/AOT analyzers passed. | IME and scene lifecycle in Player, actual uPiper encoding and voice, em3/em4 browser tests, Android 4 KB and 16 KB, iOS simulator and physical devices |
| UPDATE 1.0 | Local npm rehearsal, same preview plugins | Imported old Furigana Demo, upgraded, preserved its C# bytes and rolled back. A fresh project imported all nine samples via Package Manager API and reopened. All five launches analyzed real data. Compiled public/protected member comparison found no removals among 440 Core, 56 Runtime, 6 Editor and 22 Furigana sample records. The check includes enum constants. It does not prove behavioral compatibility. | No 1.0 candidate. Complete API and serialized data audit, full sample exercise, all target checks, signed artifact decision and publication still open. |

The local.3 tarball was also installed into a fresh authoring project with Localization 1.5.8. Fifteen uMecari EditMode tests and one Addressables example passed. All 34 PlayMode tests passed, including four real native tests. The suite guard checks all 15 and 34 SDK identities against fixed lists. The 107 Japanese records were re-exported and the SDK-free Win64 Player was rebuilt (140 files, 89,253,864 bytes). Verified first-line display, source preservation and the standalone file inventory. The same local.3 archive passed the dynamic Win64 Mono probe for missing model, rapid updates, clearing and re-enabling. The compiled API comparison found the same member counts and zero removals as the earlier rehearsal. This does not validate every combination of old scene and serialized state.

## Editor cancellation and recovery

Two separate Windows batchmode projects used the real `ScenarioWindow` import and async generation commands, the preview native library and Readings XZ. The local.2 trial awaited one worker call per record. The local.3 trial snapshots up to 32 records, checks cancellation between records and applies each completed group on the Editor thread. Checkpoints for this experiment were written by the harness. No file picker, rendered window or physical disk fault was exercised.

| Rows and operation | local.2 ms | local.3 ms | local.3 peak working set (bytes) | local.3 longest update gap (ms) |
|---|---:|---:|---:|---:|
| 100, Localization 1.5.8 | 7363 | 3317 | 666595328 | 373.44 |
| Cancel at 64/1000 | 3878 | 982 | 672067584 | 23.35 |
| Remove Localization, restart and resume | 50673 | 4026 | 548794368 | 385.57 |
| 1000, full | 53747 | 4125 | 562282496 | 14.97 |
| 10000, full | 532206 | 33070 | 598769664 | 840.29 |

All generated records had zero row warnings. Each resumed 1000-row review matched that version's full review as serialized JSON. The Localization sample stayed in Assets across removal. The new harness checked speech accent 0 and rejected accent 5 for a four-mora pronunciation. Only one timing per cell, with different concurrent load. Times include initialization and asynchronous scheduling, exclude import, checkpoint I/O and rendering. Working set is the whole process high-water mark since launch. Mono reported zero in the first trial, so those memory numbers are unavailable. The observed update gap warrants interactive profiling before setting any UI responsiveness claim. See `scripts/ci/scenario_scale.py`. The test reflects private Editor fields only in its isolated test assembly.

## Display component check

The local tarball was installed with RubyTextMeshPro 2.2.0 (`a7fbfa3f4b16d57d3342840740298b34d2d62376`), RubyTextAbstractions 0.3.0 (`63f52d9f5a926b2fa3ffb05b19a2eebb5b23a04d`) and TextMeshProRuby 1.1.0 (`36fa18c693df4dc383fe185a22b6247f8ad99cff`). Use the peeled commits for lock comparisons. The Editor rendered the manual three-span 今日、本を読む fixture in a 960 × 600 render texture. Plain TMP used 19 characters, both ruby components used 13 and the braille sample retained 11 cells including U+2800. The test applied each reading twice to the same label and checked one line, mesh bounds, glyphs and display text. The OS fonts Yu Gothic and Segoe UI Symbol were loaded for this local test only. No font is distributed. Long readings, narrow layouts, other fonts, mobile and auto-sizing remain open. See `scripts/ci/ruby_components.py`.

The first SDK-free Mono Player loaded the expected string but displayed missing glyphs with the default IMGUI font. The revised sample uses an assigned font or the installed Segoe UI Symbol on Windows. A new authoring project converted 東京の23区 to とーきょーの 23く and ⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩, then reversed it to とーきょーの　23く. A separate Win64 Mono game project loaded the JSON without the SDK, model or native library. The revised screenshot showed all 11 cells including the blank. The file inventory and BuildReport were checked. Use `scripts/ci/braille_display.py` and inspect the image, since a successful exit alone missed the initial font failure.

## Native comparisons

The [inventory](../scripts/ci/upstream.json) and [coverage table](design/UPSTREAM_COVERAGE.md) distinguish the legacy, published and development headers. Checked 12, 25 and 37 exports respectively on Windows. No change to the shipping pin. Newer models are isolated from the XZ cache. Tenji readings do not themselves encode Unicode braille.

| Controlled change | Full JSON differences / 2065 | Non-special pronunciation differences |
|---|---:|---:|
| Preview to 0.4.0 on 12 December data | 10 (all Tenji) | 5 |
| 12 to 17 December data on 0.4.0 | 334 | 155 |
| 0.4.0 to 4c65e4b on 17 December data | 37 | 18 |
| 17 to 23 December data on 4c65e4b | 278 | 95 |

The seven official assets in models-20261222 also matched models-20261223 byte for byte after bounded decompression of the five XZ streams. Both auxiliary assets were already raw. Their release-file hashes and the decompressed hashes are separate observations.

On Windows x64, `scripts/compat/compare_tenji.py` used the 1.8 development DLL offline with no model inputs. The C# SDK matched 50 forward and 174 reverse literal expectations from [Google Tenji 18dbfae](https://github.com/google/tenji/tree/18dbfae69ce89557cf8c4c9a14490e8ce2849590/tenji). This extraction covers only simple constant arguments and expected values, not all upstream tests. It does not establish whole-sentence translation quality.

All changed top-level fields were tokens. On the same 17 December data, 3000本 included a change from さんぜんほん to さんぜんぼん. On the same development engine, 辛い in a ramen sentence changed from つらい to からい. Counts concern raw output changes, not quality improvements. Each delta requires adjudication before changing golden data.

The WSL Ubuntu x86_64 attempt to build the Google CLI at e6e47b6 with Bazel 9.4.0 and Clang 18 stopped at the 900-second timeout while computing the main repository mapping. The CLI was not produced. This provides no compiler verdict. No CLI parity result or golden revision is claimed.

## ABI 1.9 follow-up

[Development revision e7354d1](https://github.com/ayutaz/pymecari/commit/e7354d1e5048a1e2f4c0c69832d2aa4ad023f8cf) added LTSV input without adding an export. The Windows x64 library SHA-256 is `8aa0e1becbb1dc1d23f7c2531c9cc6a3970419b9bbe908390fe8973ffbf50830`. The Linux x86_64 library SHA-256 is `8734bd4061218789c3d2ba7407c8f87f421b82e5436300605f8809b53949909e`. On models-20261223, the 2,065 Windows reference rows matched both Linux 1.9 and Windows 1.8 for plain analysis. The .NET wheel comparison passed across five models, and the Windows candidate tests passed 11/11 on each minor, including LTSV rejection on 1.8. All 224 literal braille cases matched again on 1.9. Unity 6000.3.19f1 on Windows x64 exercised the 1.9 extension probe, including LTSV and Japanese braille, in the Editor and both Mono and IL2CPP Players. The model-free launches passed separately. The full 2,147-test legacy run and separate missing-library test passed. These are source tests after the last local tarball. They do not update the shipping pin or establish compatibility of static builds.

## Measurements and reproduction

Three warm .NET trials of tokenization and formatting cycled the 107 Japanese samples. No Editor rendering or export I/O was timed. Concurrent host activity varied. For 100, 1000 and 10000 records median total times in milliseconds were 43.71, 254.72 and 2513.50 on preview + XZ, and 41.60, 462.04 and 2248.18 on development + raw. The 10000-row totals ranged from 2254.11 to 2703.74 and 2060.80 to 3962.37 respectively. Do not infer a speedup. Per-run latency percentiles, current-thread allocations and process peaks are distinct from Unity frame times.

Use Python 3.12+ and a fresh output folder per run. The comparison tools and tests require local source checkouts or isolated extracted reference wheels. End users need neither Python nor a wheel.

- Run `python -I scripts/ci/audit_assets.py DOWNLOAD 0.1.0-preview.2 NEW_FOLDER --checkout DISTRIBUTION` with the tag checked out without line conversion.
- Run `python -I scripts/ci/check_upstream.py` for offline declarations. Add `--revision`, `--library`, `--exports` and `--header` to check a real shared library. Use `scripts/compat/compare_wheel.py` and `compare_pairs.py` with isolated model directories.
- For desktop release tests set `UMECARI_REQUIRE_NATIVE=1`, `UMECARI_REQUIRE_ALL_MODELS=1`, `UMECARI_TEST_REAL_DOWNLOAD=1` and supply the test model directory and native library. Run the missing-DLL case in another process. With `-p:DefineConstants=UMECARI_CANDIDATE` filter CandidateTests separately from WheelTests. Inspect the named prerequisites in the fixtures.
- Use `--help` on `scripts/ci/windows_consumer.py`, `scenario_player.py`, `extended_player.py` and `rehearse_update.py`. All create isolated projects. The latter two pin the exact experimental Windows DLL or preview tarball respectively. Never ship a wheel DLL as the Unity distribution.
- Follow [release checklist](RELEASE_CHECKLIST.md) for remaining device, browser and distribution checks. [Platform-specific instructions](BUILDING.md) apply on each target host. Earlier platform evidence is in [STATUS](STATUS.md).

## Follow-up after the initial authoring PR

A Windows Unity 6000.3.19f1 test with the previous local.4 tarball reproduced stale readings after a partial edit and silent reuse of confirmed rows across files. In the local.5 rehearsal (SHA-256 `185e87e07e7b335e26a7a7c89693ea37ac03e23446f12b526b6475dadc7b2410`), Editor tests and the batchmode window probe exercised the new logic. For 一、本, a manual はじめ survived while the second reading changed from ほん to もと. An unrelated row retained its proposal. A source change required a choice. Explicitly starting a new work cleared the existing dictionary and decisions. Rebinding the same work preserved corrections. No interactive file dialog was exercised.

The preview-backed local.5 upgrade, rollback, nine sample imports and restart succeeded. A fresh authoring project passed 18 SDK EditMode tests, one Addressables test and 34 PlayMode tests. Checked 107 Japanese rows and a separate SDK-free display Player. The compiled surface comparison found no removed preview records. A different embedded fixture using the ABI 1.9 Windows library verified 東京の23区, correcting spaced kana, reverse conversion, retaining the previous kana through serialization, and detecting a modified cell string.

The scale harness measured 1.521 s for 100 rows with Localization. After cancelling at 64 of 1,000 and removing Localization, resume took 4.410 s and matched the full 5.311 s run. At 10,000 rows the single run took 37.429 s with a process peak working set of 616,775,680 bytes and an 841.04 ms maximum update gap. There were no row warnings. Interactive profiling and disk fault testing remain open.

Windows and Linux x86_64 under WSL passed 2,147 packaged desktop tests and one isolated missing-library test each. The new release script ran on Linux with the local.5 tarball plugin and verified XZ data. A separate negative probe rejected a skipped result, renamed result, duplicate, stale timestamp, missing result and empty suite. Development ABI 1.8 and 1.9 Windows candidate runs each passed 11 tests.

The earlier Linux CLI timeout was resolved separately on the 731dfd7 source. With Google e6e47b6 and the experimental ABI 1.9 library, four standard models each passed 411 comparison units under the existing normalization rules (409 exact tokenizations). Plain, corpus and LTSV tests matched byte-for-byte on 596 comparisons over 60 configurations. The latter two input formats were tested on PronsPitch. The later upstream distribution change da69a3b did not change the C header. The shipping native pin remains unchanged.

### Optional speech

A later local.6 package included the corrected uPiper template (tarball SHA-256 `266dd3d5516af994a7e053393f16a9ede4231a8bb7b0f4e201cf6533467c2388`). This separate Windows Editor probe used [uPiper 3ede309](https://github.com/ayutaz/uPiper/tree/3ede309eeef412d2f4ffcbf00daf24d891611671), [dot-net-g2p v1.8.2](https://github.com/ayutaz/dot-net-g2p/tree/0213e70db84321e582d7b1406ec86f4bc68fa252), Inference Engine 2.5.0 and the multilingual-test-medium fixture in that uPiper checkout. The installation required the Audio module. The standard multilingual voice also required its dictionary. EditMode synthesis stalled before the dispatcher could process the request. Run the probe in PlayMode.

On reopening the consumer, eight Mecari inputs reached the actual phoneme encoder. The basic sentence produced 21 phonemes and 42 expanded entries. Checked cancellation, ID bounds and all three prosody lengths. For 今日はいい天気ですね。 the sample produced 21,504 samples, and PiperTTS.GenerateAudioWithMultilingualAsync produced 23,040. Both buffers contained finite, non-silent samples. These lengths are observations, not reference values. The Editor also logged a SearchDatabase startup exception in that project. This was a synthesis check, not a clean Editor log, listening test or device run. No model, audio or dictionary is redistributed.

Use `python -I scripts/ci/upiper_consumer.py --help` for the required input paths. Supply the pinned Git references in local clones, the reviewed tarball and its SHA-256, and the verified preview PronsPitch XZ. The helper extracts the source trees into a new test project and reads the adapter from the tarball. Run it on its own with a licensed Windows Editor. Check the two logs as well as the markers.

### Repeated scenario imports

Import replaces the complete list of rows. Unity can spend several seconds recording the individual differences for that replacement. Use one object snapshot for the import. Individual reading edits still use their existing undo records.

On Windows x64 in Unity 6000.3.19f1 batch mode, the test imported 10,000 rows and generated readings three times per project. Each input repeated the 107 Japanese sample records with distinct IDs. The probe timed the synchronous import, called `Undo.FlushUndoRecordObjects()`, yielded twice, then timed generation with the preview Readings model. The two packages differed in the import undo method and local version.

| Operation in milliseconds | RecordObject | RegisterCompleteObjectUndo |
|---|---|---|
| Import | 159, 164, 161 | 181, 184, 165 |
| Undo flush | 296, 2303, 4289 | <1, <1, <1 |
| Generation | 31862, 31822, 31862 | 31923, 31813, 31862 |

Both runs completed without row warnings. A separate fresh Editor test compared the serialized review before import, after import, after Undo and after Redo. It repeated the check after confirming one row and adding a new one. Both implementations restored the review. To repeat interactively, use an isolated project and keep a copy of the review at each checkpoint. Reimport the revised table, undo once, then redo once. Compare the row order and confirmation state as well as the text. The batch measurements exclude GUI rendering and large interactive review histories.

The local.7 package also passed both speech paths in Windows x64 Mono and IL2CPP Players. Both produced the same sample counts as the local.6 Editor probe. Audio quality and other operating systems remain unverified.
