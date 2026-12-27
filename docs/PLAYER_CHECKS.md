# Player checks on GitHub-hosted runners (no Unity license)

How to run locally built **Windows and Linux Unity players** headless on GitHub-hosted runners with
the **Player Run** workflow (`.github/workflows/player-run.yml`).

Building a player needs the Unity Editor, so it needs a Unity license. Running a built player does
not. A maintainer builds the players on their own machine (e.g. the Mac used for
[RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)) and attaches them to a temporary **draft** release.
The workflow then downloads them on `windows-2022` / `ubuntu-24.04` and runs them.

## Last result

2026-12-16, [run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768): players built
with Unity 6000.3.19f1 on macOS 26.2 (Apple M4 Max) from `develop` `a6f81e1`, with the native libraries of
the `v0.1.0-preview.1` release (pymecari `b481dc9`, checked against its `SHA256SUMS`), model `prons_pitch`.

| Player | Runner (CPU as reported) | Smoke | Native library in the player |
|---|---|---|---|
| Windows x64 Mono | `windows-2022` (Windows Server 2022 10.0.20348, Xeon Platinum 8370C, 4 vCPU) | ✅ `isRealInference` true, backend `native` | `mecari_capi.dll` `9e0acc9e…`, `0.1.dev1+gb481dc9`, clang 22.1.3 |
| Linux x86_64 Mono | `ubuntu-24.04` (EPYC 7763, 4 vCPU) | ✅ | `libmecari_capi.so` `374bb6f9…`, `0.1.dev1+gb481dc9`, clang 22.1.8 |
| Linux x86_64 IL2CPP | `ubuntu-24.04` (Xeon 6975P-C, 4 vCPU) | ✅ | same `.so` |

All three: 今日はいい天気ですね。 → きょーわいーてんきですね, accent phrases 今日は (1, HLL), いい (1, HL),
天気ですね (1, HLLLLL). The bench pass (391 sentences × 3, 0 errors) also ran; its numbers come from
shared CI VMs and are not benchmark results.

