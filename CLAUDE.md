# CLAUDE.md — instructions for AI coding agents working on uMecari

uMecari is an **unofficial, community-maintained** Unity SDK for
[Google Mecari](https://github.com/google/mecari) (Japanese reading / pronunciation /
lexical pitch-accent predictor). It is **not** a Google product.

- Repository: https://github.com/ayutaz/uMecari (Apache-2.0). Maintainers: ayutaz, yousan.
- UPM package `com.ayutaz.umecari` in `Packages/com.ayutaz.umecari`, namespace `UMecari`.
- Unity **6000.0+**, **C# 9**, CPU only. No Sentis / ONNX dependency: inference runs in the
  official Mecari C++ core through a small C ABI (`mecari_capi`).
- **uMecari reuses pymecari's native layer; it does not re-implement inference and has no C/C++
  code of its own.** The native library is built from [pymecari](https://github.com/ayutaz/pymecari)
  at the commit pinned in `native/upstream/PYMECARI` — the same binary and ABI as pymecari's wheels.

## Talking to the user

- **Respond to the user in Japanese.** Code identifiers, commands, file names, log excerpts and
  technical terms may stay as they are.
- Documentation in the repository is written in English, except files named `*_ja.md`.

## Layout

```
Packages/com.ayutaz.umecari/
  Runtime/Core/        UMecari.Core (noEngineReferences; compiled by tests/dotnet too)
    Types/ Backend/ Interop/ Json/ Text/ Api/ Models/ Phonemes/
  Runtime/Unity/       UMecari.Runtime (Unity glue: UnityWebRequest, StreamingAssets, lifecycle)
  Runtime/Plugins/     native binaries per platform (not committed on main/develop)
  Editor/              UMecari.Editor (Tools > uMecari > Analyzer / Model Manager / Native Status)
  Tests/{Editor,Runtime}/  Unity Test Framework
  Samples~/            Package Manager samples
native/
  upstream/PYMECARI    pinned pymecari commit (b481dc94...) + the google/mecari commit it pins (8c688b8...)
  include/mecari_capi/mecari_capi.h   C ABI v1 (copy of pymecari's header at the pinned commit)
  capi/exported_symbols.txt           the 12 ABI v1 functions (smoke check)
  mobile/              Android / iOS build helpers
  unity-meta/          PluginImporter .meta templates for Runtime/Plugins
scripts/               build_native.sh (runs pymecari's scripts/build_native.py), smoke_native.sh,
                       install_native.sh, compat/*.py (smoke.py, make_golden.py, check_golden.py, compare.py)
tests/dotnet/          NUnit tests of UMecari.Core (net8.0, LangVersion 9)
tests/golden/          corpus + JSON lines from the REAL pymecari-built library (macOS arm64)
docs/                  user docs; docs/design/ = internal contracts
.github/workflows/     CI
```

## Sources of truth

- **`docs/design/CONTRACT.md`** — assemblies, namespaces, folder ownership and shared signatures
  across work streams. Change a shared name or signature only together with every user of it, and
  update the contract in the same change.
- **`native/include/mecari_capi/mecari_capi.h`** — the C ABI and the analysis JSON schema (ABI v1).
  It is a copy of pymecari's header and must match the pinned pymecari commit. Incompatible changes
  go to pymecari first and bump `MECARI_CAPI_ABI_VERSION`; then bump the pin and update the copy,
  `NativeMethods.ExpectedAbiVersion`, the JSON parser and CONTRACT.md together.
- **`native/upstream/PYMECARI`** — which native sources are built. When unsure about native
  behaviour, read pymecari's `native/src/` at that commit (a checkout appears in `build/pymecari/`
  after a build) instead of guessing.
- `docs/MODELS.md` — models, cache, offline use, integrity, error kinds.
- `docs/ARCHITECTURE.md`, `docs/BUILDING.md`, `docs/ROADMAP.md`, `docs/TROUBLESHOOTING.md`.

## Build and test

```bash
# Native library (git + Python 3 + bazelisk + clang); labels: macos-arm64 macos-x86_64 linux-x86_64 linux-aarch64 windows-x64 windows-arm64
# Clones pymecari at the pinned commit into build/pymecari/ and runs its scripts/build_native.py.
bash scripts/build_native.sh macos-arm64                  # -> build/native/macos-arm64/
# 12 exports + dependencies, then scripts/compat/smoke.py (ctypes) with a real model
bash scripts/smoke_native.sh build/native/macos-arm64 build/models/mecari_prons_pitch.bin.xz
bash scripts/install_native.sh macos-arm64 build/native/macos-arm64   # -> Runtime/Plugins/macOS/

# .NET tests of UMecari.Core
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj
UMECARI_NATIVE_LIB=$PWD/build/native/macos-arm64/libmecari_capi.dylib \
  dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj   # against the real library

# Golden data (real native library only)
python3 -I scripts/compat/make_golden.py --lib build/native/macos-arm64/libmecari_capi.dylib \
  --models-dir build/models --out tests/golden
```

