# CI setup

This page describes the GitHub Actions workflows under `.github/workflows/`, the secrets
they need, and how to run them from the `gh` CLI.

## Workflows

| Workflow | File | Triggers | Runs on PRs | Needs Unity license |
|---|---|---|---|---|
| Native Build | `native-build.yml` | push/PR (native, scripts), manual, `workflow_call` | linux-x86_64, macos-arm64, windows-x64 | no |
| Native Mobile | `native-mobile.yml` | push (native) to main/develop, manual, `workflow_call` (used by Release) | no | no |
| Native WebGL | `native-webgl.yml` | push/PR (`native/webgl`, pin), manual, `workflow_call` | wasm32 archives (Emscripten 3.1.38, 4.0.19) + node smoke | no |
| .NET Tests | `dotnet-tests.yml` | push/PR (Core, tests, native), manual | Ubuntu + native-backed tests on Linux | no |
| Unity Tests | `unity-tests.yml` | push/PR, manual | EditMode + PlayMode on 6000.0 LTS | yes |
| Unity Build | `unity-build.yml` | push/PR, manual | StandaloneLinux64 + headless run | yes |
| Unity IL2CPP | `unity-il2cpp.yml` | push/PR (Unity, native), manual | Linux IL2CPP + headless run | yes |
| Compatibility | `compatibility.yml` | push/PR (native, scripts, golden), weekly (Mon 04:17 UTC), manual | yes (one job, see below) | no |
| WebGL | `webgl.yml` | push/PR (Unity, `native/webgl`, pin), manual | `native-webgl.yml` (em 3.1.38) → `install_webgl.sh` → model in StreamingAssets → build → Playwright smoke that fails unless `backend` is `webgl` and `isRealInference` is true (no deploy) | yes |
| Benchmark | `benchmark.yml` | weekly (Mon 03:17 UTC), manual | no | no |
| Release | `release.yml` | tag `v*.*.*`, manual | no | optional (install test; skipped without it) |
| Unity License Check | `unity-license-check.yml` | `workflow_call` only | (used by the Unity workflows) | - |

On `main` and manual runs the matrices widen: .NET tests run on Ubuntu, Windows and
macOS; Unity tests add the latest 6000.3; Unity Build builds Windows, macOS, Android,
WebGL and iOS too; IL2CPP adds Windows and macOS; Native Build covers every label except
`windows-arm64` (`windows-11-arm` runner), which is opt-in and must be requested by name
(`-f platforms=windows-arm64`).

The native library comes from pymecari at the commit pinned in `native/upstream/PYMECARI`
(currently `09bec65`). Native Build, Native Mobile and Native WebGL run on a change to the pin
because it lives under `native/`.

### Current state (2026-12-15)

| Workflow | State on GitHub Actions |
|---|---|
| .NET Tests | ✅ `Test (ubuntu-24.04)` and `dotnet format` succeeded once (commit `4ea2797`). <!-- TODO(verify): run URL; a run on the current develop head --> |
| Native Build | 🚧 not yet completed (runner queue saturated; Windows needed the pymecari pin bump to `09bec65`). <!-- TODO(verify): run URL per label --> |
| Compatibility | 🚧 not yet completed on GitHub. The same comparison was run locally on Linux aarch64 (manylinux_2_28 Docker container on a Mac): all 4 models, 379 compared, 14 skipped by design (newline/empty), pron / accent nucleus / phrase boundary / normalized text 379/379, tokenization 379/379 with 2 tolerated merges. <!-- TODO(verify): run URL --> |
| Native Mobile | 🚧 not yet completed on GitHub. <!-- TODO(verify): run URL --> |
| Native WebGL, Benchmark | ⏳ no completed run yet. <!-- TODO(verify): run URL --> |
| Unity Tests, Unity Build, Unity IL2CPP, WebGL | ❌ fail **on purpose** until the Unity license secrets below are configured by the maintainers (not configured yet). |
| Release | ⏳ never run; nothing has been published (no release, no `v*` tag, no `upm` branch). See [DISTRIBUTION.md](DISTRIBUTION.md). |

