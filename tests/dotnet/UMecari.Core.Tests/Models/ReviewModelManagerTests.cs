#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari;

namespace UMecari.Core.Tests.Models
{
    /// <summary>Regression tests for review findings on <see cref="MecariModelManager"/> / <see cref="MecariModelSpec"/>.</summary>
    [TestFixture]
    [NonParallelizable] // UMECARI_OFFLINE environment variable
    public class ReviewModelManagerTests
    {
        private string _dir = "";
        private byte[] _content = Array.Empty<byte>();
        private MecariModelSpec _spec = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = ModelTestUtil.NewTempDir();
            _content = ModelTestUtil.FakeBytes(50_000);
            _spec = ModelTestUtil.FakeSpec(MecariModel.PronsPitch, _content);
            Environment.SetEnvironmentVariable(MecariModelManager.OfflineEnvVar, null);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(MecariModelManager.OfflineEnvVar, null);
            ModelTestUtil.TryDeleteDir(_dir);
        }

        // ---- finding 2: cancellation must surface as OperationCanceledException

        private void AssertCancelledWhenTransportThrows(Func<Exception> make, int maxRetries)
        {
            using var cts = new CancellationTokenSource();
            var dl = new FakeDownloader(_content)
            {
                Behavior = (i, dest, p, ct) =>
                {
                    cts.Cancel();
                    throw make();
                },
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.MaxRetries = maxRetries;
            Assert.CatchAsync<OperationCanceledException>(() => m.EnsureModelAsync(MecariModel.PronsPitch, null, cts.Token));
        }

        [Test]
        public void Cancel_TransportThrowsIOException_NoRetries_ThrowsOperationCanceled() =>
            AssertCancelledWhenTransportThrows(() => new IOException("connection reset"), maxRetries: 0);

        [Test]
        public void Cancel_TransportThrowsIOException_WithRetries_ThrowsOperationCanceled() =>
            AssertCancelledWhenTransportThrows(() => new IOException("connection reset"), maxRetries: 3);

        [Test]
        public void Cancel_TransportThrowsObjectDisposed_ThrowsOperationCanceled() =>
            AssertCancelledWhenTransportThrows(() => new ObjectDisposedException("stream"), maxRetries: 3);

#pragma warning disable SYSLIB0014
        [Test]
        public void Cancel_TransportThrowsWebException_ThrowsOperationCanceled() =>
            AssertCancelledWhenTransportThrows(() => new WebException("aborted", WebExceptionStatus.RequestCanceled), maxRetries: 3);
#pragma warning restore SYSLIB0014

        [Test]
        public void Cancel_TransportThrowsNonTransientDownloadException_ThrowsOperationCanceled() =>
            AssertCancelledWhenTransportThrows(() => new MecariDownloadException("HTTP 404", isTransient: false, httpStatusCode: 404), maxRetries: 0);

        [Test]
        public void Cancel_TransportReturnsTruncatedFile_ThrowsOperationCanceled()
        {
            using var cts = new CancellationTokenSource();
            var dl = new FakeDownloader(_content)
            {
                Behavior = (i, dest, p, ct) =>
                {
                    File.WriteAllBytes(dest, new byte[10]);
                    cts.Cancel();
                    return Task.CompletedTask;
                },
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.MaxRetries = 0;
            Assert.CatchAsync<OperationCanceledException>(() => m.EnsureModelAsync(MecariModel.PronsPitch, null, cts.Token));
        }

        // ---- finding 9: exhausted retries keep MecariDownloadException + HttpStatusCode

        [Test]
        public void RetriesExhausted_HttpError_ThrowsDownloadExceptionWithStatus()
        {
            var dl = new FakeDownloader(_content)
            {
                Behavior = (i, dest, p, ct) => throw new MecariDownloadException("HTTP 503", isTransient: true, httpStatusCode: 503),
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.MaxRetries = 2;
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.DownloadFailed));
            Assert.That(ex.HttpStatusCode, Is.EqualTo(503));
            Assert.That(ex.IsTransient, Is.True);
            Assert.That(ex.Message, Does.Contain("3 attempt"));
            Assert.That(dl.Calls, Is.EqualTo(3));
        }

        [Test]
        public void RetriesExhausted_IncompleteDownload_ThrowsDownloadException()
        {
            var dl = new FakeDownloader(_content)
            {
                Behavior = (i, dest, p, ct) => { File.WriteAllBytes(dest, new byte[10]); return Task.CompletedTask; },
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.MaxRetries = 1;
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.DownloadFailed));
            Assert.That(ex.HttpStatusCode, Is.Null);
            Assert.That(ex.Message, Does.Contain("2 attempt"));
        }

