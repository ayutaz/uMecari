#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UMecari.Interop
{
    /// <summary>
    /// Raw P/Invoke declarations for the mecari_capi C ABI v1
    /// (<c>native/include/mecari_capi/mecari_capi.h</c>).
    /// </summary>
    /// <remarks>
    /// All text crosses the boundary as UTF-8 bytes with an explicit <c>size_t</c> length
    /// (<see cref="UIntPtr"/>); nothing relies on the marshaller's string conversion, so the
    /// declarations are blittable and need no runtime code generation (IL2CPP / AOT safe).
    /// Buffers returned through <c>char**</c> must be released with <see cref="mecari_free"/>;
    /// <see cref="mecari_build_info"/> returns a static string that must NOT be freed.
    /// </remarks>
    [Preserve]
    internal static unsafe class NativeMethods
    {
#if UNITY_IOS && !UNITY_EDITOR
        internal const string LibraryName = "__Internal";
#else
        internal const string LibraryName = "mecari_capi";
#endif

        /// <summary>The ABI version this binding was written against.</summary>
        internal const uint ExpectedAbiVersion = 1;

        static NativeMethods()
        {
            NativeLibraryResolver.EnsureRegistered();
        }

        /// <summary>Forces the static constructor (resolver registration) to run.</summary>
        internal static void Touch() { }

#if UNITY_WEBGL && !UNITY_EDITOR
        // WebGL has no native plugin: avoid unresolved symbols at link time. Every entry point
        // throws DllNotFoundException, which NativeBackend turns into MecariNativeException.
        private static Exception NoNative() => new DllNotFoundException("mecari_capi is not available on WebGL.");
        internal static uint mecari_capi_abi_version() => throw NoNative();
        internal static IntPtr mecari_build_info() => throw NoNative();
        internal static int mecari_engine_create(byte* data, UIntPtr len, ulong maxDecompressedBytes, out IntPtr outEngine, out IntPtr errMsg) => throw NoNative();
        internal static void mecari_engine_destroy(IntPtr engine) { }
        internal static int mecari_engine_info_json(IntPtr engine, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NoNative();
        internal static int mecari_engine_analyze_json(IntPtr engine, byte* text, UIntPtr textLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NoNative();
        internal static int mecari_engine_analyze_corpus(IntPtr engine, byte* text, UIntPtr textLen, byte* outputFormat, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg) => throw NoNative();
        internal static int mecari_normalize(byte* text, UIntPtr textLen, int forBraille, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg) => throw NoNative();
        internal static int mecari_split_moras_json(byte* pron, UIntPtr pronLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NoNative();
        internal static UIntPtr mecari_count_moras(byte* pron, UIntPtr pronLen) => throw NoNative();
        internal static int mecari_is_special_pron(byte* pron, UIntPtr pronLen) => throw NoNative();
        internal static void mecari_free(IntPtr ptr) { }
#else
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern uint mecari_capi_abi_version();

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr mecari_build_info();

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_create(byte* data, UIntPtr len, ulong maxDecompressedBytes, out IntPtr outEngine, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_engine_destroy(IntPtr engine);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_info_json(IntPtr engine, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_json(IntPtr engine, byte* text, UIntPtr textLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_corpus(IntPtr engine, byte* text, UIntPtr textLen, byte* outputFormat, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_normalize(byte* text, UIntPtr textLen, int forBraille, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_split_moras_json(byte* pron, UIntPtr pronLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern UIntPtr mecari_count_moras(byte* pron, UIntPtr pronLen);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_is_special_pron(byte* pron, UIntPtr pronLen);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_free(IntPtr ptr);
#endif
    }

    /// <summary>
    /// Marks code that the Unity managed code stripper must keep. Unity honours any attribute
    /// named <c>PreserveAttribute</c>, so no UnityEngine reference is needed.
    /// </summary>
    [AttributeUsage(AttributeTargets.All, Inherited = false)]
    internal sealed class PreserveAttribute : Attribute
    {
    }
}
