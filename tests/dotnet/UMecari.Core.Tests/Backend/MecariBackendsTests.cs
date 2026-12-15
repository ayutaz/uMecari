#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Interop;

namespace UMecari.Tests.Backend
{
    [TestFixture]
    [NonParallelizable]
    public sealed class MecariBackendsTests
    {
        [SetUp]
        public void SetUp()
        {
            MecariBackends.Override = null;
            MecariBackends.Register(null);
        }

        [TearDown]
        public void TearDown()
        {
            MecariBackends.Override = null;
            MecariBackends.Register(null);
        }

        [Test]
        public void Default_OnDesktop_IsNative_NeverMock()
        {
            Assert.That(MecariBackends.IsNativeSupported, Is.True);
            var d = MecariBackends.Default;
            Assert.That(d, Is.SameAs(NativeBackend.Shared));
            Assert.That(d.IsRealInference, Is.True);
            Assert.That(d, Is.Not.InstanceOf<MockBackend>());
            Assert.That(MecariBackends.Native, Is.SameAs(NativeBackend.Shared));
        }

        [Test]
        public void Register_RejectsNonRealBackends()
        {
            Assert.Throws<ArgumentException>(() => MecariBackends.Register(new MockBackend()));
            Assert.That(MecariBackends.Registered, Is.Null);
            Assert.That(MecariBackends.Default, Is.Not.InstanceOf<MockBackend>());
        }

        [Test]
        public void Register_RealBackend_BecomesDefault_AndCanBeCleared()
        {
            var fake = new FakeRealBackend();
            MecariBackends.Register(fake);
            Assert.That(MecariBackends.Registered, Is.SameAs(fake));
            Assert.That(MecariBackends.Default, Is.SameAs(fake));
            MecariBackends.Register(null);
            Assert.That(MecariBackends.Default, Is.SameAs(NativeBackend.Shared));
        }

        [Test]
        public void Override_TakesPrecedence_AndAllowsMock()
        {
            var mock = new MockBackend();
            MecariBackends.Register(new FakeRealBackend());
            MecariBackends.Override = mock;
            Assert.That(MecariBackends.Default, Is.SameAs(mock));
            MecariBackends.Override = null;
            Assert.That(MecariBackends.Default, Is.InstanceOf<FakeRealBackend>());
        }

        [Test]
        public void Analyzer_WithoutBackendSetting_DoesNotUseMock()
        {
            // With no override the default is the native backend: creating an analyzer either
            // succeeds with real inference or fails with a native/model error -- never mock output.
            try
            {
                using var a = MecariAnalyzer.CreateFromBytes(new byte[] { 1, 2, 3 });
                Assert.That(a.Backend.IsRealInference, Is.True);
            }
            catch (MecariException)
            {
                Assert.Pass("native backend unavailable or rejected fake model (expected)");
            }
        }

        private sealed class FakeRealBackend : IMecariBackend
        {
            public string Name => "fake-real";
            public bool IsRealInference => true;
            public uint AbiVersion => 1;
            public string BuildInfoJson => "{}";
            public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes) => throw new NotSupportedException();
            public string Normalize(string text, bool forBraille) => text;
            public IReadOnlyList<string> SplitMoras(string pron) => Array.Empty<string>();
            public int CountMoras(string pron) => 0;
            public bool IsSpecialPron(string pron) => false;
        }
    }
}
