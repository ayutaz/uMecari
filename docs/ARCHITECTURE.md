# uMecari architecture

> uMecari is an **unofficial**, community-maintained Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

This page explains how uMecari is put together: the layers, the assemblies, the rules for
threads and native memory, how results are built from the native JSON, how errors are mapped,
how the Unity lifecycle is handled, and where the native library comes from. For the public API see
[API.md](API.md). For models see [MODELS.md](MODELS.md). For build steps see [BUILDING.md](BUILDING.md).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

---

## 1. Layers

uMecari does **not** re-implement Mecari. Every reading, pronunciation and accent label comes
from the official Mecari C++ core, called in-process through a small C ABI (`mecari_capi`,
ABI v1). **uMecari reuses pymecari's native layer; it does not re-implement inference.** The C#
side only loads models, marshals text, parses JSON and builds convenience views (moras, accent
phrases, phonemes).

```mermaid
flowchart TD
    A["Public API (namespace UMecari)<br/>MecariAnalyzer / MecariSettings / MecariRuntime<br/>result types / MecariModelManager"]
    B["IMecariBackend / IMecariEngineHandle<br/>(namespace UMecari.Backend)<br/>selected by MecariBackends.Default"]
    N["NativeBackend (UMecari.Interop)<br/>P/Invoke → mecari_capi C ABI v1"]
    W["MecariWebGLBackend (UMecari.Unity.WebGL)<br/>same C ABI, static wasm archive<br/>linked into the player (see §11)"]
    M["MockBackend<br/>TESTS ONLY — fake kana, IsRealInference = false"]
    C["libmecari_capi — pymecari's C ABI implementation<br/>(ayutaz/pymecari native/src, pinned in native/upstream/PYMECARI)<br/>same binary/ABI as pymecari's wheels"]
    U["Official Mecari C++ core @ 8c688b8<br/>(pymecari's third_party/mecari submodule)<br/>NormalizeAndRewrite → Analyze → PredictAccents"]
    A --> B
    B --> N
    B -.-> W
    B -.->|explicit only| M
    N --> C --> U
```

ASCII version:

```
Public API (UMecari)            MecariAnalyzer, MecariSettings, MecariRuntime, results, models
        │
IMecariBackend (UMecari.Backend)   ← MecariBackends.Default (Override → Registered → Native)
        │
        ├── NativeBackend (UMecari.Interop) ── P/Invoke ──► mecari_capi (C ABI v1, built from pymecari)
        │                                                     └─► official Mecari C++ core
        │                                                         (google/mecari, pinned 8c688b8)
        ├── MecariWebGLBackend (UMecari.Unity.WebGL) 🚧 DllImport("__Internal") ──► libmecari_capi_webgl.a (see §11)
        └── MockBackend                     tests only, never selected implicitly
```

The C ABI header is the source of truth:
[`native/include/mecari_capi/mecari_capi.h`](../native/include/mecari_capi/mecari_capi.h).
It is a copy of the header of the sibling Python binding
[pymecari](https://github.com/ayutaz/pymecari) (`native/include/pymecari/mecari_capi.h`).

### Native implementation: pymecari's

The library is built from **pymecari's C ABI implementation** (`native/src/` of
ayutaz/pymecari at the commit pinned in `native/upstream/PYMECARI`), so uMecari ships the same
binary and ABI as pymecari's Python wheels. uMecari carries no C++ inference or wrapper code of
its own. See [§10](#10-native-layer-reused-from-pymecari).

pymecari's `engine.cc` adapts a few helpers from the upstream web demo (XZ decoding, FlatBuffer
verification, mapping normalized spans back onto the original text, token extraction) and runs
the upstream pipeline `NormalizeAndRewrite → Analyze → PredictAccents (pitch models only)`.

| Item | State in the pymecari implementation |
|---|---|
| `mecari_engine_analyze_json`, `mecari_engine_info_json`, `mecari_normalize`, `mecari_split_moras_json`, `mecari_count_moras`, `mecari_is_special_pron` | Implemented. ✅ Verified on macOS arm64 (macOS 26.2, Apple M4 Max, 2026-12-15, pymecari `b481dc9`): smoke test passed and all 4 required models × 391 corpus sentences analyzed without error; the output is byte-identical to `tests/golden/` and its `mcorpus` output to pymecari's `tests/data/golden` (4 models × 391). |
| `mecari_engine_analyze_corpus` | Implemented: serializes like the official CLI (`output_format` `"mcorpus"` (default) or `"ltsv"`), for comparison tests. Not exposed in the public C# API. |
| `tokens[].semiotic_type` | Reported from the lattice node when the core provides a semiotic class, otherwise `null`. `is_semiotic` is always filled. ✅ The regenerated golden data contains filled values (e.g. `"INTEGER"`). |
| Build info (`mecari_build_info`) | `abi_version`, `pymecari_native_version`, `upstream_commit`, `compiler`, `cxx_stdlib`, `icu_data` (`"embedded"` or `"external"`). Since pin `b481dc9`, pymecari fills `pymecari_native_version` outside its wheel build too: the local macOS arm64 library reports `0.1.dev1+gb481dc9` (earlier pins reported `0.0.0+unknown`; see [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)). |

See [NATIVE_REQUIREMENTS.md](NATIVE_REQUIREMENTS.md) for what uMecari needs from pymecari's
native artifacts.

---

## 2. Assemblies and namespaces

| Assembly | Folder | Unity dependency | Notes |
|---|---|---|---|
| `UMecari.Core` | `Packages/com.ayutaz.umecari/Runtime/Core/` | none (`noEngineReferences: true`) | Public API, backends, P/Invoke, JSON, models, text, phonemes. Also compiled by `tests/dotnet` (net8.0). C# 9, `#nullable enable` in every file. `allowUnsafeCode: true` (pinned UTF-8 buffers). |
| `UMecari.Runtime` | `Packages/com.ayutaz.umecari/Runtime/Unity/` (+ `Runtime/Plugins/`) | UnityEngine | Unity glue: `UnityWebRequest` downloader, StreamingAssets, `persistentDataPath`, lifecycle, main-thread dispatcher. References `UMecari.Core`. |
| `UMecari.Editor` | `Packages/com.ayutaz.umecari/Editor/` | UnityEditor | Windows under **Tools > uMecari**. |
| `UMecari.Tests.Editor` / `UMecari.Tests.Runtime` | `Packages/com.ayutaz.umecari/Tests/{Editor,Runtime}/` | Unity Test Framework | |
| `UMecari.Samples.*` | `Packages/com.ayutaz.umecari/Samples~/<Sample>/` | UnityEngine | Imported from the Package Manager. |

