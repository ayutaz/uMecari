# WebGL (Web) backend

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

| Item | Status |
|---|---|
| pymecari C ABI v1 + all deps compiled to a wasm32 static archive with Emscripten 3.1.38 (Unity 6000.0–6000.3) | ✅ built locally (macOS arm64) |
| Same with Emscripten 4.0.19 (Unity 6000.5+) | ✅ built locally from scratch (macOS arm64) |
| Archive linked with `emcc` into a node test, real model, output byte-identical to the native library | ✅ 3.1.38 and 4.0.19 (both `EH_MODE=portable`): 16/16 model × sentence pairs identical to `libmecari_capi.dylib` (`native/webgl/test/compare_native.py`) |
| One archive per Emscripten line works with every exception link mode (none / JS / wasm EH) | ✅ in `emcc` links + node (not in Unity) |
| Rebuilt on the current pin (pymecari `09bec65`, google/mecari `8c688b8`) | ✅ both archives rebuilt locally: sizes unchanged (3.1.38: 19,214,148 B, 4.0.19: 19,392,198 B), node smoke OK, 16/16 byte-identical to native |
| C# backend (`MecariWebGLBackend`) marshalling code run against the same C ABI | ✅ via a test define against the macOS dylib (not in a browser) |
| Core `*Async` APIs run inline on WebGL (`MecariTaskRunner`) | 🚧 implemented; the inline path is exercised in plain .NET through a test hook, not in a WebGL player |
| CI workflow `native-webgl.yml` | 🚧 written, not yet run on GitHub |
| Unity WebGL player build linking the archive | ⏳ not run (the WebGL Build Support module is not installed on the dev machine; `webgl.yml` must stage the archive first) |
| Running in a browser | ⏳ not run |

**Overall: 🚧.** Everything above runs in `emcc` + node or in plain .NET. No Unity WebGL build has been
made and nothing has run in a browser. <!-- TODO(verify): Unity 6000.x WebGL build + browser run with the real model. -->

### Experiments (all with the real `mecari_prons_pitch.bin.xz`, node 25, macOS arm64)

| Experiment | Result |
|---|---|
| 3.1.38 archive, `EH_MODE=portable`, linked with 3.1.38 `emcc`: (1) default (no `-fexceptions`), (2) `-fexceptions -sDISABLE_EXCEPTION_CATCHING=0`, (3) `-fwasm-exceptions` | ✅ ✅ ✅ — archive has 0 `invoke_*` / `__cxa_find_matching_catch` / `__resumeException` imports |
| 3.1.38 archive, `EH_MODE=js` (upstream flags), linked with `-fwasm-exceptions` | ❌ `compiler.js: Aborting compilation due to previous errors` (`___resumeException`) — why `portable` is the default |
| 4.0.19 end-to-end from a clean workspace (`@emsdk` fetches 4.0.19 itself, no override) | ✅ 411 s wall time (16 cores), archive 19,392,198 B, smoke wasm 3,685,769 B |
| 4.0.19 archive with JS EH / wasm EH links | ✅ ✅ |
| 3.1.38 archive linked by 4.0.19 `emcc` (one archive for both Unity lines?) | ⚠️ only with a shim: 3.1.x objects import `_emscripten_err` (abseil raw logging), 4.x only provides `emscripten_err`. Works in node with the shim (all 3 EH modes), but uMecari ships **one archive per line** instead |
| 3.1.38 incremental rebuild (cached) | 25 s |


## 1. Design: one static archive linked into the Unity player

WebGL players cannot load native plugins, but Unity links static libraries (`.a` of wasm objects)
from `Plugins/` into the player's own WebAssembly module. uMecari builds
**pymecari's C ABI implementation (the same source as every native platform) plus every
dependency** (abseil, ICU with the embedded data slice, gloop, xz, flatbuffers, marisa,
subako_nlp, protobuf runtime) into **one archive**, `libmecari_capi_webgl.a`, with the
Emscripten version of the Unity editor line.

The C# side (`UMecari.Unity.WebGL.MecariWebGLBackend`, assembly `UMecari.Runtime`) declares the
same C ABI v1 functions with `[DllImport("__Internal")]`; IL2CPP emits direct wasm-to-wasm
calls. There is no JavaScript bridge, no second module, no second heap and no extra download
besides the model.

