# Release checklist (manual checks)

Use the same draft bytes for all checks. [CI setup](CI_SETUP.md) distinguishes
hosted tests of development sources from the install tests of the complete
release archive. Record artifact IDs, hashes and the source SHA before testing.

**Check the draft archives before testing.** Use a new output directory. Set
SOURCE_SHA to the full source tag commit. The UPM distribution has a different commit.

```sh
python3 -IB scripts/ci/audit_assets.py "$ASSETS" "$VERSION" "$OUT" --source "$SOURCE_SHA"
```

Starting with 0.1.0 each native ZIP must include `LICENSE.md` and
`Third Party Notices.md` in its inner checksums. Their bytes must match the
UPM tarball. The two historical previews lack this requirement. Verify actual
linked dependencies separately, including toolchain runtimes on each target.

**What to run**

- Run the players (§3–§6) from the draft, including both WebGL toolchains.
  Development CI runs such as the macOS IL2CPP smoke do not verify the draft.
- Confirm fresh installs (§7) for **6000.0.85f2 and 6000.3.30f1**. Check both
  EditMode and PlayMode, including every required native case. If the install job
  was skipped, run §2 and §7 on both versions. Verify existing settings and
  corrections after an upgrade from the published preview.
- Record the separate 6000.0.87f1 project check as unverified if XLTS
  entitlement is unavailable. The minimum Unity version remains 6000.0.

**Order before publishing**

