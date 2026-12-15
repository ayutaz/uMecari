# Security Policy

uMecari is an **unofficial, community-maintained** Unity SDK for
[Google Mecari](https://github.com/google/mecari). It is not a Google product. This policy covers
the uMecari repository ([ayutaz/uMecari](https://github.com/ayutaz/uMecari)) only.

## Supported versions

| Version | Status | Security fixes |
|---|---|---|
| `0.1.x` (preview) | 🚧 Pre-release (`0.1.0-preview.1` is not released yet) | Best effort, in the latest preview only |
| `< 0.1.0` / unreleased commits | ❌ | No |

<!-- TODO(verify): update this table when 0.1.0 (non-preview) is released and a support window is decided. -->

## Reporting a vulnerability

**Please do not open a public issue, discussion or pull request for a security problem.**

Report it privately through GitHub Security Advisories:

1. Go to <https://github.com/ayutaz/uMecari/security/advisories/new>
   (repository **Security** tab → **Report a vulnerability**).
2. Describe the problem and submit. Only the maintainers can see the report.

Please include:

- The affected uMecari version or commit, Unity version, scripting backend (Mono / IL2CPP) and
  platform.
- The component (C# API, model download / cache, native library, build scripts, CI workflow).
- Steps to reproduce, or a proof of concept (for example a crafted model file or input text). Do
  not attach copyrighted models; describe how to obtain or produce the input instead.
- The impact you expect (memory corruption, code execution, path traversal, integrity bypass,
  secret exposure, ...).
- Whether the problem is already public or reported elsewhere (for example upstream).

### What to expect

uMecari is maintained by volunteers (ayutaz, yousan), so these are targets, not guarantees:

- Acknowledgement within **7 days**.
- An initial assessment and a plan within **30 days**.
- A fix released as a new preview version, credited in the advisory and
  [CHANGELOG.md](CHANGELOG.md) unless you prefer to stay anonymous.

Please give us reasonable time to release a fix before you disclose the problem publicly.

## Scope

In scope:

- C# code in `Packages/com.ayutaz.umecari` (Core, Unity glue, Editor tools, samples), including the
  P/Invoke layer and how it uses the native library.
- How uMecari builds, pins, packages and distributes the native library (`native/upstream/PYMECARI`,
  `scripts/build_native.sh`, `native/mobile/`, `native/webgl/`, staged patches, `Runtime/Plugins`).
- Build and helper scripts in `scripts/`.
- GitHub Actions workflows in `.github/workflows`, and release artifacts built by them.

Out of scope (please report to the respective project):

- The upstream Mecari C++ core and the Mecari models → [google/mecari](https://github.com/google/mecari)
  (Google's own vulnerability reporting process applies).
- The native layer → [ayutaz/pymecari](https://github.com/ayutaz/pymecari): the C ABI, the engine
  wrapper (XZ decoding, FlatBuffer verification, UTF-8 handling, JSON output) and its build. uMecari
  does not carry its own native code; it builds the library from pymecari's sources at a pinned commit.

If an upstream or pymecari issue affects uMecari users (for example a crash reachable through
`MecariAnalyzer.Analyze` or a malicious model accepted by `CreateFromBytes`), please report it to
pymecari (or upstream) **and also** tell us privately, so we can bump the pinned version and ship a
release.

## Security design notes

These describe the intended behaviour. If you find a case where uMecari does not behave like this,
that is a bug worth reporting.

### Model download and integrity

- uMecari does **not** ship model files. By default models are downloaded over **HTTPS** from the
  official upstream release (`MecariModelCatalog.BaseUrl`, release `models-20261212`), or from a
  URL you configure yourself through a custom `specResolver` / `MecariModelSpec.WithUrl`.
- Each download is written to `<file>.partial`, checked against the **size and SHA256 compiled into
  `MecariModelCatalog`**, and only then renamed atomically to the final file name. A final model
  file is never partial, and a file that fails the check is never loaded by `CreateAsync`.
- A custom URL keeps the compiled size and SHA256, so a mirror cannot substitute a different model.
- Oversized responses (above `SizeBytes * MaxSizeFactor`, default 2×) are aborted.
- See [docs/MODELS.md](docs/MODELS.md) for the cache layout, locking and error kinds.

### No network or file I/O at startup

- Nothing is downloaded or read at assembly load / type initialization. Network access happens
  only when you call `MecariAnalyzer.CreateAsync`, `MecariModelManager.EnsureModelAsync` or
  `DownloadAsync`.
- **Offline mode:** `MecariModelManager.OfflineMode = true` or the environment variable
  `UMECARI_OFFLINE=1` (`true` / `yes` also accepted) makes the manager never touch the network.

### Untrusted model bytes

- `MecariAnalyzer.CreateFromBytes` / `CreateFromFile` accept arbitrary bytes. When the bytes come
  from a source you do not fully control (Addressables, asset bundles, a CDN, user content),
  validate them first with `MecariModelSource.Validate(bytes, spec)` (size + SHA256), or use
  `MecariModelSource.ReadAllAsync(stream, spec)` / `LoadBytesAsync(path, spec)`.
- Treat models from unknown sources as untrusted input to native code.

### Native library

The native library is pymecari's implementation of the C ABI. The contract
(`native/include/mecari_capi/mecari_capi.h`, a copy of pymecari's header) requires the following;
the behaviour comes from pymecari's implementation, not from uMecari code:

- The FlatBuffer model is checked with `flatbuffers::Verifier` before use; corrupted or unsupported
  models return `MECARI_INVALID_ARGUMENT`.
- XZ decompression is bounded: output by `MaxDecompressedBytes` (`MecariSettings`, `0` = library
  default **512 MiB**), decoder memory fixed at **256 MiB**.
- Invalid UTF-8 input is rejected with `MECARI_INVALID_ARGUMENT`.
- No exception crosses the C boundary (the core is built with `-fno-exceptions`), and the library
  does not write to stdout/stderr or abort on bad input.
- Exported symbols are limited to the **12 ABI v1 functions**; `scripts/smoke_native.sh` checks
  this on every CI build (strictly on macOS / Linux).
- On the uMecari side, every returned buffer is released with `mecari_free`; engines are owned by a
  `SafeHandle` and destroyed only after the last in-flight call returns.

### Native binaries

- Release binaries are built by GitHub Actions (`release.yml`) from the pinned pymecari commit
  (`native/upstream/PYMECARI`); the build script checks that pymecari's google/mecari submodule is
  at the pinned upstream commit. Each release is to carry `SHA256SUMS` and `build_info.json`
  (pymecari commit, upstream commit, compiler). No release has been published yet
  (see [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md)).
- The Android and WebGL builds apply small staged patches on top of the pinned pymecari workspace;
  each one is listed with its reason in
  [docs/design/UPSTREAM_PROPOSALS.md](docs/design/UPSTREAM_PROPOSALS.md).
- The binaries are currently **not code-signed or notarized**. On macOS, Gatekeeper may block a
  downloaded library; see [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md). Verify the SHA256
  against the release's `SHA256SUMS` if you obtained the binaries from somewhere else.

<!-- TODO(verify): code signing / notarization of the macOS and Windows binaries, and build provenance attestations for release artifacts. -->

### CI

- Third-party actions are pinned to full commit SHAs.
- Workflows default to `permissions: contents: read`; write permissions are granted per job only
  where a release needs them.
- Unity license secrets are never exposed to untrusted code: workflows use `pull_request` (never
  `pull_request_target`), where GitHub withholds secrets from forks, and Unity jobs are skipped for
  pull requests from forks and Dependabot.