The rest of this page describes what the workflows are designed to do, not measured results.
Unity tests and players were run locally, not on CI (Unity 6000.3.19f1 and 6000.0.87f1 on macOS arm64,
including WebGL players in a local headless Chrome; see [ROADMAP.md](ROADMAP.md) and [WEBGL.md](WEBGL.md)).
No Unity workflow has run on GitHub with the CI Unity versions `6000.0.87f1` / `6000.3.30f1` yet.

### What "ran" means

The Unity Build and IL2CPP workflows write a table to the run summary that keeps
**built** and **ran** apart:

- StandaloneLinux64 (Mono and IL2CPP) is built **and executed** headless
  (`-batchmode -nographics`); the player analyzes `今日は良い天気ですね。` with the real
  `prons_pitch` model and CI asserts the result file.
- StandaloneWindows64, StandaloneOSX, Android and WebGL (in `unity-build.yml`) are
  **build only**. iOS is an **Xcode project export only** (not compiled, not run).
- WebGL is executed in headless Chromium by `webgl.yml` (Playwright).

## Secrets

Set these under **Settings > Secrets and variables > Actions** (repository secrets):

| Secret | Required | Content |
|---|---|---|
| `UNITY_EMAIL` | yes | Unity ID e-mail address |
| `UNITY_PASSWORD` | yes | Unity ID password (the account must not use 2FA by authenticator app for CI activation) |
| `UNITY_LICENSE` | Personal license | Full contents of the `Unity_lic.ulf` file |
| `UNITY_SERIAL` | Pro/Plus license | Serial key (use instead of `UNITY_LICENSE`) |

No other secrets are needed: release and Pages jobs use the built-in `GITHUB_TOKEN`.

### Getting a Personal license file for GameCI

Unity no longer offers manual `.alf` activation for Personal licenses. Activate on a
machine you own and copy the resulting license file:

1. Install Unity Hub, sign in with the account used for CI and activate a Personal
   license (Hub > Preferences > Licenses > Add > Get a free personal license).
2. Locate `Unity_lic.ulf`:
   - Windows: `C:\ProgramData\Unity\Unity_lic.ulf`
   - macOS: `/Library/Application Support/Unity/Unity_lic.ulf`
   - Linux: `~/.local/share/unity3d/Unity/Unity_lic.ulf`
3. Store the whole file as the secret (do not commit it; `*.ulf` is git-ignored):

   ```sh
   gh secret set UNITY_LICENSE < "/Library/Application Support/Unity/Unity_lic.ulf"
   gh secret set UNITY_EMAIL
   gh secret set UNITY_PASSWORD
   ```

See <https://game.ci/docs/github/activation> for details. The macOS IL2CPP job activates
Unity directly on the macOS runner (no container); if Personal activation fails there,
use a `UNITY_SERIAL` or drop StandaloneOSX from the IL2CPP matrix.

### Behaviour without a license

Every Unity workflow first calls `unity-license-check.yml`:

- Trusted events (push, manual, same-repo PRs) **fail** with an explicit
  "Unity license missing" error, so a missing secret never looks like a green run.
- Fork PRs and Dependabot PRs get no secrets from GitHub. The check job succeeds with a
  notice and the Unity jobs show as **skipped** (not passed).
- The release install test is optional: without a license it is skipped and the draft
  release step writes a warning to the run summary. With a license it runs the package tests
  from the tarball with `testMode: all` (EditMode + PlayMode, real models) and **fails** when no
  `NativeBackendTests` ran or any of them did not pass (a missing library or model makes them
  report *skipped*).

Workflows only use `pull_request` (never `pull_request_target`), so code from forks never
runs with secrets.

## Compatibility workflow design

