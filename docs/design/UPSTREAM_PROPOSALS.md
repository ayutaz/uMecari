# Proposals for pymecari (handed to the maintainers, not applied upstream by uMecari)

uMecari does not modify pymecari or google/mecari. Platform-port patches that pymecari does not
carry yet are staged in this repository and applied on top of the pinned pymecari workspace
(`native/upstream/PYMECARI`). Each entry below is a proposal for pymecari; when pymecari ships an
equivalent, bump the pin and delete the staged patch.

Current pin: pymecari `b481dc94e5ef91835de8b8875db15a5dc9c5ccbb` (google/mecari `8c688b8`). Proposals 1 and 5–10
were adopted in that commit (see [Adopted in pymecari b481dc9](#adopted-in-pymecari-b481dc9)); 2–4 are still open.

## Staged patches and build flags

| # | Staged patch | Target | Why | Verified | Status |
|---|---|---|---|---|---|
| 1 | ~~`native/mobile/patches/0200-android-gloop-bionic.patch`~~ (removed) | pymecari `ci/` gloop patches (`gloop/base/port.h`) | Android Bionic provides `<byteswap.h>`; without `__BIONIC__` in the condition gloop redefines `bswap_16/32/64` and the Android NDK build fails. | Android arm64-v8a build with NDK 28.2, API 24 (macOS host, 2026-12-15); smoke on an emulator (see docs/MOBILE.md). Rebased onto pymecari 09bec65; rebuilt and emulator smoke OK (API 36, 2026-12-15) | ✅ Adopted in pymecari `b481dc9` as `patches/0004-gloop-android-bionic.patch` (same hunks). The staged 0200 patch was removed with the pin bump; `native/mobile/patches/` now holds only its README. ✅ Verified without the patch: GitHub Actions Native Mobile on `b481dc9` built Android arm64-v8a with the 0200 patch gone ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362), commit `ff728ea`; ELF checks, every `LOAD` segment ≥ 16 KB aligned — static checks only). ✅ Unity 6000.3.19f1 IL2CPP player on an arm64 emulator (API 36) with the `v0.1.0-preview.1` release `.so` built on `b481dc9` (2026-12-16). 🚧 The C emulator smoke not re-run on `b481dc9` <!-- TODO(verify): Android emulator smoke (verify_android.sh --adb) with the b481dc9 library. --> |
| 2 | `native/webgl/patches/subako_nlp_clang17.patch` | subako_nlp `text_lattice/text_lattice_node.h` (via a pymecari patch) | clang < 18 (upstream Emscripten 3.1.38, used to build the archive for Unity 6000.0–6000.3 WebGL; Unity 6000.0.87f1 / 6000.3.19f1 bundle 3.1.39-git with a clang 17 fork) rejects the constrained friend template redeclarations. The patch only changes access control when `__clang_major__ < 18`. | wasm32 archive with Emscripten 3.1.38, node smoke identical to the native library (16/16), macOS host, 2026-12-15; linked into Unity 6000.0.87f1 and 6000.3.19f1 WebGL players and run in headless Chrome 159 (docs/WEBGL.md §6). On `b481dc9` (where pymecari's `patches/0005` already gives subako_nlp's `git_override` a patch list) `native/webgl/build_webgl.sh` adds this patch to that list; 3.1.38 archive rebuilt, node smoke OK (macOS host, 2026-12-15); GitHub Actions Native WebGL on `b481dc9` built the 3.1.38 and 4.0.19 archives with both subako_nlp patches, node smoke OK ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) | Open (pymecari has no WebGL target to verify it) |
| 3 | Build flag, no patch file: `--copt=-DUCaseMap=UMecariUCaseMap` in `native/webgl/build_webgl.sh` | ICU as built by pymecari for WebGL (a pymecari WebGL target, or ICU's own symbol renaming) | Unity's WebGL player links its own ICU 73 (TextRenderingModule). ICU renames its C functions (`u_*_78`) and C++ namespace (`icu_78`) but not the global C++ struct `UCaseMap`, so `UCaseMap::UCaseMap` / `~UCaseMap` are defined twice and `wasm-ld` fails with `duplicate symbol`. The define renames the struct in every translation unit; the C ABI, ICU's C API and the output are unchanged. Suggested upstream handling: apply the same rename (or hide ICU's C++ symbols) in an official pymecari WebGL target, or have ICU's `urename.h` cover `UCaseMap`. | Archive rebuilt with emsdk 3.1.38 on pymecari 09bec65, node smoke OK; Unity 6000.3.19f1 WebGL link OK (failed without the flag) and Unity 6000.0.87f1 WebGL build OK; both run in headless Chrome 159 with real inference (macOS host, 2026-12-15). On `b481dc9`: GitHub Actions Native WebGL symbol check (`UMecariUCaseMap`) green ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)); the locally built `b481dc9` 3.1.38 archive linked into Unity 6000.0.87f1 and 6000.3.19f1 WebGL builds that ran real inference in headless Chrome 159 (2026-12-16) | Open (pymecari has no WebGL target to verify it). |

