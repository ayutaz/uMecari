# Proposals for pymecari (handed to the maintainers, not applied upstream by uMecari)

uMecari does not modify pymecari or google/mecari. Platform-port patches that pymecari does not
carry yet are staged in this repository and applied on top of the pinned pymecari workspace
(`native/upstream/PYMECARI`). Each entry below is a proposal for pymecari; when pymecari ships an
equivalent, bump the pin and delete the staged patch.

| # | Staged patch | Target | Why | Verified |
|---|---|---|---|---|
| 1 | `native/mobile/patches/0200-android-gloop-bionic.patch` | pymecari `ci/` gloop patches (`gloop/base/port.h`) | Android Bionic provides `<byteswap.h>`; without `__BIONIC__` in the condition gloop redefines `bswap_16/32/64` and the Android NDK build fails. | Android arm64-v8a build with NDK 28.2, API 24 (macOS host, 2026-12-15); smoke on an emulator (see docs/MOBILE.md). Rebased onto pymecari 09bec65 (new gloop patch list in `MODULE.bazel` / `ci/BUILD`); rebuilt and emulator smoke OK (API 36, 2026-12-15) |
| 2 | `native/webgl/patches/subako_nlp_clang17.patch` | subako_nlp `text_lattice/text_lattice_node.h` (via a pymecari patch) | clang < 18 (upstream Emscripten 3.1.38, used to build the archive for Unity 6000.0–6000.3 WebGL; Unity 6000.0.87f1 / 6000.3.19f1 bundle 3.1.39-git with a clang 17 fork) rejects the constrained friend template redeclarations. The patch only changes access control when `__clang_major__ < 18`. | wasm32 archive with Emscripten 3.1.38, node smoke identical to the native library (16/16), macOS host, 2026-12-15; linked into Unity 6000.0.87f1 and 6000.3.19f1 WebGL players and run in headless Chrome 159 (docs/WEBGL.md §6) |
| 3 | Build flag, no patch file: `--copt=-DUCaseMap=UMecariUCaseMap` in `native/webgl/build_webgl.sh` | ICU as built by pymecari for WebGL (a pymecari WebGL target, or ICU's own symbol renaming) | Unity's WebGL player links its own ICU 73 (TextRenderingModule). ICU renames its C functions (`u_*_78`) and C++ namespace (`icu_78`) but not the global C++ struct `UCaseMap`, so `UCaseMap::UCaseMap` / `~UCaseMap` are defined twice and `wasm-ld` fails with `duplicate symbol`. The define renames the struct in every translation unit; the C ABI, ICU's C API and the output are unchanged. Suggested upstream handling: apply the same rename (or hide ICU's C++ symbols) in an official pymecari WebGL target, or have ICU's `urename.h` cover `UCaseMap`. | Archive rebuilt with emsdk 3.1.38 on pymecari 09bec65, node smoke OK; Unity 6000.3.19f1 WebGL link OK (failed without the flag) and Unity 6000.0.87f1 WebGL build OK; both run in headless Chrome 159 with real inference (macOS host, 2026-12-15) |

Other requests for pymecari (no patch staged):

- Publish prebuilt `mecari_capi` binaries per platform with SHA256 in GitHub Releases, so uMecari
  can consume them instead of building (see docs/NATIVE_REQUIREMENTS.md).
- Official Android / iOS / WebGL build targets in `native/BUILD` (uMecari currently adds its own
  overlay package in `native/mobile/BUILD.bazel` and `native/webgl/build_webgl.sh`).
- Linux `libmecari_capi.so` (lld) also exports `__start_pb_defaults` / `__stop_pb_defaults`, the start/stop
  symbols of protobuf's `pb_defaults` section (seen on linux-x86_64 in GitHub Actions, 2026-12-15). Link with
  `-Wl,-z,start-stop-visibility=hidden` (the Android overlay already does) so only the 12 `mecari_*`
  functions are exported. uMecari's Native Build verify tolerates exactly these two with a warning.
- Fill `pymecari_native_version` in `mecari_build_info` (currently `0.0.0+unknown` when built
  outside the wheel build).
- `phonemes.py` (`_build_phrases`, `mora_prosody`, `_symbols_for_mora_stream`): a phrase without accent
  information (all parts `has_accent == false` in a pitch result, e.g. a word longer than upstream's accent
  limit such as `Antidisestablishmentarianismantidisestablishmentarianism`) is treated as heiban (A1 = A2 -
  mora count, L H H … and a `[` rise). Mark such phrases as unknown and emit no `[` / `]` for them. uMecari:
  `MecariMoraProsody.HasAccentInfo` (docs/PHONEMES.md, "Deviations from pymecari").
- `_convert.py` `build_accent_phrases` and `phonemes.py`: a phrase that mixes accented parts with a
  `has_accent == false` part (`これはAntidisestablishmentarianismantidisestablishmentarianismです`, one phrase
  with prons_pitch) is reported as heiban (0), or with a nucleus found only after the unknown part. Report
  `accent_type = None` unless the nucleus was found in an accented part before the unknown part.
- `phonemes.py` `_OJT_MORA_TABLE`: `ヵ`, `ヷ`, `ヸ`, `ヹ`, `ヺ` (and hiragana `ゕ`) produce no phonemes with the
  default table although they are kana for Mecari and reach the pron (`ヷヸヹヺヵ` → pron `ヷヸヹヺか`). Map them
  to `k a`, `v a`, `v i`, `v e`, `v o` in the default table too.
- `phonemes.py` `_symbols_for_mora_stream`: the marks of a mora without phonemes (`ー` at the start or right
  after a pause) are dropped, so a nucleus `]` on that mora is lost. Attach them after the previous token.

## pymecari response (2026-12-15)

All nine items were sent to the pymecari maintainers' development session. Status as reported by them
(nothing merged yet; keep the staged patches until the commits land on pymecari `develop`):

| Item | pymecari plan |
|---|---|
| Staged patch 1 (Android `__BIONIC__`) | Accepted, in progress: added to pymecari's patches as "patch verified by uMecari" (pymecari has no Android build). |
| Staged patch 2 (subako_nlp clang 17), item 3 (`UCaseMap` rename) | Not now: pymecari has no WebGL target to verify them; to be reconsidered with an official WebGL target. uMecari keeps them. |
| Prebuilt binaries with SHA256 | Planned for pymecari v0.1.0 `release.yml` (release needs the maintainers' approval). Official Android / iOS / WebGL targets: out of scope for now. |
| `pymecari_native_version` | Accepted, in progress (`build_native.py`: `_version.py`, then setuptools_scm, then `git describe`). |
| Phonemes items (unknown accent, mixed phrases, ヵ ゕ ヷ ヸ ヹ ヺ, marks of phoneme-less moras) | Accepted, in progress, with regression tests. |

When the commits land: bump `native/upstream/PYMECARI` as its own change, drop the Android patch, and
re-run the parity data (`scripts/compat/make_parity_expected.py`) — the documented deviations in
docs/PHONEMES.md should then disappear.
