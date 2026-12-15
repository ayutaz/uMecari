using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;
using UnityEngine.TestTools;

namespace UMecari.Tests
{
    /// <summary>
    /// Public API behaviour of <see cref="MecariAnalyzer"/> inside the Unity player loop,
    /// using the test-only MockBackend (no native library, no model download).
    /// Pure parsing logic is covered by tests/dotnet; these tests focus on the
    /// Unity-side usage pattern (coroutines polling tasks, main thread not blocked).
    /// </summary>
    public sealed class MockBackendApiTests
    {
        private const string SampleText = "今日はいい天気ですね。";

        private MecariAnalyzer _analyzer;

        /// <summary>
        /// Arbitrary model bytes. MockBackend accepts any non-empty bytes except those starting
        /// with "BAD" (its simulated corrupt model).
        /// </summary>
        internal static byte[] MockModelBytes => Encoding.ASCII.GetBytes("uMecari-mock-model");

        /// <summary>Analyzer on <c>new MockBackend()</c> (prons + pitch accent, fake kana).</summary>
        internal static MecariAnalyzer CreateMockAnalyzer()
        {
            return MecariAnalyzer.CreateFromBytes(MockModelBytes, new MecariSettings { Backend = new MockBackend() });
        }

        [SetUp]
        public void SetUp()
        {
            _analyzer = CreateMockAnalyzer();
        }

        [TearDown]
        public void TearDown()
        {
            _analyzer?.Dispose();
            _analyzer = null;
        }

        [Test]
        public void Backend_IsMock_AndNotRealInference()
        {
            Assert.That(_analyzer.Backend, Is.Not.Null);
            Assert.That(_analyzer.Backend.Name, Is.EqualTo("mock"));
            Assert.That(_analyzer.Backend.IsRealInference, Is.False);
            Assert.That(_analyzer.IsDisposed, Is.False);
            Assert.That(_analyzer.ModelInfo, Is.Not.Null);
        }

        [Test]
        public void Analyze_Sync_ReturnsConsistentResult()
        {
            MecariAnalysisResult result = _analyzer.Analyze(SampleText);
            AssertConsistent(result, SampleText);
        }

        [UnityTest]
        public IEnumerator AnalyzeAsync_CompletesFromCoroutine()
        {
            Task<MecariAnalysisResult> task = _analyzer.AnalyzeAsync(SampleText);
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            AssertConsistent(task.Result, SampleText);
        }

        [UnityTest]
        public IEnumerator AnalyzeAsync_MatchesSyncAnalyze()
        {
            MecariAnalysisResult sync = _analyzer.Analyze(SampleText);
            Task<MecariAnalysisResult> task = _analyzer.AnalyzeAsync(SampleText);
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            MecariAnalysisResult asyncResult = task.Result;
            Assert.That(asyncResult.Pronunciation, Is.EqualTo(sync.Pronunciation), "MockBackend must be deterministic.");
            Assert.That(asyncResult.Tokens.Count, Is.EqualTo(sync.Tokens.Count));
        }

        [UnityTest]
        public IEnumerator AnalyzeBatchAsync_PreservesOrder_AndReportsProgress()
        {
            var texts = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                texts.Add($"テスト{i}番目の文です。");
            }

            var progress = new CollectingProgress();
            Task<IReadOnlyList<MecariAnalysisResult>> task = _analyzer.AnalyzeBatchAsync(texts, maxConcurrency: 4, progress: progress);
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            IReadOnlyList<MecariAnalysisResult> results = task.Result;
            Assert.That(results.Count, Is.EqualTo(texts.Count));
            for (int i = 0; i < texts.Count; i++)
            {
                Assert.That(results[i].Text, Is.EqualTo(texts[i]), $"Result #{i} is out of order.");
            }

            MecariBatchProgress[] reports = progress.Snapshot();
            Assert.That(reports.Length, Is.GreaterThan(0), "No progress was reported.");
            int maxCompleted = 0;
            foreach (MecariBatchProgress p in reports)
            {
                Assert.That(p.Total, Is.EqualTo(texts.Count));
                Assert.That(p.Completed, Is.InRange(0, p.Total));
                maxCompleted = Math.Max(maxCompleted, p.Completed);
            }
            // Reports may arrive out of order from worker threads, so check the maximum.
            Assert.That(maxCompleted, Is.EqualTo(texts.Count), "Completed must reach Total at the end.");
        }

