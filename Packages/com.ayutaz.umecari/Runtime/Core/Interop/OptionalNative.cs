#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UMecari.Interop
{
    // Only dynamic targets may probe extensions absent from the release pin.
    internal static unsafe class OptionalNative
    {
        internal static void Require(uint minor)
        {
            NativeBackend.Shared.EnsureLoaded();
            uint actual;
            try { actual = mecari_capi_abi_minor_version(); }
            catch (EntryPointNotFoundException) { actual = 0; }
            if (actual < minor)
                throw new NotSupportedException($"Requires mecari_capi 1.{minor} or later. Found 1.{actual}. Install the matching native package.");
        }

#if (UNITY_IOS || UNITY_WEBGL) && !UNITY_EDITOR
        internal static uint mecari_capi_abi_minor_version() => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_tenji_create(byte* model, UIntPtr size, byte* whitespace, UIntPtr whitespaceSize, byte* aligner, UIntPtr alignerSize, ulong limit, out IntPtr handle, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_foreign_to_kana_create(byte* model, UIntPtr size, ulong limit, out IntPtr handle, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_pron_aligner_create(byte* model, UIntPtr size, uint flags, out IntPtr handle, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static void mecari_tenji_destroy(IntPtr handle) => throw new NotSupportedException("Static library does not include this extension.");
        internal static void mecari_foreign_to_kana_destroy(IntPtr handle) => throw new NotSupportedException("Static library does not include this extension.");
        internal static void mecari_pron_aligner_destroy(IntPtr handle) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_tenji_kana_to_tenji(byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_tenji_to_hiragana(byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_tenji_japanese_to_tenji(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_tenji_japanese_to_kana(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_foreign_to_kana_convert(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_foreign_to_kana(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze(IntPtr handle, byte* text, UIntPtr size, int format, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze_markup(IntPtr handle, byte* text, UIntPtr size, int format, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze_ex(IntPtr handle, byte* text, UIntPtr size, int input, int format, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze_diagnostics(IntPtr handle, byte* text, UIntPtr size, ulong limit, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_pron_aligner_align(IntPtr handle, byte* text, UIntPtr size, byte* reading, UIntPtr readingSize, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_pron_aligner_to_pron(IntPtr handle, byte* text, UIntPtr size, byte* reading, UIntPtr readingSize, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze_batch(IntPtr engine, IntPtr* texts, UIntPtr* sizes, UIntPtr count, int format, uint workers, IntPtr cancel, out IntPtr batch, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
        internal static void mecari_cancel_flag_store(IntPtr flag, int value) => throw new NotSupportedException("Static library does not include this extension.");
        internal static UIntPtr mecari_batch_view(IntPtr batch, out int* statuses, out ulong* offsets, out byte* data, out UIntPtr size) => throw new NotSupportedException("Static library does not include this extension.");
        internal static void mecari_batch_destroy(IntPtr batch) => throw new NotSupportedException("Static library does not include this extension.");
        internal static int mecari_engine_analyze_markup_corpus(IntPtr engine, byte* text, UIntPtr size, byte* format, uint flags, out IntPtr data, out UIntPtr length, out IntPtr error) => throw new NotSupportedException("Static library does not include this extension.");
#else
        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern uint mecari_capi_abi_minor_version();

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_tenji_create(byte* model, UIntPtr size, byte* whitespace, UIntPtr whitespaceSize, byte* aligner, UIntPtr alignerSize, ulong limit, out IntPtr handle, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_foreign_to_kana_create(byte* model, UIntPtr size, ulong limit, out IntPtr handle, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_pron_aligner_create(byte* model, UIntPtr size, uint flags, out IntPtr handle, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_tenji_destroy(IntPtr handle);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_foreign_to_kana_destroy(IntPtr handle);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_pron_aligner_destroy(IntPtr handle);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_tenji_kana_to_tenji(byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_tenji_to_hiragana(byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_tenji_japanese_to_tenji(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_tenji_japanese_to_kana(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_foreign_to_kana_convert(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_foreign_to_kana(IntPtr handle, byte* text, UIntPtr size, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze(IntPtr handle, byte* text, UIntPtr size, int format, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_markup(IntPtr handle, byte* text, UIntPtr size, int format, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_ex(IntPtr handle, byte* text, UIntPtr size, int input, int format, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_diagnostics(IntPtr handle, byte* text, UIntPtr size, ulong limit, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_pron_aligner_align(IntPtr handle, byte* text, UIntPtr size, byte* reading, UIntPtr readingSize, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_pron_aligner_to_pron(IntPtr handle, byte* text, UIntPtr size, byte* reading, UIntPtr readingSize, uint flags, out IntPtr result, out UIntPtr length, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_batch(IntPtr engine, IntPtr* texts, UIntPtr* sizes, UIntPtr count, int format, uint workers, IntPtr cancel, out IntPtr batch, out IntPtr error);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_cancel_flag_store(IntPtr flag, int value);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern UIntPtr mecari_batch_view(IntPtr batch, out int* statuses, out ulong* offsets, out byte* data, out UIntPtr size);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern void mecari_batch_destroy(IntPtr batch);

        [DllImport(NativeMethods.LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int mecari_engine_analyze_markup_corpus(IntPtr engine, byte* text, UIntPtr size, byte* format, uint flags, out IntPtr data, out UIntPtr length, out IntPtr error);
#endif
    }
}