`compatibility.yml` compares the uMecari native library (through `scripts/compat/compare.py`,
ctypes) with the official Mecari CLI (`//mecari:mecari_analyze_main`, `ltsv` output) on
`tests/golden/test_sentences.tsv` for the four analysis models (`readings`, `readings_pitch`,
`prons`, `prons_pitch`). It mirrors pymecari's compatibility workflow and is **one job**:

- It runs in the pinned `manylinux_2_28_x86_64` image (same digest as `native-build.yml`'s
  linux-x86_64, so the Bazel disk cache is shared) and builds the library **and** the CLI in the
  same Bazel workspace with `.github/actions/build-native` (`build-cli: true`). The official CLI
  builds on Linux only (it does not build on macOS).
- The CLI is run from `build/pymecari-ws/bazel-bin/mecari/mecari_analyze_main` and `compare.py`
  gets `--runfiles <cli>.runfiles`: the CLI finds its ICU data through rules_cc runfiles, and a
  copy of the binary without its runfiles crashes (SIGSEGV in `u_getDataDirectory`). That is why
  the CLI is not handed between jobs as an artifact.
- Step "Provide linux/ioprio.h": the CLI-only gloop code needs Linux 6.x UAPI constants that the
  manylinux_2_28 kernel headers (4.18) lack. If `/usr/include/linux/ioprio.h` is missing, the job
  installs the Linux v6.12 UAPI header from a pinned URL checked by SHA256. uMecari does not patch
  upstream sources for this; pymecari at the current pin also carries its own old-kernel-header
  patch, so the step is only a guard.
- Accepted difference (same rule as pymecari): when one normalization edit expands a character
  into several CLI lines (`㈱` → `(株)`, 3 CLI lines vs one C ABI token with 3 pron parts), the
  merge is reported as *tolerated*. Any other difference, an error, or nothing compared fails
  the job. Reports go to the `compatibility-report` artifact and the run summary.

## Running workflows with gh

```sh
# Native libraries (all platforms, or a subset), optionally with the official CLI
gh workflow run native-build.yml
gh workflow run native-build.yml -f platforms=linux-x86_64,windows-x64 -f build_cli=true
gh workflow run native-build.yml -f platforms=windows-arm64     # opt-in label
gh workflow run native-mobile.yml -f targets=all                # all | ios | android
gh workflow run native-webgl.yml -f emscripten=3.1.38,4.0.19

gh workflow run dotnet-tests.yml
gh workflow run unity-tests.yml
gh workflow run unity-build.yml -f unityVersion=6000.3.30f1
gh workflow run unity-il2cpp.yml
gh workflow run compatibility.yml
gh workflow run benchmark.yml -f filter='*Analyze*'
gh workflow run webgl.yml -f deploy=false          # build + smoke only
gh workflow run release.yml -f version=0.1.0-preview.1    # draft release
gh workflow run release.yml -f version=0.1.0-preview.1 -f publish_upm_branch=true

# Follow and inspect
gh run list --workflow native-build.yml -L 5
gh run watch                       # pick a run interactively
gh run watch <run-id> --exit-status
gh run view <run-id> --log-failed
gh run download <run-id> -n native-linux-x86_64 -D build/native/linux-x86_64
gh run rerun <run-id> --failed
```

Tag-triggered release: bump `Packages/com.ayutaz.umecari/package.json`, commit, then
`git tag v0.1.0-preview.1 && git push origin v0.1.0-preview.1` (the current package version is
`0.1.0-preview.1`). The workflow refuses to run if the tag and `package.json` disagree, and it
never publishes: review and publish the draft with `gh release edit v0.1.0-preview.1 --draft=false`.
The `upm` branch and `upm/v<version>` tag are only created by a manual run with
`publish_upm_branch=true`.

## Artifacts

