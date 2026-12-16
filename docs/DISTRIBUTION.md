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
| Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` (`upm` branch / `upm/vX.Y.Z` tag) | Yes (desktop + Android + iOS) | ✅ installed from GitHub into a fresh Unity 6000.0.87f1 project (macOS, real models). Not yet tried on 6000.3 or on Windows / Linux Editors |
| GitHub Release `com.ayutaz.umecari-X.Y.Z.tgz` (Package Manager > **+** > *Add package from tarball...*) | Yes | ✅ [`v0.1.0-preview.1`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1) (pre-release); installed into 6000.0.87f1 and 6000.3.19f1 (macOS). Not yet tried on Windows / Linux Editors |
| Git URL of the source tree `...uMecari.git?path=/Packages/com.ayutaz.umecari` (`main`) or `#vX.Y.Z` | **No** | Works only after you build and install the natives yourself ([BUILDING.md](BUILDING.md)) |
| OpenUPM | — | ⏳ |

> **Git URL form.** The package sits at the **root** of the `upm` branch, so the URL has **no**
> `?path=` part: `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1`. The form
> `...uMecari.git?path=/Packages/com.ayutaz.umecari#upm/v0.1.0-preview.1` does not resolve. Keep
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
     smoke, golden check) and the mobile libraries (`native-mobile.yml`: `android-arm64`, `ios-arm64`,
     `ios-simulator-arm64`),
   - re-checks every artifact's `SHA256SUMS`, stages the package with `scripts/install_native.sh`,
     zips each platform (`umecari-native-<label>-vX.Y.Z.zip`; Android debug symbols go only into the
     zip) and runs `npm pack` → `com.ayutaz.umecari-X.Y.Z.tgz`, checking its contents (every plugin,
     `LICENSE`, third-party notices, no debug symbols),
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
3. **`upm` branch — before publishing.** See the caveat below.
4. **Publish** the draft (`--prerelease` for `-preview` versions).

> **The `upm` branch must be in place before the release is published.**
> - A manual run with `publish_upm_branch=true` **rebuilds everything** and replaces the draft's
>   assets (`gh release upload --clobber`), so the artifacts checked by hand would no longer be the
>   ones shipped.
> - Once the release is published, the workflow refuses to touch it, so the `upm-branch` job (which
>   needs the release job) can no longer run for that version.
> - To ship the already-checked artifacts unchanged: download the tag run's `upm-package` artifact
>   (`gh run download <run> -n upm-package`), check it against the `.tgz` contents, then do what the
>   `upm-branch` job does — put the package at the root of the `upm` branch, commit, tag
>   `upm/vX.Y.Z` (annotated), push both. Commands: [CI_SETUP.md](CI_SETUP.md#running-workflows-with-gh).

Preconditions checked by the workflow: `package.json` name / version equal the tag, `LICENSE` at
the repository root, `LICENSE.md` (Apache-2.0) and third-party notices in the package, `.meta` files
for every packaged asset (immutable packages ignore assets without `.meta`).

### Platforms in a release

`release.yml` stages `INSTALL_LABELS` = `macos-universal linux-x86_64 windows-x64 android-arm64
ios-arm64 ios-simulator-arm64`:

| Plugin in the package | Path | Size in `v0.1.0-preview.1` (bytes) |
|---|---|---:|
| macOS universal (arm64 + x86_64, `lipo`) | `Plugins/macOS/libmecari_capi.dylib` | 10,600,232 |
| Linux x86_64 (manylinux_2_28, needs at most `GLIBC_2.27`) | `Plugins/Linux/x86_64/libmecari_capi.so` | 5,818,824 |
| Windows x64 (clang-cl, static CRT) | `Plugins/Windows/x86_64/mecari_capi.dll` | 4,761,088 |
| Android arm64-v8a | `Plugins/Android/arm64-v8a/libmecari_capi.so` | 3,974,112 |
| iOS device (CPU `ARM64`) | `Plugins/iOS/libmecari_capi.a` | 19,541,728 |
| iOS Simulator (CPU `ARM64Simulator`) | `Plugins/iOS/Simulator/libmecari_capi.a` | 19,527,728 |

- The whole `.tgz` is 24,234,384 bytes. Static archives (iOS) are linked into the player, so their
  file size is not the size added to an app.
- The universal dylib comes from the `macos-universal` job of `native-build.yml` (`lipo -create` of
  both slices, checks that exactly those two slices are present, smoke-tests the arm64 slice).
- **Not staged:** `linux-aarch64` (built and verified in CI, but no Plugins folder), `windows-arm64`
  (opt-in in `native-build.yml`), and **WebGL** (🚧): the archive is built by `native-webgl.yml` and
  Unity WebGL builds with a locally built archive ran in headless Chrome ([WEBGL.md](WEBGL.md)), but
  CI does not package it for a release.
- No Unity Editor or player has loaded the Linux or Windows plugin yet (🚧).
  <!-- TODO(verify): Unity Editor / player on Windows and Linux with the CI-built plugins -->

Per-label build results and sizes: [BUILDING.md § 1](BUILDING.md#1-platform-status) and
[STATUS.md](STATUS.md).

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
  combined `SHA256SUMS` for all assets.
- At run time `mecari_build_info()` reports the library's own view (`abi_version`,
  `pymecari_native_version` — `0.1.dev1+gb481dc9` at the current pin —, `upstream_commit`, compiler,
  C++ standard library, ICU data embedded or external), shown in **Tools > uMecari > Native Status**.
  The pymecari commit in `build_info.json` remains the authoritative way to identify a binary.
- Patches: distributed binaries come from the pinned pymecari commit plus, at most, the staged
  platform patches listed in [UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md) (at `b481dc9` only
  the WebGL clang 17 patch, which is not part of the package).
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
