#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari;

namespace UMecari.Core.Tests.Models
{
    [TestFixture]
    public class HttpClientModelDownloaderTests
    {
        private string _dir = "";
        private byte[] _content = Array.Empty<byte>();
        private LocalHttpServer _server = null!;
        private HttpClientModelDownloader _downloader = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = ModelTestUtil.NewTempDir();
            _content = ModelTestUtil.FakeBytes(300_000);
            _server = new LocalHttpServer();
            _downloader = new HttpClientModelDownloader(new HttpClient(), ownsClient: true);
        }

        [TearDown]
        public void TearDown()
        {
            _downloader.Dispose();
            _server.Dispose();
            ModelTestUtil.TryDeleteDir(_dir);
        }

        private string Url => _server.BaseUrl + "model.bin";

        [Test]
        public async Task Downloads_WithProgress()
        {
            _server.Handler = (i, ctx) => LocalHttpServer.ServeAsync(ctx, _content);
            string dest = Path.Combine(_dir, "a", "model.bin.partial");
            long last = 0;
            var progress = new InlineProgress(v => last = v);
            await _downloader.DownloadToFileAsync(Url, dest, _content.Length, progress, CancellationToken.None);
            Assert.That(File.ReadAllBytes(dest), Is.EqualTo(_content));
            Assert.That(last, Is.EqualTo(_content.Length));
        }

        [Test]
        public async Task ResumesExistingPartial_WithRangeRequest()
        {
            _server.Handler = (i, ctx) => LocalHttpServer.ServeAsync(ctx, _content);
            string dest = Path.Combine(_dir, "model.bin.partial");
            File.WriteAllBytes(dest, _content.Take(100_000).ToArray());
            await _downloader.DownloadToFileAsync(Url, dest, _content.Length, null, CancellationToken.None);
            Assert.That(File.ReadAllBytes(dest), Is.EqualTo(_content));
            Assert.That(_server.RangeHeaders.Single(), Is.EqualTo("bytes=100000-"));
        }

        [Test]
        public async Task ServerIgnoringRange_RestartsFromScratch()
        {
            _server.Handler = (i, ctx) => LocalHttpServer.ServeAsync(ctx, _content, allowRange: false);
            string dest = Path.Combine(_dir, "model.bin.partial");
            File.WriteAllBytes(dest, new byte[100_000]);
            await _downloader.DownloadToFileAsync(Url, dest, _content.Length, null, CancellationToken.None);
            Assert.That(File.ReadAllBytes(dest), Is.EqualTo(_content));
        }

        [Test]
        public void Http404_IsNotTransient()
        {
            _server.Handler = (i, ctx) => { ctx.Response.StatusCode = 404; return Task.CompletedTask; };
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() =>
                _downloader.DownloadToFileAsync(Url, Path.Combine(_dir, "x"), _content.Length, null, CancellationToken.None));
            Assert.That(ex!.HttpStatusCode, Is.EqualTo(404));
            Assert.That(ex.IsTransient, Is.False);
        }

        [Test]
        public void Http503_IsTransient()
        {
            _server.Handler = (i, ctx) => { ctx.Response.StatusCode = 503; return Task.CompletedTask; };
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() =>
                _downloader.DownloadToFileAsync(Url, Path.Combine(_dir, "x"), _content.Length, null, CancellationToken.None));
            Assert.That(ex!.IsTransient, Is.True);
        }

        [Test]
        public void ContentLengthAboveLimit_IsRefused()
        {
            var huge = ModelTestUtil.FakeBytes(_content.Length * 3);
            _server.Handler = (i, ctx) => LocalHttpServer.ServeAsync(ctx, huge);
            var ex = Assert.ThrowsAsync<MecariModelException>(() =>
                _downloader.DownloadToFileAsync(Url, Path.Combine(_dir, "x"), _content.Length, null, CancellationToken.None));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.TooLarge));
        }

        [Test]
        public void Cancellation_Throws()
        {
            var gate = new TaskCompletionSource<bool>();
            _server.Handler = async (i, ctx) =>
            {
                ctx.Response.ContentLength64 = _content.Length;
                await ctx.Response.OutputStream.WriteAsync(_content, 0, 1000);
                await ctx.Response.OutputStream.FlushAsync();
                await Task.WhenAny(gate.Task, Task.Delay(5000));
            };
            using var cts = new CancellationTokenSource();
            var progress = new InlineProgress(v => { if (v > 0) cts.Cancel(); });
            Assert.That(async () => await _downloader.DownloadToFileAsync(Url, Path.Combine(_dir, "x"), _content.Length, progress, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
            gate.TrySetResult(true);
        }

        [Test]
        public async Task Manager_WithHttp_RetriesDroppedConnection_AndResumes()
        {
            // First request drops after 120 KB, second resumes with Range and completes.
            _server.Handler = (i, ctx) => LocalHttpServer.ServeAsync(ctx, _content, allowRange: true, stopAfter: i == 0 ? 120_000 : (int?)null);
            var spec = ModelTestUtil.FakeSpec(MecariModel.Prons, _content, Url);
            var m = ModelTestUtil.NewManager(_dir, _downloader, spec);
            string path = await m.EnsureModelAsync(MecariModel.Prons);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(_server.Requests, Is.EqualTo(2));
            Assert.That(_server.RangeHeaders[1], Is.Not.Null.And.StartsWith("bytes="));
        }

        [Test]
        public void Manager_WithHttp_404_FailsWithoutRetry()
        {
            _server.Handler = (i, ctx) => { ctx.Response.StatusCode = 404; return Task.CompletedTask; };
            var spec = ModelTestUtil.FakeSpec(MecariModel.Prons, _content, Url);
            var m = ModelTestUtil.NewManager(_dir, _downloader, spec);
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() => m.EnsureModelAsync(MecariModel.Prons));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.DownloadFailed));
            Assert.That(_server.Requests, Is.EqualTo(1));
        }

        private sealed class InlineProgress : IProgress<long>
        {
            private readonly Action<long> _a;
            public InlineProgress(Action<long> a) { _a = a; }
            public void Report(long value) => _a(value);
        }
    }

    /// <summary>Opt-in: set UMECARI_TEST_REAL_DOWNLOAD=1 to download the real prons model (~15 MB) from GitHub.</summary>
    [TestFixture]
    [Category("RealDownload")]
    public class RealModelDownloadTests
    {
        [Test]
        public async Task DownloadsOfficialPronsModel_AndVerifiesSha256()
        {
            if (Environment.GetEnvironmentVariable("UMECARI_TEST_REAL_DOWNLOAD") != "1")
                Assert.Ignore("Set UMECARI_TEST_REAL_DOWNLOAD=1 to run the real download test.");

            string dir = ModelTestUtil.NewTempDir();
            try
            {
                var m = new MecariModelManager(dir);
                string path = await m.EnsureModelAsync(MecariModel.Prons);
                var spec = MecariModelCatalog.Get(MecariModel.Prons);
                Assert.That(new FileInfo(path).Length, Is.EqualTo(spec.SizeBytes));
                using (var fs = File.OpenRead(path))
                    Assert.That(MecariModelManager.ComputeSha256(fs), Is.EqualTo(spec.Sha256));
                Assert.That(await m.VerifyAsync(MecariModel.Prons), Is.True);
            }
            finally
            {
                ModelTestUtil.TryDeleteDir(dir);
            }
        }
    }
}
