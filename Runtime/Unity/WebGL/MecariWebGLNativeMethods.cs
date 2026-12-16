#nullable enable
using System;
using System.Runtime.InteropServices;
using UnityEngine.Scripting;

namespace UMecari.Unity.WebGL
{
    /// <summary>
    /// P/Invoke declarations of the mecari_capi C ABI v1 for Unity WebGL.
    /// </summary>
    /// <remarks>
    /// On WebGL the library is the static wasm32 archive <c>libmecari_capi_webgl.a</c>
    /// (built with the Emscripten version of the Unity editor, see docs/WEBGL.md) that Unity links
    /// into the player's own WebAssembly module, so the functions are bound with
    /// <c>DllImport("__Internal")</c> and IL2CPP emits direct wasm-to-wasm calls (no JS glue, no
    /// copies between heaps). The declarations avoid <c>unsafe</c> (the UMecari.Runtime assembly
    /// does not allow it): input buffers are blittable <c>byte[]</c> (pinned by the marshaller),
    /// outputs are <c>IntPtr</c> read back with <see cref="Marshal"/>.
    /// Wasm32 signatures (must match the C header for wasm-ld): size_t/pointers = i32,
    /// uint64_t = i64, int = i32.
    /// Outside WebGL players every entry point throws <see cref="PlatformNotSupportedException"/>,
    /// so other IL2CPP targets never reference the symbols at link time.
    /// </remarks>
    [Preserve]
    internal static class MecariWebGLNativeMethods
    {
        internal const uint ExpectedAbiVersion = 1;

#if (UNITY_WEBGL && !UNITY_EDITOR) || UMECARI_WEBGL_BACKEND_TEST
        internal static bool IsAvailable => true;
#if UMECARI_WEBGL_BACKEND_TEST
        // Test hook (never defined in Unity): run this exact marshalling code against the desktop
        // library, which exports the same C ABI v1.
        private const string Lib = "mecari_capi";
#else
        private const string Lib = "__Internal";
#endif

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern uint mecari_capi_abi_version();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr mecari_build_info();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_create(byte[] data, UIntPtr len, ulong maxDecompressedBytes, out IntPtr outEngine, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_engine_destroy(IntPtr engine);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_info_json(IntPtr engine, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_json(IntPtr engine, byte[] text, UIntPtr textLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_corpus(IntPtr engine, byte[] text, UIntPtr textLen, byte[] outputFormat, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_normalize(byte[] text, UIntPtr textLen, int forBraille, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_split_moras_json(byte[] pron, UIntPtr pronLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern UIntPtr mecari_count_moras(byte[] pron, UIntPtr pronLen);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_is_special_pron(byte[] pron, UIntPtr pronLen);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_free(IntPtr ptr);
#else
        internal static bool IsAvailable => false;

        private static Exception NotWebGL() =>
            new PlatformNotSupportedException("The uMecari WebGL backend only works in Unity WebGL players (static libmecari_capi_webgl.a).");

        internal static uint mecari_capi_abi_version() => throw NotWebGL();
        internal static IntPtr mecari_build_info() => throw NotWebGL();
        internal static int mecari_engine_create(byte[] data, UIntPtr len, ulong maxDecompressedBytes, out IntPtr outEngine, out IntPtr errMsg) => throw NotWebGL();
        internal static void mecari_engine_destroy(IntPtr engine) { }
        internal static int mecari_engine_info_json(IntPtr engine, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NotWebGL();
        internal static int mecari_engine_analyze_json(IntPtr engine, byte[] text, UIntPtr textLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NotWebGL();
        internal static int mecari_engine_analyze_corpus(IntPtr engine, byte[] text, UIntPtr textLen, byte[] outputFormat, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg) => throw NotWebGL();
        internal static int mecari_normalize(byte[] text, UIntPtr textLen, int forBraille, out IntPtr outText, out UIntPtr outLen, out IntPtr errMsg) => throw NotWebGL();
        internal static int mecari_split_moras_json(byte[] pron, UIntPtr pronLen, out IntPtr outJson, out UIntPtr outLen, out IntPtr errMsg) => throw NotWebGL();
        internal static UIntPtr mecari_count_moras(byte[] pron, UIntPtr pronLen) => throw NotWebGL();
        internal static int mecari_is_special_pron(byte[] pron, UIntPtr pronLen) => throw NotWebGL();
        internal static void mecari_free(IntPtr ptr) { }
#endif
    }
}
