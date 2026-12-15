#nullable enable
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>
    /// Default <see cref="IMecariModelDownloader"/> for plain .NET (and Unity standalone/mobile,
    /// although the Unity layer installs a UnityWebRequest based downloader by default).
    /// Streams the body to the destination file, reports progress, honours cancellation,
    /// resumes an existing partial file with an HTTP range request when the server supports it,
    /// aborts when the body exceeds twice the expected size and treats a read stall as a
    /// transient error.
    /// </summary>
    public sealed class HttpClientModelDownloader : IMecariModelDownloader, IDisposable
    {
        private static readonly object s_sharedLock = new object();
        private static HttpClient? s_shared;

        private readonly HttpClient _client;
        private readonly bool _ownsClient;

        /// <summary>Uses a lazily created process-wide <see cref="HttpClient"/>.</summary>
        public HttpClientModelDownloader() : this(GetSharedClient(), ownsClient: false) { }

        /// <param name="client">Client to use. Its <c>Timeout</c> only bounds the response headers;
        /// the body is bounded by <see cref="StallTimeout"/>.</param>
        /// <param name="ownsClient">Dispose the client in <see cref="Dispose"/>.</param>
        public HttpClientModelDownloader(HttpClient client, bool ownsClient = false)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _ownsClient = ownsClient;
        }

        /// <summary>Resume an existing partial file with a Range request. Default true.</summary>
        public bool EnableResume { get; set; } = true;

        /// <summary>Abort (transient error) when no byte arrives for this long. Default 60 s.</summary>
        public TimeSpan StallTimeout { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>Bodies larger than <c>expectedSize * MaxSizeFactor</c> are refused. Default 2.</summary>
        public double MaxSizeFactor { get; set; } = 2.0;

        private static HttpClient GetSharedClient()
        {
            lock (s_sharedLock)
            {
                if (s_shared is null)
                {
                    var handler = new HttpClientHandler
                    {
                        AllowAutoRedirect = true,
                        AutomaticDecompression = DecompressionMethods.None,
                    };
                    var c = new HttpClient(handler, disposeHandler: true)
                    {
                        Timeout = TimeSpan.FromSeconds(100),
                    };
                    c.DefaultRequestHeaders.UserAgent.ParseAdd("uMecari/1.0");
                    s_shared = c;
                }
                return s_shared;
            }
        }

        public async Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct)
        {
            if (url is null) throw new ArgumentNullException(nameof(url));
            if (destinationPath is null) throw new ArgumentNullException(nameof(destinationPath));
            ct.ThrowIfCancellationRequested();

            long? limit = expectedSize is long e && e > 0 ? (long)(e * Math.Max(1.0, MaxSizeFactor)) : (long?)null;

            long existing = 0;
            if (File.Exists(destinationPath))
            {
                existing = new FileInfo(destinationPath).Length;
                if (!EnableResume || expectedSize is null || existing >= expectedSize.Value)
                {
                    File.Delete(destinationPath);
                    existing = 0;
                }
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);

            HttpResponseMessage response;
            try
            {
                response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException ex)
            {
                throw new MecariDownloadException($"Timed out waiting for {url}", isTransient: true, inner: ex);
            }
            catch (HttpRequestException ex)
            {
                throw new MecariDownloadException($"Request to {url} failed: {ex.Message}", isTransient: true, inner: ex);
            }

            using (response)
            {
                int status = (int)response.StatusCode;
                bool append = false;
                if (status == 206 && existing > 0)
                {
                    var cr = response.Content.Headers.ContentRange;
                    if (cr?.From == existing) append = true;
                    else
                    {
                        // Unexpected range: start over on the next attempt.
                        TryDelete(destinationPath);
                        throw new MecariDownloadException($"Server returned an unexpected Content-Range for {url}", isTransient: true, httpStatusCode: status);
                    }
                }
                else if (status == 416 && existing > 0)
                {
                    TryDelete(destinationPath);
                    throw new MecariDownloadException($"Range not satisfiable for {url}; restarting", isTransient: true, httpStatusCode: status);
                }
                else if (status < 200 || status > 299)
                {
                    throw new MecariDownloadException($"HTTP {status} ({response.ReasonPhrase}) for {url}",
                        MecariDownloadException.IsTransientStatus(status), status);
                }

                long startOffset = append ? existing : 0;
                long? contentLength = response.Content.Headers.ContentLength;
                if (limit is long lim && contentLength is long cl && startOffset + cl > lim)
                {
                    throw new MecariModelException(
                        $"Refusing download of {url}: {startOffset + cl} bytes exceeds the limit of {lim} bytes", MecariModelErrorKind.TooLarge);
                }

                string? dir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                Stream body;
                try
                {
                    body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                }
                catch (HttpRequestException ex)
                {
                    throw new MecariDownloadException($"Reading {url} failed: {ex.Message}", isTransient: true, inner: ex);
                }

                using (body)
                using (var file = new FileStream(destinationPath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    long total = startOffset;
                    bytesProgress?.Report(total);
                    var buffer = new byte[81920];
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    while (true)
                    {
                        stall.CancelAfter(StallTimeout);
                        int n;
                        try
                        {
                            n = await body.ReadAsync(buffer, 0, buffer.Length, stall.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (OperationCanceledException ex)
                        {
                            throw new MecariDownloadException($"Download of {url} stalled for {StallTimeout.TotalSeconds:0} s", isTransient: true, inner: ex);
                        }
                        catch (IOException ex)
                        {
                            throw new MecariDownloadException($"Connection lost while reading {url}: {ex.Message}", isTransient: true, inner: ex);
                        }
                        catch (HttpRequestException ex)
                        {
                            throw new MecariDownloadException($"Connection lost while reading {url}: {ex.Message}", isTransient: true, inner: ex);
                        }
                        if (n == 0) break;
                        total += n;
                        if (limit is long l2 && total > l2)
                        {
                            throw new MecariModelException(
                                $"Refusing download of {url}: body exceeds the limit of {l2} bytes", MecariModelErrorKind.TooLarge);
                        }
                        await file.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                        bytesProgress?.Report(total);
                    }
                    stall.CancelAfter(Timeout.InfiniteTimeSpan);
                    await file.FlushAsync(ct).ConfigureAwait(false);
                    file.Flush(flushToDisk: true);
                }
            }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            if (_ownsClient) _client.Dispose();
        }
    }
}
