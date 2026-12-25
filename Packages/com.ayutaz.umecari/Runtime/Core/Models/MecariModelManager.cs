#nullable enable
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>
    /// Downloads, caches and verifies Mecari model files.
    /// <para>
    /// Cache layout: <c>&lt;CacheDirectory&gt;/&lt;release&gt;/&lt;file&gt;</c>, e.g.
    /// <c>~/Library/Caches/uMecari/models-20261212/mecari_prons_pitch.bin.xz</c>. Next to each
    /// model the manager keeps <c>&lt;file&gt;.partial</c> (in-flight download),
    /// <c>&lt;file&gt;.sha256-verified</c> (stamp: hash verified for this size + mtime) and
    /// <c>&lt;file&gt;.lock</c> (cross-process lock, never deleted on purpose).
    /// </para>
    /// <para>
    /// Downloads go to the <c>.partial</c> file, are checked against the expected size and
    /// SHA256 and are then renamed into place, so a final file is never partial.
    /// Transient errors are retried with exponential backoff (<see cref="MaxRetries"/>);
    /// a hash mismatch is retried once with a fresh download.
    /// </para>
    /// <para>
    /// Concurrency: callers in the same process are serialised per model file with a
    /// <see cref="SemaphoreSlim"/> (shared by every manager instance), and processes are
    /// serialised with an exclusive <c>.lock</c> file (<see cref="FileShare.None"/>). On .NET
    /// (Core) for Unix that maps to <c>flock</c>; on Mono (Unity) cross-process exclusion is best
    /// effort. Waiting longer than <see cref="LockTimeout"/> throws
    /// <see cref="MecariModelErrorKind.Busy"/>.
    /// </para>
    /// <para>No file or network access happens at construction or type initialisation.</para>
    /// </summary>
    public sealed class MecariModelManager
    {
        /// <summary>Environment variable overriding the default cache directory.</summary>
        public const string CacheDirEnvVar = "UMECARI_CACHE_DIR";

        /// <summary>Environment variable forcing offline mode when set to 1/true/yes.</summary>
        public const string OfflineEnvVar = "UMECARI_OFFLINE";

        private const string PartialSuffix = ".partial";
        private const string StampSuffix = ".sha256-verified";
        private const string LockSuffix = ".lock";
        private const string StampHeader = "umecari-verified v1";

        private static readonly object s_defaultLock = new object();
        private static MecariModelManager? s_default;
        private static bool s_defaultExplicit;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> s_locks =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.Ordinal);

        private readonly Func<MecariModel, MecariModelSpec> _specResolver;
        private readonly object _downloaderLock = new object();
        private IMecariModelDownloader? _downloader;
        private bool _offline;
        private int _maxRetries = 3;

        public MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader = null)
            : this(cacheDirectory, downloader, null) { }

        /// <param name="cacheDirectory">Root cache directory (created on first download).</param>
        /// <param name="downloader">Transport; null = <see cref="HttpClientModelDownloader"/> created on first use.</param>
        /// <param name="specResolver">Maps a model to its spec; null = <see cref="MecariModelCatalog.Get"/>.
        /// Use it for mirrors (<see cref="MecariModelSpec.WithUrl"/>) or tests.</param>
        public MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader, Func<MecariModel, MecariModelSpec>? specResolver)
        {
            if (string.IsNullOrWhiteSpace(cacheDirectory)) throw new ArgumentException("cacheDirectory must not be empty", nameof(cacheDirectory));
            CacheDirectory = Path.GetFullPath(cacheDirectory);
            _downloader = downloader;
            _specResolver = specResolver ?? MecariModelCatalog.Get;
        }

        // ------------------------------------------------------------------ default instance

        /// <summary>
        /// Process-wide default manager. In plain .NET it is created lazily on first access with
        /// <see cref="GetDefaultCacheDirectory"/>. The Unity layer installs one rooted at
        /// <c>Application.persistentDataPath/uMecari</c> at startup via
        /// <see cref="SetPlatformDefault"/>, unless the application assigned this property first.
        /// </summary>
        public static MecariModelManager Default
        {
            get
            {
                lock (s_defaultLock)
                {
                    return s_default ??= new MecariModelManager(GetDefaultCacheDirectory());
                }
            }
            set
            {
                if (value is null) throw new ArgumentNullException(nameof(value));
                lock (s_defaultLock)
                {
                    s_default = value;
                    s_defaultExplicit = true;
                }
            }
        }

        /// <summary>True when the application assigned <see cref="Default"/> explicitly.</summary>
        public static bool IsDefaultExplicitlySet
        {
            get { lock (s_defaultLock) return s_defaultExplicit; }
        }

        /// <summary>
        /// Installs a platform default (used by integration layers such as Unity). Does nothing and
        /// returns false when the application already assigned <see cref="Default"/>.
        /// </summary>
        public static bool SetPlatformDefault(MecariModelManager manager)
        {
            if (manager is null) throw new ArgumentNullException(nameof(manager));
            lock (s_defaultLock)
            {
                if (s_defaultExplicit) return false;
                s_default = manager;
                return true;
            }
        }

        /// <summary>
        /// Default cache directory: <c>UMECARI_CACHE_DIR</c> if set; else
        /// Windows <c>%LOCALAPPDATA%\uMecari\Cache</c>, macOS <c>~/Library/Caches/uMecari</c>,
        /// Linux <c>$XDG_CACHE_HOME/umecari</c> (or <c>~/.cache/umecari</c>); else a temp folder.
        /// </summary>
        public static string GetDefaultCacheDirectory()
        {
            string? env = Environment.GetEnvironmentVariable(CacheDirEnvVar);
            if (!string.IsNullOrWhiteSpace(env)) return env!;

            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (!string.IsNullOrEmpty(local)) return Path.Combine(local, "uMecari", "Cache");
                }
                else
                {
                    string? home = Environment.GetEnvironmentVariable("HOME");
                    if (string.IsNullOrEmpty(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                    {
                        if (!string.IsNullOrEmpty(home)) return Path.Combine(home, "Library", "Caches", "uMecari");
                    }
                    else
                    {
                        string? xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
                        if (!string.IsNullOrEmpty(xdg) && Path.IsPathRooted(xdg)) return Path.Combine(xdg, "umecari");
                        if (!string.IsNullOrEmpty(home)) return Path.Combine(home, ".cache", "umecari");
                    }
                }
            }
            catch (PlatformNotSupportedException)
            {
            }
            return Path.Combine(Path.GetTempPath(), "umecari-cache");
        }

        // ------------------------------------------------------------------ configuration

        public string CacheDirectory { get; }

        /// <summary>The transport (created lazily when none was given).</summary>
        public IMecariModelDownloader Downloader
        {
            get
            {
                lock (_downloaderLock)
                {
                    return _downloader ??= new HttpClientModelDownloader();
                }
            }
        }

        /// <summary>
        /// Never touch the network: a missing model throws <see cref="MecariModelErrorKind.NotFound"/>.
        /// Also true when the environment variable <c>UMECARI_OFFLINE</c> is 1/true/yes.
        /// </summary>
        public bool OfflineMode
        {
            get => _offline || IsOfflineByEnvironment();
            set => _offline = value;
        }

        /// <summary>Rehash cached bytes on every ensure, even if size and mtime still match.</summary>
        public bool AlwaysVerify { get; set; }

        /// <summary>Retries after transient download errors (default 3; 0 = no retry).</summary>
        public int MaxRetries
        {
            get => _maxRetries;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                _maxRetries = value;
            }
        }

        /// <summary>First backoff delay; doubles after each retry (capped at 30 s). Default 1 s.</summary>
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Maximum wait for the per-model lock held by another caller or process (default 10 min,
        /// long enough for another process to finish a download). Exceeding it throws
        /// <see cref="MecariModelErrorKind.Busy"/>. <see cref="Timeout.InfiniteTimeSpan"/> waits forever.
        /// </summary>
        public TimeSpan LockTimeout { get; set; } = TimeSpan.FromMinutes(10);

        /// <summary>Downloads larger than <c>SizeBytes * MaxSizeFactor</c> are aborted. Default 2.</summary>
        public double MaxSizeFactor { get; set; } = 2.0;

        private static bool IsOfflineByEnvironment()
        {
            string? v = Environment.GetEnvironmentVariable(OfflineEnvVar);
            if (string.IsNullOrWhiteSpace(v)) return false;
            v = v!.Trim();
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ queries

        /// <summary>The spec used for <paramref name="model"/> (catalog or custom resolver).</summary>
        public MecariModelSpec GetSpec(MecariModel model)
        {
            var spec = _specResolver(model);
            if (spec is null) throw new MecariModelException($"No spec for model {model}", MecariModelErrorKind.NotFound);
            return spec;
        }

        public string GetModelPath(MecariModel model)
        {
            var spec = GetSpec(model);
            return Path.Combine(CacheDirectory, spec.Release, spec.FileName);
        }

        /// <summary>Cheap check: the final file exists with the expected size (no hashing).</summary>
        public bool IsCached(MecariModel model)
        {
            var spec = GetSpec(model);
            string path = GetModelPath(model);
            try
            {
                var fi = new FileInfo(path);
                return fi.Exists && fi.Length == spec.SizeBytes;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // ------------------------------------------------------------------ operations

        /// <summary>
        /// Returns the path of a verified model file, downloading it when missing or corrupt.
        /// A file with a valid verification stamp (same size and mtime as when its hash was last
        /// checked) is returned without rehashing.
        /// </summary>
        /// <exception cref="MecariModelException">NotFound (offline and missing), IntegrityMismatch,
        /// DownloadFailed, TooLarge or Busy.</exception>
        public Task<string> EnsureModelAsync(MecariModel model, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            var spec = GetSpec(model);
            string path = GetModelPath(model);
            if (!AlwaysVerify && HasValidStamp(spec, path)) return Task.FromResult(path);
            return RunLockedAsync(path, () => EnsureLockedAsync(spec, path, progress, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Downloads the model. With <paramref name="force"/> false this is
        /// <see cref="EnsureModelAsync"/>; with true the file is downloaded again even when cached
        /// (the old file stays in place until the new one is verified).
        /// </summary>
        public Task<string> DownloadAsync(MecariModel model, bool force = false, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (!force) return EnsureModelAsync(model, progress, cancellationToken);
            var spec = GetSpec(model);
            string path = GetModelPath(model);
            return RunLockedAsync(path, async () =>
            {
                if (OfflineMode)
                    throw new MecariModelException($"Cannot download {spec.Name}: offline mode is enabled", MecariModelErrorKind.DownloadFailed);
                await DownloadLockedAsync(spec, path, progress, cancellationToken).ConfigureAwait(false);
                return path;
            }, cancellationToken);
        }

        /// <summary>
        /// Full verification (size + SHA256 of the whole file). Refreshes the stamp on success and
        /// removes it on failure (the file itself is kept; the next <see cref="EnsureModelAsync"/>
        /// rehashes and replaces it). Returns false when the file is missing.
        /// </summary>
        public Task<bool> VerifyAsync(MecariModel model, CancellationToken cancellationToken = default)
        {
            var spec = GetSpec(model);
            string path = GetModelPath(model);
            return RunLockedAsync(path, async () =>
            {
                if (!File.Exists(path)) return false;
                if (new FileInfo(path).Length != spec.SizeBytes)
                {
                    TryDelete(path + StampSuffix);
                    return false;
                }
                string hash = await ComputeFileSha256Async(path, cancellationToken).ConfigureAwait(false);
                if (hash == spec.Sha256)
                {
                    WriteStamp(spec, path);
                    return true;
                }
                TryDelete(path + StampSuffix);
                return false;
            }, cancellationToken);
        }

        /// <summary>
        /// Deletes the cached model (and its stamp and partial file). Returns true when a model file was removed.
        /// <para>
        /// Blocks the calling thread for up to <see cref="LockTimeout"/> while another caller or
        /// process holds the model lock. Do not call it on a thread that an in-flight download needs
        /// (e.g. the Unity main thread with a <c>UnityWebRequest</c> transport): use
        /// <see cref="Delete(MecariModel, TimeSpan)"/> with <see cref="TimeSpan.Zero"/> there.
        /// </para>
        /// </summary>
        /// <exception cref="MecariModelException">Busy when another caller holds the model lock longer than <see cref="LockTimeout"/>.</exception>
        public bool Delete(MecariModel model) => Delete(model, LockTimeout);

        /// <summary>
        /// Same as <see cref="Delete(MecariModel)"/> but waits at most <paramref name="lockTimeout"/>
        /// for the model lock. <see cref="TimeSpan.Zero"/> never blocks: it throws
        /// <see cref="MecariModelErrorKind.Busy"/> at once when the model is being downloaded or
        /// verified. <see cref="Timeout.InfiniteTimeSpan"/> waits forever.
        /// </summary>
        /// <exception cref="MecariModelException">Busy when the lock is not acquired within <paramref name="lockTimeout"/>.</exception>
        public bool Delete(MecariModel model, TimeSpan lockTimeout)
        {
            if (lockTimeout < TimeSpan.Zero && lockTimeout != Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(lockTimeout));
            string path = GetModelPath(model);
            var sw = Stopwatch.StartNew();
            var sem = GetSemaphore(path);
            if (!sem.Wait(lockTimeout)) throw Busy(path);
            try
            {
                using (AcquireFileLock(path, lockTimeout, sw))
                {
                    bool existed = File.Exists(path);
                    TryDelete(path + StampSuffix);
                    TryDelete(path + PartialSuffix);
                    if (existed) File.Delete(path);
                    return existed;
                }
            }
            finally
            {
                sem.Release();
            }
        }

        /// <summary>SHA256 of the remaining content of <paramref name="stream"/> as lower-case hex.</summary>
        public static string ComputeSha256(Stream stream)
        {
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            using var sha = SHA256.Create();
            return ToHex(sha.ComputeHash(stream));
        }

        /// <summary>SHA256 of <paramref name="data"/> as lower-case hex.</summary>
        public static string ComputeSha256(byte[] data)
        {
            if (data is null) throw new ArgumentNullException(nameof(data));
            using var sha = SHA256.Create();
            return ToHex(sha.ComputeHash(data));
        }

        /// <summary>SHA256 of <paramref name="data"/> as lower-case hex.</summary>
        public static string ComputeSha256(ReadOnlySpan<byte> data)
        {
            using var sha = SHA256.Create();
            Span<byte> hash = stackalloc byte[32];
            if (!sha.TryComputeHash(data, hash, out int written) || written != 32)
                throw new CryptographicException("SHA256 failed");
            return ToHex(hash);
        }

        /// <summary>
        /// SHA256 of a file (lower-case hex), computed off the calling thread in chunks so it can be
        /// cancelled. In Unity WebGL players (no threads) it runs synchronously on the calling thread
        /// and returns a completed task.
        /// </summary>
        public static Task<string> ComputeFileSha256Async(string path, CancellationToken cancellationToken = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<string>(cancellationToken);
            try
            {
                return Task.FromResult(ComputeFileSha256(path, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<string>(cancellationToken);
            }
            catch (Exception ex)
            {
                return Task.FromException<string>(ex);
            }
#else
            return Task.Run(() => ComputeFileSha256(path, cancellationToken), cancellationToken);
#endif
        }

        private static string ComputeFileSha256(string path, CancellationToken cancellationToken)
        {
            using var ih = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            var buffer = new byte[1 << 16];
            int n;
            while ((n = fs.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ih.AppendData(buffer, 0, n);
            }
            return ToHex(ih.GetHashAndReset());
        }

        // ------------------------------------------------------------------ internals

        private async Task<string> EnsureLockedAsync(MecariModelSpec spec, string path, IProgress<MecariDownloadProgress>? progress, CancellationToken ct)
        {
            if (!AlwaysVerify && HasValidStamp(spec, path)) return path;

            if (File.Exists(path))
            {
                if (new FileInfo(path).Length == spec.SizeBytes)
                {
                    string hash = await ComputeFileSha256Async(path, ct).ConfigureAwait(false);
                    if (hash == spec.Sha256)
                    {
                        WriteStamp(spec, path);
                        return path;
                    }
                }
                if (OfflineMode)
                {
                    TryDelete(path + StampSuffix);
                    throw new MecariModelException(
                        $"Cached model {path} is corrupt (size or SHA256 mismatch) and offline mode is enabled", MecariModelErrorKind.IntegrityMismatch);
                }
                TryDelete(path + StampSuffix);
                File.Delete(path);
            }

            if (OfflineMode)
            {
                throw new MecariModelException(
                    $"Model {spec.Name} is not cached at {path} and offline mode is enabled. " +
                    $"Download {spec.Url} (sha256 {spec.Sha256}) and place it there, or load it from bytes/StreamingAssets.",
                    MecariModelErrorKind.NotFound);
            }

            await DownloadLockedAsync(spec, path, progress, ct).ConfigureAwait(false);
            return path;
        }

        private async Task DownloadLockedAsync(MecariModelSpec spec, string path, IProgress<MecariDownloadProgress>? progress, CancellationToken ct)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string partial = path + PartialSuffix;
            long limit = (long)(spec.SizeBytes * Math.Max(1.0, MaxSizeFactor));
            var downloader = Downloader;

            int transientFailures = 0;
            bool hashRetried = false;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                Exception? transient = null;
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    var guard = new ProgressGuard(spec, progress, limit, linked);
                    try
                    {
                        await downloader.DownloadToFileAsync(spec.Url, partial, spec.SizeBytes, guard, linked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex) when (ct.IsCancellationRequested)
                    {
                        // Transports often fail with IOException / ObjectDisposedException /
                        // WebException when their request is aborted; the caller asked for cancellation.
                        throw new OperationCanceledException($"Download of {spec.Name} was cancelled", ex, ct);
                    }
                    catch (Exception) when (guard.Exceeded)
                    {
                        TryDelete(partial);
                        throw TooLarge(spec, guard.MaxSeen, limit);
                    }
                    catch (MecariModelException ex) when (ex.Kind == MecariModelErrorKind.TooLarge)
                    {
                        TryDelete(partial);
                        throw;
                    }
                    catch (Exception ex) when (IsTransient(ex))
                    {
                        transient = ex;
                    }
                    catch (MecariModelException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        throw new MecariModelException($"Downloading {spec.Name} from {spec.Url} failed: {ex.Message}", MecariModelErrorKind.DownloadFailed, ex);
                    }
                    if (guard.Exceeded)
                    {
                        TryDelete(partial);
                        throw TooLarge(spec, guard.MaxSeen, limit);
                    }
                }

                bool integrityFailure = false;
                if (transient is null)
                {
                    var fi = new FileInfo(partial);
                    if (!fi.Exists)
                    {
                        transient = new MecariDownloadException($"Downloader produced no file for {spec.Url}", isTransient: true);
                    }
                    else if (fi.Length > limit)
                    {
                        TryDelete(partial);
                        throw TooLarge(spec, fi.Length, limit);
                    }
                    else if (fi.Length < spec.SizeBytes)
                    {
                        // Truncated transfer: keep the partial file so a resuming downloader can continue.
                        transient = new MecariDownloadException(
                            $"Incomplete download of {spec.Url}: {fi.Length} of {spec.SizeBytes} bytes", isTransient: true);
                    }
                    else if (fi.Length > spec.SizeBytes)
                    {
                        TryDelete(partial);
                        integrityFailure = true;
                    }
                    else
                    {
                        string hash = await ComputeFileSha256Async(partial, ct).ConfigureAwait(false);
                        if (hash != spec.Sha256)
                        {
                            TryDelete(partial);
                            integrityFailure = true;
                        }
                        else
                        {
                            TryDelete(path + StampSuffix);
                            ReplaceFile(partial, path);
                            WriteStamp(spec, path);
                            progress?.Report(new MecariDownloadProgress(spec.Model, spec.SizeBytes, spec.SizeBytes));
                            return;
                        }
                    }
                }

                if (integrityFailure)
                {
                    if (hashRetried)
                    {
                        throw new MecariModelException(
                            $"Downloaded {spec.Name} from {spec.Url} does not match the expected size {spec.SizeBytes} / SHA256 {spec.Sha256} (twice)",
                            MecariModelErrorKind.IntegrityMismatch);
                    }
                    hashRetried = true;
                    continue;
                }

                ct.ThrowIfCancellationRequested();
                if (transientFailures >= _maxRetries)
                {
                    string message = $"Downloading {spec.Name} from {spec.Url} failed after {transientFailures + 1} attempt(s): {transient!.Message}";
                    // Keep the transport's MecariDownloadException type and HTTP status for the caller.
                    if (transient is MecariDownloadException last)
                        throw new MecariDownloadException(message, last.IsTransient, last.HttpStatusCode, last);
                    throw new MecariModelException(message, MecariModelErrorKind.DownloadFailed, transient);
                }
                double ms = RetryBaseDelay.TotalMilliseconds * Math.Pow(2, transientFailures);
                transientFailures++;
                if (ms > 0) await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(ms, 30000)), ct).ConfigureAwait(false);
            }
        }

        private static bool IsTransient(Exception ex)
        {
            switch (ex)
            {
                case MecariDownloadException d: return d.IsTransient;
                case MecariModelException _: return false;
                case IOException _: return true;
                case HttpRequestException _: return true;
                case TimeoutException _: return true;
                case OperationCanceledException _: return true; // not ours (checked before): a timeout
                default: return false;
            }
        }

        private static MecariModelException TooLarge(MecariModelSpec spec, long seen, long limit) =>
            new MecariModelException(
                $"Download of {spec.Name} from {spec.Url} exceeded the size limit ({seen} > {limit} bytes; expected {spec.SizeBytes})",
                MecariModelErrorKind.TooLarge);

        private static MecariModelException Busy(string path) =>
            new MecariModelException($"Model file {path} is locked by another download/verification", MecariModelErrorKind.Busy);

        private static void ReplaceFile(string source, string destination)
        {
            if (File.Exists(destination))
            {
                // Never unlink the last verified model on a failed replacement. A lost
                // partial, permission error or full disk cannot be fixed by deleting it.
                try { File.Replace(source, destination, null); }
                catch (NotSupportedException error)
                {
                    throw new IOException("Atomic replacement is unavailable. Use a new model directory.", error);
                }
                return;
            }
            File.Move(source, destination);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- verification stamp

        private static bool HasValidStamp(MecariModelSpec spec, string path)
        {
            try
            {
                string stampPath = path + StampSuffix;
                if (!File.Exists(stampPath)) return false;
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length != spec.SizeBytes) return false;
                string[] lines = File.ReadAllLines(stampPath);
                if (lines.Length < 4 || lines[0] != StampHeader) return false;
                string? sha = null; long size = -1, mtime = -1;
                for (int i = 1; i < lines.Length; i++)
                {
                    string l = lines[i];
                    int eq = l.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = l.Substring(0, eq), v = l.Substring(eq + 1);
                    if (k == "sha256") sha = v;
                    else if (k == "size") long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out size);
                    else if (k == "mtime") long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out mtime);
                }
                return sha == spec.Sha256 && size == fi.Length && mtime == fi.LastWriteTimeUtc.Ticks;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static void WriteStamp(MecariModelSpec spec, string path)
        {
            try
            {
                var fi = new FileInfo(path);
                var sb = new StringBuilder();
                sb.Append(StampHeader).Append('\n');
                sb.Append("sha256=").Append(spec.Sha256).Append('\n');
                sb.Append("size=").Append(fi.Length.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("mtime=").Append(fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
                string tmp = path + StampSuffix + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                ReplaceFile(tmp, path + StampSuffix);
            }
            catch (IOException) { } // the stamp is an optimisation only
            catch (UnauthorizedAccessException) { }
        }

        // ---- locking

        private static SemaphoreSlim GetSemaphore(string path) =>
            s_locks.GetOrAdd(Path.GetFullPath(path), _ => new SemaphoreSlim(1, 1));

        private async Task<T> RunLockedAsync<T>(string path, Func<Task<T>> body, CancellationToken ct)
        {
            var timeout = LockTimeout;
            var sw = Stopwatch.StartNew();
            var sem = GetSemaphore(path);
            if (!await sem.WaitAsync(timeout, ct).ConfigureAwait(false)) throw Busy(path);
            try
            {
                using (await AcquireFileLockAsync(path, timeout, sw, ct).ConfigureAwait(false))
                {
                    return await body().ConfigureAwait(false);
                }
            }
            finally
            {
                sem.Release();
            }
        }

        private static FileStream? TryOpenLock(string lockPath)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (DirectoryNotFoundException)
            {
                string? dir = Path.GetDirectoryName(lockPath);
                if (string.IsNullOrEmpty(dir)) return null;
                Directory.CreateDirectory(dir);
                try
                {
                    // Retry at once so a zero timeout does not report Busy for a fresh cache directory.
                    return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    return null;
                }
            }
            catch (IOException)
            {
                return null; // held by another handle/process
            }
        }

        private static bool Expired(TimeSpan timeout, Stopwatch sw) =>
            timeout != Timeout.InfiniteTimeSpan && sw.Elapsed >= timeout;

        private static async Task<FileStream> AcquireFileLockAsync(string path, TimeSpan timeout, Stopwatch sw, CancellationToken ct)
        {
            string lockPath = path + LockSuffix;
            while (true)
            {
                var fs = TryOpenLock(lockPath);
                if (fs != null) return fs;
                if (Expired(timeout, sw)) throw Busy(path);
                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }

        private static FileStream AcquireFileLock(string path, TimeSpan timeout, Stopwatch sw)
        {
            string lockPath = path + LockSuffix;
            while (true)
            {
                var fs = TryOpenLock(lockPath);
                if (fs != null) return fs;
                if (Expired(timeout, sw)) throw Busy(path);
                Thread.Sleep(50);
            }
        }

        private static string ToHex(ReadOnlySpan<byte> bytes)
        {
            const string digits = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[2 * i] = digits[bytes[i] >> 4];
                chars[2 * i + 1] = digits[bytes[i] & 0xF];
            }
            return new string(chars);
        }

        /// <summary>Converts byte progress to <see cref="MecariDownloadProgress"/> and enforces the size limit.</summary>
        private sealed class ProgressGuard : IProgress<long>
        {
            private readonly MecariModelSpec _spec;
            private readonly IProgress<MecariDownloadProgress>? _inner;
            private readonly long _limit;
            private readonly CancellationTokenSource _cts;
            private long _maxSeen;
            private int _exceeded;

            public ProgressGuard(MecariModelSpec spec, IProgress<MecariDownloadProgress>? inner, long limit, CancellationTokenSource cts)
            {
                _spec = spec; _inner = inner; _limit = limit; _cts = cts;
            }

            public bool Exceeded => Volatile.Read(ref _exceeded) != 0;
            public long MaxSeen => Interlocked.Read(ref _maxSeen);

            public void Report(long value)
            {
                long prev;
                do
                {
                    prev = Interlocked.Read(ref _maxSeen);
                    if (value <= prev) break;
                } while (Interlocked.CompareExchange(ref _maxSeen, value, prev) != prev);

                if (value > _limit)
                {
                    if (Interlocked.Exchange(ref _exceeded, 1) == 0)
                    {
                        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
                    }
                    return;
                }
                _inner?.Report(new MecariDownloadProgress(_spec.Model, value, _spec.SizeBytes));
            }
        }
    }
}
