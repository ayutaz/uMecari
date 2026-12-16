# CI setup

This page describes the GitHub Actions workflows under `.github/workflows/`, the secrets
they need, and how to run them from the `gh` CLI. Every workflow runs on GitHub-hosted
runners; there is no self-hosted runner.

## CI design

CI is split by whether a job needs a Unity license:

- **License-free checks run on every push / PR** (path filters apply) and are the ones to make
  required in branch protection:
  - `dotnet format` and **.NET Tests (Linux)** (`dotnet-tests.yml`): `UMecari.Core` built with
    nullable warnings as errors, the NUnit suite, and the same suite against the real native
    library with the real models (`UMECARI_REQUIRE_NATIVE=1`).
  - **Unity Compile** (`unity-compile.yml`): license-free compile / package check of the Unity
    package, without starting the Unity Editor: jobs `Core (netstandard2.1, Unity defines)` and
    `Package layout and source rules`. Runs on every push / PR (no path filter, so it can be a
    required check). See the workflow header for exactly what it covers.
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
| EditMode / PlayMode tests (Unity glue: `UnityWebRequest`, StreamingAssets, lifecycle, native backend in the Editor) | — | Unity Tests (6000.0.87f1, 6000.3.30f1; fails if `NativeBackendTests` did not run) | 6000.0.87f1 and 6000.3.19f1: EditMode 4/4, PlayMode 34/34 |
| PluginImporter settings honoured by Unity (`.meta` per platform) | layout / `.meta` presence only (Unity Compile, Release verify-package) | player builds | all players below |
| Standalone players | — | Unity Build (Mono) and IL2CPP: Linux built **and run** headless; Windows / macOS build only | macOS Mono player run (6000.0.87f1 arm64 + x86_64 under Rosetta, 6000.3.19f1) |
| Android / iOS players | native libraries only (Native Mobile) | Unity Build: APK and Xcode project **build / export only** | IL2CPP players run in the iOS Simulator and on an arm64 Android emulator (6000.3.19f1) |
| WebGL player | WebGL archive + node smoke (Native WebGL) | WebGL: build + headless Chromium smoke (+ Pages deploy) | 6000.0.87f1 and 6000.3.19f1 builds in headless Chrome |
| Release tarball | Release `verify-package`: layout check + .NET tests against the packaged linux-x86_64 library | Release install test: fresh Unity project, EditMode + PlayMode | local `file:` / `git+file://` / `.tgz` installs (6000.3.19f1) |
| Physical devices | — | — | none tested |

"License-free CI" and "only with a Unity license" describe what the workflows are designed to do,
not results; see the state table below for what has actually run on GitHub.

## Workflows

| Workflow | File | Triggers | Needs Unity license |
|---|---|---|---|
| Native Build | `native-build.yml` | push/PR (native, scripts), manual, `workflow_call` | no |
| Native Mobile | `native-mobile.yml` | push (native) to main/develop, manual, `workflow_call` (used by Release and Unity Build) | no |
| Native WebGL | `native-webgl.yml` | push/PR (`native/webgl`, pin), manual, `workflow_call` (used by WebGL) | no |
| .NET Tests | `dotnet-tests.yml` | push/PR (Core, tests, native), manual | no |
| Unity Compile | `unity-compile.yml` | see the workflow file | no |
| Compatibility | `compatibility.yml` | push/PR (native, scripts, golden), weekly (Mon 04:17 UTC), manual | no |
| Benchmark | `benchmark.yml` | weekly (Mon 03:17 UTC), manual | no |
| Unity Tests | `unity-tests.yml` | **manual only** | yes (fails without) |
| Unity Build | `unity-build.yml` | **manual only** | yes (fails without) |
| Unity IL2CPP | `unity-il2cpp.yml` | **manual only** | yes (fails without) |
| WebGL | `webgl.yml` | **manual only** | yes (fails without) |
| Release | `release.yml` | tag `v*.*.*`, manual | optional (install test; reported as NOT run without it) |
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

