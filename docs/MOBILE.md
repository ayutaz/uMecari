# Mobile native builds (iOS / Android)

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

This page covers the iOS and Android builds of the native library (`mecari_capi`, pymecari C ABI
v1): how they are built, what was verified, and how to use them in Unity. Desktop builds are in
[BUILDING.md](BUILDING.md).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

## 1. Status

On the current pin `b481dc9`, both targets were built by GitHub Actions *Native Mobile*
([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362), commit `ff728ea`, 2026-12-15) — the first build **without** the removed `0200` Android
staging patch (pymecari now carries the fix). Android: static checks only (ELF checks, every `LOAD`
segment ≥ 16 KB aligned). iOS: device + simulator libraries built and `capi_smoke` run in the iOS
Simulator with the real model. The release workflow built the same libraries for the
`v0.1.0-preview.1` draft release ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)),
and **both Unity IL2CPP players were re-run on `b481dc9`** with those release libraries (2026-12-16, §6
below). The local native rebuilds on this page (sizes, C smoke timings) are from **previous pins**
(`09bec65`, or the earlier `e574794` where stated). 🚧 Not repeated on `b481dc9`: the local rebuilds
(`build_mobile.sh`, `smoke_ios_sim.sh`, `verify_android.sh --adb`) and the Android C smoke on the
emulator.
<!-- TODO(verify): local iOS / Android rebuilds on pin b481dc9 (build_mobile.sh, smoke_ios_sim.sh, verify_android.sh --adb). -->

