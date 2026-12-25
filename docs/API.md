# uMecari API reference

> uMecari is an **unofficial**, community-maintained Unity SDK for [Google Mecari](https://github.com/google/mecari). It is not a Google product and is not affiliated with or endorsed by Google.

The public C# API of the `com.ayutaz.umecari` package: what each type and member does, which thread
may call it, and what it throws. Start with [MecariAnalyzer](#mecarianalyzer); most apps need nothing
else.

Related: design in [ARCHITECTURE.md](ARCHITECTURE.md); models, caching and download errors in
[MODELS.md](MODELS.md); phonemes and prosody in [PHONEMES.md](PHONEMES.md); verified platforms in
[STATUS.md](STATUS.md).

Status legend: ✅ Verified / 🚧 In progress / ❌ Not supported / ⏳ Planned

Thread-safety column: **any** = safe from any thread, concurrently; **main** = Unity main thread
only; **—** = immutable data, safe to read from any thread.

Contents:
[MecariAnalyzer](#mecarianalyzer) ·
[MecariSettings](#mecarisettings) ·
[MecariBatchProgress](#mecaribatchprogress) ·
[MecariRuntime](#mecariruntime) ·
[Async APIs and WebGL](#async-apis-and-webgl) ·
[Result types](#result-types) ·
[Enums](#enums) ·
[Exceptions](#exceptions) ·
[MecariKana](#mecarikana) ·
[Utf8Offsets](#umecaritextutf8offsets) ·
[Model management](#model-management) ·
[UMecari.Backend](#umecaribackend) ·
[NativeBackend](#umecariinteropnativebackend) ·
[UMecari.Json](#umecarijson) ·
[UMecari.Unity](#umecariunity) ·
[UMecari.Phonemes](#umecariphonemes) ·
[UMecari.Unity.WebGL](#umecariunitywebgl) ·
[Editor](#editor-menu-items)

---

## Quick example

```csharp
using UMecari;
using UnityEngine;

using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);
MecariAnalysisResult r = await analyzer.AnalyzeAsync("今日はいい天気ですね。");
Debug.Log(r.Pronunciation);
foreach (MecariToken t in r.Tokens)
    Debug.Log($"{t.Surface} [{t.Start},{t.End}) {t.Pronunciation}");
foreach (MecariAccentPhrase p in r.AccentPhrases)
    Debug.Log($"{p.Text} {p.Pronunciation} accent={(p.AccentType?.ToString() ?? "unknown")}");
```

Output with the `prons_pitch` model (from `tests/golden/prons_pitch.jsonl`, real library):

| | Value |
|---|---|
| `r.Pronunciation` | `きょーわいーてんきですね` |
| Tokens | 今日 = きょー (phrase start, part accent 1), は = わ (0), いい = いー (phrase start, 1), 天気 = てんき (phrase start, 1), です = です (0), ね = ね (0), 。 = special `sil-m` (part `AccentType` is `null`) |
| Accent phrases | 今日は (1, HLL), いい (1, HL), 天気ですね (1, HLLLLL) |

The same output was returned by real Unity players (Mono, IL2CPP, WebGL); which ones is listed in
[STATUS.md](STATUS.md).

---

## MecariAnalyzer

`namespace UMecari` — `public sealed class MecariAnalyzer : IDisposable`

A loaded Mecari model. One analyzer owns one engine of its backend. Analysis is thread-safe.

### Creation

| Member | Thread | Description |
|---|---|---|
| `static Task<MecariAnalyzer> CreateAsync(MecariModel model, MecariSettings? settings = null, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)` | any | Ensures the official model is cached through `settings.ModelManager ?? MecariModelManager.Default` (downloads and verifies SHA256 when needed), then loads it on a thread-pool thread (inline on WebGL players, see [Async APIs and WebGL](#async-apis-and-webgl)). `ModelInfo` gets the catalog name, release and SHA256. In Unity, await it; do not block the main thread on it (the Unity downloader runs on the main thread). |
| `static Task<MecariAnalyzer> CreateFromFileAsync(string path, MecariSettings? settings = null, CancellationToken cancellationToken = default)` | any | Loads a `.bin.xz` or raw `.bin` file on a thread-pool thread (inline on WebGL players). An already-cancelled token throws at once. If the file name is an official one (e.g. `mecari_prons_pitch.bin.xz`), `ModelInfo.Name` is set. No hash check. |
| `static MecariAnalyzer CreateFromFile(string path, MecariSettings? settings = null)` | any (blocks) | Synchronous version. Prefer the async one on the main thread. |
| `static MecariAnalyzer CreateFromBytes(byte[] modelBytes, MecariSettings? settings = null, string? modelName = null)` | any (blocks) | Loads from bytes. The backend copies them; you may drop the array afterwards. No hash check (use `MecariModelSource.Validate`). |
| `static MecariAnalyzer CreateFromBytes(ReadOnlySpan<byte> modelBytes, MecariSettings? settings = null, string? modelName = null)` | any (blocks) | Span overload. |

Errors: `MecariModelException` (`NotFound`, `LoadFailed`, `TooLarge`, and from `CreateAsync` also
`IntegrityMismatch`, `DownloadFailed` / `MecariDownloadException`, `Busy`), `MecariNativeException`
(library missing / ABI mismatch / no backend on WebGL), `OperationCanceledException` (the token was
cancelled, or `MecariRuntime.ShutdownAll()` ran while the analyzer was being created — the analyzer is
then already disposed, see [MecariRuntime](#mecariruntime)).

### Properties

| Member | Thread | Description |
|---|---|---|
| `MecariModelInfo ModelInfo { get; }` | any | Engine info (pron type, pitch accent, model kind) plus catalog metadata when known. |
| `IMecariBackend Backend { get; }` | any | Backend running this analyzer (`"native"`, `"webgl"`, ...). |
| `bool IsDisposed { get; }` | any | |

### Analysis

| Member | Thread | Description |
|---|---|---|
| `MecariAnalysisResult Analyze(string text)` | any, concurrent | Runs on the calling thread (blocks it). |
| `Task<MecariAnalysisResult> AnalyzeAsync(string text, CancellationToken cancellationToken = default)` | any | Runs on a thread-pool thread (inline on WebGL players, where the returned task is already completed). Cancellation is checked before the native call starts; a running native call cannot be interrupted (it runs to completion and its result is discarded). |
| `Task<IReadOnlyList<MecariAnalysisResult>> AnalyzeBatchAsync(IEnumerable<string> texts, int maxConcurrency = 0, IProgress<MecariBatchProgress>? progress = null, CancellationToken cancellationToken = default)` | any | Bounded parallelism (`0` = `MecariSettings.DefaultMaxConcurrency`; negative → `ArgumentOutOfRangeException`). Results keep input order. On cancellation no new items start, running items finish and the task is cancelled; on the first failure no new items start and that failure is thrown. `null` items throw `ArgumentException`. Progress is reported from worker threads (a `Progress<T>` created on the main thread posts back to it). On WebGL players items run one by one on the calling thread. |
| `void Dispose()` | any | Idempotent. Safe while other threads are analyzing: the engine is destroyed after the last in-flight call returns. Later calls throw `ObjectDisposedException`. |

Errors during analysis: `MecariAnalysisException` (native error such as invalid UTF-8, or
malformed / inconsistent native output), `ObjectDisposedException`, `ArgumentNullException`.

---

## MecariSettings

`namespace UMecari` — `public sealed class MecariSettings`

| Member | Default | Description |
|---|---|---|
| `ulong MaxDecompressedBytes { get; set; }` | `0` | Upper bound of the decompressed model size. `0` = library default (512 MiB, per `mecari_capi.h`). |
| `bool KeepRawJson { get; set; }` | `false` | Keep the native JSON in `MecariAnalysisResult.RawJson`. |
| `int DefaultMaxConcurrency { get; set; }` | `Environment.ProcessorCount` | Default parallelism of `AnalyzeBatchAsync`. Values ≤ 0 fall back to `ProcessorCount`. |
| `Backend.IMecariBackend? Backend { get; set; }` | `null` | `null` = `MecariBackends.Default`. |
| `MecariModelManager? ModelManager { get; set; }` | `null` | Used by `CreateAsync`. `null` = `MecariModelManager.Default`. |
| `MecariSettings Clone()` | | Shallow copy. |

Settings are read when the analyzer is created; changing them later has no effect on it.

## MecariBatchProgress

`namespace UMecari` — `public readonly struct MecariBatchProgress`

| Member | Description |
|---|---|
| `MecariBatchProgress(int completed, int total)` | |
| `int Completed { get; }` | Finished items. |
| `int Total { get; }` | Items in the batch. |

## MecariRuntime

`namespace UMecari` — `public static class MecariRuntime`

| Member | Thread | Description |
|---|---|---|
| `static int LiveAnalyzerCount { get; }` | any | Analyzers that are neither disposed nor garbage-collected (weak registry). |
| `static void ShutdownAll()` | any | Disposes every live analyzer; errors of individual analyzers are swallowed. Called automatically by the Unity layer before domain reload, when leaving Play Mode and on quit. |

Every `ShutdownAll()` starts a new *shutdown generation*. Each creation path (`CreateAsync`,
`CreateFromFile*`, `CreateFromBytes`, `MecariUnityAnalyzer.CreateFromBytesAsync`) captures the
generation when it starts; an analyzer whose creation finishes after a later `ShutdownAll()` (for
example one still loading on a worker thread while Play Mode exits) is disposed at once and the
creation throws `OperationCanceledException`, so no engine outlives a shutdown.

## Async APIs and WebGL

The Core `*Async` APIs run their work through an internal runner (`MecariTaskRunner`):

- On threaded platforms the work runs with `Task.Run`.
- In WebGL players (`UNITY_WEBGL && !UNITY_EDITOR`, no threads) the work runs **inline on the calling
  thread** and an already-completed task is returned. An already-cancelled token gives a cancelled task
  without running the work; exceptions are carried by the task (never thrown synchronously), as with
  `Task.Run`.

This applies to `MecariAnalyzer.CreateAsync` (loading step), `CreateFromFileAsync`, `AnalyzeAsync`,
`AnalyzeBatchAsync`, `MecariUnityAnalyzer.CreateFromBytesAsync` and `MecariModelSource.LoadBytesAsync`;
`MecariModelManager.ComputeFileSha256Async` and the StreamingAssets hash check also hash synchronously
on WebGL players. Model loading therefore blocks the frame on WebGL.
In WebGL players the Unity glue (`MecariStreamingAssets`, `MecariUnityAnalyzer`) resumes its `await`s on
the captured main-thread context instead of `ConfigureAwait(false)`, because a continuation queued to the
ThreadPool never runs there.

- ✅ `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync` followed by analysis runs in WebGL players.
- 🚧 Paths with real asynchronous work on WebGL (model download through `CreateAsync`, download retries
  with `Task.Delay`) have not been run in a browser.
<!-- TODO(verify): model download / retry paths in a Unity WebGL player in a browser. -->

---

## Result types

All result types are immutable. They can be read from any thread.

### MecariAnalysisResult

`public sealed class MecariAnalysisResult`

| Member | Description |
|---|---|
| `string Text` | Original input. |
| `string NormalizedText` | Text after Mecari's input normalization (`NormalizeAndRewrite`). |
| `bool HasNormalizationChanges` | |
| `bool HasPitchAccent` | The model predicts pitch accent (`*_pitch` models). |
| `string TrailingWhitespace` | Original text after the last token. |
| `IReadOnlyList<MecariToken> Tokens` | Tokens in order. |
| `IReadOnlyList<MecariAccentPhrase> AccentPhrases` | Accent phrases. Empty when the model has no pitch accent. |
| `MecariModelInfo? Model` | Model that produced the result. |
| `string? RawJson` | Native ABI v1 JSON when `MecariSettings.KeepRawJson` is true. |
| `string Pronunciation` | Reading (readings models) or pronunciation (prons models) of the whole text, hiragana, special parts skipped. Use `MecariKana.ToKatakana` for katakana. |

### MecariToken

`public sealed class MecariToken` — Mecari does not predict part-of-speech or lemma, so there are no such fields.

| Member | Description |
|---|---|
| `int Index` | Index in `Tokens`. |
| `string Surface` | Slice of the **original** input: `Text.Substring(Start, End - Start)`. |
| `string NormalizedSurface` | Slice of `NormalizedText`. |
| `string LeadingWhitespace` | Original text between the previous token and this one. |
| `int Start`, `int End` | UTF-16 code unit offsets (C# string indices) into the original text. |
| `int Utf8Start`, `int Utf8End` | UTF-8 byte offsets into the original text (as reported natively). |
| `int NormalizedStart`, `int NormalizedEnd` | UTF-16 offsets into the normalized text. |
| `int NormalizedUtf8Start`, `int NormalizedUtf8End` | UTF-8 byte offsets into the normalized text. |
| `bool IsSemiotic` | Numbers, dates, times, amounts, ... |
| `string? SemioticType` | Semiotic class name when upstream provides one, otherwise `null`. The golden corpus generated with the pymecari-built library contains e.g. `"INTEGER"`, `"DIGITS"`, `"DIGITS_EN"`, `"MONEY"`, `"DECIMAL"`, `"FRACTION"`, `"TIME_OF_DAY_24"`, `"DATE_YMD"`. |
| `IReadOnlyList<MecariPronPart> PronParts` | Pronunciation parts. |
| `string Pronunciation` | Concatenation of the non-special parts (hiragana). |

### MecariPronPart

`public sealed class MecariPronPart`

| Member | Description |
|---|---|
| `string Pronunciation` | Reading or pronunciation as output by Mecari (hiragana). |
| `IReadOnlyList<string> Moras` | `Pronunciation` split into moras (official `SplitIntoMorasForRuby`). Empty for special parts. |
| `bool IsSpecial` | Special pronunciations: `∅`, `*`, `sil`, `sil-s` / `sil-m` / `sil-l` (pauses). |
| `bool IsForeignScript` | Comes from foreign-script (e.g. Latin) to kana conversion. |
| `bool HasAccent` | `false` when there is no accent information for this part (model without pitch accent, special parts, or upstream reports none, e.g. a word longer than its accent limit). `AccentType` is then `null`. |
| `bool PhraseStart` | An accent phrase starts at this part. |
| `int? AccentType` | Accent nucleus **local to this part**: 1-based mora position of the down-step within the part. `0` = no nucleus inside this part — **not necessarily heiban**, the nucleus may be in another part of the phrase. `null` = no accent information — never treat `null` as `0`. For the phrase-level value use `MecariAccentPhrase.AccentType`. |

### MecariAccentPhrase

`public sealed class MecariAccentPhrase` — built from `phrase_start` / `accent_type`. This is the
**lexical** (Tokyo-dialect) accent, **not** an acoustic F0 contour. Pauses (`sil*`, `*`) close a
phrase and belong to none.

| Member | Description |
|---|---|
| `int Index` | |
| `string Text` | Surface text of the phrase (original text, whole tokens). |
| `string Pronunciation` | Prons of the parts in the phrase concatenated. |
| `IReadOnlyList<string> Moras`, `int MoraCount` | Kana moras of the phrase (what accent types count; non-kana units are dropped). |
| `int? AccentType` | Phrase-level nucleus: 1-based mora index after which the pitch falls. **`0` = heiban (flat). `null` = unknown — never read `null` as `0`.** `null` when no part of the phrase has accent information (models without pitch accent), and also, in a pitch-accent result, when a part without accent information comes before any nucleus of the phrase (same rule as pymecari since `b481dc9`, proposed by uMecari — see [PHONEMES.md](PHONEMES.md#differences-from-pymecari)). |
| `int Start`, `int End` | UTF-16 offsets in the original text. |
| `IReadOnlyList<int> TokenIndices` | Contiguous token range from the first to the last token contributing a part. A token whose parts belong to two phrases is in both, so neighbouring `Start`/`End` ranges can overlap. |
| `IReadOnlyList<MecariPartRef> Parts` | Parts of the phrase. |
| `IReadOnlyList<bool> GetPitchPattern()` | High (`true`) / Low (`false`) per mora; empty when `AccentType` is null. |

### MecariPartRef

`public readonly struct MecariPartRef` — `int TokenIndex`, `int PartIndex`.

### MecariPitch

`public static class MecariPitch`

| Member | Description |
|---|---|
| `static bool[] Pattern(int moraCount, int? accentType)` | Lexical High/Low pattern: first mora low unless the nucleus is on it; heiban rises and stays high; type *n* is high from mora 2 to *n*. Empty array when `accentType` is null or `moraCount <= 0`. |

### MecariModelInfo

`public sealed class MecariModelInfo`

| Member | Description |
|---|---|
| `string? Name` | Model key such as `"prons_pitch"`, or null for custom bytes. |
| `string? Release` | Upstream release, e.g. `"models-20261212"` (set by `CreateAsync`). |
| `string? Sha256` | Lower-case hex when known (set by `CreateAsync`). |
| `string? Path` | Path of the loaded file, when loaded from a file. |
| `MecariPronType PronType` | Reported by the backend. |
| `MecariModelKind ModelKind` | |
| `bool HasPitchAccent` | |

---

## Enums

| Enum | Values |
|---|---|
| `MecariModel` | `Readings = 0`, `ReadingsPitch = 1`, `Prons = 2`, `PronsPitch = 3`, `Tenji = 4` (optional braille model, not in the required set) |
| `MecariPronType` | `Unknown = 0`, `Readings = 1` (ruby / furigana: 東京 = とうきょう, は = は), `Prons = 2` (TTS: 東京 = とーきょー, は = わ), `Tenji = 3` (braille) |
| `MecariModelKind` | `Unknown = 0`, `LinearAccent = 1` (`*_pitch`), `LinearPronOnly = 2` |
| `MecariStatusCode` | `Ok = 0`, `Cancelled = 1`, `Unknown = 2`, `InvalidArgument = 3`, `NotFound = 5`, `ResourceExhausted = 8`, `FailedPrecondition = 9`, `OutOfRange = 11`, `Unimplemented = 12`, `Internal = 13` (same values as `absl::StatusCode`) |
| `MecariModelErrorKind` | `NotFound = 0`, `DownloadFailed = 1`, `IntegrityMismatch = 2`, `LoadFailed = 3`, `TooLarge = 4`, `Busy = 5` |

Model status: `Readings`, `ReadingsPitch`, `Prons`, `PronsPitch` ✅ (each analyzed the 391-sentence golden
corpus with the real library). `Tenji` 🚧 not yet verified.
<!-- TODO(verify): Tenji model load + analysis with the real native library. -->

---

## Exceptions

| Type | Base | Extra members | When |
|---|---|---|---|
| `MecariException` | `Exception` | | Base of all uMecari exceptions. Ctors `(string message)`, `(string message, Exception? inner)`. |
| `MecariNativeException` | `MecariException` | `MecariStatusCode Status` | Native library missing, failed to load, wrong architecture, ABI mismatch, WebGL player with no registered backend, malformed engine/build info. |
| `MecariModelException` | `MecariException` | `MecariModelErrorKind Kind` | Model not found, download failure, hash mismatch, too large, lock busy, rejected by the loader. |
| `MecariDownloadException` (sealed) | `MecariModelException` (`Kind = DownloadFailed`) | `bool IsTransient`, `int? HttpStatusCode`, `static bool IsTransientStatus(int)` (5xx, 408, 429) | HTTP / network failures of a downloader. When the manager gives up after its retries it throws a `MecariDownloadException` that keeps `IsTransient` and `HttpStatusCode` of the last attempt (inner exception = that attempt). |
| `MecariAnalysisException` | `MecariException` | `MecariStatusCode Status` | Analysis failed (e.g. invalid UTF-8 → `InvalidArgument`) or the native output was malformed / inconsistent (`Internal`). |

Cancellation always surfaces as `OperationCanceledException` — also when a downloader reacts to the
cancelled token with another exception (`IOException`, `ObjectDisposedException`, an HTTP error) or
leaves a truncated file. Full mapping: [ARCHITECTURE.md §7](ARCHITECTURE.md#7-error-mapping). Model
error kinds: [MODELS.md §5](MODELS.md#5-error-kinds).

---

## MecariKana

`namespace UMecari` — `public static class MecariKana` (thread: any)

Converts only the full-width kana blocks. `ー`, half-width katakana, kanji, Latin, symbols and
special prons are returned unchanged.

| Member | Description |
|---|---|
| `static string ToKatakana(string s)` | Hiragana → katakana (ゝゞ → ヽヾ). |
| `static string ToHiragana(string s)` | Katakana → hiragana (ヽヾ → ゝゞ; ヷヸヹヺ unchanged). |
| `static char ToKatakana(char c)`, `static char ToHiragana(char c)` | Single character. |
| `static bool IsHiragana(char c)`, `static bool IsKatakana(char c)` | |

## UMecari.Text.Utf8Offsets

`public sealed class Utf8Offsets` — maps UTF-8 byte offsets of a string to UTF-16 indices and
back. Built once in O(n); lookups O(1). Immutable, thread: any.

| Member | Description |
|---|---|
| `static Utf8Offsets Build(string text)` | |
| `int Utf16Length`, `int Utf8Length` | |
| `bool HasLoneSurrogates` | Unpaired surrogates are sent natively as U+FFFD (3 bytes). |
| `bool IsAscii` | Identity mapping. |
| `bool TryToUtf16(long byteOffset, out int utf16Index)` / `int ToUtf16(long byteOffset)` | False / `ArgumentOutOfRangeException` when out of range or not on a code point boundary. |
| `bool TryToUtf8(int utf16Index, out int byteOffset)` / `int ToUtf8(int utf16Index)` | False / throws when out of range or inside a surrogate pair. |
| `static int CodePointIndex(string text, int utf16Index)` | Code point index (as used by Python bindings). |

---

## Model management

`namespace UMecari`. Behaviour, cache layout, offline mode, integrity checks and error kinds are
documented in [MODELS.md](MODELS.md).

### MecariModelCatalog

`public static class MecariModelCatalog`

| Member | Description |
|---|---|
| `const string Release = "models-20261212"`, `const string BaseUrl` | Upstream release and its download URL prefix (ends with `/`). |
| `static IReadOnlyList<MecariModelSpec> All`, `static IReadOnlyList<MecariModelSpec> Required` | All five official models (enum order); the four required ones (everything except `tenji`). |
| `static MecariModelSpec Get(MecariModel m)` | `ArgumentOutOfRangeException` for unknown values. |
| `static bool TryParseName(string name, out MecariModel m)` | Accepts the key (`"prons_pitch"`), the enum name (`"PronsPitch"`), hyphenated keys (`"prons-pitch"`) and release file names (`"mecari_prons_pitch.bin.xz"`, `".bin"`). Case-insensitive. |
| `static bool TryGetByFileName(string pathOrFileName, out MecariModelSpec spec)` | Official spec whose `FileName` equals the file-name part of the argument. |

### MecariModelSpec

`public sealed class MecariModelSpec` — one downloadable model file. Official specs come from the
catalog; custom ones (mirrors, re-hosting, tests) from the constructor or `WithUrl`.

| Member | Description |
|---|---|
| `MecariModelSpec(MecariModel model, string name, string fileName, string sha256, long sizeBytes, string url, string release, MecariPronType pronType, bool hasPitchAccent, bool isRequired)` | Validates its input: `name` non-empty; `fileName` and `release` must each be a single, non-rooted path segment (not `.` / `..`; no `/ \ : < > " \| ? *`, control characters or characters invalid in file names on the current OS), checked on every OS so the cache path stays inside the cache directory; `sizeBytes > 0`; `sha256` 64 hex characters (stored lower-case); `url` non-null. Violations throw `ArgumentException` / `ArgumentOutOfRangeException` / `ArgumentNullException`. |
| `Model`, `Name`, `FileName`, `Sha256`, `SizeBytes`, `Url`, `Release`, `PronType`, `HasPitchAccent`, `IsRequired` | `Release` is also the cache sub-directory. |
| `MecariModelSpec WithUrl(string url)` | Same spec with another download URL (integrity data kept). |
| `MecariModelInfo ToModelInfo(string? path, MecariModelKind kind = MecariModelKind.Unknown)` | |

### MecariModelManager

`public sealed class MecariModelManager` — downloads, caches and verifies model files. Methods may be
called from any thread; concurrent callers are serialised per model file (and across processes via a
`.lock` file). No file or network access at construction. In Unity, the default downloader runs on the
main thread — await, never block.

| Member | Description |
|---|---|
| `MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader = null)`, `MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader, Func<MecariModel, MecariModelSpec>? specResolver)` | `downloader` null = `HttpClientModelDownloader` created on first use; `specResolver` null = `MecariModelCatalog.Get` (use it for mirrors). |
| `static MecariModelManager Default { get; set; }`, `static bool IsDefaultExplicitlySet`, `static bool SetPlatformDefault(MecariModelManager manager)` | Process-wide default. `SetPlatformDefault` does nothing and returns false when the application assigned `Default`. |
| `static string GetDefaultCacheDirectory()`, `const string CacheDirEnvVar = "UMECARI_CACHE_DIR"`, `const string OfflineEnvVar = "UMECARI_OFFLINE"` | |
| `string CacheDirectory`, `IMecariModelDownloader Downloader` | |
| `bool OfflineMode { get; set; }` | Also true when `UMECARI_OFFLINE` is 1 / true / yes. |
| `int MaxRetries` (3), `TimeSpan RetryBaseDelay` (1 s, doubling, capped at 30 s), `TimeSpan LockTimeout` (10 min; `Timeout.InfiniteTimeSpan` = forever), `double MaxSizeFactor` (2) | |
| `MecariModelSpec GetSpec(MecariModel)`, `string GetModelPath(MecariModel)`, `bool IsCached(MecariModel)` | `IsCached` checks existence and size only (no hashing). |
| `Task<string> EnsureModelAsync(MecariModel model, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)` | Path of a verified model; downloads when missing or corrupt. |
| `Task<string> DownloadAsync(MecariModel model, bool force = false, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)` | `force` re-downloads; the old file stays until the new one is verified. Offline → `DownloadFailed`. |
| `Task<bool> VerifyAsync(MecariModel model, CancellationToken cancellationToken = default)` | Full size + SHA256 check; false when missing or wrong. |
| `bool Delete(MecariModel model)` | Deletes the model, its stamp and partial file; true when a model file was removed. **Blocks** the calling thread for up to `LockTimeout` while another caller or process holds the model lock (`Busy` after that). Do not call it on a thread an in-flight download needs (e.g. the Unity main thread with the `UnityWebRequest` transport). |
| `bool Delete(MecariModel model, TimeSpan lockTimeout)` | Waits at most `lockTimeout`. `TimeSpan.Zero` **never blocks**: it throws `MecariModelException` (`Busy`) at once when the model is being downloaded or verified. `Timeout.InfiniteTimeSpan` waits forever; other negative values throw `ArgumentOutOfRangeException`. The Editor Model Manager window uses `TimeSpan.Zero`. |
| `static string ComputeSha256(Stream / byte[] / ReadOnlySpan<byte>)` | Lower-case hex. |
| `static Task<string> ComputeFileSha256Async(string path, CancellationToken cancellationToken = default)` | Off the calling thread; inline (completed task) on WebGL players. |

Errors: `MecariModelException` with `NotFound` (offline and missing), `IntegrityMismatch`,
`DownloadFailed` (`MecariDownloadException` when the transport reported one), `TooLarge` or `Busy`;
`OperationCanceledException` on cancellation.

### Other model types

| Type | Members |
|---|---|
| `MecariModelSource` (static) | `const long DefaultMaxBytes` (256 MiB), `LoadBytes(path, spec = null)`, `LoadBytesAsync(path, spec = null, ct)` (inline on WebGL players), `ReadAll(stream, spec = null, maxBytes)`, `ReadAllAsync(stream, spec = null, maxBytes, ct)`, `Validate(ReadOnlySpan<byte>, spec)` (`IntegrityMismatch`), `Matches(bytes, spec)`, `TryIdentify(bytes, out spec)` |
| `MecariDownloadProgress` (readonly struct) | `MecariModel Model`, `long BytesReceived`, `long? TotalBytes`, `double? Fraction` |
| `IMecariModelDownloader` | `Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct)`. Contract (overwrite or resume the `.partial` file, throw `OperationCanceledException` / `MecariDownloadException`) in the XML docs and [MODELS.md](MODELS.md). |
| `HttpClientModelDownloader` (`IDisposable`) | Default transport outside Unity. Ctors `()` (shared `HttpClient`) and `(HttpClient client, bool ownsClient = false)`; `bool EnableResume` (true, HTTP Range), `TimeSpan StallTimeout` (60 s), `double MaxSizeFactor` (2). |

---

## UMecari.Backend

### IMecariBackend

`public interface IMecariBackend` — all members must be thread-safe.

| Member | Description |
|---|---|
| `string Name` | `"native"`, `"webgl"`, `"mock"`. |
| `bool IsRealInference` | `false` only for `MockBackend`. |
| `uint AbiVersion` | C ABI version (1). |
| `string BuildInfoJson` | Raw `mecari_build_info()` JSON. |
| `IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)` | Bytes are copied. `0` = library default. Throws `MecariModelException` on rejected models. |
| `string Normalize(string text, bool forBraille)` | Mecari input normalization (`NormalizeAndRewrite`). |
| `IReadOnlyList<string> SplitMoras(string pron)` | Official mora split. |
| `int CountMoras(string pron)` | |
| `bool IsSpecialPron(string pron)` | |

### IMecariEngineHandle

`public interface IMecariEngineHandle : IDisposable` — calls may run concurrently; `Dispose`
waits for in-flight calls and makes later calls throw `ObjectDisposedException`.

| Member | Description |
|---|---|
| `bool IsDisposed` | |
| `string InfoJson` | Raw `mecari_engine_info_json`. |
| `string AnalyzeJson(string text)` | Raw ABI v1 analysis JSON. Throws `MecariAnalysisException`. |
| `string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text)` | Same with caller-supplied UTF-8 bytes (for invalid-UTF-8 / embedded-NUL tests). |

The CLI-compatible corpus output (`mecari_engine_analyze_corpus`, formats `"mcorpus"` and `"ltsv"`,
implemented by pymecari's C ABI) is **not** part of this interface or of `MecariAnalyzer`. It is exposed
as `AnalyzeCorpus(string text, string outputFormat)` on the internal native engine handle (used by the
.NET tests) and on the public `MecariWebGLEngineHandle`. An unknown format throws
`MecariAnalysisException`.

### MecariBackends

`public static class MecariBackends` (thread: any)

| Member | Description |
|---|---|
| `static bool IsNativeSupported` | `false` on a WebGL player. |
| `static IMecariBackend Default` | Resolution order: `Override` → `Registered` → `NativeBackend.Shared`. On a WebGL player the registered backend is normally `MecariWebGLBackend`; `Default` throws `MecariNativeException` (`Unimplemented`) only if none is registered. A mock is never selected implicitly. |
| `static IMecariBackend Native` | The native backend; throws on WebGL. |
| `static IMecariBackend? Registered` | |
| `static void Register(IMecariBackend? backend)` | Registers the platform backend (on WebGL players `MecariWebGLBackend` registers itself). Only `IsRealInference == true` is accepted (`ArgumentException` otherwise); `null` unregisters. |
| `static IMecariBackend? Override { get; set; }` | Explicit override for tests/tools; any backend, including mocks. |

### MockBackend — tests only

`public sealed class MockBackend : IMecariBackend`

> **Warning.** `MockBackend` does **not** run Mecari. It returns deterministic fake kana
> (`IsRealInference == false`). It is never selected implicitly, cannot be registered as the
> platform backend, and must never be used to produce golden data or to claim that a platform works.

| Member | Description |
|---|---|
| `MockBackend(bool hasPitchAccent = true, MecariPronType pronType = MecariPronType.Prons)` | |
| `HasPitchAccent`, `PronType` | |
| `TimeSpan AnalyzeDelay { get; set; }` | Artificial delay for concurrency / cancellation tests. |
| `AnalyzeCallCount`, `SplitMorasCallCount`, `LiveEngineCount` | Counters for tests. |
| `static readonly string[] FakeKana`, `const string SpecialEmpty = "∅"`, `static IReadOnlyList<string> SplitMorasSimple(string)` | |

---

## UMecari.Interop.NativeBackend

`public sealed class NativeBackend : IMecariBackend` — P/Invoke backend over `mecari_capi` (C ABI v1),
the library built from pymecari at the commit pinned in `native/upstream/PYMECARI`.

| Member | Thread | Description |
|---|---|---|
| `static NativeBackend Shared` | any | Process-wide instance. |
| `NativeBackend()` | any | A backend for the real library (most callers use `Shared`). |
| `string Name` | any | `"native"`. |
| `bool IsRealInference` | any | `true`. |
| `uint AbiVersion` | any | Loads the library on first use. |
| `string BuildInfoJson` | any | Static build info from pymecari's library: `{"abi_version":1,"pymecari_native_version":"…","upstream_commit":"8c688b8…","compiler":"…","cxx_stdlib":"…","icu_data":"embedded"}`. `pymecari_native_version` names the pymecari commit (e.g. `0.1.dev1+gb481dc9`; libraries built before `b481dc9` read `0.0.0+unknown`). uMecari's separate `build/native/<label>/build_info.json` adds the pymecari commit. |
| `MecariBuildInfo BuildInfo` | any | Parsed build info. |
| `void EnsureLoaded()` | any | Loads the library and checks ABI v1. Throws `MecariNativeException` (`FailedPrecondition`) with an actionable message. An ABI mismatch or a failed type initialization is cached for the process; "library not found / wrong format / missing entry point" is retried on the next call (so installing the plugin and pressing Refresh in the Native Status window works without a restart). |
| `bool TryEnsureLoaded(out Exception? error)` | any | Non-throwing variant. |
| `CreateEngine`, `Normalize`, `SplitMoras`, `CountMoras`, `IsSpecialPron` | any | See `IMecariBackend`. |

Library names and search rules: [ARCHITECTURE.md §9](ARCHITECTURE.md#9-backend-selection-and-native-library-resolution).
Plain .NET: set `UMECARI_NATIVE_LIB` to the library path.

## UMecari.Json

Mostly internal plumbing, public for tests and tools.

| Type | Members |
|---|---|
| `MecariJsonParser` (static) | `ParseAnalysis(json, originalText, IMecariBackend backend, model = null, keepRawJson = false)`, `ParseAnalysis(json, originalText, Func<string, IReadOnlyList<string>> splitMoras, model = null, keepRawJson = false)`, `BuildAccentPhrases(originalText, tokens)`, `ParseEngineInfo(json)`, `ParseBuildInfo(json)`, `ParseStringArray(json)`, `ParsePronType(string?)`, `ParseModelKind(string?)` |
| `MecariEngineInfo` (readonly struct) | `HasPitchAccent`, `PronType`, `ModelKind` |
| `MecariBuildInfo` | `long? AbiVersion`, `string? NativeVersion` (`native_version` or `pymecari_native_version`), `string? UpstreamCommit`, `string? Compiler`, `IReadOnlyDictionary<string, object?> Fields` (all raw fields) |
| `MecariJsonReader`, `MecariJsonToken`, `MecariJsonException` (`: FormatException`, `int Position`) | Minimal forward-only, IL2CPP-safe JSON reader used by the parser (`static object? ParseValue(string)` for whole documents). Not intended for application code. |

`BuildAccentPhrases` implements the phrase and unknown-accent rules described under
[MecariAccentPhrase](#mecariaccentphrase); `ParseAnalysis` rejects a part with `has_accent == true` and
`accent_type == null` or negative as inconsistent (`MecariAnalysisException`, `Internal`).

---

## UMecari.Unity

Assembly `UMecari.Runtime` (Unity only).

### MecariUnityAnalyzer

`public static class MecariUnityAnalyzer`

| Member | Thread | Description |
|---|---|---|
| `static Task<MecariAnalyzer> CreateFromStreamingAssetsAsync(string relativePath, MecariSettings? settings = null, CancellationToken cancellationToken = default)` | any (await) | E.g. `"uMecari/mecari_prons_pitch.bin.xz"`. Editor / Standalone / iOS: read from disk. Android / WebGL: fetched with `UnityWebRequest` on the main thread and loaded from bytes. Official file names set `ModelInfo.Name`. No hash check: to verify, use `MecariStreamingAssets.LoadBytesAsync` / `GetFilePathAsync` with a spec. |
| `static Task<MecariAnalyzer> CreateFromBytesAsync(byte[] modelBytes, MecariSettings? settings = null, string? modelName = null, CancellationToken cancellationToken = default)` | any | Bytes from Addressables, AssetBundles, a `.bytes` `TextAsset`, your server. Loads on a worker thread (inline on WebGL players). The shutdown generation is captured on the calling thread before the work is queued. |

### MecariStreamingAssets

`public static class MecariStreamingAssets` — may be awaited from any thread; web requests are
marshalled to the main thread.

| Member | Description |
|---|---|
| `const string ExtractFolderName = "streaming"` | |
| `static bool RequiresWebRequest` | True on Android and WebGL players. |
| `static string GetPath(string relativePath)` | Full path or URL. **Main thread only.** `relativePath` must be relative and must not contain `..` (`ArgumentException`). |
| `static Task<byte[]> LoadBytesAsync(string relativePath, MecariModelSpec? spec = null, CancellationToken cancellationToken = default)` | Validates size + SHA256 when `spec` is given (`IntegrityMismatch`). `NotFound` when missing. |
| `static Task<string> GetFilePathAsync(string relativePath, MecariModelSpec? spec = null, CancellationToken cancellationToken = default)` | Real file path; on Android/WebGL a copy under `persistentDataPath/uMecari/streaming/`, refreshed when `Application.buildGUID` changes. When `spec` is given, the returned file is validated (size + SHA256) on every platform; on Android/WebGL a mismatching copy is extracted once more and re-checked. Concurrent calls for the same file share one extraction; cancelling stops this call from waiting, a shared extraction keeps running. |

### MecariUnityBootstrap

`public static class MecariUnityBootstrap`

| Member | Description |
|---|---|
| `const string CacheFolderName = "uMecari"` | |
| `static string DefaultCacheDirectory` | `Application.persistentDataPath/uMecari`. |
| `static bool InstallDefaultManager()` | Installs the platform default `MecariModelManager` (with `UnityWebRequestModelDownloader`). Returns false when the app already set `MecariModelManager.Default`. **Main thread.** Runs automatically at `BeforeSceneLoad`, which also hooks `Application.quitting → MecariRuntime.ShutdownAll()`. |

### MecariMainThread

`public static class MecariMainThread` — minimal main-thread dispatcher. Never block the main
thread on a task that needs it (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`): that deadlocks.

| Member | Description |
|---|---|
| `static bool IsInitialized`, `static bool IsMainThread` | |
| `static void Capture()` | Captures the context (runs automatically at startup and on Editor load). |
| `static void Post(Action action)` | Queue on the main thread. |
| `static Task<T> RunAsync<T>(Func<Task<T>> func)`, `static Task RunAsync(Func<Task> func)`, `static Task<T> RunAsync<T>(Func<T> func)` | Run on the main thread (inline when already there). |

### UnityWebRequestModelDownloader

`public sealed class UnityWebRequestModelDownloader : IMecariModelDownloader` — uses the platform
network stack (proxy, certificate store). Work is marshalled to the main thread. No resume
support. Not intended for WebGL.

| Member | Default | Description |
|---|---|---|
| `double MaxSizeFactor` | `2.0` | Abort bodies larger than `expectedSize * MaxSizeFactor`. |
| `float StallTimeoutSeconds` | `60` | Transient error when no byte arrives for this many seconds of running app time (time the app is suspended or paused is not counted). |
| `int TimeoutSeconds` | `0` | Request timeout; `0` = none (the stall timeout still applies). |
| `Task DownloadToFileAsync(...)` | | See `IMecariModelDownloader`. |

---

## UMecari.Phonemes

Kana → phonemes and piper-plus style prosody symbols, a C# port of pymecari's
`src/pymecari/phonemes.py`. See [PHONEMES.md](PHONEMES.md) for semantics, symbol inventory and
compatibility notes. Thread: any (static, stateless).

✅ Same output as pymecari's Python conversion (1584 cases checked field by field). The only difference
is representational ([PHONEMES.md](PHONEMES.md#differences-from-pymecari)): pymecari's
`MoraProsody.accent_type` / `high` of `None` (unknown accent) is `HasAccentInfo == false` with placeholders
`AccentType = 0` / `High = false`.
<!-- TODO(verify): comparison against piper-plus / dot-net-g2p output. -->

Use a **prons** model, ideally `PronsPitch`. Readings models give ruby readings (は stays は,
no elongation), which are wrong for speech synthesis. Mecari predicts kana and accent phrases
only; phonemes are derived from kana with a fixed table, vowel devoicing is not predicted (only an
optional heuristic), and no OpenJTalk full-context labels are produced.

### MecariPhonemizer

`public static class MecariPhonemizer`

| Member | Description |
|---|---|
| `const string Pause = "pau"` | |
| `static IReadOnlyCollection<string> ProsodySymbols` | `^ $ ? ?! ?. ?~ _ # [ ]` (same set as piper-plus). |
| `static IReadOnlyList<string> ToPhonemes(MecariAnalysisResult result)` | Flat OpenJTalk-style phonemes: Mecari pauses become one `pau`, `∅` gives nothing, plain `N`, no devoicing. Works with any model. |
| `static IReadOnlyList<string> ToPhonemes(MecariAnalysisResult result, MecariPhonemeOptions? options)` | With N variants / devoicing / extended table. |
| `static IReadOnlyList<string> KanaToPhonemes(string kana)`, `KanaToPhonemes(string kana, bool extended)` | Hiragana/katakana (with `ー`) to phonemes; punctuation becomes `pau` between phonemes. |
| `static IReadOnlyList<string> SplitMoras(string pron, bool keepNonKana = false)` | Mora split like Mecari's `MoraIterator`. |
| `static IReadOnlyList<string> ToProsodySymbols(MecariAnalysisResult result)`, `ToProsodySymbols(MecariAnalysisResult result, MecariProsodyOptions? options)` | Phonemes with `^`, `$` / `?` / `?!` / `?.` / `?~`, `_`, `#`, `[`, `]`; `N` replaced by its piper-plus variant by default. Multi-character tokens are not PUA-encoded. Throws `MecariException` when the result has no pitch accent. |
| `static string GetQuestionMarker(string text, bool extended = true)` | End-of-sentence marker (`$`, `?`, `?!`, `?.`, `?~`). |
| `static IReadOnlyList<string> ApplyNVariants(IReadOnlyList<string> tokens)` | `N_m` / `N_n` / `N_ng` / `N_uvular`. |
| `static IReadOnlyList<string> DevoiceVowels(IReadOnlyList<string> tokens)` | Same as `MecariDevoicing.Apply`. |

### Options

| Type | Members (default) |
|---|---|
| `MecariPhonemeOptions` (sealed class) | `bool NVariants` (false), `bool Devoice` (false), `bool Extended` (false: pyopenjtalk-plus table additions off) |
| `MecariProsodyOptions` (sealed class) | `bool NVariants` (true), `bool Devoice` (false), `bool Extended` (false), `MecariProsodyStyle Style` (`PiperPlus`) |
| `MecariProsodyStyle` (enum) | `PiperPlus = 0` (piper-plus' exact conditions), `Espnet = 1` (ESPnet `pyopenjtalk_g2p_prosody`) |

### MecariProsody and MecariMoraProsody

`public static class MecariProsody` — `static IReadOnlyList<MecariMoraProsody> ComputeMoras(MecariAnalysisResult result, bool extended = false)`:
per-mora accent features (pymecari `mora_prosody`). Throws `MecariException` when the result has no
pitch accent.

`public sealed class MecariMoraProsody`

| Member | Description |
|---|---|
| `string Mora` | The mora in katakana (e.g. `"キョ"`). |
| `IReadOnlyList<string> Phonemes` | Phonemes of the mora (no devoicing, plain `N`). May be empty. |
| `int PhraseIndex` | 0-based accent phrase index. |
| `int A1`, `int A2`, `int A3` | OpenJTalk-like features: `A1 = A2 - AccentType` (or `A2 - MoraCount` for heiban and unknown accent; not clipped); `A2` 1-based forward position; `A3` 1-based backward position. |
| `int AccentType` | Phrase nucleus (1-based), `0` = heiban **only when `HasAccentInfo` is true**. When `HasAccentInfo` is false it is `0` as a placeholder — do not read it as heiban. |
| `bool HasAccentInfo` | False when Mecari gave no accent information for the phrase (the counterpart of `MecariAccentPhrase.AccentType == null`). Then `High` is false for every mora and `ToProsodySymbols` emits no `[` / `]` for the phrase. uMecari extension; pymecari treats such phrases as heiban. |
| `int MoraCount` | Moras in the phrase. |
| `bool High` | Lexical Tokyo-style pitch of the mora. |
| `bool PauseBefore` | A Mecari pause (`sil*` / `*`) precedes the mora. |

### Other phoneme helpers

| Type | Members |
|---|---|
| `MecariDevoicing` (static) | `static IReadOnlyList<string> Apply(IReadOnlyList<string> tokens)` — optional, heuristic i/u devoicing (upper-cases `I` / `U`); off by default everywhere. |
| `MecariPhonemeEncoding` (static) | piper-plus Private Use Area encoding of multi-character tokens: `Encode(string)`, `Encode(IReadOnlyList<string>)`, `Decode(string)`, `HasPuaCode(string)`. |

---

## UMecari.Unity.WebGL

Assembly `UMecari.Runtime`. Real inference on Unity WebGL through the same C ABI v1, statically
linked into the player (`libmecari_capi_webgl.a`). Design, build and status: [WEBGL.md](WEBGL.md).

- ✅ Unity 6000.0.87f1 and 6000.3.19f1 WebGL players (em3 archive) in headless Chrome: backend `webgl`,
  `IsRealInference == true`, output identical to the golden data.
- ✅ Unity 6000.5.11f1 WebGL player (em4 archive) in headless Chromium (2026-12-16): backend `webgl`,
  `IsRealInference == true`.
- 🚧 Not run: other browsers, real devices, Unity 6000.4 / 6000.6+, model download on WebGL.
<!-- TODO(verify): MecariWebGLBackend on other browsers / devices / Unity 6000.4 and 6000.6+. -->

### MecariWebGLBackend

`public sealed class MecariWebGLBackend : IMecariBackend`

| Member | Description |
|---|---|
| `static MecariWebGLBackend Shared` | Process-wide instance (no public constructor). |
| `static bool IsSupported` | True in WebGL players (where the static C ABI is linked in). In the Editor and on other platforms the class compiles but every call throws `MecariNativeException`. |
| `string Name` | `"webgl"`. `IsRealInference == true`. |
| `uint AbiVersion`, `string BuildInfoJson`, `MecariBuildInfo BuildInfo`, `void EnsureLoaded()` | Same meaning as on `NativeBackend`. |
| `CreateEngine`, `Normalize`, `SplitMoras`, `CountMoras`, `IsSpecialPron` | `IMecariBackend` members. `CreateEngine` returns a `MecariWebGLEngineHandle`. |

- Registered automatically with `MecariBackends.Register` at `RuntimeInitializeLoadType.SubsystemRegistration`
  in WebGL players, so `MecariAnalyzer.Create*` uses it without extra code. `MecariBackends.Override` still wins.
- WebGL has no threads: every call runs synchronously on the main thread; model loading blocks the frame.
  The Core `*Async` APIs run inline there ([Async APIs and WebGL](#async-apis-and-webgl)); do not wrap calls in
  `Task.Run` on WebGL. Calls are serialized by a lock.

### MecariWebGLEngineHandle

`public sealed class MecariWebGLEngineHandle : IMecariEngineHandle` — `IsDisposed`, `InfoJson`,
`AnalyzeJson`, `AnalyzeJsonUtf8`, `Dispose` (waits for an in-flight call), plus
`string AnalyzeCorpus(string text, string outputFormat)` (official CLI serialization, `"mcorpus"` or
`"ltsv"`, for one line).

---

## Editor menu items

Assembly `UMecari.Editor`.

| Menu | Class | Description |
|---|---|---|
| **Tools > uMecari > Analyzer** | `MecariAnalyzerWindow` | Interactive analysis: readings / pronunciations, tokens with offsets, moras, lexical pitch accent, phonemes and raw JSON. |
| **Tools > uMecari > Model Manager** | `MecariModelManagerWindow` | Download, verify, delete and locate the official models in the Editor cache (`persistentDataPath/uMecari`); offline-mode toggle. Delete uses `Delete(model, TimeSpan.Zero)` and reports a model in use instead of blocking the main thread. |
| **Tools > uMecari > Native Status** | (internal `MecariNativeStatus`) | Whether the native backend loads, its ABI version and build info, and which binaries exist under `Runtime/Plugins/<platform>/`. |

The menu items are registered (EditMode `EditorSmokeTests`, Unity 6000.3.19f1 and 6000.0.87f1, macOS arm64,
Mono ✅); the windows themselves were not exercised by a test.
<!-- TODO(verify): Editor windows exercised interactively with the native library (screenshots). -->

---

Generated from source at 2026-12-15; if names differ, the code wins.
<!-- TODO(verify): re-sync this reference with Packages/com.ayutaz.umecari/Runtime/** and Editor/** before the 0.1.0 release (names, defaults, thread-safety notes). -->

## Unreleased additions

See [Scenario and optional native API](../Packages/com.ayutaz.umecari/Documentation~/scenario.md) and [ABI inventory](design/UPSTREAM_COVERAGE.md). No new mandatory methods on third-party backend interfaces.

The unreleased Editor menu **Tools > uMecari > Dictionary** stores a project JSON with separate readings and speech pronunciations. A purpose-specific TSV is the interchange format for `MecariDictionary.Parse`. The empty scope is common, with exact named overrides for nonempty fields. A scope is selected manually before export. Use per-line corrections for exceptions in mixed scenarios. Numeric accents require native mora counting.

### One LTSV sentence (experimental, dynamic ABI 1.9)

`analyzer.LtsvToCorpus("surface:東京\teos:true\n", ltsv: true)` parses one complete block with the upstream LTSV parser and returns LTSV including its terminal blank line. Omit `ltsv` for mcorpus output. Normalization and accent prediction default to enabled. Constraint application and ignoring explicit accents default to disabled. For multiple sentences split at the file reader, preserving sentence boundaries. A malformed or multi-sentence block raises `MecariAnalysisException`. Earlier libraries reject this operation with `NotSupportedException`. Continue to use plain `Analyze` for dialogue. No new native library is distributed with this change.
