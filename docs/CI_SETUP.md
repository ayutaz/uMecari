# CI setup

The GitHub Actions workflows under `.github/workflows/`, the secrets they need, and how to run
them from the `gh` CLI. Every workflow runs on GitHub-hosted runners; there is no self-hosted
runner. In short: license-free checks run on every push / PR; Unity Editor workflows are
manual-only because they need a Unity license.

**Contents:** [CI design](#ci-design) · [Workflows](#workflows) · [Current state](#current-state) ·
[Secrets](#secrets) · [Compatibility workflow](#compatibility-workflow-design) ·
[Running workflows with gh](#running-workflows-with-gh) (incl. releases) · [Artifacts](#artifacts) ·
[Caches](#caches) · [GitHub Pages](#github-pages) · [Branch protection](#branch-protection-suggestions-main) ·
[Conventions](#conventions-the-workflows-rely-on) · [Pinned versions](#pinned-versions)

## CI design

CI is split by whether a job needs a Unity license:

- **License-free checks run on every push / PR** (path filters apply) and are the ones to make
  required in branch protection:
  - `dotnet format` and **.NET Tests (Linux)** (`dotnet-tests.yml`): `UMecari.Core` built with
    nullable warnings as errors, the NUnit suite, and the same suite against the real native
    library with the real models (`UMECARI_REQUIRE_NATIVE=1`).
  - **Unity Compile** (`unity-compile.yml`): license-free compile / package check of the Unity
    package, without starting the Unity Editor: jobs `Core (netstandard2.1, Unity defines)` and
    `Package layout and source rules`. Runs on every push / PR except documentation-only changes
    (see [Triggers](#triggers)). See the workflow header for exactly what it covers.
  - **Native Build verify** (`native-build.yml`, `Verify <label>` jobs): exports, dependencies, a
    ctypes smoke test with the real `prons_pitch` model, and a golden check
    (`scripts/compat/check_golden.py`: the library's analysis JSON for every corpus sentence must be
    byte-identical to `tests/golden/prons_pitch.jsonl`) for each built library; `macos-universal`
    runs the same golden check on the lipo'd dylib. Since pin `b481dc9` the Linux verify jobs no
    longer tolerate the `__start_pb_defaults` / `__stop_pb_defaults` section symbols: they fail if
    the library exports them.
- **Unity workflows are manual-only** (`workflow_dispatch`): Unity Tests, Unity Build, Unity IL2CPP
  and WebGL. They need the Unity license secrets below. Without them a manual run **fails** in its
  `License` job with "Unity license missing"; it never ends green with skipped Unity jobs. Their
  headers explain how to add a `push` trigger once the secrets exist.
- **Release** (`release.yml`) always runs a license-free verification of the release tarball and
  runs the Unity install test only when the secrets exist. When the install test did not run, the
  run summary and the draft release body say **"Unity install test NOT run (no license)"**, and the
  manual checks in [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) must be done before publishing.

### Unity license facts

- The Unity Editor (also in `-batchmode`) does not start without an activated license, on any
  machine: GitHub-hosted runners, self-hosted runners and Docker images alike. GameCI's
  `unity-test-runner` / `unity-builder` activate it from the secrets at the start of each job and
  return it at the end. There is no license-free way to run EditMode / PlayMode tests or build a
  player.
- A **Personal** license works with GameCI: store the activated license file (`UNITY_LICENSE`) plus
  `UNITY_EMAIL` / `UNITY_PASSWORD` ([game.ci activation docs](https://game.ci/docs/github/activation)).
  Pro / Plus use `UNITY_SERIAL` instead of the license file.
- **Fork pull requests never get repository secrets** (GitHub withholds them from `pull_request`
  runs of forks; Dependabot PRs get only Dependabot secrets). A Unity workflow triggered by such a
  PR could only fail, which is why the Unity workflows have no `pull_request` trigger. To test a
  fork PR in Unity, push its branch to this repository and run the workflow manually. No workflow
  uses `pull_request_target`, so fork code never runs with secrets.

### What is covered where

| Area | License-free CI (push / PR) | Only with a Unity license (manual workflows, release install test) | Only locally so far |
|---|---|---|---|
| `UMecari.Core` (types, JSON parsing, phonemes, prosody, parity with pymecari, golden data) | .NET Tests: Linux, plus Windows / macOS on `main` and manual runs | — | — |
| Real inference through the C ABI | .NET native-backed tests (linux-x86_64; macos-arm64 on `main` / manual), Native Build smoke, Native Mobile iOS Simulator C smoke, Native WebGL node smoke | — | — |
| Agreement with the official Mecari CLI | Compatibility (Linux x86_64) | — | Linux aarch64 (Docker) run, see the state table |
| Unity C# compiles (package, samples) | Unity Compile (without the Editor) | Unity Tests / Build (the Editor's own compiler and asset import) | Unity 6000.0.87f1 and 6000.3.19f1 on macOS arm64 |
| EditMode / PlayMode tests (Unity glue: `UnityWebRequest`, StreamingAssets, lifecycle, native backend in the Editor) | — | Unity Tests (project matrix or 6000.0.85f2 baseline, all required NUnit cases) | 6000.0.87f1 and 6000.3.19f1: EditMode 4/4, PlayMode 34/34 |
| PluginImporter settings honoured by Unity (`.meta` per platform) | layout / `.meta` presence only (Unity Compile, Release verify-package) | player builds | all players below |
| Standalone players | — | Unity Build (Mono) and IL2CPP: Linux runs headless. The IL2CPP workflow also exercises macOS arm64. Windows is build only | macOS Mono player run (6000.0.87f1 arm64 + x86_64 under Rosetta, 6000.3.19f1) |
| Android / iOS players | native libraries only (Native Mobile) | Unity Build: APK and Xcode project **build / export only** | IL2CPP players run in the iOS Simulator and on an arm64 Android emulator (6000.3.19f1) |
| WebGL player | WebGL archive + node smoke (Native WebGL) | WebGL: build + headless Chromium smoke (+ Pages deploy) | 6000.0.87f1 and 6000.3.19f1 builds in headless Chrome |
| Release tarball | Release `verify-package`: layout check + .NET tests against the packaged linux-x86_64 library | Release install test: fresh Unity project, EditMode + PlayMode | local `file:` / `git+file://` / `.tgz` installs (6000.3.19f1) |
| Physical devices | — | — | none tested |

"License-free CI" and "only with a Unity license" describe what the workflows are designed to do,
not results; see the state table below for what has actually run on GitHub.

## Workflows

| Workflow | File | Triggers ([PRs into `develop` only; `*.md` ignored](#triggers)) | Needs Unity license |
|---|---|---|---|
| Native Build | `native-build.yml` | push/PR (native, scripts), manual, `workflow_call` | no |
| Native Mobile | `native-mobile.yml` | push (native) to main/develop, manual, `workflow_call` (used by Release and Unity Build) | no |
| Native WebGL | `native-webgl.yml` | push/PR (`native/webgl`, pin), manual, `workflow_call` (used by WebGL and Release) | no |
| .NET Tests | `dotnet-tests.yml` | push/PR (Core, tests, native), manual | no |
| Unity Compile | `unity-compile.yml` | push/PR (everything except docs), manual | no |
| Compatibility | `compatibility.yml` | push/PR (native, scripts, golden), weekly (Mon 04:17 UTC), manual | no |
| Benchmark | `benchmark.yml` | weekly (Mon 03:17 UTC), manual | no |
| Unity Tests | `unity-tests.yml` | **manual only** | yes (fails without) |
| Unity Build | `unity-build.yml` | **manual only** | yes (fails without) |
| Unity IL2CPP | `unity-il2cpp.yml` | **manual only** | yes (fails without) |
| WebGL | `webgl.yml` | **manual only** | yes (fails without) |
| Release | `release.yml` | tag `v*.*.*`, manual | optional (install test; reported as NOT run without it) |
| Publish upm branch | `upm-publish.yml` | **manual only** (`version`, `source` = `release` \| `run`, `run_id`) | no |
| Player Run | `player-run.yml` | **manual only** (`release_tag` of a `player-check-*` draft, `assets`, `model`, `bench`) | no |
| Unity License Check | `unity-license-check.yml` | `workflow_call` only | (used by the Unity workflows and Release) |

What the manual Unity workflows do (design, not results):

- **Unity Tests**: EditMode + PlayMode on 6000.0.87f1 and 6000.3.30f1 with the linux-x86_64 library
  and the `prons_pitch` + `readings` models; the PlayMode job fails unless every
  `NativeBackendTests` case ran and passed (a missing library or model makes them *skipped*).
- **Unity Build**: StandaloneLinux64, StandaloneWindows64, StandaloneOSX, Android (IL2CPP,
  arm64-v8a) and iOS (Xcode export). It stages the desktop libraries (`native-build.yml`) and the
  Android / iOS libraries (`native-mobile.yml`) and fails a target whose plugin is missing.
  WebGL is not built here (see WebGL).
- **Unity IL2CPP**: Linux, Windows and macOS IL2CPP players; the Linux player is run headless.
- **Release** (license-free parts): desktop (`native-build.yml`), mobile (`native-mobile.yml`) and
  WebGL (`native-webgl.yml`, Emscripten 3.1.38 + 4.0.19) libraries → staged package (both WebGL
  archives, after their `build_info.json` is checked against the pymecari pin, ABI 1 and the exact
  Emscripten version) → `npm pack` → `verify-package` → draft release.
- **Publish upm branch** (`upm-publish.yml`): takes `com.ayutaz.umecari-X.Y.Z.tgz` + `SHA256SUMS`
  from the GitHub release `vX.Y.Z` (draft or published; `source=release`) or from the `release-assets`
  artifact of a successful `release.yml` run that built the tag commit (`source=run`, `run_id`),
  verifies the tarball's own `SHA256SUMS` entry, extracts it into an empty directory, checks name,
  version, native plugins and `check_unity_package.py` (as of the tag), and pushes the extracted
  `package/` unchanged to the `upm` branch + annotated tag `upm/vX.Y.Z` with
  `scripts/ci/publish_upm_branch.sh` (the same script as Release's `upm-branch` job): fails if the
  tag exists, plain atomic `git push`, never `--force`. Nothing is rebuilt and the release is not
  modified. Permissions: `contents: write` (push, and reading drafts), `actions: read`.
- **Benchmark** (`benchmark.yml`): `native-lib` calls `native-build.yml` for `linux-x86_64,macos-arm64,windows-x64`
  (restored from the native build cache when the inputs are unchanged). `bench` runs on `ubuntu-24.04`, `macos-15`
  and `windows-2025`: checks that the library's `build_info.json` `pymecari_commit` equals
  `native/upstream/PYMECARI`, downloads the four models of `models-20261212` (sha256-verified, cached), and runs
  `benchmarks/run_ci.sh` (UMecari.Benchmarks, plus the native C and Python ctypes runners on Linux / macOS; on
  Windows those are reported as *skipped* in the job summary and `status.txt`, since `bench_capi.c` is POSIX-only).
  Inputs: `quick` (1 measured pass: a smoke of the harness, not benchmark numbers) and `models`. No secrets,
  `contents: read`, never a required check. GitHub-hosted runners are shared VMs: numbers vary by 10–30% between
  runs and are not comparable to the local results in [BENCHMARKS.md](BENCHMARKS.md); use them for trends only.
- **Player Run** (`player-run.yml`, no Unity license needed): runs Windows x64 / Linux x86_64 players (Mono or
  IL2CPP) that a maintainer built locally and attached to a temporary **draft** release `player-check-*`
  (`scripts/ci/stage_player.sh` zips them, writes `SHA256SUMS` and prints the `gh` commands). Jobs: Plan (validate
  inputs, list the draft) → Fetch (download + `SHA256SUMS` check; with Plan the only job with `contents: write`,
  because drafts are visible only to write tokens) → Run (`windows-2022` / `ubuntu-24.04`, read-only token:
  `-umecariSmoke` with the real model, report checked by `scripts/ci/player_run.py`, the bundled library's
  `mecari_build_info` in the summary; optional `-umecariBench`, numbers labelled as noisy CI values) → Report (fails
  unless every planned player ran and passed). Delete the draft afterwards. See [PLAYER_CHECKS.md](PLAYER_CHECKS.md).
- **WebGL**: `native-webgl.yml` (Emscripten 3.1.38) → `install_webgl.sh` (checks the editor's
  Emscripten) → model in StreamingAssets → build → Playwright smoke that fails unless `backend` is
  `webgl` and `isRealInference` is true → optional GitHub Pages deploy (manual run on `main` with
  `deploy=true`).

On `main` and manual runs the .NET test matrix widens to Ubuntu, Windows and macOS. Native Build
covers every label except `windows-arm64` (`windows-11-arm` runner), which is opt-in and must be
requested by name (`-f platforms=windows-arm64`).

The native library comes from pymecari at the commit pinned in `native/upstream/PYMECARI`
(currently `b481dc9`). Native Build, Native Mobile and Native WebGL run on a change to the pin
because it lives under `native/`.

### Current state

Latest results on GitHub Actions, pin `b481dc9` (2026-12-15 / 2026-12-16). Run links, sizes and
history: [STATUS.md](STATUS.md).

| Workflow | State |
|---|---|
| .NET Tests | ✅ Linux job (47 native-backed tests skipped there by design) and the native-backed job on the CI-built linux-x86_64 library. 🚧 Windows / macOS matrix (`main` / manual) not run yet. <!-- TODO(verify): .NET Tests on windows / macos runners and the macos-arm64 native-backed job --> |
| Unity Compile | ✅ both jobs. No Unity Editor is started. |
| Native Build | ✅ every label: exactly 12 exports (strict on Linux too), dependency check, real-model smoke, golden check 391/391. Opt-in windows-arm64 ✅ (359/359 on the corpus of that time). |
| Compatibility | ✅ library vs the official CLI, 4 models, 0 differences (2 tolerated merges). |
| Native Mobile | ✅ Android ELF / 16 KB alignment checks (static only); iOS `capi_smoke` in the Simulator with a real model. No device, no Unity player on CI. |
| Native WebGL | ✅ Emscripten 3.1.38 and 4.0.19 archives, node smoke, `UMecariUCaseMap` symbol check. |
| Benchmark | ✅ harness only: `quick=true` [run 49747325095](https://github.com/ayutaz/uMecari/actions/runs/49747325095) on `main` `7d20004` (2026-12-16): the C# runner ran on `ubuntu-24.04`, `macos-15` and `windows-2025` (first Windows run) with all four models, 391 sentences, 0 errors; the native C / Python ctypes runners ran on Linux and macOS and are reported as skipped on Windows. A quick run is not a benchmark result; no full (non-quick) run on GitHub yet. <!-- TODO(verify): full benchmark.yml run (weekly schedule) --> |
| Player Run | ✅ [run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768): Windows x64 Mono, Linux x86_64 Mono and Linux x86_64 IL2CPP players (Unity 6000.3.19f1, built on macOS) ran with the real model, `isRealInference` true. Details in [PLAYER_CHECKS.md](PLAYER_CHECKS.md#last-result). |
| Unity Tests | [Linux run 52334178130](https://github.com/ayutaz/uMecari/actions/runs/52334178130) passed 21 EditMode and 34 PlayMode cases (4 native) on 6000.3.30f1. Both 6000.0.87f1 jobs stopped before testing (XLTS, exit 198). The workflow failed overall. |
| Unity Build, Unity IL2CPP, WebGL | Manual runs. Verify each target and its runtime result separately. |
| Release | ✅ tag `v0.1.0-preview.2` ([run 49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340)): every build / verify / package job green, including the `webgl` job (em 3.1.38 + 4.0.19 archives in the package); draft created; `Install test` skipped (no license) and run locally instead; `Publish upm branch` not requested. Published as a pre-release on 2026-12-16. Earlier: `v0.1.0-preview.1` ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)), `upm` branch pushed by hand. |
| Publish upm branch | ✅ [run 49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586) (`version=0.1.0-preview.2`, `source=release`, on the published release): `upm` `34ec9e7` → `7879f2b` (no force push), tag `upm/v0.1.0-preview.2`, tree identical to the release `.tgz`. `source=run` has not been used on GitHub. |

Unity tests and players run locally before a release, not on CI ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)).
The rest of this page describes what the workflows are designed to do, not measured results.

### What "ran" means

The Unity Build and IL2CPP workflows write a table to the run summary that keeps
**built** and **ran** apart:

- StandaloneLinux64 (Mono and IL2CPP) is built **and executed** headless
  (`-batchmode -nographics`); the player analyzes `今日は良い天気ですね。` with the real
  `prons_pitch` model and CI asserts the result file.
- StandaloneWindows64, StandaloneOSX and Android (in `unity-build.yml`) are **build only**.
  iOS is an **Xcode project export only** (not compiled, not run).
- WebGL is built and executed in headless Chromium by `webgl.yml` (Playwright) only.

### Triggers

- **Documentation-only changes run no CI.** `unity-compile.yml` ignores `docs/**`, top-level
  `*.md`, `LICENSE`, the issue / PR templates and `dependabot.yml`; the other push / PR workflows
  have path filters and also ignore `**/*.md`. Files under `Packages/` (including `.md`) still
  run Unity Compile, because the package check needs a `.meta` for every file there.
- **Pull requests run CI only when they target `develop`** (contributors and Dependabot open PRs
  against `develop`, see [CONTRIBUTING.md](../CONTRIBUTING.md)). A `develop` → `main` release PR
  shows the checks of the `develop` push run for the same commit, so the same commit is not
  checked twice; `main` is checked again by the push run after the merge.

## Secrets

Set these under **Settings > Secrets and variables > Actions** (repository secrets):

| Secret | Required | Content |
|---|---|---|
| `UNITY_EMAIL` | yes | Unity ID e-mail address |
| `UNITY_PASSWORD` | yes | Unity ID password |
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

- Unity Tests, Unity Build, Unity IL2CPP and WebGL call it with `required: true` (default): the
  `License` job **fails** with an explicit "Unity license missing" error and the Unity jobs do not
  start, so the run is red, never a green run with skipped jobs.
- Release calls it with `required: false`: the install test does not run, the license job leaves a
  warning, and the draft release job writes **"Unity install test NOT run (no license)"** into the
  run summary (with a warning annotation) and into a marked block at the top of the draft release
  body. The release itself is still drafted, because the license-free `verify-package` job passed.
  With a license the install test runs the package tests from the tarball with `testMode: all`
  (EditMode + PlayMode, real models) and **fails** when no `NativeBackendTests` ran or any of them
  did not pass. The draft is created only if the install test passed, or did not run because no
  license is configured.

### Enabling push triggers once the secrets exist

1. Set the secrets above, then run each Unity workflow once manually
   (`gh workflow run unity-tests.yml`, …) and check that it is green.
2. Add the `push:` block given in the header comment of each workflow (`main` / `develop`, with
   path filters). Do not add `pull_request` (fork PRs would always fail, see above).
3. Optionally make the Unity checks required in branch protection (below).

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
gh workflow run compatibility.yml
gh workflow run benchmark.yml -f quick=true                    # smoke of the harness, all three OSes
gh workflow run player-run.yml -f release_tag=player-check-YYYYMMDD -f model=prons_pitch -f bench=false

# Unity (manual only; fail in the License job until the Unity secrets are set)
gh workflow run unity-tests.yml --ref develop
# Separate evidence for the earlier patch. The project patch still requires XLTS access.
gh workflow run unity-tests.yml --ref develop -f suite=baseline
gh workflow run unity-build.yml -f unityVersion=6000.3.30f1
gh workflow run unity-il2cpp.yml
gh workflow run webgl.yml -f deploy=false          # build + smoke only
gh workflow run webgl.yml --ref main               # build + smoke + Pages deploy (deploy defaults to true)
gh workflow run release.yml -f version=0.1.0-preview.1    # draft release
gh workflow run release.yml -f version=0.1.0-preview.1 -f publish_upm_branch=true   # rebuilds; see below
gh workflow run upm-publish.yml -f version=X.Y.Z -f source=release              # upm branch from the release .tgz
gh workflow run upm-publish.yml -f version=X.Y.Z -f source=run -f run_id=<release run id>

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
never publishes: review and publish the draft with `gh release edit v0.1.0-preview.1 --draft=false`
(add `--prerelease` for `-preview` versions). The workflow creates the `upm` branch and `upm/v<version>`
tag only in a manual run with `publish_upm_branch=true`.

> **Prepare the `upm` branch from the checked tarball.** A manual run with `publish_upm_branch=true`
> rebuilds every library and replaces the draft's assets (`gh release upload --clobber`), so the
> artifacts you checked by hand are no longer the ones shipped; after the release is published the
> workflow refuses to modify it, and the `upm-branch` job (it needs the release job) cannot run for
> that version any more. Use **`upm-publish.yml`** instead (before or after publishing): it pushes the
> content of the release's own `com.ayutaz.umecari-X.Y.Z.tgz`, verified against `SHA256SUMS`, without
> rebuilding. The same script can be run by hand from a clone with push rights:
>
> ```bash
> gh release download vX.Y.Z -p com.ayutaz.umecari-X.Y.Z.tgz -p SHA256SUMS -D <empty-dir>
> (cd <empty-dir> && grep ' com.ayutaz.umecari-X.Y.Z.tgz$' SHA256SUMS | shasum -a 256 -c -)
> mkdir <extract-dir> && tar -xzf <empty-dir>/com.ayutaz.umecari-X.Y.Z.tgz -C <extract-dir>
> bash scripts/ci/publish_upm_branch.sh <extract-dir>/package X.Y.Z "$(git rev-list -n1 vX.Y.Z)"
> ```
>
> `v0.1.0-preview.1` was shipped before this existed: its `upm` branch was pushed by hand from the
> tag run's `upm-package` artifact with the steps of the `upm-branch` job ([DISTRIBUTION.md](DISTRIBUTION.md)).

## Artifacts

| Artifact | Producer | Content | Retention |
|---|---|---|---|
| `native-<label>` | Native Build (and every caller) | library, `build_info.json`, `SHA256SUMS` (+ `mecari_analyze_main` for linux-x86_64 with `build_cli`); `native-macos-universal` when both macOS slices are built | 30 d |
| `raw-native-<label>` | Native Build | unverified build output (internal hand-off) | 1 d |
| `native-ios-arm64`, `native-ios-simulator-arm64`, `native-ios-xcframework`, `native-android-arm64` | Native Mobile (and Release, Unity Build) | `libmecari_capi.a` / `MecariCapi.xcframework` / stripped `libmecari_capi.so` + `symbols/`, `build_info.json`, `SHA256SUMS` | repository default |
| `native-webgl-em<version>`, `log-native-webgl-em<version>` | Native WebGL (and Release, WebGL) | `libmecari_capi_webgl.a`, `build_info.json`, `SHA256SUMS`; build log (not named `native-*`: Release downloads that pattern and needs `SHA256SUMS` in every match) | 30 / 7 d |
| `dotnet-test-results-<os>`, `dotnet-native-test-results-<label>` | .NET Tests | TRX files | 14 d |
| `unity-test-results-<ver>-<mode>`, `unity-coverage-<ver>-<mode>` | Unity Tests | NUnit XML, coverage HTML/Cobertura | 14 d |
| `unity-build-<target>`, `unity-il2cpp-<target>` | Unity Build / IL2CPP | players | 7 d |
| `unity-smoke-*`, `unity-il2cpp-smoke-*` | Unity Build / IL2CPP | `smoke-result.json`, `player.log` | 14 d |
| `webgl-build`, `webgl-smoke` | WebGL | site, screenshot, console log | 7 / 14 d |
| `compatibility-report` | Compatibility | diff report | 30 d |
| `benchmark-<label>` | Benchmark | JSON / Markdown reports, `status.txt`, per-runner JSON | 90 d |
| `player-zip-<os>-<backend>-<unity>` | Player Run (Fetch) | the player zip handed to the Run job | 1 d |
| `player-run-<os>-<backend>-<unity>` | Player Run | `smoke.json`, `player.log`, `native-info.json`, `bench.json` / `bench-summary.md` (bench=true) | 14 d |
| `release-assets`, `upm-package`, `release-package-test-results`, `install-test-results-<editor>-<mode>` | Release | tgz, `umecari-native-<label>-v<version>.zip` (including `webgl-em3.1.38` / `webgl-em4.0.19` with `build_info.json`), `SHA256SUMS`; staged package; TRX of the .NET tests against the packaged library; NUnit XML of the install test | 30 / 7 / 14 / 14 d |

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
3. `webgl.yml` deploys only from a manual run on `main` with `deploy=true` (the default), and
   only after the Playwright smoke test passed. It needs the Unity license secrets like every
   Unity workflow.

## Branch protection suggestions (main)

- Require a pull request with at least one approval; dismiss stale approvals.
- Required status checks: the license-free checks only (names as shown in the branch protection
  picker; jobs that come from a reusable workflow are named `<caller job> / <job>`):
  - `dotnet format` and `Test (ubuntu-24.04)` (.NET Tests)
  - `Core (netstandard2.1, Unity defines)` and `Package layout and source rules` (Unity Compile)
  - Native Build verify: `Verify linux-x86_64` (and the other labels you want to gate on)

  Do not require Unity Tests / Build / IL2CPP / WebGL checks while they are manual-only: a
  required check that never runs blocks every PR. Once the secrets are set and a `push` trigger is
  added, their checks still do not run on PRs (no `pull_request` trigger, see above).

  Caveat: every license-free workflow uses path filters (see [Triggers](#triggers)). A required
  check whose workflow was filtered out stays "Expected - waiting" (for example a docs-only PR runs
  no check at all), so such PRs need an admin merge, or drop the filters from the workflows you
  make required. Checks from the `develop` push run count for a `develop` → `main` PR (same commit).
  Compatibility and Native WebGL are narrower still; do not make them required.
- Require branches to be up to date; block force pushes and deletions.
- If you use `publish_upm_branch`, allow GitHub Actions to push to `upm` and create
  `upm/v*` tags (rulesets must not block `github-actions[bot]`).

## Conventions the workflows rely on

| Item | Value |
|---|---|
| Native build | `.github/actions/build-native` (pymecari's toolchain recipe: `build/pymecari/scripts/ci/setup_toolchain.sh` + `install_bazelisk.py`, Bazel disk/repo caches) then `bash scripts/build_native.sh <label>` -> `build/native/<label>/` (`UMECARI_BUILD_CLI=1` also places `mecari_analyze_main`, Linux only); Linux in pinned manylinux_2_28 images with `--config pymecari_static_cxx` and `CC_OVERRIDE=/usr/bin/clang` / `CXX_OVERRIDE=/usr/bin/clang++` (absolute path, because Bazel's action `PATH` would otherwise break clang's resource directory) |
| Mobile build | `native/mobile/build_mobile.sh` (iOS on `macos-15`: device + simulator archives, xcframework, C smoke in an iOS Simulator; Android on `ubuntu-24.04`: NDK, API 24, ELF checks only, not executed); it applies any staged patches in `native/mobile/patches/` (none since pin `b481dc9`, see [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)) |
| Native smoke | `bash scripts/smoke_native.sh <dir with library> <model>` (exports + `python3 -I scripts/compat/smoke.py`) |
| Golden check | `python3 -I scripts/compat/check_golden.py --lib <library> --models-dir build/models --models prons_pitch` (byte-identical to `tests/golden/prons_pitch.jsonl`; in every Native Build verify job and `macos-universal`) |
| Install into package | `bash scripts/install_native.sh <label> build/native/<label>` (copies `.meta` from `native/unity-meta/`); macOS uses `macos-universal` (lipo of both slices, made by `native-build.yml`) when both slices are built |
| Unity project | repository root (`projectPath: .`) |
| Unity build method | `UMecari.Editor.CI.BuildScript.Build`, args `-umecariBackend Mono2x\|IL2CPP`, `-umecariWebGLCompression Disabled` |
| Player smoke | `-umecariSmoke -umecariModel <path> -umecariText <text> -umecariOut <json>`; JSON has `ok`, `isRealInference`, tokens/reading |
| WebGL smoke | console `UMECARI_SMOKE_OK ...` / `UMECARI_SMOKE_FAIL ...` or `#umecari-status[data-status=ok\|error]`; model at `StreamingAssets/uMecari/mecari_prons_pitch.bin.xz` |
| Unity test model | `-umecariTestModelDir /github/workspace/build/models` |
| .NET native tests | `UMECARI_NATIVE_LIB`, `UMECARI_TEST_MODEL_DIR`, `UMECARI_REQUIRE_NATIVE=1` (fail instead of ignore) |
| Compatibility | `python3 -I scripts/compat/compare.py --lib --cli --runfiles --model --report --json` for readings, readings_pitch, prons, prons_pitch; library + CLI built in the same job and Bazel workspace (linux-x86_64, manylinux_2_28; the CLI does not build on macOS) |
| Benchmarks | `bash benchmarks/run_ci.sh <lib> <models-dir>`; env `BENCH_QUICK`, `BENCH_MODELS`, `BENCH_PLATFORM`, `BENCH_OUT_DIR` (see [benchmarks/README.md](../benchmarks/README.md)) |
| Release | `Packages/com.ayutaz.umecari/{LICENSE.md, Third Party Notices.md}`, `.meta` for every packaged file; `INSTALL_LABELS` = `macos-universal linux-x86_64 windows-x64 android-arm64 ios-arm64 ios-simulator-arm64` |

## Pinned versions

All actions are pinned to full commit SHAs (version in a trailing comment); Dependabot
(`.github/dependabot.yml`) proposes updates weekly. It ignores NUnit major updates: the .NET tests
stay on NUnit 3, the version the Unity Test Framework ships. Unity versions: `6000.0.87f1` (LTS)
and `6000.3.30f1`. When bumping, check that GameCI publishes images for the version:

```sh
curl -s "https://hub.docker.com/v2/repositories/unityci/editor/tags?page_size=100&name=ubuntu-6000.0." | jq -r '.results[].name' | sort -V | tail
```

Run `actionlint` after editing any workflow.

## Development checks

`check_upstream.py` validates the selected header and function inventories offline. `check_results.py --self-test` exercises rejection of incomplete result sets. The result guard checks a minimum count and sentinel cases, so complete reviewed inventories remain a release requirement. `expected_sha256` binds UPM publishing to a previously reviewed tarball when provided.

### Interpreting manual verification

The default Unity Tests matrix keeps the project patch and 6000.3.30f1. Run
`gh workflow run unity-tests.yml --ref develop -f suite=baseline` for
6000.0.85f2 separately or use `-f suite=current` for 6000.3.30f1 alone. The suite requires one fresh NUnit report per job and
checks test identities, counters and results with `scripts/ci/check_results.py`.
The License job checks presence only. Confirm activation in the Editor job.

The release installation matrix uses **6000.0.85f2** and **6000.3.30f1**.
The project patch 6000.0.87f1 requires XLTS entitlement and remains a
separate project check. Neither baseline coverage nor a license presence
check establishes that the XLTS Editor ran.

Run `gh workflow run unity-tests.yml --ref develop -f suite=package` to
rehearse installation using the Linux-only fixture. The same reusable
workflow consumes the complete archive on Release. It checks the digest,
creates a fresh consumer per Editor and test mode, validates the UPM lock
and compares installed files with the archive before accepting the XML.
Retain the artifact ID, archive digest and all four XML reports separately
for each run. A fixture cannot establish the contents of the final tarball.

WebGL deployment is opt-in. Use `-f deploy=false -f unityVersion=6000.3.19f1`
and repeat with `6000.5.11f1`. Both archives are staged. The job checks
the Player DAG and the toolchain in the actual build image. The webgl-build artifact excludes the analysis model.
The browser job and any explicitly requested Pages job restore the pinned
model and verify its digest before serving the site.

The Unity IL2CPP workflow defaults to all three targets. To isolate runner
capacity failures, select `targets=linux-windows` and `targets=macos` on
the same reviewed revision with the same Editor version. Collect both
results. The macOS job runs the five offline model checks and the temperature
case on the build host before uploading the model-free build.
