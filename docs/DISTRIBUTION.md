# Distribution of uMecari (native binaries)

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

How uMecari's per-platform native libraries (`mecari_capi`) reach users, and why it is done this
way. The libraries are built by CI from [pymecari](https://github.com/ayutaz/pymecari)'s native
layer at the commit pinned in `native/upstream/PYMECARI` — the same binary and C ABI as pymecari's
Python wheels ([BUILDING.md](BUILDING.md)). Models are **never** shipped with the package; they are
downloaded from the official Mecari release and checked by SHA256, or supplied by the app
([MODELS.md](MODELS.md)).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

**Contents**

1. [How to install](#1-summary-how-to-install)
2. [Options considered](#2-options-considered)
3. [Decision and release flow](#3-decision) — [what a release contains](#platforms-in-a-release),
   [the `v0.1.0-preview.1` release](#the-v010-preview1-release)
4. [Provenance and verification](#4-provenance-and-verification)
5. [Licenses in the distributed package](#5-licenses-in-the-distributed-package)

---

## 1. Summary (how to install)

| Source | Binaries included | Status |
|---|---|---|
| Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2` (`upm` branch / `upm/vX.Y.Z` tag) | Yes (desktop + Android + iOS; WebGL archives from `0.1.0-preview.2` on, see [below](#platforms-in-a-release)) | ✅ `upm/v0.1.0-preview.2` installed from GitHub into fresh Unity 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1 projects (macOS, real models). Windows x64 6000.3.19f1 Editor and Mono consumer verified. Linux Editor pending |
| GitHub Release `com.ayutaz.umecari-X.Y.Z.tgz` (Package Manager > **+** > *Add package from tarball...*) | Yes | ✅ [`v0.1.0-preview.2`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.2) (pre-release); installed into 6000.0.87f1, 6000.3.19f1 and 6000.5.11f1 (macOS), including a WebGL build from it. Windows x64 6000.3.19f1 Editor and Mono consumer verified. Linux Editor pending |
| Git URL of the source tree `...uMecari.git?path=/Packages/com.ayutaz.umecari` (`main`) or `#vX.Y.Z` | **No** | Works only after you build and install the natives yourself ([BUILDING.md](BUILDING.md)) |
| OpenUPM | — | ⏳ |

> **Git URL form.** The package sits at the **root** of the `upm` branch, so the URL has **no**
> `?path=` part: `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.2`. The form
> `...uMecari.git?path=/Packages/com.ayutaz.umecari#upm/v0.1.0-preview.2` does not resolve. Keep
> README / README_ja in sync with this URL.

`main` and `develop` never contain binaries: `Packages/com.ayutaz.umecari/Runtime/Plugins/**` is
gitignored there, and `scripts/install_native.sh` fills it locally or in CI.

---

## 2. Options considered

1. **Commit binaries to `main`.** Every native rebuild adds several MB per platform to history.
2. **Binaries only on release tags / a `upm` branch, built by CI.** Source branches stay
   source-only; CI builds, verifies and commits the staged package to an orphan `upm` branch and
   tags `upm/vX.Y.Z`.
3. **Editor-time setup download.** The package ships without binaries; an Editor script
   downloads the right library on first import.
4. **Separate binary package** (e.g. `com.ayutaz.umecari.native`) that the main package depends on.
5. **OpenUPM** (scoped registry, built from Git tags).
6. **GitHub Release assets**: `.tgz` (UPM tarball) and/or `.unitypackage`.

In this table ✅ / ⚠️ / ❌ mean *advantage / caveat / drawback*, not the verification legend.

| Criterion | 1. Binaries on main | 2. `upm` branch + tags (CI) | 3. Editor download | 4. Separate binary pkg | 5. OpenUPM | 6. Release `.tgz` |
|---|---|---|---|---|---|---|
| Repo size / history | ❌ grows with each rebuild | ✅ only on `upm` (one commit per release) | ✅ none | ⚠️ depends on where pkg 4 lives | ✅ (uses tags) | ✅ none (assets) |
| Install friction | ✅ Git URL | ✅ Git URL with tag | ⚠️ extra step, network at import | ⚠️ two packages to keep in sync | ✅ registry, versions | ⚠️ manual download, file path in manifest |
| Reproducibility / provenance | ⚠️ binaries can drift from source | ✅ CI-built, `build_info.json` + `SHA256SUMS`, tag ↔ source commit | ⚠️ download must be pinned and hash-checked | ✅ if CI-built | ✅ (same content as tag) | ✅ CI-built, SHA256SUMS |
| Offline / air-gapped | ✅ | ✅ | ❌ needs network at import | ✅ | ⚠️ registry access | ✅ |
| Security | ⚠️ hard to review binary diffs in PRs | ✅ binaries never come from PRs | ❌ executes downloaded code at import; violates "no network at import" | ✅ | ✅ | ✅ |
| CI / IL2CPP / build servers | ✅ | ✅ | ❌ headless / import-order issues | ✅ | ✅ | ✅ |

**Git LFS must not be used.** The Unity Package Manager clones Git URL dependencies without
reliably fetching LFS objects, so users would get LFS pointer files instead of libraries. Keep
binaries as plain Git blobs (each well under GitHub's 100 MB limit; the release workflow refuses
files over 95 MB).

---

## 3. Decision

**Options 2 + 6**, with 5 later. `.unitypackage` is not produced; OpenUPM is ⏳ after the first
stable release.

### Release flow

1. **Tag** `vX.Y.Z` (equal to `package.json`'s version). `.github/workflows/release.yml` then:
   - builds and verifies the desktop libraries (`native-build.yml`: exports, dependencies, real-model
     smoke, golden check), the mobile libraries (`native-mobile.yml`: `android-arm64`, `ios-arm64`,
     `ios-simulator-arm64`) and the WebGL static archives (`native-webgl.yml`: Emscripten 3.1.38 and
     4.0.19, node smoke with the real model, exported symbols, `UCaseMap` check),
   - re-checks every artifact's `SHA256SUMS`, stages the package with `scripts/install_native.sh` and
     `native/webgl/install_webgl.sh` (only after each WebGL `build_info.json` names the pinned pymecari
     commit, ABI 1, exactly its Emscripten release and the archive's SHA256), zips each platform
     (`umecari-native-<label>-vX.Y.Z.zip`, including `umecari-native-webgl-em3.1.38-…` and
     `…-webgl-em4.0.19-…`; Android debug symbols go only into the zip) and runs `npm pack` →
     `com.ayutaz.umecari-X.Y.Z.tgz`, checking its contents (every plugin including both WebGL
     archives, `LICENSE`, third-party notices, no debug symbols),
   - **`verify-package`** (license-free, always runs): extracts the `.tgz`, checks the layout with
     `scripts/ci/check_unity_package.py`, and runs the .NET tests with `UMECARI_REQUIRE_NATIVE=1`
     against the linux-x86_64 library **taken from the tarball**, with the real models,
   - **install test** (only with a Unity license): a fresh Unity `6000.0.87f1` project,
     `testMode: all`, real models; it **fails** if no `NativeBackendTests` ran or any did not pass.
     Without a license it does not run, and the run summary and the draft body say
     **"Unity install test NOT run (no license)"**,
   - creates a **draft** GitHub Release with the `.tgz`, the native zips and `SHA256SUMS`.
2. **Manual checks.** A maintainer runs [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) with the
   draft's artifacts (players, devices, WebGL; and the install test when the draft says it did not run).
3. **`upm` branch** from the checked tarball: run **`upm-publish.yml`** (see below).
4. **Publish** the draft (`--prerelease` for `-preview` versions).

> **Publish the `upm` branch from the release's own tarball, without rebuilding.**
> - `.github/workflows/upm-publish.yml` (manual: `version`, `source` = `release` | `run`, `run_id`)
>   downloads `com.ayutaz.umecari-X.Y.Z.tgz` + `SHA256SUMS` from the GitHub release `vX.Y.Z` (draft
>   or published) or from the `release-assets` artifact of a successful `release.yml` run that built
>   the tag commit, checks the tarball against its `SHA256SUMS` entry, extracts it into an empty
>   directory, checks name / version / native plugins and `check_unity_package.py` (as of the tag),
>   and commits the extracted `package/` **as-is** to the `upm` branch with the annotated tag
>   `upm/vX.Y.Z` (`scripts/ci/publish_upm_branch.sh`; plain push, never `--force`; it fails if the
>   tag exists). It never modifies the release. So the Git URL install gets exactly the files that
>   were checked by hand. It does not depend on the release being a draft.
>   ✅ Used for `v0.1.0-preview.2` ([run 49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586),
>   `source=release`, after the release was published): `upm` moved `34ec9e7` → `7879f2b` without a
>   force push, tag `upm/v0.1.0-preview.2`; its tree is identical, file by file, to the released `.tgz`
>   (197 entries).
> - Do **not** use a manual `release.yml` run with `publish_upm_branch=true` for a release that was
>   already checked: it **rebuilds everything** and replaces the draft's assets
>   (`gh release upload --clobber`). Once a release is published, `release.yml` refuses to touch it,
>   so its `upm-branch` job cannot run for that version. Commands:
>   [CI_SETUP.md](CI_SETUP.md#running-workflows-with-gh).

Preconditions checked by the workflow: `package.json` name / version equal the tag, `LICENSE` at
the repository root, `LICENSE.md` (Apache-2.0) and third-party notices in the package, `.meta` files
for every packaged asset (immutable packages ignore assets without `.meta`).

### Platforms in a release

`release.yml` stages `INSTALL_LABELS` = `macos-universal linux-x86_64 windows-x64 android-arm64
ios-arm64 ios-simulator-arm64` and, from `v0.1.0-preview.2` on, both WebGL archives
(`WEBGL_EMSCRIPTEN` = `3.1.38 4.0.19`):

| Plugin in the package | Path | Size in `v0.1.0-preview.1` (bytes) |
|---|---|---:|
| macOS universal (arm64 + x86_64, `lipo`) | `Plugins/macOS/libmecari_capi.dylib` | 10,600,232 |
| Linux x86_64 (manylinux_2_28, needs at most `GLIBC_2.27`) | `Plugins/Linux/x86_64/libmecari_capi.so` | 5,818,824 |
| Windows x64 (clang-cl, static CRT) | `Plugins/Windows/x86_64/mecari_capi.dll` | 4,761,088 |
| Android arm64-v8a | `Plugins/Android/arm64-v8a/libmecari_capi.so` | 3,974,112 |
| iOS device (CPU `ARM64`) | `Plugins/iOS/libmecari_capi.a` | 19,541,728 |
| iOS Simulator (CPU `ARM64Simulator`) | `Plugins/iOS/Simulator/libmecari_capi.a` | 19,527,728 |
| WebGL, Emscripten 3.1.38 (Unity 6000.0–6000.4) | `Plugins/WebGL/libmecari_capi_webgl_em3.a` | not in `v0.1.0-preview.1` |
| WebGL, Emscripten 4.0.19 (Unity 6000.5+) | `Plugins/WebGL/libmecari_capi_webgl_em4.a` | not in `v0.1.0-preview.1` |

- The whole `.tgz` is 24,234,384 bytes. Static archives (iOS, WebGL) are linked into the player, so
  their file size is not the size added to an app.
- **WebGL archives (🚧):** both are installed side by side; `MecariWebGLPluginSelector` (Editor)
  keeps only the one of the editor's Emscripten line in a player build ([WEBGL.md](WEBGL.md#3-building)).
  Each archive is about 19 MB; a local `npm pack` dry run with the two archives of the older pin
  `09bec65` added about 10.6 MB to the `.tgz` (34,802,371 bytes; macOS 26.2, 2026-12-16).
  Not verified yet: a Unity WebGL build from the archive **inside an immutable package** (`.tgz` /
  Git URL; the browser runs used archives installed into the embedded package folder). With both
  archives in the embedded package, Unity 6000.3.19f1 linked only em3 and 6000.5.11f1 only em4, and both
  players ran in headless Chrome / Chromium (2026-12-16, macOS 26.2, Apple M4 Max, pin `b481dc9`).
  <!-- TODO(verify): WebGL player build from the release .tgz / Git URL package (6000.0, 6000.3: em3; 6000.5+: em4); sizes of the release archives -->
- The universal dylib comes from the `macos-universal` job of `native-build.yml` (`lipo -create` of
  both slices, checks that exactly those two slices are present, smoke-tests the arm64 slice).
- **Not staged:** `linux-aarch64` (built and verified in CI, but no Plugins folder) and
  `windows-arm64` (opt-in in `native-build.yml`).
- No Unity Editor or player has loaded the Linux or Windows plugin yet (🚧).
  <!-- TODO(verify): Unity Editor / player on Windows and Linux with the CI-built plugins -->

Per-label build results and sizes: [BUILDING.md § 1](BUILDING.md#1-platform-status) and
[STATUS.md](STATUS.md).

### The `v0.1.0-preview.2` release

- **Workflow** ([run 49734193340](https://github.com/ayutaz/uMecari/actions/runs/49734193340), tag
  commit `7d20004`, pin `b481dc9`): every build / verify / package job passed, including the new `webgl`
  job (em 3.1.38 + 4.0.19 archives); draft created with the `.tgz`, 12 native zips and `SHA256SUMS`. The
  install test was **skipped** (no Unity license secret) and `Publish upm branch` was not requested.
- **Manual checks** ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md#last-run-v010-preview2-2026-12-16),
  2026-12-16, macOS 26.2, Apple M4 Max) with the draft's assets, all checked against `SHA256SUMS`:

  | Install | Unity | Result |
  |---|---|---|
  | `.tgz` (`file:`) into a fresh project | 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 | ✅ EditMode 11/11, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, 0 `error CS` |
  | WebGL player built from the `.tgz` (immutable package), headless Chromium 160 | 6000.0.87f1, 6000.3.19f1 / 6000.5.11f1 | ✅ em3 only / em4 only linked; archive SHA256 = the release zip's `build_info.json`; backend `webgl`, `isRealInference` true |
  | Git URL `#upm/v0.1.0-preview.2` from GitHub (lock file `"source": "git"`) | 6000.0.87f1, 6000.3.19f1, 6000.5.11f1 | ✅ same as the `.tgz`; installed dylib has the tested SHA256 |

- **Published** 2026-12-16 (07:58 UTC) as a **pre-release**, assets unchanged; the body adds the results
  of the manual checks.
- **`upm` branch:** `upm-publish.yml` ([run 49748709586](https://github.com/ayutaz/uMecari/actions/runs/49748709586),
  `source=release`) after publishing: commit `7879f2b`, annotated tag `upm/v0.1.0-preview.2`, content
  identical to the `.tgz`.

### The `v0.1.0-preview.1` release

- **Workflow** ([run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506), tag
  commit `5e64ed4`, pin `b481dc9`): every build / verify / package job passed; draft created with the
  `.tgz`, 11 native zips and `SHA256SUMS`. The install test was **skipped** (no Unity license secret,
  by the maintainers' decision — [CI_SETUP.md](CI_SETUP.md)).
- **Manual checks** ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) §2–§7, 2026-12-16, macOS 26.2,
  Apple M4 Max) with the draft's artifacts: all passed. Install tests:

  | Install | Unity | Result |
  |---|---|---|
  | `.tgz` (checked against `SHA256SUMS`) into a fresh project | 6000.0.87f1, 6000.3.19f1 | ✅ EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4, 0 `error CS` |
  | Git URL `#upm/v0.1.0-preview.1` from GitHub (lock file `"source": "git"`) | 6000.0.87f1 | ✅ same; installed dylib has the tested SHA256 |

- **`upm` branch:** commit `34ec9e7` and annotated tag `upm/v0.1.0-preview.1`, pushed **by hand**
  (with the maintainers' approval) from the run's `upm-package` artifact — its 190 files have the same
  SHA256 as the `.tgz` contents — following the `upm-branch` job's steps. A `publish_upm_branch` run
  (49692675662) had been started and was cancelled before its release job; the draft's `SHA256SUMS`
  was checked to be unchanged.
- **Published** 2026-12-16 (02:01 UTC) as a **pre-release**, assets unchanged; the body adds the
  results of the manual checks.
- Not repeated on `b481dc9`: the local `file:` and `git+file://` install forms (last tried in a local
  dry run on 6000.3.19f1 before the first release: 0 errors, real inference).

---

## 4. Provenance and verification

- Every platform directory carries `build_info.json` (`native_source: "pymecari"`, pymecari repo
  and commit, upstream google/mecari commit, uMecari commit, Bazel and compiler versions, SHA256)
  and `SHA256SUMS`. The release job re-checks each `SHA256SUMS` before staging and publishes a
  combined `SHA256SUMS` for all assets. For the WebGL archives it also requires `pymecari_commit` =
  the pin, `abi_version` 1, `emscripten` exactly `3.1.38` / `4.0.19` and the archive's SHA256 in
  `build_info.json`; that file ships in the `umecari-native-webgl-em<version>` zip.
- At run time `mecari_build_info()` reports the library's own view (`abi_version`,
  `pymecari_native_version` — `0.1.dev1+gb481dc9` at the current pin —, `upstream_commit`, compiler,
  C++ standard library, ICU data embedded or external), shown in **Tools > uMecari > Native Status**.
  The pymecari commit in `build_info.json` remains the authoritative way to identify a binary.
- Patches: distributed binaries come from the pinned pymecari commit plus, at most, the staged
  platform patches listed in [UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md). At `b481dc9` that
  is only the WebGL clang 17 patch (it changes access control only when `__clang_major__ < 18`, i.e.
  in the Emscripten 3.1.38 build) plus the WebGL build flag `-DUCaseMap=UMecariUCaseMap`; both apply
  to the WebGL archives, which are part of the package from `v0.1.0-preview.2` on.
- GitHub artifact attestations / signed binaries: ⏳. macOS binaries are not code-signed or
  notarized ([TROUBLESHOOTING.md](TROUBLESHOOTING.md)).
  <!-- TODO(verify): attestation / code-signing plan -->

---

## 5. Licenses in the distributed package

The package contains uMecari (Apache-2.0) and native code compiled from pymecari's native layer
(Apache-2.0), the official Mecari sources (Apache-2.0, © Google LLC) and their dependencies (e.g.
Abseil, ICU data, xz, FlatBuffers). The package must include `LICENSE.md` and third-party notices;
`release.yml` fails without them.
<!-- TODO(verify): complete third-party notice list for the statically linked dependencies -->

## Rechecking a download

Use `scripts/ci/audit_assets.py` on the unmodified release directory and a fixed distribution checkout with `core.autocrlf=false`. Inspect the reported source SHA independently against the tag. For UPM dispatch, supply `expected_sha256` from the archived candidate record. See [validation](VALIDATION.md).