## Other requests for pymecari (no patch staged)

| # | Request | Status |
|---|---|---|
| 4 | Publish prebuilt `mecari_capi` binaries per platform with SHA256 in GitHub Releases, so uMecari can consume them instead of building (see docs/NATIVE_REQUIREMENTS.md). Official Android / iOS / WebGL build targets in `native/BUILD` (uMecari currently adds its own overlay package in `native/mobile/BUILD.bazel` and `native/webgl/build_webgl.sh`). | Open. Prebuilt binaries planned for pymecari v0.1.0 `release.yml`; official mobile / WebGL targets out of scope for now. |
| 5 | Fill `pymecari_native_version` in `mecari_build_info` (was `0.0.0+unknown` when built outside the wheel build). | ✅ Adopted in `b481dc9`: e.g. `0.1.dev1+gb481dc9` (`tests/golden/meta.json`). |
| 6 | `phonemes.py` (`_build_phrases`, `mora_prosody`, `_symbols_for_mora_stream`): a phrase without accent information (all parts `has_accent == false` in a pitch result, e.g. a word longer than upstream's accent limit) was treated as heiban. Mark such phrases as unknown and emit no `[` / `]` for them. | ✅ Adopted in `b481dc9` (`MoraProsody.accent_type` / `high` = `None`). |
| 7 | `_convert.py` `build_accent_phrases` and `phonemes.py`: a phrase that mixes accented parts with a `has_accent == false` part was reported as heiban (0), or with a nucleus found only after the unknown part. Report `accent_type = None` unless the nucleus was found in an accented part before the unknown part. | ✅ Adopted in `b481dc9`. |
| 8 | `phonemes.py` `_OJT_MORA_TABLE`: `ヵ`, `ヷ`, `ヸ`, `ヹ`, `ヺ` (and hiragana `ゕ`) produced no phonemes with the default table. Map them to `k a`, `v a`, `v i`, `v e`, `v o`. | ✅ Adopted in `b481dc9`. |
| 9 | `phonemes.py` `_symbols_for_mora_stream`: the marks of a mora without phonemes (`ー` at the start or right after a pause) were dropped, so a nucleus `]` on that mora was lost. Attach them after the previous token. | ✅ Adopted in `b481dc9`. |
| 10 | Linux `libmecari_capi.so` (lld) also exported `__start_pb_defaults` / `__stop_pb_defaults`, the start/stop symbols of protobuf's `pb_defaults` section (seen on linux-x86_64 in GitHub Actions, 2026-12-15). Link with `-Wl,-z,start-stop-visibility=hidden` so only the 12 `mecari_*` functions are exported. | ✅ Adopted in `b481dc9` (`native/BUILD`). uMecari's Native Build verify no longer tolerates the two symbols. ✅ Verified: GitHub Actions Native Build on `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`) — linux-x86_64 and linux-aarch64 export exactly the 12 `mecari_*` functions (strict check, no extra exports). |

