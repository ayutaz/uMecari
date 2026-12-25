# Building uMecari from source

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

How to build the native library (`mecari_capi`), install it into the UPM package, and run the
.NET and Unity tests. Most users do not need this page: release packages contain prebuilt
binaries ([DISTRIBUTION.md](DISTRIBUTION.md)). You need it when you install from `main` /
`develop`, which contain **no** binaries.

uMecari has no C++ inference code of its own. The native library is built from
[pymecari](https://github.com/ayutaz/pymecari)'s C ABI implementation at a pinned commit — the same
binary and ABI as pymecari's Python wheels — and pymecari pins the official
[google/mecari](https://github.com/google/mecari) source.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned.
Run links, sizes and dates of every check: [STATUS.md](STATUS.md).

**Contents**

1. [Platform status](#1-platform-status)
2. [Prerequisites](#2-prerequisites)
3. [Build the native library](#3-build-the-native-library) —
   [Linux](#31-linux-in-docker-manylinux_2_28), [Windows](#32-windows),
   [iOS and Android](#33-ios-and-android), [WebGL](#34-webgl), [staged patches](#35-staged-patches-policy)
4. [Get a model](#4-get-a-model)
5. [Smoke test](#5-smoke-test)
6. [Install into the UPM package](#6-install-into-the-upm-package)
7. [Golden data](#7-golden-data)
8. [.NET tests](#8-net-tests-umecaricore)
9. [Unity tests](#9-unity-tests)
10. [Benchmarks](#10-benchmarks)

Related: [ARCHITECTURE.md](ARCHITECTURE.md), [NATIVE_REQUIREMENTS.md](NATIVE_REQUIREMENTS.md),
[CI_SETUP.md](CI_SETUP.md), [MODELS.md](MODELS.md), [TROUBLESHOOTING.md](TROUBLESHOOTING.md).

---

## 1. Platform status

Current pin: pymecari `b481dc9` (google/mecari `8c688b8`). "CI" = GitHub-hosted runners; "local" =
macOS 26.2, Apple M4 Max.

| Label | Library | Build | Real-model check | Notes |
|---|---|---|---|---|
| `macos-arm64` | `libmecari_capi.dylib` | ✅ local, CI | ✅ smoke + golden (local 4 models × 391, CI 391) | Golden data in `tests/golden` is generated with the local build. |
| `macos-x86_64` | `libmecari_capi.dylib` | ✅ local, CI | ✅ smoke + golden (local under Rosetta) | |
| `macos-universal` | `libmecari_capi.dylib` | ✅ local (`lipo`), CI | ✅ smoke + golden (arm64 slice) | This is the file shipped in the package (section 6). |
| `linux-x86_64` | `libmecari_capi.so` | ✅ CI | ✅ smoke + golden (CI) | manylinux_2_28, needs at most `GLIBC_2.27` / `GLIBCXX_3.4.21`. Not built locally. |
| `linux-aarch64` | `libmecari_capi.so` | ✅ CI; local Docker on an older pin (`e574794`) | ✅ smoke + golden (CI) | No Unity plugin folder for it. |
| `windows-x64` | `mecari_capi.dll` | ✅ CI | ✅ smoke + golden (CI) | clang-cl, static CRT (`/MT`). Not built locally. |
| `windows-arm64` | `mecari_capi.dll` | ✅ CI (opt-in) | ✅ smoke + golden (CI, 359-sentence corpus then) | Built only when requested by name. Not built locally. |
| Android `arm64-v8a` | `libmecari_capi.so` | ✅ CI; local on the previous pin `09bec65` | ✅ Unity IL2CPP player on an arm64 emulator | 16 KB `LOAD` alignment checked statically in CI. 🚧 no 16 KB-page device, no physical device. |
| iOS | static library (`__Internal`) | ✅ CI; local on `09bec65` | ✅ C smoke in the Simulator (CI); ✅ Unity IL2CPP player in the Simulator | 🚧 no device run. |
| WebGL | `libmecari_capi_webgl.a` (wasm32 archive) | ✅ local (Emscripten 3.1.38), CI (3.1.38 and 4.0.19) | ✅ node smoke (CI, local); ✅ Unity WebGL in headless Chrome (6000.0, 6000.3: em3; 6000.5.11f1: em4) | 🚧 Unity 6000.4 / 6000.6+, other browsers. See [WEBGL.md](WEBGL.md). |

- Every desktop library exports exactly the 12 ABI v1 functions and reports
  `pymecari_native_version` `0.1.dev1+gb481dc9`.
- "Golden" = the analysis JSON is byte-identical to `tests/golden/` (section 7).
- Windows and Linux are checked at the library level only (build, ctypes smoke, golden, .NET tests).
  No Unity Editor or player has run there yet (🚧).
- 🚧 Not repeated on `b481dc9`: local iOS / Android rebuilds and the local Emscripten 4.0.19 archive
  (node 16/16 compare).
  <!-- TODO(verify): local iOS / Android rebuilds and local em4 node 16/16 compare on b481dc9; Unity Editor / players on Windows and Linux -->
- The official Mecari CLI (`//mecari:mecari_analyze_main`) does **not** build on macOS (its `gloop`
  fiber library). It builds on Linux, where it is only needed for the CLI comparison (section 7).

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
| Linux | clang + a gcc-toolset libstdc++ (C++20) | Build inside `quay.io/pypa/manylinux_2_28_<arch>` (CI pins the same image digests as pymecari). Runners: `ubuntu-24.04` (x86_64), `ubuntu-24.04-arm` (aarch64). See section 3.1. |
| Windows | clang-cl (Visual Studio's bundled LLVM) | Run from Git Bash / MSYS2 (section 3.2). CI: `windows-2025`, and `windows-11-arm` for the opt-in arm64 label. |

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

   Patches to the upstream source, export lists and ICU embedding are pymecari's. The desktop
   build applies no uMecari patch; staged patches exist only for mobile and WebGL (section 3.5).
4. Writes to `build/native/<label>/`:
   - the library (`libmecari_capi.dylib` / `libmecari_capi.so` / `mecari_capi.dll`),
   - `SHA256SUMS` (hash of the library),
   - `build_info.json` (platform, library, ABI version, `native_source: "pymecari"`, pymecari repo
     and commit, upstream commit, uMecari commit, Bazel version, compiler, build time, SHA256).

There is no `capi_smoke` executable for desktop; the smoke test uses ctypes (section 5).

| Variable | Effect |
|---|---|
| `BAZEL` | Bazel binary to use (default: `bazelisk`, else `bazel`). |
| `USE_BAZEL_VERSION` | Bazel version for bazelisk (default `9.x`). |
| `PYTHON` | Python interpreter that runs pymecari's `build_native.py` (default `python3`). |
| `UMECARI_BUILD_CLI=1` | Also builds the official CLI `//mecari:mecari_analyze_main` (`--with-cli`). Does not build on macOS. |
| `UMECARI_BAZEL_DISK_CACHE` | Passed as `--bazel-arg=--disk_cache=<dir>`. |

**Moving the pin.** Change `native/upstream/PYMECARI` deliberately, in its own commit. Then rebuild
every platform, run the smoke tests, regenerate the golden data (section 7) and check that the
staged patches still apply (section 3.5).

### Current pin and why it moved

The pin moved from `09bec65` to `b481dc9` on 2026-12-15. The C ABI header is identical (ABI v1,
12 exports). The pymecari commits in between carry uMecari's proposals
([UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)):

| Area | Change |
|---|---|
| Android | gloop / Bionic `bswap_*` fix (pymecari `patches/0004`); uMecari's staged `0200` patch was removed. |
| Build info | `pymecari_native_version` is filled outside wheels too (`0.1.dev1+gb481dc9`; earlier `0.0.0+unknown`). |
| Phonemes | Unknown-accent and kana fixes ([PHONEMES.md](PHONEMES.md)). |
| Linux | Links with `-Wl,-z,start-stop-visibility=hidden`, so `__start_pb_defaults` / `__stop_pb_defaults` are no longer exported. |
| Windows | subako_nlp `EntryDecoder` evaluation-order fix (pymecari `patches/0005`; section 3.2). |

Earlier, `09bec65` (from `e574794`) brought a `.def` export file and the static MSVC runtime on
Windows, absolute clang paths for manylinux, and a gloop patch so the official CLI builds against the
4.18 kernel headers of manylinux_2_28.

### 3.1 Linux in Docker (manylinux_2_28)

The distributable Linux library is built inside the manylinux_2_28 image, with the same recipe as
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
- The export check is strict: exactly the 12 `mecari_*` functions (only `_init` / `_fini` are
  ignored). Before `b481dc9`, lld also exported `__start_pb_defaults` / `__stop_pb_defaults`, which
  the check then tolerated.

These commands were last run locally on the older pin `e574794` (aarch64 container on the Mac). On
`b481dc9` both Linux labels are built only in CI.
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
  `scripts/ci/setup_toolchain.sh` does this in CI, with a short output root
  (`startup --output_user_root=C:/_bzl`) against long-path problems.
- `windows-arm64` adds `--extra-config windows_arm64` and is opt-in in CI.
- The DLL exports exactly the 12 functions (`.def`) and links the static MSVC runtime (`/MT`).

> **Fixed bug (previous pin `09bec65`).** subako_nlp's `EntryDecoder` relied on the evaluation order
> of function arguments. clang-cl (MSVC ABI) evaluates right to left, so secondary dictionary entries
> were decoded from the wrong offset: windows-x64 matched only 354/359 golden sentences
> (`今朝の気温は-5度まで下がった。` → `のごど` instead of `まいなすごど`). Linux, macOS, Android, iOS and
> WebGL were not affected. pymecari `b481dc9` fixes it (`patches/0005`); both Windows labels now match
> the golden data.

Windows native compilation from source remains open. [Local Windows Editor and Player runs](VALIDATION.md) loaded the release DLL.
<!-- TODO(verify): local Windows native source build (Git Bash) -->

### 3.3 iOS and Android

```bash
bash native/mobile/build_mobile.sh ios              # ios-arm64 + ios-simulator-arm64 + MecariCapi.xcframework
bash native/mobile/build_mobile.sh android-arm64    # needs ANDROID_NDK_HOME (NDK r27+)
bash native/mobile/smoke_ios_sim.sh build/models/mecari_prons_pitch.bin.xz
bash native/mobile/verify_android.sh build/native/android-arm64 --adb build/models/mecari_prons_pitch.bin.xz
```

- `build_mobile.sh` runs pymecari's own `prepare_workspace()` at the pin, then overlays
  `native/mobile/BUILD.bazel` (`//umecari_mobile`), `native/mobile/module_android.bazel` (NDK
  toolchain) and any staged patches in `native/mobile/patches/` (none at `b481dc9`).
- The iOS deployment target defaults to 13.0 (`UMECARI_IOS_MIN`).
- CI (*Native Mobile*) builds both platforms, checks the Android ELF (every `LOAD` segment ≥ 16 KB
  aligned) and runs `capi_smoke` in the iOS Simulator with a real model. The Android library is not
  run in an emulator in CI.
- The Unity IL2CPP players (iOS Simulator, Android emulator) ran with the release libraries.
  🚧 Not rebuilt locally on `b481dc9`.
  <!-- TODO(verify): local build_mobile.sh, smoke_ios_sim.sh, verify_android.sh --adb on b481dc9 -->

Install and player steps: [MOBILE.md](MOBILE.md).

### 3.4 WebGL

```bash
EM_VERSION=3.1.38 MODEL=build/models/mecari_prons_pitch.bin.xz bash native/webgl/build_webgl.sh build/native/webgl-em3
EM_VERSION=4.0.19 bash native/webgl/build_webgl.sh build/native/webgl-em4
bash native/webgl/install_webgl.sh build/native/webgl-em3 build/native/webgl-em4
```

- One wasm32 static archive per Unity Emscripten line, built with upstream emsdk: **3.1.38** for
  Unity 6000.0–6000.3 (`em3`) and **4.0.19** for 6000.5+ (`em4`).
- Unity 6000.0.87f1 and 6000.3.19f1 bundle Emscripten **3.1.39-git** (upstream `a2ee372`, a clang 17
  Unity fork), not a "3.1.38-unity" release. The 3.1.38 archive links with it, so `install_webgl.sh`
  maps `UNITY_EMSCRIPTEN=X.Y.Z-git` to release `X.Y.(Z-1)` (3.1.39-git → 3.1.38).
- `build_webgl.sh` compiles with `-DUCaseMap=UMecariUCaseMap`, so the archive's ICU `UCaseMap` does
  not clash with the ICU 73 linked into Unity's WebGL player.
- One archive links with all three exception modes (`EH_MODE`).
- The node smoke test is byte-identical to the native library (16/16: 4 models × 4 sentences).
- ✅ Unity WebGL builds with the 3.1.38 archive (6000.0.87f1, 6000.3.19f1) run real inference in
  headless Chrome. ✅ Unity 6000.5.11f1 (bundles Emscripten 4.0.20-git) linked only the 4.0.19 archive,
  with *WebAssembly 2023* on and off, and ran real inference in headless Chromium (2026-12-16, embedded
  package). 🚧 6000.4 / 6000.6+, other browsers and devices.

Details: [WEBGL.md](WEBGL.md).

### 3.5 Staged patches (policy)

uMecari does not modify pymecari or google/mecari. Portability patches that pymecari does not
carry yet are **staged** here and applied only to the generated Bazel workspace, on top of the
pinned pymecari sources:

| Patch | Used by |
|---|---|
| `native/webgl/patches/subako_nlp_clang17.patch` | WebGL build with Emscripten 3.1.38 (clang < 18); appended to the patch list that pymecari's `patches/0005` adds to subako_nlp's `git_override` |

- `native/mobile/patches/` holds only a README at `b481dc9` (the former `0200` Android patch now
  ships in pymecari as `patches/0004`). `build_mobile.sh` still applies any `*.patch` placed there.
- The WebGL build also carries one compile flag, `-DUCaseMap=UMecariUCaseMap` (not a source patch).
- Each staged patch is a proposal for pymecari, listed in
  [UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). When pymecari ships an equivalent, bump the
  pin and delete the staged patch.
- Do not add patches for the desktop build; propose them to pymecari instead.

The library reports its provenance at run time through `mecari_build_info()`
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

On Linux use `sha256sum -c`. `build/models` is the directory the tests and `make_golden.py` use.

---

## 5. Smoke test

```bash
bash scripts/smoke_native.sh build/native/macos-arm64 build/models/mecari_prons_pitch.bin.xz
```

The script:

- checks that the library exports **exactly** the 12 ABI v1 functions in
  `native/capi/exported_symbols.txt` (macOS: `nm -gU`; Linux: `nm -D`; Windows: `llvm-objdump` /
  `objdump -p`). Missing or unexpected exports fail; on Linux only `_init` / `_fini` are ignored
  (same rule as `native-build.yml`).
- prints the dependencies (`otool -L`, `ldd`), on Linux the highest required `GLIBC_` / `GLIBCXX_`
  versions, on macOS the `LC_BUILD_VERSION` (minimum OS).
- runs `python3 -I scripts/compat/smoke.py <library> <model> [text]` (ctypes, any OS; `PYTHON`
  selects the interpreter). It prints `build_info` and engine info, analyzes a sentence (default
  `今日はいい天気ですね。`; at least one token must have a pronunciation), checks error paths (corrupt
  model and invalid UTF-8 → `MECARI_INVALID_ARGUMENT`) and the normalization / mora utilities.

`smoke.py` also runs on its own:

```bash
python3 -I scripts/compat/smoke.py build/native/macos-arm64/libmecari_capi.dylib build/models/mecari_prons_pitch.bin.xz
```

---

## 6. Install into the UPM package

```bash
bash scripts/install_native.sh macos-arm64 build/native/macos-arm64
```

The script copies the library **and** its PluginImporter `.meta` file (from `native/unity-meta/`,
with the folder `.meta` files) into `Packages/com.ayutaz.umecari/Runtime/Plugins/`:

| Label | Destination |
|---|---|
| `macos-arm64`, `macos-x86_64`, `macos-universal` | `Plugins/macOS/libmecari_capi.dylib` |
| `linux-x86_64` | `Plugins/Linux/x86_64/libmecari_capi.so` |
| `windows-x64` | `Plugins/Windows/x86_64/mecari_capi.dll` |
| `android-arm64` | `Plugins/Android/arm64-v8a/libmecari_capi.so` |
| `ios-arm64` | `Plugins/iOS/libmecari_capi.a` (PluginImporter CPU `ARM64`) |
| `ios-simulator-arm64` | `Plugins/iOS/Simulator/libmecari_capi.a` (CPU `ARM64Simulator`) |

WebGL archives are installed with `native/webgl/install_webgl.sh` (section 3.4).

All macOS labels go to the same file, so installing `macos-x86_64` after `macos-arm64` replaces it.
Build both slices and combine them:

```bash
mkdir -p build/native/macos-universal
lipo -create build/native/macos-arm64/libmecari_capi.dylib build/native/macos-x86_64/libmecari_capi.dylib \
     -output build/native/macos-universal/libmecari_capi.dylib
bash scripts/install_native.sh macos-universal build/native/macos-universal
```

In CI the `macos-universal` job of `native-build.yml` does the same, and `release.yml` ships that
universal dylib in the package.

- `Runtime/Plugins/**` is gitignored on `main` / `develop`; binaries are added only by release builds
  ([DISTRIBUTION.md](DISTRIBUTION.md)).
- After installing, restart the Unity Editor if it had already tried (and failed) to load the library.

---

## 7. Golden data

`tests/golden/<model>.jsonl` is produced by the **real** native library, never by `MockBackend`
([tests/golden/README.md](../tests/golden/README.md)). Regenerate it after a native change, with all
four required models in `build/models`:

```bash
python3 -I scripts/compat/make_golden.py --lib build/native/macos-arm64/libmecari_capi.dylib \
  --models-dir build/models --out tests/golden
```

Review the diff before committing: a change in golden output is a behaviour change.

- The current files come from the macOS arm64 library at pin `b481dc9` (4 models × 391 sentences).
  The corpus matches pymecari `b481dc9`; the library's `mcorpus` output is byte-identical to
  pymecari's `tests/data/golden`.
- `scripts/compat/check_golden.py` runs in every Native Build verify job (and `macos-universal`): the
  library's analysis JSON must be byte-identical to `tests/golden/prons_pitch.jsonl`. It is the check
  that caught the Windows bug of section 3.2.
- `scripts/compat/compare.py` compares the corpus with the official CLI (Linux only, in
  `.github/workflows/compatibility.yml`). On `b481dc9`: 4 models, 411 comparison units each, 0
  differences; exact tokenization 409/411 because of 2 tolerated normalization merges (`㈱`: the CLI
  prints 3 lines for `(株)`, the C ABI returns one token with 3 pron parts).

---

## 8. .NET tests (UMecari.Core)

`tests/dotnet/UMecari.Core.Tests` (net8.0, NUnit 3, `LangVersion` 9) compiles every file under
`Packages/com.ayutaz.umecari/Runtime/Core/**` without Unity.

```bash
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj
```

Without native settings, the native-backed tests are **ignored** (not failed). Against the real
library and models:

```bash
UMECARI_NATIVE_LIB="$PWD/build/native/macos-arm64/libmecari_capi.dylib" \
UMECARI_TEST_MODEL_DIR="$PWD/build/models" \
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj
```

| Variable | Meaning |
|---|---|
| `UMECARI_NATIVE_LIB` | Absolute path of the library. Resolved with `NativeLibrary.SetDllImportResolver` (plain .NET only). |
| `UMECARI_TEST_MODEL_DIR` | Directory with `mecari_<name>.bin.xz` files. Tests whose model is missing are ignored. |
| `UMECARI_REQUIRE_NATIVE=1` | Set by CI for the native-backed job. A missing library, model directory or `prons_pitch` model then **fails** the test instead of ignoring it (`NativeTestEnv.Skip`); optional prerequisites (other models) are still ignored. |
| `UMECARI_TEST_REAL_DOWNLOAD=1` | Opt-in test that downloads the real `prons` model (~15 MB) from GitHub. |

CI (`.github/workflows/dotnet-tests.yml`) also runs `dotnet format` and treats nullable warnings as
errors (`-p:WarningsAsErrors=nullable`).

Latest results (`b481dc9`): local with the real library and all models — 2141 tests, 2139 passed,
2 skipped, 0 failed; CI — the plain job skips the 47 native-backed tests, and the native-backed job
on the CI-built linux-x86_64 library passes. Details: [STATUS.md](STATUS.md).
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
Tests whose model is missing are skipped. In batch mode pass `-umecariTestModelDir <dir>`. CI runs
`game-ci/unity-test-runner` with `projectPath: .`, `testMode: editmode|playmode` and
`-umecariTestModelDir /github/workspace/build/models` (`.github/workflows/unity-tests.yml`; license
secrets in [CI_SETUP.md](CI_SETUP.md)).

Where it has run (all local on macOS, pin `b481dc9`):

| Check | Unity | Result |
|---|---|---|
| Editor tests (EditMode / PlayMode, real models) | 6000.0.87f1, 6000.3.19f1 | ✅ 4/4, 34/34 (`NativeBackendTests` 4/4), 0 skipped |
| Release `.tgz` / Git URL installed into a fresh project | 6000.0.87f1 (both), 6000.3.19f1 (`.tgz`) | ✅ same counts |
| macOS standalone player, Mono (arm64, x86_64 under Rosetta) | 6000.0.87f1, 6000.3.19f1 | ✅ backend `native` |
| iOS IL2CPP player, iOS Simulator | 6000.3.19f1 | ✅ backend `native` |
| Android IL2CPP player, arm64 emulator (API 36, 4 KB pages) | 6000.3.19f1 | ✅ backend `native` |
| WebGL player, headless Chrome | 6000.0.87f1, 6000.3.19f1 | ✅ backend `webgl` |

Every player reported `isRealInference = true` and 「今日はいい天気ですね。」 → `きょーわいーてんきですね`.
Steps: [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md), [MOBILE.md](MOBILE.md), [WEBGL.md](WEBGL.md).

🚧 Not run yet:

- Linux Editor and other Windows Editor versions. (Windows x64 Mono and Linux x86_64 Mono / IL2CPP players built
  on macOS with 6000.3.19f1: ✅ run on GitHub-hosted runners, 2026-12-16; see [PLAYER_CHECKS.md](PLAYER_CHECKS.md).) (macOS standalone IL2CPP: ✅
  6000.3.19f1 and 6000.5.11f1, arm64 and x86_64 under Rosetta, 2026-12-16; see [STATUS.md](STATUS.md).)
- IL2CPP players and devices on 6000.0.
- Physical iOS / Android devices, a 16 KB-page Android device.
- The Unity workflows on GitHub (`unity-tests.yml`, `unity-build.yml`, `unity-il2cpp.yml`): manual-only
  and they need the Unity license secrets, which are not configured ([CI_SETUP.md](CI_SETUP.md)).
  Unity-side checks are run locally before a release instead.

<!-- TODO(verify): Windows / Linux players (Mono, IL2CPP) run on their OS; physical devices; Unity workflow results on CI -->

---

## 10. Benchmarks

See [BENCHMARKS.md](BENCHMARKS.md) and `.github/workflows/benchmark.yml`.
