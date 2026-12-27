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

## Follow-up on 2026-12-26

These checks used isolated development copies with the preview ABI and models-20261212.
The Windows Editor tests used Unity 6000.3.19f1. This is not a release sign-off.

- **D1–D2.** The preceding local archive updated from preview.2 on Windows
  6000.0.85f2, 6000.3.19f1 and 6000.5.11f1. A missing or incompatible DLL
  failed explicitly on Mono and IL2CPP. Restoring the verified DLL and restarting
  restored inference. A .NET cache owner was stopped after writing 4 KiB while
  the Editor waited. The cancelled wait, retry, SHA check and offline Editor
  restart succeeded. Repeat the two-process test without Unity on Windows or
  Linux with `python -IB scripts/ci/model_cache_race.py --models "$MODELS"`.
  The transport copies the verified Readings file locally. The test only
  interrupts its own child. The Linux run used WSL.
- **S1–S3, L2–L3.** An automated graphical Editor run processed the 107
  Japanese records. After reversing the input and restarting, JSON records
  matched by ID, including the separate readings of 0004 and 0005. The extra
  English record and original columns survived CSV round-trip. Changing one
  source raised a review warning. Switching grade, always and never settings
  preserved the proposal. A truncated review failed without replacing the
  active one. The promotion test now protects comments and explicit zero.
- **S2.** In a disposable copy, enable checkpoints, save at 64 of 10,000
  records and interrupt that Editor. In another copy trigger script compilation
  after the first save. Reopen the first complete checkpoint in each, bind the
  same script and compare JSON Lines with a fresh run. Both exports matched
  byte for byte. A single graphical run took 65.944 s and had a maximum
  Editor update gap of 1.156 s under concurrent load. This includes startup
  work and does not measure input latency. The earlier isolated Linux tmpfs
  tests preserved the old output on both ENOSPC and a read-only volume.
- **S4.** The fixed-size parentheses fixture exceeded the 135-unit height
  at 28 points. With automatic sizing, the three TMP paths fitted the tested
  360 and 260 unit widths at 1.2 scale. Both external libraries kept the
  readings above their base text in the two test images. Parentheses can wrap
  mid-reading. Use `scripts/ci/ruby_components.py` with local TMP essentials
  and fonts as described in [validation](VALIDATION.md). These fixtures are
  manually authored, independent of model accuracy.
- **L1.** The Windows Development Player with Localization 1.5.8 and
  Addressables 2.9.1 passed 141 assertions. A supplemental catalog on loopback
  returned HTTP 503, then succeeded at the same URL. Local tables remained
  available. The test observed 4,096 separate entry handles becoming invalid
  after completion while refreshing the display. This checks automatic release
  for the sampled requests, not process-wide leak freedom. Package removal
  compiled. Only the disposable development build allows local HTTP.

### Remaining host checks

Run the consumer command above from each native host with the same archive and
model manifest. Record `uname -m`, Editor patch, lock file and both XML reports.
Run the five models and temperature case on each Player per [Player probes](PLAYER_PROBES.md).
WSL Player execution is separate from native Linux Editor coverage. On macOS,
run `lipo -archs` and `codesign --verify --strict --verbose=2` on the packaged
dylib, check the signed app and notarization separately and record which CPU
actually loaded each slice. The preview dylib has an LC_CODE_SIGNATURE command
on arm64 only. Its presence does not establish publisher identity or notarization.
Linux desktop Editor, Mac runtime, manual creator review and final archive
acceptance remain open. Keep single-project inference exclusion unverified.

## Candidate regression tests

- `Scenario_LargeUnfilteredReviewUsesOriginalRows` checks 10,000 records with and
  without filtering. The full list is reused in an unfiltered repaint.
- `scenario_scale.py` invalidates one row at index 0 and 64 rows starting at
  index 128. The first checkpoint must leave only one stale row. Its final
  export must equal the full generation. Keep cancellation and restart tests.
- `scenario_player.py` exercises text clusters and checks navigation with a
  long line in a separate display project. Inspect both screenshots.
- `localization_player.py --memory-cycles 16` records managed live bytes after
  collection and Unity total allocated bytes after each group of 4,096
  refreshes. These counters do not measure process RSS or GPU allocations.

### Windows development measurements

