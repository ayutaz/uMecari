#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using UMecari.Backend;
using UMecari.Json;

namespace UMecari.Interop
{
    /// <summary>
    /// Real Mecari inference through the native <c>mecari_capi</c> library (C ABI v1).
    /// Thread-safe. The library is loaded and its ABI version checked on first use.
    /// </summary>
    public sealed class NativeBackend : IMecariBackend
    {
        private static readonly Lazy<NativeBackend> s_shared = new Lazy<NativeBackend>(() => new NativeBackend(), LazyThreadSafetyMode.ExecutionAndPublication);

        /// <summary>Process-wide instance.</summary>
        public static NativeBackend Shared => s_shared.Value;

        private readonly object _gate = new object();
        private volatile bool _loaded;
        // Only failures that cannot change within this process are cached (wrong ABI of a library
        // that is already loaded, failed type initialization). "Library not found / wrong
        // format / missing entry point" are retried on the next call, so installing the plugin
        // and pressing Refresh in the Native Status window works without restarting.
        private Exception? _loadError;
        // Test hook: replaces the native ABI / build-info probe (null = the real library).
        private readonly Func<(uint Abi, string BuildInfo)>? _probe;

        /// <summary>A backend for the real native library (most callers use <see cref="Shared"/>).</summary>
        public NativeBackend() { }

        /// <summary>Tests only: a backend whose library load is simulated by <paramref name="probe"/>.</summary>
        internal NativeBackend(Func<(uint Abi, string BuildInfo)> probe)
        {
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }
        private uint _abi;
        private string _buildInfo = string.Empty;

        public string Name => "native";

        public bool IsRealInference => true;

        public uint AbiVersion { get { EnsureLoaded(); return _abi; } }

        public string BuildInfoJson { get { EnsureLoaded(); return _buildInfo; } }

        /// <summary>Parsed <see cref="BuildInfoJson"/>.</summary>
        public MecariBuildInfo BuildInfo => MecariJsonParser.ParseBuildInfo(BuildInfoJson);