| Namespace | Content |
|---|---|
| `UMecari` | Public API (`MecariAnalyzer`, `MecariSettings`, `MecariRuntime`), result types, enums, exceptions, models, `MecariKana` |
| `UMecari.Backend` | `IMecariBackend`, `IMecariEngineHandle`, `MecariBackends`, `MockBackend` |
| `UMecari.Interop` | `NativeBackend` (public), `NativeMethods`, `MecariEngineSafeHandle`, `NativeLibraryResolver` (internal) |
| `UMecari.Json` | `MecariJsonParser`, minimal JSON reader |
| `UMecari.Text` | `Utf8Offsets` |
| `UMecari.Phonemes` | `MecariPhonemizer`, prosody (A1/A2/A3, piper-plus symbols) — see [PHONEMES.md](PHONEMES.md) |
| `UMecari.Unity` | Unity glue |
| `UMecari.Editor` | Editor windows |

`UMecari.Core` avoids anything that is fragile under IL2CPP / AOT and managed code stripping:
no `System.Text.Json`, no `dynamic`, no reflection-heavy LINQ. `Runtime/link.xml` preserves
`UMecari.Core` and `UMecari.Runtime` completely, and the P/Invoke class and SafeHandle carry a
`[Preserve]` attribute. IL2CPP is 🚧 overall.

Players verified so far (Unity 6000.3.19f1 unless stated, macOS 26.2 host (Apple M4 Max), pymecari-built
library from the current pin `b481dc9` — the `v0.1.0-preview.1` draft-release libraries for macOS, iOS and
Android, the locally built 3.1.38 archive for WebGL —, real `prons_pitch` model, smoke runner,
2026-12-16; the same players had passed on the earlier pins `09bec65` / `e574794`). Each run reported
`IsRealInference == true` and `backend = native` (WebGL: `backend = webgl`), and
`今日はいい天気ですね。` → `きょーわいーてんきですね` ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)):

| Player | Status |
|---|---|
| macOS standalone, Mono | ✅ 6000.3.19f1; ✅ 6000.0.87f1 (OSXUniversal player, run on arm64 and on x86_64 under Rosetta) |
| iOS, IL2CPP, iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1) | ✅ — no physical device run |
| Android, IL2CPP, arm64-v8a, arm64 emulator (API 36, 4 KB pages) | ✅ — no physical device, no 16 KB-page device |
| macOS standalone, IL2CPP | 🚧 not run (the Mac IL2CPP module is not installed) |
| Windows / Linux players (Mono or IL2CPP) | 🚧 not run |
| WebGL (IL2CPP, no threads) | ✅ 6000.3.19f1 and 6000.0.87f1: Unity WebGL build run in headless Chrome 159 on macOS (local server), `backend = webgl`; other browsers and real devices not run, see §11 |

On Unity 6000.0.87f1 only the Editor tests, the macOS Mono player and the WebGL build were run; IL2CPP
players (iOS / Android / desktop) and devices have not been run on 6000.0.
Steps for the mobile players: [MOBILE.md](MOBILE.md).
<!-- TODO(verify): IL2CPP desktop players (macOS / Windows / Linux), physical iOS / Android devices, IL2CPP players on Unity 6000.0.x, unity-il2cpp.yml on CI. -->

---

## 3. Threading and memory rules

### Native contract (from `mecari_capi.h`)

- A `MecariEngine` is **immutable after creation**. All `const MecariEngine*` functions
  (`analyze_json`, `info_json`, ...) are safe to call **concurrently** from many threads.
- `mecari_engine_destroy` must **not race** with any other call on the same engine.
- Every buffer the library returns through `char**` (results and error strings) is released with
  **`mecari_free`**. The only exception is `mecari_build_info()`, which returns a **static**
  string that must never be freed.
- No exceptions cross the boundary (the core is built with `-fno-exceptions`). Every `int`
  function returns a status code; on failure `*err_msg` receives a heap string.
- The library never writes to stdout/stderr and never aborts on bad input.
- Model bytes passed to `mecari_engine_create` are **copied**; the caller may free them right
  after the call. XZ output is bounded by `max_decompressed_bytes` (0 = 512 MiB default); the
  XZ decoder memory limit is fixed at 256 MiB. The FlatBuffer is verified before use.

### How the C# side honours it

