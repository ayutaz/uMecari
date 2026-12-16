# Building uMecari from source

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

This page explains how to build the native library (`mecari_capi`), install it into the UPM
package, and run the .NET and Unity tests. Most users do not need it: release packages contain
prebuilt binaries (see [DISTRIBUTION.md](DISTRIBUTION.md)). You need it when you install from
`main` / `develop`, which do **not** contain binaries.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

uMecari does **not** carry its own C++ inference code. The native library is built from
[pymecari](https://github.com/ayutaz/pymecari)'s C ABI implementation at a pinned commit, i.e. the
same binary and ABI as pymecari's Python wheels; pymecari in turn pins the official
[google/mecari](https://github.com/google/mecari) source.

Related: [ARCHITECTURE.md](ARCHITECTURE.md) (native layer, export lists),
[NATIVE_REQUIREMENTS.md](NATIVE_REQUIREMENTS.md), [CI_SETUP.md](CI_SETUP.md),
[MODELS.md](MODELS.md), [TROUBLESHOOTING.md](TROUBLESHOOTING.md).

---

## 1. Platform status

| Label | Library | Native build | Smoke test with real model | Notes |
|---|---|---|---|---|
| `macos-arm64` | `libmecari_capi.dylib` | ✅ local; ✅ CI | ✅ local; ✅ CI | Pin `b481dc9`, local: 5,208,552 bytes, exactly 12 exports; golden data for 4 models × 391 sentences generated with it. CI ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 5,177,128 bytes, 12 exports, smoke OK, `prons_pitch` output byte-identical to `tests/golden` (391/391). Previous pin `09bec65`: minimum macOS 11.0. |
| `macos-x86_64` | `libmecari_capi.dylib` | ✅ local; ✅ CI | ✅ local (Rosetta); ✅ CI | Pin `b481dc9`, local: 5,414,288 bytes, built on the arm64 host; under Rosetta its output is byte-identical to `tests/golden` (4 models × 391). CI ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 5,399,384 bytes, 12 exports, smoke OK, golden 391/391. |
| `macos-universal` | `libmecari_capi.dylib` | ✅ local (`lipo`); ✅ CI | ✅ local; ✅ CI | Pin `b481dc9`, local: 10,631,656 bytes; arm64 + x86_64 slices combined with `lipo -create` and installed into `Runtime/Plugins/macOS` (section 6); arm64 slice byte-identical to `tests/golden` (4 models × 391). CI `macos-universal` job ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 10,600,232 bytes, smoke OK, golden 391/391 (arm64 slice). |
| `linux-x86_64` | `libmecari_capi.so` | ✅ CI | ✅ CI | manylinux_2_28 container (glibc 2.28 baseline), pin `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 5,818,824 bytes, highest required `GLIBC_2.27`, `GLIBCXX_3.4.21`, exactly the 12 `mecari_*` exports (no `__start_pb_defaults` / `__stop_pb_defaults` any more; strict check, section 3.1), golden 391/391. Not built locally. |
| `linux-aarch64` | `libmecari_capi.so` | ✅ CI; ✅ local (Docker, **older pin** `e574794`) | ✅ CI; ✅ local (Docker, `e574794`) | CI, pin `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), manylinux_2_28): 5,991,768 bytes, highest required `GLIBC_2.27`, `GLIBCXX_3.4.21`, exactly the 12 `mecari_*` exports, golden 391/391. Earlier local build in a `manylinux_2_28_aarch64` container on the Mac (section 3.1, pin `e574794`): 5,990,992 bytes, `CXXABI_1.3.11`; the official CLI built too. No Unity plugin folder for it. |
| `windows-x64` | `mecari_capi.dll` | ✅ CI | ✅ CI | clang-cl 22.1.3, static CRT `/MT`, pin `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): 4,761,088 bytes, exactly 12 exports, dependency check OK, output byte-identical to `tests/golden` (391/391; the evaluation-order bug of the previous pin is fixed, section 3.2). Previous pin `09bec65`: dependencies `KERNEL32`, `ADVAPI32`, `dbghelp`. Not built locally. |
| `windows-arm64` | `mecari_capi.dll` | ✅ CI (opt-in) | ✅ CI (opt-in) | `--extra-config windows_arm64`; in `native-build.yml` only when requested by name (runner `windows-11-arm`), not part of `all`. Pin `b481dc9`, [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942) (commit `6502d36`): 4,412,928 bytes, exactly 12 exports, smoke OK, golden 359/359 (the corpus had 359 sentences at that commit, including the `-5度` sentence that failed on the previous pin). Previous pin `09bec65`: dependencies `KERNEL32`, `dbghelp`. Not built locally. |
| Android `arm64-v8a` | `libmecari_capi.so` | ✅ CI (pin `b481dc9`); ✅ local (previous pin `09bec65`) | ✅ local (Unity IL2CPP player on the emulator, `b481dc9`; C smoke on the emulator, `09bec65`) | Pin `b481dc9`: built by GitHub Actions *Native Mobile* ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)) — the first build **without** the removed `0200` staging patch; ELF checks and every `LOAD` segment ≥ 16 KB aligned (static checks only; no emulator run in CI). Previous pin `09bec65`, local: 4,117,216 bytes (stripped), NDK 28.2, API 24, 12 exports, `NEEDED` = `liblog` / `libc` / `libm` / `libdl`. Unity IL2CPP player (6000.3.19f1) ✅ on an arm64 emulator (API 36, 4 KB pages) on `b481dc9` with the `.so` of the `v0.1.0-preview.1` release ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) (3,974,112 bytes). 🚧 Not rebuilt locally and no C smoke on the emulator on `b481dc9`; no 16 KB-page device, no physical device. Section 3.3 and [MOBILE.md](MOBILE.md). <!-- TODO(verify): local Android rebuild + emulator C smoke on b481dc9; 16 KB-page device; physical-device run --> |
| iOS | static library (`__Internal`) | ✅ CI (pin `b481dc9`); ✅ local (previous pin `09bec65`) | ✅ CI (Simulator, `b481dc9`); ✅ local (Unity IL2CPP player in the Simulator, `b481dc9`; C smoke, `09bec65`) | Pin `b481dc9`: device + simulator libraries built by GitHub Actions *Native Mobile* ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)); `capi_smoke` in the iOS Simulator with the real model: `engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`. Previous pin `09bec65`, local: device `.a` 19,691,136 bytes, simulator `.a` 19,721,768 bytes, plus an xcframework. Unity IL2CPP player (6000.3.19f1) ✅ in the iOS Simulator (iPhone 17 Pro, iOS 26.0) on `b481dc9` with the `ios-simulator-arm64` `.a` of the `v0.1.0-preview.1` release ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) (19,527,728 bytes). 🚧 Not rebuilt locally on `b481dc9`; no device run. Section 3.3 and [MOBILE.md](MOBILE.md). <!-- TODO(verify): local iOS rebuild on b481dc9; device run --> |
| WebGL | `libmecari_capi_webgl.a` (wasm32 static archive) | ✅ local (pin `b481dc9`, Emscripten 3.1.38: 19,217,190 bytes; previous pin `09bec65`: 3.1.38 19,214,148 bytes, 4.0.19 19,392,198 bytes); ✅ CI (pin `b481dc9`, 3.1.38 and 4.0.19) | ✅ local (node and Unity WebGL players in headless Chrome 159, `b481dc9`); ✅ CI (node, `b481dc9`) | Static archive linked into the Unity player (`native/webgl/`, `MecariWebGLBackend`). A node smoke test is byte-identical to the native library (16/16: 4 models × 4 sentences). The 3.1.38 archive is linked into Unity 6000.0.87f1 and 6000.3.19f1 WebGL builds that ran real inference in headless Chrome 159 on macOS (local server); the 4.0.19 archive has not been linked by Unity (6000.5+ not run). On `b481dc9`, GitHub Actions *Native WebGL* ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) built the 3.1.38 and 4.0.19 archives, ran the node smoke test and the `UCaseMap` symbol check (`UMecariUCaseMap`). Section 3.4 and [WEBGL.md](WEBGL.md). <!-- TODO(verify): local em4 node 16/16 compare on b481dc9; Unity 6000.5+ (em4) WebGL build; other browsers --> |

Local results above: 2026-12-15, macOS 26.2, Apple M4 Max. On the current pin, pymecari `b481dc9`
(google/mecari `8c688b8`), `macos-arm64`, `macos-x86_64` (smoke under Rosetta), `macos-universal`
and the WebGL Emscripten 3.1.38 archive were rebuilt locally (node smoke:
`今朝の気温は-5度まで下がった。` → `けさのきおんわまいなすごどまでさがった`); `scripts/compat/check_golden.py`
gave output identical to `tests/golden` for all 4 models × 391 sentences on arm64, the universal
arm64 slice and x86_64 under Rosetta. CI sizes differ slightly from the local ones.

CI results on `b481dc9`: GitHub Actions *Native Build* on GitHub-hosted runners, 2026-12-15, commit
`ff728ea`, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185): every default label (linux-x86_64, linux-aarch64, windows-x64, macos-arm64,
macos-x86_64) and `macos-universal` built and verified — exactly the 12 `mecari_*` exports (Linux
with no extra export, strict check), dependency check, real-model ctypes smoke
(`scripts/compat/smoke.py`) and `scripts/compat/check_golden.py` (`prons_pitch` output
byte-identical to `tests/golden`, 391/391 on every label). Every library reports
`pymecari_native_version` `0.1.dev1+gb481dc9` in `build_info`. The opt-in windows-arm64 ran in
[run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942) (commit `6502d36`,
same pin, 359-sentence corpus then): golden 359/359. Android and iOS: *Native Mobile*
([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)); WebGL: *Native WebGL* ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)).
`linux-x86_64`, `windows-x64` and `windows-arm64` have not been built locally. These are library
builds and C-level smoke / golden checks only: no Unity Editor or player has run on Windows or
Linux (🚧). <!-- TODO(verify): Unity Editor / players on Windows and Linux -->
On 2026-12-16 the Unity players were re-run on `b481dc9` with the libraries of the `v0.1.0-preview.1` release ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)) (macOS
Mono on 6000.0.87f1 / 6000.3.19f1, iOS Simulator and Android emulator IL2CPP on 6000.3.19f1) and with
the local 3.1.38 archive (WebGL in headless Chrome on both editors); see
[RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md). 🚧 Not repeated on `b481dc9`: local iOS / Android
rebuilds and the local 4.0.19 archive (node 16/16 compare).
<!-- TODO(verify): local iOS / Android rebuilds and local em4 node 16/16 compare on b481dc9. -->

The official Mecari CLI (`//mecari:mecari_analyze_main`) does **not** build on macOS (its
`gloop` fiber library). It builds on Linux: locally in the `manylinux_2_28_aarch64` Docker
container (section 3.1) and in CI in the `manylinux_2_28_x86_64` container of
`.github/workflows/compatibility.yml`, where it is only needed for the CLI comparison.

