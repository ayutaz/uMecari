# uMecari documentation

uMecari is an unofficial, community-maintained Unity SDK for [Google Mecari](https://github.com/google/mecari).
Start with the [repository README](../README.md) ([日本語](../README_ja.md)) and the
[package manual](../Packages/com.ayutaz.umecari/Documentation~/index.md).

## Using uMecari

| Document | What it covers |
|---|---|
| [STATUS.md](STATUS.md) | What has been verified, on which platform, Unity version and pin. |
| [MODELS.md](MODELS.md) | The Mecari models, download, cache, integrity checks and offline use. |
| [API.md](API.md) | API reference: analyzer, results, settings, model manager, exceptions. |
| [PHONEMES.md](PHONEMES.md) | Phoneme and prosody-symbol conversion for TTS, and how it differs from pymecari. |
| [MOBILE.md](MOBILE.md) | Android and iOS: how the native libraries are built, their status, Unity IL2CPP players. |
| [WEBGL.md](WEBGL.md) | WebGL: the wasm archive, the WebGL backend, loading models in the browser. |
| [TROUBLESHOOTING.md](TROUBLESHOOTING.md) | Common errors and how to fix them. |
| [BENCHMARKS.md](BENCHMARKS.md) | Measured speed, memory and size numbers, with their environments. |

## Developing uMecari

| Document | What it covers |
|---|---|
| [BUILDING.md](BUILDING.md) | Building the native library from the pinned pymecari sources, per platform. |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Assemblies, backends, the C ABI boundary and the threading model. |
| [CI_SETUP.md](CI_SETUP.md) | GitHub Actions workflows, what runs without a Unity license, secrets. |
| [PLAYER_CHECKS.md](PLAYER_CHECKS.md) | Running locally built Windows / Linux players on GitHub-hosted runners, without a Unity license. |
| [DISTRIBUTION.md](DISTRIBUTION.md) | How native binaries reach users: the `upm` branch, release `.tgz`, package sizes. |
| [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) | Manual checks before publishing a release, and the last results. |
| [ROADMAP.md](ROADMAP.md) | Phases of the project and the state of each item. |
| [NATIVE_REQUIREMENTS.md](NATIVE_REQUIREMENTS.md) | What uMecari needs from pymecari's native side: release artifacts, ABI and JSON. |

Contribution rules are in [CONTRIBUTING.md](../CONTRIBUTING.md); security reports go through
[SECURITY.md](../SECURITY.md).

## Internal records

| Document | What it covers |
|---|---|
| [RESEARCH.md](RESEARCH.md) | Background research and investigation notes (dated; may be out of date). |
| [design/CONTRACT.md](design/CONTRACT.md) | Internal contract: assemblies, folder ownership and shared signatures. |
| [design/UPSTREAM_PROPOSALS.md](design/UPSTREAM_PROPOSALS.md) | Proposals and staged patches handed to pymecari, and which were adopted. |
