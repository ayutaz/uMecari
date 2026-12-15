#nullable enable
using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UMecari.Interop;

namespace UMecari.Tests.Interop
{
    /// <summary>Interop helpers that do not need the native library.</summary>
    [TestFixture]
    public class NativeHelpersTests
    {
        [Test]
        public void Utf8Buffer_EmptyString_HasValidNonEmptySpan()
        {
            using (var u = new NativeBackend.Utf8Buffer(string.Empty))
            {
                Assert.That(u.Length, Is.EqualTo(0));
                Assert.That(u.PinnableSpan.Length, Is.EqualTo(1));
                Assert.That(u.PinnableSpan[0], Is.EqualTo((byte)0));
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        Assert.That((IntPtr)p, Is.Not.EqualTo(IntPtr.Zero));
                    }
                }
            }
        }

        [Test]
        public void Utf8Buffer_EmptySpan_HasValidNonEmptySpan()
        {
            using (var u = new NativeBackend.Utf8Buffer(ReadOnlySpan<byte>.Empty))
            {
                Assert.That(u.Length, Is.EqualTo(0));
                Assert.That(u.PinnableSpan.Length, Is.EqualTo(1));
            }
        }

        [Test]
        public void Utf8Buffer_EncodesUtf8_WithTrailingNul()
        {
            using (var u = new NativeBackend.Utf8Buffer("aあ😀"))
            {
                Assert.That(u.Length, Is.EqualTo(1 + 3 + 4));
                var s = u.PinnableSpan;
                Assert.That(s.Length, Is.EqualTo(u.Length + 1));
                Assert.That(s[0], Is.EqualTo((byte)'a'));
                Assert.That(s.Slice(1, 3).ToArray(), Is.EqualTo(new byte[] { 0xE3, 0x81, 0x82 }));
                Assert.That(s.Slice(4, 4).ToArray(), Is.EqualTo(new byte[] { 0xF0, 0x9F, 0x98, 0x80 }));
                Assert.That(s[u.Length], Is.EqualTo((byte)0));
            }
        }

        [Test]
        public void Utf8Buffer_LoneSurrogate_BecomesReplacementCharacter()
        {
            using (var u = new NativeBackend.Utf8Buffer("a\uD800b"))
            {
                Assert.That(u.PinnableSpan.Slice(0, u.Length).ToArray(),
                    Is.EqualTo(new byte[] { (byte)'a', 0xEF, 0xBF, 0xBD, (byte)'b' }));
            }
        }

        [Test]
        public void Utf8Buffer_EmbeddedNul_IsKept()
        {
            using (var u = new NativeBackend.Utf8Buffer("a\0b"))
            {
                Assert.That(u.Length, Is.EqualTo(3));
                Assert.That(u.PinnableSpan.Slice(0, 3).ToArray(), Is.EqualTo(new byte[] { (byte)'a', 0, (byte)'b' }));
            }
        }

        [Test]
        public void Utf8Buffer_RawBytes_AreCopiedVerbatim()
        {
            var invalid = new byte[] { 0xFF, 0xFE, 0x00, 0x41 };
            using (var u = new NativeBackend.Utf8Buffer(invalid))
            {
                Assert.That(u.Length, Is.EqualTo(4));
                Assert.That(u.PinnableSpan.Slice(0, 4).ToArray(), Is.EqualTo(invalid));
            }
        }

        [Test]
        public void Utf8Buffer_DoubleDispose_IsSafe()
        {
            var u = new NativeBackend.Utf8Buffer("x");
            u.Dispose();
            u.Dispose();
            Assert.Pass();
        }

        [Test]
        public void PtrToUtf8Z_ReadsManagedBuffer()
        {
            Assert.That(NativeBackend.PtrToUtf8Z(IntPtr.Zero), Is.Null);
            byte[] bytes = { 0xE6, 0x9D, 0xB1, (byte)'x', 0 };
            var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                Assert.That(NativeBackend.PtrToUtf8Z(h.AddrOfPinnedObject()), Is.EqualTo("東x"));
            }
            finally { h.Free(); }
        }

        [Test]
        public void TakeError_Null_ReturnsNull()
        {
            // A non-null pointer would be passed to mecari_free, which needs the library.
            Assert.That(NativeBackend.TakeError(IntPtr.Zero), Is.Null);
        }

        [Test]
        public void NativeBackend_Identity()
        {
            var b = new NativeBackend();
            Assert.That(b.Name, Is.EqualTo("native"));
            Assert.That(b.IsRealInference, Is.True);
            Assert.That(NativeMethods.LibraryName, Is.EqualTo("mecari_capi"));
            Assert.That(NativeMethods.ExpectedAbiVersion, Is.EqualTo(1u));
        }

        [Test]
        public void NativeBackend_NullArguments_Throw()
        {
            var b = new NativeBackend();
            Assert.Throws<ArgumentNullException>(() => b.Normalize(null!, false));
            Assert.Throws<ArgumentNullException>(() => b.SplitMoras(null!));
            Assert.Throws<ArgumentNullException>(() => b.CountMoras(null!));
            Assert.Throws<ArgumentNullException>(() => b.IsSpecialPron(null!));
        }

        private static bool LibraryResolvable()
        {
            // Resolvable by the default OS search (e.g. installed system-wide)?
            if (NativeLibrary.TryLoad(NativeMethods.LibraryName, typeof(NativeBackend).Assembly, null, out var h))
            {
                NativeLibrary.Free(h);
                return true;
            }
            return false;
        }

        [Test]
        public void NativeBackend_MissingLibrary_ThrowsMecariNativeExceptionWithHelp()
        {
            if (!string.IsNullOrEmpty(NativeTestEnv.LibPath))
                Assert.Ignore("UMECARI_NATIVE_LIB is set; the missing-library path cannot be exercised.");
            if (LibraryResolvable())
                Assert.Ignore("mecari_capi is resolvable from the default search path.");

            var b = new NativeBackend();
            var e1 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            StringAssert.Contains("mecari_capi", e1.Message);
            StringAssert.Contains("UMECARI_NATIVE_LIB", e1.Message);
            StringAssert.Contains("Plugins", e1.Message);
            Assert.That(e1.InnerException, Is.InstanceOf<DllNotFoundException>());

            // Cached: the second call fails the same way without retrying the load.
            var e2 = Assert.Throws<MecariNativeException>(() => b.EnsureLoaded())!;
            Assert.That(e2.Message, Is.EqualTo(e1.Message));

            // Every member surfaces MecariNativeException, never DllNotFoundException.
            Assert.Throws<MecariNativeException>(() => _ = b.AbiVersion);
            Assert.Throws<MecariNativeException>(() => _ = b.BuildInfoJson);
            Assert.Throws<MecariNativeException>(() => b.CreateEngine(new byte[] { 1, 2, 3 }, 0));
            Assert.Throws<MecariNativeException>(() => b.Normalize("x", false));
            Assert.Throws<MecariNativeException>(() => b.SplitMoras("か"));
            Assert.That(b.TryEnsureLoaded(out var err), Is.False);
            Assert.That(err, Is.InstanceOf<MecariNativeException>());
        }
    }
}
