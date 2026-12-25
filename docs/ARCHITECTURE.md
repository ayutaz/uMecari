# uMecari architecture

> uMecari is an **unofficial**, community-maintained Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

How uMecari is put together: a thin C# layer over the official Mecari C++ core, reached through
pymecari's C ABI. This page covers the layers, assemblies, thread and memory rules, JSON parsing,
error mapping, the Unity lifecycle and where the native library comes from.

Other pages: public API in [API.md](API.md), models in [MODELS.md](MODELS.md), build steps in
[BUILDING.md](BUILDING.md), verification results in [STATUS.md](STATUS.md).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

**Contents**

1. [Layers](#1-layers)
2. [Assemblies and namespaces](#2-assemblies-and-namespaces)
3. [Threading and memory rules](#3-threading-and-memory-rules)
4. [UTF-8 byte offsets ↔ UTF-16 indices](#4-utf-8-byte-offsets--utf-16-indices)
5. [JSON parsing](#5-json-parsing)
6. [Accent phrases and pitch](#6-accent-phrases-and-pitch)
7. [Error mapping](#7-error-mapping)
8. [Unity lifecycle](#8-unity-lifecycle)
9. [Backend selection and native library resolution](#9-backend-selection-and-native-library-resolution)
10. [Native layer: reused from pymecari](#10-native-layer-reused-from-pymecari)
11. [WebGL backend](#11-webgl-backend-option-a-chosen)
12. [Related projects](#12-related-projects)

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
| `mecari_engine_analyze_json`, `mecari_engine_info_json`, `mecari_normalize`, `mecari_split_moras_json`, `mecari_count_moras`, `mecari_is_special_pron` | Implemented. ✅ Output byte-identical to `tests/golden/` (4 models × 391 sentences, macOS arm64, pymecari `b481dc9`). |
| `mecari_engine_analyze_corpus` | Implemented: serializes like the official CLI (`output_format` `"mcorpus"` (default) or `"ltsv"`), for comparison tests. Not exposed in the public C# API. |
| `tokens[].semiotic_type` | Reported from the lattice node when the core provides a semiotic class, otherwise `null`. `is_semiotic` is always filled. ✅ The regenerated golden data contains filled values (e.g. `"INTEGER"`). |
| Build info (`mecari_build_info`) | `abi_version`, `pymecari_native_version`, `upstream_commit`, `compiler`, `cxx_stdlib`, `icu_data` (`"embedded"` or `"external"`). At pin `b481dc9` the libraries report `pymecari_native_version` `0.1.dev1+gb481dc9` (earlier pins: `0.0.0+unknown`). |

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

Players verified so far (local, macOS host, pin `b481dc9`, real model, `IsRealInference == true`;
details in [STATUS.md](STATUS.md)):

| Player | Status |
|---|---|
| macOS standalone, Mono | ✅ 6000.0.87f1 and 6000.3.19f1 (arm64, and x86_64 under Rosetta) |
| iOS, IL2CPP, iOS Simulator | ✅ 6000.3.19f1 — no physical device |
| Android, IL2CPP, arm64 emulator (4 KB pages) | ✅ 6000.3.19f1 — no physical device, no 16 KB-page device |
| WebGL (IL2CPP, no threads) | ✅ 6000.0.87f1, 6000.3.19f1 (em3) and 6000.5.11f1 (em4) in headless Chrome / Chromium (§11) |
| macOS standalone, IL2CPP | ✅ 6000.3.19f1 and 6000.5.11f1, arm64 and x86_64 under Rosetta (2026-12-16) |
| Windows / Linux players (Mono or IL2CPP) | ✅ 6000.3.19f1 Windows x64 Mono, Linux x86_64 Mono / IL2CPP (built on macOS, run on GitHub-hosted runners); 🚧 Windows IL2CPP |

IL2CPP players and devices have not been run on 6000.0. Steps for the mobile players: [MOBILE.md](MOBILE.md).
<!-- TODO(verify): IL2CPP players on Windows / Linux, physical iOS / Android devices, IL2CPP players on Unity 6000.0.x, unity-il2cpp.yml on CI. -->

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
  native library (never from `MockBackend`) and is used by `tests/dotnet` to test the parser
  (4 models × 391 sentences, macOS arm64, pymecari `b481dc9`).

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

The Editor test suites pass in Unity 6000.0.87f1 and 6000.3.19f1 (macOS, Mono, real models;
[STATUS.md](STATUS.md)). `Tests/Editor/PlayModeLifecycleTests.cs` (enter / exit Play Mode three
times, no live analyzer left) passes, but it uses `MockBackend`.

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

**Current pin.** pymecari `b481dc9` (google/mecari `8c688b8`; C ABI v1, 12 exports). It replaced
`09bec65` on 2026-12-15. What changed and why: [BUILDING.md](BUILDING.md#current-pin-and-why-it-moved).
The most visible fix is on Windows: on `09bec65`, clang-cl's right-to-left argument evaluation made
subako_nlp's `EntryDecoder` decode secondary dictionary entries from the wrong offset (e.g.
`-5度` read as `のご度`). pymecari `b481dc9` fixes it (`patches/0005`); other platforms were not affected.

**Staged platform patches.** Patches that pymecari does not carry yet are applied on top of the
pinned pymecari workspace; each is a proposal for pymecari, listed in
[design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). Only
`native/webgl/patches/subako_nlp_clang17.patch` remains (subako_nlp friend templates rejected by
clang < 18, i.e. the Emscripten 3.1.38 used for Unity 6000.0–6000.3). `native/mobile/patches/` is
empty: pymecari ships the former Android patch as `patches/0004`. When pymecari ships an
equivalent, bump the pin and delete the staged patch.

**Correctness checks.** Results with run links: [STATUS.md](STATUS.md).

| Check | What it compares | Result on `b481dc9` |
|---|---|---|
| Golden data (`scripts/compat/check_golden.py`, every Native Build verify job) | Library analysis JSON vs `tests/golden/prons_pitch.jsonl`, byte for byte | ✅ every desktop label in CI (391/391); locally 4 models × 391 on macOS |
| CLI compatibility (`scripts/compat/compare.py`, Linux CI) | Library vs the official CLI `mecari_analyze_main`, 4 models | ✅ 0 differences (exact tokenization 409/411: 2 tolerated `㈱` normalization merges) |
| Parity with pymecari's Python conversion (`tests/dotnet/.../Parity`) | Tokens, offsets, pron parts, accent phrases, pitch, phonemes, prosody | ✅ 1584 cases identical; intentional deviations in [PHONEMES.md](PHONEMES.md) |
| Smoke (`scripts/compat/smoke.py`, ctypes) | ABI version, build info, corrupt model and invalid UTF-8 → `INVALID_ARGUMENT` (3), one analysis, normalization / mora utilities | ✅ every desktop label (mobile: `capi_smoke` in the iOS Simulator in CI) |

**ICU data.** The core needs ICU for normalization. pymecari embeds the ICU data in the library
(`build_info` reports `"icu_data":"embedded"`; `"external"` otherwise), so results do not depend on
the OS ICU and no `icudt*.dat` file ships with the plugin. ✅ Reported as `"embedded"` by the
desktop libraries.
<!-- TODO(verify): icu_data value of the Android, iOS and WebGL builds. -->

**Platform status.** Per-label build and check results are in
[BUILDING.md § 1](BUILDING.md#1-platform-status) and [STATUS.md](STATUS.md). Windows and Linux are
checked at the library level only; no Unity Editor or player has run there yet (🚧).
<!-- TODO(verify): Unity Editor / players on Windows and Linux. -->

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

| Item | Status |
|---|---|
| Archives built with Emscripten 3.1.38 (Unity 6000.0–6000.3) and 4.0.19 (6000.5+) | ✅ local and CI |
| Node test with the real model: output byte-identical to the native library (16/16: 4 models × 4 sentences) | ✅ |
| One archive links with all 3 Unity WebGL exception modes | ✅ |
| Unity WebGL player linking the 3.1.38 archive (IL2CPP, no threads), model from StreamingAssets, run in headless Chrome | ✅ 6000.0.87f1 and 6000.3.19f1, `backend = webgl`, `IsRealInference == true` |
| Unity 6000.5+ (Emscripten 4.x, `em4` archive) | ✅ 6000.5.11f1 (bundles Emscripten 4.0.20-git; *WebAssembly 2023* on and off), embedded package, headless Chromium; 🚧 6000.4 and 6000.6+ not run |
| Other browsers, real devices, Unity-side gzip / Brotli builds, `webgl.yml` on GitHub | 🚧 not run |
| Model download on WebGL, and other Core async paths with real async work (e.g. download retries) | 🚧 not verified |

Unity 6000.0.87f1 and 6000.3.19f1 bundle Emscripten 3.1.39-git (a clang 17 Unity fork); the archive
built with upstream emsdk 3.1.38 links with it. Three fixes were needed for the first Unity WebGL
build: the archive's ICU `UCaseMap` is renamed (`-DUCaseMap=UMecariUCaseMap`) to avoid a clash with
Unity's ICU 73; `await` continuations resume on the WebGL main thread; and
`MecariWebGLPluginSelector` includes only the `em3` or `em4` archive matching the editor
(`defineConstraints` are ignored for static libraries). Player sizes and timings: [WEBGL.md](WEBGL.md).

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

<!-- TODO(verify): Unity WebGL on other browsers / real devices / 6000.4 / 6000.6+; em4 from an immutable package (.tgz / Git URL); model download on WebGL. -->

---

## 12. Related projects

- [google/mecari](https://github.com/google/mecari) — the official engine and models (Apache-2.0). uMecari never modifies it; the pinned commit comes in through pymecari.
- [ayutaz/pymecari](https://github.com/ayutaz/pymecari) — sibling Python binding; owner of the C ABI v1 header, the native implementation and the build script that uMecari reuses.
- uPiper / piper-plus — TTS consumers of the phoneme and prosody output; see [PHONEMES.md](PHONEMES.md).

## Authoring boundary

Core owns scenario parsing, raw UTF-16 spans, grade selection and formatting. Editor holds review history, bounded rendering and explicit export. The display sample has no SDK reference. The optional Localization sample is Editor-only. See [Scenario](../Packages/com.ayutaz.umecari/Documentation~/scenario.md).
