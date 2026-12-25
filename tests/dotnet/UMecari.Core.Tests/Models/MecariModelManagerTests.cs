#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari;

namespace UMecari.Core.Tests.Models
{
    [TestFixture]
    [NonParallelizable] // uses UMECARI_OFFLINE / UMECARI_CACHE_DIR environment variables
    public class MecariModelManagerTests
    {
        private string _dir = "";
        private byte[] _content = Array.Empty<byte>();
        private MecariModelSpec _spec = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = ModelTestUtil.NewTempDir();
            _content = ModelTestUtil.FakeBytes(100_000);
            _spec = ModelTestUtil.FakeSpec(MecariModel.PronsPitch, _content);
            Environment.SetEnvironmentVariable(MecariModelManager.OfflineEnvVar, null);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(MecariModelManager.OfflineEnvVar, null);
            ModelTestUtil.TryDeleteDir(_dir);
        }

        private string Partial(MecariModelManager m) => m.GetModelPath(MecariModel.PronsPitch) + ".partial";
        private string Stamp(MecariModelManager m) => m.GetModelPath(MecariModel.PronsPitch) + ".sha256-verified";

        [Test]
        public void Constructor_DoesNotTouchFileSystem()
        {
            string dir = Path.Combine(_dir, "not-created");
            var m = new MecariModelManager(dir);
            Assert.That(Directory.Exists(dir), Is.False);
            Assert.That(m.IsCached(MecariModel.Prons), Is.False);
            Assert.That(m.GetModelPath(MecariModel.Prons),
                Is.EqualTo(Path.Combine(Path.GetFullPath(dir), "models-20261212", "mecari_prons.bin.xz")));
            Assert.That(m.MaxRetries, Is.EqualTo(3));
        }

        [Test]
        public async Task Ensure_DownloadsVerifiesAndCaches()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            var reports = new List<MecariDownloadProgress>();
            var progress = new SyncProgress<MecariDownloadProgress>(reports.Add);

            string path = await m.EnsureModelAsync(MecariModel.PronsPitch, progress);

            Assert.That(path, Is.EqualTo(Path.Combine(_dir, "test-release", _spec.FileName)));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(File.Exists(Partial(m)), Is.False);
            Assert.That(File.Exists(Stamp(m)), Is.True);
            Assert.That(m.IsCached(MecariModel.PronsPitch), Is.True);
            Assert.That(reports, Is.Not.Empty);
            Assert.That(reports.Last().BytesReceived, Is.EqualTo(_content.Length));
            Assert.That(reports.Last().Fraction, Is.EqualTo(1.0));

