#nullable enable
using System;
using System.Threading;
using UMecari.Interop;

namespace UMecari.Backend
{
    /// <summary>
    /// Backend selection. <see cref="Default"/> resolves, in order:
    /// <list type="number">
    /// <item><see cref="Override"/> (explicit, e.g. tests; may be a <see cref="MockBackend"/>),</item>
    /// <item>a platform backend registered with <see cref="Register"/> (e.g. the WebGL backend
    /// registered by the Unity layer; must be real inference),</item>
    /// <item>the native backend (<see cref="NativeBackend.Shared"/>) on desktop and mobile.</item>
    /// </list>
    /// On WebGL there is no native backend: without a registered backend <see cref="Default"/>
    /// throws <see cref="MecariNativeException"/>. A mock is never selected implicitly.
    /// </summary>
    public static class MecariBackends
    {
        private static IMecariBackend? s_registered;
        private static IMecariBackend? s_override;

        /// <summary>True when this build target has a native (P/Invoke) backend.</summary>
        public static bool IsNativeSupported
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return false;
#else
                return true;
#endif
            }
        }

        /// <summary>The backend used when <c>MecariSettings.Backend</c> is null.</summary>
        public static IMecariBackend Default
        {
            get
            {
                var o = Volatile.Read(ref s_override);
                if (o != null) return o;
                var r = Volatile.Read(ref s_registered);
                if (r != null) return r;
#if UNITY_WEBGL && !UNITY_EDITOR
                throw new MecariNativeException(
                    "uMecari has no native backend on WebGL. The Unity layer must register the WebGL backend with MecariBackends.Register(...) before use.",
                    MecariStatusCode.Unimplemented);
#else
                return NativeBackend.Shared;
#endif
            }
        }

        /// <summary>The native backend (throws on WebGL).</summary>
        public static IMecariBackend Native
        {
            get
            {
                if (!IsNativeSupported)
                    throw new MecariNativeException("The native backend is not available on WebGL.", MecariStatusCode.Unimplemented);
                return NativeBackend.Shared;
            }
        }

        /// <summary>The backend registered with <see cref="Register"/>, if any.</summary>
        public static IMecariBackend? Registered => Volatile.Read(ref s_registered);

        /// <summary>
        /// Registers the platform backend (called by the Unity layer, e.g. for WebGL). Only real
        /// inference backends are accepted; use <see cref="Override"/> for mocks in tests.
        /// Pass null to unregister.
        /// </summary>
        public static void Register(IMecariBackend? backend)
        {
            if (backend != null && !backend.IsRealInference)
                throw new ArgumentException("Only real-inference backends can be registered as the platform backend. Use MecariBackends.Override (tests) or MecariSettings.Backend explicitly for mocks.", nameof(backend));
            Volatile.Write(ref s_registered, backend);
        }

        /// <summary>
        /// Explicit override of <see cref="Default"/> for tests or tools (null = no override).
        /// Any backend is allowed, including <see cref="MockBackend"/>.
        /// </summary>
        public static IMecariBackend? Override
        {
            get => Volatile.Read(ref s_override);
            set => Volatile.Write(ref s_override, value);
        }
    }
}
