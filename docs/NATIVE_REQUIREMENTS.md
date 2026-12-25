# Native requirements: what uMecari needs from pymecari's native side

- **Status:** request list, updated 2026-12-15 for pymecari `b481dc9`.
- **Audience:** pymecari maintainers.
- **Evidence:** pymecari sources at the pinned commit; uMecari's local results in
  [BUILDING.md](BUILDING.md); staged patches and smaller requests in
  [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md); background in `docs/RESEARCH.md` §3.

uMecari is a Unity 6 SDK that calls the **pymecari C ABI v1** (pymecari `native/include/pymecari/mecari_capi.h`, copied to `native/include/mecari_capi/mecari_capi.h` here) through P/Invoke.

**Today**, uMecari builds the native library itself, from pymecari's `native/` at `b481dc94e5ef91835de8b8875db15a5dc9c5ccbb` (pinned in `native/upstream/PYMECARI`; pymecari pins google/mecari `8c688b865ea15adec1c7d8a7454d5dee6aa8ea95`). The desktop build is pymecari's own `scripts/build_native.py` without changes. uMecari adds overlays only for the targets pymecari does not have — iOS, Android (`native/mobile/`) and WebGL (`native/webgl/`) — with one staged WebGL patch and one WebGL compile flag (see UPSTREAM_PROPOSALS.md). The Android Bionic fix uMecari used to stage is in pymecari since `b481dc9` (`patches/0004`).

**Goal:** consume pymecari's **language-neutral native release artifacts** directly, so that Python and Unity run the same binary from the same tag, and uMecari's CI no longer needs Bazel.

Legend: **Done** = present in pymecari at `b481dc9`; **Partial**; **Missing**; **UNVERIFIED** = not checked by uMecari (locally or in CI). "Done" describes pymecari's sources, not a uMecari test result unless stated.

## 0. Summary

### Provided by pymecari at `b481dc9`