### Current state (2026-12-15, release run 2026-12-16)

The runs below are on the current pin **`b481dc9`** (commit `ff728ea` unless noted, GitHub-hosted
runners). Results from the previous pin `09bec65` are kept where they are still the only data
(history).

| Workflow | State on GitHub Actions |
|---|---|
| .NET Tests | ✅ all jobs green on commit `ff728ea`, pin `b481dc9` ([run 49530651869](https://github.com/ayutaz/uMecari/actions/runs/49530651869)): `Test (ubuntu-24.04)` 2141 tests: 2094 passed, 47 skipped (no native library / models in that job), 0 failed; **Native-backed tests (linux-x86_64)** — the NUnit suite against the CI-built linux-x86_64 library with the real models — green, only the real-download test skipped. Previous pin `09bec65`, commit `6f04201` ([run 49497091090](https://github.com/ayutaz/uMecari/actions/runs/49497091090)): 1981 tests, 1934 passed / 47 skipped; native-backed 1979 passed / 2 skipped. The Windows / macOS matrix (`main` / manual) has not run yet. <!-- TODO(verify): .NET Tests on windows / macos runners and the macos-arm64 native-backed job --> |
| Unity Compile | ✅ green on commit `ff728ea` ([run 49530651853](https://github.com/ayutaz/uMecari/actions/runs/49530651853)): `Core (netstandard2.1, Unity defines)` and `Package layout and source rules`. No Unity Editor is started. |
| Native Build | ✅ pin `b481dc9`, commit `ff728ea` ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)): every default label built and verified — exactly the 12 `mecari_*` exports (strict on Linux too: no `__start_pb_defaults` / `__stop_pb_defaults` any more, the exception was removed), dependency check, real-model smoke via `scripts/compat/smoke.py`, and `scripts/compat/check_golden.py` (`prons_pitch` output byte-identical to `tests/golden/prons_pitch.jsonl`, **391/391** sentences on every label). Sizes: linux-x86_64 `libmecari_capi.so` 5,818,824 B and linux-aarch64 5,991,768 B (manylinux_2_28, both max `GLIBC_2.27` / `GLIBCXX_3.4.21`); windows-x64 `mecari_capi.dll` 4,761,088 B (clang-cl 22.1.3, static CRT); macos-arm64 5,177,128 B; macos-x86_64 5,399,384 B; `macos-universal` (lipo) 10,600,232 B (golden check on the arm64 slice). `build_info` reports `pymecari_native_version` = `0.1.dev1+gb481dc9` on every label. Opt-in windows-arm64 ✅ on the same pin, commit `6502d36` ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942)): 4,412,928 B, 12 exports, smoke OK, golden 359/359 (the corpus had 359 sentences at that commit, including `-5度`, `03-1234-5678` and `offset_change-014` / `015`). History: on the previous pin `09bec65` ([run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549), 359-sentence corpus) windows-x64 gave 354/359 identical because of the `subako_nlp` argument evaluation-order bug that affects only clang-cl (MSVC ABI) builds; pymecari `b481dc9` fixes it (`patches/0005`). |
| Compatibility | ✅ pin `b481dc9`, commit `ff728ea` ([run 49530652146](https://github.com/ayutaz/uMecari/actions/runs/49530652146), Linux x86_64): library vs the official CLI `mecari_analyze_main` on the 391-sentence corpus, all 4 models: 411 compared per model (CLI comparison units), 14 skipped by design (newline / empty), 0 differences; tokenization / pron / accent nucleus / phrase boundary / normalized text 411/411, `tokenization_exact` 409/411 (2 tolerated merges, as before). Previous pin `09bec65` ([run 49474627027](https://github.com/ayutaz/uMecari/actions/runs/49474627027)): 379 compared, 0 differences. |
| Native Mobile | ✅ pin `b481dc9`, commit `ff728ea` ([run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362)): the first build **without** the removed `0200` Android staging patch. `Android arm64-v8a`: ELF checks, all `LOAD` segments ≥ 16 KB aligned (static checks only; no emulator on CI). `iOS arm64 (device + simulator)`: `capi_smoke` in the iOS Simulator with the real model — `engine_create` 5039.5 ms, `analyze` 11.24 ms, 今日 → `^きょ!ー`. No device run and no Unity player on CI. |
| Native WebGL | ✅ pin `b481dc9`, commit `ff728ea` ([run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245)): `wasm32 (emscripten 3.1.38)` and `wasm32 (emscripten 4.0.19)` archives built (with both `subako_nlp` patches), node smoke test and the ICU `UCaseMap` symbol check (`UMecariUCaseMap`) green. |
| Benchmark | ⏳ no run yet. <!-- TODO(verify): run URL --> |
| Unity Tests, Unity Build, Unity IL2CPP, WebGL | ⏳ manual only; never run on GitHub. The Unity license secrets are not configured, so a manual run would fail in its `License` job by design. |
| Release | ✅ tag `v0.1.0-preview.1` (commit `5e64ed4`, pin `b481dc9`, [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)): `Verify version and licenses`, every native build / verify job (desktop labels incl. `macos-universal`, Android arm64-v8a, iOS device + simulator), `Package` and `Verify package (license-free)` green; draft release created with the `.tgz`, 11 native zips and `SHA256SUMS`. `Install test` **skipped** (no Unity license secret; the draft body says "Unity install test NOT run (no license)"); `Publish upm branch` skipped (not requested). The install test and the player checks were then run locally with the draft's artifacts ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)); the release was [published as a prerelease](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1) on 2026-12-16 with those assets unchanged. The `upm` branch and `upm/v0.1.0-preview.1` were pushed by hand from this run's `upm-package` artifact (a `publish_upm_branch` run, 49692675662, was started and cancelled before its release job). See [DISTRIBUTION.md](DISTRIBUTION.md). |

The rest of this page describes what the workflows are designed to do, not measured results.
Unity tests and players were run locally, not on CI (Unity 6000.3.19f1 and 6000.0.87f1 on macOS
arm64: Editor EditMode 4/4 and PlayMode 34/34 with the `b481dc9` library and real models; on
2026-12-16, with the `v0.1.0-preview.1` release libraries on `b481dc9`, macOS Mono players on
both editors, IL2CPP players in the iOS Simulator and an Android emulator on 6000.3.19f1, WebGL players
in a local headless Chrome on both editors, and the release `.tgz` installed into fresh projects; see
[RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md), [ROADMAP.md](ROADMAP.md)
and [WEBGL.md](WEBGL.md)). No Unity workflow has run on GitHub with the CI Unity versions
`6000.0.87f1` / `6000.3.30f1` yet.

### What "ran" means

The Unity Build and IL2CPP workflows write a table to the run summary that keeps
**built** and **ran** apart:

- StandaloneLinux64 (Mono and IL2CPP) is built **and executed** headless
  (`-batchmode -nographics`); the player analyzes `今日は良い天気ですね。` with the real
  `prons_pitch` model and CI asserts the result file.
- StandaloneWindows64, StandaloneOSX and Android (in `unity-build.yml`) are **build only**.
  iOS is an **Xcode project export only** (not compiled, not run).
- WebGL is built and executed in headless Chromium by `webgl.yml` (Playwright) only.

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
gh workflow run benchmark.yml -f filter='*Analyze*'

# Unity (manual only; fail in the License job until the Unity secrets are set)
gh workflow run unity-tests.yml
gh workflow run unity-build.yml -f unityVersion=6000.3.30f1
gh workflow run unity-il2cpp.yml
gh workflow run webgl.yml -f deploy=false          # build + smoke only
gh workflow run webgl.yml --ref main               # build + smoke + Pages deploy (deploy defaults to true)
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
never publishes: review and publish the draft with `gh release edit v0.1.0-preview.1 --draft=false`
(add `--prerelease` for `-preview` versions). The workflow creates the `upm` branch and `upm/v<version>`
tag only in a manual run with `publish_upm_branch=true`.

> **Prepare the `upm` branch before publishing.** A manual run with `publish_upm_branch=true` rebuilds
> every library and replaces the draft's assets (`gh release upload --clobber`), so the artifacts you
> checked by hand are no longer the ones shipped; after the release is published the workflow refuses
> to modify it, and the `upm-branch` job (it needs the release job) cannot run for that version any
> more. Either run it with `publish_upm_branch=true` **before** the manual checks, or, to ship the
> already-checked artifacts unchanged, push the `upm` branch by hand from the tag run's `upm-package`
> artifact with the same steps as the `upm-branch` job:
>
> ```bash
> gh run download <tag-run-id> -n upm-package -D <empty-dir>     # compare with the .tgz contents first
> git worktree add --orphan -b upm <wt>      # or: git worktree add -B upm <wt> origin/upm
> cp -a <empty-dir>/. <wt>/ && cd <wt> && git add -A
> git commit -m "upm: com.ayutaz.umecari X.Y.Z (from <tag commit>)"
> git tag -a upm/vX.Y.Z -m "com.ayutaz.umecari X.Y.Z for Git URL installs"
> git push origin upm && git push origin upm/vX.Y.Z
> ```
>
> `v0.1.0-preview.1` was shipped this way ([DISTRIBUTION.md](DISTRIBUTION.md)).

## Artifacts

| Artifact | Producer | Content | Retention |
|---|---|---|---|
| `native-<label>` | Native Build (and every caller) | library, `build_info.json`, `SHA256SUMS` (+ `mecari_analyze_main` for linux-x86_64 with `build_cli`); `native-macos-universal` when both macOS slices are built | 30 d |
| `raw-native-<label>` | Native Build | unverified build output (internal hand-off) | 1 d |
| `native-ios-arm64`, `native-ios-simulator-arm64`, `native-ios-xcframework`, `native-android-arm64` | Native Mobile (and Release, Unity Build) | `libmecari_capi.a` / `MecariCapi.xcframework` / stripped `libmecari_capi.so` + `symbols/`, `build_info.json`, `SHA256SUMS` | repository default |
| `native-webgl-em<version>`, `native-webgl-em<version>-log` | Native WebGL | `libmecari_capi_webgl.a`, `build_info.json`, `SHA256SUMS`; build log | 30 / 7 d |
| `dotnet-test-results-<os>`, `dotnet-native-test-results-<label>` | .NET Tests | TRX files | 14 d |
| `unity-test-results-<ver>-<mode>`, `unity-coverage-<ver>-<mode>` | Unity Tests | NUnit XML, coverage HTML/Cobertura | 14 d |
| `unity-build-<target>`, `unity-il2cpp-<target>` | Unity Build / IL2CPP | players | 7 d |
| `unity-smoke-*`, `unity-il2cpp-smoke-*` | Unity Build / IL2CPP | `smoke-result.json`, `player.log` | 14 d |
| `webgl-build`, `webgl-smoke` | WebGL | site, screenshot, console log | 7 / 14 d |
| `compatibility-report` | Compatibility | diff report | 30 d |
| `benchmark-results` | Benchmark | BenchmarkDotNet results | 90 d |
| `release-assets`, `upm-package`, `release-package-test-results`, `install-test-results` | Release | tgz, `umecari-native-<label>-v<version>.zip`, `SHA256SUMS`; staged package; TRX of the .NET tests against the packaged library; NUnit XML of the install test | 30 / 7 / 14 / 14 d |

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

  Caveat: the license-free workflows use path filters. A required check whose workflow was
  filtered out stays "Expected - waiting" (for example a docs-only PR never runs .NET Tests), so
  such PRs need an admin merge, or drop the filters from the workflows you make required.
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
