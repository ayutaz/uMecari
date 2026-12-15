using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace UMecari.Tests
{
    /// <summary>
    /// Regression tests for the Unity glue: StreamingAssets validation and extraction
    /// (<see cref="MecariStreamingAssets"/>) and the download stall clock
    /// (<see cref="DownloadStallTimer"/>). No model or native library is needed.
    /// </summary>
    public sealed class ReviewUnityGlueTests
    {
        private const string SaFolder = "uMecariReviewTests";

        private string _scratch;
        private bool _createdStreamingAssets;

        [SetUp]
        public void SetUp()
        {
            _scratch = Path.Combine(Path.GetTempPath(), "umecari-review-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_scratch);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_scratch)) Directory.Delete(_scratch, true); } catch (IOException) { }

            string sa = Application.streamingAssetsPath;
            string dir = Path.Combine(sa, SaFolder);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            if (File.Exists(dir + ".meta")) File.Delete(dir + ".meta");
            if (_createdStreamingAssets && Directory.Exists(sa) && !Directory.EnumerateFileSystemEntries(sa).Any())
            {
                Directory.Delete(sa);
                if (File.Exists(sa + ".meta")) File.Delete(sa + ".meta");
            }
        }

        private static MecariModelSpec SpecFor(byte[] data, string sha256 = null, long? size = null) =>
            new MecariModelSpec(MecariModel.PronsPitch, "review-test", "review.bin",
                sha256 ?? MecariModelManager.ComputeSha256(data), size ?? data.Length,
                "https://example.invalid/review.bin", "review", MecariPronType.Prons, true, false);

        private string WriteStreamingAsset(string name, byte[] data)
        {
            if (MecariStreamingAssets.RequiresWebRequest) Assert.Ignore("StreamingAssets is not a folder on this platform.");
            string sa = Application.streamingAssetsPath;
            if (!Directory.Exists(sa))
            {
                Directory.CreateDirectory(sa);
                _createdStreamingAssets = true;
            }
            string dir = Path.Combine(sa, SaFolder);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name), data);
            return SaFolder + "/" + name;
        }

        private static MecariModelException ModelError(Task task)
        {
            Assert.That(task.IsFaulted, Is.True, "expected the task to fail");
            Exception e = TestModels.GetTaskException(task);
            Assert.That(e, Is.InstanceOf<MecariModelException>(), e?.ToString());
            return (MecariModelException)e;
        }

        // ------------------------------------------------------------------ finding 3: spec on file-IO platforms

        [UnityTest]
        public IEnumerator GetFilePathAsync_FileIo_MatchingSpec_ReturnsPath()
        {
            byte[] data = Encoding.UTF8.GetBytes("uMecari review: matching model bytes");
            string rel = WriteStreamingAsset("ok.bin", data);

            Task<string> task = MecariStreamingAssets.GetFilePathAsync(rel, SpecFor(data));
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), TestModels.GetTaskException(task)?.ToString());
            Assert.That(File.ReadAllBytes(task.Result), Is.EqualTo(data));
        }

        [UnityTest]
        public IEnumerator GetFilePathAsync_FileIo_WrongSha_ThrowsIntegrityMismatch()
        {
            byte[] data = Encoding.UTF8.GetBytes("uMecari review: tampered model bytes");
            string rel = WriteStreamingAsset("badsha.bin", data);
            var spec = SpecFor(data, sha256: new string('0', 64));

            Task<string> task = MecariStreamingAssets.GetFilePathAsync(rel, spec);
            yield return TestModels.WaitForTask(task);

            Assert.That(ModelError(task).Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
        }

        [UnityTest]
        public IEnumerator GetFilePathAsync_FileIo_WrongSize_ThrowsIntegrityMismatch()
        {
            byte[] data = Encoding.UTF8.GetBytes("uMecari review: truncated model bytes");
            string rel = WriteStreamingAsset("badsize.bin", data);

            Task<string> task = MecariStreamingAssets.GetFilePathAsync(rel, SpecFor(data, size: data.Length + 1));
            yield return TestModels.WaitForTask(task);

            Assert.That(ModelError(task).Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
        }

        [UnityTest]
        public IEnumerator GetFilePathAsync_FileIo_NoSpec_ReturnsPathWithoutHashing()
        {
            byte[] data = Encoding.UTF8.GetBytes("uMecari review: unvalidated");
            string rel = WriteStreamingAsset("nospec.bin", data);

            Task<string> task = MecariStreamingAssets.GetFilePathAsync(rel);
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), TestModels.GetTaskException(task)?.ToString());
        }

        [UnityTest]
        public IEnumerator GetFilePathAsync_FileIo_Missing_ThrowsNotFound()
        {
            if (MecariStreamingAssets.RequiresWebRequest) Assert.Ignore("StreamingAssets is not a folder on this platform.");
            Task<string> task = MecariStreamingAssets.GetFilePathAsync(SaFolder + "/missing-" + Guid.NewGuid().ToString("N") + ".bin");
            yield return TestModels.WaitForTask(task);

            Assert.That(ModelError(task).Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
        }

        // ------------------------------------------------------------------ finding 4: shared extraction

        private string MakeSource(int size)
        {
            var data = new byte[size];
            new System.Random(1234).NextBytes(data);
            string src = Path.Combine(_scratch, "source.bin");
            File.WriteAllBytes(src, data);
            return src;
        }

        [UnityTest]
        public IEnumerator Extraction_ConcurrentCallers_ShareOneTask_NoTruncation()
        {
            string src = MakeSource(3 * 1024 * 1024 + 17);
            string url = new Uri(src).AbsoluteUri;
            string dest = Path.Combine(_scratch, "out", "model.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            // Leftovers of an older version / crash must not break or leak.
            File.WriteAllText(dest + ".partial", "stale");
            File.WriteAllText(dest + ".0123456789abcdef.partial", "stale");

            int before = MecariStreamingAssets.InFlightExtractionCount;
            Task<string> a = MecariStreamingAssets.GetOrStartExtraction(url, dest, "build-1");
            Task<string> b = MecariStreamingAssets.GetOrStartExtraction(url, dest, "build-1");
            Assert.That(b, Is.SameAs(a), "concurrent callers for one destination must share the extraction");
            Assert.That(MecariStreamingAssets.InFlightExtractionCount, Is.EqualTo(before + 1));

            yield return TestModels.WaitForTask(Task.WhenAll(a, b));
            Assert.That(a.Status, Is.EqualTo(TaskStatus.RanToCompletion), TestModels.GetTaskException(a)?.ToString());
            Assert.That(a.Result, Is.EqualTo(dest));
            Assert.That(File.ReadAllBytes(dest), Is.EqualTo(File.ReadAllBytes(src)));
            Assert.That(File.ReadAllText(dest + ".build"), Is.EqualTo("build-1"));
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(dest), "*.partial"), Is.Empty, "no partial file may be left behind");

            // The in-flight entry is removed on the main thread after completion.
            yield return null;
            yield return null;
            Assert.That(MecariStreamingAssets.InFlightExtractionCount, Is.EqualTo(before));

            // Same build: served from the extracted copy without a new extraction.
            Task<string> c = MecariStreamingAssets.GetOrStartExtraction(url, dest, "build-1");
            Assert.That(c.IsCompleted, Is.True);
            Assert.That(c.Result, Is.EqualTo(dest));
        }

        [UnityTest]
        public IEnumerator Extraction_NewBuild_ReplacesCopyAtomically()
        {
            string src = MakeSource(64 * 1024);
            string url = new Uri(src).AbsoluteUri;
            string dest = Path.Combine(_scratch, "out2", "model.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.WriteAllText(dest, "old copy from a previous build");
            File.WriteAllText(dest + ".build", "build-old");

            Task<string> t = MecariStreamingAssets.GetOrStartExtraction(url, dest, "build-new");
            yield return TestModels.WaitForTask(t);

            Assert.That(t.Status, Is.EqualTo(TaskStatus.RanToCompletion), TestModels.GetTaskException(t)?.ToString());
            Assert.That(File.ReadAllBytes(dest), Is.EqualTo(File.ReadAllBytes(src)));
            Assert.That(File.ReadAllText(dest + ".build"), Is.EqualTo("build-new"));
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(dest), "*.partial"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator Extraction_MissingSource_FailsWithoutLeavingFiles()
        {
            string url = new Uri(Path.Combine(_scratch, "does-not-exist.bin")).AbsoluteUri;
            string dest = Path.Combine(_scratch, "out3", "model.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));

            Task<string> t = MecariStreamingAssets.GetOrStartExtraction(url, dest, "build-1");
            yield return TestModels.WaitForTask(t);

            Assert.That(ModelError(t).Kind, Is.EqualTo(MecariModelErrorKind.NotFound).Or.EqualTo(MecariModelErrorKind.LoadFailed));
            Assert.That(File.Exists(dest), Is.False);
            Assert.That(File.Exists(dest + ".build"), Is.False);
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(dest), "*.partial"), Is.Empty);
        }

        [Test]
        public void Extraction_OffMainThread_Throws()
        {
            string dest = Path.Combine(_scratch, "out4", "model.bin");
            Task<string> t = Task.Run(() => MecariStreamingAssets.GetOrStartExtraction("file:///nowhere", dest, "b"));
            var e = Assert.Throws<AggregateException>(() => t.Wait());
            Assert.That(e.InnerException, Is.InstanceOf<InvalidOperationException>());
        }

        // ------------------------------------------------------------------ finding 11: stall clock

        [Test]
        public void StallTimer_CountsRunningTime_ResetsOnProgress()
        {
            var t = new DownloadStallTimer(100.0);
            for (int i = 1; i <= 10; i++) t.Tick(100.0 + i * 0.5, progressed: false);
            Assert.That(t.StalledSeconds, Is.EqualTo(5.0).Within(1e-9));

            t.Tick(105.6, progressed: true);
            Assert.That(t.StalledSeconds, Is.EqualTo(0.0));
            t.Tick(106.6, progressed: false);
            Assert.That(t.StalledSeconds, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void StallTimer_IgnoresSuspension_LongerThanTimeout()
        {
            // App backgrounded for 10 minutes between two frames: not a stall.
            var t = new DownloadStallTimer(0.0);
            t.Tick(0.016, progressed: false);
            t.Tick(600.0, progressed: false);
            t.Tick(600.016, progressed: false);
            Assert.That(t.StalledSeconds, Is.LessThan(1.0));
            Assert.That(t.StalledSeconds, Is.LessThan(new UnityWebRequestModelDownloader().StallTimeoutSeconds));
        }

        [Test]
        public void StallTimer_RealStall_StillExceedsTimeout()
        {
            // 70 s of running frames (30 fps) without a byte must still trip the default 60 s timeout.
            var t = new DownloadStallTimer(0.0);
            for (int i = 1; i <= 70 * 30; i++) t.Tick(i / 30.0, progressed: false);
            Assert.That(t.StalledSeconds, Is.GreaterThan(new UnityWebRequestModelDownloader().StallTimeoutSeconds));
        }

        [Test]
        public void StallTimer_ClockGoingBackwards_IsIgnored()
        {
            var t = new DownloadStallTimer(10.0);
            t.Tick(9.0, progressed: false);
            Assert.That(t.StalledSeconds, Is.EqualTo(0.0));
            t.Tick(9.5, progressed: false);
            Assert.That(t.StalledSeconds, Is.EqualTo(0.5).Within(1e-9));
        }
    }
}