| Label | Output | Build | Executed with the real model | Notes |
|---|---|---|---|---|
| `ios-arm64` | `libmecari_capi.a` (static, device) | ✅ local (Xcode 26.0.1, iOS SDK 26.0) | ❌ no device run | minos 13.0. Linked into a device executable without errors (see §4). |
| `ios-simulator-arm64` | `libmecari_capi.a` (static, simulator) | ✅ local | ✅ iOS 26.0 Simulator (iPhone 17 Pro), `xcrun simctl spawn` | minos 14.0 (the lowest the arm64 simulator supports). |
| `ios` | `MecariCapi.xcframework` (device + simulator) | ✅ local | (same binaries as above) | |
| `android-arm64` | `libmecari_capi.so` (arm64-v8a) | ✅ local (NDK r28c, clang 19.0.1) | ✅ arm64 emulator, Android 16 (API 36), 4 KB pages | API 24, c++_static, 16 KB-aligned. Not run on a 16 KB-page device/image or on a physical device. |
| Unity IL2CPP player, iOS | Xcode project → Simulator app (Unity 6000.3.19f1) | ✅ local (pin `b481dc9`, release library) | ✅ iOS 26.0 Simulator (iPhone 17 Pro, arm64), real model | Links the `ios-simulator-arm64` slice (§5). No device run. |
| Unity IL2CPP player, Android | APK, 19,069,693 B on `b481dc9` (19,095,589 B on `e574794`), arm64-v8a only, minSdk 25 / targetSdk 36 (Unity 6000.3.19f1) | ✅ local (pin `b481dc9`, release library) | ✅ arm64 emulator, API 36, 4 KB pages, real model | Not run on a 16 KB-page device/image or on a physical device. |
| CI ([native-mobile.yml](../.github/workflows/native-mobile.yml)) | artifacts `native-ios-arm64`, `native-ios-xcframework`, `native-android-arm64` | ✅ GitHub Actions on pin `b481dc9`, [run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362) (commit `ff728ea`, without the `0200` patch); earlier ✅ [run 49474627087](https://github.com/ayutaz/uMecari/actions/runs/49474627087) (pin `09bec65`, commit `e0179eb`) | ✅ iOS: Simulator smoke in CI (`b481dc9`: `engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`). Android: static checks only (no emulator in CI) | GitHub-hosted runners; CI timings are not device timings. |
| Release ([release.yml](../.github/workflows/release.yml)) | ships `android-arm64`, `ios-arm64`, `ios-simulator-arm64` in the package (calls native-mobile.yml via `workflow_call`) | ✅ `v0.1.0-preview.1` draft release, [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506) (pin `b481dc9`) | ✅ the release's `ios-simulator-arm64` `.a` and `android-arm64` `.so` in the IL2CPP players (§6) | Zips `umecari-native-{android-arm64,ios-arm64,ios-simulator-arm64,ios-xcframework}-v0.1.0-preview.1.zip`, checked against the release's `SHA256SUMS`. |

**Overall: 🚧.** Native builds and both IL2CPP players are verified on a simulator / emulator only:
no physical-device run, no run on a 16 KB-page Android image. On CI only the native build, static
Android checks and the iOS Simulator C smoke run (no Unity player).
<!-- TODO(verify): iOS device run and Android physical-device run (incl. a 16 KB-page device or image). -->

Measured locally on an Apple silicon Mac (2026-12-15). The smoke test
([native/mobile/capi_smoke.c](../native/mobile/capi_smoke.c)) loads
`mecari_prons_pitch.bin.xz` (models-20261212), checks the error paths (corrupt model, NULL engine,
invalid UTF-8), and prints the analysis of 「今日はいい天気ですね。」; both targets returned identical tokens
and pitch accents (`^きょ!ー >わ ^い!ー ^て!んき >です >ね sil-m`).

| | iOS Simulator (host CPU) | Android emulator (arm64, virtualized) |
|---|---|---|
| `mecari_engine_create` (25.9 MB `.bin.xz`) | 827 ms | 713 – 1075 ms |
| `mecari_engine_analyze_json`, warm, 1 short sentence | 0.26 ms | 0.39 – 1.45 ms |

Emulator and simulator timings are not device timings.

**Build on the current pin.** The pin moved to pymecari `b481dc9` (google/mecari `8c688b8`; C ABI
header unchanged) on 2026-12-15. `b481dc9` carries the Android Bionic fix that uMecari used to stage
(pymecari `patches/0004-gloop-android-bionic.patch`), so the Android build now applies no uMecari
patch. ✅ GitHub Actions *Native Mobile* ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)) built both targets on it: Android arm64-v8a `.so`
passed the ELF checks with every `LOAD` segment ≥ 16 KB aligned (static checks only); iOS device +
simulator built, and `capi_smoke` in the iOS Simulator with the real model gave `engine_create`
5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー` (GitHub-hosted runner; not comparable with the local
timings above). Both IL2CPP players ran on `b481dc9` with the release libraries (below). 🚧 Not
rebuilt locally and no Android C smoke on the emulator on `b481dc9`.
<!-- TODO(verify): local iOS / Android build and smoke results (Simulator, emulator) on pin b481dc9. -->

**Rebuild on the previous pin `09bec65`.** After the pin moved to pymecari `09bec65` (google/mecari `8c688b8`;
the C ABI header is unchanged), both targets were rebuilt and re-checked locally on the same Mac
(macOS 26.2, Apple M4 Max), 2026-12-15:

| | Result |
|---|---|
| iOS device `libmecari_capi.a` | 19,691,136 B |
| iOS simulator `libmecari_capi.a` | 19,721,768 B; `MecariCapi.xcframework` built; Simulator C smoke OK (`mecari_engine_analyze_json` ~0.55 ms per call in that run) |
| Android `libmecari_capi.so` (stripped) | 4,117,216 B; NDK 28.2, API 24, every `PT_LOAD` 16 KB-aligned, 12 exports, `DT_NEEDED` `liblog`/`libc`/`libm`/`libdl`; emulator smoke OK |

The ~0.55 ms figure is from a single smoke run, not a benchmark, and is not comparable with the table above.

**Unity IL2CPP players on the current pin** (§6; 2026-12-16, same Mac, macOS 26.2, Apple M4 Max,
Xcode 26.0.1, Unity 6000.3.19f1). The libraries are the `v0.1.0-preview.1` draft release artifacts
(checked against its `SHA256SUMS`, `mecari_build_info` → `0.1.dev1+gb481dc9`):

| Player | Library | Result |
|---|---|---|
| iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64) | `ios-simulator-arm64` `libmecari_capi.a`, 19,527,728 B | ✅ `backend = native`, `isRealInference = true`, ABI 1; analysis 34.4 ms |
| Android emulator (arm64-v8a, API 36, 4 KB pages) | `android-arm64` `libmecari_capi.so`, 3,974,112 B | ✅ `backend = native`, `isRealInference = true`, ABI 1; analysis 39.2 ms |

Both builds had 0 `error CS`, and both players printed `今日はいい天気ですね。` → `きょーわいーてんきですね` with
the accent phrases 今日は (1, HLL) · いい (1, HL) · 天気ですね (1, HLLLLL). The analysis times are one
smoke-test call each (emulator / simulator), not benchmarks. The same players were first run on
pymecari `e574794` (before the pin moved to `09bec65`) with the same output.

## 2. How it is built

Same principle as the desktop build: uMecari has no inference code of its own. The sources are
pymecari's (`native/upstream/PYMECARI` pins the pymecari commit and, through it, upstream
google/mecari). [native/mobile/build_mobile.sh](../native/mobile/build_mobile.sh):

1. Checks out pymecari at the pin (default `build/pymecari`, shared with `scripts/build_native.sh`).
2. Calls pymecari's own `prepare_workspace()` from `scripts/build_native.py`: upstream Mecari
   (`git archive`) + pymecari `patches/*.patch` + `//pymecari_native`.
3. Overlays the mobile parts:
   - `native/mobile/patches/*.patch` — staged patches, applied in lexical order. None at pin
     `b481dc9` (the directory holds only a README): the former `0200-android-gloop-bionic.patch`
     (Gloop `gloop/base/port.h` uses Bionic's `<byteswap.h>` instead of redefining `bswap_16/32`)
     is fixed in pymecari `b481dc9` as `patches/0004-gloop-android-bionic.patch` and was removed.
   - `native/mobile/BUILD.bazel` → `//umecari_mobile`: `cc_static_library` (iOS) and the Android
     `cc_binary(linkshared)` with the version script (`mecari_*` only),
     `-z max-page-size=16384`, `-z start-stop-visibility=hidden`, `--gc-sections`.
   - Android only: `native/mobile/module_android.bazel` is appended to `MODULE.bazel`
     (`rules_android_ndk` 0.1.5, `api_level = 24`, `register_toolchains("@androidndk//:all")`).
4. Runs Bazel 9 with `--config=opt` and the target platform; host tools (flatc, protoc, ICU data
   tools) are built for the host as usual.

```bash
# iOS: device + simulator slices and build/native/ios/MecariCapi.xcframework (macOS + Xcode)
native/mobile/build_mobile.sh ios
native/mobile/smoke_ios_sim.sh build/models/mecari_prons_pitch.bin.xz

# Android (macOS or Linux host; ANDROID_NDK_HOME or the newest NDK in the SDK)
native/mobile/build_mobile.sh android-arm64
native/mobile/verify_android.sh build/native/android-arm64                       # static checks
native/mobile/verify_android.sh build/native/android-arm64 --adb model.bin.xz    # + run via adb
```

| Target | Bazel platform | Toolchain |
|---|---|---|
| iOS device | `@@apple_support+//platforms:ios_arm64`, `--ios_minimum_os=13.0` | apple_support (Xcode clang) |
| iOS simulator | `@@apple_support+//platforms:ios_sim_arm64` | apple_support |
| Android | `//umecari_mobile:android_arm64` (`@platforms//os:android`, `cpu:arm64`) | rules_android_ndk (`@androidndk`) |

### Workarounds found

| Problem | Cause | Fix |
|---|---|---|
| `libintl.h` not found (xz) | BCR `xz` 5.4.5.bcr.9's `config.lzma-android.h` sets `ENABLE_NLS` | `--per_file_copt=external/xz.*/src/common/.*@-DTUKLIB_GETTEXT=0` (what BCR xz already does on Windows) |
| `getgrnam_r` / `getgrgid_r` undeclared (Gloop `nsscache.cc`) | Bionic declares them from API 24 | Android API level 24 (Android 7.0) |
| `static declaration of '__builtin_bswap16' follows non-static declaration` (Gloop `port.h`) | Bionic defines `bswap_*` as macros | Fixed in pymecari `b481dc9` (`patches/0004-gloop-android-bionic.patch`); earlier pins used uMecari's staged `native/mobile/patches/0200-android-gloop-bionic.patch` (removed). ✅ The Android build without it succeeded in GitHub Actions ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)); not yet rebuilt locally or run on the emulator on `b481dc9` |
| `__start_pb_defaults` / `__stop_pb_defaults` exported | lld synthesizes section start/stop symbols (upb) outside the version script | `-Wl,-z,start-stop-visibility=hidden` |
| Simulator process hangs in `open(2)` | TCC: simulator processes cannot get access to `~/Desktop`, `~/Documents`, … | `smoke_ios_sim.sh` copies the executable and the model to `$TMPDIR` first |

## 3. Android details

- `libmecari_capi.so`: **4.1 MB** stripped (`--strip-unneeded`); the unstripped library (13.6 MB,
  DWARF) is kept in `symbols/arm64-v8a/` (layout of a Play Console native debug symbols zip).
- Exports exactly the 12 ABI v1 functions (`native/capi/exported_symbols.txt`).
- `DT_NEEDED`: `liblog.so libc.so libm.so libdl.so` only — libc++ is linked statically
  (`c++_static`), no `libc++_shared.so` is needed. `__cxa_atexit` / `__cxa_finalize` are Bionic
  libc symbols.
- Every `PT_LOAD` segment is aligned to 16 KB (`0x4000`), as required for Google Play apps that
  target Android 15+ on 16 KB-page devices.
- Minimum API level **24**. A Unity project must set *Player Settings → Other Settings →
  Minimum API Level* to 24 or higher.

## 4. iOS details

- `libmecari_capi.a` is one static archive with the C ABI and every dependency (Abseil, protobuf,
  ICU 78 + its embedded data slice, re2, flatbuffers, xz/liblzma, zlib, xxhash, marisa-trie,
  libunibreak, subako_nlp, Gloop subset). Archive size 19.7 MB per slice (38 MB xcframework), but
  the linker dead-strips most of it: a device executable linking it (`-Wl,-dead_strip`) is
  5.3 MB (4.5 MB with `strip -x`).
- External dependencies: `libc++` and **CoreFoundation** (Abseil's time zone lookup). Nothing
  else beyond libSystem; no Objective-C, no Foundation.
- Only the 12 `mecari_*` functions are the API, but the archive necessarily also contains the
  global symbols of its dependencies. ICU's C API is versioned (`u_strlen_78`, …) and Abseil uses an
  inline `lts_*` namespace, but **liblzma (`lzma_*`), zlib (`inflate`, `crc32`, …), xxhash
  (`XXH*`) and protobuf (`google::protobuf::*`) are not renamed**. If another iOS plugin in the same
  app links its own static copy of one of these, the link can fail with duplicate symbols. Linking
  against the system `libz.tbd` at the same time does not cause duplicate-symbol errors.

## 5. Unity integration

| | iOS | Android |
|---|---|---|
| File | `Runtime/Plugins/iOS/libmecari_capi.a` | `Runtime/Plugins/Android/arm64-v8a/libmecari_capi.so` |
| Importer template | [`native/unity-meta/iOS/libmecari_capi.a.meta`](../native/unity-meta/iOS/libmecari_capi.a.meta) | [`native/unity-meta/Android/arm64-v8a/libmecari_capi.so.meta`](../native/unity-meta/Android/arm64-v8a/libmecari_capi.so.meta) |
| Importer settings | iOS only, CPU ARM64, `FrameworkDependencies: CoreFoundation;` | Android only, CPU ARM64 |
| P/Invoke library name | `"__Internal"` (`NativeMethods.LibraryName` under `UNITY_IOS && !UNITY_EDITOR`) | `"mecari_capi"` |
| Scripting backend | IL2CPP (the only backend on iOS) | IL2CPP (required for ARM64) |
| Minimum OS | iOS 13.0 (deployment target of the archive) | API 24 (Android 7.0) |
| Install label | `ios-arm64` → `Plugins/iOS/` (CPU `ARM64`); `ios-simulator-arm64` → `Plugins/iOS/Simulator/` (CPU `ARM64Simulator`) | `android-arm64` → `Plugins/Android/arm64-v8a/` |

```bash
scripts/install_native.sh ios-arm64           build/native/ios-arm64
scripts/install_native.sh ios-simulator-arm64 build/native/ios-simulator-arm64
scripts/install_native.sh android-arm64       build/native/android-arm64
```

- **Packages.** A release built by `release.yml` contains these three mobile plugins next to the desktop
  ones (no release exists yet). A local dry run staged the package with the macOS universal, Android
  and iOS (device + simulator) plugins, installed it into fresh Unity 6000.3.19f1 projects (`file:`,
  `git+file://` upm tag, `.tgz`) with 0 errors and real inference in the Editor; the mobile plugins of
  that package were not run in a player. On `main`/`develop` the plugins are not committed: install
  them with the commands above.

