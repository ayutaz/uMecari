using System.Collections.Generic;
using NUnit.Framework;

namespace UMecari.Tests
{
    /// <summary>
    /// Bookkeeping of live analyzers by <see cref="MecariRuntime"/>. The Unity layer relies on
    /// it to release native engines on domain reload / application quit.
    /// </summary>
    public sealed class LifecycleTests
    {
        private readonly List<MecariAnalyzer> _created = new List<MecariAnalyzer>();

        [TearDown]
        public void TearDown()
        {
            foreach (MecariAnalyzer a in _created) a.Dispose();
            _created.Clear();
        }

        private MecariAnalyzer Create()
        {
            MecariAnalyzer analyzer = MockBackendApiTests.CreateMockAnalyzer();
            _created.Add(analyzer);
            return analyzer;
        }

        [Test]
        public void RepeatedCreateDispose_ReturnsLiveCountToBaseline()
        {
            int baseline = MecariRuntime.LiveAnalyzerCount;

            for (int i = 0; i < 50; i++)
            {
                MecariAnalyzer analyzer = MockBackendApiTests.CreateMockAnalyzer();
                Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(baseline + 1), $"Iteration {i}: analyzer not registered.");
                analyzer.Dispose();
                Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(baseline), $"Iteration {i}: analyzer not unregistered.");
            }

            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(baseline));
        }

        [Test]
        public void DoubleDispose_DoesNotUnregisterTwice()
        {
            int baseline = MecariRuntime.LiveAnalyzerCount;
            MecariAnalyzer a = Create();
            MecariAnalyzer b = Create();
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(baseline + 2));

            a.Dispose();
            a.Dispose();

            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(baseline + 1));
            Assert.That(b.IsDisposed, Is.False);
        }

        [Test]
        public void ShutdownAll_DisposesEveryLiveAnalyzer()
        {
            var analyzers = new[] { Create(), Create(), Create() };
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.GreaterThanOrEqualTo(analyzers.Length));

            MecariRuntime.ShutdownAll();

            foreach (MecariAnalyzer a in analyzers)
            {
                Assert.That(a.IsDisposed, Is.True);
            }
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(0));
        }

        [Test]
        public void ShutdownAll_RuntimeRemainsUsable()
        {
            // With "Enter Play Mode Options" (no domain reload) the runtime must keep working
            // after ShutdownAll was called on play mode exit.
            MecariRuntime.ShutdownAll();
            MecariRuntime.ShutdownAll(); // idempotent

            MecariAnalyzer analyzer = Create();
            Assert.That(analyzer.IsDisposed, Is.False);
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(1));
            Assert.That(analyzer.Analyze("テスト").Text, Is.EqualTo("テスト"));
        }
    }
}