| Artifact | Producer | Content | Retention |
|---|---|---|---|
| `native-<label>` | Native Build (and every caller) | library, `build_info.json`, `SHA256SUMS` (+ `mecari_analyze_main` for linux-x86_64 with `build_cli`); `native-macos-universal` when both macOS slices are built | 30 d |
| `raw-native-<label>` | Native Build | unverified build output (internal hand-off) | 1 d |
| `native-ios-arm64`, `native-ios-simulator-arm64`, `native-ios-xcframework`, `native-android-arm64` | Native Mobile (and Release) | `libmecari_capi.a` / `MecariCapi.xcframework` / stripped `libmecari_capi.so` + `symbols/`, `build_info.json`, `SHA256SUMS` | repository default |
| `native-webgl-em<version>`, `native-webgl-em<version>-log` | Native WebGL | `libmecari_capi_webgl.a`, `build_info.json`, `SHA256SUMS`; build log | 30 / 7 d |
| `dotnet-test-results-<os>`, `dotnet-native-test-results-<label>` | .NET Tests | TRX files | 14 d |
| `unity-test-results-<ver>-<mode>`, `unity-coverage-<ver>-<mode>` | Unity Tests | NUnit XML, coverage HTML/Cobertura | 14 d |
| `unity-build-<target>`, `unity-il2cpp-<target>` | Unity Build / IL2CPP | players | 7 d |
| `unity-smoke-*`, `unity-il2cpp-smoke-*` | Unity Build / IL2CPP | `smoke-result.json`, `player.log` | 14 d |
| `webgl-build`, `webgl-smoke` | WebGL | site, screenshot, console log | 7 / 14 d |
| `compatibility-report` | Compatibility | diff report | 30 d |
| `benchmark-results` | Benchmark | BenchmarkDotNet results | 90 d |
| `release-assets`, `upm-package`, `install-test-results` | Release | tgz, `umecari-native-<label>-v<version>.zip`, `SHA256SUMS`; staged package; NUnit XML | 30 / 7 / 14 d |

## Caches

- Native build outputs: `native-v2-<label>-cli<0|1>-<hash of native/**, scripts/build_native.sh, the build-native action>`.
  An unchanged tree (including the pymecari pin in `native/upstream/PYMECARI`) restores
  the library instead of running Bazel. Bump `NATIVE_CACHE_VERSION` in `native-build.yml`
  to force rebuilds.
- Bazel disk cache `umecari-bazel-disk-<os>-<arch>-<container>-<label>-cli<n>-<pin>-<hash>`
  (falls back to the same pin, then any pin) and repository cache
  `umecari-bazel-repo-<os>-<arch>-<pin>`; restored on PRs, saved only on push/manual runs.
- Model: `mecari-model-models-20261212-<sha256>` (checksum verified after restore).
- Unity `Library/` per workflow, Unity version and target.

```sh
gh cache list
gh cache delete <key>        # or: gh cache delete --all
```

## GitHub Pages

1. **Settings > Pages > Build and deployment > Source: GitHub Actions**
   (or `gh api -X POST repos/ayutaz/uMecari/pages -f build_type=workflow`).
2. The `github-pages` environment is created on the first deploy; restrict it to `main`
   under **Settings > Environments > github-pages > Deployment branches**.
3. `webgl.yml` deploys only on `main` pushes and manual runs (`deploy=true`), and only
   after the Playwright smoke test passed.

## Branch protection suggestions (main)

- Require a pull request with at least one approval; dismiss stale approvals.
- Required status checks (check names as shown in the branch protection picker; jobs
  that come from a reusable workflow are named `<caller job> / <job>`):
  - `dotnet format`, `Test (ubuntu-24.04)` (.NET Tests)
  - `License / Unity license`
  - `editmode (Unity 6000.0.87f1)`, `playmode (Unity 6000.0.87f1)` (Unity Tests)
  - `Run StandaloneLinux64 (headless smoke)` (Unity Build)

  Caveat: all workflows use path filters. A required check whose workflow was filtered
  out stays "Expected - waiting" (for example a docs-only PR never runs .NET Tests), so
  such PRs need an admin merge, or drop the filters from the workflows you make required.
  Native Build, Compatibility, IL2CPP and WebGL are narrower still; do not make them
  required. Fork PRs skip the Unity jobs, so a maintainer must re-run them from a branch
  in this repository before release.