- **iOS linking.** Unity copies `.a` plugins into the generated Xcode project and links them into
  `UnityFramework` statically; `DllImport("__Internal")` binds the symbols at link time, so a
  missing archive shows up as an *undefined symbol `_mecari_…`* Xcode link error, not at run time.
  Unity already links libc++ (IL2CPP is C++). No `-ObjC`/`-all_load` flags are needed.
- **iOS Simulator.** The device archive (`Plugins/iOS/libmecari_capi.a`, CPU `ARM64`) is **silently
  dropped** from *Target SDK = Simulator SDK* builds — no error, the Xcode link then fails or the
  symbols are missing. Install the simulator slice with its own importer settings instead:
  `scripts/install_native.sh ios-simulator-arm64 build/native/ios-simulator-arm64` →
  `Plugins/iOS/Simulator/libmecari_capi.a` with CPU `ARM64Simulator`
  ([`native/unity-meta/iOS/Simulator/libmecari_capi.a.meta`](../native/unity-meta/iOS/Simulator/libmecari_capi.a.meta)),
  and set `PlayerSettings.iOS.simulatorSdkArchitecture = ARM64`. Device builds use
  `scripts/install_native.sh ios-arm64 …` (CPU `ARM64`). Intel simulators are not built.
- **Managed stripping.** `NativeMethods` is marked `[Preserve]`; keep that when changing it.
- **Player minimum versions.** The library itself needs API 24 / iOS 13.0 (simulator 14.0). The
  verified Unity 6000.3.19f1 Android player was built with minSdk 25 and targetSdk 36, which satisfies it.
