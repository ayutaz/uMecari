# WebGL (Web) backend

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

| Item | Status |
|---|---|
| pymecari C ABI v1 + all deps compiled to a wasm32 static archive with upstream Emscripten 3.1.38 (for Unity 6000.0–6000.3; 6000.0.87f1 and 6000.3.19f1 bundle 3.1.39-git, see §5) | ✅ built locally (macOS arm64) |
| Same with Emscripten 4.0.19 (Unity 6000.5+) | ✅ built locally from scratch (macOS arm64) |
| Archive linked with `emcc` into a node test, real model, output byte-identical to the native library | ✅ 3.1.38 and 4.0.19 (both `EH_MODE=portable`): 16/16 model × sentence pairs identical to `libmecari_capi.dylib` (`native/webgl/test/compare_native.py`) |
| One archive per Emscripten line works with every exception link mode (none / JS / wasm EH) | ✅ in `emcc` links + node |
| Rebuilt on the current pin (pymecari `b481dc9`, google/mecari `8c688b8`) | ✅ 3.1.38 archive rebuilt locally (macOS 26.2, Apple M4 Max, with `-DUCaseMap=UMecariUCaseMap`): `libmecari_capi_webgl.a` 19,217,190 B; node smoke OK (今朝の気温は-5度まで下がった。 → けさのきおんわまいなすごどまでさがった). ✅ Both the 3.1.38 and the 4.0.19 archive built on GitHub Actions on `b481dc9` (`native-webgl.yml`, [run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245), with both `subako_nlp` patches; node smoke test and `UCaseMap` symbol check green). 🚧 The 4.0.19 archive was not rebuilt locally on `b481dc9`, and the local 16/16 `compare_native.py` comparison was not re-run on this pin <!-- TODO(verify): local em4 (4.0.19) archive rebuild and size on b481dc9; 16/16 compare_native.py (em3 + em4) on b481dc9 --> |
| Rebuilt on the previous pin (pymecari `09bec65`) | ✅ both archives rebuilt locally: 3.1.38: 19,214,148 B, 4.0.19: 19,392,198 B, node smoke OK, 16/16 byte-identical to native. These sizes are from before the `UCaseMap` rename (§4); the 3.1.38 archive was then rebuilt with it (node smoke OK) |
| C# backend (`MecariWebGLBackend`) marshalling code run against the same C ABI | ✅ via a test define against the macOS dylib, and in browser players (below) |
| **Unity 6000.3.19f1 WebGL player** (IL2CPP, no threads, em3 archive) built and run in **headless Chrome 159** on macOS (local server), real model | ✅ on the current pin `b481dc9` (2026-12-16): backend `webgl`, `IsRealInference == true`, output identical to the native golden data (§6). Also ✅ on the previous pin `09bec65` (2026-12-15) |
| **Unity 6000.0.87f1 WebGL player**, same settings and browser | ✅ on `b481dc9` (2026-12-16): same output as 6000.3.19f1 (§6). Also ✅ on `09bec65` (2 runs) |
| Model loaded from StreamingAssets in the browser (`CreateFromStreamingAssetsAsync`) | ✅ (the path used by the runs above) |
| Core `*Async` APIs run inline on WebGL (`MecariTaskRunner`) | ✅ for the StreamingAssets path in the players above; 🚧 paths with real asynchronous work (model download through the model manager, `Task.Delay` retries) were not run on WebGL |
| Model download (`MecariModelManager`) and IndexedDB cache in a browser | 🚧 not run; ship the model in StreamingAssets (§5) |
| Other browsers (Firefox, Safari, headed Chrome), mobile browsers, real devices | 🚧 not run |
| Unity builds with Unity-side compression (gzip / Brotli), threads, other exception settings | 🚧 not run (the runs above use *Compression Format: Disabled*) |
| Unity 6000.5+ (em4 archive) WebGL player | 🚧 not run |
| CI workflow `native-webgl.yml` (em3 + em4 archives, node smoke test, ICU `UCaseMap` symbol check) | ✅ GitHub Actions on the current pin `b481dc9`, commit `ff728ea`, [run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245): Emscripten 3.1.38 and 4.0.19 archives built (with both `subako_nlp` patches), node smoke test and the `UMecariUCaseMap` symbol check green. Previous pin `09bec65`: [run 49494350269](https://github.com/ayutaz/uMecari/actions/runs/49494350269) (commit `c7540cb`) |
| CI workflow `webgl.yml` (Unity WebGL build + browser test) | 🚧 manual-only; not run on GitHub (needs the Unity license secrets, which are not configured) |

**Overall: ✅ for a Unity WebGL build + headless Chrome on Unity 6000.0.87f1 and 6000.3.19f1
(macOS 26.2, Apple M4 Max, local server) on the current pin `b481dc9` (em3 archive built locally on
that pin; both archives (em3 / em4) also built and smoke-tested by `native-webgl.yml` on GitHub
Actions). 🚧 for everything else** (model download on WebGL, other browsers and devices, Unity-side
compression, 6000.5 / em4 in Unity, the local em4 rebuild and 16/16 comparison on `b481dc9`, the Unity
`webgl.yml` workflow).

### Experiments (all with the real `mecari_prons_pitch.bin.xz`, macOS arm64; node 25 unless a Unity build is named)

| Experiment | Result |
|---|---|
| 3.1.38 archive, `EH_MODE=portable`, linked with 3.1.38 `emcc`: (1) default (no `-fexceptions`), (2) `-fexceptions -sDISABLE_EXCEPTION_CATCHING=0`, (3) `-fwasm-exceptions` | ✅ ✅ ✅ — archive has 0 `invoke_*` / `__cxa_find_matching_catch` / `__resumeException` imports |
| 3.1.38 archive, `EH_MODE=js` (upstream flags), linked with `-fwasm-exceptions` | ❌ `compiler.js: Aborting compilation due to previous errors` (`___resumeException`) — why `portable` is the default |
| 4.0.19 end-to-end from a clean workspace (`@emsdk` fetches 4.0.19 itself, no override) | ✅ 411 s wall time (16 cores), archive 19,392,198 B, smoke wasm 3,685,769 B |
| 4.0.19 archive with JS EH / wasm EH links | ✅ ✅ |
| 3.1.38 archive linked by 4.0.19 `emcc` (one archive for both Unity lines?) | ⚠️ only with a shim: 3.1.x objects import `_emscripten_err` (abseil raw logging), 4.x only provides `emscripten_err`. Works in node with the shim (all 3 EH modes), but uMecari ships **one archive per line** instead |
| 3.1.38 incremental rebuild (cached) | 25 s |
| 3.1.38 archive in a Unity 6000.3.19f1 WebGL link, without the `UCaseMap` rename | ❌ `wasm-ld: error: duplicate symbol: UCaseMap::UCaseMap(...)` against Unity's own ICU 73 — fixed by `-DUCaseMap=UMecariUCaseMap` (§4) |
| em3 + em4 archives both installed, Unity 6000.3.19f1 WebGL build | ❌ `llvm-ar: error: ... 'coding.o': invalid relocation type: 26` — PluginImporter define constraints are ignored for static libraries; fixed by `MecariWebGLPluginSelector` (§3) |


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
  blocks the frame (≈1.3 s for `mecari_prons_pitch` in node on an M-series Mac, ≈1.0 s for
  `CreateFromBytes` in headless Chrome, §6); analysing a sentence takes milliseconds (≈10 ms for
  the smoke sentence in headless Chrome, §6).
- **Async APIs run inline:** the Core `*Async` methods (`MecariAnalyzer.CreateAsync`,
  `CreateFromFileAsync`, `AnalyzeAsync`, `AnalyzeBatchAsync`, `MecariModelSource.LoadBytesAsync`,
  …) go through the internal `MecariTaskRunner`: `Task.Run` on threaded platforms, but in WebGL
  players (`UNITY_WEBGL && !UNITY_EDITOR`) the work runs on the calling thread and an
  already-completed task is returned (result, exception or cancellation are carried by the task,
  never thrown synchronously). The model manager's SHA-256 check also runs inline there.
  `MecariUnityAnalyzer.CreateFromBytesAsync` completes synchronously on WebGL as well. Awaiting
  these methods works, but the frame is blocked for the duration of the work.
- **Continuations resume on the main thread:** work that really is asynchronous on WebGL
  (`UnityWebRequest` for StreamingAssets or a download) completes on the main thread under
  `UnitySynchronizationContext`. A `ConfigureAwait(false)` continuation is then queued to the
  ThreadPool, which never runs in a WebGL player, so the await never resumed
  (`CreateFromStreamingAssetsAsync` hung after fetching the model). The Unity glue therefore uses
  `ConfigureAwait(MecariMainThread.ContinueOnCapturedContext)`, which is `true` only in WebGL
  players, and resumes on the next player-loop tick.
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
| Coupling | one archive per Unity Emscripten line (3.x: built with 3.1.38 / 4.x: 4.0.19), both built by CI | independent of Unity's Emscripten |
| Node run (model load) | ≈1.3 s, peak RSS ≈192 MB | 1.4 s, peak RSS ≈199 MB |

A was chosen: it keeps a single implementation and a single JSON schema across all platforms,
needs no JavaScript and no second download, and the feared blocker (building C++20/abseil/gloop
with the LLVM 17 of Emscripten 3.1.38) turned out to need only one small patch. B stays as the
fallback if a future Unity Emscripten cannot compile the tree.

## 3. Building

Requirements: bash, Python 3, Bazelisk (Bazel 9), a host clang (for Bazel host tools), git,
node (smoke test). `build_webgl.sh` installs emsdk itself.

```bash
# Emscripten 3.1.38 archive = Unity 6000.0–6000.3 (6000.0.87f1 / 6000.3.19f1 bundle 3.1.39-git), 4.0.19 = Unity 6000.5+
# (check your editor:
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
   subako_nlp (added to the `patches` list of subako_nlp's `git_override`, which since pin `b481dc9`
   already carries pymecari's `patches/0005` evaluation-order fix; the two patches touch different
   files), and a `cc_static_library` target over pymecari's `capi_impl`;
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
| `libmecari_capi_webgl_em3.a` | 3.x (built with 3.1.38) | `!UNITY_6000_5_OR_NEWER` | 6000.0–6000.3 (✅ 6000.0.87f1, 6000.3.19f1; 6000.4 unverified) |
| `libmecari_capi_webgl_em4.a` | 4.x (4.0.19) | `UNITY_6000_5_OR_NEWER` | 6000.5+ (🚧 not run in Unity) |

**Only one archive may reach the build.** PluginImporter `defineConstraints` are not applied to
native static libraries: with both archives installed, Unity 6000.3.19f1 passed both to `emar` and
the build failed (`llvm-ar: error: ... 'coding.o': invalid relocation type: 26`; the em4 objects
come from a newer LLVM). The editor script `MecariWebGLPluginSelector` (assembly `UMecari.Editor`)
sets an include-in-build delegate on the archives so that only the one for the editor's
Emscripten line is included (`em4` when `UNITY_6000_5_OR_NEWER`, otherwise `em3`). With both
archives installed, the Unity 6000.0.87f1 build kept only em3 and succeeded.

Set `UNITY_EMSCRIPTEN` to the content of the editor's `emscripten-version.txt` to make
`install_webgl.sh` refuse an archive of the same major line built with another release. Unity
bundles upstream development snapshots: `X.Y.Z-git` is a commit after release `X.Y.(Z-1)`, so
`UNITY_EMSCRIPTEN=3.1.39-git` (Unity 6000.0.87f1 and 6000.3.19f1) expects an archive built with
3.1.38. Other suffixes (e.g. `-unity`) are dropped; a plain `X.Y.Z` must match exactly. If the
matching archive is missing, the Unity WebGL link fails with undefined `mecari_*` symbols.

CI: `.github/workflows/native-webgl.yml` (push/PR on `native/webgl/**` and the pymecari pin,
manual, `workflow_call`) builds the archive per requested Emscripten version on ubuntu-24.04,
runs the node smoke test with the real model, checks the 12 exported `mecari_*` symbols and
uploads `native-webgl-em<version>`. `webgl.yml` calls it for Emscripten 3.1.38, checks the
artifact's `SHA256SUMS`, runs `install_webgl.sh` (with `UNITY_EMSCRIPTEN=3.1.39-git` for 6000.0.87f1 /
6000.3.19f1; other editors must pass `unityEmscripten`, 6000.5+ is refused because it needs em4),
stages the model in StreamingAssets, builds the player, checks that the archive was linked, and
fails the browser smoke unless the page reports `backend` `webgl` and `isRealInference` true.
`native-webgl.yml` ✅ ran on GitHub on pin `b481dc9` ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245), em3 + em4). `webgl.yml` has not run on GitHub yet (🚧); its Unity jobs need the license secrets.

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
  every Unity *Enable Exceptions* setting. Verified with `emcc` links; in Unity only the build
  settings listed in §6 were built.
- **ICU `UCaseMap` clash with Unity's ICU:** Unity's WebGL player links its own ICU 73
  (TextRenderingModule). ICU versions its C functions (`u_*_78`) and its C++ namespace (`icu_78`),
  but not the global C++ struct `UCaseMap`, so its constructor/destructor clashed at the Unity link:
  `wasm-ld: error: duplicate symbol: UCaseMap::UCaseMap(char const*, unsigned int, UErrorCode*)`.
  `build_webgl.sh` compiles every translation unit with `--copt=-DUCaseMap=UMecariUCaseMap`. Only
  the C++ symbol name changes; the C ABI, the ICU C API and the output are unchanged (node smoke
  and the browser runs in §6 give the same output). This is a build flag carried by uMecari, listed
  in `docs/design/UPSTREAM_PROPOSALS.md`.
- **Archive contents:** no embind, no `EM_JS`, no `emval`; pthread functions resolve to
  Emscripten's single-threaded stubs.

## 5. Unity requirements and limits

- **Emscripten must match the editor line.** Unity documents that plugins must be built with the
  editor's Emscripten. Unity 6000.0.87f1 and 6000.3.19f1 both bundle Emscripten **3.1.39-git**
  (upstream commit `a2ee372`, after the 3.1.38 release; Unity's clang 17 fork), read from
  `emscripten-version.txt` of the installed editors. (Earlier versions of this document said
  "3.1.38-unity"; that was wrong.) The archive built with upstream emsdk **3.1.38** links and runs
  in both (§6). 6000.5+ is expected to use 4.0.19 (`docs/RESEARCH.md` §5.5; not checked in an
  installed editor), 6000.4 is unverified.
- **Unity's Emscripten is not a release.** The em3 archive is built with upstream 3.1.38; linking it
  with Unity's 3.1.39-git toolchain and sysroot (libc++, JS libraries) is verified only for the two
  editors above. The em4 archive has not been linked by Unity.
- **WebGL multithreading must stay off** (the default). Objects built without `-pthread`
  cannot be linked into a shared-memory module.
- **Memory:** the model is downloaded into a managed `byte[]`, copied once into the C heap and
  decompressed there (`mecari_prons_pitch`: ≈190 MB peak in the node test). Keep the player's
  *Maximum Memory Size* at the Unity 6 default (2048 MB) or higher, and drop references to the
  downloaded `byte[]` after `CreateFromBytes`.
- **Ship the model in StreamingAssets (recommended).** Put the `.bin.xz` under
  `Assets/StreamingAssets/` and load it with `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`;
  this is the path verified in the browser (§6). The model is fetched over HTTP from the same
  origin as the build (25,876,900 B for `mecari_prons_pitch.bin.xz`).
- **Model download and caching (🚧 not run on WebGL):** browsers cannot fetch GitHub release
  assets (no CORS); a download would need a CORS-enabled server. On WebGL
  `Application.persistentDataPath` is backed by IndexedDB, subject to the browser's storage
  quota (it can be evicted); the model manager's cache lives there. The model manager's download,
  retry (`Task.Delay`) and cache paths have not been run in a browser.
- **Do not use `Task.Run` on WebGL** around uMecari calls; call synchronously (or through the
  `*Async` helpers that complete synchronously on WebGL).

## 6. Unity WebGL builds run in a browser (2026-12-16, pin `b481dc9`)

Environment: macOS 26.2, Apple M4 Max; the build served from `127.0.0.1` by a local HTTP server and
opened in **headless Chrome 159.0.8154.59** (driven by playwright-core, SwiftShader rendering). Player
settings: WebGL, IL2CPP, threads off, WebGL template `uMecari` (`Assets/WebGLTemplates/uMecari`),
*Compression Format: Disabled*. The em3 archive was built locally with upstream emsdk 3.1.38 on
pymecari `b481dc9` with `-DUCaseMap=UMecariUCaseMap` (`libmecari_capi_webgl.a`, 19,217,190 B; both
editors bundle Emscripten 3.1.39-git). The same builds were first made on the previous pin `09bec65`
(2026-12-15) with the same output. The page runs the smoke runner with the real
`mecari_prons_pitch.bin.xz`, loaded from StreamingAssets with `CreateFromStreamingAssetsAsync`.

| Unity | Result |
|---|---|
| 6000.3.19f1 | ✅ build with 0 `error CS`; backend `webgl`, `IsRealInference == true`, ABI 1; 今日はいい天気ですね。 → きょーわいーてんきですね, accent phrases 今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL) — identical to the golden data (`normal-001`) of the native library |
| 6000.0.87f1 | ✅ build with 0 `error CS`; backend `webgl`, `IsRealInference == true`, same output as 6000.3.19f1. (On `09bec65`, with the em3 and em4 archives both installed, `MecariWebGLPluginSelector` kept em3 only.) |

Timings (single page loads as reported by the smoke page; not a benchmark). `Analyze` of the smoke
sentence on `b481dc9`: 10.5 ms (6000.3.19f1), 11.2 ms (6000.0.87f1). The other rows are from the
previous pin `09bec65` and were not recorded again:

| `09bec65` | 6000.3.19f1 | 6000.0.87f1 |
|---|---|---|
| StreamingAssets fetch of the model | ≈2.1 s | — |
| `CreateFromBytes` (XZ decompression + verification) | ≈0.99–1.0 s | — |
| `Analyze` of the smoke sentence | ≈10 ms | 11.7 ms / 10.7 ms |
| Page load → result ready | ≈4.9 s | 5.09 s / 4.90 s |

<!-- TODO(verify): StreamingAssets fetch, CreateFromBytes and page-load times on b481dc9; none recorded on 6000.0.87f1. -->

Build output sizes on `b481dc9` (uncompressed build as written by Unity; gzip `-9` and Brotli quality 11
measured locally on the files, not produced by Unity; the whole build folder including the model is
53,009,244 B on 6000.3.19f1 and 49,933,363 B on 6000.0.87f1). On `09bec65` the `.wasm` files were
22,199,975 B (6000.3.19f1) and 18,921,478 B (6000.0.87f1); the other files had the same sizes:

| File | 6000.3.19f1 | 6000.0.87f1 |
|---|---|---|
| `.wasm` | 22,200,375 B (gzip 7,180,134 B / Brotli 5,244,706 B) | 18,921,880 B (gzip 5,968,174 B / Brotli 4,368,293 B) |
| `.data` | 4,494,361 B | 4,710,070 B |
| `.framework.js` | 407,668 B | 395,100 B |
| `.loader.js` | 26,982 B | 26,455 B |
| Model `mecari_prons_pitch.bin.xz` (StreamingAssets, fetched at run time) | 25,876,900 B | 25,876,900 B |

No build of the same project without uMecari was made, so the share of the `.wasm` that uMecari
adds is not measured. <!-- TODO(verify): baseline WebGL build without uMecari for the size delta. -->

Fixes needed for these runs (all in the repository now):

1. `build_webgl.sh`: `-DUCaseMap=UMecariUCaseMap` against the duplicate `UCaseMap` symbol with
   Unity's ICU 73 (§4).
2. Unity glue: continuations resume on the captured context in WebGL players
   (`MecariMainThread.ContinueOnCapturedContext`, §1); before, `CreateFromStreamingAssetsAsync` hung
   after the model fetch.
3. `MecariWebGLPluginSelector`: only the archive of the editor's Emscripten line is included (§3).

Also, `install_webgl.sh` maps `UNITY_EMSCRIPTEN=X.Y.Z-git` to release `X.Y.(Z-1)` (§3).

Not verified: other browsers and headed Chrome, mobile browsers and real devices, Unity-side
gzip/Brotli builds, `webgl.yml` / GameCI on GitHub, Unity 6000.5+ (em4 archive), and Core async paths
with real asynchronous work on WebGL (model download, `Task.Delay` retries).
