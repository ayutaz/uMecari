#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Interop;

namespace UMecari.Tests.Interop
{
    /// <summary>
    /// <see cref="NativeBackend.EnsureLoaded"/> caches only failures that cannot change within the
    /// process. A missing / unloadable library is retried, so installing the plugin and pressing
    /// Refresh (Native Status window) recovers without restarting. The library load is simulated
    /// with the internal probe constructor; no native library is needed.
    /// </summary>
    [TestFixture]
    public class ReviewNativeLoadRetryTests
    {
        private const string Info = "{\"abi_version\":1}";

        [TestCase(typeof(DllNotFoundException))]
        [TestCase(typeof(EntryPointNotFoundException))]
        [TestCase(typeof(BadImageFormatException))]
        public void TransientLoadFailure_IsRetried_AndRecovers(Type failure)
        {
            int calls = 0;
            bool installed = false;
            var b = new NativeBackend(() =>
            {
                calls++;
                if (!installed) throw (Exception)Activator.CreateInstance(failure, "simulated")!;
                return (1u, Info);
            });

            var e1 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            Assert.That(e1.InnerException, Is.InstanceOf(failure));
            Assert.That(b.TryEnsureLoaded(out var err), Is.False);
            Assert.That(err, Is.InstanceOf<MecariNativeException>());
            Assert.That(calls, Is.EqualTo(2), "a transient failure must not be cached");

            installed = true; // the plugin was installed
            Assert.That(b.TryEnsureLoaded(out err), Is.True, err?.Message);
            Assert.That(b.AbiVersion, Is.EqualTo(1u));
            Assert.That(b.BuildInfoJson, Is.EqualTo(Info));
            Assert.That(calls, Is.EqualTo(3));

            // Loaded: no further probes.
            b.EnsureLoaded();
            Assert.That(calls, Is.EqualTo(3));
        }

        [Test]
        public void AbiMismatch_IsCached()
        {
            int calls = 0;
            var b = new NativeBackend(() => { calls++; return (NativeMethods.ExpectedAbiVersion + 1, Info); });

            var e1 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            Assert.That(e1.Status, Is.EqualTo(MecariStatusCode.FailedPrecondition));
            StringAssert.Contains("ABI", e1.Message);
            var e2 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            Assert.That(e2.Message, Is.EqualTo(e1.Message));
            Assert.That(calls, Is.EqualTo(1), "an ABI mismatch of a loaded library cannot change in-process");
        }

        [Test]
        public void TypeInitializationFailure_IsCached()
        {
            int calls = 0;
            var b = new NativeBackend(() =>
            {
                calls++;
                throw new TypeInitializationException("UMecari.Interop.NativeMethods", new InvalidOperationException("simulated"));
            });

            var e1 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            Assert.That(e1.InnerException, Is.InstanceOf<TypeInitializationException>());
            Assert.Throws<MecariNativeException>(() => b.EnsureLoaded());
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void ConcurrentEnsureLoaded_AfterRecovery_ProbesOnce()
        {
            int calls = 0;
            bool installed = false;
            var b = new NativeBackend(() =>
            {
                Interlocked.Increment(ref calls);
                if (!Volatile.Read(ref installed)) throw new DllNotFoundException("simulated");
                Thread.Sleep(20);
                return (1u, Info);
            });
            Assert.That(b.TryEnsureLoaded(out _), Is.False);

            Volatile.Write(ref installed, true);
            var tasks = new Task<bool>[16];
            for (int i = 0; i < tasks.Length; i++)
                tasks[i] = Task.Run(() => b.TryEnsureLoaded(out _));
            Task.WaitAll(tasks);

            foreach (var t in tasks) Assert.That(t.Result, Is.True);
            Assert.That(calls, Is.EqualTo(2), "one failed probe, then exactly one successful load");
        }

        [Test]
        public void ProbeConstructor_RejectsNull()
        {
            Assert.Throws<ArgumentNullException>(() => new NativeBackend(null!));
        }
    }
}
