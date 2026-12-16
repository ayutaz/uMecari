# Distribution of uMecari (native binaries)

> uMecari is an **unofficial**, community Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

uMecari is a UPM package with per-platform native libraries (`mecari_capi`). The libraries are
built from [pymecari](https://github.com/ayutaz/pymecari)'s native layer at the commit pinned in
`native/upstream/PYMECARI` — the same binary and C ABI as pymecari's Python wheels; uMecari does
not re-implement inference ([BUILDING.md](BUILDING.md)). This page compares ways to deliver those
binaries and records the chosen approach.

Platform patches that pymecari does not carry yet (`native/mobile/patches/`, `native/webgl/patches/`;
on the current pin `b481dc9` only the WebGL clang 17 patch remains — the Android Bionic gloop patch
`0200` was removed because pymecari now carries the fix) are staged in this repository, applied on top of the pinned pymecari workspace at build time, and
listed as proposals for pymecari in [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md); they
are deleted once pymecari ships an equivalent. Distributed binaries therefore always come from the
pinned pymecari commit plus, at most, those listed patches.

Measured library sizes (2026-12-15, pymecari-built library; local builds on macOS 26.2, Apple M4 Max,
unless the notes name a GitHub Actions run). Every desktop library and the WebGL 3.1.38 archive were
measured on the current pin `b481dc9`. The Android and iOS sizes on `b481dc9` are those of the
libraries in the `v0.1.0-preview.1` release `.tgz` (built by GitHub Actions in the release workflow,
[run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506); not rebuilt locally). The WebGL 4.0.19 size is from the previous pin `09bec65` (🚧).
<!-- TODO(verify): WebGL 4.0.19 size on b481dc9 (CI artifact or local rebuild) -->

| Library | Size (bytes) | Notes |
|---|---:|---|
| macOS arm64 `libmecari_capi.dylib` | 5,208,552 | b481dc9, local (12 exports, smoke OK, output byte-identical to `tests/golden`) |
| macOS x86_64 `libmecari_capi.dylib` | 5,414,288 | b481dc9, local (output byte-identical to `tests/golden` under Rosetta) |
| macOS universal (lipo) `libmecari_capi.dylib` | 10,631,656 | b481dc9, local; this is what the package ships for macOS |
| macOS arm64 / x86_64 / universal, CI | 5,177,128 / 5,399,384 / 10,600,232 | b481dc9, GitHub Actions Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)); golden 391/391 on each |
| Linux x86_64 `libmecari_capi.so` | 5,818,824 | b481dc9, GitHub Actions Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), manylinux_2_28; max `GLIBC_2.27`, `GLIBCXX_3.4.21`; exactly 12 exports; golden 391/391 |
| Linux aarch64 `libmecari_capi.so` | 5,991,768 | b481dc9, GitHub Actions Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), manylinux_2_28; max `GLIBC_2.27`, `GLIBCXX_3.4.21`; exactly 12 exports; golden 391/391; not shipped in the package |
| Windows x64 `mecari_capi.dll` | 4,761,088 | b481dc9, GitHub Actions Native Build ([run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185)), clang-cl 22.1.3, static CRT; golden 391/391 (evaluation-order bug fixed, see below) |
| Windows arm64 `mecari_capi.dll` | 4,412,928 | b481dc9, GitHub Actions Native Build, opt-in label ([run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942), commit `6502d36`); golden 359/359 (359-sentence corpus at that commit); not staged by `release.yml` |
| Android arm64-v8a `libmecari_capi.so` | 3,974,112 | b481dc9, release `.tgz` (GitHub Actions); ran in the Unity IL2CPP player on an arm64 emulator |
| iOS device `libmecari_capi.a` | 19,541,728 | b481dc9, release `.tgz` (GitHub Actions); static archive; no device run |
| iOS Simulator `libmecari_capi.a` | 19,527,728 | b481dc9, release `.tgz` (GitHub Actions); static archive; ran in the Unity IL2CPP player in the iOS Simulator |
| Android `.so` (stripped) / iOS device `.a` / iOS Simulator `.a` | 4,117,216 / 19,691,136 / 19,721,768 | previous pin 09bec65, local builds (NDK 28.2, API 24; Xcode 26.0.1) |
| WebGL `libmecari_capi_webgl.a` (Emscripten 3.1.38) | 19,217,190 | b481dc9, local (with `-DUCaseMap=UMecariUCaseMap`), node smoke OK; linked into the player, not staged by `release.yml` ([WEBGL.md](WEBGL.md)) |
| WebGL `libmecari_capi_webgl.a` (Emscripten 3.1.38 / 4.0.19) | 19,214,148 / 19,392,198 | previous pin 09bec65, local (before the `UCaseMap` rename) |