---

## 2. Prerequisites

All platforms:

- **Bazelisk** on `PATH` (as `bazelisk` or `bazel`, or set `BAZEL`). `scripts/build_native.sh`
  exports `USE_BAZEL_VERSION=9.x` unless you set it yourself. CI installs bazelisk `v1.31.0`.
- **Python 3** (`python3`, or set `PYTHON`) — pymecari's `scripts/build_native.py` drives the build.
- **git**, **bash**, and `shasum` or `sha256sum`.
- Network access for the first build (pymecari, the google/mecari submodule and Bazel
  dependencies are fetched).
- Disk space for the Bazel output base and cache (several GB).
  <!-- TODO(verify): measured disk usage and cold build time per platform -->

Per OS:

| OS | Compiler | Notes |
|---|---|---|
| macOS | Xcode Command Line Tools (Apple clang) | CI uses `macos-15` (arm64) and `macos-15-intel` (x86_64). |
| Linux | clang + a gcc-toolset libstdc++ (C++20) | Build inside a `quay.io/pypa/manylinux_2_28_<arch>` container (CI pins the same image digests as pymecari). pymecari's `scripts/ci/setup_toolchain.sh` installs clang and the newest gcc-toolset with `dnf`; call it with `CC_OVERRIDE=/usr/bin/clang CXX_OVERRIDE=/usr/bin/clang++` (absolute path, see section 3.1). Runners: `ubuntu-24.04` (x86_64), `ubuntu-24.04-arm` (aarch64). |
| Windows | clang-cl (Visual Studio's bundled LLVM) | Run the script from Git Bash / MSYS2 (section 3.2). CI (`windows-2025`, and `windows-11-arm` for the opt-in arm64 label) runs pymecari's `setup_toolchain.sh`, which points `BAZEL_LLVM` at Visual Studio's clang-cl, and uses a short output root (`startup --output_user_root=C:/_bzl`) to avoid long-path problems. |

---

## 3. Build the native library

```bash
bash scripts/build_native.sh macos-arm64
```

Labels: `macos-arm64`, `macos-x86_64`, `linux-x86_64`, `linux-aarch64`, `windows-x64`,
`windows-arm64`. Extra arguments are passed to Bazel (as `--bazel-arg=...` of pymecari's script).

What the script does:

1. Reads the pin in `native/upstream/PYMECARI`: `repo=https://github.com/ayutaz/pymecari.git`,
   `commit=b481dc94e5ef91835de8b8875db15a5dc9c5ccbb`, and the google/mecari commit pymecari pins,
   `upstream_commit=8c688b865ea15adec1c7d8a7454d5dee6aa8ea95`.
2. Shallow-fetches that pymecari commit into `build/pymecari` (only when the checkout is not
   already at it) and initializes its `third_party/mecari` submodule. The build stops if the
   submodule is not at `upstream_commit`.
3. Runs pymecari's `scripts/build_native.py` with `--out-dir build/native/<label>` and the
   workspace `build/pymecari-ws`. Per label it adds:
   - `macos-arm64` / `macos-x86_64`: `--macos-min 11.0` and
     `--bazel-arg=--platforms=@@apple_support+//platforms:macos_arm64` (or `macos_x86_64`),
   - `linux-*`: `--extra-config pymecari_static_cxx`,
   - `windows-arm64`: `--extra-config windows_arm64`,
   - `UMECARI_BUILD_CLI=1`: `--with-cli`.
   Patches to the upstream source, export lists and ICU embedding are pymecari's
   (see the pymecari repository at the pinned commit). The desktop build applies no uMecari
   patch; staged patches exist only for the mobile and WebGL overlays (section 3.5).
4. Writes to `build/native/<label>/`:
   - the library (`libmecari_capi.dylib` / `libmecari_capi.so` / `mecari_capi.dll`),
   - `SHA256SUMS` (hash of the library),
   - `build_info.json` (platform, library, ABI version, `native_source: "pymecari"`, pymecari repo
     and commit, upstream commit, uMecari commit, Bazel version, compiler, build time, SHA256).

There is no `capi_smoke` executable any more; the smoke test uses ctypes (section 5).

Environment variables:

| Variable | Effect |
|---|---|
| `BAZEL` | Bazel binary to use (default: `bazelisk`, else `bazel`). |
| `USE_BAZEL_VERSION` | Bazel version for bazelisk (default `9.x`). |
| `PYTHON` | Python interpreter that runs pymecari's `build_native.py` (default `python3`). |
| `UMECARI_BUILD_CLI=1` | Also builds the official CLI `//mecari:mecari_analyze_main` (`--with-cli`). Does not build on macOS. |
| `UMECARI_BAZEL_DISK_CACHE` | Passed as `--bazel-arg=--disk_cache=<dir>`. |

To move to a newer pymecari (or upstream) version, change `native/upstream/PYMECARI` deliberately
in its own commit, rebuild every platform, run the smoke tests, regenerate the golden data
(section 7) and check that staged patches still apply (section 3.5).

### Current pin and why it moved

The pin is pymecari `b481dc9` (google/mecari `8c688b8`, unchanged). It replaced `09bec65` on
2026-12-15; the C ABI header is identical between the two (ABI v1, 12 exports). The pymecari
commits in between carry uMecari's proposals (`docs/design/UPSTREAM_PROPOSALS.md`):

- **Android:** the gloop / Bionic `bswap_*` fix (pymecari `patches/0004-gloop-android-bionic.patch`),
  so uMecari's staged `native/mobile/patches/0200-android-gloop-bionic.patch` was removed.
- **Build info:** `pymecari_native_version` is filled outside wheels too (the local macOS arm64
  library reports `0.1.dev1+gb481dc9`; earlier pins reported `0.0.0+unknown`).
- **Phonemes:** the unknown-accent and kana fixes; see [PHONEMES.md](PHONEMES.md).
- **Linux:** links with `-Wl,-z,start-stop-visibility=hidden`, so `__start_pb_defaults` /
  `__stop_pb_defaults` are no longer exported (section 3.1).
- **Windows:** subako_nlp's `EntryDecoder` evaluation-order fix (pymecari `patches/0005`; section 3.2).

After this bump: macOS arm64, x86_64 (Rosetta) and universal rebuilt locally (12 exports, smoke OK,
output byte-identical to `tests/golden/` for 4 models × 391; the arm64 library's `mcorpus` output is
byte-identical to pymecari's `tests/data/golden`), golden corpus synced to 391 sentences (section 7),
WebGL Emscripten 3.1.38 archive rebuilt; Unity 6000.0.87f1 and 6000.3.19f1 Editor tests green with the
`b481dc9` macos-arm64 library (section 9). ✅ GitHub Actions on `b481dc9`: *Native Build* on every
label with the golden check ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185); windows-arm64 in
[run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)), *Native Mobile*
([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362), first build without `0200`), *Native WebGL* ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)),
*Compatibility* and *.NET Tests* (sections 7 and 8). 🚧 Not yet repeated on `b481dc9`: local iOS /
Android rebuilds, the local 4.0.19 archive and the Unity players.

