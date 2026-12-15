# Distribution of uMecari (native binaries)

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

uMecari is a UPM package with per-platform native libraries (`mecari_capi`). The libraries are
built from [pymecari](https://github.com/ayutaz/pymecari)'s native layer at the commit pinned in
`native/upstream/PYMECARI` — the same binary and C ABI as pymecari's Python wheels; uMecari does
not re-implement inference ([BUILDING.md](BUILDING.md)). This page compares ways to deliver those
binaries and records the chosen approach.

Platform patches that pymecari does not carry yet (`native/mobile/patches/`, `native/webgl/patches/`)
are staged in this repository, applied on top of the pinned pymecari workspace at build time, and
listed as proposals for pymecari in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md); they
are deleted once pymecari ships an equivalent. Distributed binaries therefore always come from the
pinned pymecari commit plus, at most, those listed patches.

Measured library sizes (2026-12-15, pymecari-built library; local builds on macOS 26.2, Apple M4 Max,
unless the notes name a GitHub Actions run):

| Library | Size (bytes) | Notes |
|---|---:|---|
| macOS arm64 `libmecari_capi.dylib` | 5,208,248 | pin 09bec65 |
| macOS x86_64 `libmecari_capi.dylib` | 5,413,984 | pin 09bec65 |
| macOS universal (lipo) `libmecari_capi.dylib` | 10,631,352 | pin 09bec65; this is what the package ships for macOS |
| macOS arm64 / x86_64 / universal, CI | 5,176,824 / 5,399,072 / 10,599,928 | pin 09bec65, GitHub Actions Native Build ([run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974) for arm64 and universal, [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980) for x86_64) |
| Linux x86_64 `libmecari_capi.so` | 5,818,264 | pin 09bec65, GitHub Actions Native Build ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)), manylinux_2_28; max `GLIBC_2.27`, `GLIBCXX_3.4.21` |
| Linux aarch64 `libmecari_capi.so` | 5,990,992 | pin 09bec65, GitHub Actions Native Build ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)), manylinux_2_28 (same size as the earlier local Docker build on the old pin e5747941); not shipped in the package |
| Windows x64 `mecari_capi.dll` | 4,760,576 | pin 09bec65, GitHub Actions Native Build ([run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980)), clang-cl, static CRT |
| Windows arm64 `mecari_capi.dll` | 4,412,416 | pin 09bec65, GitHub Actions Native Build, opt-in label ([run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)); not staged by `release.yml` |
| Android arm64-v8a `libmecari_capi.so` (stripped) | 4,117,216 | NDK 28.2, API 24 |
| iOS device `libmecari_capi.a` | 19,691,136 | static archive |
| iOS Simulator `libmecari_capi.a` | 19,721,768 | static archive |
| WebGL `libmecari_capi_webgl.a` (Emscripten 3.1.38 / 4.0.19) | 19,214,148 / 19,392,198 | linked into the player, not staged by `release.yml` ([WEBGL.md](WEBGL.md)) |

Static archives (iOS, WebGL) are linked into the player, so their file size is not the size added
to an app.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

Models are **never** distributed with the package. They are downloaded from the official
Mecari release and checked by SHA256, or supplied by the app ([MODELS.md](MODELS.md)).

---

## 1. Summary (how to install)

| Source | Binaries included | Status |
|---|---|---|
| `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` (`upm` branch / `upm/vX.Y.Z` tag) | Yes (desktop + Android + iOS, built by CI) | ⏳ not published yet; the same layout was install-tested locally via a `git+file://` tag (§3) <!-- TODO(verify): first upm/v* tag published on GitHub and installed in a fresh project --> |
| GitHub Release `com.ayutaz.umecari-X.Y.Z.tgz` (Package Manager > **+** > *Add package from tarball...*) | Yes | ⏳ not published yet; a locally staged `.tgz` was install-tested (§3) <!-- TODO(verify): first release .tgz published on GitHub and install-tested --> |
| `https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari` (no tag = `main`) or `#vX.Y.Z` (source tag) | **No** | Works only after you build and install the natives yourself ([BUILDING.md](BUILDING.md)). |
| OpenUPM | — | ⏳ |