1. Tag → `release.yml` creates the draft ([DISTRIBUTION.md](DISTRIBUTION.md#release-flow)).
2. Run the checks below with the draft's artifacts and record the results (OS, CPU, Unity version,
   backend, pass / fail) in the draft body. Never mark a check as passed that was not run; write
   "not run" instead.
3. **Put the `upm` branch in place** if the release should be installable from a Git URL: run
   `upm-publish.yml` (`gh workflow run upm-publish.yml -f version=X.Y.Z -f source=release`). It takes
   the `.tgz` checked here from the release (or, with `source=run` and `run_id`, from the release
   run's `release-assets` artifact), verifies it against `SHA256SUMS` and pushes its content
   unchanged to the `upm` branch and tag `upm/vX.Y.Z`, without rebuilding and without touching the
   release ([DISTRIBUTION.md](DISTRIBUTION.md#release-flow)). Do not use a manual `release.yml` run
   with `publish_upm_branch=true` for this: it rebuilds and replaces the draft's assets, so the
   artifacts checked here would no longer be the ones shipped. (✅ first used for `v0.1.0-preview.2`, run 49748709586; `v0.1.0-preview.1`'s `upm` branch was pushed by hand.)
4. Run the Git URL form of §7 against GitHub.
5. Publish the draft (`gh release edit vX.Y.Z --draft=false`, plus `--prerelease` for `-preview`).

**Contents:** [Pass criteria](#pass-criteria-every-check) · [1. Preparation](#1-preparation) ·
[2. Editor tests](#2-editor-tests-with-the-real-models) · [3. macOS player](#3-macos-standalone-player-mono) ·
[4. iOS Simulator](#4-ios-il2cpp-player-in-the-ios-simulator) · [5. Android emulator](#5-android-il2cpp-player-on-an-arm64-emulator) ·
[6. WebGL](#6-webgl-player-in-headless-chrome) · [7. Install the release](#7-install-the-release-tarball-into-a-fresh-project) ·
[Last run](#last-run-v010-preview2-2026-12-16) · [`v0.1.0-preview.1`](#last-run-v010-preview1-2026-12-15--2026-12-16)

## Candidate record

Follow [the matrix](VALIDATION.md) in addition to every check below. Preserve the source and distribution commits, native pins, model digests, release run and attempt, asset IDs, byte sizes and checksums outside the draft. Verify every required test identity and count against a reviewed list. Reject zero results, skips, compiler errors and stale logs. Compare the extracted native files against the corresponding ZIPs. Recheck immutable bytes immediately before publication. Stop for a changed digest, a missing license notice or a missing required target.

## Pass criteria (every check)

- Editor tests: **0 failed and 0 skipped / ignored**, and every `NativeBackendTests` case
  `Passed`. A missing native library or model makes those tests *skipped*, which is a failure here.
- Players: the smoke report has `"ok": true`, `"isRealInference": true`, `"backend": "native"`
  (`"webgl"` for WebGL), `"model": "prons_pitch"` and `"pronunciation": "きょーわいーてんきですね"`
  for `今日はいい天気ですね。`.
- `MockBackend` must never appear: `isRealInference` false is a failure, whatever else passed.

## 1. Preparation

Paths below are relative to a checkout of the release commit. Use a separate checkout (for example
`git worktree add ../umecari-release vX.Y.Z`) because opening the project with another Unity
version rewrites `ProjectSettings/ProjectVersion.txt` and `Packages/packages-lock.json`.

Run one Unity Editor at a time: two editors (different versions) started at the same moment failed
the licensing-client handshake on the maintainer Mac. Start the next one after the first has
initialized its license, or run the versions one after the other.

```bash
# Unity editors: the LTS line of the release (6000.0.87f1) and the latest 6000.x you support,
# with the iOS, Android and WebGL modules. UNITY = the editor binary, e.g.
#   macOS: /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity
UNITY=<path to the Unity editor binary>

# Native libraries (or download the release's umecari-native-<label>-vX.Y.Z.zip files)
bash scripts/build_native.sh macos-arm64
bash scripts/build_native.sh macos-x86_64
bash native/mobile/build_mobile.sh ios        # see docs/MOBILE.md
bash native/mobile/build_mobile.sh android

# Models (sha256 must match)
mkdir -p build/models
for f in mecari_prons_pitch.bin.xz mecari_readings.bin.xz; do
  curl -fsSL -o "build/models/$f" "https://github.com/google/mecari/releases/download/models-20261212/$f"
done
cat > build/models.sha256 <<'EOF'
43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3  mecari_prons_pitch.bin.xz
2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca  mecari_readings.bin.xz
EOF
(cd build/models && shasum -a 256 -c ../models.sha256)

# Install the plugins into the package (git-ignored on main/develop)
mkdir -p build/native/macos-universal   # universal dylib, so §3 can also run the x86_64 slice
lipo -create build/native/macos-arm64/libmecari_capi.dylib build/native/macos-x86_64/libmecari_capi.dylib \
  -output build/native/macos-universal/libmecari_capi.dylib
bash scripts/install_native.sh macos-universal build/native/macos-universal
bash scripts/install_native.sh ios-arm64 build/native/ios-arm64
bash scripts/install_native.sh ios-simulator-arm64 build/native/ios-simulator-arm64
bash scripts/install_native.sh android-arm64 build/native/android-arm64

# Every library must reproduce tests/golden byte for byte (4 models × 391 sentences at pin b481dc9;
# checked here with prons_pitch, as in CI)
python3 -I scripts/compat/check_golden.py --lib build/native/macos-universal/libmecari_capi.dylib \
  --models-dir build/models --models prons_pitch
```

To check an NUnit result file (used in §2 and §7):

```bash
python3 -I - build/results/PlayMode.xml <<'PY'
import sys, xml.etree.ElementTree as ET
cases = list(ET.parse(sys.argv[1]).getroot().iter("test-case"))
bad = [c.get("fullname") + ": " + c.get("result") for c in cases if c.get("result") != "Passed"]
native = [c for c in cases if ".NativeBackendTests." in c.get("fullname", "")]
print(f"{len(cases)} cases, {len(bad)} not passed, NativeBackendTests {len(native)}")
print("\n".join(bad))
sys.exit(1 if bad or (sys.argv[1].endswith("PlayMode.xml") and not native) else 0)
PY
```

## 2. Editor tests with the real models

For each Unity version:

```bash
mkdir -p build/results
for mode in EditMode PlayMode; do
  "$UNITY" -batchmode -nographics -projectPath "$PWD" \
    -runTests -testPlatform "$mode" -testResults "$PWD/build/results/$mode.xml" \
    -umecariTestModelDir "$PWD/build/models" -logFile "$PWD/build/results/$mode.log"
done
```

Pass: both result files pass the check above (0 not passed, `NativeBackendTests` present and
`Passed`).

## 3. macOS standalone player (Mono)

```bash
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget OSXUniversal \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend Mono2x \
  -customBuildPath "$PWD/build/players/macos/uMecariDemo.app" -logFile "$PWD/build/players/macos-build.log"

app="$PWD/build/players/macos/uMecariDemo.app/Contents/MacOS/uMecariDemo"
for arch in arm64 x86_64; do   # x86_64 runs under Rosetta and needs the universal dylib
  arch -"$arch" "$app" -batchmode -nographics -logFile - \
    -umecariSmoke -umecariModel "$PWD/build/models/mecari_prons_pitch.bin.xz" \
    -umecariText 今日はいい天気ですね。 -umecariOut "$PWD/build/players/macos-$arch.json"
  cat "$PWD/build/players/macos-$arch.json"
done
```

Pass: exit code 0 and the report meets the pass criteria (backend `native`).

## 4. iOS IL2CPP player in the iOS Simulator

Details and pitfalls: [MOBILE.md](MOBILE.md) §6.

1. The simulator plugin must be `ios-simulator-arm64` (CPU `ARM64Simulator`). Set
   `PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK` and
   `PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64` (Player
   Settings, or a temporary editor script that sets them and calls `BuildScript.Build`; do not
   commit it), then export the Xcode project:

   ```bash
   "$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget iOS \
     -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend IL2CPP \
     -customBuildPath "$PWD/build/players/ios-xcode" -logFile "$PWD/build/players/ios-build.log"
   ```

2. Build for the simulator, install and run:

   ```bash
   cd build/players/ios-xcode
   xcodebuild -project Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Release \
     -sdk iphonesimulator -destination "generic/platform=iOS Simulator" \
     -derivedDataPath "$PWD/dd" ARCHS=arm64 ONLY_ACTIVE_ARCH=YES CODE_SIGNING_ALLOWED=NO build
   xcrun simctl boot "<device>" || true
   xcrun simctl install "<device>" dd/Build/Products/Release-iphonesimulator/*.app
   data="$(xcrun simctl get_app_container "<device>" "<bundle id>" data)"
   cp ../../models/mecari_prons_pitch.bin.xz "$data/Documents/"
   SIMCTL_CHILD_UMECARI_SMOKE_MODEL="$data/Documents/mecari_prons_pitch.bin.xz" \
   SIMCTL_CHILD_UMECARI_SMOKE_OUT="$data/Documents/smoke.json" \
   SIMCTL_CHILD_UMECARI_SMOKE_TEXT=今日はいい天気ですね。 \
     xcrun simctl launch --console "<device>" "<bundle id>"
   cat "$data/Documents/smoke.json"
   ```

Pass: the report meets the pass criteria (backend `native`).

## 5. Android IL2CPP player on an arm64 emulator

Details and pitfalls: [MOBILE.md](MOBILE.md) §6.

```bash
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend IL2CPP \
  -customBuildPath "$PWD/build/players/android/uMecariDemo.apk" -logFile "$PWD/build/players/android-build.log"

# arm64 emulator (e.g. API 36) running; <pkg> = the application identifier of the APK
adb install -r build/players/android/uMecariDemo.apk
adb shell settings put secure immersive_mode_confirmations confirmed
adb shell mkdir -p /sdcard/Android/data/<pkg>/files
adb push build/models/mecari_prons_pitch.bin.xz /sdcard/Android/data/<pkg>/files/
adb shell chmod 0666 /sdcard/Android/data/<pkg>/files/mecari_prons_pitch.bin.xz
adb shell am start -n <pkg>/com.unity3d.player.UnityPlayerGameActivity \
  -e unity "'-umecariSmoke -umecariModel /sdcard/Android/data/<pkg>/files/mecari_prons_pitch.bin.xz -umecariOut /sdcard/Android/data/<pkg>/files/smoke.json'"
sleep 30
adb pull /sdcard/Android/data/<pkg>/files/smoke.json build/players/android-smoke.json
cat build/players/android-smoke.json
```

Pass: the report meets the pass criteria (backend `native`). A physical device (and a 16 KB-page
image) is better when available; record which one was used.

## 6. WebGL player in headless Chrome

Details: [WEBGL.md](WEBGL.md). The release `.tgz` ships both archives
(`Runtime/Plugins/WebGL/libmecari_capi_webgl_em3.a` for Unity 6000.0–6000.4,
`libmecari_capi_webgl_em4.a` for 6000.5+; `MecariWebGLPluginSelector` keeps the one of the editor's
line in the build). Build the player **from the tarball**, so that the check covers the archive as
shipped and the immutable-package path, in a copy of the project without the embedded package:

```bash
# The tarball and the WebGL zip of the draft release, both checked against its SHA256SUMS
c=build/webgl-consumer
rm -rf "$c" && mkdir -p "$c/Packages"
cp -R Assets ProjectSettings "$c/"               # demo scene, smoke runner, BuildScript, WebGL template
cp com.ayutaz.umecari-X.Y.Z.tgz "$c/Packages/"
jq '.dependencies["com.ayutaz.umecari"] = "file:com.ayutaz.umecari-X.Y.Z.tgz"' Packages/manifest.json > "$c/Packages/manifest.json"
mkdir -p "$c/Assets/StreamingAssets/uMecari"
cp build/models/mecari_prons_pitch.bin.xz "$c/Assets/StreamingAssets/uMecari/"

"$UNITY" -batchmode -nographics -quit -projectPath "$PWD/$c" -buildTarget WebGL \
  -executeMethod UMecari.Editor.CI.BuildScript.Build -umecariBackend IL2CPP -umecariWebGLCompression Disabled \
  -customBuildPath "$PWD/build/players/webgl" -logFile "$PWD/build/players/webgl-build.log"

# Provenance: the archive Unity used is the one in the release zip (build_info.json "sha256")
shasum -a 256 "$c"/Library/PackageCache/com.ayutaz.umecari*/Runtime/Plugins/WebGL/libmecari_capi_webgl_em3.a
unzip -p umecari-native-webgl-em3.1.38-vX.Y.Z.zip build_info.json | grep -E '"(sha256|pymecari_commit|emscripten)"'

python3 -m http.server 8080 --bind 127.0.0.1 --directory build/players/webgl &
```

Then load `http://127.0.0.1:8080/index.html` in headless Chrome / Chromium with Playwright and wait
for `UMECARI_SMOKE_OK` (or `#umecari-status[data-status=ok]`). The script in the "Run smoke test"
step of `.github/workflows/webgl.yml` does exactly that and asserts the report; run it with
`SITE`, `SHOT`, `LOG` and `REPORT` set and `GITHUB_STEP_SUMMARY=/dev/null`.

Pass: the report meets the pass criteria with backend `webgl`. Run it on 6000.0.87f1 and 6000.3.19f1
(em3) and on a 6000.5+ editor (em4). Check which archive was linked in
`Library/Bee/Player*.dag.json` (the link command is not in the build log): only `em3` up to 6000.4, only `em4`
from 6000.5.

✅ Run in this tarball form for `v0.1.0-preview.2` on 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1
([last run](#last-run-v010-preview2-2026-12-16)).
For a release without the archives (`v0.1.0-preview.1`), build the 3.1.38 archive and install it into
the package folder instead (`native/webgl/build_webgl.sh` + `native/webgl/install_webgl.sh` with
`UNITY_EMSCRIPTEN` set to the editor's `emscripten-version.txt`; [WEBGL.md §3](WEBGL.md#3-building)),
and build the repository project itself.

## 7. Install the release tarball into a fresh project

Use the `com.ayutaz.umecari-X.Y.Z.tgz` attached to the draft release (check it against the
draft's `SHA256SUMS`).

```bash
"$UNITY" -batchmode -nographics -quit -createProject "$PWD/build/consumer" -logFile "$PWD/build/consumer-create.log"
cp com.ayutaz.umecari-X.Y.Z.tgz build/consumer/Packages/
# In build/consumer/Packages/manifest.json add
#   "com.ayutaz.umecari": "file:com.ayutaz.umecari-X.Y.Z.tgz"   (dependencies)
#   "com.unity.test-framework": "1.4.6"                          (dependencies; -createProject does not
#                                                                 add it, and without it the package's
#                                                                 tests fail to compile. 6000.0 / 6000.3
#                                                                 resolve it to 1.6.0, 6000.5 to 1.7.0)
#   "testables": ["com.ayutaz.umecari"]                          (top level)
for mode in EditMode PlayMode; do
  "$UNITY" -batchmode -nographics -projectPath "$PWD/build/consumer" \
    -runTests -testPlatform "$mode" -testResults "$PWD/build/results/consumer-$mode.xml" \
    -umecariTestModelDir "$PWD/build/models" -logFile "$PWD/build/results/consumer-$mode.log"
done
```

Pass: 0 compile errors in the logs, and both result files pass the check in §1 (`NativeBackendTests`
present and `Passed`). Do this at least with the LTS editor (6000.0.87f1), which is the one the
release workflow's install test uses.

Git URL form (once the `upm` branch and `upm/vX.Y.Z` tag are on GitHub): the same steps without the
`cp`, with `"com.ayutaz.umecari": "https://github.com/ayutaz/uMecari.git#upm/vX.Y.Z"` (no `?path=`;
the package is at the root of the `upm` branch). Check that `Packages/packages-lock.json` records
`"source": "git"` for the package.

## Last run (`v0.1.0-preview.2`, 2026-12-16)

macOS 26.2, Apple M4 Max; the draft's assets (release run
[49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340), tag commit `7d20004`, every file
checked against its `SHA256SUMS`, native library `0.1.dev1+gb481dc9`); real models (all four in the Editor tests,
`prons_pitch` in the players). The release run's install test was skipped (no Unity license secret). This
release changed the packaging (WebGL archives in the package), so §6 and §7 were run from the release
`.tgz`; the players of §3–§5 were run on the same pin and the same native libraries on develop just before
the tag ([below](#checks-on-develop-after-the-release-2026-12-16)). After these checks the release was
published as a prerelease and `upm-publish.yml` created `upm/v0.1.0-preview.2`
([run 49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586)); then the Git URL form of §7 ran.
Every WebGL player printed `今日はいい天気ですね。` → `きょーわいーてんきですね`, accent phrases
今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL). Times are one smoke call.

| Check | Unity | Result |
|---|---|---|
| §7 `.tgz` (`file:`, lock `"source": "local-tarball"`) into a fresh project, real models | 6000.0.87f1 | ✅ EditMode 11/11, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` |
| §7 `.tgz` (`file:`) into a fresh project, real models | 6000.3.19f1 | ✅ same |
| §7 `.tgz` (`file:`) into a fresh project, real models | 6000.5.11f1 | ✅ same |
| §7 Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2` from GitHub (lock `"source": "git"`, hash `7879f2b`) | 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 | ✅ each: EditMode 11/11, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS`; installed dylib identical (SHA256) to the `.tgz`'s |
| §6 WebGL (IL2CPP, compression disabled) built from the `.tgz`, headless Chromium 160 (SwiftShader), 127.0.0.1 | 6000.0.87f1 (Emscripten 3.1.39-git) | ✅ only `libmecari_capi_webgl_em3.a` linked, SHA256 = the em3 zip's `build_info.json`; backend `webgl`, `isRealInference` true (9.5 ms); output 50,037,283 B |
| §6 same | 6000.3.19f1 (3.1.39-git) | ✅ only em3 linked, same SHA256 check; (9.2 ms); output 53,112,629 B |
| §6 same (*WebAssembly 2023* default on) | 6000.5.11f1 (4.0.20-git) | ✅ only `libmecari_capi_webgl_em4.a` linked, SHA256 = the em4 zip's `build_info.json`; (9.5 ms); output 54,249,377 B |

In every §7 run the installed macOS dylib had the SHA256 of the release's macos-universal zip (`649a7a51…`).
Not covered: Windows IL2CPP, Unity Editors on Windows / Linux, physical devices, browsers other than headless
Chromium, Unity 6000.4 / 6000.6+, the `file:` folder and `git+file://` install forms.

## Last run (`v0.1.0-preview.1`, 2026-12-15 / 2026-12-16)

macOS 26.2, Apple M4 Max; model `mecari_prons_pitch` (and `readings` for the Editor tests). Every check
ran on the current pin `b481dc9`: §2 (2026-12-15) with the locally built macos-arm64 library; §3–§7
(2026-12-16) with the libraries of the `v0.1.0-preview.1` release, then still a draft (release run
[49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506), every artifact checked against
its `SHA256SUMS`, `mecari_build_info` → `0.1.dev1+gb481dc9`), except §6, which used the locally built
3.1.38 archive from the same pin (19,217,190 B; both editors bundle Emscripten 3.1.39-git; that release
does not ship WebGL archives). The release run's own install test was skipped (no Unity license secret),
so §7 was run here. After these checks the `upm` branch was pushed by hand from the run's `upm-package`
artifact (identical to the `.tgz`; `upm-publish.yml` did not exist yet), the Git URL install was tested,
and the release was published as a prerelease on 2026-12-16.
Every player printed `今日はいい天気ですね。` → `きょーわいーてんきですね`, accent phrases
今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL); every build had 0 `error CS`. The analysis times
below are a single smoke-test call, not benchmarks.

| Check | Unity | Result |
|---|---|---|
| §2 Editor tests, real models, library from `b481dc9` | 6000.0.87f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` |
| §2 Editor tests, real models, library from `b481dc9` | 6000.3.19f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` |
| §3 macOS standalone player (Mono), universal dylib | 6000.0.87f1 | ✅ arm64 (5.1 ms) and x86_64 under Rosetta (42.0 ms): backend `native`, `isRealInference` true |
| §3 macOS standalone player (Mono), universal dylib | 6000.3.19f1 | ✅ arm64 (4.66 ms) and x86_64 under Rosetta (34.8 ms): backend `native`, `isRealInference` true |
| §4 iOS IL2CPP player, iOS Simulator (iPhone 17 Pro, iOS 26.0, arm64, Xcode 26.0.1), release `ios-simulator-arm64` `libmecari_capi.a` (19,527,728 B) | 6000.3.19f1 | ✅ backend `native`, `isRealInference` true (34.4 ms) |
| §5 Android IL2CPP player, arm64-v8a, emulator API 36 (4 KB pages), release `libmecari_capi.so` (3,974,112 B) | 6000.3.19f1 | ✅ backend `native`, `isRealInference` true (39.2 ms) |
| §6 WebGL player (IL2CPP), headless Chrome 159 (SwiftShader), served from 127.0.0.1 | 6000.0.87f1 | ✅ backend `webgl`, `isRealInference` true (11.2 ms); build output 49,933,363 B |
| §6 WebGL player (IL2CPP), headless Chrome 159 (SwiftShader), served from 127.0.0.1 | 6000.3.19f1 | ✅ backend `webgl`, `isRealInference` true (10.5 ms); build output 53,009,244 B |
| §7 `v0.1.0-preview.1` `.tgz` from the draft release (SHA256SUMS checked) into a fresh project, real models | 6000.0.87f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` |
| §7 `v0.1.0-preview.1` `.tgz` from the draft release (SHA256SUMS checked) into a fresh project, real models | 6000.3.19f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` |
| §7 Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` from GitHub into a fresh project, real models | 6000.0.87f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS`; lock file `"source": "git"`, installed dylib identical (SHA256) to the tested one |

Not covered by that run: physical devices, a 16 KB-page Android image, Windows / Linux players,
macOS IL2CPP, IL2CPP / devices on 6000.0, browsers other than headless Chrome, the Git URL install on
6000.3; the `file:` and `git+file://` install forms were last tried before `b481dc9`.

### Checks on develop after the release (2026-12-16)

Not a release run: develop `a6f81e1`, the repository project (embedded package), macOS 26.2, Apple M4 Max, the
same `v0.1.0-preview.1` libraries (macOS universal dylib sha256 `649a7a51…`), `prons_pitch`. Same output and
pass criteria as above; times are one smoke call.

| Check | Unity | Result |
|---|---|---|
| §2 Editor tests | 6000.3.19f1 | ✅ EditMode 11/11 (incl. `MecariWebGLPluginSelectorTests` 7/7), PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, 0 `error CS` |
| §2 Editor tests (first import with `-accept-apiupdate`: 0 `error CS`, 0 API Updater changes) | 6000.5.11f1 | ✅ EditMode 11/11, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 |
| §3 macOS standalone player, **IL2CPP** (`-umecariBackend IL2CPP`) | 6000.3.19f1 | ✅ arm64 (2.2 ms), x86_64 under Rosetta (4.2 ms) |
| §3 macOS standalone player, IL2CPP / Mono | 6000.5.11f1 | ✅ IL2CPP arm64 (2.2 ms) / x86_64 (4.1 ms); Mono arm64 (4.8 ms) / x86_64 (34.9 ms) |
| §6 WebGL, both archives installed, embedded package, headless Chromium 160 | 6000.3.19f1 | ✅ em3 only linked; backend `webgl` (10.1 ms) |
| §6 WebGL, both archives installed, embedded package, headless Chromium 160 | 6000.5.11f1 | ✅ em4 only linked, *WebAssembly 2023* on and off; backend `webgl` (7.9 / 8.6 ms) |
| Windows x64 Mono, Linux x86_64 Mono / IL2CPP players (built on macOS) | 6000.3.19f1 | ✅ run on `windows-2022` / `ubuntu-24.04` ([run 49732709768](https://github.com/ayutaz/uMecari/actions/runs/49732709768), [PLAYER_CHECKS.md](PLAYER_CHECKS.md#last-result)) |

Details: [STATUS.md](STATUS.md#later-runs-on-develop-2026-12-16), [WEBGL.md](WEBGL.md) §6.

## Desktop TRX verification for the packaged Linux library

The verify-package job supplies the extracted library path, five verified XZ analysis models and the real download flag. Run `bash scripts/ci/test_release_package.sh` in a fresh Linux checkout with the environment from that job. The missing-library case runs first in an isolated process. The desktop run excludes only this negative fixture. The two TRX files must have current timestamps, successful process exit, consistent counts and the reviewed (class, test name) identities in `scripts/ci/check_results.py`. An existing output directory fails the run.

To update the manifest after changing tests, review the added and removed cases against the declarations and both platforms' previous TRX files. The identity digest covers sorted pairs of class name (without assembly) and TRX testName serialized with Python json.dumps and ensure_ascii=True. Non-BMP test names can use literal characters or escaped UTF-16 pairs. Never regenerate the accepted values in the release workflow. Inspect `TestResults/release-package/{missing,desktop}/results.trx` separately. This gate covers the pinned desktop runtime. Experimental backends, Editor suites, actual Players and device runs have separate gates.

## Rehearse the exact desktop candidate before distribution

Use a new output directory per invocation. Run from the checkout matching the
archive with the verified preview assets and models-20261212. Set `SHA256` to
the **previously recorded** candidate digest. Keep the two archives separate.
The Windows upgrade check expects the same native plugins as preview.2.
For a native rebuild, review the plugin hashes and update the baseline first.

```sh
python -IB scripts/ci/rehearse_update.py --editor "$UNITY" --assets "$PREVIEW_ASSETS" \
  --model "$MODELS/mecari_prons_pitch.bin.xz" --tar "$TGZ" --sha256 "$SHA256" --out "$OUT/upgrade"
python -IB scripts/ci/scenario_scale.py --editor "$UNITY" --tar "$TGZ" \
  --sha256 "$SHA256" --models "$MODELS" --out "$OUT/scale"
python -IB scripts/ci/localization_player.py --editor "$UNITY" --out "$OUT/locale" --memory-cycles 16
```

Check the five package resolution stages, the unchanged old sample, and the
restored preview. Require a sparse 64-record checkpoint and identical review
output after restart. Inspect all 16 samples in `memory.json`. Repeat profiling
if the managed or Unity allocation series continues to grow. The Localization
probe uses checkout sources and a separate disposable development Player.
Keep these results separate from the draft installation tests. Supply
`expected_sha256` to the UPM workflow from the approved draft record.
