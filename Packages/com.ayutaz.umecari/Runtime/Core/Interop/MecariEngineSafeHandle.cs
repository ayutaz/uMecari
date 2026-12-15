#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UMecari.Interop
{
    /// <summary>
    /// Owns a native <c>MecariEngine*</c>. <see cref="ReleaseHandle"/> calls
    /// <c>mecari_engine_destroy</c>; it runs on Dispose or, if the owner was never disposed,
    /// from the finalizer thread.
    /// </summary>
    /// <remarks>
    /// The SafeHandle reference count is what makes Dispose safe against in-flight calls: every
    /// native call is bracketed by <c>DangerousAddRef</c>/<c>DangerousRelease</c>, so
    /// <c>mecari_engine_destroy</c> is deferred until the last in-flight call returns, and
    /// <c>DangerousAddRef</c> after Dispose throws <see cref="ObjectDisposedException"/>.
    /// </remarks>
    [Preserve]
    internal sealed class MecariEngineSafeHandle : SafeHandle
    {
        [Preserve]
        public MecariEngineSafeHandle() : base(IntPtr.Zero, ownsHandle: true) { }

        private static int s_live;

        internal MecariEngineSafeHandle(IntPtr engine) : base(IntPtr.Zero, ownsHandle: true)
        {
            SetHandle(engine);
            if (engine != IntPtr.Zero) System.Threading.Interlocked.Increment(ref s_live);
        }

        /// <summary>Number of native engines created by this process and not yet destroyed (diagnostics/tests).</summary>
        internal static int LiveCount => System.Threading.Volatile.Read(ref s_live);

        public override bool IsInvalid => handle == IntPtr.Zero;

        protected override bool ReleaseHandle()
        {
            NativeMethods.mecari_engine_destroy(handle);
            System.Threading.Interlocked.Decrement(ref s_live);
            return true;
        }
    }
}