        /// <summary>
        /// Loads the library and verifies the ABI version. Throws <see cref="MecariNativeException"/>
        /// with an actionable message when the library is missing, incompatible or broken.
        /// </summary>
        public void EnsureLoaded()
        {
            if (_loaded) return;
            lock (_gate)
            {
                if (_loaded) return;
                if (_loadError != null) throw Rethrow(_loadError);
                try
                {
                    uint abi;
                    string? buildInfo = null;
                    if (_probe != null)
                    {
                        (abi, buildInfo) = _probe();
                    }
                    else
                    {
                        NativeMethods.Touch();
                        abi = NativeMethods.mecari_capi_abi_version();
                    }
                    if (abi != NativeMethods.ExpectedAbiVersion)
                    {
                        throw new MecariNativeException(
                            $"The native library '{NativeMethods.LibraryName}' implements C ABI v{abi}, but this version of uMecari requires ABI v{NativeMethods.ExpectedAbiVersion}. " +
                            "Rebuild/reinstall the native plugin that ships with this package version.",
                            MecariStatusCode.FailedPrecondition);
                    }
                    _abi = abi;
                    _buildInfo = (_probe != null ? buildInfo : PtrToUtf8Z(NativeMethods.mecari_build_info())) ?? string.Empty;
                    _loaded = true;
                }
                catch (MecariNativeException e)
                {
                    // ABI mismatch: the loaded library stays loaded for the life of the process.
                    _loadError = e;
                    throw;
                }
                catch (TypeInitializationException e)
                {
                    // A failed static constructor is never re-run by the runtime.
                    var wrapped = new MecariNativeException(LoadFailureMessage(e), MecariStatusCode.FailedPrecondition, e);
                    _loadError = wrapped;
                    throw wrapped;
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
                {
                    // Not cached: the plugin may be installed or replaced later (retried on the next call).
                    throw new MecariNativeException(LoadFailureMessage(e), MecariStatusCode.FailedPrecondition, e);
                }
            }
        }

        /// <summary>True when the native library can be loaded and has the expected ABI.</summary>
        public bool TryEnsureLoaded(out Exception? error)
        {
            try { EnsureLoaded(); error = null; return true; }
            catch (MecariNativeException e) { error = e; return false; }
        }

        private static Exception Rethrow(Exception e)
        {
            var me = e as MecariNativeException;
            return new MecariNativeException(e.Message, me?.Status ?? MecariStatusCode.FailedPrecondition, e.InnerException ?? e);
        }

        private static string LoadFailureMessage(Exception e)
        {
            string what = e is EntryPointNotFoundException
                ? "is missing an expected entry point (wrong or outdated library?)"
                : e is BadImageFormatException
                    ? "has the wrong architecture or format for this process"
                    : "could not be loaded";
            return $"The uMecari native library '{NativeMethods.LibraryName}' {what}: {e.Message} " +
                   "Expected file: mecari_capi.dll (Windows), libmecari_capi.so (Linux/Android), libmecari_capi.dylib (macOS), static link (iOS). " +
                   "In Unity, install it under Packages/com.ayutaz.umecari/Runtime/Plugins/<platform>/ (scripts/install_native.sh). " +
                   $"In plain .NET set the {NativeLibraryResolver.EnvVar} environment variable to the library path. " +
                   "WebGL has no native backend; register a WebGL backend with MecariBackends.Register.";
        }

        public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
        {
            EnsureLoaded();
            if (modelBytes.Length == 0)
                throw new MecariModelException("Model data is empty.", MecariModelErrorKind.LoadFailed);
            IntPtr engine;
            IntPtr err;
            int status;
            unsafe
            {
                fixed (byte* p = modelBytes)
                {
                    status = NativeMethods.mecari_engine_create(p, (UIntPtr)(uint)modelBytes.Length, maxDecompressedBytes, out engine, out err);
                }
            }
            string? msg = TakeError(err);
            if (status != 0)
            {
                if (engine != IntPtr.Zero) NativeMethods.mecari_engine_destroy(engine);
                var code = (MecariStatusCode)status;
                string text = $"The native library rejected the model ({code}): {msg ?? "no details"}";
                switch (code)
                {
                    case MecariStatusCode.ResourceExhausted:
                        throw new MecariModelException(text, MecariModelErrorKind.TooLarge);
                    case MecariStatusCode.InvalidArgument:
                    case MecariStatusCode.OutOfRange:
                    case MecariStatusCode.FailedPrecondition:
                    case MecariStatusCode.NotFound:
                    case MecariStatusCode.Unimplemented:
                    case MecariStatusCode.Unknown:
                    case MecariStatusCode.Internal:
                        throw new MecariModelException(text, MecariModelErrorKind.LoadFailed, new MecariNativeException(msg ?? text, code));
                    default:
                        throw new MecariNativeException(text, code);
                }
            }
            if (engine == IntPtr.Zero)
                throw new MecariNativeException("mecari_engine_create returned OK but no engine.", MecariStatusCode.Internal);
            var handle = new MecariEngineSafeHandle(engine);
            try
            {
                return new NativeEngineHandle(handle);
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        public string Normalize(string text, bool forBraille)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            EnsureLoaded();
            using (var u = new Utf8Buffer(text))
            {
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        int st = NativeMethods.mecari_normalize(p, (UIntPtr)(uint)u.Length, forBraille ? 1 : 0, out IntPtr outText, out UIntPtr outLen, out IntPtr err);
                        return TakeResult(st, outText, outLen, err, "mecari_normalize");
                    }
                }
            }
        }

