# Troubleshooting

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

First step for any native problem: open **Tools > uMecari > Native Status** (logs a report to
the Console) or the native status section of **Tools > uMecari > Analyzer** / **Model Manager**. It shows the selected
backend, whether the library loaded, its ABI version, its `build_info` JSON, and which
`Runtime/Plugins/<platform>/` folders contain binaries.

Related: [BUILDING.md](BUILDING.md), [MODELS.md](MODELS.md), [DISTRIBUTION.md](DISTRIBUTION.md),
[ARCHITECTURE.md](ARCHITECTURE.md), [API.md](API.md).

---

## Native library

### `MecariNativeException`: "... could not be loaded" (`DllNotFoundException`)

Message (from `NativeBackend`):

```
The uMecari native library 'mecari_capi' could not be loaded: <inner message> Expected file:
mecari_capi.dll (Windows), libmecari_capi.so (Linux/Android), libmecari_capi.dylib (macOS),
static link (iOS). In Unity, install it under
Packages/com.ayutaz.umecari/Runtime/Plugins/<platform>/ (scripts/install_native.sh). In plain
.NET set the UMECARI_NATIVE_LIB environment variable to the library path. WebGL has no native
backend; register a WebGL backend with MecariBackends.Register.
```

Check, in this order:

1. **The package has binaries.** `main` / `develop` and a Git URL without a release tag contain
   **no** native binaries. Install a release (`#upm/vX.Y.Z` or the release `.tgz`, see
   [DISTRIBUTION.md](DISTRIBUTION.md)) or build them yourself ([BUILDING.md](BUILDING.md)).
2. **The file is in the right folder** (`Runtime/Plugins/macOS/`, `Linux/x86_64/`,
   `Windows/x86_64/`, `Android/arm64-v8a/`).
3. **Its `.meta` import settings** enable the current platform and CPU (select the file and look
   at the Inspector). `scripts/install_native.sh` copies the prepared `.meta` from
   `native/unity-meta/`; a library copied by hand gets default settings and may be excluded from
   the Editor or the player.
4. **Retry after installing a library.** A load that failed because the library was not found,
   had the wrong format or lacked an entry point is **not** cached: the next call tries again, and
   **Refresh** in **Tools > uMecari > Native Status** shows the newly installed library. Two failures
   stay cached for the process (restart the Editor): an ABI version mismatch of a library that did
   load, and a failed static initializer (`TypeInitializationException`). Whether the OS / Unity
   lets a dylib or DLL that is already loaded be replaced in a running Editor is a separate question;
   when you replace an existing library, restart the Editor.
5. **Plain .NET**: `UMECARI_NATIVE_LIB` must be an absolute path to an existing file; otherwise
   the OS default search is used.

### ABI mismatch / `EntryPointNotFoundException`

```
The native library 'mecari_capi' implements C ABI v<N>, but this version of uMecari requires
ABI v1. Rebuild/reinstall the native plugin that ships with this package version.
```

or `... is missing an expected entry point (wrong or outdated library?)`. The library does not
match the C# package (for example an old copy elsewhere on the search path, or a library built
from another commit). Reinstall the binaries that belong to the package version. Check the
`build_info` in Native Status: `abi_version`, `pymecari_native_version`, `upstream_commit`
(the library is built from pymecari's native layer; compare with `native/upstream/PYMECARI` and the
`build_info.json` next to the binary). Since pin `b481dc9`, `pymecari_native_version` carries a
version with the pymecari commit (for example `0.1.dev1+gb481dc9`); libraries built from the previous
pin `09bec65` read `0.0.0+unknown`. In that case identify the build by `upstream_commit` and the
`pymecari_commit` in `build_info.json` instead.

### `BadImageFormatException` ("wrong architecture or format for this process")

