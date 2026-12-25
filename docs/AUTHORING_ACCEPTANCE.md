# Desktop and authoring acceptance for 0.1.0

Use a clean consumer per Editor and archive. Keep the preview ABI and its
models-20261212 data separate from experimental ABI tests. Save a hash for the
source tree, archive, each plugin, model and report. Record OS, CPU, Unity
patch, backend, invocation and pass, failure and skip counts. Repeat affected
tests if the package changes. An unexecuted check remains open.

| ID | Regression or exercise | Completion evidence |
|---|---|---|
| D1 | Fresh install and preview update on Unity 6000.0, 6000.3 and 6000.5 | Resolved file hashes, real Readings, menu commands, restart and both test XML files including repeated play. Review actual windows separately. |
| D2 | Windows x64 Mono and IL2CPP | Five models plus the temperature case. Verify failure and recovery for cache, DLL, cancellation, offline and disposal cases. |
| D3 | Linux x86_64 Editor and both Players | Run the same inputs on Linux. Record WSL separately. |
| D4 | macOS Editor, Mono and IL2CPP | Check both Universal slices, signature and notarization state. Record the CPU used for each run. |
| S1 | Reorder 107 sample lines, edit and reload a review | Preserve 0004 and 0005, unknown columns, markup and English. Verify Undo and compare incremental output to a fresh regeneration. |
| S2 | Interrupt and resume work | Compare committed bytes after cancellation, shutdown, write failure and concurrent edits. Record interactive UI latency separately from batch measurements. |
| S3 | Compare fixed labels against Readings | Record exact, extra, missing, boundary and reading errors before and after the dictionary. Check original text round trips. |
| S4 | Replay in a separate project | Inspect both BuildReport and files. Check typewriter boundaries, fallback fonts, wrapping, long readings, scale and untrusted text. |
| L1 | Localization with and without the optional package | Check actual locale, complex Smart Strings, stale requests, release of handles and Addressables failures. Verify source table metadata. |
| L2 | Grade table and exceptions | Regenerate the table from the cited PDF, verify all 1,026 unique characters and switch visibility without replacing the proposal. |
| L3 | Scoped dictionary edits | Check both TSV purposes, empty accent versus zero, Undo/Redo, affected rows and the whole-kanji-run option. |

## Reproduce

Run from a checkout. Set UNITY to the host Editor executable, PATCH to its exact
version, MODELS to the verified model directory and TGZ and SHA256 to the archive
and its independently recorded digest. OUT must be a new path. For an upgrade,
add --preview with the path to the published 0.1.0-preview.2 tarball.
Keep a separate run for clean installation.

```sh
python -IB scripts/ci/desktop_consumer.py --editor "$UNITY" --unity "$PATCH" \
  --models "$MODELS" --tar "$TGZ" --sha256 "$SHA256" --out "$OUT"
```

Run the standard five [Player checks](PLAYER_PROBES.md). For the temperature
regression use PronsPitch with the additional Player argument
`-umecariText "今朝の気温は-5度まで下がった。"`. Validate the separate JSON using
`scripts/ci/player_run.py check-smoke` with the usual platform, model,
backend and version arguments plus `--case temperature`. The reference is
`number-004` in tests/golden/prons_pitch.jsonl. Keep the default weather
check. The two cases must reject each other's reports.

For the Linux x64 .NET 8 write-failure probe run
`python3 -IB scripts/ci/scenario_write_faults.py`. The probe limits only a
temporary child process, then interrupts a second writer in its own temporary
directory. This exercises a file size limit. A full volume requires a separate
test. Never use a working project for fault injection.

Run ScenarioTests.NativeRuby with real Readings. Its two label summaries cover
the same twelve hand-authored cases before and after two dictionary entries.
Do not extrapolate to general corpus accuracy. The Windows scenario_player.py,
scenario_scale.py and localization_player.py probes each require an independent
output directory. See [validation](VALIDATION.md) for historical results.
The supported way to exclude inference is a separate display project. Automatic
exclusion from a single authoring project remains unverified.

## Development observations

These are local, unreleased checks on the preview native libraries and models-20261212.
They do not establish release readiness.

- ✅ Windows x64, Unity 6000.3.19f1. Fresh tarball authoring passed 19 EditMode
  and 34 PlayMode tests including four native cases. A second project displayed
  the exported data without the SDK. A separate Localization 1.5.8 Player
  passed 12 checks and the project compiled after package removal.
- ✅ Windows x64 and Linux x86_64 on WSL. .NET 8 passed the missing-library
  test and 2,147 desktop tests on each. Both Mono and IL2CPP Players ran five
  models and the negative-temperature case per platform.
- ✅ Windows batch mode, Unity 6000.3.19f1. One 10,000-row run completed in
  32.664 s. Cancelling at 64 of 1,000 rows, reopening and resuming produced
  the same review as a fresh run. The 12 fixed label cases had 13 of 14 exact
  spans with one boundary difference and one extra span. With two project
  dictionary entries all 14 matched.
- 🚧 Interactive review, actual disk exhaustion, a remote Addressables outage,
  Linux Editor, macOS execution and the full rendering matrix remain open.
  <!-- TODO(verify): repeat on each host using one final signed-off archive. -->
