# Mecari models in uMecari

uMecari does not ship model files: it downloads the official [Google Mecari](https://github.com/google/mecari)
models on demand (verified by SHA256), or loads a file or bytes that you supply. This page covers which
model to pick, where models are cached, offline use, integrity checks, errors and known limits.

1. [Models](#1-models) — the five models, which one to pick, license
2. [Download and cache](#2-download-and-cache) — `CreateAsync`, `MecariModelManager`, cache location
3. [Offline usage](#3-offline-usage) — offline mode, pre-seeding, StreamingAssets, raw bytes
4. [Integrity](#4-integrity) — verification, retries, resume, cancellation, locking
5. [Error kinds](#5-error-kinds)
6. [Limits and known issues](#6-limits-and-known-issues)

All types below live in namespace `UMecari` unless marked `UMecari.Unity`. uMecari is an unofficial
project; it is not affiliated with or endorsed by Google.

---

## 1. Models

Release: **`models-20261212`** (`MecariModelCatalog.Release`),
<https://github.com/google/mecari/releases/tag/models-20261212>.
Download base URL: `MecariModelCatalog.BaseUrl` (`https://github.com/google/mecari/releases/download/models-20261212/`).

| `MecariModel` | Key (`Spec.Name`) | File | Size (bytes) | Size (MB / MiB) | SHA256 | Pron type | Pitch accent | Required |
|---|---|---|---:|---:|---|---|---|---|
| `Readings` | `readings` | `mecari_readings.bin.xz` | 14,992,092 | 14.99 / 14.30 | `2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca` | Readings | no | yes |
| `ReadingsPitch` | `readings_pitch` | `mecari_readings_pitch.bin.xz` | 25,918,132 | 25.92 / 24.72 | `dfc832f0590f326f6d24915411004bd76af33cee17eac738635e97c1dd1bbfb8` | Readings | yes | yes |
| `Prons` | `prons` | `mecari_prons.bin.xz` | 15,010,172 | 15.01 / 14.31 | `c013b553e07ad08162434b6b8ae463d26247989891f819c89e9ad13f37e5bad5` | Prons | no | yes |
| `PronsPitch` | `prons_pitch` | `mecari_prons_pitch.bin.xz` | 25,876,900 | 25.88 / 24.68 | `43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3` | Prons | yes | yes |
| `Tenji` | `tenji` | `mecari_tenji.bin.xz` | 12,631,480 | 12.63 / 12.05 | `f1babe0c5485d2df452e35390e4ceded6cd8b7457612b8beac3858b14745cb2e` | Tenji | no | optional |

The values match the release's `SHA256SUMS.txt`, and they are compiled into `MecariModelCatalog`
(`All`, `Required`, `Get(model)`, `TryParseName(name, out model)`, `TryGetByFileName(path, out spec)`).
`TryParseName` accepts `"prons_pitch"`, `"PronsPitch"`, `"prons-pitch"`, `"mecari_prons_pitch.bin.xz"` and
`"mecari_prons_pitch.bin"`. Case does not matter.

All models target Tokyo Standard Japanese. They are xz-compressed, use 8-bit codebook quantization
and have 25% of their weights pruned. The release also has two auxiliary files that uMecari does
**not** use: `mecari_pron_aligner.bin` (556,696 B) and `mecari_foreign_to_kana.bin` (1,885,512 B).
The foreign-to-kana model is already embedded in every model except `tenji`.

### Pronunciation types

| `MecariPronType` | Use | Example |
|---|---|---|
| `Readings` | ruby / furigana: no vowel elongation, particles as written | 東京 = とうきょう, は = は |
| `Prons` | TTS: full vowel elongation, particles as pronounced | 東京 = とーきょー, は = わ |
| `Tenji` | Japanese Braille (partial elongation) | 平成 = へいせい, を = を |

### Which model to pick

- **Speech synthesis / piper-plus style prosody (phonemes + A1/A2/A3 accent symbols):** `PronsPitch`.
  Use `Prons` if you only need kana and want a smaller model (about 15 MB instead of 26 MB).
- **Furigana / ruby display:** `Readings`. Use `ReadingsPitch` when you also want accent marks.
- **Braille:** `Tenji`.

### License and attribution

- The models are released by Google under the **Apache License 2.0** (as the upstream README states).
  The training data is not open source.
- uMecari is a separate, unofficial project (Apache-2.0). It is not affiliated with or endorsed by Google.
- If you **redistribute a model inside your app** (StreamingAssets, Addressables, an installer, a
  mirror), you must follow Apache-2.0: include the license text and keep any upstream NOTICE and
  attribution, for example "Mecari models © Google LLC, Apache License 2.0". Downloading at runtime
  from the official release does not redistribute the file, but crediting upstream is still good practice.

---

## 2. Download and cache

`MecariAnalyzer.CreateAsync(model, settings, progress, ct)` calls `EnsureModelAsync` on
`settings.ModelManager`, or on `MecariModelManager.Default` when that is null. It then loads the
verified file.

```csharp
using System;
using UMecari;

var progress = new Progress<MecariDownloadProgress>(p =>
    Console.WriteLine($"{p.Model}: {p.BytesReceived}/{p.TotalBytes} ({p.Fraction:P0})"));

using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch, progress: progress);
var result = analyzer.Analyze("東京は晴れです。");
```

`MecariModelManager` can also be used directly:

| Member | Behaviour |
|---|---|
| `EnsureModelAsync(model, progress, ct)` | Returns the path of a verified file and downloads it when it is missing or corrupt. |
| `DownloadAsync(model, force, progress, ct)` | `force: false` is the same as `EnsureModelAsync`. `force: true` downloads again; the old file stays until the new one is verified. |
| `VerifyAsync(model, ct)` | Full size + SHA256 check. Refreshes the stamp on success and removes it on failure. Returns false when the file is missing. |
| `IsCached(model)` | Cheap check: the file exists with the expected size. Does not hash. |
| `GetModelPath(model)` / `GetSpec(model)` | Cache path / spec in use. |
| `Delete(model)` | Removes the model, its stamp and its partial file. Returns `true` when a model file was removed, `false` when there was none. Takes the per-model lock and **blocks the calling thread** for up to `LockTimeout` while a download or verification holds it, then throws `Busy`. Same as `Delete(model, LockTimeout)`. |
| `Delete(model, lockTimeout)` | Same, but waits at most `lockTimeout` for the lock. `TimeSpan.Zero` never blocks: it throws `MecariModelException` with `Kind == Busy` at once when the model is being downloaded or verified. `Timeout.InfiniteTimeSpan` waits forever. Any other negative value throws `ArgumentOutOfRangeException`. |
| `CacheDirectory`, `Downloader`, `OfflineMode`, `MaxRetries`, `RetryBaseDelay`, `LockTimeout`, `MaxSizeFactor` | Configuration (see §3 and §4). |

`Delete` is synchronous. Do not call `Delete(model)` on a thread that an in-flight download needs,
such as the Unity main thread when the transport is `UnityWebRequestModelDownloader`: the download
cannot progress while the main thread waits for its lock, so the call only returns with `Busy` after
`LockTimeout`. Call `Delete(model, TimeSpan.Zero)` there and handle `Busy` ("in use"). The
**Tools > uMecari > Model Manager** window does this.

### Cache layout

```
<CacheDirectory>/models-20261212/
    mecari_prons_pitch.bin.xz                    verified model (never partial)
    mecari_prons_pitch.bin.xz.partial            in-flight download (may be resumed)
    mecari_prons_pitch.bin.xz.sha256-verified    stamp: SHA256 + size + mtime at last verification
    mecari_prons_pitch.bin.xz.lock               cross-process lock file
```

- **Stamp.** When the model's size and last-write time still match the stamp, `EnsureModelAsync`
  returns at once and does not rehash 25 MB on every start. Without a valid stamp the file is
  hashed again. `VerifyAsync` always hashes the whole file.
- **Lock.** The `.lock` file is left in place on purpose. Deleting it while another process holds it
  would break mutual exclusion. Do not clean it up.
- The release tag is a sub-directory, so a future release can sit next to this one.

### Cache location per platform

**Plain .NET** (`MecariModelManager.GetDefaultCacheDirectory()`):

| Condition | Directory |
|---|---|
| env `UMECARI_CACHE_DIR` set | that path |
| Windows | `%LOCALAPPDATA%\uMecari\Cache` |
| macOS | `~/Library/Caches/uMecari` |
| Linux | `$XDG_CACHE_HOME/umecari` (if absolute), else `~/.cache/umecari` |
| none of the above resolvable | `<temp>/umecari-cache` |

**Unity** (Editor, Standalone, Android, iOS): at `BeforeSceneLoad`, `UMecari.Unity.MecariUnityBootstrap`
installs `new MecariModelManager(Application.persistentDataPath + "/uMecari", new UnityWebRequestModelDownloader())`
through `MecariModelManager.SetPlatformDefault(...)`. It also calls `MecariRuntime.ShutdownAll()` on
`Application.quitting`.

| Platform | Typical `Application.persistentDataPath` | Notes |
|---|---|---|
| Editor / Standalone Windows | `%USERPROFILE%\AppData\LocalLow\<Company>\<Product>` | The Editor uses the same path as a player on the host OS. |
| Editor / Standalone macOS | `~/Library/Application Support/<Company>/<Product>` | |
| Standalone Linux | `~/.config/unity3d/<Company>/<Product>` | |
| Android | `/storage/emulated/0/Android/data/<package>/files`, or the internal `/data/data/<package>/files` | App-private. Erased on uninstall. |
| iOS | `<app container>/Documents` | **Backed up to iCloud by default.** See below. |
| WebGL | `/idbfs/<hash>`, backed by browser IndexedDB | See below. |

- **iOS backup.** Apple's guidelines say data you can download again should not be backed up. After the
  model is downloaded, the app can call `UnityEngine.iOS.Device.SetNoBackupFlag(path)` on
  `manager.GetModelPath(model)`. Another option is to assign a `Default` rooted at
  `Application.temporaryCachePath` (`Library/Caches`). The OS may purge that folder when storage is
  low, and the model is then downloaded again.
- **WebGL.** `persistentDataPath` is an IDBFS mount: writes persist only after the in-memory FS is
  synced to IndexedDB, and browser storage quotas apply. GitHub release assets are also redirected to a
  host whose CORS headers you do not control. **Recommended:** ship the model in `StreamingAssets`
  (`Assets/StreamingAssets/uMecari/…`) and load it with `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync`
  (see [StreamingAssets](#streamingassets-unity), ✅ verified in the browser), or serve the bytes from your
  own CORS-enabled host and use `MecariAnalyzer.CreateFromBytes` (§3). 🚧 Downloading a model on WebGL
  (`CreateAsync` / `MecariModelManager`) has not been verified. See [WEBGL.md](WEBGL.md).

### `Default`, `SetPlatformDefault` and custom managers

- `MecariModelManager.Default` is created lazily on first read. In plain .NET it uses
  `GetDefaultCacheDirectory()` and `HttpClientModelDownloader`.
- `SetPlatformDefault(manager)` is used by integration layers such as Unity. It does nothing and
  returns `false` when the app has already assigned `Default` (`IsDefaultExplicitlySet`).
- Assigning `Default` yourself always wins, before or after the Unity bootstrap. You can also pass a
  manager for each analyzer with `MecariSettings.ModelManager`.
- Construction does no file or network I/O. The directory is created on the first download.

Mirror or private re-hosting. `WithUrl` keeps the size and SHA256, so integrity is still enforced:

```csharp
MecariModelManager.Default = new MecariModelManager(
    cacheDirectory: "/var/cache/myapp/umecari",
    downloader: null,                                   // null = HttpClientModelDownloader
    specResolver: m =>
    {
        var spec = MecariModelCatalog.Get(m);
        return spec.WithUrl("https://cdn.example.com/mecari/" + spec.Release + "/" + spec.FileName);
    });
```

In Unity, pass `new UMecari.Unity.UnityWebRequestModelDownloader()` as the downloader so that the
transport matches the platform default.

**Custom specs.** The `MecariModelSpec` constructor (and therefore `WithUrl`) validates its input
and throws `ArgumentException` (`ArgumentNullException` / `ArgumentOutOfRangeException` where noted):

- `name` must not be null or empty. It is a label only and is not used in paths.
- `fileName` and `release` become path components (`<CacheDirectory>/<release>/<fileName>`), so each
  must be a single plain path segment. Rejected on **every** OS, so that a spec is valid everywhere
  and always stays inside the cache directory:
  - null or empty, `.` and `..`;
  - any of `<` `>` `:` `"` `/` `\` `|` `?` `*` (`:` also blocks drive-relative paths such as `C:x`
    and NTFS alternate data streams);
  - control characters (code points below 32) and any character in the current OS's
    `Path.GetInvalidFileNameChars()`;
  - rooted paths (`Path.IsPathRooted`).
- `sha256` must be exactly 64 hexadecimal characters (`ArgumentNullException` when null). Upper case
  is normalised to lower case.
- `sizeBytes` must be positive (`ArgumentOutOfRangeException`), and `url` must not be null
  (`ArgumentNullException`).

A `specResolver` that returns `null` makes the manager throw `NotFound`.

---

## 3. Offline usage

### Offline mode

Set `manager.OfflineMode = true`, or set the environment variable `UMECARI_OFFLINE` to `1`, `true` or
`yes`. The manager then never touches the network:

- Missing model → `MecariModelException` with `Kind == NotFound`. The message gives the URL, the
  SHA256 and the expected path.
- Cached file with the wrong size or hash → `IntegrityMismatch`. The file is kept, and its stamp is removed.
- `DownloadAsync(model, force: true)` → `DownloadFailed`.

### Pre-seeding the cache

Copy the official `.xz` files to `<CacheDirectory>/models-20261212/<file>` (for example during
installation or in a Docker image). Set `UMECARI_CACHE_DIR` to point a plain .NET process at it. On
first use the file is hashed once and a stamp is written. Run `VerifyAsync` to check it ahead of time.

### StreamingAssets (Unity)

Put the file at `Assets/StreamingAssets/uMecari/mecari_prons_pitch.bin.xz` and load it:

```csharp
using System.Threading;
using UMecari;
using UMecari.Unity;
using UnityEngine;

public sealed class MecariFromStreamingAssets : MonoBehaviour
{
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private MecariAnalyzer _analyzer;

    private async void Start()
    {
        _analyzer = await MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(
            "uMecari/mecari_prons_pitch.bin.xz", null, _cts.Token);
        Debug.Log(_analyzer.Analyze("東京は晴れです。"));
    }

    private void OnDestroy() { _cts.Cancel(); _analyzer?.Dispose(); }
}
```

`MecariStreamingAssets.LoadBytesAsync(relativePath, spec, ct)` returns the bytes.
`MecariStreamingAssets.GetFilePathAsync(relativePath, spec, ct)` returns a real file path. In the
Editor, on Standalone and on iOS the StreamingAssets file is used directly. In Android players
(`jar:file://` inside the APK) and WebGL players it is fetched with `UnityWebRequest` on the main
thread, and `GetFilePathAsync` copies it to
`Application.persistentDataPath/uMecari/streaming/<relativePath>` (`MecariStreamingAssets.ExtractFolderName`).
The copy is refreshed when `Application.buildGUID` changes.

- **Spec verification on every platform.** Pass a spec (e.g. `MecariModelCatalog.Get(model)`) to
  check size and SHA256; a mismatch throws `IntegrityMismatch`. `LoadBytesAsync` checks the bytes it
  read. `GetFilePathAsync` checks the returned file in the Editor, on Standalone and iOS as well as
  on Android / WebGL. Hashing runs off the main thread, except in WebGL players (no threads), where
  it runs synchronously. When the extracted Android / WebGL copy does not match, it is extracted
  once more from StreamingAssets and checked again; a second mismatch throws. Pass `null` to skip
  the check.
- **One extraction per file (Android / WebGL).** Concurrent `GetFilePathAsync` calls for the same
  file share a single in-flight extraction, so no caller sees a half-written copy. Each extraction
  writes to a uniquely named `.partial` file and then replaces the copy atomically; the build stamp
  is written after the move. Cancelling a call's token stops that call from waiting
  (`OperationCanceledException`); the shared extraction keeps running for the other callers.
- **Errors.** A missing file throws `NotFound` (on Android / WebGL: HTTP 404 or no response).
  Other `UnityWebRequest` failures while reading StreamingAssets throw `LoadFailed`.
- `MecariUnityAnalyzer.CreateFromStreamingAssetsAsync` passes **no** spec, so it does not verify the
  file. To verify, call `GetFilePathAsync` / `LoadBytesAsync` with a spec and create the analyzer from
  the result (`MecariAnalyzer.CreateFromFileAsync` / `MecariUnityAnalyzer.CreateFromBytesAsync`).

`MecariUnityAnalyzer.CreateFromBytesAsync(bytes, settings, modelName, ct)` runs the native load on a
worker thread (synchronously on WebGL, which has no threads).

### Raw bytes and Addressables (no hard dependency)

`MecariAnalyzer.CreateFromBytes(byte[] or ReadOnlySpan<byte>, settings, modelName)` accepts bytes from
any source. uMecari does not reference Addressables. Load the bytes with Addressables and pass them in.
To import the model as a `TextAsset`, give it a **`.bytes`** extension, for example
`mecari_prons_pitch.bin.xz.bytes`:

```csharp
using UnityEngine;
using UnityEngine.AddressableAssets;
using UMecari;

var handle = Addressables.LoadAssetAsync<TextAsset>("mecari/prons_pitch");
TextAsset asset = await handle.Task;
byte[] bytes = asset.bytes;
var spec = MecariModelCatalog.Get(MecariModel.PronsPitch);
MecariModelSource.Validate(bytes, spec);              // IntegrityMismatch if wrong/corrupt
var analyzer = MecariAnalyzer.CreateFromBytes(bytes, null, spec.Name);
```

From a `Stream` (a custom bundle, a download, a resource stream):

```csharp
var spec = MecariModelCatalog.Get(MecariModel.PronsPitch);
byte[] bytes = await MecariModelSource.ReadAllAsync(stream, spec);  // validates size + SHA256
var analyzer = MecariAnalyzer.CreateFromBytes(bytes, modelName: spec.Name);
```

Other `MecariModelSource` helpers: `LoadBytes(path, spec)`, `LoadBytesAsync(path, spec, ct)` and
`ReadAll(stream, spec, maxBytes)`. When you pass no spec, reads larger than `maxBytes` (default
`DefaultMaxBytes` = 256 MiB) throw `TooLarge`. Files on disk can also be opened with
`MecariAnalyzer.CreateFromFile(path)` / `CreateFromFileAsync(path)`.

---

## 4. Integrity

- **Download.** The body is written to `<file>.partial`. Its size is checked against `SizeBytes` and
  its SHA256 against `Sha256`, and only then is it renamed atomically into place. A final model
  file is never partial. The old file, if any, stays until the replacement is verified.
- **Retries.** Transient errors (network errors, HTTP 5xx / 408 / 429, read stalls, truncated
  bodies) are retried up to `MaxRetries` times (default **3**; `0` = no retry). The backoff is
  exponential from `RetryBaseDelay` (default 1 s, doubling, capped at 30 s). Non-transient HTTP
  errors such as 404 fail at once with the downloader's `MecariDownloadException` (`DownloadFailed`).
  When the retries are exhausted and the last failure was a `MecariDownloadException`, the manager
  throws a `MecariDownloadException` again, keeping that failure's `IsTransient` and `HttpStatusCode`
  (the original is the `InnerException`; the message adds the attempt count). Other transient
  failures (e.g. an `IOException`) end as a plain `MecariModelException` with `Kind == DownloadFailed`.
- **Hash mismatch.** A wrong hash, or a body longer than expected, is retried **once** with a fresh
  download. A second mismatch throws `IntegrityMismatch`.
- **Size sanity.** A body larger than `SizeBytes * MaxSizeFactor` (default **2×**) is aborted with
  `TooLarge`, and the partial file is deleted. Both the manager (through progress reports) and
  `HttpClientModelDownloader` (`MaxSizeFactor`, also from `Content-Length`) enforce this.
- **Resume.** A truncated `.partial` file is kept. `HttpClientModelDownloader` (`EnableResume`, default
  true) continues it with an HTTP `Range` request and starts over when the server does not honour
  the range. `UnityWebRequestModelDownloader` does not resume (see §6).
- **Stalls.** A body that stops sending counts as a transient error (`MecariDownloadException`,
  `IsTransient == true`): after `HttpClientModelDownloader.StallTimeout` (default 60 s) or
  `UnityWebRequestModelDownloader.StallTimeoutSeconds` (default 60; `0` disables it). The Unity
  downloader counts only running app time: it polls once per frame on
  `Time.realtimeSinceStartupAsDouble`, and a gap of more than 2 s between two polls (no frame ran:
  the app was backgrounded on iOS / Android, or the player loop paused while unfocused) is not
  counted. Returning from the background therefore does not abort a download that was paused
  longer than the stall timeout.
- **Cancellation.** Cancelling the token always surfaces as `OperationCanceledException`, never as a
  model error. This also holds when the transport reacts to the abort with an `IOException`,
  `ObjectDisposedException`, `WebException` or an HTTP error, or returns a truncated file. A
  cancelled download is not retried. A timeout inside a transport that the caller did not request
  (e.g. `HttpClient.Timeout`) is not cancellation: it is a transient download error.
- **Locking.** Callers in the same process are serialised per model file. Processes are serialised
  through the `.lock` file. Waiting longer than `LockTimeout` (default **10 min**;
  `Timeout.InfiniteTimeSpan` waits forever) throws `Busy`.
- **Your own checks.** `MecariModelSource.Validate(bytes, spec)` throws `IntegrityMismatch`.
  `Matches(bytes, spec)` returns a bool. `TryIdentify(bytes, out spec)` finds the official model by
  size and then SHA256. `MecariModelManager.ComputeSha256(Stream | byte[] | ReadOnlySpan<byte>)` and
  `ComputeFileSha256Async(path, ct)` return **lower-case hex**. `MecariModelSpec` normalises the hashes
  you give it to lower case.

```csharp
var manager = MecariModelManager.Default;
if (!await manager.VerifyAsync(MecariModel.PronsPitch))
    await manager.DownloadAsync(MecariModel.PronsPitch, force: true);
```

---

## 5. Error kinds

Every model error is a `MecariModelException` (derived from `MecariException`) with a `Kind`.
Downloader HTTP and network failures are `MecariDownloadException` (derived from
`MecariModelException`, Kind `DownloadFailed`), which adds `IsTransient` and `HttpStatusCode`; the
type is kept after the retries are exhausted (§4). Invalid arguments, including an invalid
`MecariModelSpec` (§2), throw `ArgumentException` and its subclasses, not a model error.

Cancellation throws `OperationCanceledException`, not a model error (§4). The creation methods of
`MecariAnalyzer` (`CreateAsync`, `CreateFromFile*`, `CreateFromBytes`) also throw
`OperationCanceledException` when `MecariRuntime.ShutdownAll()` runs before the analyzer is
registered (domain reload, exiting play mode, quit); the analyzer is then already disposed.

| `MecariModelErrorKind` | When |
|---|---|
| `NotFound` | Offline mode and the model is not cached. `MecariModelSource.LoadBytes*` or `MecariAnalyzer.CreateFromFile*` on a missing path. A custom `specResolver` returned null. A StreamingAssets file that does not exist (Android / WebGL: HTTP 404 or no response). |
| `DownloadFailed` | A non-transient HTTP error (e.g. 404; thrown as `MecariDownloadException`). Transient errors still failing after `MaxRetries` (`MecariDownloadException` when the last failure was one, otherwise `MecariModelException`). Any other unexpected downloader exception. `DownloadAsync(force: true)` in offline mode. |
| `IntegrityMismatch` | Size or SHA256 mismatch twice in a row on download. A corrupt cached file in offline mode. `MecariModelSource.Validate` / `ReadAll*` / `LoadBytes*` with a spec that does not match. `MecariStreamingAssets.LoadBytesAsync` / `GetFilePathAsync` with a spec that does not match (for `GetFilePathAsync` on Android / WebGL: still wrong after one re-extraction). |
| `LoadFailed` | The native loader rejected the model (not a Mecari model, damaged xz, corrupt FlatBuffer), or the model data is empty. A `UnityWebRequest` failure other than not-found while reading StreamingAssets. This is the default kind. |
| `TooLarge` | A download exceeded `SizeBytes * MaxSizeFactor`. A spec-less stream or file exceeded `maxBytes`. The native library reported `RESOURCE_EXHAUSTED` while loading (decompressed size above `MaxDecompressedBytes`). |
| `Busy` | The per-model lock (another caller or process downloading or verifying) was not acquired within `LockTimeout` (`EnsureModelAsync`, `DownloadAsync`, `VerifyAsync`, `Delete(model)`), or within the timeout given to `Delete(model, lockTimeout)`; with `TimeSpan.Zero` at once. |

```csharp
try
{
    using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch);
}
catch (MecariModelException ex) when (ex.Kind == MecariModelErrorKind.NotFound)
{
    // offline and not cached: fall back to bundled bytes, or ask the user to go online
}
catch (MecariDownloadException ex) when (ex.HttpStatusCode == 404)
{
    // mirror misconfigured
}
```

---

## 6. Limits and known issues

- **Memory.** The `.xz` model is decompressed in native memory. `MecariSettings.MaxDecompressedBytes`
  limits this (`0` = native default, **512 MiB**). When you load from bytes, the managed `byte[]`
  (about 15–26 MB) is held in addition to the native copy, so on mobile drop your references when
  you no longer need them. Each analyzer owns its own model. Dispose analyzers you no longer need;
  `MecariRuntime.ShutdownAll()` disposes all of them.
- **Cross-process locking on Mono (Unity)** is best effort. .NET (Core) on Unix maps the exclusive
  `.lock` to `flock`, but Mono may not. Avoid having two Unity processes, such as the Editor and a
  standalone player, download into the same cache at the same moment.
- **The UnityWebRequest downloader runs on the main thread** through `MecariMainThread`. Do not block
  the main thread on a download (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`), because that
  deadlocks. Use `await`. A `Progress<T>` created on the main thread reports on the main thread.
  `MecariModelManager.Delete` is synchronous: on the main thread use `Delete(model, TimeSpan.Zero)`
  (§2). Android / WebGL StreamingAssets reads also run on the main thread.
- **No network or file I/O at type initialisation or construction.** Nothing is fetched until you
  call `EnsureModelAsync` / `DownloadAsync` / `CreateAsync`.
- **Unity WebGL.** 🚧 In-browser model download is not verified (CORS on GitHub release assets, IDBFS
  sync, storage quotas). Ship the model in StreamingAssets (`CreateFromStreamingAssetsAsync`, ✅) or ship
  the bytes and use `CreateFromBytes` ([WEBGL.md](WEBGL.md), [STATUS.md](STATUS.md)).
- **HTTP range resume** is implemented only in `HttpClientModelDownloader`. Other downloaders, including
  `UnityWebRequestModelDownloader`, restart an interrupted download from zero. Time while a Unity
  app is suspended does not count toward the stall timeout (§4), so backgrounding alone does not
  restart a download.
- **iOS** `Documents` is backed up to iCloud by default; see §2.
- **One release per build.** The SHA256 values are compiled in. A new upstream release needs a new
  uMecari version, or a custom `MecariModelSpec` supplied through `specResolver`.

## Experimental raw models

The release catalog still resolves models-20261212. `MecariOptionalModels` explicitly resolves individual models-20261223 assets and the separate Google Tenji models-20261222 whitespace file into release-specific directories. `EnsureAsync` verifies the full file even on a stamp hit. Use `PathFor` to inspect and `Delete` for a specific cached file after disposing users. See [tests and scope](VALIDATION.md).