- Require branches to be up to date; block force pushes and deletions.
- If you use `publish_upm_branch`, allow GitHub Actions to push to `upm` and create
  `upm/v*` tags (rulesets must not block `github-actions[bot]`).

## Conventions the workflows rely on

| Item | Value |
|---|---|
| Native build | `.github/actions/build-native` (pymecari's toolchain recipe: `build/pymecari/scripts/ci/setup_toolchain.sh` + `install_bazelisk.py`, Bazel disk/repo caches) then `bash scripts/build_native.sh <label>` -> `build/native/<label>/` (`UMECARI_BUILD_CLI=1` also places `mecari_analyze_main`, Linux only); Linux in pinned manylinux_2_28 images with `--config pymecari_static_cxx` and `CC_OVERRIDE=/usr/bin/clang` / `CXX_OVERRIDE=/usr/bin/clang++` (absolute path, because Bazel's action `PATH` would otherwise break clang's resource directory) |
| Mobile build | `native/mobile/build_mobile.sh` (iOS on `macos-15`: device + simulator archives, xcframework, C smoke in an iOS Simulator; Android on `ubuntu-24.04`: NDK, API 24, ELF checks only, not executed) with the staged patches listed in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md) |
| Native smoke | `bash scripts/smoke_native.sh <dir with library> <model>` (exports + `python3 -I scripts/compat/smoke.py`) |
| Install into package | `bash scripts/install_native.sh <label> build/native/<label>` (copies `.meta` from `native/unity-meta/`); macOS uses `macos-universal` (lipo of both slices, made by `native-build.yml`) when both slices are built |
| Unity project | repository root (`projectPath: .`) |
| Unity build method | `UMecari.Editor.CI.BuildScript.Build`, args `-umecariBackend Mono2x\|IL2CPP`, `-umecariWebGLCompression Disabled` |
| Player smoke | `-umecariSmoke -umecariModel <path> -umecariText <text> -umecariOut <json>`; JSON has `ok`, `isRealInference`, tokens/reading |
| WebGL smoke | console `UMECARI_SMOKE_OK ...` / `UMECARI_SMOKE_FAIL ...` or `#umecari-status[data-status=ok\|error]`; model at `StreamingAssets/uMecari/mecari_prons_pitch.bin.xz` |
| Unity test model | `-umecariTestModelDir /github/workspace/build/models` |
| .NET native tests | `UMECARI_NATIVE_LIB`, `UMECARI_TEST_MODEL_DIR`, `UMECARI_REQUIRE_NATIVE=1` (fail instead of ignore) |
| Compatibility | `python3 -I scripts/compat/compare.py --lib --cli --runfiles --model --report --json` for readings, readings_pitch, prons, prons_pitch; library + CLI built in the same job and Bazel workspace (linux-x86_64, manylinux_2_28; the CLI does not build on macOS) |
| Benchmarks | first `.csproj` under `benchmarks/` outside `benchmarks/compare/` (BenchmarkDotNet; `--filter --exporters github json --artifacts`); env `UMECARI_NATIVE_LIB`, `UMECARI_TEST_MODEL_DIR` |
| Release | `Packages/com.ayutaz.umecari/{LICENSE.md, Third Party Notices.md}`, `.meta` for every packaged file; `INSTALL_LABELS` = `macos-universal linux-x86_64 windows-x64 android-arm64 ios-arm64 ios-simulator-arm64` |

## Pinned versions

All actions are pinned to full commit SHAs (version in a trailing comment); Dependabot
(`.github/dependabot.yml`) proposes updates weekly. Unity versions: `6000.0.87f1` (LTS)
and `6000.3.30f1`. When bumping, check that GameCI publishes images for the version:

```sh
curl -s "https://hub.docker.com/v2/repositories/unityci/editor/tags?page_size=100&name=ubuntu-6000.0." | jq -r '.results[].name' | sort -V | tail
```

Run `actionlint` after editing any workflow.