The previous pin `09bec65` had replaced `e574794` (C ABI header identical) and brought:

- **Windows:** the DLL export table is pinned with a `.def` file (`native/mecari_capi.def`,
  `windows_export_all_symbols` disabled) and the MSVC runtime is linked statically (`/MT`, via
  `build:windows --features=static_link_msvcrt` in `native/pymecari.bazelrc`), plus Windows
  portability patches.
- **manylinux:** CI calls clang by absolute path, which fixes Bazel's builtin-include mismatch
  (section 3.1).
- **Official CLI on old kernel headers:** a gloop source patch so that the CLI
  (`io-priority.cc`) builds against the 4.18 kernel headers of manylinux_2_28.

After that bump (to `09bec65`): macOS arm64 / x86_64 rebuilt with identical results, golden data
byte-identical (4 × 359), iOS and Android rebuilt and smoke-tested in the Simulator / emulator, and
the then-staged Android patch rebased onto the new pymecari context.

### 3.1 Linux in Docker (manylinux_2_28)

The distributable Linux library is built inside the manylinux_2_28 image, the same recipe as
`.github/actions/build-native/action.yml` (which mirrors pymecari's CI). From the repository root:

```bash
docker run --rm -it -v "$PWD":/src -w /src quay.io/pypa/manylinux_2_28_aarch64 bash   # or _x86_64
# inside the container:
export PATH=/opt/python/cp312-cp312/bin:$PATH
command -v git >/dev/null || dnf install -y -q git
git config --global --add safe.directory '*'
# fetch pymecari at the pin (build_native.sh reuses this checkout)
commit="$(sed -n 's/^commit=//p' native/upstream/PYMECARI)"
git init -q build/pymecari && git -C build/pymecari fetch -q --depth 1 https://github.com/ayutaz/pymecari.git "$commit" \
  && git -C build/pymecari -c advice.detachedHead=false checkout -q FETCH_HEAD
CC_OVERRIDE=/usr/bin/clang CXX_OVERRIDE=/usr/bin/clang++ bash build/pymecari/scripts/ci/setup_toolchain.sh
python3 build/pymecari/scripts/ci/install_bazelisk.py --dest /usr/local/bin
bash scripts/build_native.sh linux-aarch64        # adds --extra-config pymecari_static_cxx
bash scripts/smoke_native.sh build/native/linux-aarch64 build/models/mecari_prons_pitch.bin.xz
```

- `CC` must be the **absolute** `/usr/bin/clang`. Bazel runs actions with `/bin` first on `PATH`;
  a `PATH`-resolved clang then reports its resource directory as `/lib/clang/<N>` and fails Bazel's
  absolute-include check against the `/usr/lib/clang/<N>` that `cc_configure` recorded. clang
  selects the newest gcc-toolset libstdc++ by itself; the CI action fails if it does not.
- `linux-*` labels build with `--config pymecari_static_cxx` (static libstdc++ / libgcc).
- `UMECARI_BUILD_CLI=1` also builds the official CLI.

Verified locally (2026-12-15, Docker `manylinux_2_28_aarch64` container on the macOS arm64 host,
clang 22.1.8 + gcc-toolset-15 libstdc++, **previous pin `e574794`**): `libmecari_capi.so`
5,990,992 bytes, highest `GLIBC_2.27`, `GLIBCXX_3.4.21`, `CXXABI_1.3.11`, 12 `mecari_*` exports,
smoke test OK; the official CLI built as well. `linux-x86_64` has not been built locally.
On the previous pin `09bec65` both Linux labels were built and verified by GitHub Actions *Native Build*
([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)): linux-x86_64 5,818,264 bytes and linux-aarch64 5,990,992 bytes, both at most `GLIBC_2.27`
and `GLIBCXX_3.4.21`, real-model smoke OK. Both also exported `__start_pb_defaults` /
`__stop_pb_defaults`, section symbols that lld synthesizes for protobuf's `pb_defaults` section
outside the version script, which the export checks then tolerated with a warning. pymecari
`b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`, so the checks now require exactly the
12 `mecari_*` exports (see `docs/design/UPSTREAM_PROPOSALS.md`). ✅ On `b481dc9` both Linux labels
were built and verified by GitHub Actions *Native Build* ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`):
linux-x86_64 5,818,824 bytes and linux-aarch64 5,991,768 bytes, both at most `GLIBC_2.27` and
`GLIBCXX_3.4.21`, exactly the 12 `mecari_*` exports with the strict check (no `pb_defaults` symbols),
real-model smoke OK, `prons_pitch` output byte-identical to `tests/golden` (391/391).
<!-- TODO(verify): the exact local Docker command lines above were reconstructed from the CI action; re-run them verbatim -->

### 3.2 Windows

- Run `bash scripts/build_native.sh windows-x64` (or `windows-arm64`) from **Git Bash** / MSYS2.
  The script sets `MSYS_NO_PATHCONV=1` / `MSYS2_ARG_CONV_EXCL='*'` and converts paths with
  `cygpath`.
- Bazelisk: under Git Bash, `command -v bazelisk` returns an MSYS path to npm's shell shim that
  Python cannot start. The script therefore leaves `BAZEL` unset and lets pymecari's
  `build_native.py` resolve `bazelisk.CMD` / `.exe` itself; if you set `BAZEL`, it is converted to
  a Windows path.
- clang-cl must be available (`BAZEL_LLVM` pointing at Visual Studio's LLVM); pymecari's
  `scripts/ci/setup_toolchain.sh` does this in CI.
- `windows-arm64` adds `--extra-config windows_arm64` and is opt-in in CI.
- The DLL exports exactly the 12 functions (`.def`) and links the static MSVC runtime (`/MT`),
  both from pymecari at the current pin.

Neither Windows label has been built locally. ✅ Both were built and verified by GitHub Actions
*Native Build* on pin `09bec65` (2026-12-15): windows-x64 ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)) `mecari_capi.dll` 4,760,576 bytes,
dependencies `KERNEL32`, `ADVAPI32`, `dbghelp`; windows-arm64 ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593), `windows-11-arm`) 4,412,416
bytes, dependencies `KERNEL32`, `dbghelp`. Both export exactly the 12 functions (`dumpbin`) and
passed the real-model smoke test. Those previous-pin DLLs did **not** give correct output, though:
subako_nlp's `EntryDecoder` relied on function-argument evaluation order, and with clang-cl (MSVC
ABI, right-to-left evaluation) secondary dictionary entries were decoded from the wrong offset.
The golden comparison of windows-x64 ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549))
found prons_pitch 354/359 identical (e.g. `今朝の気温は-5度まで下がった。`: golden `まいなすごど`,
DLL `のごど`). Linux, macOS, Android, iOS and WebGL (Itanium ABI) are not affected. pymecari
`b481dc9` fixes it (`patches/0005`). ✅ On `b481dc9`, GitHub Actions *Native Build* built windows-x64
with clang-cl 22.1.3 and the static CRT ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`): `mecari_capi.dll`
4,761,088 bytes, exactly 12 exports, smoke OK, output byte-identical to `tests/golden` (391/391);
windows-arm64 ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit
`6502d36`, same pin): 4,412,928 bytes, 12 exports, smoke OK, golden 359/359 (the corpus had 359
sentences at that commit, including `今朝の気温は-5度まで下がった。`).
No Unity Editor or player has run on Windows yet (🚧).
<!-- TODO(verify): local Windows build (Git Bash); Unity Editor / player on Windows -->