            // Second call: cached, no download.
            string again = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(again, Is.EqualTo(path));
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public void HashMismatch_RetriedOnceThenIntegrityMismatch()
        {
            var wrong = ModelTestUtil.FakeBytes(_content.Length, seed: 99);
            var dl = new FakeDownloader(wrong);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);

            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
            Assert.That(dl.Calls, Is.EqualTo(2));
            Assert.That(File.Exists(m.GetModelPath(MecariModel.PronsPitch)), Is.False);
            Assert.That(File.Exists(Partial(m)), Is.False);
        }

        [Test]
        public async Task HashMismatch_ThenCorrectOnRetry_Succeeds()
        {
            var wrong = ModelTestUtil.FakeBytes(_content.Length, seed: 99);
            var dl = new FakeDownloader(_content);
            dl.Behavior = (i, dest, p, ct) => FakeDownloader.WriteAsync(dest, i == 0 ? wrong : _content, p, ct);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);

            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(dl.Calls, Is.EqualTo(2));
        }

        [Test]
        public void Offline_Missing_ThrowsNotFound_WithoutDownloading()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.OfflineMode = true;

            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
            Assert.That(dl.Calls, Is.EqualTo(0));
        }

        [Test]
        public void Offline_ByEnvironmentVariable()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            Assert.That(m.OfflineMode, Is.False);
            Environment.SetEnvironmentVariable(MecariModelManager.OfflineEnvVar, "1");
            Assert.That(m.OfflineMode, Is.True);

            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
            Assert.That(dl.Calls, Is.EqualTo(0));
        }

        [Test]
        public async Task Offline_CachedFile_IsReturned()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            await m.EnsureModelAsync(MecariModel.PronsPitch);
            File.Delete(Stamp(m)); // force a full hash on the offline path
            m.OfflineMode = true;
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(File.Exists(path), Is.True);
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public async Task Offline_CorruptCachedFile_ThrowsIntegrityMismatch()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            CorruptInPlace(path, touchMtime: true);
            m.OfflineMode = true;
            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
        }

        [Test]
        public async Task TransientErrors_RetriedThenSuccess()
        {
            var dl = new FakeDownloader(_content);
            dl.Behavior = (i, dest, p, ct) =>
            {
                if (i == 0) throw new IOException("connection reset");
                if (i == 1) throw new MecariDownloadException("HTTP 503", isTransient: true, httpStatusCode: 503);
                return FakeDownloader.WriteAsync(dest, _content, p, ct);
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(dl.Calls, Is.EqualTo(3));
        }

        [Test]
        public void TransientErrors_ExhaustRetries_DownloadFailed()
        {
            var dl = new FakeDownloader(_content);
            dl.Behavior = (i, dest, p, ct) => throw new IOException("down");
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.MaxRetries = 2;
            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.DownloadFailed));
            Assert.That(ex.InnerException, Is.InstanceOf<IOException>());
            Assert.That(dl.Calls, Is.EqualTo(3));
        }

        [Test]
        public void NonTransientError_NotRetried()
        {
            var dl = new FakeDownloader(_content);
            dl.Behavior = (i, dest, p, ct) => throw new MecariDownloadException("HTTP 404", isTransient: false, httpStatusCode: 404);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            var ex = Assert.ThrowsAsync<MecariDownloadException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.HttpStatusCode, Is.EqualTo(404));
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public void TruncatedDownload_IsTransient()
        {
            var dl = new FakeDownloader(_content);
            dl.Behavior = (i, dest, p, ct) => FakeDownloader.WriteAsync(dest, i < 2 ? _content.Take(1000).ToArray() : _content, p, ct);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            Assert.DoesNotThrowAsync(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(dl.Calls, Is.EqualTo(3));
        }

        [Test]
        public void Cancellation_MidDownload_LeavesNoFinalFile()
        {
            using var cts = new CancellationTokenSource();
            var dl = new FakeDownloader(_content);
            dl.Behavior = async (i, dest, p, ct) =>
            {
                await FakeDownloader.WriteAsync(dest, _content.Take(_content.Length / 2).ToArray(), p, ct);
                cts.Cancel();
                await Task.Delay(Timeout.Infinite, ct);
            };
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);

            Assert.That(async () => await m.EnsureModelAsync(MecariModel.PronsPitch, null, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(File.Exists(m.GetModelPath(MecariModel.PronsPitch)), Is.False);
            Assert.That(File.Exists(Stamp(m)), Is.False);
            Assert.That(m.IsCached(MecariModel.PronsPitch), Is.False);
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public async Task Concurrent_EnsureFrom8Tasks_DownloadsOnce()
        {
            var dl = new FakeDownloader(_content, delay: TimeSpan.FromMilliseconds(200));
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => m.EnsureModelAsync(MecariModel.PronsPitch))).ToArray();
            string[] paths = await Task.WhenAll(tasks);
            Assert.That(paths.Distinct().Count(), Is.EqualTo(1));
            Assert.That(dl.Calls, Is.EqualTo(1));
            Assert.That(File.ReadAllBytes(paths[0]), Is.EqualTo(_content));
        }

        [Test]
        public async Task Concurrent_TwoManagerInstances_DownloadOnce()
        {
            var dl = new FakeDownloader(_content, delay: TimeSpan.FromMilliseconds(200));
            var a = ModelTestUtil.NewManager(_dir, dl, _spec);
            var b = ModelTestUtil.NewManager(_dir, dl, _spec);
            await Task.WhenAll(
                Task.Run(() => a.EnsureModelAsync(MecariModel.PronsPitch)),
                Task.Run(() => b.EnsureModelAsync(MecariModel.PronsPitch)));
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public void CrossProcessLock_Held_ThrowsBusyAfterTimeout()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            m.LockTimeout = TimeSpan.FromMilliseconds(300);
            string lockPath = m.GetModelPath(MecariModel.PronsPitch) + ".lock";
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);

            // Simulates another process holding the lock (an exclusive handle on the lock file).
            using (new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
                Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.Busy));
                Assert.That(dl.Calls, Is.EqualTo(0));
                var ex2 = Assert.Throws<MecariModelException>(() => m.Delete(MecariModel.PronsPitch));
                Assert.That(ex2!.Kind, Is.EqualTo(MecariModelErrorKind.Busy));
            }

            // Released: works.
            Assert.DoesNotThrowAsync(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public async Task CrossProcessLock_ReleasedWhileWaiting_Proceeds()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string lockPath = m.GetModelPath(MecariModel.PronsPitch) + ".lock";
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
            var holder = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var task = m.EnsureModelAsync(MecariModel.PronsPitch);
            await Task.Delay(200);
            Assert.That(task.IsCompleted, Is.False);
            holder.Dispose();
            await task;
            Assert.That(dl.Calls, Is.EqualTo(1));
        }

        [Test]
        public async Task VerifyStamp_SkipsRehash_VerifyAsyncDoesFullHash()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(await m.VerifyAsync(MecariModel.PronsPitch), Is.True);

            // Same size and same mtime: EnsureModelAsync trusts the stamp (proves no rehash) ...
            CorruptInPlace(path, touchMtime: false);
            string again = await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(again, Is.EqualTo(path));
            Assert.That(dl.Calls, Is.EqualTo(1));

            // ... while VerifyAsync hashes the whole file and drops the stamp.
            Assert.That(await m.VerifyAsync(MecariModel.PronsPitch), Is.False);
            Assert.That(File.Exists(Stamp(m)), Is.False);

            // Next ensure rehashes, detects corruption and downloads again.
            await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(dl.Calls, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(await m.VerifyAsync(MecariModel.PronsPitch), Is.True);
        }

        [Test]
        public async Task CorruptCachedFile_ChangedMtime_IsDetectedAndRedownloaded()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            CorruptInPlace(path, touchMtime: true);

            await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(dl.Calls, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
        }

        [Test]
        public async Task CorruptCachedFile_WrongSize_IsDetectedAndRedownloaded()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            Assert.That(m.IsCached(MecariModel.PronsPitch), Is.False);

            await m.EnsureModelAsync(MecariModel.PronsPitch);
            Assert.That(dl.Calls, Is.EqualTo(2));
            Assert.That(m.IsCached(MecariModel.PronsPitch), Is.True);
        }

        [Test]
        public async Task PreSeededFile_WithoutStamp_IsHashedAndAccepted()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            string path = m.GetModelPath(MecariModel.PronsPitch);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, _content);

            m.OfflineMode = true;
            Assert.That(await m.EnsureModelAsync(MecariModel.PronsPitch), Is.EqualTo(path));
            Assert.That(File.Exists(Stamp(m)), Is.True);
            Assert.That(dl.Calls, Is.EqualTo(0));
        }

        [Test]
        public async Task Delete_RemovesFileStampAndPartial()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            Assert.That(m.Delete(MecariModel.PronsPitch), Is.False);
            string path = await m.EnsureModelAsync(MecariModel.PronsPitch);
            File.WriteAllBytes(Partial(m), new byte[] { 1 });

            Assert.That(m.Delete(MecariModel.PronsPitch), Is.True);
            Assert.That(File.Exists(path), Is.False);
            Assert.That(File.Exists(Stamp(m)), Is.False);
            Assert.That(File.Exists(Partial(m)), Is.False);
            Assert.That(m.IsCached(MecariModel.PronsPitch), Is.False);
            Assert.That(await m.VerifyAsync(MecariModel.PronsPitch), Is.False);
        }

        [Test]
        public async Task ForceDownload_ReplacesExistingFile()
        {
            var dl = new FakeDownloader(_content);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            await m.EnsureModelAsync(MecariModel.PronsPitch);
            await m.DownloadAsync(MecariModel.PronsPitch, force: false);
            Assert.That(dl.Calls, Is.EqualTo(1));
            string path = await m.DownloadAsync(MecariModel.PronsPitch, force: true);
            Assert.That(dl.Calls, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
            Assert.That(await m.VerifyAsync(MecariModel.PronsPitch), Is.True);

            // Simulate a verified partial that disappeared just before publication.
            var replace = typeof(MecariModelManager).GetMethod("ReplaceFile",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var error = Assert.Throws<System.Reflection.TargetInvocationException>(
                () => replace.Invoke(null, new object[] { Partial(m), path }));
            Assert.That(error!.InnerException, Is.InstanceOf<IOException>());
            Assert.That(File.Exists(path), Is.True, "Failed refresh must keep the previous model.");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(_content));
        }

        [Test]
        public void TooLargeDownload_AbortedAndNotRetried()
        {
            var huge = ModelTestUtil.FakeBytes(_content.Length * 3);
            var dl = new FakeDownloader(huge);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.TooLarge));
            Assert.That(dl.Calls, Is.EqualTo(1));
            Assert.That(File.Exists(Partial(m)), Is.False);
        }

        [Test]
        public void TooLargeDownload_WithoutProgressReports_IsRejectedAfterwards()
        {
            var huge = ModelTestUtil.FakeBytes(_content.Length * 3);
            var dl = new FakeDownloader(huge);
            dl.Behavior = (i, dest, p, ct) => FakeDownloader.WriteAsync(dest, huge, null, ct);
            var m = ModelTestUtil.NewManager(_dir, dl, _spec);
            var ex = Assert.ThrowsAsync<MecariModelException>(() => m.EnsureModelAsync(MecariModel.PronsPitch));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.TooLarge));
        }

        [Test]
        public void ComputeSha256_KnownVector_LowercaseHex()
        {
            const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
            var bytes = System.Text.Encoding.ASCII.GetBytes("abc");
            using var ms = new MemoryStream(bytes);
            Assert.That(MecariModelManager.ComputeSha256(ms), Is.EqualTo(abc));
            Assert.That(MecariModelManager.ComputeSha256(bytes), Is.EqualTo(abc));
            Assert.That(MecariModelManager.ComputeSha256(new ReadOnlySpan<byte>(bytes)), Is.EqualTo(abc));
        }

        [Test]
        public void DefaultCacheDirectory_HonoursEnvironmentVariable()
        {
            string? old = Environment.GetEnvironmentVariable(MecariModelManager.CacheDirEnvVar);
            try
            {
                Environment.SetEnvironmentVariable(MecariModelManager.CacheDirEnvVar, _dir);
                Assert.That(MecariModelManager.GetDefaultCacheDirectory(), Is.EqualTo(_dir));
                Environment.SetEnvironmentVariable(MecariModelManager.CacheDirEnvVar, null);
                string d = MecariModelManager.GetDefaultCacheDirectory();
                Assert.That(Path.IsPathRooted(d), Is.True);
                StringAssert.Contains("mecari", d.ToLowerInvariant());
            }
            finally
            {
                Environment.SetEnvironmentVariable(MecariModelManager.CacheDirEnvVar, old);
            }
        }

        [Test]
        public void PlatformDefault_DoesNotOverrideExplicitDefault()
        {
            // Note: mutates process-wide state; restores an explicit default afterwards.
            var platform = new MecariModelManager(Path.Combine(_dir, "platform"));
            var custom = new MecariModelManager(Path.Combine(_dir, "custom"));
            var before = MecariModelManager.Default;
            try
            {
                if (!MecariModelManager.IsDefaultExplicitlySet)
                {
                    Assert.That(MecariModelManager.SetPlatformDefault(platform), Is.True);
                    Assert.That(MecariModelManager.Default, Is.SameAs(platform));
                }
                MecariModelManager.Default = custom;
                Assert.That(MecariModelManager.IsDefaultExplicitlySet, Is.True);
                Assert.That(MecariModelManager.SetPlatformDefault(platform), Is.False);
                Assert.That(MecariModelManager.Default, Is.SameAs(custom));
            }
            finally
            {
                MecariModelManager.Default = before;
            }
        }

        private static void CorruptInPlace(string path, bool touchMtime)
        {
            var mtime = File.GetLastWriteTimeUtc(path);
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite))
            {
                fs.Position = 10;
                int b = fs.ReadByte();
                fs.Position = 10;
                fs.WriteByte((byte)(b ^ 0xFF));
            }
            File.SetLastWriteTimeUtc(path, touchMtime ? mtime.AddSeconds(5) : mtime);
        }

        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> _a;
            private readonly object _lock = new object();
            public SyncProgress(Action<T> a) { _a = a; }
            public void Report(T value) { lock (_lock) _a(value); }
        }
    }
}
