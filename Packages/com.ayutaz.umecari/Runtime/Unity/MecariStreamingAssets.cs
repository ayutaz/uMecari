#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

// Unity test assemblies may use internal helpers of UMecari.Runtime (extraction, stall timer).
[assembly: InternalsVisibleTo("UMecari.Tests.Runtime")]
[assembly: InternalsVisibleTo("UMecari.Tests.Editor")]

namespace UMecari.Unity
{
    /// <summary>
    /// Loads model files shipped in <c>Assets/StreamingAssets</c>.
    /// <list type="bullet">
    /// <item>Editor, Standalone, iOS: StreamingAssets is a normal folder; files are read with
    /// file IO off the main thread.</item>
    /// <item>Android: StreamingAssets lives inside the APK/AAB (<c>jar:file://...!/assets</c>);
    /// files are read with <see cref="UnityWebRequest"/> on the main thread.</item>
    /// <item>WebGL: StreamingAssets is an HTTP URL; files are fetched with
    /// <see cref="UnityWebRequest"/> (subject to the browser's CORS and caching).</item>
    /// </list>
    /// All methods may be awaited from any thread; web requests are marshalled to the main
    /// thread with <see cref="MecariMainThread"/>.
    /// </summary>
    public static class MecariStreamingAssets
    {
        /// <summary>Sub-folder of the uMecari cache used by <see cref="GetFilePathAsync"/> on Android/WebGL.</summary>
        public const string ExtractFolderName = "streaming";