```
C#  MecariAnalyzer ──► MecariBackends.Default ──► MecariWebGLBackend (registered at startup)
                                                    │ DllImport("__Internal"), byte[] in, IntPtr out
                                                    ▼
Unity player .wasm  ◄── linked in ── libmecari_capi_webgl.a  (mecari_capi + Mecari core + deps)
```

- **Registration:** in WebGL players `MecariWebGLBackend` registers itself with
  `MecariBackends.Register` at `RuntimeInitializeLoadType.SubsystemRegistration`, so
  `MecariBackends.Default` (and therefore `MecariAnalyzer.Create*`) uses it automatically.
  An explicit `MecariBackends.Override` still wins.
- **Same output as native:** the JSON returned by `mecari_engine_analyze_json` is produced by the
  same C++ code as the desktop/mobile library. `native/webgl/test/compare_native.py` compared 4 models × 4
  sentences against `libmecari_capi.dylib` built from the same pymecari commit: byte-identical
  for both the 3.1.38 and the 4.0.19 archive.
- **Threads:** WebGL has no threads. Every call runs synchronously on the main thread; the
  backend never uses `Task.Run`. Model creation (XZ decompression + FlatBuffer verification)
  blocks the frame (≈1.3 s for `mecari_prons_pitch` in node on an M-series Mac); analysing a
  sentence takes milliseconds.
- **Async APIs run inline:** the Core `*Async` methods (`MecariAnalyzer.CreateAsync`,
  `CreateFromFileAsync`, `AnalyzeAsync`, `AnalyzeBatchAsync`, `MecariModelSource.LoadBytesAsync`,
  …) go through the internal `MecariTaskRunner`: `Task.Run` on threaded platforms, but in WebGL
  players (`UNITY_WEBGL && !UNITY_EDITOR`) the work runs on the calling thread and an
  already-completed task is returned (result, exception or cancellation are carried by the task,
  never thrown synchronously). The model manager's SHA-256 check also runs inline there.
  `MecariUnityAnalyzer.CreateFromBytesAsync` completes synchronously on WebGL as well. Awaiting
  these methods works, but the frame is blocked for the duration of the work.
- **Editor / other platforms:** the class compiles everywhere, but outside WebGL players every
  entry point throws (no `__Internal` symbols are referenced, so other IL2CPP targets link fine).
  In the Editor the native backend is used as usual.
- **No unsafe code:** `UMecari.Runtime` does not allow `unsafe`; inputs are blittable `byte[]`
  (pinned by the marshaller), outputs are `IntPtr` + length copied with `Marshal.Copy` and freed
  with `mecari_free`.

## 2. Approaches compared

Both approaches were actually built and run with the real `mecari_prons_pitch.bin.xz` model.