| # | Item | Status |
|---|---|---|
| 1 | C ABI v1 implementation (12 functions) | **Done** (`native/src/mecari_capi.cc`, `engine.cc`, gtest `native/tests/capi_test.cc`). uMecari's smoke test checks exactly 12 exports on every library it builds. |
| 2 | `semiotic_type` in token JSON | **Done** (`engine.cc`) |
| 3 | `analyze_corpus` (mcorpus / ltsv) | **Done** (`mecari_capi.cc`); untested on non-desktop targets |
| 4 | Embedded ICU data (no data file, no OS ICU) | **Done** (`pymecari_icu_data` in `native/BUILD`) |
| 5 | Exported symbols limited to `mecari_*` | **Done** in build config: hidden visibility + `.lds` (Linux), symbol list (macOS), and since `09bec65` a `.def` file for the Windows DLL (`windows_export_all_symbols` disabled). pymecari's `scripts/ci/check_native_deps.py` lists exports and only warns unless `--strict-exports`. uMecari's Native Build checks strictly: on `b481dc9` every label exports exactly the 12 `mecari_*` functions, Linux included ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)). |
| 6 | Static C++ runtime, Linux | **Partial**: opt-in `--config=pymecari_static_cxx` (uMecari always passes it) |
| 7 | Static MSVC runtime, Windows (`/MT`) | **Done** since `09bec65` (`build:windows --features=static_link_msvcrt` in `native/pymecari.bazelrc`). Verified by uMecari's CI on `09bec65`: the windows-x64 / windows-arm64 DLLs depend only on system DLLs (KERNEL32, ADVAPI32 on x64, dbghelp), no VC++ runtime ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)). |
| 8 | manylinux toolchain (clang by absolute path) | **Done** since `09bec65` in pymecari's CI; uMecari uses the same recipe (`CC_OVERRIDE=/usr/bin/clang`). |
| 9 | Official CLI on manylinux_2_28's old kernel headers | **Done** since `09bec65` (gloop patch in pymecari's `patches/0001`). uMecari's `compatibility.yml` still installs `linux/ioprio.h` itself when the header is missing; harmless now. |
| 10 | Desktop builds | ✅ On `b481dc9`, uMecari's Native Build CI (GitHub-hosted runners, commit `ff728ea`, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) built and verified every label — exactly 12 exports, dependency check, real-model `ctypes` smoke, `prons_pitch` output byte-identical to `tests/golden/` 391/391, `pymecari_native_version` `0.1.dev1+gb481dc9`: linux-x86_64 (5,818,824 B) and linux-aarch64 (5,991,768 B; both max GLIBC 2.27 / GLIBCXX 3.4.21), windows-x64 (clang-cl 22.1.3, static CRT, 4,761,088 B), macos-arm64 (5,177,128 B), macos-x86_64 (5,399,384 B), macos-universal (10,600,232 B, arm64 slice); windows-arm64 (opt-in, 4,412,928 B) 359/359 on the 359-sentence corpus of commit `6502d36` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). Locally (macOS 26.2, Apple M4 Max): macOS arm64, x86_64 (Rosetta) and universal built on `b481dc9`, 4 models × 391 byte-identical to `tests/golden/`. Linux aarch64: built locally in a manylinux_2_28 Docker container on the earlier pin `e574794`. History, previous pin `09bec65`: uMecari's Native Build CI (GitHub-hosted runners, 2026-12-15) built and verified (12 exports, dependencies, real-model smoke) linux-x86_64 (5,818,264 B), linux-aarch64 (5,990,992 B), windows-x64 (4,760,576 B) and macos-x86_64 in [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), and the opt-in windows-arm64 (4,412,416 B) in [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593). Those Linux libraries also exported `__start_pb_defaults` / `__stop_pb_defaults` (lld section symbols); `b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`, and uMecari's verify jobs no longer tolerate them. No Unity Editor or player has run on Windows or Linux yet (🚧). <!-- TODO(verify): Unity Editor / players on Windows and Linux. --> |
| 18 | Windows: subako_nlp `EntryDecoder` independent of argument evaluation order | **Done** in `b481dc9` (`patches/0005`). With clang-cl (MSVC ABI, right-to-left argument evaluation) secondary dictionary entries were decoded from the wrong offset; uMecari's previous-pin `09bec65` windows-x64 DLL gave prons_pitch 354/359 identical to the golden data ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)). Itanium-ABI targets were not affected. ✅ Verified on `b481dc9`: windows-x64 391/391 ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), windows-arm64 359/359 ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). |

### Still requested

