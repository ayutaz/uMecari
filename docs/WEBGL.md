# WebGL (Web) backend

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

uMecari runs in Unity WebGL players: the same C ABI as the native platforms is compiled to a wasm
static archive and linked into the player's own WebAssembly module (no JavaScript bridge, no second
download). Ship the model in StreamingAssets; the output is byte-identical to the native library.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned. Full verification
history: [STATUS.md](STATUS.md).

| | Status |
|---|---|
| Unity 6000.0.87f1 / 6000.3.19f1 WebGL player (em3), headless Chrome 159 (macOS, local server), model from StreamingAssets | ✅ pin `b481dc9` (2026-12-16) |
| Unity 6000.5.11f1 WebGL player (em4; Unity bundles Emscripten 4.0.20-git), headless Chromium 160, *WebAssembly 2023* on and off | ✅ pin `b481dc9` (2026-12-16), embedded package ([§6](#later-runs-2026-12-16-em4-on-unity-6000511f1-both-archives-installed)) |
| wasm archive, Emscripten 3.1.38 (Unity 6000.0–6000.3) | ✅ built locally and on GitHub Actions (`b481dc9`) |
| wasm archive, Emscripten 4.0.19 (Unity 6000.5+) | ✅ built on GitHub Actions (`b481dc9`); ✅ linked and run by Unity 6000.5.11f1 |
| Output byte-identical to the native library (node, 16/16 model × sentence pairs) | ✅ pin `09bec65`; 🚧 not re-run on `b481dc9` |
| `MecariWebGLPluginSelector` with both archives installed (only one reaches the link) | ✅ 6000.0.87f1 (pin `09bec65`), 6000.3.19f1 → em3 and 6000.5.11f1 → em4 (`b481dc9`), embedded package; `MecariWebGLPluginSelectorTests` 7/7 in the 6000.3.19f1 and 6000.5.11f1 Editors |
| Unity 6000.4, Unity 6000.6+ players | 🚧 not run |
| Core `*Async` APIs run inline on WebGL (`MecariTaskRunner`) | ✅ StreamingAssets path in the players above; 🚧 paths with real asynchronous work (model download, `Task.Delay` retries) not run |
| Model download (`MecariModelManager`) and IndexedDB cache in a browser | 🚧 not run |
| Other browsers (Firefox, Safari, headed Chrome), mobile browsers, real devices | 🚧 not run |
| Unity-side compression (gzip / Brotli), threads, other exception settings | 🚧 not run (the runs use *Compression Format: Disabled*) |
| CI `native-webgl.yml` (em3 + em4 archives, node smoke, `UCaseMap` symbol check) | ✅ GitHub Actions, pin `b481dc9` |
| CI `webgl.yml` (Unity WebGL build + browser test) | 🚧 manual-only; not run on GitHub (needs the Unity license secrets, which are not configured) |
| WebGL archives (em3 + em4) in the release package | ✅ from `v0.1.0-preview.2` ([release run 49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340)): a WebGL build from the installed `.tgz` (immutable package) linked only em3 on 6000.0.87f1 / 6000.3.19f1 and only em4 on 6000.5.11f1, headless Chromium 160 (macOS, 2026-12-16). `v0.1.0-preview.1` has no archive: build and install it yourself (below) |

<!-- TODO(verify): local em4 (4.0.19) archive rebuild and size on b481dc9; 16/16 compare_native.py (em3 + em4) on b481dc9 -->

## Quick start

1. **Get the archive.** Releases from `v0.1.0-preview.2` on ship both archives in the package
   (`Runtime/Plugins/WebGL/`; the editor keeps the one of its Emscripten line, [§3](#3-building)),
   so nothing needs to be built (✅ built from the installed `0.1.0-preview.2` `.tgz` on 6000.0.87f1,
   6000.3.19f1 and 6000.5.11f1).
   Otherwise build the archive for your editor's Emscripten line and install it into the package
   ([§3](#3-building)). Unity 6000.0–6000.4 need the 3.1.38 archive, 6000.5+ the 4.0.19 one
   ([§5](#5-unity-requirements-and-limits)):

   ```bash
   MODEL=build/models/mecari_prons_pitch.bin.xz native/webgl/build_webgl.sh build/native/webgl-em3.1.38
   native/webgl/install_webgl.sh build/native/webgl-em3.1.38
   ```

2. **Player Settings:** WebGL, IL2CPP, *multithreading off* (the default), *Maximum Memory Size* at
   least the Unity 6 default (2048 MB). See [§5](#5-unity-requirements-and-limits).
3. **Model:** put `mecari_prons_pitch.bin.xz` (or another model) under `Assets/StreamingAssets/` and
   load it with `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`. Model download from GitHub does
   not work in browsers (no CORS).
4. **No threads:** do not wrap uMecari calls in `Task.Run`. The `*Async` APIs complete synchronously
   on WebGL, so loading the model blocks the frame for about a second.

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
- **Tested outside the browser too:** the backend's marshalling code was also run against the macOS
  dylib through a test define.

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
# Emscripten 3.1.38 archive = Unity 6000.0–6000.4 (6000.0.87f1 / 6000.3.19f1 bundle 3.1.39-git), 4.0.19 = Unity 6000.5+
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
| `libmecari_capi_webgl_em3.a` | 3.x (built with 3.1.38) | `!UNITY_6000_5_OR_NEWER` | 6000.0–6000.4 per Unity's manual (✅ 6000.0.87f1, 6000.3.19f1; 🚧 6000.4 not run) |
| `libmecari_capi_webgl_em4.a` | 4.x (4.0.19) | `UNITY_6000_5_OR_NEWER` | 6000.5+ per Unity's manual (✅ 6000.5.11f1; 🚧 6000.6+ not run) |

**Only one archive may reach the build.** PluginImporter `defineConstraints` are not applied to
native static libraries: with both archives installed, Unity 6000.3.19f1 passed both to `emar` and
the build failed (`llvm-ar: error: ... 'coding.o': invalid relocation type: 26`; the em4 objects
come from a newer LLVM). The editor script `MecariWebGLPluginSelector` (assembly `UMecari.Editor`)
sets an include-in-build delegate on the archives so that only the one for the editor's
Emscripten line is included (`em4` when `UNITY_6000_5_OR_NEWER`, otherwise `em3`). With both
archives installed, the Unity 6000.0.87f1 build kept only em3 and succeeded (pin `09bec65`); on `b481dc9`
(2026-12-16) 6000.3.19f1 linked only em3 and 6000.5.11f1 only em4 (read from the build graph
`Library/Bee/Player*.dag.json`; `Editor.log` does not show the link command). These runs used the embedded
package. From the installed `0.1.0-preview.2` `.tgz` (immutable package, 2026-12-16): 6000.0.87f1 and 6000.3.19f1
linked only em3, 6000.5.11f1 only em4, each archive with the SHA256 of the release zip's `build_info.json`.

Set `UNITY_EMSCRIPTEN` to the content of the editor's `emscripten-version.txt` to make
`install_webgl.sh` refuse an archive of the same major line built with another release. Unity
bundles upstream development snapshots: `X.Y.Z-git` is a commit after release `X.Y.(Z-1)`, so
`UNITY_EMSCRIPTEN=3.1.39-git` (Unity 6000.0.87f1 and 6000.3.19f1) expects an archive built with
3.1.38, and `4.0.20-git` (Unity 6000.5.11f1) one built with 4.0.19. Other suffixes (e.g. `-unity`) are dropped; a plain `X.Y.Z` must match exactly. If the
matching archive is missing, the Unity WebGL link fails with undefined `mecari_*` symbols.

CI: `.github/workflows/native-webgl.yml` (push/PR on `native/webgl/**` and the pymecari pin,
manual, `workflow_call`) builds the archive per requested Emscripten version on ubuntu-24.04,
runs the node smoke test with the real model, checks the 12 exported `mecari_*` symbols and
uploads `native-webgl-em<version>` (the build log goes to `log-native-webgl-em<version>`).
`release.yml` calls it for 3.1.38 and 4.0.19, checks each `build_info.json` (pymecari pin, ABI 1,
exact Emscripten version, archive SHA256) and installs both archives into the release package.
`webgl.yml` calls it for Emscripten 3.1.38, checks the
artifact's `SHA256SUMS`, runs `install_webgl.sh` (with `UNITY_EMSCRIPTEN=3.1.39-git` for 6000.0.87f1 /
6000.3.19f1; other editors must pass `unityEmscripten`, 6000.5+ is refused because it needs em4),
stages the model in StreamingAssets, builds the player, checks that the archive was linked, and
fails the browser smoke unless the page reports `backend` `webgl` and `isRealInference` true.
`native-webgl.yml` is ✅ green on pin `b481dc9` (em3 + em4; run links in [STATUS.md](STATUS.md)).
`webgl.yml` has not run on GitHub yet (🚧); its Unity jobs need the license secrets.

### Archive sizes

| Archive | Size | Pin | Notes |
|---|---|---|---|
| `libmecari_capi_webgl.a`, Emscripten 3.1.38 | 19,217,190 B | `b481dc9` | local build (macOS 26.2, Apple M4 Max) with `-DUCaseMap=UMecariUCaseMap`; node smoke OK (今朝の気温は-5度まで下がった。 → けさのきおんわまいなすごどまでさがった) |
| `libmecari_capi_webgl.a`, Emscripten 3.1.38 | 19,214,148 B | `09bec65` | before the `UCaseMap` rename (§4); node smoke OK, 16/16 byte-identical to native |
| `libmecari_capi_webgl.a`, Emscripten 4.0.19 | 19,392,198 B | `09bec65` | before the `UCaseMap` rename; node smoke OK, 16/16 byte-identical to native |

The archive itself is not downloaded by browsers: it is linked into the player's `.wasm` (player
sizes in §6).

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

### Experiments

All with the real `mecari_prons_pitch.bin.xz`, macOS arm64; node 25 unless a Unity build is named.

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
| em3 + em4 archives both installed, with `MecariWebGLPluginSelector`, Unity 6000.3.19f1 (*WebAssembly 2023* off) | ✅ only em3 linked, no `llvm-ar` / relocation error; runs in headless Chromium (§6) |
| em4 archive in Unity 6000.5.11f1 (Emscripten 4.0.20-git), *WebAssembly 2023* on (default) and off | ✅ ✅ links and runs in headless Chromium (§6) |

## 5. Unity requirements and limits

- **Emscripten must match the editor line.** Unity documents that plugins must be built with the
  editor's Emscripten. Unity 6000.0.87f1 and 6000.3.19f1 both bundle Emscripten **3.1.39-git**
  (upstream commit `a2ee372`, after the 3.1.38 release; Unity's clang 17 fork), read from
  `emscripten-version.txt` of the installed editors. The archive built with upstream emsdk **3.1.38** links and runs
  in both (§6). Unity's manual page *Web native plug-ins for Emscripten* lists Emscripten
  **3.1.38-unity** ("Unity 2023.2 and later") in the 6000.0–6000.4 manuals and **4.0.19-unity**
  ("Unity 6000.5 and later") in the 6000.5–6000.7 manuals
  ([6000.4](https://docs.unity3d.com/6000.4/Documentation/Manual/webgl-native-plugins-with-emscripten.html),
  [6000.5](https://docs.unity.com/en-us/engine/6000.5/manual/platform-specific/webgl/develop/native-plugins-with-emscripten));
  the [6000.5.0a9 release notes](https://unity.com/releases/editor/whats-new/6000.5.0a9) say
  "Updated Emscripten SDK compiler toolchain used by Unity's Web platform from earlier Emscripten
  3.1.38 to version 4.0.19". Hence em3 for 6000.0–6000.4 and em4 for 6000.5+. Unity 6000.5.11f1
  bundles Emscripten **4.0.20-git** (its `emscripten-version.txt`), and the em4 archive (built with
  upstream 4.0.19) links and runs there (§6). 6000.4 and 6000.6+ editors were not checked.
  <!-- TODO(verify): emscripten-version.txt of 6000.4 and 6000.6+ editors; WebGL build on 6000.4 (em3) and 6000.6+ (em4) -->
- **Unity 6000.5 enables *WebAssembly 2023* by default** (same 6000.5.0a9 release notes). For that
  target Unity's 6000.5 manual lists the plug-in compiler flags `-msimd128 -fwasm-exceptions
  -mbulk-memory -mnontrapping-fptoint -msse4.2 -sSUPPORT_LONGJMP=wasm`. The em4 archive is built with
  the default flags plus `EH_MODE=portable` (it links with `-fwasm-exceptions` under `emcc`, §4).
  ✅ Unity 6000.5.11f1 linked and ran it with *WebAssembly 2023* on (link flags `-fwasm-exceptions
  -sWASM_LEGACY_EXCEPTIONS=1 -sSUPPORT_LONGJMP=wasm -msimd128 -mbulk-memory -mnontrapping-fptoint`) and off.
- **Unity's Emscripten is not a release.** The em3 archive is built with upstream 3.1.38; linking it
  with Unity's 3.1.39-git toolchain and sysroot (libc++, JS libraries) is verified only for the two
  editors above, and the em4 archive (upstream 4.0.19) with Unity's 4.0.20-git only for 6000.5.11f1.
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

### Later runs (2026-12-16): em4 on Unity 6000.5.11f1, both archives installed

macOS 26.2, Apple M4 Max, pin `b481dc9`, develop `a6f81e1`, the repository project (embedded package) with
**both** the em3 (3.1.38) and em4 (4.0.19) archives of `b481dc9` installed; served from `127.0.0.1` and opened
in **headless Chromium** (Playwright 1.66.0, Chromium headless shell 160.0.8195.19, SwiftShader); IL2CPP,
threads off, model from StreamingAssets. Every run: backend `webgl`, `IsRealInference == true`, the same output
as above. The runtime `mecari_build_info` names the archive's compiler: clang 17 (em3) on 6000.3.19f1, clang 22
(em4) on 6000.5.11f1.

| Unity | Archive linked | *WebAssembly 2023* | Result |
|---|---|---|---|
| 6000.3.19f1 (Emscripten 3.1.39-git) | em3 only | off | ✅ no `llvm-ar` / relocation error; `Analyze` 10.1 ms (single call) |
| 6000.5.11f1 (Emscripten 4.0.20-git) | em4 only | on (default) and off | ✅ both builds; `Analyze` 7.9 ms and 8.6 ms (single calls of the two runs) |

Corpus timings of these players (bench mode, indicative, busy machine): [BENCHMARKS.md](BENCHMARKS.md#unity-players-indicative).
Build sizes were not recorded for these runs.

Not verified: other browsers and headed Chrome, mobile browsers and real devices, Unity-side
gzip/Brotli builds, `webgl.yml` / GameCI on GitHub, Unity 6000.4 and 6000.6+, a build from the
Git URL package (the `.tgz` form ran, same content), and Core async paths with
real asynchronous work on WebGL (model download, `Task.Delay` retries).

## Development changes

The inline batch path yields after groups of eight inputs when a Unity synchronization context is present. This path passed compilation only. Repeat browser execution, cancellation and frame timing for both Emscripten versions. The new dynamic ABI bindings are unavailable in the shipping WebGL archives.
