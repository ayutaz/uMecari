# CI setup

This page describes the GitHub Actions workflows under `.github/workflows/`, the secrets
they need, and how to run them from the `gh` CLI.

## Workflows

| Workflow | File | Triggers | Runs on PRs | Needs Unity license |
|---|---|---|---|---|
| Native Build | `native-build.yml` | push/PR (native, scripts), manual, `workflow_call` | linux-x86_64, macos-arm64, windows-x64 | no |
| .NET Tests | `dotnet-tests.yml` | push/PR (Core, tests, native), manual | Ubuntu + native-backed tests on Linux | no |
| Unity Tests | `unity-tests.yml` | push/PR, manual | EditMode + PlayMode on 6000.0 LTS | yes |
| Unity Build | `unity-build.yml` | push/PR, manual | StandaloneLinux64 + headless run | yes |
| Unity IL2CPP | `unity-il2cpp.yml` | push/PR (Unity, native), manual | Linux IL2CPP + headless run | yes |
| Compatibility | `compatibility.yml` | push/PR (native, scripts, golden), weekly, manual | yes | no |
| WebGL | `webgl.yml` | push/PR (Unity), manual | build + Playwright (no deploy) | yes |
| Benchmark | `benchmark.yml` | weekly (Mon 03:17 UTC), manual | no | no |
| Release | `release.yml` | tag `v*.*.*`, manual | no | optional (install test) |
| Unity License Check | `unity-license-check.yml` | `workflow_call` only | (used by the Unity workflows) | - |

On `main` and manual runs the matrices widen: .NET tests run on Ubuntu, Windows and
macOS; Unity tests add the latest 6000.3; Unity Build builds Windows, macOS, Android,
WebGL and iOS too; IL2CPP adds Windows and macOS; Native Build covers all five labels.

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
- The release install test is optional: without a license it is skipped with a warning
  and the draft release notes the skip in the run summary.

Workflows only use `pull_request` (never `pull_request_target`), so code from forks never
runs with secrets.

## Running workflows with gh

```sh
# Native libraries (all platforms, or a subset), optionally with the official CLI
gh workflow run native-build.yml
gh workflow run native-build.yml -f platforms=linux-x86_64,windows-x64 -f build_cli=true

gh workflow run dotnet-tests.yml
gh workflow run unity-tests.yml
gh workflow run unity-build.yml -f unityVersion=6000.3.30f1
gh workflow run unity-il2cpp.yml
gh workflow run compatibility.yml
gh workflow run benchmark.yml -f filter='*Analyze*'
gh workflow run webgl.yml -f deploy=false          # build + smoke only
gh workflow run release.yml -f version=1.0.0       # draft release
gh workflow run release.yml -f version=1.0.0 -f publish_upm_branch=true

# Follow and inspect
gh run list --workflow native-build.yml -L 5
gh run watch                       # pick a run interactively
gh run watch <run-id> --exit-status
gh run view <run-id> --log-failed
gh run download <run-id> -n native-linux-x86_64 -D build/native/linux-x86_64
gh run rerun <run-id> --failed
```

Tag-triggered release: bump `Packages/com.ayutaz.umecari/package.json`, commit, then
`git tag v1.0.0 && git push origin v1.0.0`. The workflow refuses to run if the tag and
`package.json` disagree, and it never publishes: review and publish the draft with
`gh release edit v1.0.0 --draft=false`.

## Artifacts

