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
  upstream/PYMECARI    pinned pymecari commit (09bec65a...) + the google/mecari commit it pins (8c688b8...)
  include/mecari_capi/mecari_capi.h   C ABI v1 (copy of pymecari's header at the pinned commit)
  capi/exported_symbols.txt           the 12 ABI v1 functions (smoke check)
  mobile/              Android / iOS build helpers
  unity-meta/          PluginImporter .meta templates for Runtime/Plugins
scripts/               build_native.sh (runs pymecari's scripts/build_native.py), smoke_native.sh,
                       install_native.sh, compat/*.py (smoke.py, make_golden.py, compare.py)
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
  (only CI adds them on release tags / the `upm` branch; see `docs/DISTRIBUTION.md`).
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
- Verified locally on 2026-12-15 (macOS 26.2, Apple M4 Max) with the pymecari-built library:
  macOS arm64 / x86_64 (Rosetta) smoke and universal dylib; Linux aarch64 library + official CLI in a
  manylinux_2_28 Docker container (CLI comparison: pron / accent / boundaries 379/379 on 4 models);
  .NET tests; Unity 6000.3.19f1 Editor EditMode + PlayMode; Unity 6000.0.87f1 Editor EditMode +
  PlayMode; macOS Mono player smoke (6000.3.19f1, and 6000.0.87f1 on arm64 + Rosetta); IL2CPP players in
  the iOS Simulator and on an arm64 Android emulator (6000.3.19f1); WebGL static archive in node; Unity
  WebGL builds on 6000.0.87f1 and 6000.3.19f1 run with real inference in headless Chrome 159 (local
  server).
- Verified on GitHub Actions (GitHub-hosted runners, pin 09bec65, 2026-12-15): Native Build (run
  49497090980) built + verified (12 exports, dependency check, real-model ctypes smoke) Linux x86_64 /
  aarch64 (manylinux_2_28, GLIBC ≤ 2.27), Windows x64 (clang-cl, static CRT) and macOS x86_64; macOS
  arm64 + universal in run 49480536974; Windows arm64 (opt-in) in run 49480540593. .NET Tests (run
  49497091090) incl. the native-backed job on the CI-built linux-x86_64 library; Unity Compile
  (license-free, run 49497091001); Native WebGL (run 49494350269); Compatibility (run 49474627027: CLI comparison
  379/379 on 4 models, Linux x86_64) and Native Mobile (run 49474627087). The Linux libraries also export
  `__start_pb_defaults` / `__stop_pb_defaults` (tolerated with a warning; fix accepted in pymecari,
  pending a pin bump).
- Not verified yet: any Unity Editor or player on Windows / Linux (only the native library, ctypes smoke
  and .NET tests ran there), desktop IL2CPP players, physical devices, other browsers, Unity 6000.5
  (em4) WebGL, and the Unity Editor workflows on GitHub
  (manual-only; no Unity license secret configured, by the maintainer's decision). The full list lives
  in the docs' status tables.
- `tests/golden/` is generated from the pymecari-built library (never with `MockBackend`).
- WebGL: `native/webgl/build_webgl.sh` builds a wasm static archive (upstream emsdk 3.1.38 for Unity
  6000.0–6000.3 — 6000.0.87f1 and 6000.3.19f1 bundle Emscripten 3.1.39-git, not "3.1.38-unity";
  4.0.19 for 6000.5+) and
  `MecariWebGLBackend` uses it. Unity WebGL build + headless Chrome is ✅ on 6000.0.87f1 / 6000.3.19f1
  with the model from StreamingAssets; model download on WebGL, other browsers, devices and 6000.5 are
  🚧. Core async APIs run inline on WebGL (`MecariTaskRunner`); never add a bare `Task.Run` to Core, and
  Unity-glue awaits use `ConfigureAwait(MecariMainThread.ContinueOnCapturedContext)` (the ThreadPool
  never runs on WebGL).
- uMecari deliberately deviates from pymecari's conversion only where documented in docs/PHONEMES.md
  (unknown accent → null, extra kana); everything else must stay identical to pymecari
  (tests/dotnet/UMecari.Core.Tests/Parity, regenerated by scripts/compat/make_parity_expected.py).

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