The first attempt ([run 49728441281](https://github.com/ayutaz/uMecari/actions/runs/49728441281)) failed:
both Linux players crashed with SIGSEGV in `PlayerMain` right after loading the first scene (no X display,
`Selected window backend: (null)`), and the Windows job stopped before the player ran (a checksum
comparison bug in the workflow). The workflow now runs Linux players under `xvfb-run` and hashes files
via stdin; with that change all three passed.

This hosted run excluded Windows IL2CPP and both desktop Editors. [Local checks](VALIDATION.md) subsequently covered Windows Editor, Mono and IL2CPP on 6000.3.19f1. Linux Editor and Linux arm64 Player remain unverified.

## What runs where

| Player zip (asset name) | Runner | Notes |
|---|---|---|
| `umecari-player-windows-x64-mono-<unity>.zip` | `windows-2022` | Windows x64 Mono; can be built on a Mac with Windows Build Support (Mono) |
| `umecari-player-windows-x64-il2cpp-<unity>.zip` | `windows-2022` | Windows IL2CPP players are built on a Windows host (Unity does not build them from macOS) |
| `umecari-player-linux-x86_64-mono-<unity>.zip` | `ubuntu-24.04` | Linux x86_64 Mono |
| `umecari-player-linux-x86_64-il2cpp-<unity>.zip` | `ubuntu-24.04` | Linux x86_64 IL2CPP (from a Mac: Linux Build Support (IL2CPP) and the Linux cross toolchain package) |

`<unity>` is the editor version that built the player, e.g. `6000.3.19f1`. Other names are rejected.

Each run:

1. downloads the zip from the draft release (`Fetch` job) and checks it against the draft's
   `SHA256SUMS` (when that file exists, the zip must be listed in it);
2. downloads the model from the pinned google/mecari release and checks its SHA-256;
3. extracts the player (paths outside the folder, links and model files are rejected);
4. reads the SHA-256 and `mecari_build_info()` of the native library inside the player. That
   library is whatever was in `Packages/com.ayutaz.umecari/Runtime/Plugins` when the player was
   built, so the summary shows which pymecari pin the result belongs to;
5. runs `<player> -batchmode -nographics -logFile <log> -umecariSmoke -umecariModel <model>
   -umecariOut smoke.json` (on Linux under `xvfb-run`: without an X display the players crash at startup) (Assets/Demo/Scripts/MecariSmokeRunner.cs; sentence
   `今日はいい天気ですね。`), with a 10-minute timeout;
6. checks the report: `ok` and `isRealInference` true, backend `native`, ABI 1, the Unity version,
   platform and scripting backend equal to the asset name, and for `prons_pitch` the exact result
   `きょーわいーてんきですね` with accent phrases 今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL);
7. writes a job summary (OS, runner image, Unity version / backend, native build info, result) and
   uploads `smoke.json`, `player.log` and `native-info.json` as the artifact
   `player-run-<os>-<backend>-<unity>`.

The final **Report** job fails unless every planned player ran and passed: a skipped or missing run
is never shown as a pass.

With `bench=true` the same player call also gets
`-umecariBench tests/golden/test_sentences.tsv -umecariBenchIterations <N> -umecariBenchWarmup 1
-umecariBenchOut bench.json` (30-minute timeout). `bench.json` is uploaded with the other outputs.
These numbers come from shared CI VMs and are noisy: do not quote them as benchmark results
(see [BENCHMARKS.md](BENCHMARKS.md) for measured numbers and their environments).

## Step by step

### 1. Build the players (local, needs the Unity license)

Install the native libraries for the targets into the package first (git-ignored), e.g. from the
release's `umecari-native-linux-x86_64-vX.Y.Z.zip` / `umecari-native-windows-x64-vX.Y.Z.zip` or a
Native Build run (check them against `SHA256SUMS`):

```bash
bash scripts/install_native.sh linux-x86_64 build/native/linux-x86_64
bash scripts/install_native.sh windows-x64 build/native/windows-x64
```

Do not leave a model in `Assets/StreamingAssets/uMecari/` (the staging script refuses players that
contain one). Then build, for example on Unity 6000.3.19f1:

```bash
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Linux64 \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend Mono2x \
  -customBuildPath "$PWD/build/players/linux-mono/uMecariDemo.x86_64" -logFile "$PWD/build/players/linux-mono-build.log"

"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Linux64 \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend IL2CPP \
  -customBuildPath "$PWD/build/players/linux-il2cpp/uMecariDemo.x86_64" -logFile "$PWD/build/players/linux-il2cpp-build.log"

"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Win64 \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend Mono2x \
  -customBuildPath "$PWD/build/players/windows-mono/uMecariDemo.exe" -logFile "$PWD/build/players/windows-mono-build.log"
```

Check each build log for 0 `error CS`.

### 2. Stage the zips (local, nothing is uploaded)

```bash
bash scripts/ci/stage_player.sh --player-dir build/players/linux-mono   --os linux-x86_64 --backend mono   --unity 6000.3.19f1
bash scripts/ci/stage_player.sh --player-dir build/players/linux-il2cpp --os linux-x86_64 --backend il2cpp --unity 6000.3.19f1
bash scripts/ci/stage_player.sh --player-dir build/players/windows-mono --os windows-x64  --backend mono   --unity 6000.3.19f1
```

Each call writes `build/players/upload/umecari-player-<os>-<backend>-<unity>.zip`, updates
`build/players/upload/SHA256SUMS`, prints the SHA-256 of the native library inside the player, and
prints the `gh` commands for the next steps. It fails if the player contains `*.bin` / `*.bin.xz`
files, has no native library, or the backend does not match the build. IL2CPP
`*_BackUpThisFolder_ButDontShipItWithYourGame` / `*_BurstDebugInformation_DoNotShip` folders are left
out. Options: `--tag` (default `player-check-<today>`), `--out-dir`, `--repo`, `--ref`, `--model`.

### 3. Draft release, upload, run (printed by the script; run them yourself)

```bash
gh release create player-check-20261216 --repo ayutaz/uMecari --draft \
  --title 'Player check player-check-20261216 (temporary draft, delete after use)' --notes '...'
gh release upload player-check-20261216 --repo ayutaz/uMecari --clobber build/players/upload/*.zip build/players/upload/SHA256SUMS
gh workflow run player-run.yml --repo ayutaz/uMecari --ref develop \
  -f release_tag=player-check-20261216 -f model=prons_pitch -f bench=false
```

- The tag name must start with `player-check-`, and the release must be a **draft**; the workflow
  refuses anything else. A draft release is visible only to people with write access and creates no
  git tag. Never publish it.
- `assets` (optional): comma-separated zip names; empty runs every `umecari-player-*.zip` in the
  draft.
- `model`: `prons_pitch` (default), `prons`, `readings_pitch` or `readings`. Exact expected values
  exist only for `prons_pitch`; the others get the generic checks.
- `bench` / `bench_iterations` (1–99, default 5): see above.
- A `workflow_dispatch` workflow can be started only once the file exists on the default branch
  (`main`); `--ref` then selects the branch whose workflow file and scripts are used.

### 4. Delete the draft (required)

```bash
gh release delete player-check-20261216 --repo ayutaz/uMecari --yes
```

### 5. Record the result

Record the result in [STATUS.md](STATUS.md) only from a run that passed, with OS, runner image,
Unity version, scripting backend, the native build info from the summary, and the run URL.

## Permissions and safety

- Workflow default: `contents: read`. Only the `Plan` and `Fetch` jobs get `contents: write`,
  because the GitHub API shows draft releases and their assets only to tokens with write access.
  `Fetch` downloads the zip and hands it to the `Run` job as a short-lived artifact; the job that
  executes the player has a read-only token. The workflow does not create, edit, upload to or
  delete releases.
- Inputs are checked with strict patterns and passed to scripts through environment variables.
- Models are never uploaded: the staging script and the workflow both reject player zips that
  contain `*.bin` / `*.bin.xz`; the workflow downloads the model from google/mecari and checks its
  SHA-256 (same cache key as the other workflows).
- Helpers: `scripts/ci/player_run.py` (plan / extract / native-info / check-smoke / bench-summary /
  summary; `python3 -I scripts/ci/player_run.py self-test` runs its negative controls) and
  `scripts/ci/stage_player.sh`.

## Six offline cases on hosted Linux and macOS

Use this opt-in mode of Player Run for a **reviewed** temporary draft.
It executes a prebuilt Player. It cannot validate either host's Editor.
Stage Linux Mono and IL2CPP separately. A Windows build of the macOS
Mono Player does not cover macOS IL2CPP. Use a Mac for the latter.

From the repository root, point PLAYER at a fresh build directory containing
one Linux executable or one top-level .app. Use a new empty directory for
STAGING. Set OS to linux-x86_64 or macos-arm64, BACKEND to mono or il2cpp
and UNITY to the exact patch. Run the two commands for each build.

~~~sh
ZIP="umecari-player-$OS-$BACKEND-$UNITY.zip"
python3 -IB scripts/ci/desktop_suite.py stage "$PLAYER" "$STAGING/$ZIP" >> "$STAGING/SHA256SUMS"
~~~

Check the files in each archive for private paths, data and credentials.
Verify the bundled native plugin against the package, and check every digest
against its ZIP. Record the SHA-256 of SHA256SUMS separately. Upload only
these reviewed files to the authorized player-check draft. Select the trusted
workflow ref and supply the recorded digest as desktop_sha256. Leave model
and bench at their defaults. An empty digest selects the original
single-model workflow, which transfers ZIPs through Actions artifacts.

~~~sh
gh workflow run player-run.yml --ref "$REF" -f release_tag="$DRAFT" -f desktop_sha256="$DIGEST"
~~~

Each hosted runner downloads directly from the draft. This job needs contents
write access to read drafts. Checkout does not persist credentials and only the
download shell step receives GH_TOKEN. The suite starts with a cleared
environment, checks the pinned manifest and Player, verifies the five model
hashes from the SDK catalog, and runs the weather and negative temperature
cases offline. It leaves no Player archive or raw Player log in Actions
artifacts. Use only trusted builds. The digest ties results to reviewed bytes
and cannot establish the trustworthiness of the original build.

Collect the run ID, attempt, commit, DESKTOP_HOST and six DESKTOP_PASS
lines per asset, then check the Report job. Review macOS architecture,
signature and Gatekeeper results separately from functional execution.
Successful execution alone does not demonstrate notarization.
Keep the verified ZIPs and results locally before removing only the
authorized temporary draft. Repeat with the actual release payload.