> Git URL form: `release.yml` copies the package to the **root** of the `upm` branch, so the
> `upm/vX.Y.Z` URL has **no** `?path=` part. `...uMecari.git?path=/Packages/com.ayutaz.umecari#upm/v0.1.0-preview.1`
> would not resolve with the current workflow. The current package version is `0.1.0-preview.1`.
> <!-- TODO(verify): final upm branch layout and the exact Git URL, once the first upm/v* tag exists; keep README/README_ja in sync -->

`main` and `develop` never contain binaries: `Packages/com.ayutaz.umecari/Runtime/Plugins/**` is
gitignored there, and `scripts/install_native.sh` fills it locally or in CI.

---

## 2. Options considered

1. **Commit binaries to `main`.** Every native rebuild adds several MB per platform to history.
2. **Binaries only on release tags / a `upm` branch, built by CI.** Source branches stay
   source-only; CI builds, verifies and commits the staged package to an orphan `upm` branch and
   tags `upm/vX.Y.Z`.
3. **Editor-time setup download.** The package ships without binaries; an Editor script
   downloads the right library (e.g. from GitHub Releases) on first import.
4. **Separate binary package** (e.g. `com.ayutaz.umecari.native`) that the main package depends on.
5. **OpenUPM** (scoped registry, built from Git tags).
6. **GitHub Release assets**: `.tgz` (UPM tarball) and/or `.unitypackage`.

In this design comparison ✅ / ⚠️ / ❌ mean *advantage / caveat / drawback* of each option, not the
verification legend; none of these options has been run end to end yet.

| Criterion | 1. Binaries on main | 2. `upm` branch + tags (CI) | 3. Editor download | 4. Separate binary pkg | 5. OpenUPM | 6. Release `.tgz` |
|---|---|---|---|---|---|---|
| Repo size / history | ❌ grows with each rebuild | ✅ only on `upm` (one commit per release) | ✅ none | ⚠️ depends on where pkg 4 lives | ✅ (uses tags) | ✅ none (assets) |
| Install friction | ✅ Git URL | ✅ Git URL with tag | ⚠️ extra step, network at import | ⚠️ two packages to keep in sync | ✅ registry, versions | ⚠️ manual download, file path in manifest |
| Reproducibility / provenance | ⚠️ binaries can drift from source | ✅ CI-built, `build_info.json` + `SHA256SUMS`, tag ↔ source commit | ⚠️ download must be pinned and hash-checked | ✅ if CI-built | ✅ (same content as tag) | ✅ CI-built, SHA256SUMS |
| Offline / air-gapped | ✅ | ✅ | ❌ needs network at import | ✅ | ⚠️ registry access | ✅ |
| Security | ⚠️ hard to review binary diffs in PRs | ✅ binaries never come from PRs | ❌ executes downloaded code at import; violates "no network at import" | ✅ | ✅ | ✅ |
| CI/IL2CPP/build servers | ✅ | ✅ | ❌ headless/import-order issues | ✅ | ✅ | ✅ |

