# Proposals for pymecari (handed to the maintainers, not applied upstream by uMecari)

uMecari does not modify pymecari or google/mecari. Platform-port patches that pymecari does not
carry yet are staged in this repository and applied on top of the pinned pymecari workspace
(`native/upstream/PYMECARI`). Each entry below is a proposal for pymecari; when pymecari ships an
equivalent, bump the pin and delete the staged patch.

| # | Staged patch | Target | Why | Verified |
|---|---|---|---|---|
| 1 | `native/mobile/patches/0200-android-gloop-bionic.patch` | pymecari `ci/` gloop patches (`gloop/base/port.h`) | Android Bionic provides `<byteswap.h>`; without `__BIONIC__` in the condition gloop redefines `bswap_16/32/64` and the Android NDK build fails. | Android arm64-v8a build with NDK 28.2, API 24 (macOS host, 2026-12-15); smoke on an emulator (see docs/MOBILE.md) |
| 2 | `native/webgl/patches/subako_nlp_clang17.patch` | subako_nlp `text_lattice/text_lattice_node.h` (via a pymecari patch) | clang < 18 (Emscripten 3.1.38, used by Unity 6000.0–6000.3 WebGL) rejects the constrained friend template redeclarations. The patch only changes access control when `__clang_major__ < 18`. | wasm32 archive with Emscripten 3.1.38, node smoke identical to the native library (16/16), macOS host, 2026-12-15 |

Other requests for pymecari (no patch staged):

- Publish prebuilt `mecari_capi` binaries per platform with SHA256 in GitHub Releases, so uMecari
  can consume them instead of building (see docs/NATIVE_REQUIREMENTS.md).
- Official Android / iOS / WebGL build targets in `native/BUILD` (uMecari currently adds its own
  overlay package in `native/mobile/BUILD.bazel` and `native/webgl/build_webgl.sh`).
- Fill `pymecari_native_version` in `mecari_build_info` (currently `0.0.0+unknown` when built
  outside the wheel build).
