# Contributing to uMecari

Thank you for your interest in uMecari, an **unofficial, community-maintained** Unity SDK for
[Google Mecari](https://github.com/google/mecari). It is **not** a Google product and is not affiliated
with or endorsed by Google or the Mecari authors; please keep that in mind in issues and docs.

Maintainers: ayutaz, yousan.

- [Reporting issues](#reporting-issues)
- [Development setup](#development-setup)
- [Building and testing](#building-and-testing)
- [Pull requests](#pull-requests)
- [Rules](#rules)
- [License](#license) · [Code of conduct](#code-of-conduct)

## Reporting issues

| Problem | Where |
|---|---|
| Installation, the C# API, model download / cache, Editor windows, crashes in the C# binding, the native build scripts or the Unity plugin setup | [uMecari issues](https://github.com/ayutaz/uMecari/issues) |
| A wrong reading / pronunciation / accent that the **official** Mecari CLI or web demo also produces | Upstream: [google/mecari](https://github.com/google/mecari). uMecari runs the official core without changing the inference, so it cannot fix model output. |
| The native layer itself: C ABI, engine wrapper, Bazel build flags, portability patches | [ayutaz/pymecari](https://github.com/ayutaz/pymecari). uMecari builds its native library from pymecari's sources. |
| A security problem | Do **not** open a public issue. See [SECURITY.md](SECURITY.md). |

If you are not sure, open a uMecari issue and we will help route it. Please include:

- uMecari version (package version or git commit).
- Unity version (for example `6000.0.xxf1`) and scripting backend (Mono / IL2CPP).
- Platform and architecture (for example macOS arm64 Editor, Windows x64 player, Android arm64).
- Backend name (`analyzer.Backend.Name`, e.g. `native`).
- The native `build_info` JSON: **Tools > uMecari > Native Status** in the Editor, or
  `MecariBackends.Default.BuildInfoJson` in code.
- Model name (for example `prons_pitch`) and whether it was downloaded or loaded from your own file / bytes.
- The input text, what you got and what you expected. For a wrong reading, check first whether the
  official Mecari web demo / CLI gives the same result.
- The full exception (type, message, stack trace) and relevant Console / player log lines.

## Development setup

| Area | You need |
|---|---|
| Unity package (`Packages/com.ayutaz.umecari`) | Unity **6000.0** or later |
| .NET tests (`tests/dotnet`) | .NET **8** SDK |
| Native library (built from pymecari's sources by `scripts/build_native.sh`) | git, Python 3, bazelisk (Bazel 9.x) and clang; see [docs/BUILDING.md](docs/BUILDING.md) |
| Smoke test / golden data / compatibility scripts (`scripts/compat`) | Python 3 (standard library only) |

If you only change C# code, point `UMECARI_NATIVE_LIB` at an existing native library (for example a
CI artifact) instead of building one.

```
Packages/com.ayutaz.umecari/      UPM package (com.ayutaz.umecari)
  Runtime/Core/                   UMecari.Core: engine-agnostic C# (no UnityEngine; also compiled by tests/dotnet)
  Runtime/Unity/                  UMecari.Runtime: Unity glue (UnityWebRequest, StreamingAssets, lifecycle)
  Runtime/Plugins/<platform>/     native binaries (only in release packages, see docs/DISTRIBUTION.md)
  Editor/                         UMecari.Editor: Tools > uMecari windows
  Tests/{Editor,Runtime}/         Unity Test Framework tests
  Samples~/                       samples importable from the Package Manager
native/
  upstream/PYMECARI               pinned pymecari commit (native sources) + the google/mecari commit pymecari pins
  include/mecari_capi/            C ABI header (copy of pymecari's header at the pinned commit, ABI v1)
  capi/exported_symbols.txt       the 12 ABI v1 functions (checked by scripts/smoke_native.sh)
  mobile/                         Android / iOS build helpers
  webgl/                          WebGL (wasm archive) build helpers
  unity-meta/                     PluginImporter .meta templates for Runtime/Plugins
scripts/                          build_native.sh (runs pymecari's build), smoke_native.sh, install_native.sh,
                                  compat/ (ctypes smoke test, golden data, CLI comparison)
tests/
  dotnet/                         NUnit tests of UMecari.Core (net8.0, LangVersion 9)
  golden/                         corpus + JSON lines produced by the real native library
docs/                             documentation (index: docs/README.md; docs/design/ = internal contracts)
.github/workflows/                CI
```

## Building and testing

Run what your change touches:

```bash
# .NET tests of UMecari.Core (parser, offsets, model manager, API with MockBackend)
dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj

# The same against the real native library
UMECARI_NATIVE_LIB=$PWD/build/native/macos-arm64/libmecari_capi.dylib \
  dotnet test tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj

# Native library: build from the pinned pymecari sources, then ABI smoke test with a real model
# (exports + dependencies, then scripts/compat/smoke.py via ctypes)
bash scripts/build_native.sh macos-arm64
bash scripts/smoke_native.sh build/native/macos-arm64 build/models/mecari_prons_pitch.bin.xz
```

- **Unity:** open the project and run **Window > General > Test Runner**, both **EditMode** and
  **PlayMode**. Native tests need a library installed into `Runtime/Plugins/<platform>/`
  (`bash scripts/install_native.sh <label> build/native/<label>`).
- **Golden data** (`tests/golden/*.jsonl`) is regenerated **only from the real native library** with
  `scripts/compat/make_golden.py` (see [tests/golden/README.md](tests/golden/README.md)). Commit
  regenerated files together with the reason (pymecari pin change, ABI change, ...). The current files
  were generated with the pymecari-built library on macOS arm64 at pin `b481dc9` (4 models × 391
  sentences, corpus synced with pymecari; the first 359 records are unchanged from the previous pin
  `09bec65`). CI's Native Build verify jobs compare each built library with
  `tests/golden/prons_pitch.jsonl` (`scripts/compat/check_golden.py`).
- Tests must not download models unless they are clearly marked as needing the network and a model.

<!-- TODO(verify): Unity test categories / filters for tests that need the native library and a model, and how they are skipped when absent. -->

## Pull requests

- Branch from **`develop`** and open pull requests against **`develop`**. `main` receives releases.
- Use [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:`, `ci:`,
  `chore:`, `test:`, `refactor:`), optionally with a scope such as `feat(native):`.
- Keep one topic per pull request. Describe what you tested and on which platform.
- Add an entry to the `Unreleased` section of [CHANGELOG.md](CHANGELOG.md) for user-visible changes.
- CI must be green. The checks that run on pushes and pull requests need no Unity license (.NET tests,
  Unity Compile, native builds). The Unity Editor workflows (tests, player builds) are manual-only and
  need a Unity license secret, which is not configured; maintainers run the Unity checks locally (see
  [docs/CI_SETUP.md](docs/CI_SETUP.md) and [docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md)).

## Rules

### Never commit

- **Models**: `*.bin.xz`, `mecari_*.bin`. uMecari downloads them from the official release, or the
  user ships them.
- **Native build outputs** on `main` / `develop`: `build/`, `bazel-*`, and binaries under
  `Packages/com.ayutaz.umecari/Runtime/Plugins/`. Binaries reach users only through the release
  packages (the `upm` branch and the GitHub Release `.tgz`); see [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md).
- **Unity license files and secrets**: `*.ulf`, `*.alf`, `.env`, credentials of any kind.
- **Unity generated folders**: `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `obj/`.

### Native code and other repositories

uMecari has **no C/C++ code of its own** and does not re-implement inference. `scripts/build_native.sh`
clones [ayutaz/pymecari](https://github.com/ayutaz/pymecari) at the commit pinned in
`native/upstream/PYMECARI`, checks that pymecari's `third_party/mecari` submodule is at the pinned
google/mecari commit, and runs pymecari's `scripts/build_native.py`. The result is the same library and
ABI as pymecari's Python wheels.

- **Other repositories are read-only.** uMecari never pushes to, or opens pull requests against,
  pymecari or google/mecari on anyone's behalf. Do not vendor or copy their sources into this repository.
- **Native changes go to pymecari first.** C ABI, engine wrapper, Bazel flags and portability patches
  are changed and reviewed in pymecari.
- **Staged platform patches are the only exception.** A port that pymecari does not support yet may be
  staged as a patch file that the mobile / WebGL build applies on top of the pinned pymecari workspace
  (today only the clang < 18 fix for WebGL in `native/webgl/patches/`; `native/mobile/patches/` is empty
  since pymecari `b481dc9` carries the Android Bionic gloop fix). Every staged patch needs an entry in
  [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md) (target, reason, where it was
  verified), is handed to the pymecari maintainers as a proposal, and is deleted once pymecari ships an
  equivalent.
- **Bump the pin deliberately**, as its own change: update `native/upstream/PYMECARI` (pymecari commit
  and the google/mecari commit it pins), rebuild, run the smoke test, regenerate the golden data from
  the real library, re-apply (rebase) the staged patches, and attach the compatibility results. The
  current pin is pymecari `b481dc9` (google/mecari `8c688b8`); see [docs/BUILDING.md](docs/BUILDING.md).
- Exported symbols are limited to the 12 ABI v1 functions (`native/capi/exported_symbols.txt`).
  `scripts/smoke_native.sh` fails on missing or extra exports, then runs `scripts/compat/smoke.py`
  (ctypes) against a real model.

**Changing the C ABI.** `native/include/mecari_capi/mecari_capi.h` is a **copy** of pymecari's header
(`native/include/pymecari/mecari_capi.h`) and must match the pinned pymecari commit; both bindings share
one ABI and one binary.

1. Propose and land the change in pymecari first.
2. Any incompatible change to the header or to the analysis JSON schema bumps `MECARI_CAPI_ABI_VERSION`.
3. Bump `native/upstream/PYMECARI`, and update the header copy, `NativeMethods.ExpectedAbiVersion`, the
   JSON parser and `docs/design/CONTRACT.md` in the same change.

### C# code

- **C# 9.** Unity 6000.0 compiles C# 9; the .NET test project pins `LangVersion` 9.0.
- **`#nullable enable`** at the top of every file in `Runtime/Core`. Nullable warnings are errors in
  `tests/dotnet`.
- **`UMecari.Core` has `noEngineReferences: true`.** No `UnityEngine` / `UnityEditor` there; put
  Unity-specific code in `Runtime/Unity` or `Editor`.
- **IL2CPP / AOT safe.** No `System.Text.Json`, no `dynamic`, no `Reflection.Emit`, no reflection-heavy
  serialization. JSON is parsed by the small reader in `Runtime/Core/Json`.
- **P/Invoke is blittable.** Text crosses the boundary as UTF-8 bytes with an explicit length; do not
  rely on marshaller string conversion.
- **Every buffer returned by the native library is released with `mecari_free`**, on success and on
  error. The only exception is `mecari_build_info`, which returns a static string that must not be freed.
- **Namespaces and shared names follow [docs/design/CONTRACT.md](docs/design/CONTRACT.md)** (`UMecari`,
  `UMecari.Backend`, `UMecari.Interop`, `UMecari.Phonemes`, `UMecari.Unity`, `UMecari.Editor`). Change a
  shared name only together with every user of it, and update the contract in the same change.
- **`MockBackend` is for tests only.** It is not real inference (`IsRealInference == false`). Never
  select it implicitly, and never use it to produce golden data, documentation examples or benchmark numbers.
- No network or file I/O in static constructors / type initialization. Models are fetched only when the
  user calls `CreateAsync`, `EnsureModelAsync` or `DownloadAsync`.

### Documentation and verification status

- English docs are the reference; `*_ja.md` files are Japanese versions.
- Use the legend ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned. Never mark a platform,
  IL2CPP, WebGL or a performance number as working or measured unless it was actually run. Leave
  `<!-- TODO(verify): ... -->` where a result is still missing.
- Numbers (speed, memory, size) are measured values only, with the environment (OS, CPU, Unity version,
  backend) next to them.
- Do not write anything that suggests uMecari is an official Google product. Keep the upstream
  attribution (Mecari, Copyright Google LLC, Apache License 2.0).

## License

uMecari is licensed under the [Apache License 2.0](LICENSE). By submitting a contribution you agree that
it is licensed under the same license (inbound = outbound, Apache-2.0 section 5). No CLA or DCO sign-off
is required. Contributions to upstream google/mecari follow upstream's own rules (Google CLA).

## Code of conduct

Be respectful and constructive. Assume good faith, keep discussions technical, and do not harass anyone.
Maintainers may remove comments or block participants who do not follow this.