- Unity: Test Runner, EditMode and PlayMode (`UMecari.Tests.Editor`, `UMecari.Tests.Runtime`).
- Env vars: `UMECARI_NATIVE_LIB` (library path for plain .NET), `UMECARI_CACHE_DIR` (model cache),
  `UMECARI_OFFLINE=1` (never download), `UMECARI_BUILD_CLI=1` / `UMECARI_BAZEL_DISK_CACHE` /
  `PYTHON` / `BAZEL` (native build).
- The official CLI does not build on macOS (gloop fibers); CLI comparisons run on Linux CI.

## Rules

### Never commit

- Models: `*.bin.xz`, `mecari_*.bin`.
- Secrets and Unity license files: `.env*`, `*.ulf`, `*.alf`, credentials.
- Unity generated folders: `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `obj/`.
- Build outputs: `build/`, `bazel-*`, native binaries under `Runtime/Plugins/` on main/develop
  (only CI adds them on release tags / the `upm` branch; see `docs/DISTRIBUTION.md`). One exception so far: the
  `upm` branch / `upm/v0.1.0-preview.1` tag were pushed by hand from the CI artifact `upm-package` of release
  run 49543431506 (byte-identical to the release `.tgz`), with the maintainers' consent.
- Do not `git commit` or `git push` unless the user asks. Never force-push or rewrite history.

### Other repositories are read-only

- Do **not** modify pymecari, uPiper / piper-plus or google/mecari, and do not push to them or
  open issues / PRs there. External checkouts are references only. If a change is needed
  upstream, write the proposal and hand it to the user.
- Native changes (C ABI, engine wrapper, Bazel flags, portability patches) belong in pymecari. Do not
  vendor or copy pymecari or google/mecari sources into this repository; propose the change
  upstream and hand it to the user.
- Exception (staging only): platform-port patches that pymecari does not carry yet may live in
  `native/mobile/patches/` and `native/webgl/patches/`, applied on top of the pinned pymecari
  workspace. Every such patch must be listed in `docs/design/UPSTREAM_PROPOSALS.md` and removed
  once pymecari ships an equivalent. Never patch the C ABI or engine behaviour this way.
- The only C sources allowed here are test / benchmark harnesses that call the public C ABI
  (`native/mobile/capi_smoke.c`, `native/webgl/test/*.c`, `benchmarks/native/bench_capi.c`).
- Bump `native/upstream/PYMECARI` only deliberately, as its own change: one commit that updates the
  pin (and the google/mecari commit it pins), followed by rebuild, smoke test and golden data
  regenerated from the real library. Never move it as a side effect.

### MockBackend is not inference

- `MockBackend` returns deterministic **fake** kana (`IsRealInference == false`). Use it only in
  tests of the API surface.
- Never use it to produce golden data, documentation examples, screenshots or benchmark numbers.
- Never select it implicitly. `MecariBackends.Default` must stay Override → Registered (real
  inference only) → Native.

### C# code

- C# 9 only. `#nullable enable` at the top of every file in `Runtime/Core`.
- `UMecari.Core` must not reference `UnityEngine` / `UnityEditor`.
- IL2CPP / AOT safe: no `System.Text.Json`, no `dynamic`, no `Reflection.Emit`, no reflection-heavy
  serialization. Keep `link.xml` in mind when adding types reached only from native or Unity callbacks.
- P/Invoke signatures stay blittable (UTF-8 bytes + explicit length, `UIntPtr` for `size_t`).
- Release every buffer returned by the native library with `mecari_free`, on success and error.
  **Exception:** `mecari_build_info` returns a static string — never free it.
- Native engines are owned by `MecariEngineSafeHandle`; `Dispose` must wait for in-flight calls.
  Unity calls `MecariRuntime.ShutdownAll()` before domain reload, on exiting play mode and on quit.
- No network or file I/O in static constructors or at type initialization.

### Semantics to keep right

- `AccentType == 0` means **heiban** (flat). `AccentType == null` means **no accent information**
  (model without pitch accent). Never treat null as 0.
- Mecari predicts **lexical** pitch accent (Tokyo-dialect rules), not an acoustic F0 contour.
- Mecari does not predict part-of-speech or lemma; do not add such fields.
- `readings` models = furigana-style (東京 = とうきょう, は = は); `prons` models = TTS-style
  (東京 = とーきょー, は = わ).
- Token offsets: `Start`/`End` are UTF-16 indices into the original text; `Utf8Start`/`Utf8End`
  are the native UTF-8 byte offsets.

### Native status (do not paper over it)

- The earlier uMecari C++ PoC is gone. Results measured with it (platform checks, golden data,
  sizes) are **not** current facts about the pymecari-built library; do not cite them as such.
- With pymecari's implementation, `mecari_engine_analyze_corpus` is implemented (CLI-compatible
  `mcorpus` / `ltsv` output) and `semiotic_type` is reported when upstream provides it, otherwise
  `null`.
- Current pin: pymecari `b481dc9` (google/mecari `8c688b8`, C ABI header unchanged). Re-run on it locally
  (2026-12-15, macOS 26.2, Apple M4 Max): macOS arm64 / x86_64 (Rosetta) / universal builds, output
  byte-identical to `tests/golden` (4 models × 391) and mcorpus output to pymecari's `tests/data/golden`;
  .NET tests (2141 total, 2139 passed, 2 skipped, 0 failed); pymecari parity data; WebGL em3 (3.1.38) archive +
  node smoke; Unity 6000.0.87f1 and 6000.3.19f1 Editor with real models (EditMode 4/4, PlayMode 34/34 incl.
  NativeBackendTests 4/4, 0 skipped).
- Verified on GitHub Actions on `b481dc9` (GitHub-hosted runners, 2026-12-15, commit `ff728ea`): Native Build
  (run 49530652185) built + verified every label — exactly the 12 exports (strict; Linux exports nothing else),
  dependency check, real-model ctypes smoke and `check_golden.py` 391/391 — Linux x86_64 / aarch64
  (manylinux_2_28, GLIBC ≤ 2.27), Windows x64 (clang-cl 22.1.3, static CRT), macOS arm64 / x86_64 and universal;
  Windows arm64 (opt-in) in run 49529555942 (commit `6502d36`, golden 359/359, the corpus size then). .NET Tests
  (run 49530651869) incl. the native-backed job on the CI-built linux-x86_64 library; Compatibility (run
  49530652146: library vs official CLI on Linux x86_64, 391-sentence corpus, 4 models, 411/411, 0 differences);
  Native Mobile (run 49530804362: Android arm64-v8a static ELF / 16 KB checks, iOS Simulator `capi_smoke` with a
  real model); Native WebGL (run 49530809245: em 3.1.38 + 4.0.19 archives, node smoke); Unity Compile (run
  49530651853).
- Release `v0.1.0-preview.1` (tag on main `5e64ed4`): Release workflow run 49543431506 succeeded and created the
  draft (install-test skipped: no Unity license secret); after the manual checks below it was **published as a
  GitHub pre-release** on 2026-12-16 with the artifacts of that run unchanged
  (https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1). The `upm` branch (`34ec9e7`) and tag
  `upm/v0.1.0-preview.1` hold that run's staged package (190 files, identical to the `.tgz` content), pushed by hand
  instead of re-running the workflow (a re-run rebuilds everything and replaces the release assets). Players re-run
  locally on `b481dc9` (2026-12-16, macOS 26.2, Apple M4 Max) with the release's native artifacts (checked against its SHA256SUMS,
  `0.1.dev1+gb481dc9`; WebGL: the local em3 archive, sha256 matching its build_info): macOS Mono player on
  6000.0.87f1 and 6000.3.19f1 (arm64 and x86_64 under Rosetta); IL2CPP in the iOS Simulator (iPhone 17 Pro,
  iOS 26.0, Xcode 26.0.1) and on an arm64 Android emulator (API 36, 4 KB pages), both 6000.3.19f1; WebGL on
  6000.0.87f1 and 6000.3.19f1 in headless Chrome 159 (local server, backend `webgl`). All `isRealInference`
  true, 今日はいい天気ですね。 → きょーわいーてんきですね, accent phrases 今日は (1, HLL), いい (1, HL),
  天気ですね (1, HLLLLL). The release `.tgz` installed into fresh projects on 6000.0.87f1 and 6000.3.19f1, and the
  Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` into a fresh 6000.0.87f1 project: EditMode
  4/4, PlayMode 34/34, 0 skipped, NativeBackendTests 4/4, 0 `error CS` (the Git URL install got the same macOS dylib,
  sha256 `649a7a51…`).
- Develop after the release (`a6f81e1`, 2026-12-16, same machine, release native libraries, embedded package):
  Unity 6000.3.19f1 and 6000.5.11f1 (first 6000.5 run: 0 `error CS`, 0 API Updater changes) Editor EditMode 11/11
  (incl. `MecariWebGLPluginSelectorTests` 7/7), PlayMode 34/34; macOS IL2CPP players on both and Mono on 6000.5.11f1
  (arm64 + x86_64 Rosetta); WebGL with both archives installed: 6000.3.19f1 linked only em3, 6000.5.11f1
  (Emscripten 4.0.20-git) only em4, *WebAssembly 2023* on and off, headless Chromium 160. Windows x64 Mono and
  Linux x86_64 Mono / IL2CPP players (6000.3.19f1, built on macOS) ran on GitHub-hosted runners via `player-run.yml`
  (run 49732709768; Linux under `xvfb-run` — without an X display they crash at startup). Formal .NET benchmark on
  `b481dc9` (391 sentences, load ≈ 4): `benchmarks/results/*-20261216.*`; Unity player corpus numbers are indicative.
- Not re-run on `b481dc9` (say which pin a result is from): the em4 node 16/16 comparison (`09bec65`); local
  Android / iOS rebuilds (earlier pins; CI and the release build them on `b481dc9`). Older: Linux aarch64 library +
  official CLI in a manylinux_2_28 Docker container (pin `e574794`, CLI comparison 379/379 on 4 models).
- Windows (history): the `09bec65` Windows DLLs (clang-cl, right-to-left argument evaluation) decoded secondary
  dictionary entries from the wrong offset (subako_nlp `EntryDecoder` evaluation order): run 49521927549
  (windows-x64 golden comparison) had prons_pitch 354/359 identical (e.g. 今朝の気温は-5度まで下がった。
  → のごど instead of まいなすごど). pymecari `b481dc9` fixes it (its `patches/0005`): windows-x64 391/391,
  windows-arm64 359/359. Linux / macOS / Android / iOS / WebGL were not affected.
- Every Native Build verify job (and macos-universal) runs `scripts/compat/check_golden.py`: the analysis
  JSON must be byte-identical to `tests/golden/prons_pitch.jsonl`. Regenerate `tests/golden/` (real
  library) whenever the corpus or the pin changes output.
- Release `v0.1.0-preview.2` (tag on main `7d20004`, release run 49734193340, first release with the em3 + em4
  WebGL archives in the package): checked by hand from the draft's assets (2026-12-16, macOS 26.2, M4 Max) — the
  `.tgz` in fresh projects on 6000.0.87f1 / 6000.3.19f1 / 6000.5.11f1 (EditMode 11/11, PlayMode 34/34, 0 skipped,
  NativeBackendTests 4/4), WebGL built from the `.tgz` (only em3 linked on 6000.0 / 6000.3, only em4 on 6000.5,
  headless Chromium 160) — then published as a pre-release; `upm-publish.yml` (run 49748709586) created `upm`
  `7879f2b` / tag `upm/v0.1.0-preview.2`, identical to the `.tgz`, and the Git URL install was checked on the same three
  editors (same test results, lock `"source": "git"`).
- Not verified yet: Unity Editor on Linux, Linux aarch64 / Windows arm64
  players, physical devices, other browsers, Unity 6000.4 / 6000.6+, and the Unity Editor workflows on GitHub
  (manual-only; no Unity license secret configured, by the maintainer's decision). The full list lives
  in the docs' status tables.
- `tests/golden/` is generated from the pymecari-built library (never with `MockBackend`).
- WebGL: `native/webgl/build_webgl.sh` builds a wasm static archive (upstream emsdk 3.1.38 for Unity
  6000.0–6000.3 — 6000.0.87f1 and 6000.3.19f1 bundle Emscripten 3.1.39-git, not "3.1.38-unity";
  4.0.19 for 6000.5+) and
  `MecariWebGLBackend` uses it. Unity WebGL build + headless Chrome / Chromium is ✅ on 6000.0.87f1 / 6000.3.19f1
  (em3) and 6000.5.11f1 (em4, bundles Emscripten 4.0.20-git) with the model from StreamingAssets; model download on
  WebGL, other browsers, devices, 6000.4 / 6000.6+ and a build from an installed package are 🚧. Core async APIs run inline on WebGL (`MecariTaskRunner`); never add a bare `Task.Run` to Core, and
  Unity-glue awaits use `ConfigureAwait(MecariMainThread.ContinueOnCapturedContext)` (the ThreadPool
  never runs on WebGL).
- uMecari deliberately deviates from pymecari's conversion only where documented in docs/PHONEMES.md
  (unknown accent → null, extra kana); everything else must stay identical to pymecari
  (tests/dotnet/UMecari.Core.Tests/Parity, regenerated by scripts/compat/make_parity_expected.py).

### Windows host procedure (original scope from 2026-12-16)

Update 2026-12-26. Check [desktop acceptance](docs/AUTHORING_ACCEPTANCE.md)
for the current development build. On Windows, 6000.0.87f1 requires extended LTS
access. Exit code 198 at startup leaves the exact patch untested. Report the full
version when using an available 6000.0 patch. Keep machine licensing unchanged.

Update 2026-12-25. Windows x64 6000.3.19f1 Editor and both player backends ran with the preview DLL. See [VALIDATION](docs/VALIDATION.md) for the distinct consumer, development and experimental runs. Repeat for any candidate and remaining Unity versions.

The original checks used macOS and GitHub-hosted runners. Repeat the following on a Windows machine (Unity does not
build Windows IL2CPP players on macOS, and GitHub has no Unity license secret). The Unity license on that machine is
the maintainer's own Unity Hub sign-in; never commit `*.ulf` / `*.alf` or any credential.

Prerequisites: Unity Hub with 6000.0.87f1 / 6000.3.19f1 / 6000.5.11f1 (whichever are installed) and the
**Windows Build Support (IL2CPP)** module, Visual Studio 2022 with **Desktop development with C++**, Git (Git Bash
for the `scripts/*.sh`), Python 3, `gh`.

1. **Unity Editor on Windows** — for each installed editor: a fresh project, install the Git URL
   `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2`, run EditMode and PlayMode from the command line
   (`Unity.exe -batchmode -projectPath <p> -runTests -testPlatform EditMode|PlayMode -testResults <xml>`), with the
   models in `UMECARI_CACHE_DIR` for the real-inference tests. Expected (as on macOS): EditMode 11/11, PlayMode 34/34,
   0 skipped, NativeBackendTests 4/4, 0 `error CS`. A `-createProject` project has **no**
   `com.unity.test-framework`: add `"com.unity.test-framework": "1.4.6"` to its `Packages/manifest.json`, or the
   package tests do not compile (CS0246). Procedure and model download: `docs/RELEASE_CHECKLIST.md` §1, §2, §7.
2. **Windows x64 IL2CPP player** — in this repository's project (6000.3.19f1 first), install the release's
   `umecari-native-windows-x64-v0.1.0-preview.2.zip` (check it against the release `SHA256SUMS`) with
   `bash scripts/install_native.sh windows-x64 <dir>`, then build with
   `-buildTarget Win64 -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend IL2CPP` as in
   `docs/PLAYER_CHECKS.md` §1, and run `uMecariDemo.exe -batchmode -nographics -logFile <log> -umecariSmoke
   -umecariModel <mecari_prons_pitch.bin.xz> -umecariOut smoke.json`. Pass: `ok` and `isRealInference` true, backend
   `native`, scripting backend IL2CPP, 今日はいい天気ですね。 → きょーわいーてんきですね.
3. **Windows x64 Mono player on a real Windows desktop** (so far only on the `windows-2022` runner, run 49732709768):
   same as 2 with `-umecariBackend Mono2x`.
4. If the PC is arm64: try a Windows arm64 player (not checked anywhere yet).

Record each result with OS, CPU, Unity version and backend in `docs/STATUS.md`, `docs/PLAYER_CHECKS.md`,
`docs/ROADMAP.md` and the native-status list above (remove the item from "Not verified yet" only when it passed),
then open a PR from a work branch into `develop`. Do not commit the DLLs installed into
`Runtime/Plugins/`. Remove this section once the work is done.

### Verification-status discipline

- Never claim that a platform, IL2CPP, WebGL, a sample or a result works unless it was actually
  run, and say where (OS, arch, Unity version, backend).
- In docs use the legend ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned, and leave
  `<!-- TODO(verify): ... -->` where a measured result is still missing.
- Performance, memory and size numbers are measured values only, with the environment next to them.
- Report test results honestly. If tests fail or were skipped, say so and include the output.
- When unsure about native or upstream behaviour, read the source at the pinned commits
  (pymecari per `native/upstream/PYMECARI`; google/mecari `8c688b865ea15adec1c7d8a7454d5dee6aa8ea95`)
  instead of guessing.
- Never write anything that suggests uMecari is an official Google product; keep the upstream
  attribution (Mecari, Copyright Google LLC, Apache License 2.0).