| | **A. Static archive in the Unity module (chosen)** | B. Separate wasm module via `.jslib` |
|---|---|---|
| Build | `native/webgl/build_webgl.sh`: Bazel + emsdk toolchain pinned to **3.1.38**, `cc_static_library` | upstream `//mecari/web_demo:mecari_wasm` with emsdk **7.0.5** (as pinned upstream) |
| Result | ✅ builds (one 2-line patch for clang 17, see §4) | ✅ builds unpatched |
| Output format | C ABI v1 JSON, **byte-identical to native** | embind objects (`WebDemoAnalysisResult`); no ABI JSON, no `semiotic_type`/`is_special`; computes the debug lattice JSON (27,863 B for the test sentence) on every call. Getting ABI JSON would need our own wrapper module + JS serializer. |
| Sizes | archive 19,214,148 B (3.1.38, portable EH; 5.6 MB gzip — it is not shipped to browsers); a linked test module (archive + libc/libc++ + `main`) is **3,704,681 B** wasm (≈1.55 MB gzip) + 90,084 B JS. In Unity only the Mecari part is added to the player's wasm (libc/libc++ are shared). | **3,898,439 B** wasm (1,601,735 B gzip) + 122,851 B JS, downloaded **in addition** to the Unity player |
| Calls | synchronous wasm-to-wasm, no copies | synchronous after async instantiation, but every string is copied between the two heaps through a jslib |
| Memory | one heap (Unity's) | two heaps; the model lives in the second one |
| Coupling | one archive per Unity Emscripten line (3.1.38 / 4.0.19), both built by CI | independent of Unity's Emscripten |
| Node run (model load) | ≈1.3 s, peak RSS ≈192 MB | 1.4 s, peak RSS ≈199 MB |

A was chosen: it keeps a single implementation and a single JSON schema across all platforms,
needs no JavaScript and no second download, and the feared blocker (building C++20/abseil/gloop
with the LLVM 17 of Emscripten 3.1.38) turned out to need only one small patch. B stays as the
fallback if a future Unity Emscripten cannot compile the tree.

## 3. Building

Requirements: bash, Python 3, Bazelisk (Bazel 9), a host clang (for Bazel host tools), git,
node (smoke test). `build_webgl.sh` installs emsdk itself.

```bash
# Emscripten 3.1.38 = Unity 6000.0–6000.3, 4.0.19 = Unity 6000.5+ (check your editor:
#   <Editor>/PlaybackEngines/WebGLSupport/BuildTools/Emscripten/emscripten/emscripten-version.txt)
MODEL=build/models/mecari_prons_pitch.bin.xz native/webgl/build_webgl.sh build/native/webgl-em3.1.38
EM_VERSION=4.0.19 EMSDK_DIR=build/emsdk-4 WEBGL_WS=build/webgl-ws-4 \
  MODEL=build/models/mecari_prons_pitch.bin.xz native/webgl/build_webgl.sh build/native/webgl-em4.0.19
native/webgl/install_webgl.sh build/native/webgl-em3.1.38 build/native/webgl-em4.0.19
```

`build_webgl.sh` environment: `EM_VERSION` (default 3.1.38), `EH_MODE` (`portable` default,
`js`, `wasm`), `EMSDK_DIR` (default `build/emsdk`), `WEBGL_WS` (default `build/webgl-ws`),
`PYMECARI_SRC` (default `build/pymecari`, shared with `scripts/build_native.sh`),
`UMECARI_BAZEL_DISK_CACHE`, `MODEL`. Steps:

1. installs/activates emsdk `EM_VERSION` under `EMSDK_DIR`;
2. prepares the Bazel workspace with **pymecari's own** `prepare_workspace` (pinned upstream +
   pymecari patches + pymecari `native/`), exactly as the native build does;
3. adds the WebGL overlay: `emscripten_deps.config(version = ...)`, the clang-17 patch for
   subako_nlp, and a `cc_static_library` target over pymecari's `capi_impl`;
4. builds with `--platforms=@emsdk//:platform_wasm` (for 3.x the installed emsdk is injected with
   `--override_repository`, see §4) and, with `EH_MODE=portable`,
   `--per_file_copt=external/.*marisa.*@-fignore-exceptions`; checks the 12 exported `mecari_*`
   symbols and the absence of JS exception-handling imports;
5. writes `libmecari_capi_webgl.a`, `build_info.json`, `SHA256SUMS`, and with `MODEL` set links
   `native/webgl/test/capi_smoke.c` against the archive and runs it under node.

`install_webgl.sh <build-dir>...` reads `build_info.json` and copies each archive with its
PluginImporter meta (`native/webgl/unity-meta/`, WebGL only) to
`Packages/com.ayutaz.umecari/Runtime/Plugins/WebGL/` (git-ignored on develop):

| Archive | Emscripten | Define constraint | Unity |
|---|---|---|---|
| `libmecari_capi_webgl_em3.a` | 3.x (3.1.38) | `!UNITY_6000_5_OR_NEWER` | 6000.0–6000.3 (6000.4 unverified) |
| `libmecari_capi_webgl_em4.a` | 4.x (4.0.19) | `UNITY_6000_5_OR_NEWER` | 6000.5+ |

Set `UNITY_EMSCRIPTEN=3.1.38` to make it refuse an archive of the same major line built with
another exact version. If the matching archive is missing, the Unity WebGL link fails with
undefined `mecari_*` symbols.

