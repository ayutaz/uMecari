#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;

namespace UMecari.Tests.Api
{
    [TestFixture]
    public sealed class MecariAnalyzerTests
    {
        private string _tmp = "";

        [SetUp]
        public void SetUp()
        {
            _tmp = Path.Combine(Path.GetTempPath(), "umecari-api-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tmp);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tmp, true); } catch (IOException) { }
        }

        // ---- creation ---------------------------------------------------------------------

        [Test]
        public void CreateFromBytes_Array_SetsModelInfoAndBackend()
        {
            var mock = new MockBackend(true, MecariPronType.Prons);
            using var a = MecariAnalyzer.CreateFromBytes(ApiTestHelpers.FakeModel, new MecariSettings { Backend = mock }, "custom");
            Assert.That(a.Backend, Is.SameAs(mock));
            Assert.That(a.Backend.IsRealInference, Is.False);
            Assert.That(a.ModelInfo.Name, Is.EqualTo("custom"));
            Assert.That(a.ModelInfo.HasPitchAccent, Is.True);
            Assert.That(a.ModelInfo.PronType, Is.EqualTo(MecariPronType.Prons));
            Assert.That(a.ModelInfo.ModelKind, Is.EqualTo(MecariModelKind.LinearAccent));
            Assert.That(a.ModelInfo.Path, Is.Null);
            Assert.That(a.ModelInfo.Sha256, Is.Null);
            Assert.That(a.IsDisposed, Is.False);
        }

        [Test]
        public void CreateFromBytes_Span_Works()
        {
            var mock = new MockBackend(false, MecariPronType.Readings);
            ReadOnlySpan<byte> span = ApiTestHelpers.FakeModel;
            using var a = MecariAnalyzer.CreateFromBytes(span, new MecariSettings { Backend = mock });
            Assert.That(a.ModelInfo.Name, Is.Null);
            Assert.That(a.ModelInfo.HasPitchAccent, Is.False);
            Assert.That(a.ModelInfo.PronType, Is.EqualTo(MecariPronType.Readings));
            Assert.That(a.ModelInfo.ModelKind, Is.EqualTo(MecariModelKind.LinearPronOnly));
        }

        [Test]
        public void CreateFromBytes_CorruptOrEmpty_ThrowsModelException_AndLeaksNoEngine()
        {
            var mock = new MockBackend();
            var s = new MecariSettings { Backend = mock };
            Assert.Throws<MecariModelException>(() => MecariAnalyzer.CreateFromBytes(System.Text.Encoding.ASCII.GetBytes("BADMODEL"), s));
            Assert.Throws<MecariModelException>(() => MecariAnalyzer.CreateFromBytes(Array.Empty<byte>(), s));
            Assert.Throws<ArgumentNullException>(() => MecariAnalyzer.CreateFromBytes((byte[])null!, s));
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
        }

        [Test]
        public void CreateFromFile_InfersOfficialName()
        {
            string path = Path.Combine(_tmp, "mecari_prons_pitch.bin.xz");
            File.WriteAllBytes(path, ApiTestHelpers.FakeModel);
            using var a = MecariAnalyzer.CreateFromFile(path, new MecariSettings { Backend = new MockBackend() });
            Assert.That(a.ModelInfo.Name, Is.EqualTo("prons_pitch"));
            Assert.That(a.ModelInfo.Path, Is.EqualTo(path));
        }

        [TestCase("mecari_prons_pitch.bin.xz", "prons_pitch")]
        [TestCase("mecari_readings.bin", "readings")]
        [TestCase("mecari_tenji.bin.xz", "tenji")]
        [TestCase("my_model.bin.xz", null)]
        [TestCase("mecari_unknown.bin.xz", null)]
        public void GuessModelName(string file, string? expected)
        {
            Assert.That(MecariAnalyzer.GuessModelName(Path.Combine("dir", file)), Is.EqualTo(expected));
        }

        [Test]
        public async Task CreateFromFileAsync_Works()
        {
            string path = Path.Combine(_tmp, "custom.bin");
            File.WriteAllBytes(path, ApiTestHelpers.FakeModel);
            using var a = await MecariAnalyzer.CreateFromFileAsync(path, new MecariSettings { Backend = new MockBackend() });
            Assert.That(a.ModelInfo.Name, Is.Null);
            Assert.That(a.Analyze("あ").Tokens.Count, Is.EqualTo(1));
        }

        [Test]
        public void CreateFromFile_Missing_ThrowsNotFound()
        {
            var s = new MecariSettings { Backend = new MockBackend() };
            string missing = Path.Combine(_tmp, "nope", "mecari_prons.bin.xz");
            var ex = Assert.Throws<MecariModelException>(() => MecariAnalyzer.CreateFromFile(missing, s));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
            var ex2 = Assert.ThrowsAsync<MecariModelException>(() => MecariAnalyzer.CreateFromFileAsync(Path.Combine(_tmp, "missing.bin"), s));
            Assert.That(ex2!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
        }

        [Test]
        public void CreateFromFileAsync_PreCancelled_Throws()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.That(async () => await MecariAnalyzer.CreateFromFileAsync(Path.Combine(_tmp, "x.bin"), new MecariSettings { Backend = new MockBackend() }, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
        }

        [Test]
        public async Task CreateAsync_UsesModelManagerWithCustomSpec_Offline()
        {
            byte[] bytes = ApiTestHelpers.FakeModel;
            string sha = MecariModelManager.ComputeSha256(bytes);
            var spec = new MecariModelSpec(MecariModel.PronsPitch, "prons_pitch", "mecari_prons_pitch.bin.xz", sha, bytes.Length,
                "https://invalid.example/never", "test-release", MecariPronType.Prons, true, true);
            var manager = new MecariModelManager(_tmp, null, m => spec) { OfflineMode = true };
            string modelPath = manager.GetModelPath(MecariModel.PronsPitch);
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            File.WriteAllBytes(modelPath, bytes);

            var mock = new MockBackend();
            using var a = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch, new MecariSettings { Backend = mock, ModelManager = manager });
            Assert.That(a.ModelInfo.Name, Is.EqualTo("prons_pitch"));
            Assert.That(a.ModelInfo.Release, Is.EqualTo("test-release"));
            Assert.That(a.ModelInfo.Sha256, Is.EqualTo(sha));
            Assert.That(a.ModelInfo.Path, Is.EqualTo(modelPath));
            Assert.That(a.ModelInfo.HasPitchAccent, Is.True);
        }

        [Test]
        public void CreateAsync_OfflineAndMissing_ThrowsNotFound()
        {
            byte[] bytes = ApiTestHelpers.FakeModel;
            var spec = new MecariModelSpec(MecariModel.Prons, "prons", "mecari_prons.bin.xz", MecariModelManager.ComputeSha256(bytes), bytes.Length,
                "https://invalid.example/never", "test-release", MecariPronType.Prons, false, true);
            var manager = new MecariModelManager(_tmp, null, m => spec) { OfflineMode = true };
            var mock = new MockBackend();
            var ex = Assert.ThrowsAsync<MecariModelException>(() => MecariAnalyzer.CreateAsync(MecariModel.Prons, new MecariSettings { Backend = mock, ModelManager = manager }));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
        }

        // ---- sync analysis ----------------------------------------------------------------

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(" \t\r\n ")]
        [TestCase("今日はいい天気ですね。")]
        [TestCase("行1\r\n行2\n")]
        [TestCase("絵文字🎉と👍🏽です")]
        [TestCase("été")]
        [TestCase("a\0b")]
        [TestCase("  前後に空白  ")]
        public void Analyze_ReconstructsInput(string text)
        {
            using var a = ApiTestHelpers.CreateMock();
            var r = a.Analyze(text);
            Assert.That(r.Text, Is.EqualTo(text));
            Assert.That(ApiTestHelpers.Reconstruct(r), Is.EqualTo(text));
            foreach (var t in r.Tokens)
                Assert.That(text.Substring(t.Start, t.End - t.Start), Is.EqualTo(t.Surface));
            Assert.That(r.Model, Is.SameAs(a.ModelInfo));
        }

        [Test]
        public void Analyze_EmptyAndWhitespace_HaveNoTokens()
        {
            using var a = ApiTestHelpers.CreateMock();
            var e = a.Analyze("");
            Assert.That(e.Tokens, Is.Empty);
            Assert.That(e.AccentPhrases, Is.Empty);
            Assert.That(e.Pronunciation, Is.EqualTo(""));
            var w = a.Analyze(" \n ");
            Assert.That(w.Tokens, Is.Empty);
            Assert.That(w.TrailingWhitespace, Is.EqualTo(" \n "));
        }

        [Test]
        public void Analyze_Emoji_UsesUtf16Offsets()
        {
            using var a = ApiTestHelpers.CreateMock();
            var r = a.Analyze("🎉あ");
            Assert.That(r.Tokens.Count, Is.EqualTo(2));
            Assert.That(r.Tokens[0].Start, Is.EqualTo(0));
            Assert.That(r.Tokens[0].End, Is.EqualTo(2));
            Assert.That(r.Tokens[0].Utf8End, Is.EqualTo(4));
            Assert.That(r.Tokens[1].Start, Is.EqualTo(2));
            Assert.That(r.Tokens[1].Utf8Start, Is.EqualTo(4));
            Assert.That(r.Tokens[1].Utf8End, Is.EqualTo(7));
        }

        [Test]
        public void Analyze_KeepRawJson()
        {
            using (var a = ApiTestHelpers.CreateMock(keepRaw: false))
                Assert.That(a.Analyze("あ").RawJson, Is.Null);
            using (var b = ApiTestHelpers.CreateMock(keepRaw: true))
            {
                var r = b.Analyze("あ");
                Assert.That(r.RawJson, Is.Not.Null);
                StringAssert.Contains("\"tokens\"", r.RawJson);
            }
        }

        [Test]
        public void Analyze_Null_Throws()
        {
            using var a = ApiTestHelpers.CreateMock();
            Assert.Throws<ArgumentNullException>(() => a.Analyze(null!));
            Assert.Throws<ArgumentNullException>(() => a.AnalyzeAsync(null!));
        }

        // ---- async ------------------------------------------------------------------------

        [Test]
        public async Task AnalyzeAsync_ReturnsSameAsSync()
        {
            using var a = ApiTestHelpers.CreateMock();
            var r = await a.AnalyzeAsync("東京都");
            Assert.That(r.Pronunciation, Is.EqualTo(a.Analyze("東京都").Pronunciation));
        }

        [Test]
        public void AnalyzeAsync_PreCancelled_DoesNotCallBackend()
        {
            var mock = new MockBackend();
            using var a = ApiTestHelpers.CreateMock(mock);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.That(async () => await a.AnalyzeAsync("あいう", cts.Token), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(mock.AnalyzeCallCount, Is.EqualTo(0));
        }

        // ---- batch ------------------------------------------------------------------------

        [Test]
        public async Task AnalyzeBatchAsync_PreservesOrder_AndReportsProgress()
        {
            var mock = new MockBackend { AnalyzeDelay = TimeSpan.FromMilliseconds(2) };
            using var a = ApiTestHelpers.CreateMock(mock);
            var texts = Enumerable.Range(0, 40).Select(i => new string('あ', 1 + (i * 7) % 5) + i).ToList();
            int maxCompleted = 0, reports = 0, totalSeen = 0;
            var progress = new SyncProgress<MecariBatchProgress>(p =>
            {
                Interlocked.Increment(ref reports);
                InterlockedMax(ref maxCompleted, p.Completed);
                totalSeen = p.Total;
            });
            var results = await a.AnalyzeBatchAsync(texts, 4, progress);
            Assert.That(results.Count, Is.EqualTo(texts.Count));
            for (int i = 0; i < texts.Count; i++) Assert.That(results[i].Text, Is.EqualTo(texts[i]));
            Assert.That(reports, Is.EqualTo(texts.Count));
            Assert.That(maxCompleted, Is.EqualTo(texts.Count));
            Assert.That(totalSeen, Is.EqualTo(texts.Count));
        }

        [Test]
        public async Task AnalyzeBatchAsync_RespectsMaxConcurrency()
        {
            var counting = new ConcurrencyCountingBackend(new MockBackend()) { Delay = TimeSpan.FromMilliseconds(5) };
            using var a = MecariAnalyzer.CreateFromBytes(ApiTestHelpers.FakeModel, new MecariSettings { Backend = counting });
            var texts = Enumerable.Range(0, 24).Select(i => "テキスト" + i).ToList();
            await a.AnalyzeBatchAsync(texts, 3);
            Assert.That(counting.Calls, Is.EqualTo(24));
            Assert.That(counting.Peak, Is.LessThanOrEqualTo(3));
            Assert.That(counting.Peak, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public async Task AnalyzeBatchAsync_ZeroUsesSettingsDefault()
        {
            var counting = new ConcurrencyCountingBackend(new MockBackend()) { Delay = TimeSpan.FromMilliseconds(3) };
            using var a = MecariAnalyzer.CreateFromBytes(ApiTestHelpers.FakeModel, new MecariSettings { Backend = counting, DefaultMaxConcurrency = 2 });
            var results = await a.AnalyzeBatchAsync(Enumerable.Range(0, 12).Select(i => "a" + i), 0);
            Assert.That(results.Count, Is.EqualTo(12));
            Assert.That(counting.Peak, Is.LessThanOrEqualTo(2));
        }

        [Test]
        public async Task AnalyzeBatchAsync_Empty_ReturnsEmpty()
        {
            using var a = ApiTestHelpers.CreateMock();
            var r = await a.AnalyzeBatchAsync(Array.Empty<string>());
            Assert.That(r, Is.Empty);
        }

        [Test]
        public void AnalyzeBatchAsync_InvalidArguments()
        {
            using var a = ApiTestHelpers.CreateMock();
            Assert.ThrowsAsync<ArgumentException>(() => a.AnalyzeBatchAsync(new[] { "a", null!, "b" }));
            Assert.ThrowsAsync<ArgumentNullException>(() => a.AnalyzeBatchAsync(null!));
            Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => a.AnalyzeBatchAsync(new[] { "a" }, -1));
        }

        [Test]
        public void AnalyzeBatchAsync_Cancellation_StopsScheduling()
        {
            var mock = new MockBackend { AnalyzeDelay = TimeSpan.FromMilliseconds(20) };
            using var a = ApiTestHelpers.CreateMock(mock);
            const int total = 200;
            using var cts = new CancellationTokenSource();
            var progress = new SyncProgress<MecariBatchProgress>(p => { if (p.Completed >= 2) cts.Cancel(); });
            Assert.That(async () => await a.AnalyzeBatchAsync(Enumerable.Range(0, total).Select(i => "x" + i), 2, progress, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(mock.AnalyzeCallCount, Is.LessThan(total));
            // Nothing keeps running after the task completed.
            int after = mock.AnalyzeCallCount;
            Thread.Sleep(60);
            Assert.That(mock.AnalyzeCallCount, Is.EqualTo(after));
        }

        [Test]
        public void AnalyzeBatchAsync_ItemFailure_PropagatesOriginalException()
        {
            using var a = ApiTestHelpers.CreateMock();
            a.Dispose();
            Assert.ThrowsAsync<ObjectDisposedException>(() => a.AnalyzeBatchAsync(new[] { "a" }));
        }

        // ---- dispose / concurrency --------------------------------------------------------

        [Test]
        public void Dispose_IsIdempotent_AndLaterCallsThrow()
        {
            var mock = new MockBackend();
            var a = ApiTestHelpers.CreateMock(mock);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(1));
            a.Dispose();
            a.Dispose();
            Assert.That(a.IsDisposed, Is.True);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
            Assert.Throws<ObjectDisposedException>(() => a.Analyze("a"));
            Assert.Throws<ObjectDisposedException>(() => a.AnalyzeAsync("a"));
            Assert.ThrowsAsync<ObjectDisposedException>(() => a.AnalyzeBatchAsync(new[] { "a" }));
            Assert.That(a.ModelInfo, Is.Not.Null);
            StringAssert.Contains("disposed", a.ToString());
        }

        [Test]
        public async Task Dispose_DuringConcurrentAnalysis_IsSafe()
        {
            var mock = new MockBackend { AnalyzeDelay = TimeSpan.FromMilliseconds(5) };
            var a = ApiTestHelpers.CreateMock(mock);
            var tasks = Enumerable.Range(0, 64).Select(i => Task.Run(() => a.Analyze("並行" + i))).ToArray();
            await Task.Delay(15);
            a.Dispose();
            int ok = 0, disposed = 0;
            foreach (var t in tasks)
            {
                try { await t; ok++; }
                catch (ObjectDisposedException) { disposed++; }
            }
            Assert.That(ok + disposed, Is.EqualTo(tasks.Length));
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
            Assert.That(a.IsDisposed, Is.True);
        }

        [Test]
        public void ManyThreads_SameAnalyzer_IdenticalResults()
        {
            using var a = ApiTestHelpers.CreateMock();
            const string text = "東京都に行きます、ABC 123🎉";
            string expected = Signature(a.Analyze(text));
            var results = new string[32];
            Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = Signature(a.Analyze(text)));
            Assert.That(results, Is.All.EqualTo(expected));
        }

        private static string Signature(MecariAnalysisResult r)
            => string.Join("|", r.Tokens.Select(t => $"{t.Start}:{t.End}:{t.Pronunciation}")) + "#" +
               string.Join("|", r.AccentPhrases.Select(p => $"{p.Start}:{p.End}:{p.AccentType}:{p.Pronunciation}"));

        private static void InterlockedMax(ref int target, int value)
        {
            int cur;
            while (value > (cur = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, cur) != cur) { }
        }

        /// <summary>IProgress that invokes synchronously (Progress&lt;T&gt; posts to the thread pool).</summary>
        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> _a;
            public SyncProgress(Action<T> a) { _a = a; }
            public void Report(T value) => _a(value);
        }
    }
}