        [UnityTest]
        public IEnumerator AnalyzeBatchAsync_EmptyInput_ReturnsEmpty()
        {
            Task<IReadOnlyList<MecariAnalysisResult>> task = _analyzer.AnalyzeBatchAsync(Array.Empty<string>());
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            Assert.That(task.Result.Count, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator AnalyzeAsync_PreCancelledToken_Throws()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Task<MecariAnalysisResult> task = null;
            Exception syncException = null;
            try
            {
                task = _analyzer.AnalyzeAsync(SampleText, cts.Token);
            }
            catch (Exception e)
            {
                syncException = e;
            }

            if (task != null)
            {
                yield return TestModels.WaitForTask(task);
            }
            AssertCancelled(task, syncException);
        }

        [UnityTest]
        public IEnumerator AnalyzeBatchAsync_PreCancelledToken_Throws()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Task<IReadOnlyList<MecariAnalysisResult>> task = null;
            Exception syncException = null;
            try
            {
                task = _analyzer.AnalyzeBatchAsync(new[] { "一", "二", "三" }, cancellationToken: cts.Token);
            }
            catch (Exception e)
            {
                syncException = e;
            }

            if (task != null)
            {
                yield return TestModels.WaitForTask(task);
            }
            AssertCancelled(task, syncException);
        }

        [Test]
        public void Dispose_ThenAnalyze_ThrowsObjectDisposed()
        {
            _analyzer.Dispose();
            Assert.That(_analyzer.IsDisposed, Is.True);
            Assert.Throws<ObjectDisposedException>(() => _analyzer.Analyze(SampleText));
        }

        [Test]
        public void Dispose_Twice_DoesNotThrow()
        {
            _analyzer.Dispose();
            Assert.DoesNotThrow(() => _analyzer.Dispose());
        }

        [UnityTest]
        public IEnumerator Dispose_ThenAnalyzeAsync_ThrowsObjectDisposed()
        {
            _analyzer.Dispose();

            Task<MecariAnalysisResult> task = null;
            Exception error = null;
            try
            {
                task = _analyzer.AnalyzeAsync(SampleText);
            }
            catch (Exception e)
            {
                error = e;
            }

            if (task != null)
            {
                yield return TestModels.WaitForTask(task);
                error = TestModels.GetTaskException(task);
            }
            Assert.That(error, Is.InstanceOf<ObjectDisposedException>());
        }

        private static void AssertConsistent(MecariAnalysisResult result, string input)
        {
            Assert.That(result, Is.Not.Null);
            Assert.That(result.Text, Is.EqualTo(input));
            Assert.That(result.Tokens.Count, Is.GreaterThan(0), "Mock analysis of non-empty text should produce tokens.");
            foreach (MecariToken token in result.Tokens)
            {
                Assert.That(token.Start, Is.InRange(0, input.Length));
                Assert.That(token.End, Is.InRange(token.Start, input.Length));
                Assert.That(token.Surface, Is.EqualTo(input.Substring(token.Start, token.End - token.Start)));
            }
        }

        private static void AssertCancelled(Task task, Exception syncException)
        {
            if (task == null)
            {
                Assert.That(syncException, Is.InstanceOf<OperationCanceledException>());
                return;
            }
            Assert.That(task.IsCanceled || TestModels.GetTaskException(task) is OperationCanceledException, Is.True,
                $"Expected cancellation but task status was {task.Status} ({TestModels.GetTaskException(task)}).");
        }

        /// <summary>Synchronous, thread-safe IProgress (Progress&lt;T&gt; would post to the Unity sync context).</summary>
        private sealed class CollectingProgress : IProgress<MecariBatchProgress>
        {
            private readonly object _gate = new object();
            private readonly List<MecariBatchProgress> _reports = new List<MecariBatchProgress>();

            public void Report(MecariBatchProgress value)
            {
                lock (_gate) _reports.Add(value);
            }

            public MecariBatchProgress[] Snapshot()
            {
                lock (_gate) return _reports.ToArray();
            }
        }
    }
}
