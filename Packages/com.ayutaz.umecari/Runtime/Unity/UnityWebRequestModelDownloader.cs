#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace UMecari.Unity
{
    /// <summary>
    /// <see cref="IMecariModelDownloader"/> based on <see cref="UnityWebRequest"/> +
    /// <see cref="DownloadHandlerFile"/>. Uses the platform network stack (system proxy,
    /// certificate store, Android/iOS networking) which is why the Unity bootstrap installs it
    /// as the default transport.
    /// <para>
    /// UnityWebRequest must be created and polled on the main thread. This class marshals all of
    /// its work there through <see cref="MecariMainThread"/>, so it may be awaited from any
    /// thread, but the main thread must keep running frames: never block it with
    /// <c>.Result</c>/<c>.Wait()</c> on a download.
    /// </para>
    /// <para>
    /// No resume support: an existing partial file is overwritten. Not intended for WebGL
    /// (see docs/MODELS.md).
    /// </para>
    /// </summary>
    public sealed class UnityWebRequestModelDownloader : IMecariModelDownloader
    {
        /// <summary>Bodies larger than <c>expectedSize * MaxSizeFactor</c> are aborted. Default 2.</summary>
        public double MaxSizeFactor { get; set; } = 2.0;

        /// <summary>Abort (transient error) when no byte arrives for this many seconds. Default 60.</summary>
        public float StallTimeoutSeconds { get; set; } = 60f;

        /// <summary>Optional request timeout in seconds (0 = none, the default; the stall timeout still applies).</summary>
        public int TimeoutSeconds { get; set; }

        public Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct)
        {
            if (url is null) throw new ArgumentNullException(nameof(url));
            if (destinationPath is null) throw new ArgumentNullException(nameof(destinationPath));
            ct.ThrowIfCancellationRequested();
            return MecariMainThread.RunAsync(() => DownloadOnMainThreadAsync(url, destinationPath, expectedSize, bytesProgress, ct));
        }

        private async Task DownloadOnMainThreadAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct)
        {
            long? limit = expectedSize is long e && e > 0 ? (long)(e * Math.Max(1.0, MaxSizeFactor)) : (long?)null;

            string? dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(destinationPath)) File.Delete(destinationPath);

            using var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET);
            var handler = new DownloadHandlerFile(destinationPath) { removeFileOnAbort = true };
            request.downloadHandler = handler;
            request.disposeDownloadHandlerOnDispose = true;
            if (TimeoutSeconds > 0) request.timeout = TimeoutSeconds;

            var op = request.SendWebRequest();
            ulong lastBytes = 0;
            float lastChange = UnityEngine.Time.realtimeSinceStartup;
            bool tooLarge = false;

            while (!op.isDone)
            {
                if (ct.IsCancellationRequested)
                {
                    request.Abort();
                    ct.ThrowIfCancellationRequested();
                }

                ulong bytes = request.downloadedBytes;
                if (bytes != lastBytes)
                {
                    lastBytes = bytes;
                    lastChange = UnityEngine.Time.realtimeSinceStartup;
                    bytesProgress?.Report((long)bytes);
                }

                if (limit is long lim && (long)bytes > lim)
                {
                    tooLarge = true;
                    request.Abort();
                    break;
                }
                if (StallTimeoutSeconds > 0 && UnityEngine.Time.realtimeSinceStartup - lastChange > StallTimeoutSeconds)
                {
                    request.Abort();
                    throw new MecariDownloadException($"Download of {url} stalled for {StallTimeoutSeconds:0} s", isTransient: true);
                }

                if (limit is long lim2 && lastBytes == 0)
                {
                    string? cl = request.GetResponseHeader("Content-Length");
                    if (cl != null && long.TryParse(cl, out long contentLength) && contentLength > lim2)
                    {
                        tooLarge = true;
                        request.Abort();
                        break;
                    }
                }

                await MecariMainThread.NextFrameAsync();
            }

            if (tooLarge)
            {
                throw new MecariModelException(
                    $"Refusing download of {url}: body exceeds the limit of {limit} bytes", MecariModelErrorKind.TooLarge);
            }
            ct.ThrowIfCancellationRequested();

            int status = (int)request.responseCode;
#if UNITY_2020_2_OR_NEWER
            bool ok = request.result == UnityWebRequest.Result.Success;
            bool connectionError = request.result == UnityWebRequest.Result.ConnectionError;
#else
            bool ok = !request.isNetworkError && !request.isHttpError;
            bool connectionError = request.isNetworkError;
#endif
            if (!ok)
            {
                if (connectionError || status == 0)
                    throw new MecariDownloadException($"Request to {url} failed: {request.error}", isTransient: true);
                throw new MecariDownloadException($"HTTP {status} for {url}: {request.error}",
                    MecariDownloadException.IsTransientStatus(status), status);
            }

            bytesProgress?.Report((long)request.downloadedBytes);
        }
    }
}
