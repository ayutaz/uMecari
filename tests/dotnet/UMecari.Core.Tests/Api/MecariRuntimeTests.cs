#nullable enable
using NUnit.Framework;
using UMecari.Backend;

namespace UMecari.Tests.Api
{
    [TestFixture]
    [NonParallelizable]
    public sealed class MecariRuntimeTests
    {
        [Test]
        public void LiveAnalyzerCount_TracksCreateAndDispose()
        {
            int before = MecariRuntime.LiveAnalyzerCount;
            var a = ApiTestHelpers.CreateMock();
            var b = ApiTestHelpers.CreateMock();
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(before + 2));
            a.Dispose();
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(before + 1));
            b.Dispose();
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(before));
        }

        [Test]
        public void ShutdownAll_DisposesEveryLiveAnalyzer()
        {
            var mock = new MockBackend();
            var a = ApiTestHelpers.CreateMock(mock);
            var b = ApiTestHelpers.CreateMock(mock);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(2));
            MecariRuntime.ShutdownAll();
            Assert.That(a.IsDisposed, Is.True);
            Assert.That(b.IsDisposed, Is.True);
            Assert.That(mock.LiveEngineCount, Is.EqualTo(0));
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(0));
            // Disposing again after shutdown is harmless.
            a.Dispose();
            MecariRuntime.ShutdownAll();
        }
    }
}
