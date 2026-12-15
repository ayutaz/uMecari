# Batch Analysis

Analyzes many sentences at once with `MecariAnalyzer.AnalyzeBatchAsync`, with a progress bar,
a Cancel button and the elapsed time.

## Import

1. Open **Window > Package Manager**, select **uMecari**, open the **Samples** tab.
2. Click **Import** next to **Batch Analysis**.

## Run

1. Create an empty GameObject and add the **Batch Analysis Sample** component
   (`UMecari.Samples.Batch.BatchAnalysisSample`). No other setup is needed.
2. Enter Play Mode, edit the sentences (one per line; empty lines are skipped) and press **Run**.

## Model

`MecariModel.PronsPitch` (`mecari_prons_pitch.bin.xz`, about 26 MB), downloaded on first use and
cached under `Application.persistentDataPath/uMecari/`. Change it with the `Model` field.

## What to expect

- **Repeat** analyzes the list several times so the batch is long enough to watch the progress
  bar and try **Cancel**.
- **Concurrency**: `maxConcurrency` passed to `AnalyzeBatchAsync` (0 = the default,
  `MecariSettings.DefaultMaxConcurrency`, i.e. the processor count).
- Progress is reported through `IProgress<MecariBatchProgress>` (`Completed` / `Total`). The
  `Progress<T>` instance is created on the main thread, so the callbacks run on the main thread.
- **Cancel** cancels a `CancellationTokenSource`: no new items start, items already running
  finish, and the task ends with `OperationCanceledException`, which the sample catches and
  reports as "Cancelled".
- After completion the total time and the time per sentence are shown, followed by each
  sentence and its katakana pronunciation (the first 200 rows; results keep the input order).

The main thread is never blocked: analysis runs on the thread pool.

## Japanese fonts

The default IMGUI font may not render Japanese on every platform. Assign a font with Japanese
glyphs to the **Japanese Font** field if you see boxes instead of kana.
