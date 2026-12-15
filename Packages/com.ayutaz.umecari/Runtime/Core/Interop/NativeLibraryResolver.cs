#nullable enable
using System;
#if !UNITY_5_3_OR_NEWER
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
#endif

namespace UMecari.Interop
{
    /// <summary>
    /// Native library resolution for plain .NET (tests, tools). In Unity the plugin importer
    /// places the library, so this class does nothing there.
    /// </summary>
    /// <remarks>
    /// Outside Unity, when the environment variable <c>UMECARI_NATIVE_LIB</c> holds the path of
    /// the library (e.g. <c>build/native/macos/libmecari_capi.dylib</c>), every P/Invoke of
    /// <c>"mecari_capi"</c> in this assembly is resolved to that file.
    /// </remarks>
    internal static class NativeLibraryResolver
    {
        internal const string EnvVar = "UMECARI_NATIVE_LIB";

#if !UNITY_5_3_OR_NEWER
        private static readonly object Gate = new object();
        private static bool s_registered;
#endif

        internal static void EnsureRegistered()
        {
#if !UNITY_5_3_OR_NEWER
            lock (Gate)
            {
                if (s_registered) return;
                s_registered = true;
                try
                {
                    NativeLibrary.SetDllImportResolver(typeof(NativeLibraryResolver).Assembly, Resolve);
                }
                catch (InvalidOperationException)
                {
                    // A resolver was already set for this assembly by the host; keep it.
                }
            }
#endif
        }

#if !UNITY_5_3_OR_NEWER
        private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (libraryName != NativeMethods.LibraryName) return IntPtr.Zero;
            string? path = Environment.GetEnvironmentVariable(EnvVar);
            if (string.IsNullOrEmpty(path)) return IntPtr.Zero; // default OS search
            if (!File.Exists(path))
                throw new DllNotFoundException($"{EnvVar} points to '{path}', which does not exist.");
            return NativeLibrary.Load(path);
        }
#endif
    }
}