### 3.3 iOS and Android

```bash
bash native/mobile/build_mobile.sh ios              # ios-arm64 + ios-simulator-arm64 + MecariCapi.xcframework
bash native/mobile/build_mobile.sh android-arm64    # needs ANDROID_NDK_HOME (NDK r27+)
bash native/mobile/smoke_ios_sim.sh build/models/mecari_prons_pitch.bin.xz
bash native/mobile/verify_android.sh build/native/android-arm64 --adb build/models/mecari_prons_pitch.bin.xz
```

`build_mobile.sh` runs pymecari's own `prepare_workspace()` at the pin, then overlays
`native/mobile/BUILD.bazel` (`//umecari_mobile`), `native/mobile/module_android.bazel` (NDK
toolchain) and any staged patches in `native/mobile/patches/` (none at pin `b481dc9`; the Android
Bionic fix now comes from pymecari's `patches/0004`). iOS deployment target defaults to
13.0 (`UMECARI_IOS_MIN`). ✅ On `b481dc9`, GitHub Actions *Native Mobile* ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)) built both
platforms without the removed `0200` patch: Android arm64-v8a `.so` passed the ELF checks with every
`LOAD` segment ≥ 16 KB aligned (static checks only; no emulator in CI); iOS device + simulator
libraries built and `capi_smoke` ran in the iOS Simulator with the real model (`engine_create`
5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`). The Unity IL2CPP players (iOS Simulator, Android
emulator) ran on `b481dc9` with the `v0.1.0-preview.1` release libraries (2026-12-16). 🚧 Not rebuilt
locally on `b481dc9` (no local C smoke in the emulator / Simulator). <!-- TODO(verify): local build_mobile.sh, smoke_ios_sim.sh, verify_android.sh --adb on b481dc9 -->
Local results on the **previous pin** `09bec65`
(2026-12-15, macOS host): iOS device `.a`
19,691,136 bytes, simulator `.a` 19,721,768 bytes, xcframework, iOS Simulator C smoke test OK;
Android `.so` 4,117,216 bytes (stripped, NDK 28.2, API 24), 16 KB `LOAD` alignment, 12 exports,
emulator smoke test OK. Install and player steps: [MOBILE.md](MOBILE.md).

### 3.4 WebGL

```bash
EM_VERSION=3.1.38 MODEL=build/models/mecari_prons_pitch.bin.xz bash native/webgl/build_webgl.sh build/native/webgl-em3
EM_VERSION=4.0.19 bash native/webgl/build_webgl.sh build/native/webgl-em4
bash native/webgl/install_webgl.sh build/native/webgl-em3 build/native/webgl-em4
```

One wasm32 static archive per Unity Emscripten line, built with upstream emsdk: 3.1.38 for Unity
6000.0–6000.3 (`em3`) and 4.0.19 for 6000.5+ (`em4`). Unity 6000.0.87f1 and 6000.3.19f1 bundle
Emscripten **3.1.39-git** (upstream `a2ee372`, a clang 17 Unity fork), not a "3.1.38-unity" release;
the 3.1.38 archive links with it. `install_webgl.sh` therefore maps `UNITY_EMSCRIPTEN=X.Y.Z-git` to
release `X.Y.(Z-1)` (3.1.39-git → 3.1.38). `build_webgl.sh` compiles with `-DUCaseMap=UMecariUCaseMap`
so the archive's ICU `UCaseMap` does not clash with the ICU 73 linked into Unity's WebGL player.
Sizes on the previous pin `09bec65`: 19,214,148 bytes (3.1.38) and 19,392,198 bytes (4.0.19); the node
smoke test was byte-identical to the native library (16/16) and one archive links with all three
exception modes (`EH_MODE`). On `b481dc9`: the 3.1.38 archive rebuilt locally (19,217,190 bytes, node
smoke OK), and GitHub Actions *Native WebGL* ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)) built both archives, ran the node smoke test and
the `UCaseMap` symbol check. ✅ Unity WebGL builds with the 3.1.38 archive (Unity 6000.0.87f1 and
6000.3.19f1) ran real inference in headless Chrome 159 on macOS (pin `b481dc9`, 2026-12-16; also on the
previous pin `09bec65`); 🚧 the local em4 16/16 compare on `b481dc9`, Unity 6000.5+ (em4), other browsers
and real devices. Details: [WEBGL.md](WEBGL.md).

### 3.5 Staged patches (policy)

uMecari does not modify pymecari or google/mecari. Portability patches that pymecari does not
carry yet are **staged** in this repository and applied only to the generated Bazel workspace on
top of the pinned pymecari sources:

| Patch | Used by |
|---|---|
| `native/webgl/patches/subako_nlp_clang17.patch` | WebGL build with Emscripten 3.1.38 (clang < 18); appended to the patch list that pymecari's `patches/0005` adds to subako_nlp's `git_override` |

`native/mobile/patches/` holds only a README at pin `b481dc9`: the former
`0200-android-gloop-bionic.patch` was removed because pymecari ships the same fix as
`patches/0004-gloop-android-bionic.patch`. `build_mobile.sh` still applies any `*.patch` placed there.

The WebGL build also carries one compile flag, `-DUCaseMap=UMecariUCaseMap` (not a source patch), listed
in [docs/design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md) as well.

Each staged patch is also a proposal for pymecari, listed with its verification in
[docs/design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). When pymecari ships an
equivalent, bump the pin and delete the staged patch. Do not add patches for the desktop build;
propose them to pymecari instead.

The library itself reports the same provenance at run time through `mecari_build_info()`
(`NativeBackend.BuildInfoJson` in C#, or **Tools > uMecari > Native Status** in the Editor).

---

## 4. Get a model

Models are not in the repository and must never be committed (`*.bin.xz` is gitignored).
Download from the official release and check the SHA256 (values in [MODELS.md](MODELS.md)):

```bash
mkdir -p build/models && cd build/models
curl -fLO https://github.com/google/mecari/releases/download/models-20261212/mecari_prons_pitch.bin.xz
echo "43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3  mecari_prons_pitch.bin.xz" | shasum -a 256 -c
cd ../..
```

On Linux use `sha256sum -c` instead of `shasum -a 256 -c`. `build/models` is also the
directory the tests and `make_golden.py` use below.

---

## 5. Smoke test

```bash
bash scripts/smoke_native.sh build/native/macos-arm64 build/models/mecari_prons_pitch.bin.xz
```

The script:

- checks that the library exports **exactly** the 12 ABI v1 functions listed in
  `native/capi/exported_symbols.txt` (macOS: `nm -gU`; Linux: `nm -D`; Windows: `llvm-objdump` /
  `objdump -p`); missing or unexpected exports fail. On Linux only `_init` / `_fini` are
  skipped (same rule as `native-build.yml`); since pin `b481dc9` any other extra export, e.g. lld's
  `__start_pb_defaults`, fails,
- prints the dependencies (`otool -L`, `ldd`) and, on Linux, the highest required `GLIBC_` /
  `GLIBCXX_` symbol versions; on macOS the `LC_BUILD_VERSION` (minimum OS),
- runs `python3 -I scripts/compat/smoke.py <library> <model> [text]` (ctypes, any OS; `PYTHON`
  selects the interpreter). It prints `build_info` and engine info, analyzes a sentence (default
  `今日はいい天気ですね。`, at least one token must have a pronunciation), and checks error paths
  (corrupt model → `MECARI_INVALID_ARGUMENT`, invalid UTF-8 → `MECARI_INVALID_ARGUMENT`) and the
  normalization / mora utilities.

You can run `smoke.py` directly as well:

```bash
python3 -I scripts/compat/smoke.py build/native/macos-arm64/libmecari_capi.dylib build/models/mecari_prons_pitch.bin.xz
```

---

## 6. Install into the UPM package

```bash
bash scripts/install_native.sh macos-arm64 build/native/macos-arm64
```

The script copies the library **and** its PluginImporter `.meta` file (from
`native/unity-meta/`, together with the folder `.meta` files) into
`Packages/com.ayutaz.umecari/Runtime/Plugins/`:

| Label | Destination |
|---|---|
| `macos-arm64`, `macos-x86_64`, `macos-universal` | `Plugins/macOS/libmecari_capi.dylib` |
| `linux-x86_64` | `Plugins/Linux/x86_64/libmecari_capi.so` |
| `windows-x64` | `Plugins/Windows/x86_64/mecari_capi.dll` |
| `android-arm64` | `Plugins/Android/arm64-v8a/libmecari_capi.so` |
| `ios-arm64` | `Plugins/iOS/libmecari_capi.a` (PluginImporter CPU `ARM64`) |
| `ios-simulator-arm64` | `Plugins/iOS/Simulator/libmecari_capi.a` (CPU `ARM64Simulator`) |

WebGL archives are installed with `native/webgl/install_webgl.sh` (section 3.4).

All macOS labels go to the same file, so installing `macos-x86_64` after `macos-arm64`
replaces it. Locally, build both slices and combine them yourself:

```bash
mkdir -p build/native/macos-universal
lipo -create build/native/macos-arm64/libmecari_capi.dylib build/native/macos-x86_64/libmecari_capi.dylib \
     -output build/native/macos-universal/libmecari_capi.dylib
bash scripts/install_native.sh macos-universal build/native/macos-universal
```

This was done locally (✅ 2026-12-15, macOS arm64 host, pin `b481dc9`; universal file 10,631,656
bytes; `check_golden.py` identical for 4 models × 391 on the arm64 slice, and on the x86_64 library
under Rosetta). In CI the `macos-universal` job of `native-build.yml` does the same when both macOS
labels are built (✅ [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), pin `b481dc9`: 10,600,232 bytes, smoke OK, golden 391/391 on the arm64
slice), and `release.yml` installs that artifact (✅ [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506), tag `v0.1.0-preview.1`: the release `.tgz` ships this universal dylib, 10,600,232 bytes).

`Runtime/Plugins/**` is gitignored on `develop`; binaries are added only by release builds
(see [DISTRIBUTION.md](DISTRIBUTION.md)). After installing, restart the Unity Editor if it had
already tried (and failed) to load the library in this session.

---

## 7. Golden data

`tests/golden/<model>.jsonl` is produced by the **real** native library, never by
`MockBackend` (see [`tests/golden/README.md`](../tests/golden/README.md)). Regenerate after a
native change with all four required models in `build/models`:

```bash
python3 -I scripts/compat/make_golden.py --lib build/native/macos-arm64/libmecari_capi.dylib \
  --models-dir build/models --out tests/golden
```

Review the diff before committing; a change in golden output is a behaviour change.

The current files were generated with the pymecari-built library on macOS arm64 at pin `b481dc9`
(4 models × 391 sentences). The corpus was synced with pymecari `b481dc9` (+32 number / dash
sentences, previously 359); the first 359 records are unchanged, and the earlier 359-sentence files
were byte-identical between pins `e574794` and `09bec65`. The `mcorpus` output of the same library is
byte-identical to pymecari's `tests/data/golden` (4 models × 391).

`scripts/compat/check_golden.py` runs in every Native Build verify job (and `macos-universal`) and
requires the library's analysis JSON to be byte-identical to `tests/golden/prons_pitch.jsonl`.
✅ On `b481dc9` it passed on every label ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185): 391/391 each; windows-arm64 359/359 in
[run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)). On the previous pin
`09bec65` it caught the Windows evaluation-order bug (windows-x64 354/359,
[run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549); section 3.2).

The corpus is also compared with the official CLI by `scripts/compat/compare.py` (Linux only, because
the CLI does not build on macOS). The results below are from the **previous pins** and the earlier
corpus. ✅ Local run (Docker `manylinux_2_28_aarch64` on the Mac, previous pin `e574794`,
`tests/golden/test_sentences.tsv`, all 4 models): 379 compared, 14 skipped by design
(newline / empty), pron / accent nucleus / phrase boundary / normalized text 379/379,
tokenization 379/379 with 2 tolerated normalization merges (`㈱`: the CLI prints 3 lines for
`(株)`, the C ABI returns one token with 3 pron parts); exact tokenization 377/379. CI:
`.github/workflows/compatibility.yml` ✅ (Linux x86_64, manylinux_2_28, pin `09bec65`, commit
`e0179eb`, 2026-12-15, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)):
the same numbers for all 4 models (0 differences, 2 tolerated).

✅ On pin `b481dc9` with the 391-sentence corpus, `.github/workflows/compatibility.yml` (Linux
x86_64, commit `ff728ea`, 2026-12-15,
[run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)): library vs the
official CLI `mecari_analyze_main`, all 4 models, 411 comparison units per model (CLI comparison
units), 14 skipped, 0 differences; tokenization / pron / accent nucleus / phrase boundary /
normalized text 411/411, exact tokenization 409/411 (the same 2 tolerated merges as before).

---

## 8. .NET tests (UMecari.Core)

`tests/dotnet/UMecari.Core.Tests` (net8.0, NUnit, `LangVersion` 9) compiles every file under
`Packages/com.ayutaz.umecari/Runtime/Core/**` without Unity.

```bash
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj
```

Without native settings, the native-backed tests are **ignored** (not failed). To run them
against the real library and real models:

```bash
UMECARI_NATIVE_LIB="$PWD/build/native/macos-arm64/libmecari_capi.dylib" \
UMECARI_TEST_MODEL_DIR="$PWD/build/models" \
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj
```

| Variable | Meaning |
|---|---|
| `UMECARI_NATIVE_LIB` | Absolute path of the library. Resolved with `NativeLibrary.SetDllImportResolver` (plain .NET only). |
| `UMECARI_TEST_MODEL_DIR` | Directory with `mecari_<name>.bin.xz` files. Tests whose model is missing are ignored. |
| `UMECARI_REQUIRE_NATIVE=1` | Set by CI for the native-backed job. A missing library, model directory or the `prons_pitch` model then **fails** the test instead of ignoring it (`NativeTestEnv.Skip`); prerequisites marked optional (other models) are still ignored. |
| `UMECARI_TEST_REAL_DOWNLOAD=1` | Opt-in test that downloads the real `prons` model (~15 MB) from GitHub. |

CI (`.github/workflows/dotnet-tests.yml`) also runs `dotnet format` and treats nullable
warnings as errors (`-p:WarningsAsErrors=nullable`).

Results:

- ✅ Local (2026-12-15, macOS 26.2, Apple M4 Max, net8.0, pin `b481dc9`, real library + all
  models): 2141 tests, 2139 passed, 2 skipped (the opt-in real download test; the missing-library
  test, which is skipped when `UMECARI_NATIVE_LIB` is set), 0 failed.
- ✅ GitHub Actions ".NET Tests" on pin `b481dc9`, commit `ff728ea` (2026-12-15,
  [run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869)): all jobs green —
  `Test (ubuntu-24.04)` 2141 tests, 2094 passed, 47 skipped (no native library / models in that job),
  0 failed; **Native-backed tests (linux-x86_64)** against the CI-built library with the real models
  green (only the opt-in real-download test skipped).
- ✅ Earlier: GitHub Actions ".NET Tests" on commit `6f04201` (previous pin `09bec65`, before the golden
  corpus and parity data grew) (2026-12-15,
  [run 49497091090](https://github.com/ayutaz/uMecari/actions/runs/49497091090)): all jobs green —
  `dotnet format`, AOT analyzers, `Test (ubuntu-24.04)` (1981 tests, 1934 passed, 47 skipped, 0
  failed; no native library in that job) and **Native-backed tests (linux-x86_64)**: the same tests against
  the CI-built linux-x86_64 library with the real models (1981 tests, 1979 passed, 2 skipped, 0
  failed). The Windows / macOS matrix (on `main` and manual runs) has not run yet.
  <!-- TODO(verify): .NET Tests Windows / macOS matrix and macos-arm64 native-backed job -->

---

## 9. Unity tests

1. Install Unity **6000.0** or later. CI uses `6000.0.87f1` (and `6000.3.30f1` on `main` and on
   manual runs).
2. Build and install the native library for your Editor platform (sections 3 and 6).
3. Open the **repository root** as a Unity project.
4. **Window > General > Test Runner**: run **EditMode** and **PlayMode**.

Native-backed Unity tests look for models in `UMECARI_TEST_MODEL_DIR`, otherwise in
`Application.persistentDataPath/uMecari` (the runtime cache, flat or `<release>/<file>` layout).
Tests whose model is missing are skipped. CI runs
`game-ci/unity-test-runner` with `projectPath: .`, `testMode: editmode|playmode` and
`-umecariTestModelDir /github/workspace/build/models`; see `.github/workflows/unity-tests.yml`
and [CI_SETUP.md](CI_SETUP.md) for the license secrets.

Results:

- ✅ Local, pin `b481dc9` (macos-arm64 library built from it, real models): Unity **6000.3.19f1** and
  **6000.0.87f1** Editors, macOS arm64, Mono — EditMode 4/4, PlayMode 34/34 (including
  `NativeBackendTests` 4/4 with native inference), 0 skipped, 0 `error CS`.
- ✅ Local, previous pin `09bec65`: Unity **6000.3.19f1** Editor — the same counts; the 5 samples
  compile without errors or warnings (not run).
- ✅ Local, pin `b481dc9` (2026-12-16, libraries from the `v0.1.0-preview.1` release ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506))): macOS standalone Mono players
  (6000.3.19f1 and 6000.0.87f1) on arm64 and on x86_64 under Rosetta, IL2CPP players in the iOS
  Simulator and on an Android arm64 emulator (6000.3.19f1), and WebGL players in headless Chrome 159
  (both editors, local 3.1.38 archive) — every one backend `native` / `webgl`, `isRealInference = true`,
  「今日はいい天気ですね。」 → `きょーわいーてんきですね`, 0 `error CS`
  ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)). The release `.tgz` installed into fresh 6000.0.87f1 and
  6000.3.19f1 projects: EditMode 4/4, PlayMode 34/34, `NativeBackendTests` 4/4, 0 skipped.
- ✅ Local, previous pin `09bec65`: macOS standalone player (OSXPlayer, Mono, 6000.3.19f1) smoke test — backend `native`,
  `isRealInference = true`, 「今日はいい天気ですね。」 → `きょーわいーてんきですね`.
- ✅ Local, previous pin `09bec65`: Unity **6000.0.87f1** Editor (same Mac, macOS arm64, Mono; test-framework resolves to 1.6.0) —
  compile 0 errors / 0 warnings (project, tests and the 5 samples; samples not run), EditMode 4/4,
  PlayMode 34/34 (including native inference), 0 skipped.
- ✅ Local, previous pin `09bec65`: macOS standalone Mono player (OSXUniversal, 6000.0.87f1) smoke test on arm64 and on x86_64
  under Rosetta — both backend `native`, `isRealInference = true`, same output as 6000.3.
- ✅ Local, previous pin `09bec65`: Unity WebGL players (6000.3.19f1 and 6000.0.87f1) in headless Chrome 159 on macOS — backend
  `webgl`, `isRealInference = true`, same output ([WEBGL.md](WEBGL.md)).
- 🚧 Not run on 6000.0.87f1: IL2CPP players (iOS / Android / desktop), devices.
- 🚧 No Unity workflow has run on CI: they are manual-only and need the Unity license secrets
  ([CI_SETUP.md](CI_SETUP.md)); the Unity-side checks are run locally before a release
  ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)).

<!-- TODO(verify): Unity EditMode/PlayMode CI results (run URLs) -->

IL2CPP (🚧 overall; all player results below are from earlier pins — the iOS / Android players used a library from `e574794`, the WebGL players `09bec65` — none re-run on `b481dc9`):

- ✅ Local: iOS IL2CPP player in the iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1).
- ✅ Local: Android IL2CPP player (APK 19,095,589 bytes, arm64-v8a only, minSdk 25 / targetSdk 36) on an
  arm64 emulator, API 36, 4 KB pages.
- Both: Unity 6000.3.19f1, pymecari-built library, real model; smoke JSON `backend = native`,
  `isRealInference = true`, 「今日はいい天気ですね。」 → `きょーわいーてんきですね`, accent phrases
  今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL). Build and run steps (PluginImporter CPU for the
  simulator library, smoke arguments, model placement): [MOBILE.md](MOBILE.md).
- ✅ Local: WebGL players (IL2CPP, Unity 6000.3.19f1 and 6000.0.87f1) in headless Chrome 159 on macOS,
  backend `webgl` ([WEBGL.md](WEBGL.md)).
- 🚧 Not run: macOS standalone IL2CPP (module not installed on the dev Mac), Windows / Linux players
  (Mono or IL2CPP), physical iOS / Android devices, a 16 KB-page Android device.

Player builds (Mono and IL2CPP) are also defined in `unity-build.yml` and `unity-il2cpp.yml` (manual-only,
need the Unity license secrets); neither workflow has run on CI yet.
<!-- TODO(verify): IL2CPP desktop players (macOS / Windows / Linux); physical devices; unity-il2cpp.yml CI results -->

---

## 10. Benchmarks

See [BENCHMARKS.md](BENCHMARKS.md) and `.github/workflows/benchmark.yml`.