| Artifact | Producer | Content | Retention |
|---|---|---|---|
| `native-<label>` | Native Build (and every caller) | library, `build_info.json`, `SHA256SUMS` (+ `mecari_analyze_main` for linux-x86_64 with `build_cli`); `native-macos-universal` when both macOS slices are built | 30 d |
| `raw-native-<label>` | Native Build | unverified build output (internal hand-off) | 1 d |
| `dotnet-test-results-<os>`, `dotnet-native-test-results-<label>` | .NET Tests | TRX files | 14 d |
| `unity-test-results-<ver>-<mode>`, `unity-coverage-<ver>-<mode>` | Unity Tests | NUnit XML, coverage HTML/Cobertura | 14 d |
| `unity-build-<target>`, `unity-il2cpp-<target>` | Unity Build / IL2CPP | players | 7 d |
| `unity-smoke-*`, `unity-il2cpp-smoke-*` | Unity Build / IL2CPP | `smoke-result.json`, `player.log` | 14 d |
| `webgl-build`, `webgl-smoke` | WebGL | site, screenshot, console log | 7 / 14 d |
| `compatibility-report` | Compatibility | diff report | 30 d |
| `benchmark-results` | Benchmark | BenchmarkDotNet results | 90 d |
| `release-assets`, `upm-package`, `install-test-results` | Release | tgz, native zips, `SHA256SUMS` | 30 / 7 / 14 d |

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
| Native build | `.github/actions/build-native` (pymecari's toolchain recipe: `build/pymecari/scripts/ci/setup_toolchain.sh` + `install_bazelisk.py`, Bazel disk/repo caches) then `bash scripts/build_native.sh <label>` -> `build/native/<label>/` (`UMECARI_BUILD_CLI=1` also places `mecari_analyze_main`, Linux only); Linux in pinned manylinux_2_28 images with `--config pymecari_static_cxx` |
| Native smoke | `bash scripts/smoke_native.sh <dir with library> <model>` (exports + `python3 -I scripts/compat/smoke.py`) |
| Install into package | `bash scripts/install_native.sh <label> build/native/<label>` (copies `.meta` from `native/unity-meta/`); macOS uses `macos-universal` (lipo of both slices, made by `native-build.yml`) when both slices are built |
| Unity project | repository root (`projectPath: .`) |
| Unity build method | `UMecari.Editor.CI.BuildScript.Build`, args `-umecariBackend Mono2x\|IL2CPP`, `-umecariWebGLCompression Disabled` |
| Player smoke | `-umecariSmoke -umecariModel <path> -umecariText <text> -umecariOut <json>`; JSON has `ok`, `isRealInference`, tokens/reading |
| WebGL smoke | console `UMECARI_SMOKE_OK ...` / `UMECARI_SMOKE_FAIL ...` or `#umecari-status[data-status=ok\|error]`; model at `StreamingAssets/uMecari/mecari_prons_pitch.bin.xz` |
| Unity test model | `-umecariTestModelDir /github/workspace/build/models` |
| .NET native tests | `UMECARI_NATIVE_LIB`, `UMECARI_TEST_MODEL_DIR`, `UMECARI_REQUIRE_NATIVE=1` (fail instead of ignore) |
| Compatibility | `python3 -I scripts/compat/compare.py --lib --cli --model --report --json` for readings, readings_pitch, prons, prons_pitch; library + CLI from `native-build.yml` (`build_cli: true`, linux-x86_64, manylinux_2_28; the CLI does not build on macOS) |
| Benchmarks | first `.csproj` under `benchmarks/` outside `benchmarks/compare/` (BenchmarkDotNet; `--filter --exporters github json --artifacts`); env `UMECARI_NATIVE_LIB`, `UMECARI_TEST_MODEL_DIR` |
| Release | `Packages/com.ayutaz.umecari/{LICENSE.md, Third Party Notices.md}`, `.meta` for every packaged file |

## Pinned versions

All actions are pinned to full commit SHAs (version in a trailing comment); Dependabot
(`.github/dependabot.yml`) proposes updates weekly. Unity versions: `6000.0.87f1` (LTS)
and `6000.3.30f1`. When bumping, check that GameCI publishes images for the version:

```sh
curl -s "https://hub.docker.com/v2/repositories/unityci/editor/tags?page_size=100&name=ubuntu-6000.0." | jq -r '.results[].name' | sort -V | tail
```

Run `actionlint` after editing any workflow.