- **Model file on Android.** `StreamingAssets` is inside the APK/AAB on Android
  (`jar:file://…!/assets/…`), so `File.ReadAllBytes(Application.streamingAssetsPath + …)` fails.
  Read the model with `UnityWebRequest` (`DownloadHandlerBuffer`) and pass the bytes to the engine
  (the C ABI takes the model as a byte buffer, not a path). Alternatively copy it once to
  `Application.persistentDataPath`. On iOS `StreamingAssets` is a normal directory and
  `File.ReadAllBytes` works.
- **Memory / startup.** The `prons_pitch` model is 25.9 MB compressed; `mecari_engine_create`
  decompresses and verifies it (~0.7–1.1 s in the emulator/simulator above). Create the engine
  once, off the main thread, and reuse it.

## 6. Unity player smoke test (IL2CPP)

Both players run the demo's smoke runner (`Assets/Demo/Scripts/MecariSmokeRunner.cs`), which loads a
model from a path, analyzes one sentence, writes a JSON result and quits. Verified locally with Unity
6000.3.19f1 (IL2CPP), the pymecari-built library (pin `b481dc9`, release artifacts) and the real
`prons_pitch` model; results in §1.

### iOS Simulator

1. Install the simulator slice: `scripts/install_native.sh ios-simulator-arm64 build/native/ios-simulator-arm64`
   (CPU `ARM64Simulator`; a CPU `ARM64` plugin is silently left out of Simulator SDK builds).