        // ---- finding 8: a non-blocking Delete for the Unity main thread

        [Test]
        public async Task DeleteZeroTimeout_WhileDownloading_ThrowsBusyWithoutBlocking()
        {
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var dl = new FakeDownloader(_content)
            {
                Behavior = async (i, dest, p, ct) =>
                {
                    started.TrySetResult(true);
                    await release.Task;
                    await FakeDownloader.WriteAsync(dest, _content, p, ct);
                },
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec); // LockTimeout = 30 s
            var download = m.EnsureModelAsync(MecariModel.PronsPitch);
            await started.Task;

            var sw = Stopwatch.StartNew();
            var ex = Assert.Throws<MecariModelException>(() => m.Delete(MecariModel.PronsPitch, TimeSpan.Zero));
            sw.Stop();
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.Busy));
            Assert.That(sw.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));

            release.SetResult(true);
            await download;
            Assert.That(m.Delete(MecariModel.PronsPitch, TimeSpan.Zero), Is.True);
            Assert.That(File.Exists(m.GetModelPath(MecariModel.PronsPitch)), Is.False);
        }

        [Test]
        public void DeleteZeroTimeout_FreshCacheDirectory_ReturnsFalse()
        {
            var m = ModelTestUtil.NewManager(Path.Combine(_dir, "fresh"), new FakeDownloader(_content), _spec);
            Assert.That(m.Delete(MecariModel.PronsPitch, TimeSpan.Zero), Is.False);
        }

        [Test]
        public void Delete_NegativeTimeout_Throws()
        {
            var m = ModelTestUtil.NewManager(_dir, new FakeDownloader(_content), _spec);
            Assert.Throws<ArgumentOutOfRangeException>(() => m.Delete(MecariModel.PronsPitch, TimeSpan.FromSeconds(-5)));
            Assert.That(m.Delete(MecariModel.PronsPitch, Timeout.InfiniteTimeSpan), Is.False);
        }

        // ---- finding 10: spec file/release names must stay inside the cache directory

        private static MecariModelSpec MakeSpec(string fileName, string release) =>
            new MecariModelSpec(MecariModel.Prons, "x", fileName, new string('0', 64), 1, "http://fake.invalid/x", release,
                MecariPronType.Prons, false, true);

        [TestCase("C:")]
        [TestCase("C:model.bin")]
        [TestCase("a:b")]
        [TestCase("a/b")]
        [TestCase("a\\b")]
        [TestCase("/abs")]
        [TestCase("\\\\server\\share")]
        [TestCase("..")]
        [TestCase(".")]
        [TestCase("a*b")]
        [TestCase("a?b")]
        [TestCase("a|b")]
        [TestCase("a<b")]
        [TestCase("a>b")]
        [TestCase("a\"b")]
        [TestCase("a\0b")]
        [TestCase("a\tb")]
        public void Spec_RejectsUnsafeNames(string bad)
        {
            Assert.Throws<ArgumentException>(() => MakeSpec(bad, "rel"), "fileName " + bad);
            Assert.Throws<ArgumentException>(() => MakeSpec("ok.bin", bad), "release " + bad);
        }

        [Test]
        public void Spec_AcceptsCatalogNames()
        {
            foreach (var s in MecariModelCatalog.All)
                Assert.DoesNotThrow(() => MakeSpec(s.FileName, s.Release));
            Assert.DoesNotThrow(() => MakeSpec("..hidden.bin", "models-2026.12"));
        }
    }
}