**Git LFS must not be used.** The Unity Package Manager clones Git URL dependencies without
reliably fetching LFS objects, so users would get LFS pointer files instead of libraries, which
fail at load time with confusing errors. Keep binaries as plain Git blobs (each well under
GitHub's 100 MB file limit; the release workflow refuses files over 95 MB).

---

## 3. Decision

**Option 2 + 6**, with 5 later:

- CI (`.github/workflows/release.yml`) builds and verifies the native libraries
  (`native-build.yml`: export list, dependencies, smoke test with the real `prons_pitch` model),
  stages them into the package with `scripts/install_native.sh`, and:
  - runs `npm pack` to produce `com.ayutaz.umecari-X.Y.Z.tgz`,
  - also builds the mobile libraries with `native-mobile.yml` (called with `workflow_call`):
    `android-arm64`, `ios-arm64` and `ios-simulator-arm64`,
  - verifies every artifact's `SHA256SUMS` before staging, zips each platform
    (`umecari-native-<label>-vX.Y.Z.zip`; Android debug symbols go only into the zip, never into
    the package) and checks the `.tgz` content (every plugin, `LICENSE`, third-party notices, no
    debug symbols),
  - verifies the tarball without a Unity license (`verify-package`, always runs): extracts the
    `.tgz` into an empty directory, checks the package layout with
    `scripts/ci/check_unity_package.py`, and runs the .NET test suite with
    `UMECARI_REQUIRE_NATIVE=1` against `package/Runtime/Plugins/Linux/x86_64/libmecari_capi.so`
    **taken from the extracted tarball**, with the real models (same models and checksums as
    `dotnet-tests.yml`). The draft release is not created unless this job passed,
  - install-tests the tarball in a fresh Unity project (Unity `6000.0.87f1`, `testMode: all`, i.e.
    EditMode **and** PlayMode, with the real `prons_pitch` and `readings` models) when a Unity
    license is configured. The job **fails** if no `NativeBackendTests` ran or any of them was not
    `Passed` (a missing library or model makes those tests report *skipped*, which must not pass a
    release). Without a license the install test does **not run**; the run summary and a marked
    block at the top of the draft release body then say **"Unity install test NOT run (no
    license)"**, and the manual checks in [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) are required
    before the draft is published,
  - creates a **draft** GitHub Release with the `.tgz`, per-platform
    `umecari-native-<label>-vX.Y.Z.zip` files and `SHA256SUMS`; the body starts with the status of
    the release checks above, followed by the generated notes,
  - optionally (`workflow_dispatch` input `publish_upm_branch`) commits the staged package to the
    `upm` branch and tags `upm/vX.Y.Z`.
- A maintainer reviews the draft, does the manual checks in [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)
  (always for players, devices and WebGL; for the Unity install test too when the draft says it did
  not run), and publishes the draft release.
- `.unitypackage` is not produced. OpenUPM is ⏳ after the first stable release.

Release preconditions checked by the workflow: `package.json` name/version equal the tag,
`LICENSE` at repo root, `LICENSE.md` (Apache-2.0) and third-party notices in the package, `.meta`
files for every asset in the package (immutable packages ignore assets without `.meta`).

Status: the workflow exists but has **not run on GitHub yet** (⏳). Nothing has been published: there
is no GitHub release, no `v*` tag, no `upm` branch and no `upm/v*` tag yet. The Unity license secrets
it needs for the install test are not configured yet ([CI_SETUP.md](CI_SETUP.md)), so a release run
today would draft the release with "Unity install test NOT run (no license)".
<!-- TODO(verify): release.yml dry run (workflow_dispatch) result and run URL -->

### Local release dry run (✅ 2026-12-15, nothing published)

The release steps were rehearsed locally on macOS 26.2 (Apple M4 Max) with the pymecari-built libraries:

- **Staged package:** macOS universal + Android arm64-v8a + iOS device and simulator plugins;
  178 files, every GUID unique.
- **Installed into fresh Unity 6000.3.19f1 projects** in all three ways a user would:
  a `file:` folder reference, a `git+file://` URL of a local `upm/v*` tag (same layout as the `upm`
  branch), and the `.tgz`. Each time: 0 compile errors, real inference
  (`IsRealInference == true`), and the package tests passed (EditMode 4/4, PlayMode 21/21; counted
  before later test additions, so the current package has more PlayMode tests).
  <!-- TODO(verify): re-run the install test with the current package test count -->
- **`.tgz` sizes:**

  | Content | Size |
  |---|---:|
  | macOS universal + Android + iOS plugins | 19.06 MB |
  | macOS universal plugin only | 4.45 MB |
  | no native plugins | 148 KB |

  Linux and Windows plugins were not part of the dry run (not built locally), so a full release
  `.tgz` will be larger.
  <!-- TODO(verify): size of the full release .tgz with Linux and Windows plugins -->

### Platforms in a release

`release.yml` stages `macos-universal linux-x86_64 windows-x64 android-arm64 ios-arm64
ios-simulator-arm64` (`INSTALL_LABELS`, installed with `scripts/install_native.sh`). The
`macos-universal` artifact is produced by the `macos-universal` job of `native-build.yml`, which
runs `lipo -create` on the arm64 and x86_64 slices, checks that exactly those two slices are present
and smoke-tests the arm64 slice. It goes to `Plugins/macOS/libmecari_capi.dylib`. The same `lipo`
step was done locally (✅ 2026-12-15; x86_64 slice smoke-tested under Rosetta), and the CI job passed
on pin `09bec65` (✅ [run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974): slices `x86_64 arm64`, 10,599,928 bytes, smoke OK). No release has been
built from it yet (🚧).
<!-- TODO(verify): lipo -info of the released dylib -->