The library's CPU architecture does not match the process: for example an arm64 dylib in an
Intel (or Rosetta) Editor, or an x64 DLL in an ARM64 Windows Editor. Use the binary for the
Editor's architecture. A universal (arm64 + x86_64) macOS dylib built with `lipo` works for both
(✅ built locally on macOS 26.2 / Apple M4 Max from pin `b481dc9`: 10,631,656 B; output of all 4 models ×
391 sentences byte-identical to `tests/golden/` for the arm64 slice and for x86_64 under Rosetta;
[BUILDING.md](BUILDING.md#6-install-into-the-upm-package)). Release packages are meant to contain it; the CI job
that produces it (`macos-universal` in `native-build.yml`) passed on `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185),
10,600,232 B, golden 391/391 on the arm64 slice), but no release has been built yet (🚧).

### macOS: "cannot be opened because the developer cannot be verified" / Gatekeeper

The dylib is not signed or notarized. Files downloaded by a browser carry the quarantine
attribute. Remove it, and if needed apply an ad-hoc signature:

```bash
xattr -dr com.apple.quarantine Packages/com.ayutaz.umecari/Runtime/Plugins/macOS
codesign --force --sign - Packages/com.ayutaz.umecari/Runtime/Plugins/macOS/libmecari_capi.dylib
```

Packages installed through the Unity Package Manager (git clone) are normally not quarantined.
For a shipped macOS player, sign the whole app with your own identity.
<!-- TODO(verify): whether release dylibs are signed/notarized, and whether quarantine occurs for UPM Git URL / tarball installs -->

### Linux: `GLIBC_2.xx not found`

Linux binaries are built in a `manylinux_2_28` container, so they should run on **glibc 2.28 or
newer** (RHEL/Alma/Rocky 8+, Debian 10+, Ubuntu 18.10+). `scripts/smoke_native.sh` prints the
highest `GLIBC_` / `GLIBCXX_` versions the library needs. Measured once locally: `linux-aarch64`, built in
the `manylinux_2_28_aarch64` container (Docker on an Apple silicon Mac, static libstdc++, previous pin
`e574794`), needs at most `GLIBC_2.27`, `GLIBCXX_3.4.21`, `CXXABI_1.3.11`. On the previous pin `09bec65`
the CI-built libraries (GitHub Actions Native Build, [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)) need at most `GLIBC_2.27` and
`GLIBCXX_3.4.21` for both `linux-x86_64` and `linux-aarch64`. ✅ On the current pin `b481dc9` the CI-built
libraries ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), manylinux_2_28) need the same: at most `GLIBC_2.27` and
`GLIBCXX_3.4.21` for both `linux-x86_64` (5,818,824 B) and `linux-aarch64` (5,991,768 B). No Unity Editor or
player has been run on Linux yet (🚧).
<!-- TODO(verify): Unity Editor / player on Linux with the CI-built library -->

### Windows: the DLL is present but does not load

Make sure the DLL is x64 (or ARM64 for an ARM64 Editor/player) and that no other
`mecari_capi.dll` is found first on `PATH`. The Windows DLLs have only been built and tested by GitHub
Actions: on the current pin `b481dc9` windows-x64 (clang-cl 22.1.3, static CRT) passed the export,
dependency, smoke and golden checks ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), windows-arm64 likewise
([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)); on the previous pin `09bec65`
`dumpbin /dependents` listed only `KERNEL32`, `ADVAPI32` (x64) and `dbghelp`. No Unity Editor or player has run on
Windows yet, so whether anything else must be installed has not been checked on a real Windows machine.
<!-- TODO(verify): Unity Editor / player on Windows; whether the VC++ runtime is required on a clean machine -->

### Editor crash or leak after script recompilation / leaving Play Mode

Native engines must be released before a domain reload. The package does this automatically:
`MecariEditorLifecycle` calls `MecariRuntime.ShutdownAll()` on `beforeAssemblyReload` and on
`ExitingPlayMode`, and `MecariUnityBootstrap` calls it on `Application.quitting`. If you disable
domain reload ("Enter Play Mode Options"), or keep analyzers in static fields, dispose them
yourself (`analyzer.Dispose()` or `MecariRuntime.ShutdownAll()`). Using an analyzer after
shutdown throws `ObjectDisposedException`.

---

## Models

Full details: [MODELS.md](MODELS.md) §4–§5.

| Error (`MecariModelException.Kind`) | Typical cause | Fix |
|---|---|---|
| `IntegrityMismatch` | Size or SHA256 differs from the catalog: corrupt or truncated download, a proxy that rewrites content, a file from another release, a renamed file. | Delete the cached model (**Tools > uMecari > Model Manager** or `manager.Delete(model)`) and download again. Compare with the SHA256 values in [MODELS.md](MODELS.md). |
| `NotFound` | Offline mode (`OfflineMode = true` or `UMECARI_OFFLINE=1`) and the model is not cached; or a StreamingAssets path that does not exist. | The message gives the URL, SHA256 and expected path. Place the file there, turn offline mode off, or load from bytes / StreamingAssets. |
| `DownloadFailed` | HTTP 404 (wrong mirror URL), network errors after `MaxRetries`, `DownloadAsync(force: true)` in offline mode. | Check connectivity and the URL in the message. When the last attempt failed in the downloader, the exception is a `MecariDownloadException` (a `MecariModelException`) with `IsTransient` and `HttpStatusCode`. |
| `TooLarge` | Download exceeded `SizeBytes × MaxSizeFactor` (an HTML error page or a wrong file), or the native decompressed size exceeded `MaxDecompressedBytes`. | Check the URL; raise `MecariSettings.MaxDecompressedBytes` only for custom models. |
| `Busy` | Another caller or process holds the model's `.lock` longer than `LockTimeout` (default 10 min); or `Delete(model, TimeSpan.Zero)` was called while the model is being downloaded or verified (that overload never waits). | Wait for the other download to finish. Do not delete the `.lock` file. Avoid two Unity processes (Editor + player) downloading into the same cache at once. |
| `LoadFailed` | The native loader rejected the bytes (not a Mecari model, damaged xz). | Re-download; check that you pass the `.bin.xz` (or raw `.bin`) and not, for example, a `.bytes` wrapper with extra data. |

Cancelling a download (`CancellationToken`) always ends in `OperationCanceledException`, whatever
error the transport reported while it was being cancelled; it is not retried and not reported as
`DownloadFailed`. A timeout you did not request (for example `HttpClient.Timeout`) is a transient
download error and is retried. `MecariRuntime.ShutdownAll()` (domain reload, leaving Play Mode, quit)
during analyzer creation also ends in `OperationCanceledException`.

### `Delete` blocks the Editor / main thread

`MecariModelManager.Delete(model)` waits up to `LockTimeout` for the model lock. On the Unity main
thread with the `UnityWebRequest` downloader, the download that holds the lock cannot progress while
the main thread waits. Call `Delete(model, TimeSpan.Zero)` there: it never blocks and throws `Busy` at
once while the model is busy (the Model Manager window does this).

### Downloads behind a proxy

- **Unity** uses `UnityWebRequestModelDownloader`, which goes through the platform network stack
  (system proxy, certificate store).
- **Plain .NET** uses `HttpClientModelDownloader` with a shared `HttpClient` (default system
  proxy handling of .NET). For a custom proxy, pass your own client:
  `new HttpClientModelDownloader(new HttpClient(new HttpClientHandler { Proxy = ..., UseProxy = true }), ownsClient: true)`
  to `new MecariModelManager(cacheDir, downloader)`.
- Or download the file elsewhere and pre-seed the cache / use offline mode ([MODELS.md](MODELS.md) §3).

### `await` never finishes / Editor freezes during download

`UnityWebRequestModelDownloader` runs on the main thread through `MecariMainThread`. Blocking the
main thread on a download (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) deadlocks. Always
`await` `CreateAsync` / `EnsureModelAsync`.

### Android: model in StreamingAssets is "not found"

On Android, StreamingAssets live inside the APK (`jar:file://...`) and cannot be opened with
`File` APIs or `CreateFromFile`. Use `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`,
`MecariStreamingAssets.LoadBytesAsync` or `MecariStreamingAssets.GetFilePathAsync` (which copies
the file to `persistentDataPath/uMecari/streaming/`). These read through `UnityWebRequest`. When you
pass a `MecariModelSpec`, the size and SHA256 are checked on every platform; on Android a copy that does
not match is extracted again once, then `IntegrityMismatch` is thrown. Concurrent requests for the same
file share one extraction. Details: [MODELS.md](MODELS.md).
Android support itself is 🚧 (see [Android](#android) below).

---

## Platforms

### WebGL: `MecariNativeException` (`Unimplemented`)

```
uMecari has no native backend on WebGL. The Unity layer must register the WebGL backend with
MecariBackends.Register(...) before use.
```

WebGL status: ✅ a Unity WebGL build runs with real inference in **headless Chrome 159 on macOS** (local
server) on Unity 6000.0.87f1 and 6000.3.19f1; other browsers, devices, model download on WebGL and
Unity 6000.5+ are 🚧 ([WEBGL.md](WEBGL.md) §6). WebGL has no native (dynamic) library;
instead `MecariWebGLBackend` calls a wasm32 static archive (`libmecari_capi_webgl.a`) linked into the
player, and registers itself with `MecariBackends.Register` at startup in WebGL players. You see this
error when that backend is not registered (for example the build does not include
`UMecari.Runtime`, or code runs before `SubsystemRegistration`). A missing or mismatched archive
(`libmecari_capi_webgl_em3.a` / `_em4.a` for the editor's Emscripten line) fails earlier, at link time,
with undefined `mecari_*` symbols. Ship the model in StreamingAssets and load it with
`MecariUnityAnalyzer.CreateFromStreamingAssetsAsync` (verified in the browser), or pass the bytes to
`CreateFromBytes`. In-browser model download is not verified (CORS on GitHub release assets,
IndexedDB quotas).

### WebGL link: `wasm-ld: error: duplicate symbol: UCaseMap::UCaseMap(...)`

The archive was built without `-DUCaseMap=UMecariUCaseMap`. Unity's WebGL player links its own ICU 73,
and ICU does not version the C++ struct `UCaseMap`, so it clashes with the ICU inside the archive.
Rebuild the archive with the current `native/webgl/build_webgl.sh` (it adds the define) and install it
again with `install_webgl.sh`. Details: [WEBGL.md](WEBGL.md) §4.

### WebGL build: `llvm-ar: error: ... invalid relocation type: 26`

Both `libmecari_capi_webgl_em3.a` and `_em4.a` reached the build. PluginImporter define constraints are
not applied to native static libraries; the editor script `MecariWebGLPluginSelector` (in
`UMecari.Editor`) keeps only the archive for the editor's Emscripten line. Make sure the package's
Editor assembly compiles (no compile errors in the project) so the selector runs, or keep only the
archive for your editor line in `Runtime/Plugins/WebGL/`. Details: [WEBGL.md](WEBGL.md) §3.

### WebGL: `CreateFromStreamingAssetsAsync` (or another `await`) never finishes in the browser

WebGL players have no threads. A `ConfigureAwait(false)` continuation of a task that completed
asynchronously on the main thread (e.g. a `UnityWebRequest`) is queued to the ThreadPool, which never
runs there, so the `await` never resumes. uMecari's Unity glue resumes on the captured context in WebGL
players (`MecariMainThread.ContinueOnCapturedContext`); before that fix it hung after fetching the
model. In your own code, do not use `ConfigureAwait(false)` on such awaits in WebGL players, and never
wrap uMecari calls in `Task.Run` there.

### `install_webgl.sh`: "was built with emscripten 3.1.38 but UNITY_EMSCRIPTEN=..."

Set `UNITY_EMSCRIPTEN` to the exact content of the editor's
`PlaybackEngines/WebGLSupport/BuildTools/Emscripten/emscripten/emscripten-version.txt`. Unity
6000.0.87f1 and 6000.3.19f1 report `3.1.39-git` (an upstream snapshot after 3.1.38), which the script
maps to release 3.1.38, the version the em3 archive is built with. A plain `X.Y.Z` must match the
archive exactly. Details: [WEBGL.md](WEBGL.md) §3.

### IL2CPP: missing types or methods after stripping

The package ships `Runtime/link.xml`, which preserves the `UMecari.Core` and `UMecari.Runtime`
assemblies completely, and the P/Invoke declarations are blittable (no marshalling code
generation). If you see `MissingMethodException` / `EntryPointNotFoundException` only in IL2CPP
players, make sure the package's `link.xml` is not excluded by your build pipeline and report an
issue. IL2CPP status (🚧 overall): verified locally with Unity 6000.3.19f1 in an **iOS Simulator**
player (iPhone 17 Pro, iOS 26.0, arm64) and an **Android** player on an arm64 emulator (API 36), both
with real native inference ([MOBILE.md](MOBILE.md#6-unity-player-smoke-test-il2cpp)), and with Unity
6000.0.87f1 and 6000.3.19f1 in **WebGL** players run in headless Chrome 159 on macOS
([WEBGL.md](WEBGL.md) §6); all of them were re-run on the current pin `b481dc9` (2026-12-16; iOS / Android with
the `v0.1.0-preview.1` release libraries). On Unity 6000.0.87f1 no IL2CPP player other than WebGL has been run. Standalone IL2CPP
players (macOS, Windows, Linux) have not been run (the Mac IL2CPP module is not installed), and
`unity-il2cpp.yml` has not run on CI (the Unity license secrets are not configured).
<!-- TODO(verify): standalone IL2CPP player results (macOS/Windows/Linux) and the managed stripping level tested -->

### iOS

🚧 Verified in the iOS Simulator only: the native static library / XCFramework passes its smoke test,
and a Unity 6000.3.19f1 IL2CPP player ran real inference in the Simulator (iPhone 17 Pro, iOS 26.0,
arm64; library from the earlier pin `e574794`). On `b481dc9` the GitHub Actions Native Mobile run built the
device and simulator libraries and passed `capi_smoke` in the iOS Simulator with the real model ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362));
the Unity player has not been re-run on `b481dc9`. No device run yet ([MOBILE.md](MOBILE.md)). iOS links the library statically (`__Internal`).

### iOS Simulator: undefined `_mecari_*` symbols, `EntryPointNotFoundException` or `DllNotFoundException`

A plugin with CPU `ARM64` (the device archive) is **silently dropped** from *Simulator SDK* builds.
Install the simulator slice, which uses CPU `ARM64Simulator`
(`scripts/install_native.sh ios-simulator-arm64 build/native/ios-simulator-arm64` →
`Plugins/iOS/Simulator/libmecari_capi.a`), and set `PlayerSettings.iOS.simulatorSdkArchitecture = ARM64`.
See [MOBILE.md](MOBILE.md#5-unity-integration).

### iOS Simulator: model file cannot be read (hangs or access errors)

Simulator apps cannot read `~/Desktop`, `~/Documents`, … (macOS privacy / TCC). Copy the model into
the app's data container (`xcrun simctl get_app_container <device> <bundle id> data`) or ship it in
StreamingAssets.

### Android

🚧 Verified on an emulator only: `libmecari_capi.so` (arm64-v8a, API 24, 16 KB-aligned) passes its smoke
test, and a Unity 6000.3.19f1 IL2CPP player (minSdk 25, targetSdk 36) ran real inference on an arm64
emulator (API 36, 4 KB pages). On `b481dc9` the GitHub Actions Native Mobile run built the `.so` without the
former `0200` staging patch and passed the ELF / 16 KB `LOAD` alignment checks
([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362); static checks only), and the IL2CPP player was re-run on the emulator
with the `.so` of the `v0.1.0-preview.1` release (2026-12-16); the C smoke on the emulator was not re-run. No
physical-device run and no 16 KB-page device/image yet ([MOBILE.md](MOBILE.md)). For models in StreamingAssets see
[the section above](#android-model-in-streamingassets-is-not-found).

### Android: `UnauthorizedAccessException` when loading a model pushed with `adb`

A file pushed with `adb push` into `/sdcard/Android/data/<pkg>/files/` is owned by the shell user and
not readable by the app. Run `adb shell chmod 0666 <file>`, or let the app copy / download the model
into a path it owns (`Application.persistentDataPath`).

### Android emulator: player stays on the Unity splash screen

On a fresh emulator the immersive-mode confirmation dialog blocks the player. Dismiss it once:
`adb shell settings put secure immersive_mode_confirmations confirmed`. To pass arguments to a Unity 6
player use the `unity` extra of the default activity `com.unity3d.player.UnityPlayerGameActivity`
(`adb shell am start -n <pkg>/com.unity3d.player.UnityPlayerGameActivity -e unity "'-arg …'"`).

---

## Results that look wrong

| Symptom | Explanation |
|---|---|
| `MecariToken.SemioticType` is always `null` | The current native layer (pymecari's) fills `semiotic_type` when Mecari provides one: the golden data generated with the pymecari-built library (macOS arm64) contains `INTEGER`, `DECIMAL`, `DIGITS`, `MONEY`, `DATE_YMD`, `TIME_OF_DAY_24`, `FRACTION`, …. `null` for an ordinary token is normal. If it is `null` for numbers, dates and amounts too, you are running an old library (the former uMecari PoC never reported it): check `upstream_commit` / `pymecari_commit` in `build_info` and reinstall the binaries of your package version. |
| `MecariNativeException` / `MecariAnalysisException` with `Unimplemented` from `AnalyzeCorpus` | Only the former uMecari PoC library returned `MECARI_UNIMPLEMENTED`. pymecari's native layer implements `mecari_engine_analyze_corpus` (official CLI output formats); reinstall the binaries that belong to your package version. It is only used for compatibility tests. The comparison with the official CLI ran locally (Linux aarch64 in Docker, all 4 models, 379 compared lines matched, see [the CLI note below](#official-cli-crashes-when-run-outside-bazel-bin-compatibility-tests)); `compatibility.yml` also passed on GitHub (Linux x86_64, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)). |
| Readings are random-looking kana (か, き, く, ...) | You are using `MockBackend`. It is **test-only** and does no inference (`Backend.IsRealInference == false`). It is never selected implicitly; remove `MecariBackends.Override` or `MecariSettings.Backend = new MockBackend()`. |
| `AccentType` is `null` | No accent information. Usually the model has no pitch accent (`readings`, `prons`, `tenji`): use a `*_pitch` model. With a pitch model, an accent phrase is `null` when Mecari gave no accent for a part before the nucleus (for example a word longer than upstream's accent limit); `MecariMoraProsody.HasAccentInfo` is then `false` and its `AccentType` 0 is only a placeholder. `0` means heiban (flat), never "unknown". See [PHONEMES.md](PHONEMES.md). |
| `は` is read as `は` instead of `わ`, no long vowels | You use a `readings` model (furigana style). Use `prons` / `prons_pitch` for TTS-style pronunciations. |
| A special token such as `sil-m` for `。` | Special pronunciations (`IsSpecial == true`) are skipped by `Pronunciation`; filter them when you iterate `PronParts`. |
| Pitch pattern differs from recorded speech | Mecari predicts **lexical** (Tokyo-dialect) pitch accent, not acoustic F0 / intonation. |
| Windows only: some sentences get wrong readings or lose pauses that other platforms produce (for example `今朝の気温は-5度まで下がった。` gives `のごど` instead of `まいなすごど`) | Windows DLLs built from the previous pin `09bec65` decode some secondary dictionary entries from the wrong offset (an argument evaluation-order bug in `subako_nlp` that shows up only with clang-cl's MSVC ABI; GitHub Actions [run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549): 354/359 sentences identical to the golden data). Other platforms are not affected. Rebuild the DLL from the current pin `b481dc9`, which contains pymecari's fix, and check `pymecari_commit` in `build_info.json`. ✅ Fixed on `b481dc9`: windows-x64 391/391 identical to the golden data ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), windows-arm64 359/359 ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), corpus of that commit). |

---

## Compatibility tests

### Official CLI crashes when run outside `bazel-bin` (compatibility tests)

`scripts/compat/compare.py` runs the official Mecari CLI (`mecari_analyze_main`). It is a Bazel binary
that finds its ICU data through its runfiles; a binary copied out of `bazel-bin` without its
`<cli>.runfiles` directory is killed by a signal. Run it from `bazel-bin` (the `.runfiles` sibling is
found automatically) or pass `--runfiles <dir>` (exported as `RUNFILES_DIR`). The CLI does not build on
macOS (gloop fibers); use Linux (it was built and compared locally in a Linux aarch64 Docker container,
and on GitHub Actions in the Compatibility workflow on Linux x86_64, [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)).

---

## Reporting an issue

Include: uMecari version, Unity version, platform and CPU, scripting backend (Mono / IL2CPP), the
**Native Status** report (with `build_info`), the model name, and the full exception text.
Do not attach model files. Security problems: see [SECURITY.md](../SECURITY.md).