        public IReadOnlyList<string> SplitMoras(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            string json;
            using (var u = new Utf8Buffer(pron))
            {
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        int st = NativeMethods.mecari_split_moras_json(p, (UIntPtr)(uint)u.Length, out IntPtr outJson, out UIntPtr outLen, out IntPtr err);
                        json = TakeResult(st, outJson, outLen, err, "mecari_split_moras_json");
                    }
                }
            }
            return MecariJsonParser.ParseStringArray(json);
        }

        public int CountMoras(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            using (var u = new Utf8Buffer(pron))
            {
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        return (int)(ulong)NativeMethods.mecari_count_moras(p, (UIntPtr)(uint)u.Length);
                    }
                }
            }
        }

        public bool IsSpecialPron(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            using (var u = new Utf8Buffer(pron))
            {
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        return NativeMethods.mecari_is_special_pron(p, (UIntPtr)(uint)u.Length) != 0;
                    }
                }
            }
        }

        // ---- helpers -------------------------------------------------------------------

        /// <summary>Reads and frees a native error string (null when <paramref name="err"/> is null).</summary>
        internal static string? TakeError(IntPtr err)
        {
            if (err == IntPtr.Zero) return null;
            try { return PtrToUtf8Z(err); }
            finally { NativeMethods.mecari_free(err); }
        }

        /// <summary>
        /// Converts a (status, buffer, length, error) tuple into a string, freeing both buffers.
        /// Non-OK status becomes <see cref="MecariAnalysisException"/>.
        /// </summary>
        internal static string TakeResult(int status, IntPtr buf, UIntPtr len, IntPtr err, string function)
        {
            string? msg;
            string? result = null;
            try
            {
                msg = TakeError(err);
                if (status == 0 && buf != IntPtr.Zero)
                {
                    ulong n = (ulong)len;
                    if (n > int.MaxValue) throw new MecariNativeException($"{function} returned an oversized buffer.", MecariStatusCode.Internal);
                    unsafe { result = Encoding.UTF8.GetString((byte*)buf, (int)n); }
                }
            }
            finally
            {
                if (buf != IntPtr.Zero) NativeMethods.mecari_free(buf);
            }
            if (status != 0)
                throw new MecariAnalysisException($"{function} failed ({(MecariStatusCode)status}): {msg ?? "no details"}", (MecariStatusCode)status);
            if (result == null)
                throw new MecariNativeException($"{function} returned OK but no output.", MecariStatusCode.Internal);
            return result;
        }

        internal static unsafe string? PtrToUtf8Z(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            byte* b = (byte*)p;
            int n = 0;
            while (b[n] != 0) n++;
            return Encoding.UTF8.GetString(b, n);
        }

        /// <summary>
        /// UTF-8 encoding of a string into a pooled buffer. Always exposes a non-empty pinnable span
        /// so that an empty string is passed as a valid non-null pointer with length 0.
        /// </summary>
        internal struct Utf8Buffer : IDisposable
        {
            private byte[]? _rented;
            public int Length { get; }

            public Utf8Buffer(string s)
            {
                int n = Encoding.UTF8.GetByteCount(s);
                _rented = ArrayPool<byte>.Shared.Rent(n + 1);
                Length = Encoding.UTF8.GetBytes(s, 0, s.Length, _rented, 0);
                _rented[Length] = 0;
            }

            public Utf8Buffer(ReadOnlySpan<byte> bytes)
            {
                _rented = ArrayPool<byte>.Shared.Rent(bytes.Length + 1);
                bytes.CopyTo(_rented);
                Length = bytes.Length;
                _rented[Length] = 0;
            }

            /// <summary>Span of length Length + 1 (trailing NUL) so it is never empty.</summary>
            public Span<byte> PinnableSpan => new Span<byte>(_rented, 0, Length + 1);

            public void Dispose()
            {
                if (_rented != null) { ArrayPool<byte>.Shared.Return(_rented); _rented = null; }
            }
        }
    }

    /// <summary>A loaded native engine. Concurrent calls allowed; Dispose waits for in-flight calls.</summary>
    internal sealed partial class NativeEngineHandle : IMecariEngineHandle
    {
        private readonly MecariEngineSafeHandle _handle;
        private int _disposed;
        private string? _infoJson;

        internal NativeEngineHandle(MecariEngineSafeHandle handle)
        {
            _handle = handle;
        }

        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        public string InfoJson
        {
            get
            {
                var cached = _infoJson;
                if (cached != null) return cached;
                bool added = AddRef();
                try
                {
                    int st = NativeMethods.mecari_engine_info_json(_handle.DangerousGetHandle(), out IntPtr json, out UIntPtr len, out IntPtr err);
                    string s;
                    try { s = NativeBackend.TakeResult(st, json, len, err, "mecari_engine_info_json"); }
                    catch (MecariAnalysisException e) { throw new MecariNativeException(e.Message, e.Status, e); }
                    _infoJson = s;
                    return s;
                }
                finally { if (added) _handle.DangerousRelease(); }
            }
        }

        public string AnalyzeJson(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            using (var u = new NativeBackend.Utf8Buffer(text)) return Analyze(u);
        }

        public string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text)
        {
            using (var u = new NativeBackend.Utf8Buffer(utf8Text)) return Analyze(u);
        }

        /// <summary>Runs the official CLI serialization ("mcorpus" or "ltsv") for one line.</summary>
        public string AnalyzeCorpus(string text, string outputFormat)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (outputFormat == null) throw new ArgumentNullException(nameof(outputFormat));
            using (var u = new NativeBackend.Utf8Buffer(text))
            using (var f = new NativeBackend.Utf8Buffer(outputFormat))
            {
                bool added = AddRef();
                try
                {
                    unsafe
                    {
                        fixed (byte* p = u.PinnableSpan)
                        fixed (byte* fp = f.PinnableSpan)
                        {
                            int st = NativeMethods.mecari_engine_analyze_corpus(_handle.DangerousGetHandle(), p, (UIntPtr)(uint)u.Length, fp, out IntPtr outText, out UIntPtr outLen, out IntPtr err);
                            return NativeBackend.TakeResult(st, outText, outLen, err, "mecari_engine_analyze_corpus");
                        }
                    }
                }
                finally { if (added) _handle.DangerousRelease(); }
            }
        }

        private string Analyze(NativeBackend.Utf8Buffer u)
        {
            bool added = AddRef();
            try
            {
                unsafe
                {
                    fixed (byte* p = u.PinnableSpan)
                    {
                        int st = NativeMethods.mecari_engine_analyze_json(_handle.DangerousGetHandle(), p, (UIntPtr)(uint)u.Length, out IntPtr json, out UIntPtr len, out IntPtr err);
                        return NativeBackend.TakeResult(st, json, len, err, "mecari_engine_analyze_json");
                    }
                }
            }
            finally { if (added) _handle.DangerousRelease(); }
        }

        internal unsafe string Invoke(string text, NativeOperation operation, uint flags = 0)
        {
            AuxiliaryHandle.Validate(text);
            OptionalNative.Require(operation switch
            {
                NativeOperation.Markup => 3u,
                NativeOperation.Foreign => 4u,
                NativeOperation.Options => 6u,
                NativeOperation.Diagnostics => 7u,
                NativeOperation.LtsvToMcorpus or NativeOperation.LtsvToLtsv => 9u,
                _ => 1u
            });
            using var input = new NativeBackend.Utf8Buffer(text);
            bool added = AddRef();
            try
            {
                fixed (byte* p = input.PinnableSpan)
                {
                    var h = _handle.DangerousGetHandle();
                    UIntPtr n = (UIntPtr)(uint)input.Length, len;
                    IntPtr buf, err;
                    int code = operation switch
                    {
                        NativeOperation.Markup => OptionalNative.mecari_engine_analyze_markup(h, p, n, 0, flags, out buf, out len, out err),
                        NativeOperation.Foreign => OptionalNative.mecari_engine_foreign_to_kana(h, p, n, out buf, out len, out err),
                        // ABI 1.9 uses input 3 (LTSV) and output 3 (mcorpus) or 4 (LTSV).
                        NativeOperation.LtsvToMcorpus or NativeOperation.LtsvToLtsv =>
                            OptionalNative.mecari_engine_analyze_ex(h, p, n, 3,
                                operation == NativeOperation.LtsvToMcorpus ? 3 : 4, flags, out buf, out len, out err),
                        NativeOperation.Options => OptionalNative.mecari_engine_analyze_ex(h, p, n, 0, 0, flags, out buf, out len, out err),
                        NativeOperation.Diagnostics => OptionalNative.mecari_engine_analyze_diagnostics(h, p, n, 1048576, out buf, out len, out err),
                        _ => OptionalNative.mecari_engine_analyze(h, p, n, (int)operation, out buf, out len, out err)
                    };
                    return NativeBackend.TakeResult(code, buf, len, err, operation.ToString());
                }
            }
            finally { if (added) _handle.DangerousRelease(); }
        }

        private bool AddRef()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(IMecariEngineHandle));
            bool added = false;
            try
            {
                _handle.DangerousAddRef(ref added);
            }
            catch (ObjectDisposedException)
            {
                throw new ObjectDisposedException(nameof(IMecariEngineHandle));
            }
            return added;
        }

        /// <summary>
        /// Marks the engine disposed. Later calls throw <see cref="ObjectDisposedException"/>;
        /// <c>mecari_engine_destroy</c> runs when the last in-flight call returns.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _handle.Dispose();
        }
    }
}