Previous pin `09bec65`, for comparison: macOS arm64 5,208,248 / x86_64 5,413,984 / universal
10,631,352 (local); Linux x86_64 5,818,264, Linux aarch64 5,990,992, Windows x64 4,760,576,
Windows arm64 4,412,416 (GitHub Actions, [run 49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980) /
[run 49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593)).

Static archives (iOS, WebGL) are linked into the player, so their file size is not the size added
to an app.

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

Models are **never** distributed with the package. They are downloaded from the official
Mecari release and checked by SHA256, or supplied by the app ([MODELS.md](MODELS.md)).

---

## 1. Summary (how to install)

| Source | Binaries included | Status |
|---|---|---|
| `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` (`upm` branch / `upm/vX.Y.Z` tag) | Yes (desktop + Android + iOS, built by CI) | ✅ `upm/v0.1.0-preview.1` published (2026-12-16, `upm` commit `34ec9e7`); installed from GitHub into a fresh Unity 6000.0.87f1 project on macOS arm64 with real models (§3). Not yet tried on 6000.3 or on Windows / Linux Editors |
| GitHub Release `com.ayutaz.umecari-X.Y.Z.tgz` (Package Manager > **+** > *Add package from tarball...*) | Yes | ✅ [`v0.1.0-preview.1`](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1) published as a **prerelease** (2026-12-16; assets from [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)); its `.tgz` was install-tested on 6000.0.87f1 and 6000.3.19f1 on macOS arm64 (§3). Not yet tried on Windows / Linux Editors |
| `https://github.com/ayutaz/uMecari.git?path=/Packages/com.ayutaz.umecari` (no tag = `main`) or `#vX.Y.Z` (source tag) | **No** | Works only after you build and install the natives yourself ([BUILDING.md](BUILDING.md)). |
| OpenUPM | — | ⏳ |