**Android and iOS are part of the release.** `release.yml` calls `native-mobile.yml` and stages
`Plugins/Android/arm64-v8a/libmecari_capi.so`, the iOS device library (`Plugins/iOS/`, CPU `ARM64`)
and the iOS Simulator library (`Plugins/iOS/Simulator/`, CPU `ARM64Simulator`) next to the desktop
plugins ([MOBILE.md](MOBILE.md)). The local dry run above already contained these plugins. Unity 6000.3.19f1
IL2CPP players ran in the iOS Simulator and on an Android arm64 emulator (API 36); no physical device
has been tested. On GitHub, `native-mobile.yml` is green ([run 49474627087](https://github.com/ayutaz/uMecari/actions/runs/49474627087), jobs
`iOS arm64 (device + simulator)` and `Android arm64-v8a`); the release has not run yet (🚧).
<!-- TODO(verify): release.yml run URL with the mobile artifacts staged -->

Desktop CI status: `linux-x86_64`, `windows-x64` and `windows-arm64` have not been built locally.
✅ GitHub Actions Native Build built and verified them on pin `09bec65` (2026-12-15; 12 exports,
dependency check, `scripts/compat/smoke.py` with the real `prons_pitch` model): linux-x86_64,
linux-aarch64 and windows-x64 in [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980), windows-arm64 (opt-in) in [run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593); sizes in the table above.
The Linux libraries also export the lld section symbols `__start_pb_defaults` /
`__stop_pb_defaults`, which CI tolerates with a warning until the pin bump that brings pymecari's
fix (`-Wl,-z,start-stop-visibility=hidden`; see `docs/design/UPSTREAM_PROPOSALS.md`). No Unity
Editor or player has loaded the Linux or Windows plugin yet (🚧).
<!-- TODO(verify): Unity Editor / player on Windows and Linux with the CI-built plugins -->

`linux-aarch64` is built by `native-build.yml` (✅ on pin `09bec65`; earlier also built locally in a
manylinux_2_28 Docker container on the old pin) but has no Plugins folder (`install_native.sh` has no label for it).
`windows-arm64` is opt-in in `native-build.yml` and not staged. WebGL is not staged by `release.yml`
yet (🚧): its static archive was verified in node, and Unity 6000.0.87f1 / 6000.3.19f1 WebGL builds
with the locally built 3.1.38 archive ran in headless Chrome on macOS ([WEBGL.md](WEBGL.md)), but CI
does not build or package the archive for a release.

---

## 4. Provenance and verification

- Every platform directory carries `build_info.json` (`native_source: "pymecari"`, pymecari repo
  and commit, upstream google/mecari commit, uMecari commit, Bazel and compiler versions, SHA256)
  and `SHA256SUMS`. The release job re-checks each `SHA256SUMS` before staging and publishes a
  combined `SHA256SUMS` for all assets.
- At run time `mecari_build_info()` reports the library's own view (`abi_version`,
  `pymecari_native_version`, `upstream_commit`, compiler, C++ standard library, ICU data embedded or
  external) — shown in **Tools > uMecari > Native Status**. With the pinned pymecari,
  `pymecari_native_version` reads `0.0.0+unknown` (pymecari fills it only in its wheel build;
  requested upstream in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md)), so use the
  pymecari commit in `build_info.json` to identify a binary.
- GitHub artifact attestations / signed binaries: ⏳. macOS binaries are not code-signed or
  notarized ([TROUBLESHOOTING.md](TROUBLESHOOTING.md)).
  <!-- TODO(verify): attestation / code-signing plan -->

---

## 5. Licenses in the distributed package

The package contains uMecari (Apache-2.0) and native code compiled from pymecari's native layer
(Apache-2.0) and the official Mecari sources (Apache-2.0, © Google LLC) and its dependencies (e.g. Abseil, ICU data, xz, FlatBuffers).
The package must include `LICENSE.md` and third-party notices; `release.yml` fails without them.
<!-- TODO(verify): complete third-party notice list for the statically linked dependencies -->