With 6–9 in pymecari, uMecari's phoneme conversion and pymecari's agree; the only remaining difference is how an
unknown accent is represented (`None` in pymecari, `HasAccentInfo == false` in uMecari): see
docs/PHONEMES.md, "Differences from pymecari".

## Adopted in pymecari b481dc9

pymecari `b481dc9` ("Merge uMecari proposals, official CLI compat fix, Windows dictionary decoding fix")
contains proposals 1 and 5–10, plus a fix found on pymecari's side that matters to uMecari:

- **Windows: subako_nlp `EntryDecoder` argument evaluation order** (pymecari `patches/0005`). The decoder
  depended on the unspecified evaluation order of function arguments; clang-cl (Microsoft C++ ABI, right to left)
  decoded secondary dictionary entries from the wrong offset. uMecari's Windows DLLs built from the previous pin
  `09bec65` were affected: the Windows x64 verify job with the golden comparison
  ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)) found 354/359 `prons_pitch`
  sentences identical (e.g. 今朝の気温は-5度まで下がった。 → のごど instead of まいなすごど). Linux, macOS, Android,
  iOS and WebGL (Itanium C++ ABI) were not affected. ✅ Fixed on `b481dc9`: windows-x64 (clang-cl 22.1.3, static CRT)
  `prons_pitch` output byte-identical to `tests/golden` for 391/391 sentences in the Native Build
  ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`), and windows-arm64
  (opt-in) 359/359 on the 359-sentence corpus of that time, including -5度 / 03-1234-5678 / offset_change-014/015
  ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`, same pin).
  Windows x64 Editor and Player checks were subsequently run with the preview DLL. See [validation](../VALIDATION.md).
  <!-- TODO(verify): Unity Editor / player on Windows with the b481dc9 DLL. -->

Done with the pin bump (uMecari commits `6502d36`, `895b1a2`, `ff728ea`): the staged Android patch was removed,
the tests/golden corpus was synced (391 sentences) and regenerated from the real library, and the parity data
was regenerated with `scripts/compat/make_parity_expected.py`.

## pymecari response (2026-12-15, before b481dc9)

All nine items handed over at that time were sent to the pymecari maintainers' development session. Their
plan then (kept for the record; see the tables above for the current status):

| Item | pymecari plan |
|---|---|
| Staged patch 1 (Android `__BIONIC__`) | Accepted: added to pymecari's patches as "patch verified by uMecari" (pymecari has no Android build). Landed in `b481dc9`. |
| Staged patch 2 (subako_nlp clang 17), item 3 (`UCaseMap` rename) | Not now: pymecari has no WebGL target to verify them; to be reconsidered with an official WebGL target. uMecari keeps them. |
| Prebuilt binaries with SHA256 | Planned for pymecari v0.1.0 `release.yml` (release needs the maintainers' approval). Official Android / iOS / WebGL targets: out of scope for now. |
| `pymecari_native_version` | Accepted (`build_native.py`: `_version.py`, then setuptools_scm, then `git describe`). Landed in `b481dc9`. |
| Phonemes items (unknown accent, mixed phrases, ヵ ゕ ヷ ヸ ヹ ヺ, marks of phoneme-less moras) | Accepted, with regression tests. Landed in `b481dc9`. |

## Native extension integration

Before pinning the development ABI, verify a single-thread WebAssembly build with both Emscripten versions, static iOS exports, the resolved Tenji patch and ICU lifetime. A portable no-threads build remains desirable. Verify `あ漢字` rejects a partial conversion. `supported_prefix_bytes` describes the first match in observed kana operation output. A whole-input coverage indicator would simplify validation. No upstream changes submitted.