> Git URL form: the package sits at the **root** of the `upm` branch (verified on `upm/v0.1.0-preview.1`),
> so the URL has **no** `?path=` part: `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1`.
> `...uMecari.git?path=/Packages/com.ayutaz.umecari#upm/v0.1.0-preview.1` does not resolve. The current
> package version is `0.1.0-preview.1`. Keep README/README_ja in sync with this URL.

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
- **The `upm` branch must be in place before the release is published.** A `workflow_dispatch` run
  with `publish_upm_branch` rebuilds everything and replaces the draft's assets (`gh release upload
  --clobber`), so the artifacts that were checked by hand would no longer be the ones shipped; and once
  the release is published the workflow refuses to touch it, so the `upm-branch` job (which needs the
  release job) can no longer run for that version. To ship the already-tested artifacts as they are,
  download the `upm-package` artifact of the tag run (`gh run download <run> -n upm-package`), check it
  against the `.tgz` contents, and do what the `upm-branch` job does: orphan/update the `upm` branch
  with the package at its root, commit, tag `upm/vX.Y.Z` (annotated), push both. This is how
  `v0.1.0-preview.1` was shipped (below).
- `.unitypackage` is not produced. OpenUPM is ⏳ after the first stable release.

Release preconditions checked by the workflow: `package.json` name/version equal the tag,
`LICENSE` at repo root, `LICENSE.md` (Apache-2.0) and third-party notices in the package, `.meta`
files for every asset in the package (immutable packages ignore assets without `.meta`).

Status: ✅ the workflow ran on GitHub for tag `v0.1.0-preview.1` (2026-12-15/16, commit `5e64ed4`,
pin `b481dc9`, [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)): every native build and verify job (desktop labels incl.
`macos-universal`, Android arm64-v8a, iOS device + simulator), the package job and `verify-package`
passed, and the draft release was created with the `.tgz` (24,234,384 bytes), 11 native zips and
`SHA256SUMS`. The install test was **skipped** because no Unity license secret is configured
(by the maintainers' decision, [CI_SETUP.md](CI_SETUP.md)), and the draft says "Unity install test NOT
run (no license)"; that run did not push the `upm` branch (tag push, no `publish_upm_branch`). The manual
checks of [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) were then run locally with the release artifacts
(all passed on `b481dc9`, 2026-12-16).

Published 2026-12-16 (02:01 UTC) as a **prerelease**:
[v0.1.0-preview.1](https://github.com/ayutaz/uMecari/releases/tag/v0.1.0-preview.1). The assets are
unchanged from run 49543431506; the body adds the results of the manual checks. Before publishing, the
`upm` branch (commit `34ec9e7`) and the annotated tag `upm/v0.1.0-preview.1` were pushed **by hand**
(with the maintainers' approval) from that run's `upm-package` artifact, whose 190 files have the same
SHA256 as the `.tgz` contents, following the steps of the `upm-branch` job. A `workflow_dispatch` run
with `publish_upm_branch` (run 49692675662) had been started first and was cancelled before its release
job; the draft's `SHA256SUMS` was checked to be unchanged afterwards.

### Install test of the `v0.1.0-preview.1` `.tgz` and Git URL (✅ 2026-12-16)

The `.tgz` downloaded from the release (then still a draft; checked against its `SHA256SUMS`) was installed into
fresh Unity **6000.0.87f1** and **6000.3.19f1** projects (macOS 26.2, Apple M4 Max) with
`com.unity.test-framework` and `testables`, and the package tests were run with the real models:
EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS` on both. The
macOS plugin it loaded is the universal dylib from the release (`x86_64 arm64`, 10,600,232 bytes,
`mecari_build_info` → `0.1.dev1+gb481dc9`). The release libraries were also used in the macOS Mono,
iOS Simulator and Android emulator players ([RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)).

The Git URL `https://github.com/ayutaz/uMecari.git#upm/v0.1.0-preview.1` (fetched from GitHub; the
lock file records `"source": "git"`) was installed the same way into a fresh Unity **6000.0.87f1**
project: EditMode 4/4, PlayMode 34/34, 0 skipped, `NativeBackendTests` 4/4 passed, 0 `error CS`; the
macOS dylib it installed has the same SHA256 as the tested one. Not yet tried from the Git URL: 6000.3,
Windows / Linux Editors. The local `file:` and `git+file://` install forms were not repeated on `b481dc9`.

Release `.tgz` contents (native plugins): macOS universal 10,600,232 B, Linux x86_64 5,818,824 B,
Windows x64 4,761,088 B, Android arm64-v8a 3,974,112 B, iOS device 19,541,728 B, iOS Simulator
19,527,728 B; the `.tgz` itself is 24,234,384 bytes.

### Local release dry run (✅ 2026-12-15, nothing published)

The release steps were rehearsed locally on macOS 26.2 (Apple M4 Max) with the pymecari-built libraries:

- **Staged package:** macOS universal + Android arm64-v8a + iOS device and simulator plugins;
  178 files, every GUID unique.
- **Installed into fresh Unity 6000.3.19f1 projects** in all three ways a user would:
  a `file:` folder reference, a `git+file://` URL of a local `upm/v*` tag (same layout as the `upm`
  branch), and the `.tgz`. Each time: 0 compile errors, real inference
  (`IsRealInference == true`), and the package tests passed (EditMode 4/4, PlayMode 21/21; counted
  before later test additions, so the current package has more PlayMode tests).