| # | Need | Status at `b481dc9` |
|---|---|---|
| 11 | Language-neutral release archives + `SHA256SUMS.txt` (§1) | **Missing**: `release.yml` publishes wheels (+ `SHA256SUMS.txt` for them) only |
| 12 | iOS static xcframework | **Missing** in pymecari; uMecari overlay `native/mobile/` |
| 13 | Android arm64-v8a `.so`, 16 KB pages | **Missing** in pymecari; uMecari overlay `native/mobile/` (the Bionic fix is in pymecari's `patches/0004` since `b481dc9`; no staged mobile patch remains) |
| 14 | WebGL (wasm) build of the C ABI | **Missing** in pymecari; uMecari builds a static wasm32 archive itself (`native/webgl/`, Emscripten 3.1.38 and 4.0.19, staged clang < 18 patch, `-DUCaseMap=UMecariUCaseMap` to avoid a clash with Unity's ICU; the 3.1.38 archive runs in Unity 6000.0.87f1 / 6000.3.19f1 WebGL players in headless Chrome; see [WEBGL.md](WEBGL.md)) |
| 15 | `pymecari_native_version` filled in `mecari_build_info` | **Done** in `b481dc9`: filled outside wheels too; uMecari's local macOS arm64 build and every label of the CI Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) report `0.1.dev1+gb481dc9` (earlier pins: `0.0.0+unknown`) |
| 16 | Capability flags in `info_json` | **Missing** |
| 17 | Golden JSON for the 391-sentence corpus as a release asset | **Missing** as a release asset. pymecari's repository has `mcorpus` golden output in `tests/data/golden` (4 models × 391); uMecari keeps its own JSON golden data (`tests/golden/`, 4 × 391) and checks it in CI with `scripts/compat/check_golden.py` (✅ 391/391 on every label on `b481dc9`, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) |

## 1. Release artifacts (language-neutral)

**R1.1** Publish the natives as **GitHub Release assets** next to the wheels, on the same tag:

- one archive per target, named `mecari_capi-<version>-<target>.<zip|tar.gz>`;
- plus `mecari_capi-<version>-include.zip`, holding the header.

The wheels already contain these libraries, but uMecari must not depend on unpacking Python wheels.

| Target id | Contents | Notes |
|---|---|---|
| `macos-universal` | `libmecari_capi.dylib` (arm64 + x86_64, `lipo`) | Ad-hoc signed at minimum (re-sign after `lipo`/`strip`); Developer ID + notarization preferred. The wheels build per-arch, so add the `lipo` step. |
| `linux-x86_64` | `libmecari_capi.so` | manylinux_2_28, built **with** `pymecari_static_cxx` |
| `linux-aarch64` | `libmecari_capi.so` | Not needed by Unity (no Linux arm64 Editor or Player); fine for Python |
| `windows-x64` | `mecari_capi.dll` (+ `.pdb` in a separate symbols archive) | `.def` exports and `/MT` are in place since `09bec65`; the evaluation-order fix since `b481dc9` |
| `windows-arm64` | `mecari_capi.dll` | Unity 6 supports a Windows Arm64 Editor and Player. uMecari passes `--extra-config windows_arm64` (opt-in label); please ship it if it builds. |
| `android-arm64-v8a` | `libmecari_capi.so` | R3 (16 KB) |
| `ios-xcframework` | `mecari_capi.xcframework`: static `.a` slices for ios-arm64 and ios-arm64-simulator (x86_64 simulator optional) | Static; called via `DllImport("__Internal")` |
| `wasm32-emscripten` | see R1.2 | |

**R1.2 WebGL.** Two artifacts, in priority order:

1. A **standalone wasm module** of the C ABI, built with upstream's emsdk (7.0.5 at 8c688b8). Requirements:
   - `-sMODULARIZE=1 -sEXPORT_NAME=loadMecariCapi`;
   - single-threaded wasm32 with `ALLOW_MEMORY_GROWTH`;
   - `EXPORTED_FUNCTIONS` = all `mecari_*` plus `_malloc` and `_free`;
   - `EXPORTED_RUNTIME_METHODS` = `HEAPU8, UTF8ToString, stringToUTF8, lengthBytesUTF8`;
   - no embind.

   Files: `mecari_capi.wasm` and `mecari_capi.js`. uMecari loads it next to Unity's wasm and bridges to it from a `.jslib`.
2. *(Experimental)* A **static archive** `libmecari_capi.a` built with **Emscripten 3.1.38**, compiled with `-fno-exceptions` and single-threaded. Only if it builds without invasive patches. (Unity 6000.0.87f1 and 6000.3.19f1 actually bundle Emscripten 3.1.39-git, upstream `a2ee372` with a clang 17 Unity fork; an archive built with upstream 3.1.38 links and runs with both.)

**R1.3** Publish **`SHA256SUMS.txt`** covering every native archive, in the same format as the upstream model release (`<sha256>  <file>`). `release.yml` currently writes it for wheels only. Extending `scripts/ci/check_dist.py --write-sha256sums` to the native archives would be enough.

**R1.4** Keep each archive under **50 MiB**. uMecari commits these binaries into its UPM package; GitHub warns at 50 MiB and blocks at 100 MiB.

## 2. ABI and JSON

| Item | Need | Status |
|---|---|---|
| `mecari_capi_abi_version()` / `MECARI_CAPI_ABI_VERSION` | Stay `1` for additive changes; bump only on breaking changes. uMecari refuses a mismatched version. | **Done** |
| `mecari_build_info()` JSON | Keep `abi_version`, `pymecari_native_version`, `upstream_commit`, `compiler`. `pymecari_native_version` is filled outside the wheel build since `b481dc9`. Please add `target` (e.g. `ios-arm64`) and `icu_version`. | **Partial** (`native/src/build_info.h`) |
| `semiotic_type` | String class name or `null` | **Done** |
| `analyze_corpus` | Same output as the CLI on every target, including wasm | **Done** on desktop; other targets untested |
| `mecari_engine_info_json` capabilities | Add e.g. `{"semiotic_type":true,"analyze_corpus":true}` so bindings can feature-detect across versions | **Missing** |
| Unknown-field tolerance | JSON stays additive within v1 | Contract |
| Model input | Memory buffers (xz or raw FlatBuffer) plus a decompression limit | **Done** |
| Thread safety | Concurrent `const` calls on one engine. Please add a CI test: N threads × M sentences, compared with single-thread output. | Contract; Python `analyze_batch` exercises it, but there is no dedicated native test (UNVERIFIED) |
| No stdout/stderr, no abort, no exceptions across the ABI | Required, because a Unity player dies on `abort()`. Test with invalid UTF-8, truncated or garbage models, and a zero-length model. | Contract; coverage in `capi_test.cc` UNVERIFIED |
| Batch C API | Not required (uMecari batches in C#) | n/a |

## 3. Symbols, runtime and linking

| Item | Need | Status |
|---|---|---|
| Exported symbols | Exactly the 12 `mecari_*` functions. Make the CI check strict: `nm -D --defined-only` / `dyld_info -exports` / `dumpbin /exports`. | Config **done** (`native/BUILD`, incl. the Windows `.def`); `check_native_deps.py` warns, errors only with `--strict-exports` |
| Windows visibility | clang-cl gets no `-fvisibility=hidden`; the `.def` file pins the export table. Confirm with `dumpbin`. | Config **done**; UNVERIFIED by uMecari |
| Static C++ runtime, Linux | `-static-libstdc++ -static-libgcc` **on by default** for release builds | **Partial** (opt-in `--config=pymecari_static_cxx`) |
| C++ runtime, macOS / iOS | System libc++ (dynamic on macOS, linked by Xcode on iOS) | OK |
| C++ runtime, Android | `libc++_static`, so no `libc++_shared.so` dependency | **Missing** (no target) |
| C++ runtime, Windows | `/MT` (static CRT) | **Done** in config (`static_link_msvcrt`); UNVERIFIED by uMecari |
| Dependencies | System libraries only, no ICU shared library or data file | ICU embedded: **done** |
| ICU symbol names | Keep ICU's versioned renaming (`*_78`); never export ICU symbols. Matters for iOS `libicucore` and Android's system ICU. | UNVERIFIED for static iOS/Android |
| Allocator | Do not replace malloc (only tcmalloc `malloc_extension` is pulled in) | OK at 8c688b8 |
| Android page size | `-Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384`; check `llvm-objdump -p … \| grep LOAD` → `align 2**14`. Google Play enforcement for app updates starts **2027-02-01**. | **Missing** in pymecari (uMecari overlay) |
| macOS install name | `@rpath/libmecari_capi.dylib` | **Done** |

## 4. Minimum platform versions

These match the Unity 6.0 floors; raising them drops Unity users.

| Target | Minimum | Status |
|---|---|---|
| macOS | **11.0** | **Done** (`MACOSX_DEPLOYMENT_TARGET=11.0` in `build-wheels.yml`; uMecari's local macOS builds report minos 11.0) |
| Linux | glibc **2.28** (manylinux_2_28); Unity's floor is Ubuntu 22.04 / glibc 2.35 | **Done** (uMecari's local linux-aarch64 build on the previous pin, and the CI-built linux-x86_64 / linux-aarch64 libraries on `09bec65` and on the current pin `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), need at most `GLIBC_2.27`, `GLIBCXX_3.4.21`) |
| Windows | Windows 10 x64; Windows 11 for Arm64 | UNVERIFIED (DLLs built and smoke-tested only on GitHub's `windows-2025` and `windows-11-arm` runners; the minimum Windows version was not checked) |
| Android | API **24** (what `native/mobile/build_mobile.sh` targets; Unity 6000.0 allows 23, so uMecari requires Player minSdk ≥ 24) | Missing in pymecari |
| iOS | **13.0** (Unity 6000.0 minimum) | Missing in pymecari (uMecari overlay defaults to 13.0) |
| WebGL | wasm32, no threads, no SIMD requirement | Missing |

## 5. Versioning

- **R5.1** Native archives share the pymecari SemVer tag (`vX.Y.Z`). The ABI version is independent and reported by `mecari_capi_abi_version()`. This matches `docs/RELEASING.md`.
- **R5.2** Release notes state the upstream Mecari commit and the model release tested (currently `8c688b8` / `models-20261212`).
- **R5.3** Pre-releases (`vX.Y.Z-rc.N`) carry the same native archives, so uMecari can test before a stable tag.

## 6. Testing that uMecari relies on

- **T1** Run `capi_test` on every artifact target. On iOS and Android, at least link it into a test binary, or run it in a simulator or emulator.
- **T2** Compare `tests/data/test_sentences.tsv` (391 sentences at `b481dc9`) against the official CLI on Linux; `compatibility.yml` exists. Please publish the resulting **golden JSON** as a release asset (`mecari_capi-<version>-golden.zip`), so that uMecari can check parity inside Unity without the CLI.
- **T3** Symbol-export and 16 KB alignment checks (§3).

## 7. Known blockers

**Windows x64 / ARM64.** The earlier clang-cl blocker in gloop (`pthread.h`, `sys/resource.h`, `sys/time.h`) is addressed by the Windows patches, `.def` exports and `/MT` that pymecari added before `09bec65`. ✅ uMecari's Native Build CI built both DLLs on `09bec65` and checked them with `dumpbin` (exactly the 12 exports; dependents KERNEL32, ADVAPI32 (x64 only), dbghelp) and a real-model smoke test ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)). **Their output was not correct, though:** the golden comparison in the Verify job of the `09bec65` windows-x64 DLL gave prons_pitch 354/359 identical ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549); e.g. `今朝の気温は-5度まで下がった。` read `のごど` instead of `まいなすごど`, `03-1234-5678` lost its `sil-s` pauses, `™` read `とれーどまーく` instead of `とーろくしょーひょー`, `東京―大阪` gave `∅`), caused by subako_nlp's `EntryDecoder` depending on argument evaluation order under clang-cl. pymecari `b481dc9` fixes it (`patches/0005`, item 18). ✅ On `b481dc9` the windows-x64 DLL (clang-cl 22.1.3, static CRT, 4,761,088 B) is byte-identical to the golden data for 391/391 sentences ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), and the windows-arm64 DLL (4,412,928 B) for 359/359 on the corpus of that commit ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). Windows x64 later ran in the [local Editor and Players](VALIDATION.md) with the preview DLL. Local native builds and ARM64 Unity remain unverified.

**iOS / Android / WebGL.** pymecari has no target or job for them. uMecari builds them with its own overlays (`native/mobile/`, `native/webgl/`), one staged WebGL patch and one WebGL compile flag (UPSTREAM_PROPOSALS.md); the Android Bionic patch is no longer staged since pymecari `b481dc9` ships it (`patches/0004`). Upstreaming the targets, together with those portability patches, is the main request in this document.