2. Player Settings: *Target SDK* = Simulator SDK and `PlayerSettings.iOS.simulatorSdkArchitecture = ARM64`.
   Build the Xcode project, build it for the simulator with Xcode, install the app with `xcrun simctl install`.
3. **Model location.** Simulator apps cannot read `~/Desktop`, `~/Documents`, … (TCC). Copy the model
   into the app's data container (`xcrun simctl get_app_container <device> <bundle id> data`).
4. **Arguments.** iOS players get empty command-line arguments under IL2CPP, so the smoke runner also
   reads environment variables. With `simctl`, prefix them with `SIMCTL_CHILD_`:

   ```bash
   SIMCTL_CHILD_UMECARI_SMOKE_MODEL=<model path in the container> \
   SIMCTL_CHILD_UMECARI_SMOKE_OUT=<result.json in the container> \
   SIMCTL_CHILD_UMECARI_SMOKE_TEXT=今日はいい天気ですね。 \
     xcrun simctl launch --console <device> <bundle id>
   ```

No device run yet.

### Android emulator

1. Install the library: `scripts/install_native.sh android-arm64 build/native/android-arm64`.
   Build an IL2CPP APK for arm64-v8a (verified: 19,069,693 B on `b481dc9`, minSdk 25, targetSdk 36).