        /// <summary>True when StreamingAssets cannot be read with file IO on this platform (Android player, WebGL player).</summary>
        public static bool RequiresWebRequest
        {
            get
            {
#if (UNITY_ANDROID || UNITY_WEBGL) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Full path or URL of <paramref name="relativePath"/> inside StreamingAssets. Main thread only.</summary>
        public static string GetPath(string relativePath)
        {
            string rel = NormalizeRelative(relativePath);
            string root = Application.streamingAssetsPath;
            if (RequiresWebRequest || root.Contains("://")) return root.TrimEnd('/') + "/" + rel;
            return Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// Reads the whole file. When <paramref name="spec"/> is given, size and SHA256 are validated
        /// (<see cref="MecariModelErrorKind.IntegrityMismatch"/> on mismatch).
        /// </summary>
        /// <exception cref="MecariModelException">NotFound when the file does not exist.</exception>
        public static async Task<byte[]> LoadBytesAsync(string relativePath, MecariModelSpec? spec = null, CancellationToken cancellationToken = default)
        {
            string rel = NormalizeRelative(relativePath);
            string location = await MecariMainThread.RunAsync(() => GetPath(rel)).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            if (!RequiresWebRequest && !location.Contains("://"))
            {
                return await MecariModelSource.LoadBytesAsync(location, spec, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            }

            byte[] bytes = await MecariMainThread.RunAsync(() => FetchBytesOnMainThreadAsync(location, cancellationToken)).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            if (spec != null) MecariModelSource.Validate(bytes, spec);
            return bytes;
        }

        /// <summary>
        /// Returns a real file-system path for <paramref name="relativePath"/>: the StreamingAssets
        /// file itself where possible, otherwise (Android/WebGL) a copy extracted to
        /// <c>Application.persistentDataPath/uMecari/streaming/&lt;relativePath&gt;</c>. The copy is
        /// refreshed when the application build changes (<c>Application.buildGUID</c>).
        /// <para>
        /// When <paramref name="spec"/> is given, the returned file is validated against its size and
        /// SHA256 on every platform (<see cref="MecariModelErrorKind.IntegrityMismatch"/> on
        /// mismatch). Hashing runs off the main thread, except on WebGL (no threads) where it runs
        /// synchronously.
        /// </para>
        /// <para>
        /// Concurrent calls for the same file share one extraction (Android/WebGL), so a caller never
        /// sees a half-written copy. Cancelling <paramref name="cancellationToken"/> stops this call
        /// from waiting; an extraction already shared with other callers keeps running.
        /// </para>
        /// </summary>
        public static async Task<string> GetFilePathAsync(string relativePath, MecariModelSpec? spec = null, CancellationToken cancellationToken = default)
        {
            string rel = NormalizeRelative(relativePath);
            string location = await MecariMainThread.RunAsync(() => GetPath(rel)).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            if (!RequiresWebRequest && !location.Contains("://"))
            {
                if (!File.Exists(location))
                    throw new MecariModelException($"StreamingAssets file not found: {location}", MecariModelErrorKind.NotFound);
                if (spec != null) await ValidateFileAsync(location, spec, rel, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
                return location;
            }

            string path = await ExtractAsync(rel, location, forceRefresh: false, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            if (spec == null) return path;
            try
            {
                await ValidateFileAsync(path, spec, rel, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
                return path;
            }
            catch (MecariModelException e) when (e.Kind == MecariModelErrorKind.IntegrityMismatch)
            {
                // The cached copy may be damaged: extract once more from StreamingAssets and re-check.
                path = await ExtractAsync(rel, location, forceRefresh: true, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
                await ValidateFileAsync(path, spec, rel, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
                return path;
            }
        }

        private static async Task<string> ExtractAsync(string rel, string location, bool forceRefresh, CancellationToken ct)
        {
            // Boxed so that RunAsync returns the extraction task itself instead of awaiting it:
            // each caller then waits with its own cancellation token.
            var box = await MecariMainThread.RunAsync(() =>
            {
                string dest = Path.Combine(Application.persistentDataPath, MecariUnityBootstrap.CacheFolderName, ExtractFolderName,
                    rel.Replace('/', Path.DirectorySeparatorChar));
                if (forceRefresh && !IsExtracting(dest) && File.Exists(dest + ".build")) File.Delete(dest + ".build");
                return Tuple.Create(GetOrStartExtraction(location, dest, Application.buildGUID ?? ""));
            }).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            return await WithCancellation(box.Item1, ct).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
        }

        // In-flight extractions by destination path. Accessed on the main thread only.
        private static readonly Dictionary<string, Task<string>> s_extractions = new Dictionary<string, Task<string>>(StringComparer.Ordinal);

        /// <summary>
        /// Returns the extraction task for <paramref name="dest"/>, starting one unless another is
        /// already in flight. Main thread only (the in-flight table is not locked).
        /// </summary>
        internal static Task<string> GetOrStartExtraction(string location, string dest, string build)
        {
            if (!MecariMainThread.IsMainThread)
                throw new InvalidOperationException("MecariStreamingAssets extraction must be started on the Unity main thread.");
            if (s_extractions.TryGetValue(dest, out var running) && !running.IsCompleted) return running;

            var task = ExtractOnMainThreadAsync(location, dest, build);
            if (task.IsCompleted)
            {
                s_extractions.Remove(dest);
                return task;
            }
            s_extractions[dest] = task;
            // Posted to the main thread (UnitySynchronizationContext), like every access to the table.
            task.ContinueWith(_ =>
            {
                if (s_extractions.TryGetValue(dest, out var current) && current == task) s_extractions.Remove(dest);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());
            return task;
        }

        private static bool IsExtracting(string dest) => s_extractions.TryGetValue(dest, out var t) && !t.IsCompleted;

        /// <summary>Number of extractions in flight (tests).</summary>
        internal static int InFlightExtractionCount
        {
            get
            {
                int n = 0;
                foreach (var t in s_extractions.Values) if (!t.IsCompleted) n++;
                return n;
            }
        }

        private static async Task<string> ExtractOnMainThreadAsync(string location, string dest, string build)
        {
            string buildStamp = dest + ".build";
            if (File.Exists(dest) && File.Exists(buildStamp) && File.ReadAllText(buildStamp) == build)
                return dest;

            string? dir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            DeleteStalePartials(dest);

            // Unique name: a leftover or concurrent writer can never truncate this file.
            string partial = dest + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                // Not cancellable: the extraction may be shared by several callers.
                await FetchToFileOnMainThreadAsync(location, partial, CancellationToken.None);
                if (File.Exists(buildStamp)) File.Delete(buildStamp);
                if (File.Exists(dest)) File.Replace(partial, dest, null); // atomic rename over the old copy
                else File.Move(partial, dest);
                File.WriteAllText(buildStamp, build);
                return dest;
            }
            finally
            {
                if (File.Exists(partial)) File.Delete(partial);
            }
        }

        private static void DeleteStalePartials(string dest)
        {
            // Left behind by a crash or by older versions (fixed "<dest>.partial"). Safe: no
            // extraction for dest is in flight in this process (see GetOrStartExtraction).
            try
            {
                string? dir = Path.GetDirectoryName(dest);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                string legacy = dest + ".partial";
                if (File.Exists(legacy)) File.Delete(legacy);
                foreach (var f in Directory.GetFiles(dir, Path.GetFileName(dest) + ".*.partial"))
                    File.Delete(f);
            }
            catch (IOException)
            {
                // Best effort.
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort.
            }
        }

        private static async Task ValidateFileAsync(string path, MecariModelSpec spec, string rel, CancellationToken ct)
        {
            long length = new FileInfo(path).Length;
            if (length != spec.SizeBytes)
            {
                throw new MecariModelException(
                    $"StreamingAssets file {rel} has {length} bytes, expected {spec.SizeBytes} for {spec.Name}", MecariModelErrorKind.IntegrityMismatch);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            // No threads on WebGL (docs/WEBGL.md): hash synchronously.
            ct.ThrowIfCancellationRequested();
            string hash;
            using (var fs = File.OpenRead(path)) hash = MecariModelManager.ComputeSha256(fs);
            await Task.CompletedTask;
#else
            string hash = await MecariModelManager.ComputeFileSha256Async(path, ct).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
#endif
            if (hash != spec.Sha256)
            {
                throw new MecariModelException(
                    $"StreamingAssets file {rel} has SHA256 {hash}, expected {spec.Sha256} for {spec.Name}", MecariModelErrorKind.IntegrityMismatch);
            }
        }

        private static async Task<T> WithCancellation<T>(Task<T> task, CancellationToken ct)
        {
            if (!ct.CanBeCanceled || task.IsCompleted) return await task.ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => tcs.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, tcs.Task).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext) != task)
                    ct.ThrowIfCancellationRequested();
            }
            return await task.ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
        }

        private static async Task<byte[]> FetchBytesOnMainThreadAsync(string url, CancellationToken ct)
        {
            using var request = UnityWebRequest.Get(url);
            await SendOnMainThreadAsync(request, url, ct);
            return request.downloadHandler.data ?? Array.Empty<byte>();
        }

        private static async Task FetchToFileOnMainThreadAsync(string url, string path, CancellationToken ct)
        {
            if (File.Exists(path)) File.Delete(path);
            using var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET);
            request.downloadHandler = new DownloadHandlerFile(path) { removeFileOnAbort = true };
            request.disposeDownloadHandlerOnDispose = true;
            await SendOnMainThreadAsync(request, url, ct);
        }

        private static async Task SendOnMainThreadAsync(UnityWebRequest request, string url, CancellationToken ct)
        {
            var op = request.SendWebRequest();
            while (!op.isDone)
            {
                if (ct.IsCancellationRequested)
                {
                    request.Abort();
                    ct.ThrowIfCancellationRequested();
                }
                await MecariMainThread.NextFrameAsync();
            }
            ct.ThrowIfCancellationRequested();
#if UNITY_2020_2_OR_NEWER
            bool ok = request.result == UnityWebRequest.Result.Success;
#else
            bool ok = !request.isNetworkError && !request.isHttpError;
#endif
            if (!ok)
            {
                long status = request.responseCode;
                var kind = status == 404 || status == 0 ? MecariModelErrorKind.NotFound : MecariModelErrorKind.LoadFailed;
                throw new MecariModelException($"Reading StreamingAssets {url} failed: {request.error} (HTTP {status})", kind);
            }
        }

        private static string NormalizeRelative(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) throw new ArgumentException("relativePath must not be empty", nameof(relativePath));
            string rel = relativePath.Replace('\\', '/').TrimStart('/');
            if (Path.IsPathRooted(relativePath) || rel.Contains("://"))
                throw new ArgumentException("relativePath must be relative to StreamingAssets", nameof(relativePath));
            foreach (var seg in rel.Split('/'))
            {
                if (seg == "..") throw new ArgumentException("relativePath must not contain '..'", nameof(relativePath));
            }
            return rel;
        }
    }
}