On Windows x64 (Ryzen 9 5900X, Unity 6000.3.19f1), the graphical Editor
processed 10,000 rows with cached Readings in 66.979, 64.117 and 64.866 s
before the scheduling change. It took 35.242, 34.133 and 33.588 s after
the change. All six JSON Lines exports matched the prior full generation.
These runs preceded the sparse checkpoint fix. They used full regeneration
without intermediate saves. Do not extrapolate to a foreground game.

The timed region ran from generation start through the final validation of
the review. The probe sampled Editor updates, collection counts and the
Profiler's main thread and GC allocation counters. It saw 619–642 intervals
of 90–110 ms per run before the change and 319–323 afterwards. Waiting for
a worker and then unconditionally yielding again had a cost on this update
schedule. The longest gaps were 375 ms before and 199 ms after. Both coincided
with collections. This does not establish GC as the sole cause or measure
input latency. Background scheduling, disk activity and startup remain
confounders. Do not combine these trials with the earlier interactive series.

A separate batch-mode comparison on the same Editor reproduced a missing
checkpoint with 65 sparse edits in the earlier build. The revised build
wrote the review at 64, left one stale entry and exported the same data as a
fresh generation. With Localization removed, the 1,000-row and 10,000-row
full runs took 2.461 and 17.339 s with zero warnings. The latter reported
a process peak of 604,024,832 bytes and a maximum update gap of 12.761 ms.
These are single batch observations. They do not measure graphical input.

The separate Windows Localization development Player checked 2,061 displayed
results across 16 cycles. It observed 65,536 additional entry handles becoming
invalid. After collection, managed bytes ranged from 1,105,920 to 1,122,304.
Unity allocated bytes ranged from 42,004,477 to 42,006,303. The sample also
recovered from a local HTTP 503. The project compiled after removing
Localization. These are bounded observations, not a general leak guarantee.

### Upgrade rehearsal

On Windows Unity 6000.3.19f1, the same locally packed 0.1.0 archive passed an
upgrade from preview.2, rollback to preview.2 and fresh import and reopening
with all nine samples. The existing Furigana Demo scripts retained their
hashes through rollback. The original 102 GUIDs survived, and 27 plugin files
and metadata matched preview.2. Comparing the two Unity imports with
`scripts/ci/compare_unity_api.ps1` found no removed declarations among the
524 entries checked in Core, Runtime, Editor and the Furigana Demo assembly.
This comparison does not cover behavioral compatibility or every sample.
The local archive reuses preview binaries. Check the final packaged native
dependencies and redistribution notices per target before a release.

### Minimum Editor line

The [6000.0.87f1 release](https://unity.com/releases/editor/whats-new/6000.0.87f1)
is available. Its Windows Editor refused startup with exit code 198 on this
host because this patch requires [extended LTS access](https://unity.com/releases/unity-6/support).
No candidate import or tests ran on that patch. Keep the exact patch separate
from the 6000.0.85f2 results. The package minimum remains Unity 6000.0.

### Filtered review and export checks

Run the [creator checklist](SCENARIO_ja.md) in a fresh project. Keep the
independent creator's notes separate from automated results.

- Select a locale absent from the current review, then remove a reviewed ID
  from a copy of the input. Both JSON Lines and the display table must refuse
  the stale review. Reimport and check the remaining IDs before saving again.
- The schema 1 JSON Lines field hiddenRubyStarts is an optional sorted array
  of UTF-16 starts. The full ruby list stays available. Use the updated
  sample and re-export older data if the text itself contains parenthesized
  readings. The regression in the standalone Player reveals only the first
  character of 一(いち)と本 at step one when the first annotation is hidden.
- On Windows x64 with Unity 6000.3.19f1, import 10,000 records and clear the
  filter between trials. Send an IMGUI KeyDown for 1 to the focused search
  field and wait for the first Repaint showing 3,439 matches. After four
  warmups the 80 samples per revision gave median / p95 / p99 times of
  38.373 / 57.641 / 77.143 ms at 49e4fcb and 23.468 / 35.872 / 39.762 ms
  with filtered list reuse. The probe timed Editor event dispatch through
  repaint in the window. Hardware input and display latency were outside
  the measurement. Repeat on the final candidate under comparable load.
