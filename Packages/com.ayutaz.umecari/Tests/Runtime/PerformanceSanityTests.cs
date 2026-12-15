using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace UMecari.Tests
{
    /// <summary>
    /// Informational performance checks. Numbers are logged, not asserted, except for
    /// gross bugs (e.g. AnalyzeAsync doing the work on the calling thread).
    /// </summary>
    public sealed class PerformanceSanityTests
    {
        private const string SampleText = "今日はいい天気ですね。";

        [UnityTest]
        public IEnumerator GcAllocation_RepeatedAnalyze_IsLogged()
        {
            const int iterations = 100;
            using MecariAnalyzer analyzer = MockBackendApiTests.CreateMockAnalyzer();
            analyzer.Analyze(SampleText); // warm-up (JIT, caches)
            yield return null;

            // Same technique as UTF's Is.Not.AllocatingGCMemory(): count GC.Alloc samples on this thread.
            Recorder recorder = Recorder.Get("GC.Alloc");
            recorder.enabled = false;
#if !UNITY_WEBGL
            recorder.FilterToCurrentThread();
#endif
            long memoryBefore = GC.GetTotalMemory(false);
            var sw = Stopwatch.StartNew();
            recorder.enabled = true;
            int tokenCount = 0;
            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    tokenCount += analyzer.Analyze(SampleText).Tokens.Count;
                }
            }
            finally
            {
                recorder.enabled = false;
#if !UNITY_WEBGL
                recorder.CollectFromAllThreads();
#endif
            }
            sw.Stop();
            long memoryAfter = GC.GetTotalMemory(false);

            string allocSamples = recorder.isValid ? recorder.sampleBlockCount.ToString() : "n/a (recorder unavailable in this build)";
            Debug.Log($"[uMecari] {iterations} x Analyze (mock): {sw.Elapsed.TotalMilliseconds:F1} ms total, " +
                      $"{sw.Elapsed.TotalMilliseconds / iterations:F3} ms/call, GC.Alloc samples = {allocSamples}, " +
                      $"approx. managed heap delta = {(memoryAfter - memoryBefore) / 1024.0:F1} KiB (may be negative after a GC).");

            Assert.That(tokenCount, Is.GreaterThan(0));
        }

        [UnityTest]
        [UnityPlatform(exclude = new[] { RuntimePlatform.WebGLPlayer })] // no threads on WebGL
        public IEnumerator AnalyzeAsync_ReturnsWithoutBlockingMainThread()
        {
            const int backendDelayMs = 300;
            const double maxReturnMs = 50;

            using MecariAnalyzer analyzer = MecariAnalyzer.CreateFromBytes(
                MockBackendApiTests.MockModelBytes,
                new MecariSettings { Backend = new SlowBackend(new MockBackend(), backendDelayMs) });

            // Warm-up so JIT / thread-pool start-up is not measured.
            Task<MecariAnalysisResult> warmUp = analyzer.AnalyzeAsync(SampleText);
            yield return TestModels.WaitForTask(warmUp);
            Assert.That(warmUp.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Warm-up failed: {TestModels.GetTaskException(warmUp)}");

            int mainThreadId = Thread.CurrentThread.ManagedThreadId;
            var sw = Stopwatch.StartNew();
            Task<MecariAnalysisResult> task = analyzer.AnalyzeAsync(SampleText);
            double returnMs = sw.Elapsed.TotalMilliseconds;

            yield return TestModels.WaitForTask(task);
            double completeMs = sw.Elapsed.TotalMilliseconds;

            Debug.Log($"[uMecari] AnalyzeAsync returned after {returnMs:F2} ms, completed after {completeMs:F1} ms " +
                      $"(backend delay {backendDelayMs} ms).");

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            Assert.That(returnMs, Is.LessThan(maxReturnMs),
                "AnalyzeAsync blocked the calling (main) thread: the analysis must run off the main thread.");
            Assert.That(SlowBackend.LastAnalyzeThreadId, Is.Not.EqualTo(mainThreadId),
                "The engine was called on the main thread.");
        }

        /// <summary>IMecariBackend decorator that delays every analysis call.</summary>
        private sealed class SlowBackend : IMecariBackend
        {
            private static int s_LastAnalyzeThreadId;

            private readonly IMecariBackend _inner;
            private readonly int _delayMs;

            public SlowBackend(IMecariBackend inner, int delayMs)
            {
                _inner = inner;
                _delayMs = delayMs;
            }

            public static int LastAnalyzeThreadId => Volatile.Read(ref s_LastAnalyzeThreadId);

            public string Name => _inner.Name;
            public bool IsRealInference => _inner.IsRealInference;
            public uint AbiVersion => _inner.AbiVersion;
            public string BuildInfoJson => _inner.BuildInfoJson;

            public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
                => new SlowEngine(_inner.CreateEngine(modelBytes, maxDecompressedBytes), _delayMs);

            public string Normalize(string text, bool forBraille) => _inner.Normalize(text, forBraille);
            public IReadOnlyList<string> SplitMoras(string pron) => _inner.SplitMoras(pron);
            public int CountMoras(string pron) => _inner.CountMoras(pron);
            public bool IsSpecialPron(string pron) => _inner.IsSpecialPron(pron);

            private sealed class SlowEngine : IMecariEngineHandle
            {
                private readonly IMecariEngineHandle _inner;
                private readonly int _delayMs;

                public SlowEngine(IMecariEngineHandle inner, int delayMs)
                {
                    _inner = inner;
                    _delayMs = delayMs;
                }

                public bool IsDisposed => _inner.IsDisposed;
                public string InfoJson => _inner.InfoJson;

                public string AnalyzeJson(string text)
                {
                    Delay();
                    return _inner.AnalyzeJson(text);
                }

                public string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text)
                {
                    Delay();
                    return _inner.AnalyzeJsonUtf8(utf8Text);
                }

                public void Dispose() => _inner.Dispose();

                private void Delay()
                {
                    Volatile.Write(ref s_LastAnalyzeThreadId, Thread.CurrentThread.ManagedThreadId);
                    Thread.Sleep(_delayMs);
                }
            }
        }
    }
}