| Rule | Implementation |
|---|---|
| Buffers are always freed | `NativeBackend.TakeResult` / `TakeError` copy the UTF-8 output into a managed string and call `mecari_free` on both the result and the error buffer in a `finally`. `mecari_build_info` is read with `PtrToUtf8Z` and never freed. |
| Destroy never races a call | The engine pointer is owned by `MecariEngineSafeHandle`. Every native call is bracketed by `DangerousAddRef` / `DangerousRelease`, which acts as an **in-flight counter**. `Dispose` marks the engine disposed and releases the owner reference; `mecari_engine_destroy` runs only when the **last in-flight call returns**. `DangerousAddRef` after `Dispose` throws `ObjectDisposedException`. |
| No leaks if `Dispose` is forgotten | `SafeHandle` is finalizable, so `mecari_engine_destroy` also runs from the finalizer thread. Do not rely on this: always dispose analyzers (see §8 for the Unity hooks). |
| Concurrent analysis | `MecariAnalyzer.Analyze` is thread-safe and needs no lock: the engine is immutable. |
| Text crosses as UTF-8 with explicit length | `NativeBackend.Utf8Buffer` encodes into an `ArrayPool<byte>` buffer with a trailing NUL (so an empty string is still a valid non-null pointer), pins it with `fixed`, passes the byte length, and returns the buffer to the pool. Embedded NUL in input is allowed by the ABI. |
| IL2CPP / AOT safe P/Invoke | All declarations in `NativeMethods` are **blittable**: `byte*`, `IntPtr`, `UIntPtr` (`size_t`), `ulong`, `int`, `uint`, `out` pointers. No marshaller string conversion, no delegates/callbacks, so no runtime code generation is required. `CallingConvention.Cdecl`, `ExactSpelling = true`. |
| Model bytes | `CreateFromBytes` / `CreateFromFile` read the model into a managed `byte[]`; the native side copies and decompresses it. The managed array is not kept by the analyzer. See [MODELS.md §6](MODELS.md#6-limits-and-known-issues) for memory notes. |

### Analyze, AnalyzeAsync, AnalyzeBatchAsync

| Method | Thread | Cancellation |
|---|---|---|
| `Analyze(text)` | Calling thread (blocks it). | None. |
| `AnalyzeAsync(text, ct)` | Thread-pool (`Task.Run`). | Checked **before** the native call starts. A native call that is already running **cannot be interrupted**; it runs to completion and its result is discarded. |
| `AnalyzeBatchAsync(texts, maxConcurrency, progress, ct)` | Thread-pool, bounded by a `SemaphoreSlim` (`maxConcurrency`, 0 = `MecariSettings.DefaultMaxConcurrency`, default `Environment.ProcessorCount`). | On cancellation no new items start, running items finish, then the task is cancelled. If an item fails, no new items start and the **first failure** is rethrown. The method always waits for started items, so nothing touches the analyzer after it returns. Results keep the **input order**. |

Model loading (`CreateAsync`, `CreateFromFileAsync`) also runs on a thread-pool thread. In Unity,
`MecariUnityAnalyzer.CreateFromBytesAsync` loads on a worker thread except on WebGL (no threads).

<!-- TODO(verify): measured parallel scaling of AnalyzeBatchAsync (see BENCHMARKS.md once measured). -->

---

## 4. UTF-8 byte offsets ↔ UTF-16 indices

The native library reports token positions as **UTF-8 byte offsets** into the original text
(`orig_byte_begin/end`) and into the normalized text (`norm_byte_begin/end`). C# strings are
UTF-16. `UMecari.Text.Utf8Offsets` builds an O(n) map once per string and converts in O(1):

- U+0000..U+007F = 1 byte, U+0080..U+07FF = 2 bytes, other BMP = 3 bytes, a surrogate pair
  (e.g. most emoji) = 4 bytes and 2 UTF-16 units. An offset that falls between the two halves of a
  pair, or inside a multi-byte sequence, is rejected.
- A lone (unpaired) surrogate is encoded by .NET as U+FFFD (3 bytes). Such strings set
  `HasLoneSurrogates`; the native surface then differs from the C# slice and the parser skips the
  surface equality check.
- Pure ASCII strings use an identity mapping (no arrays).
- `Utf8Offsets.CodePointIndex` converts to code point indices (as used by Python bindings).

Every `MecariToken` exposes both:

| Property | Unit | Text |
|---|---|---|
| `Start`, `End` | UTF-16 code units (C# string index) | original input — `Surface == Text.Substring(Start, End - Start)` |
| `Utf8Start`, `Utf8End` | UTF-8 bytes (as reported natively) | original input |
| `NormalizedStart`, `NormalizedEnd` | UTF-16 code units | `MecariAnalysisResult.NormalizedText` |
| `NormalizedUtf8Start`, `NormalizedUtf8End` | UTF-8 bytes | normalized text |

`LeadingWhitespace` (text between the previous token and this one) and
`MecariAnalysisResult.TrailingWhitespace` are recomputed from the offsets, so the tokens plus the
whitespace always rebuild the original text exactly.

---

## 5. JSON parsing

`UMecari.Json.MecariJsonParser` turns ABI v1 JSON into result objects. It uses uMecari's own
minimal forward-only reader (`MecariJsonReader`), not `System.Text.Json`, `JsonUtility` or
Newtonsoft, so it has no dependencies and is safe under IL2CPP and code stripping.

- Unknown fields are ignored (forward compatibility within ABI v1).
- Every token is validated: byte offsets present, `begin <= end`, on code point boundaries,
  inside the text, non-overlapping and in order; the native `surface` must equal the C# slice;
  `accent_type` must not be negative. A violation throws `MecariAnalysisException`
  (`Status = Internal`, "Inconsistent analysis data ..."). Malformed JSON throws
  `MecariAnalysisException` ("Malformed analysis JSON ...").
- Moras of each part come from the native `mecari_split_moras_json` (official
  `SplitIntoMorasForRuby`), cached per pronunciation string within one result.
- `has_accent` is honoured only when the model has pitch accent. When `HasAccent` is false,
  `PhraseStart` is false and `AccentType` is **null**.
- `MecariSettings.KeepRawJson = true` keeps the native JSON in `MecariAnalysisResult.RawJson`.
- Golden data in [`tests/golden/`](../tests/golden/README.md) is produced from the **real**
  native library (never from `MockBackend`) and is used by `tests/dotnet` to test the parser.
  The files in the repository were generated with the pymecari-built library on macOS arm64
  (4 models × 391 sentences, pymecari `b481dc9`). The corpus grew from 359 to 391 sentences with that
  pin bump (+32 number / dash sentences); the first 359 records did not change.

---

## 6. Accent phrases and pitch

Mecari predicts **lexical** pitch accent (Tokyo-dialect rules): where accent phrases start and
where the accent nucleus is. It is **not** an acoustic F0 / intonation estimator.

Per part (`MecariPronPart`):

- `PhraseStart`: an accent phrase starts at this part.
- `AccentType`: the nucleus **local to the part**, in moras. `0` = heiban (flat).
  `null` = no accent information (model without pitch accent, or special part). **Never treat
  `null` as `0`.**

`MecariJsonParser.BuildAccentPhrases` groups parts into `MecariAccentPhrase` objects
(only when the model has pitch accent; otherwise `AccentPhrases` is empty):

1. A new phrase starts at every non-special part with `PhraseStart`, and at the first non-special
   part if no phrase is open. Special parts (`∅`, `*`, `sil…`) have no moras, no accent label and
   belong to no phrase.
2. Upstream allows at most one down-pitch per accent phrase
   (`mecari/pitch_accent/japanese_accent_state.h`). So the **phrase-level** nucleus is
   (moras of the earlier parts of the phrase) + `accent_type` of the first part whose
   `accent_type > 0`. This mirrors how the official web demo renderer draws the down-pitch mark.
3. If no part has `accent_type > 0`, the phrase is heiban (`0`). If no part of the phrase has
   accent information at all, the phrase accent is `null`.
4. A phrase that starts in the middle of a token shares that token with the previous phrase;
   `Start`/`End` cover whole tokens.

`MecariAccentPhrase.GetPitchPattern()` / `MecariPitch.Pattern(moraCount, accentType)` derive the
lexical High/Low pattern per mora (first mora low unless the nucleus is on it; heiban rises and
stays high; empty when the accent is null).

Phonemes, A1/A2/A3 features and piper-plus prosody symbols are built on top of these phrases in
`UMecari.Phonemes`; see [PHONEMES.md](PHONEMES.md).

---

## 7. Error mapping

All uMecari exceptions derive from `MecariException`. Native status codes are the
`absl::StatusCode` values (`MecariStatusCode`).

| Situation | Exception | Details |
|---|---|---|
| Library missing / failed to load (`DllNotFoundException`, `TypeInitializationException`) | `MecariNativeException` | `Status = FailedPrecondition`, message lists the expected file name per platform and where to install it. The failure is cached; later calls rethrow it. |
| Missing entry point (`EntryPointNotFoundException`) | `MecariNativeException` | `FailedPrecondition`, "wrong or outdated library?" |
| Wrong architecture (`BadImageFormatException`) | `MecariNativeException` | `FailedPrecondition` |
| ABI mismatch (`mecari_capi_abi_version() != 1`) | `MecariNativeException` | `FailedPrecondition`, "implements C ABI vN, but this version of uMecari requires ABI v1" |
| WebGL player without a registered backend | `MecariNativeException` | `Unimplemented` |
| `mecari_engine_create` → `RESOURCE_EXHAUSTED` | `MecariModelException` | `Kind = TooLarge` |
| `mecari_engine_create` → `INVALID_ARGUMENT`, `OUT_OF_RANGE`, `FAILED_PRECONDITION`, `NOT_FOUND`, `UNIMPLEMENTED`, `UNKNOWN`, `INTERNAL` | `MecariModelException` | `Kind = LoadFailed`, inner `MecariNativeException` with the status |
| Empty model bytes | `MecariModelException` | `LoadFailed` |
| Model file not found (`CreateFromFile*`) | `MecariModelException` | `NotFound` |
| Download / cache / integrity errors | `MecariModelException`, `MecariDownloadException` | see [MODELS.md §5](MODELS.md#5-error-kinds) |
| Any non-OK status from analyze / normalize / split moras (e.g. invalid UTF-8 → `INVALID_ARGUMENT`) | `MecariAnalysisException` | `Status` = native code, message includes the native error text |
| `mecari_engine_analyze_corpus` failure (internal `AnalyzeCorpus`, used by compatibility tooling only) | `MecariAnalysisException` | `Status` = native code |
| Malformed or inconsistent JSON, engine info / build info JSON | `MecariAnalysisException` / `MecariNativeException` | `Status = Internal` |
| Call after `Dispose` | `ObjectDisposedException` | |
| Cancellation | `OperationCanceledException` | never wrapped |

---

## 8. Unity lifecycle

Native engines hold unmanaged memory. They must be released before the Mono domain is reloaded,
otherwise the Editor leaks memory or crashes on reload.

| Component | Hook | Action |
|---|---|---|
| `MecariRuntime` (Core) | — | Process-wide registry of live analyzers using **weak references** (it never keeps an analyzer alive). `ShutdownAll()` disposes every live analyzer and swallows individual errors. `LiveAnalyzerCount` for diagnostics. |
| `MecariMainThread` (Runtime) | `SubsystemRegistration` and Editor load | Captures Unity's `SynchronizationContext` and main thread id. Used by `UnityWebRequest`-based helpers. Never block the main thread on a task that needs it (deadlock). |
| `MecariUnityBootstrap` (Runtime) | `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` | Installs `MecariModelManager` rooted at `Application.persistentDataPath/uMecari` with `UnityWebRequestModelDownloader` through `SetPlatformDefault` (an app-assigned `Default` always wins). Subscribes `Application.quitting → MecariRuntime.ShutdownAll()` (idempotent with "Enter Play Mode Options" without domain reload). No network access. |
| `MecariEditorLifecycle` (Runtime, Editor only) | `[InitializeOnLoad]` | `AssemblyReloadEvents.beforeAssemblyReload` → `ShutdownAll()`; `EditorApplication.playModeStateChanged == ExitingPlayMode` → `ShutdownAll()`. |

Consequences for user code:

- An analyzer created in Play Mode is disposed when Play Mode exits. Do not cache it in a static
  field across Play Mode sessions; create it again.
- `ShutdownAll()` can run while another thread is analyzing. That call completes (the in-flight
  counter defers the destroy); later calls throw `ObjectDisposedException`.

Verified in the Unity 6000.3.19f1 Editor (macOS 26.2, Apple M4 Max, Mono, 2026-12-15): EditMode 4/4 and
PlayMode 34/34 tests passed, 0 skipped, including PlayMode tests with real native inference
(`NativeBackendTests` 4/4; real models, macos-arm64 library built from pin `b481dc9`).
The same suites passed in the Unity 6000.0.87f1 Editor (same Mac, Mono, test-framework 1.6.0):
compile 0 errors / 0 warnings, EditMode 4/4, PlayMode 34/34, 0 skipped (same `b481dc9` library).
`Tests/Editor/PlayModeLifecycleTests.cs` (enter / exit Play Mode three times, no live analyzer
left) passed, but it uses `MockBackend`.

<!-- TODO(verify): domain reload / play mode exit with a *native* analyzer alive in the Unity Editor. -->

---

## 9. Backend selection and native library resolution

### `MecariBackends.Default`

`MecariSettings.Backend` wins when set. Otherwise `MecariBackends.Default` resolves, in order:

1. **`MecariBackends.Override`** — explicit, for tests and tools. Any backend, including `MockBackend`.
2. **`MecariBackends.Registered`** — a platform backend registered with `MecariBackends.Register`
   (on WebGL players: `UMecari.Unity.WebGL.MecariWebGLBackend`, registered automatically at
   `RuntimeInitializeLoadType.SubsystemRegistration`). Only **real-inference** backends (`IsRealInference == true`) are
   accepted; registering a mock throws `ArgumentException`.
3. **`NativeBackend.Shared`** on desktop and mobile. On a WebGL player there is no native
   (P/Invoke to a shared library) backend: `Default` throws `MecariNativeException`
   (`Unimplemented`) only if no backend is registered — normally `MecariWebGLBackend` is.

`MockBackend` is **never selected implicitly**. It returns deterministic fake kana and must not
be used to produce golden data or to claim that a platform works.

### Native library resolution

| Where | How |
|---|---|
| P/Invoke name | `"mecari_capi"` → `mecari_capi.dll` (Windows), `libmecari_capi.so` (Linux / Android), `libmecari_capi.dylib` (macOS). |
| iOS player | `"__Internal"` (static link), selected with `#if UNITY_IOS && !UNITY_EDITOR`. Two static libraries with different PluginImporter CPU settings: device `ios-arm64` (CPU `ARM64`) and simulator `ios-simulator-arm64` (CPU `ARM64Simulator`, `native/unity-meta/iOS/Simulator/`). A plugin marked `ARM64` only is silently dropped from Simulator SDK builds. ✅ IL2CPP player in the iOS Simulator; 🚧 no device run ([MOBILE.md](MOBILE.md)). |
| WebGL player | `NativeMethods` compiles to stubs that throw `DllNotFoundException` (no unresolved symbols at link time). Inference goes through `MecariWebGLBackend`, whose own `[DllImport("__Internal")]` declarations bind to the static archive `libmecari_capi_webgl.a` linked into the player ([WEBGL.md](WEBGL.md)). 🚧 |
| Unity | The Plugin Importer places the binary from `Packages/com.ayutaz.umecari/Runtime/Plugins/<platform>/` (`Windows/x86_64`, `Windows/ARM64`, `Linux/x86_64`, `macOS`, `Android/arm64-v8a`, `iOS`, `WebGL`). `scripts/install_native.sh` copies a build there. `NativeLibraryResolver` does nothing in Unity. |
| Plain .NET (tests, tools) | If `UMECARI_NATIVE_LIB` holds an absolute path, `NativeLibrary.SetDllImportResolver` loads that file; otherwise the OS search path is used. |

The native backend is loaded lazily on first use (`NativeBackend.EnsureLoaded`), which checks
`mecari_capi_abi_version() == 1` and caches `mecari_build_info()`. `TryEnsureLoaded` is the
non-throwing variant used by the Editor's **Tools > uMecari > Native Status**.

How the binaries get into the package for users is described in [DISTRIBUTION.md](DISTRIBUTION.md).

---

## 10. Native layer: reused from pymecari

uMecari reuses pymecari's native layer; it does not re-implement inference. It pins a pymecari
commit and drives pymecari's own build script, so there is exactly one C ABI implementation for
both projects.

```
native/
  upstream/PYMECARI         repo=https://github.com/ayutaz/pymecari.git
                            commit=b481dc94e5ef91835de8b8875db15a5dc9c5ccbb
                            upstream_commit=8c688b865ea15adec1c7d8a7454d5dee6aa8ea95  (google/mecari, pymecari's submodule)
  include/mecari_capi/mecari_capi.h   ABI v1 header (copy of pymecari's), used by the C# binding docs/tests
  capi/exported_symbols.txt           the 12 ABI v1 function names, used only by the smoke check
  unity-meta/<platform>/              Unity PluginImporter .meta templates for Runtime/Plugins
  mobile/                             Android / iOS builds on top of the pinned pymecari workspace (see MOBILE.md)
  mobile/patches/, webgl/patches/     staged platform patches (proposals for pymecari, see below; mobile/patches/ is empty now)
  webgl/                              Emscripten build of the static archive libmecari_capi_webgl.a (see WEBGL.md)
```

Build flow:

```
scripts/build_native.sh <label>
  │ 1. shallow-fetch ayutaz/pymecari @ PYMECARI commit → build/pymecari
  │ 2. init submodule third_party/mecari and FAIL unless it is at upstream_commit (8c688b8)
  ▼
python build/pymecari/scripts/build_native.py --out-dir build/native/<label> --ws-dir build/pymecari-ws
  │   per label: macOS → --macos-min 11.0 + --platforms (arm64 / x86_64)
  │              Linux → --extra-config pymecari_static_cxx
  │              windows-arm64 → --extra-config windows_arm64
  │              UMECARI_BUILD_CLI=1 → --with-cli (official CLI, for compatibility tests)
  ▼
build/native/<label>/  libmecari_capi.{dylib,so} | mecari_capi.dll
                       SHA256SUMS
                       build_info.json  (written by uMecari: platform, library, abi_version,
                                         native_source "pymecari", pymecari_repo, pymecari_commit,
                                         upstream_commit, umecari_commit, bazel, compiler,
                                         build_seconds, sha256)
  │
  ├─ scripts/smoke_native.sh <dir> <model>   exports == the 12 ABI v1 functions (macOS/Linux),
  │                                          dependencies, then scripts/compat/smoke.py
  └─ scripts/install_native.sh <label> <dir> copy library + PluginImporter .meta into
                                             Packages/com.ayutaz.umecari/Runtime/Plugins/<platform>/
```

What lives where:

| Concern | Owner |
|---|---|
| C ABI header, C++ implementation (`native/src`), Bazel package, export lists (`mecari_capi.lds`, `exported_symbols_macos.txt`), portability patches against upstream, embedded ICU data | pymecari |
| Pin (`native/upstream/PYMECARI`), wrapper script, `build_info.json`, smoke checks, Unity PluginImporter metas (`native/unity-meta`), install into the UPM package, CI / release staging | uMecari |
| Inference, models | google/mecari (unmodified, pinned commit) |

To change the native layer, change pymecari first and then bump the pin in
`native/upstream/PYMECARI`. Do not add C++ code to uMecari (the repository only has small C test /
benchmark harnesses, no inference or wrapper code).

**Current pin.** pymecari `b481dc9` (google/mecari `8c688b8`, unchanged; C ABI header unchanged,
ABI v1, 12 exports). It replaced `09bec65` on 2026-12-15 and carries uMecari's proposals: the
Android gloop / Bionic fix (pymecari `patches/0004`), `pymecari_native_version` filled outside
wheels, the phoneme fixes listed in [PHONEMES.md](PHONEMES.md), `-Wl,-z,start-stop-visibility=hidden`
on Linux, and a Windows fix (pymecari `patches/0005`): subako_nlp's `EntryDecoder` relied on
function-argument evaluation order, so with clang-cl (MSVC ABI, right-to-left evaluation) secondary
dictionary entries were decoded from the wrong offset. Windows DLLs built on the previous pin
`09bec65` were affected (prons_pitch 354/359 identical to the golden data in
[run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)); Linux, macOS,
Android, iOS and WebGL (Itanium ABI) were not. ✅ Fixed on `b481dc9`: GitHub Actions Native Build
([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`) found windows-x64 output byte-identical to
`tests/golden/` for 391/391 sentences, and the opt-in windows-arm64 build 359/359 on the 359-sentence
corpus of that time ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`, same pin);
the Linux libraries export exactly the 12 `mecari_*` functions (no `__start_pb_defaults` / `__stop_pb_defaults`).
`09bec65` itself had replaced `e5747941` to pick up Windows support (DLL exports through a `.def`
file and the static MSVC runtime), clang called by absolute path in manylinux containers, and the
old-kernel-header patch for the official CLI build.

**Staged platform patches.** Platform-port patches that pymecari does not carry yet are staged in
this repository and applied on top of the pinned pymecari workspace; each one is a proposal for
pymecari and is listed in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). Only
`native/webgl/patches/subako_nlp_clang17.patch` (subako_nlp friend templates rejected
by clang < 18, i.e. the upstream Emscripten 3.1.38 used for the archive that Unity 6000.0–6000.3 link;
those editors bundle Emscripten 3.1.39-git with a clang 17 fork) remains; `build_webgl.sh` appends it
to the patch list that pymecari's `patches/0005` adds to subako_nlp's `git_override`.
`native/mobile/patches/` is empty (README only): the former `0200-android-gloop-bionic.patch` was
removed because pymecari `b481dc9` ships the same fix as `patches/0004-gloop-android-bionic.patch`.
When pymecari ships an equivalent, bump the pin and delete the staged patch.

**Correctness checks** (pymecari-built library, 2026-12-15):

- Golden data: `scripts/compat/check_golden.py` runs in every Native Build verify job (and
  `macos-universal`) and requires the library's analysis JSON to be byte-identical to
  `tests/golden/prons_pitch.jsonl`. ✅ Locally on `b481dc9` (macOS arm64) the output of all 4 models ×
  391 sentences is byte-identical to `tests/golden/` (also macOS universal, arm64 slice, and x86_64 under
  Rosetta). ✅ GitHub Actions Native Build on `b481dc9` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`):
  `check_golden.py` 391/391 identical on every label — linux-x86_64, linux-aarch64, windows-x64,
  macos-arm64, macos-x86_64 and macos-universal (arm64 slice); windows-arm64 (opt-in) 359/359 on the
  359-sentence corpus of commit `6502d36` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)).
- CLI compatibility (`scripts/compat/compare.py`, `tests/golden/test_sentences.tsv`, Linux aarch64 in Docker
  on the Mac, **previous pins**, before the corpus grew to 391 sentences): for all 4 models, 379 sentences compared
  and 14 skipped by design (newline / empty); pron, accent nucleus, phrase boundary and normalized text
  match 379/379. Tokenization matches 379/379 with 2 tolerated normalization-expanded merges (`㈱`: the
  CLI prints 3 lines for `(株)`, the C ABI returns one token with 3 pron parts); exact tokenization 377/379.
- Parity with pymecari's Python conversion (pymecari `b481dc9`, macOS arm64): 1584 cases (pymecari
  unit data 4 + golden 391 × 4 + 16 accent-information edge cases) identical in tokens, offsets, pron parts, accent phrases, nucleus, pitch, phonemes, prosody symbols
  and mora prosody. Intentional uMecari deviations are listed in [PHONEMES.md](PHONEMES.md).
- ✅ GitHub Actions Compatibility (Linux x86_64, manylinux_2_28, library and CLI built in one job on
  pin `09bec65`, commit `e0179eb`, 2026-12-15,
  [run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)): the same result
  for all 4 models (379 compared, 14 skipped; 0 differences, 2 tolerated; exact tokenization 377/379).
- ✅ GitHub Actions Compatibility on pin `b481dc9` (Linux x86_64, commit `ff728ea`, 2026-12-15,
  [run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146)), library vs the official CLI
  `mecari_analyze_main` on the 391-sentence corpus, all 4 models: 411 CLI comparison units compared per
  model, 14 skipped, 0 differences; tokenization, pron, accent nucleus, phrase boundary and normalized text
  411/411; exact tokenization 409/411 (the same 2 tolerated merges).

**Smoke check.** `scripts/compat/smoke.py` (Python `ctypes`, all OSes) loads the library and checks:
ABI version and build info, that a corrupt model is rejected with `INVALID_ARGUMENT` (3), engine
info, analysis of a sentence (at least one token with a non-empty pronunciation), that invalid
UTF-8 input returns `INVALID_ARGUMENT` (3), and the normalization / mora utilities.

**ICU data.** The core needs ICU for normalization. pymecari embeds the ICU data in the library
(`build_info` reports `"icu_data":"embedded"`; `"external"` otherwise), so results do not depend
on the ICU version installed on the OS and no `icudt*.dat` file has to ship with the plugin.
✅ `"icu_data":"embedded"` was reported by the CI-built linux-x86_64, linux-aarch64, macos-x86_64,
windows-x64 and windows-arm64 libraries (previous pin `09bec65`, 2026-12-15) and by the local
macOS arm64 library on `b481dc9`.
<!-- TODO(verify): icu_data value of the Android, iOS and WebGL builds. -->

Platform status of the native build (pymecari-built library) on the current pin `b481dc9`. Desktop rows
are from GitHub Actions Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185), commit `ff728ea`, GitHub-hosted runners;
every label: exactly 12 `mecari_*` exports, dependency check, real-model `ctypes` smoke, `check_golden.py`,
`build_info` `pymecari_native_version` = `0.1.dev1+gb481dc9`) and local builds; mobile and WebGL rows
from Native Mobile / Native WebGL runs. Unity players were re-run on `b481dc9` on 2026-12-16 (see the player
table above).
<!-- TODO(verify): local Android / iOS / em4 rebuilds on b481dc9. -->

| Label | Status |
|---|---|
| `macos-arm64` | ✅ GitHub Actions: 5,177,128 B, golden 391/391. ✅ Local (macOS 26.2, Apple M4 Max, 2026-12-15): 5,208,552 B, exactly 12 exports, smoke passed; 4 models × 391 sentences byte-identical to `tests/golden/`. Previous pin `09bec65`: 5,208,248 B, minos 11.0 |
| `macos-x86_64` | ✅ GitHub Actions: 5,399,384 B, golden 391/391. ✅ Local (same machine and date): 5,414,288 B, 4 models × 391 byte-identical to `tests/golden/` under Rosetta |
| `macos-universal` (lipo) | ✅ GitHub Actions: 10,600,232 B, golden 391/391 (arm64 slice). ✅ Local: 10,631,656 B universal dylib (arm64 + x86_64), 4 models × 391 identical (arm64 slice) |
| `linux-aarch64` | ✅ GitHub Actions (manylinux_2_28): `libmecari_capi.so` 5,991,768 B, max GLIBC 2.27, GLIBCXX 3.4.21, exactly 12 `mecari_*` exports, real-model smoke passed, golden 391/391. Previous pin `09bec65`: 5,990,992 B, plus the lld section symbols `__start_pb_defaults` / `__stop_pb_defaults` ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)). Earlier also ✅ local (Docker `manylinux_2_28_aarch64` on the Mac, pin `e5747941`, CXXABI 1.3.11; official CLI built too) |
| `linux-x86_64` (manylinux_2_28) | ✅ GitHub Actions: `libmecari_capi.so` 5,818,824 B, max GLIBC 2.27, GLIBCXX 3.4.21, exactly 12 `mecari_*` exports, real-model smoke passed, golden 391/391. Previous pin `09bec65`: 5,818,264 B (+ `__start_pb_defaults` / `__stop_pb_defaults`). Not built locally |
| `windows-x64` (clang-cl) | ✅ GitHub Actions (clang-cl 22.1.3, static CRT `/MT`): `mecari_capi.dll` 4,761,088 B, 12 exports, dependency check and real-model smoke passed, golden 391/391 (evaluation-order bug fixed). Previous pin `09bec65`: 4,760,576 B, depends only on KERNEL32, ADVAPI32 and dbghelp, but **wrong output** (354/359 identical, [run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549)). Not built locally |
| `windows-arm64` | ✅ GitHub Actions, opt-in label, `windows-11-arm` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`, same pin): `mecari_capi.dll` 4,412,928 B, 12 exports, smoke passed, golden 359/359 (the corpus had 359 sentences at that commit). Previous pin `09bec65`: 4,412,416 B, depends on KERNEL32 and dbghelp ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)), not compared with the golden data. Not built locally |
| `android-arm64` | ✅ GitHub Actions Native Mobile ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362), commit `ff728ea`): built without the removed `0200` staging patch; ELF checks, every `LOAD` segment ≥ 16 KB aligned (static checks only, no emulator in CI). ✅ Unity 6000.3.19f1 IL2CPP player on an arm64 emulator (API 36, 4 KB pages) on `b481dc9` with the `v0.1.0-preview.1` release libraries ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)), 2026-12-16. 🚧 Not rebuilt locally and no C smoke on the emulator on `b481dc9`. Previous pin `09bec65`: local build (NDK 28.2, API 24, 4,117,216 B stripped, 12 exports, NEEDED liblog/libc/libm/libdl), emulator smoke ✅; Unity IL2CPP player on an arm64 emulator ✅ with the `e574794` library (API 36, 4 KB pages); no 16 KB-page device, no physical device ([MOBILE.md](MOBILE.md)) |
| iOS (static / xcframework) | ✅ GitHub Actions Native Mobile ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)): device + simulator arm64 built; `capi_smoke` in the iOS Simulator with the real model (engine_create 5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`). ✅ Unity 6000.3.19f1 IL2CPP player in the iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64) on `b481dc9` with the `v0.1.0-preview.1` release libraries ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)), 2026-12-16. 🚧 Not rebuilt locally on `b481dc9`. Previous pin `09bec65`: local build (device `.a` 19,691,136 B, simulator `.a` 19,721,768 B, xcframework), Unity IL2CPP player in the iOS Simulator ✅ with the `e574794` library (iPhone 17 Pro, iOS 26.0, arm64); no device run ([MOBILE.md](MOBILE.md)) |
| WebGL (wasm32 static archive) | ✅ GitHub Actions Native WebGL ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)): Emscripten 3.1.38 and 4.0.19 archives built (both subako_nlp patches), node smoke, `UCaseMap` symbol check (`UMecariUCaseMap`). ✅ 3.1.38 archive rebuilt locally (19,217,190 B), node smoke OK. ✅ the 3.1.38 archive linked into Unity 6000.0.87f1 / 6000.3.19f1 WebGL builds and run in headless Chrome 159 on macOS on `b481dc9` (2026-12-16). 🚧 4.0.19 not rebuilt locally on `b481dc9`. Previous pin `09bec65`: 3.1.38 (19,214,148 B) and 4.0.19 (19,392,198 B), node smoke byte-identical to the native library (16/16); the 3.1.38 archive ✅ linked into Unity 6000.0.87f1 / 6000.3.19f1 WebGL builds and run in headless Chrome 159 on macOS; 4.0.19 archive not linked by Unity yet ([WEBGL.md](WEBGL.md), §11) |

On the previous pin, GitHub Actions Native Build ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), commit `6f04201`, pin `09bec65`) built and verified
linux-x86_64, linux-aarch64, windows-x64 and macos-x86_64 (5,399,072 B): 12 exports, dependency
check, and `scripts/compat/smoke.py` with the real `prons_pitch` model (`今日はいい天気ですね。` →
`きょー わ いー てんき です ね`). macos-arm64 was built in that run too; its Verify job and
`macos-universal` passed in the previous run on the same pin
([run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974)). The Linux
libraries built on `09bec65` additionally exported `__start_pb_defaults` / `__stop_pb_defaults`
(section symbols that lld synthesizes for protobuf's `pb_defaults` section, outside the version
script), which CI then tolerated with a warning. pymecari `b481dc9` links with
`-Wl,-z,start-stop-visibility=hidden`, so the verify jobs no longer tolerate them: exactly the 12
`mecari_*` exports are required, and the `b481dc9` run ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)) passed that check on
linux-x86_64 and linux-aarch64 (see `docs/design/UPSTREAM_PROPOSALS.md`, proposal 10). Since `b481dc9`, every verify job also runs
`scripts/compat/check_golden.py` (see above).
These are builds and C-level smoke tests only: no Unity Editor or player has run on Windows or
Linux yet (🚧). <!-- TODO(verify): Unity Editor / players on Windows and Linux. -->

The official CLI `//mecari:mecari_analyze_main` does **not** build on macOS (gloop fibers); the
comparison with the official CLI therefore runs on Linux (`.github/workflows/compatibility.yml`).

Step-by-step instructions: [BUILDING.md](BUILDING.md). CI details: [CI_SETUP.md](CI_SETUP.md).

---

## 11. WebGL backend (option A chosen)

WebGL has no native plugins and no threads, so `NativeBackend` cannot be used. **Option A was
chosen and implemented:** pymecari's C ABI implementation plus every dependency is compiled with
Emscripten into one static archive, `libmecari_capi_webgl.a`, which Unity links into the player's
own WebAssembly module. `UMecari.Unity.WebGL.MecariWebGLBackend` declares the same C ABI v1 with
`[DllImport("__Internal")]`, runs every call synchronously on the main thread and registers itself
with `MecariBackends.Register` at `SubsystemRegistration` in WebGL players. Details, build and
measurements: [WEBGL.md](WEBGL.md).

| Item (2026-12-15, macOS arm64 host) | Status |
|---|---|
| Archive built with Emscripten 3.1.38 (Unity 6000.0–6000.3, 19,214,148 B) and 4.0.19 (19,392,198 B) | ✅ local |
| Archive linked with `emcc` into a node test with the real model: output byte-identical to the native library (16/16: 4 models × 4 sentences) | ✅ local |
| One archive links with all 3 Unity WebGL exception modes | ✅ local |
| Unity WebGL player build linking the 3.1.38 archive (IL2CPP, no threads, compression Disabled) | ✅ local: Unity 6000.3.19f1 and 6000.0.87f1 (both bundle Emscripten 3.1.39-git, upstream `a2ee372`, clang 17 Unity fork; the archive built with upstream emsdk 3.1.38 links fine) |
| `MecariWebGLBackend` in a browser: model from StreamingAssets (`CreateFromStreamingAssetsAsync`), analysis | ✅ local: headless Chrome 159.0.8154.59 on macOS, served from 127.0.0.1; `backend = webgl`, `IsRealInference == true`, output identical to the golden data for the sentence tested (今日はいい天気ですね。) |
| Unity 6000.5+ (Emscripten 4.x, `em4` archive) | 🚧 not run |
| Other browsers, real devices (desktop or mobile), Unity-side gzip / Brotli builds, `webgl.yml` on GitHub | 🚧 not run |
| Model download on WebGL, and other Core async paths with real async work (e.g. download retries) | 🚧 not verified |

Three fixes were needed for the first Unity WebGL build (2026-12-15): the archive's ICU `UCaseMap`
is renamed (`-DUCaseMap=UMecariUCaseMap` in `build_webgl.sh`) to avoid a clash with Unity's ICU 73;
`await` continuations resume on the WebGL main thread; and `MecariWebGLPluginSelector` includes only
the `em3` or `em4` archive matching the editor (`defineConstraints` are ignored for static
libraries). Single-page measurements (not benchmarks), headless Chrome 159 (SwiftShader) on macOS 26.2,
Apple M4 Max, uncompressed build:

| | Unity 6000.3.19f1 | Unity 6000.0.87f1 |
|---|---|---|
| `.wasm` (gzip -9 / Brotli q11, measured locally) | 22,199,975 B (7,179,961 / 5,245,702) | 18,921,478 B (5,968,658 / 4,371,610) |
| `.data` / `framework.js` / loader | 4,494,361 / 407,668 / 26,982 B | 4,710,070 / 395,100 / 26,455 B |
| Model creation from bytes (`prons_pitch`) | ~0.99–1.0 s | not recorded |
| One analysis | ~10 ms | 11.7 / 10.7 ms (2 runs) |
| Page load → result | ~4.9 s (StreamingAssets fetch ~2.1 s) | 5.09 / 4.90 s (2 runs) |

There is no baseline build without uMecari, so the share of the player size that uMecari adds has
not been measured.

Alternatives considered and **rejected**:

| Option | Idea | Pros | Cons |
|---|---|---|---|
| A. Core compiled into the Unity WASM build (**chosen**) | Static archive of the Mecari core + `mecari_capi` linked into Unity's WebGL build, called through `[DllImport("__Internal")]`. | Same C ABI as other platforms, synchronous calls, one heap, no extra download besides the model. | One archive per Unity Emscripten line (3.1.38 / 4.0.19); larger player WASM; clang < 18 needs the staged subako_nlp patch (§10). |
| B. Separate Emscripten module loaded from JavaScript (rejected) | Ship a separate WASM module; a `.jslib` bridge moves UTF-8 strings / JSON between Unity's heap and the module. | Decoupled from Unity's Emscripten version; can be loaded lazily. | Asynchronous loading, copies across two heaps, more JS glue, two WASM runtimes in memory. |
| C. Server-side analysis (rejected) | WebGL client calls an HTTP service that runs the native library. | Small client, no WASM work. | Needs a server and network; not offline; privacy and latency; outside the SDK's scope. |

Model delivery issues in the browser (see [MODELS.md](MODELS.md#cache-location-per-platform)):

- **Recommended:** ship the model in `StreamingAssets` and load it with
  `CreateFromStreamingAssetsAsync` (the path verified in the browser runs above). Downloading a
  model on WebGL has not been verified.
- GitHub release assets are redirected to a host whose **CORS** headers you do not control, so
  the browser cannot download them directly. Ship the bytes with the build or from your own
  CORS-enabled host and use `MecariAnalyzer.CreateFromBytes`.
- `persistentDataPath` is an **IDBFS** mount: writes persist only after a sync to IndexedDB, and
  browser **storage quotas** apply.
- **Model size**: 15–26 MB compressed per model, decompressed in WASM memory (bounded by
  `MaxDecompressedBytes`), on top of the core itself.

Research notes: [RESEARCH.md](RESEARCH.md). Plan: [ROADMAP.md](ROADMAP.md).

<!-- TODO(verify): Unity WebGL on other browsers / real devices / 6000.5 (em4); model download on WebGL. -->

---

## 12. Related projects

- [google/mecari](https://github.com/google/mecari) — the official engine and models (Apache-2.0). uMecari never modifies it; the pinned commit comes in through pymecari.
- [ayutaz/pymecari](https://github.com/ayutaz/pymecari) — sibling Python binding; owner of the C ABI v1 header, the native implementation and the build script that uMecari reuses.
- uPiper / piper-plus — TTS consumers of the phoneme and prosody output; see [PHONEMES.md](PHONEMES.md).
