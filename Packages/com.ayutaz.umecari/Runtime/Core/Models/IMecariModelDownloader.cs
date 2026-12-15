#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>
    /// Transport used by <see cref="MecariModelManager"/> to fetch a model file.
    /// <para>
    /// Contract:
    /// <list type="bullet">
    /// <item>Write the resource at <c>url</c> to <c>destinationPath</c> (the manager passes a
    /// <c>.partial</c> path and does the hash check and the final rename itself).</item>
    /// <item><c>destinationPath</c> may already exist from an interrupted attempt. Overwrite it,
    /// or resume from it when the implementation can prove the server honoured a range request.</item>
    /// <item>Report through <c>bytesProgress</c> the total number of bytes in <c>destinationPath</c>
    /// so far (including resumed bytes). Reports may come from any thread.</item>
    /// <item>Throw <see cref="OperationCanceledException"/> when <c>ct</c> is cancelled.</item>
    /// <item>Throw <see cref="MecariDownloadException"/> for HTTP errors (set
    /// <see cref="MecariDownloadException.IsTransient"/> for retryable ones). <see cref="System.IO.IOException"/>,
    /// <c>HttpRequestException</c> and <see cref="TimeoutException"/> are treated as transient.</item>
    /// <item>Should refuse (throw <see cref="MecariModelException"/> with
    /// <see cref="MecariModelErrorKind.TooLarge"/>) bodies larger than twice <c>expectedSize</c>;
    /// the manager enforces this too through the progress callback.</item>
    /// </list>
    /// </para>
    /// </summary>
    public interface IMecariModelDownloader
    {
        Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct);
    }

    /// <summary>Download failure reported by a downloader (HTTP status, network error, stall).</summary>
    public sealed class MecariDownloadException : MecariModelException
    {
        public MecariDownloadException(string message, bool isTransient, int? httpStatusCode = null, Exception? inner = null)
            : base(message, MecariModelErrorKind.DownloadFailed, inner)
        {
            IsTransient = isTransient;
            HttpStatusCode = httpStatusCode;
        }

        /// <summary>Retrying may succeed (network error, 5xx, 408, 429, stall).</summary>
        public bool IsTransient { get; }

        /// <summary>HTTP status code when the server answered.</summary>
        public int? HttpStatusCode { get; }

        /// <summary>Default transient classification of an HTTP status code.</summary>
        public static bool IsTransientStatus(int status) => status >= 500 || status == 408 || status == 429;
    }
}
