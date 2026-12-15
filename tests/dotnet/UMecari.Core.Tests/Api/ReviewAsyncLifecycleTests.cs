#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;

namespace UMecari.Tests.Api
{
    /// <summary>
    /// Review findings: Core async APIs on WebGL (no threads) must complete inline
    /// (MecariTaskRunner), and MecariRuntime.ShutdownAll must not miss an analyzer that is still
    /// being created (shutdown generation).
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public sealed class ReviewAsyncLifecycleTests
    {
        private string _tmp = "";

        [SetUp]
        public void SetUp()
        {
            _tmp = Path.Combine(Path.GetTempPath(), "umecari-review-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tmp);
        }

        [TearDown]
        public void TearDown()
        {
            MecariTaskRunner.ForceInline = false;
            try { Directory.Delete(_tmp, true); } catch (IOException) { }
        }

        private string WriteModelFile(string name = "mecari_prons_pitch.bin.xz")
        {
            string path = Path.Combine(_tmp, name);
            File.WriteAllBytes(path, ApiTestHelpers.FakeModel);
            return path;
        }

        // ---- MecariTaskRunner: inline (WebGL) path ------------------------------------------

        [Test]
        public void RunInline_Result_IsCompletedOnCallingThread()
        {
            int caller = Environment.CurrentManagedThreadId;
            int ran = -1;
            var t = MecariTaskRunner.RunInline(() =>
            {
                ran = Environment.CurrentManagedThreadId;
                return 42;
            }, CancellationToken.None);
            Assert.That(t.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(t.Result, Is.EqualTo(42));
            Assert.That(ran, Is.EqualTo(caller));
        }

        [Test]
        public void RunInline_Exception_IsCarriedByFaultedTask()
        {
            var boom = new InvalidOperationException("boom");
            Task<int> t = null!;
            Assert.DoesNotThrow(() => t = MecariTaskRunner.RunInline<int>(() => throw boom, CancellationToken.None));
            Assert.That(t.Status, Is.EqualTo(TaskStatus.Faulted));
            Assert.That(t.Exception!.InnerException, Is.SameAs(boom));
        }

        [Test]
        public void RunInline_AlreadyCancelled_DoesNotRunAndIsCancelled()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            bool ran = false;
            var t = MecariTaskRunner.RunInline(() => { ran = true; return 1; }, cts.Token);
            Assert.That(ran, Is.False);
            Assert.That(t.Status, Is.EqualTo(TaskStatus.Canceled));
        }

        [Test]
        public void RunInline_CancelledDuringWork_IsCancelled_ForeignOceFaults()
        {
            using var cts = new CancellationTokenSource();
            var own = MecariTaskRunner.RunInline<int>(() =>
            {
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
                return 0;
            }, cts.Token);
            Assert.That(own.Status, Is.EqualTo(TaskStatus.Canceled));

            // Same as Task.Run: an OperationCanceledException for another token faults the task.
            var foreign = MecariTaskRunner.RunInline<int>(() => throw new OperationCanceledException(), CancellationToken.None);
            Assert.That(foreign.Status, Is.EqualTo(TaskStatus.Faulted));
            Assert.That(foreign.Exception!.InnerException, Is.InstanceOf<OperationCanceledException>());
        }

        [Test]
        public void RunInline_MatchesTaskRun_ForCancellationStates()
        {
            // The inline path must produce the same final states as Task.Run.
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var viaTaskRun = Task.Run(() => 1, cts.Token);
            try { viaTaskRun.Wait(); } catch (AggregateException) { }
            Assert.That(MecariTaskRunner.RunInline(() => 1, cts.Token).Status, Is.EqualTo(viaTaskRun.Status));

            using var cts2 = new CancellationTokenSource();
            var viaTaskRun2 = Task.Run<int>(() => { cts2.Cancel(); cts2.Token.ThrowIfCancellationRequested(); return 0; }, cts2.Token);
            try { viaTaskRun2.Wait(); } catch (AggregateException) { }
            using var cts3 = new CancellationTokenSource();
            var inline2 = MecariTaskRunner.RunInline<int>(() => { cts3.Cancel(); cts3.Token.ThrowIfCancellationRequested(); return 0; }, cts3.Token);
            Assert.That(inline2.Status, Is.EqualTo(viaTaskRun2.Status));
        }

        [Test]
        public void ForceInline_RunAndRunAsync_CompleteSynchronously()
        {
            MecariTaskRunner.ForceInline = true;
            Assert.That(MecariTaskRunner.RunsInline, Is.True);
            int caller = Environment.CurrentManagedThreadId;
            int ran = -1;
            var t = MecariTaskRunner.Run(() => { ran = Environment.CurrentManagedThreadId; }, CancellationToken.None);
            Assert.That(t.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(ran, Is.EqualTo(caller));

            var a = MecariTaskRunner.RunAsync(() => Task.FromResult("x"), CancellationToken.None);
            Assert.That(a.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(a.Result, Is.EqualTo("x"));

            var f = MecariTaskRunner.RunAsync<string>(() => throw new InvalidOperationException(), CancellationToken.None);
            Assert.That(f.Status, Is.EqualTo(TaskStatus.Faulted));
        }

        [Test]
        public void DefaultPlatform_IsNotInline()
        {
            // Plain .NET is not a WebGL player: the thread pool is used.
            Assert.That(MecariTaskRunner.RunsInline, Is.False);
            var t = MecariTaskRunner.Run(() => Thread.CurrentThread.IsThreadPoolThread, CancellationToken.None);
            Assert.That(t.GetAwaiter().GetResult(), Is.True);
        }

        // ---- async APIs on the inline path ----------------------------------------------------

        [Test]
        public void Inline_AnalyzeAsync_IsCompletedWhenReturned()
        {
            MecariTaskRunner.ForceInline = true;
            using var a = ApiTestHelpers.CreateMock();
            var t = a.AnalyzeAsync("東京は晴れ");
            Assert.That(t.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(t.Result.Text, Is.EqualTo("東京は晴れ"));

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.That(a.AnalyzeAsync("x", cts.Token).Status, Is.EqualTo(TaskStatus.Canceled));
        }

        [Test]
        public void Inline_AnalyzeBatchAsync_CompletesWithOrderedResultsAndProgress()
        {
            MecariTaskRunner.ForceInline = true;
            using var a = ApiTestHelpers.CreateMock();
            var texts = new[] { "一", "二つ", "三つ目", "四" };
            var reports = new List<int>();
            var progress = new SyncProgress<MecariBatchProgress>(p => reports.Add(p.Completed));
            var t = a.AnalyzeBatchAsync(texts, 4, progress);
            Assert.That(t.IsCompleted, Is.True, "inline batch must complete without a thread pool");
            var results = t.GetAwaiter().GetResult();
            for (int i = 0; i < texts.Length; i++) Assert.That(results[i].Text, Is.EqualTo(texts[i]));
            Assert.That(reports, Is.EqualTo(new[] { 1, 2, 3, 4 }));
        }

        [Test]
        public void Inline_AnalyzeBatchAsync_HonoursCancellationBetweenItems()
        {
            MecariTaskRunner.ForceInline = true;
            var mock = new MockBackend();
            using var a = ApiTestHelpers.CreateMock(mock);
            using var cts = new CancellationTokenSource();
            var progress = new SyncProgress<MecariBatchProgress>(p =>
            {
                if (p.Completed == 2) cts.Cancel();
            });
            int before = mock.AnalyzeCallCount;
            var t = a.AnalyzeBatchAsync(new[] { "a", "b", "c", "d", "e" }, 1, progress, cts.Token);
            Assert.That(t.IsCompleted, Is.True);
            Assert.That(t.IsCanceled, Is.True);
            Assert.That(mock.AnalyzeCallCount - before, Is.EqualTo(2), "no item may start after cancellation");
        }

        [Test]
        public void Inline_AnalyzeBatchAsync_ItemFailureFaultsAndStopsScheduling()
        {
            MecariTaskRunner.ForceInline = true;
            // MockBackend accepts every text, so make item 2 fail by disposing the analyzer after item 1.
            var b = ApiTestHelpers.CreateMock();
            var progress = new SyncProgress<MecariBatchProgress>(p => { if (p.Completed == 1) b.Dispose(); });
            var tb = b.AnalyzeBatchAsync(new[] { "x", "y", "z" }, 1, progress);
            Assert.That(tb.IsCompleted, Is.True);
            Assert.That(tb.IsFaulted, Is.True);
            Assert.That(tb.Exception!.InnerException, Is.InstanceOf<ObjectDisposedException>());
        }

        [Test]
        public void Inline_CreateFromFileAsync_IsCompletedWhenReturned()
        {
            MecariTaskRunner.ForceInline = true;
            string path = WriteModelFile();
            var t = MecariAnalyzer.CreateFromFileAsync(path, new MecariSettings { Backend = new MockBackend() });
            Assert.That(t.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            using var a = t.Result;
            Assert.That(a.ModelInfo.Name, Is.EqualTo("prons_pitch"));

            var missing = MecariAnalyzer.CreateFromFileAsync(Path.Combine(_tmp, "nope.bin"), new MecariSettings { Backend = new MockBackend() });
            Assert.That(missing.Status, Is.EqualTo(TaskStatus.Faulted));
            Assert.That(missing.Exception!.InnerException, Is.InstanceOf<MecariModelException>());
        }

        [Test]
        public void Inline_LoadBytesAsync_IsCompletedAndCarriesErrors()
        {
            MecariTaskRunner.ForceInline = true;
            string path = WriteModelFile("model.bin");
            var ok = MecariModelSource.LoadBytesAsync(path);
            Assert.That(ok.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(ok.Result, Is.EqualTo(ApiTestHelpers.FakeModel));

            var missing = MecariModelSource.LoadBytesAsync(Path.Combine(_tmp, "missing.bin"));
            Assert.That(missing.Status, Is.EqualTo(TaskStatus.Faulted));
            var ex = (MecariModelException)missing.Exception!.InnerException!;
            Assert.That(ex.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.That(MecariModelSource.LoadBytesAsync(path, null, cts.Token).Status, Is.EqualTo(TaskStatus.Canceled));
        }

        [Test]
        public async Task Threaded_LoadBytesAsync_StillWorks()
        {
            string path = WriteModelFile("model.bin");
            Assert.That(await MecariModelSource.LoadBytesAsync(path), Is.EqualTo(ApiTestHelpers.FakeModel));
        }

        // ---- shutdown generation ---------------------------------------------------------------

        [Test]
        public void ShutdownDuringCreateEngine_DisposesAnalyzerAndThrows()
        {
            var mock = new MockBackend();
            var hook = new HookBackend(mock) { OnCreateEngine = MecariRuntime.ShutdownAll };
            int live = MecariRuntime.LiveAnalyzerCount;
            Assert.Throws<OperationCanceledException>(() => MecariAnalyzer.CreateFromBytes(ApiTestHelpers.FakeModel, new MecariSettings { Backend = hook }));
            Assert.That(hook.CreatedEngines, Is.EqualTo(1));
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0), "the engine created across the shutdown must be released immediately");
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.LessThanOrEqualTo(live));
        }

        [Test]
        public void ShutdownWhileWorkerCreates_AnalyzerIsDisposed_CreateFromFileAsyncThrows()
        {
            var mock = new MockBackend();
            using var entered = new ManualResetEventSlim(false);
            using var release = new ManualResetEventSlim(false);
            var hook = new HookBackend(mock)
            {
                OnCreateEngine = () =>
                {
                    entered.Set();
                    Assert.That(release.Wait(TimeSpan.FromSeconds(30)), Is.True);
                },
            };
            string path = WriteModelFile();
            var task = MecariAnalyzer.CreateFromFileAsync(path, new MecariSettings { Backend = hook });
            Assert.That(entered.Wait(TimeSpan.FromSeconds(30)), Is.True, "worker did not start");

            // Play mode exits while the model is still loading on the worker.
            MecariRuntime.ShutdownAll();
            release.Set();

            var ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await task);
            Assert.That(ex!.Message, Does.Contain("ShutdownAll"));
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(0));
        }

        [Test]
        public void ShutdownBeforeCreation_DoesNotAffectLaterCreations()
        {
            MecariRuntime.ShutdownAll();
            var mock = new MockBackend();
            using var a = ApiTestHelpers.CreateMock(mock);
            Assert.That(a.IsDisposed, Is.False);
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(1));
            MecariRuntime.ShutdownAll();
            Assert.That(a.IsDisposed, Is.True);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
        }

        [Test]
        public void TryRegister_RejectsStaleGeneration()
        {
            long g = MecariRuntime.ShutdownGeneration;
            MecariRuntime.ShutdownAll();
            Assert.That(MecariRuntime.ShutdownGeneration, Is.EqualTo(g + 1));
            Assert.Throws<OperationCanceledException>(() => MecariRuntime.ThrowIfShutdownSince(g));
            Assert.DoesNotThrow(() => MecariRuntime.ThrowIfShutdownSince(g + 1));
        }

        [Test]
        public void ShutdownRacingManyCreations_LeavesNoLiveEngines()
        {
            // Stress: creations on workers race repeated ShutdownAll calls. Afterwards every
            // engine is either owned by a registered analyzer or released.
            var mock = new MockBackend();
            var settings = new MecariSettings { Backend = mock };
            var created = new System.Collections.Concurrent.ConcurrentBag<MecariAnalyzer>();
            var tasks = new List<Task>();
            for (int i = 0; i < 200; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    try { created.Add(MecariAnalyzer.CreateFromBytes(ApiTestHelpers.FakeModel, settings)); }
                    catch (OperationCanceledException) { }
                }));
                if (i % 10 == 0) MecariRuntime.ShutdownAll();
            }
            Task.WaitAll(tasks.ToArray());
            MecariRuntime.ShutdownAll();
            foreach (var a in created) Assert.That(a.IsDisposed, Is.True);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
        }

        // ---- helpers --------------------------------------------------------------------------

        /// <summary>IProgress that reports synchronously (Progress&lt;T&gt; posts to the thread pool).</summary>
        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> _a;
            public SyncProgress(Action<T> a) { _a = a; }
            public void Report(T value) => _a(value);
        }

        /// <summary>MockBackend wrapper that runs a hook inside CreateEngine (after the engine exists).</summary>
        private sealed class HookBackend : IMecariBackend
        {
            private readonly MockBackend _inner;
            private int _created;
            public HookBackend(MockBackend inner) { _inner = inner; }
            public Action? OnCreateEngine { get; set; }
            public int CreatedEngines => Volatile.Read(ref _created);
            public string Name => "hook-mock";
            public bool IsRealInference => false;
            public uint AbiVersion => 1;
            public string BuildInfoJson => _inner.BuildInfoJson;
            public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
            {
                var e = _inner.CreateEngine(modelBytes, maxDecompressedBytes);
                Interlocked.Increment(ref _created);
                OnCreateEngine?.Invoke();
                return e;
            }
            public string Normalize(string text, bool forBraille) => _inner.Normalize(text, forBraille);
            public IReadOnlyList<string> SplitMoras(string pron) => _inner.SplitMoras(pron);
            public int CountMoras(string pron) => _inner.CountMoras(pron);
            public bool IsSpecialPron(string pron) => _inner.IsSpecialPron(pron);
        }
    }
}