2. **Model location.** A model pushed with `adb push` into `/sdcard/Android/data/<pkg>/files/` is not
   readable by the app (`UnauthorizedAccessException`) until you run `adb shell chmod 0666 <file>`.
   Alternatively copy it into a path the app owns.
3. **Immersive-mode dialog.** On a fresh emulator the first-launch immersive-mode confirmation keeps
   Unity on the splash screen. Dismiss it once:
   `adb shell settings put secure immersive_mode_confirmations confirmed`.
4. **Arguments.** The Unity 6 default activity is `com.unity3d.player.UnityPlayerGameActivity`;
   pass player arguments through the `unity` extra:

   ```bash
   adb shell am start -n <pkg>/com.unity3d.player.UnityPlayerGameActivity \
     -e unity "'-umecariSmoke -umecariModel <path> -umecariOut <path>'"
   ```

Verified on an arm64 emulator (API 36, 4 KB pages) only; no physical device and no 16 KB-page image.

## 7. CI

[`.github/workflows/native-mobile.yml`](../.github/workflows/native-mobile.yml) runs on pushes to
`main`/`develop` that touch `native/**`, and on `workflow_dispatch` (`targets: all|ios|android`).

- `ios` (macos-15): `build_mobile.sh ios`, checks the 12 `_mecari_*` definitions and the platform
  of each slice, downloads the model (checksum-verified) and runs `smoke_ios_sim.sh`.
- `android` (ubuntu-24.04): uses the NDK preinstalled on the runner (`ANDROID_NDK_LATEST_HOME`),
  host tools are built with `/usr/bin/clang`, then `verify_android.sh` (alignment, exports,
  dependencies). The library is not executed in CI.
- `release.yml` calls `native-mobile.yml` (`workflow_call`, `targets: all`) and ships the
  `android-arm64`, `ios-arm64` and `ios-simulator-arm64` plugins in the UPM package.

Runs on GitHub (GitHub-hosted runners):

- ✅ Pin `09bec65`, commit `e0179eb`: [run 49474627087](https://github.com/ayutaz/uMecari/actions/runs/49474627087),
  jobs `iOS arm64 (device + simulator)` and `Android arm64-v8a` green.
- ✅ Pin `b481dc9`, commit `ff728ea` (2026-12-15): [run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362),
  both jobs green — the first build **without** the removed `0200` Android patch. Android: ELF checks,
  every `LOAD` segment ≥ 16 KB aligned (static checks only). iOS: `capi_smoke` in the Simulator with the
  real model, `engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`.

CI does not run a Unity player, an Android emulator or a device.