- **`.tgz` sizes:**

  | Content | Size |
  |---|---:|
  | macOS universal + Android + iOS plugins | 19.06 MB |
  | macOS universal plugin only | 4.45 MB |
  | no native plugins | 148 KB |

  Linux and Windows plugins were not part of the dry run (not built locally); the full
  `v0.1.0-preview.1` `.tgz` with them is 24,234,384 bytes (above).

### Platforms in a release

`release.yml` stages `macos-universal linux-x86_64 windows-x64 android-arm64 ios-arm64
ios-simulator-arm64` (`INSTALL_LABELS`, installed with `scripts/install_native.sh`). The
`macos-universal` artifact is produced by the `macos-universal` job of `native-build.yml`, which
runs `lipo -create` on the arm64 and x86_64 slices, checks that exactly those two slices are present
and smoke-tests the arm64 slice. It goes to `Plugins/macOS/libmecari_capi.dylib`. The same `lipo`
step was done locally (✅ 2026-12-15, pin `b481dc9`, 10,631,656 bytes; output byte-identical to
`tests/golden` for 4 models × 391 on the arm64 slice and, under Rosetta, on the x86_64 library). The CI
job passed on the previous pin `09bec65` (✅ [run 49480536974](https://github.com/ayutaz/uMecari/actions/runs/49480536974): slices `x86_64 arm64`, 10,599,928 bytes, smoke OK)
and, with `scripts/compat/check_golden.py` added, on `b481dc9` (✅ [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185): 10,600,232 bytes, smoke OK,
golden 391/391 on the arm64 slice). The `v0.1.0-preview.1` release ships it (✅ [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506); `lipo -archs`
of the released dylib: `x86_64 arm64`, 10,600,232 bytes), and it ran in Mono players on 6000.0.87f1
and 6000.3.19f1 (arm64 and Rosetta) and in the install test.

**Android and iOS are part of the release.** `release.yml` calls `native-mobile.yml` and stages
`Plugins/Android/arm64-v8a/libmecari_capi.so`, the iOS device library (`Plugins/iOS/`, CPU `ARM64`)
and the iOS Simulator library (`Plugins/iOS/Simulator/`, CPU `ARM64Simulator`) next to the desktop
plugins ([MOBILE.md](MOBILE.md)). The local dry run above already contained these plugins. Unity 6000.3.19f1
IL2CPP players ran in the iOS Simulator and on an Android arm64 emulator (API 36) on `b481dc9` with the
libraries of the `v0.1.0-preview.1` release (2026-12-16); no physical device has been tested. On GitHub, `native-mobile.yml` is green on the previous pin `09bec65` ([run 49474627087](https://github.com/ayutaz/uMecari/actions/runs/49474627087), jobs
`iOS arm64 (device + simulator)` and `Android arm64-v8a`) and on `b481dc9` (✅ [run 49530804362](https://github.com/ayutaz/uMecari/actions/runs/49530804362), the first build
**without** the removed `0200` Android patch: Android ELF checks with every `LOAD` segment ≥ 16 KB
aligned — static checks only —, and `capi_smoke` in the iOS Simulator with the real model:
`engine_create` 5039.5 ms, analyze 11.24 ms, 今日 → `^きょ!ー`). The release workflow built and staged
them for `v0.1.0-preview.1` (✅ [run 49543431506](https://github.com/ayutaz/uMecari/actions/runs/49543431506)).

Desktop CI status: `linux-x86_64`, `windows-x64` and `windows-arm64` have not been built locally.
✅ GitHub Actions Native Build built and verified them on the current pin `b481dc9` (2026-12-15, commit
`ff728ea`, [run 49530652185](https://github.com/ayutaz/uMecari/actions/runs/49530652185); exactly the 12 exports, dependency check, `scripts/compat/smoke.py` with the real
`prons_pitch` model and `scripts/compat/check_golden.py`): linux-x86_64, linux-aarch64 and windows-x64
each 391/391 byte-identical to `tests/golden`; windows-arm64 (opt-in) in [run 49529555942](https://github.com/ayutaz/uMecari/actions/runs/49529555942) (commit `6502d36`)
359/359. Sizes in the table above. On the previous pin `09bec65` (runs
[49497090980](https://github.com/ayutaz/uMecari/actions/runs/49497090980) and
[49480540593](https://github.com/ayutaz/uMecari/actions/runs/49480540593), before the golden check)
the Linux libraries also exported the lld section symbols `__start_pb_defaults` /
`__stop_pb_defaults`; pymecari `b481dc9` links with `-Wl,-z,start-stop-visibility=hidden`, and the
`b481dc9` Linux libraries export exactly the 12 functions under the strict check (see
`docs/design/UPSTREAM_PROPOSALS.md`). The Windows DLLs built on `09bec65` were affected by an argument
evaluation-order bug in `subako_nlp` that only shows with clang-cl (MSVC ABI): some secondary
dictionary entries were decoded from the wrong offset, and the windows-x64 golden comparison in
[run 49521927549](https://github.com/ayutaz/uMecari/actions/runs/49521927549) gave 354/359
`prons_pitch` sentences identical. pymecari `b481dc9` contains the fix (`patches/0005`), confirmed
by the golden checks above; Linux, macOS, Android, iOS and WebGL were not affected. No Unity Editor
or player has loaded the Linux or Windows plugin yet (🚧).
<!-- TODO(verify): Unity Editor / player on Windows and Linux with the CI-built plugins -->

`linux-aarch64` is built by `native-build.yml` (✅ on `b481dc9`; earlier also built locally in a
manylinux_2_28 Docker container on the old pin) but has no Plugins folder (`install_native.sh` has no label for it).
`windows-arm64` is opt-in in `native-build.yml` and not staged. WebGL is not staged by `release.yml`
yet (🚧): its static archive was verified in node (and built by `native-webgl.yml` on `b481dc9`,
[run 49530809245](https://github.com/ayutaz/uMecari/actions/runs/49530809245), without packaging), and Unity 6000.0.87f1 / 6000.3.19f1 WebGL builds
with the locally built 3.1.38 archive (pin `b481dc9`, 2026-12-16; also on `09bec65`) ran in headless Chrome on macOS ([WEBGL.md](WEBGL.md)), but CI
does not build or package the archive for a release.

---

## 4. Provenance and verification

- Every platform directory carries `build_info.json` (`native_source: "pymecari"`, pymecari repo
  and commit, upstream google/mecari commit, uMecari commit, Bazel and compiler versions, SHA256)
  and `SHA256SUMS`. The release job re-checks each `SHA256SUMS` before staging and publishes a
  combined `SHA256SUMS` for all assets.
- At run time `mecari_build_info()` reports the library's own view (`abi_version`,
  `pymecari_native_version`, `upstream_commit`, compiler, C++ standard library, ICU data embedded or
  external) — shown in **Tools > uMecari > Native Status**. Since pin `b481dc9`,
  `pymecari_native_version` is set outside pymecari's wheel build too (for example
  `0.1.dev1+gb481dc9`; libraries from the previous pin `09bec65` read `0.0.0+unknown`). The
  pymecari commit in `build_info.json` remains the authoritative way to identify a binary.
- GitHub artifact attestations / signed binaries: ⏳. macOS binaries are not code-signed or
  notarized ([TROUBLESHOOTING.md](TROUBLESHOOTING.md)).
  <!-- TODO(verify): attestation / code-signing plan -->

---

## 5. Licenses in the distributed package

The package contains uMecari (Apache-2.0) and native code compiled from pymecari's native layer
(Apache-2.0) and the official Mecari sources (Apache-2.0, © Google LLC) and its dependencies (e.g. Abseil, ICU data, xz, FlatBuffers).
The package must include `LICENSE.md` and third-party notices; `release.yml` fails without them.
<!-- TODO(verify): complete third-party notice list for the statically linked dependencies -->