CI: `.github/workflows/native-webgl.yml` (push/PR on `native/webgl/**` and the pymecari pin,
manual, `workflow_call`) builds the archive per requested Emscripten version on ubuntu-24.04,
runs the node smoke test with the real model, checks the 12 exported `mecari_*` symbols and
uploads `native-webgl-em<version>`. `webgl.yml` must download that artifact and run
`install_webgl.sh` before the Unity build.

## 4. Toolchain findings

- **emsdk 3.1.38 through Bazel:** `emscripten_deps.config(version = "3.1.38")` pins the version,
  but 3.1.38 is only published as `.tbz2` while the `@emsdk` 7.0.5 Bazel rules fetch `.tar.xz`
  (`GET returned 404 Not Found`). The script therefore installs 3.1.38 with emsdk and passes it
  as `--override_repository=emsdk++emscripten_deps+emscripten_bin_<host>=<emsdk>/upstream`, with a
  generated `BUILD.bazel` (3.1.x still keeps `emscripten/*.py` at the top level, which the
  filegroups must include; otherwise `ModuleNotFoundError: No module named 'emscripten'`).
  On macOS, `EMSDK_OS=macos` avoids `AssertionError: unknown OS` in `emsdk install`.
- **clang 17 bug:** `subako_nlp/text_lattice/text_lattice.h:530:27: error: type constraint
  differs in template redeclaration` (a concept-constrained friend template declared in
  `text_lattice_node.h:156`). `native/webgl/patches/subako_nlp_clang17.patch` drops the friend
  declaration and makes the members public only when `__clang_major__ < 18`. Nothing else in
  C++20 / abseil / ICU / gloop / xz / flatbuffers / protobuf needed changes. No pthreads; the
  embedded ICU data slice works.
- **Exceptions:** the tree is built with `-fno-exceptions`, except marisa-trie, which upstream
  compiles with `-fexceptions` (reached through the feature extractor). With JS exception
  handling its objects import `invoke_*`/`__resumeException` and the archive cannot be linked
  with `-fwasm-exceptions` (Unity's *WebAssembly 2023* target). The default `EH_MODE=portable`
  compiles marisa with `-fignore-exceptions`: `throw` stays a plain `__cxa_throw` call (resolved
  by whatever exception runtime the player links) and no landing pads are emitted. This changes
  nothing observable: marisa has no internal `catch` (only a commented-out `MARISA_CATCH` in
  `marisa/base.h`) and every caller is built with `-fno-exceptions`, so a marisa exception is
  never caught on any platform (native builds terminate as well). Therefore one archive links with
  every Unity *Enable Exceptions* setting. Verified with `emcc` links, not yet in a Unity build.
- **Archive contents:** no embind, no `EM_JS`, no `emval`; pthread functions resolve to
  Emscripten's single-threaded stubs.

## 5. Unity requirements and limits

- **Emscripten must match the editor line.** Unity documents that plugins must be built with the
  editor's Emscripten. 6000.0–6000.3 use 3.1.38-unity, 6000.5+ uses 4.0.19-unity, 6000.4 is
  unverified (`docs/RESEARCH.md` §5.5).
- **Unity's Emscripten is a fork** (`3.1.38-unity`, `4.0.19-unity`). The archives are built with
  upstream 3.1.38 / 4.0.19; compatibility with Unity's patched sysroot (libc++, JS libraries) is
  expected but unverified until a Unity WebGL player is built and run.
- **WebGL multithreading must stay off** (the default). Objects built without `-pthread`
  cannot be linked into a shared-memory module.
- **Memory:** the model is downloaded into a managed `byte[]`, copied once into the C heap and
  decompressed there (`mecari_prons_pitch`: ≈190 MB peak in the node test). Keep the player's
  *Maximum Memory Size* at the Unity 6 default (2048 MB) or higher, and drop references to the
  downloaded `byte[]` after `CreateFromBytes`.
- **Model download and caching:** browsers cannot fetch GitHub release assets (no CORS); host the
  model next to the build (StreamingAssets) or on a CORS-enabled server. On WebGL
  `Application.persistentDataPath` is backed by IndexedDB, subject to the browser's storage
  quota (it can be evicted); the model manager's cache lives there.
- **Do not use `Task.Run` on WebGL** around uMecari calls; call synchronously (or through the
  `*Async` helpers that complete synchronously on WebGL).
