#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UMecari.Backend;
using UMecari.Json;
using UnityEngine;
using UnityEngine.Scripting;
using N = UMecari.Unity.WebGL.MecariWebGLNativeMethods;

namespace UMecari.Unity.WebGL
{
    /// <summary>
    /// Real Mecari inference on Unity WebGL: the same pymecari C ABI v1 as the desktop/mobile
    /// native backend, statically linked into the Unity player's WebAssembly module
    /// (<c>libmecari_capi_webgl.a</c>, see docs/WEBGL.md). Output JSON is byte-identical to the
    /// native library built from the same pymecari commit.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>WebGL has no threads: every call runs synchronously on the calling (main) thread.
    /// Model loading (XZ decompression + FlatBuffer verification) blocks the frame for its
    /// duration; analysis of a sentence is fast. Do not wrap calls in <c>Task.Run</c> on WebGL.</item>
    /// <item>Registered automatically as the platform backend (<see cref="MecariBackends.Register"/>)
    /// before the first scene loads in WebGL players. In the Editor and on other platforms the class
    /// exists (so code compiles everywhere) but every call throws <see cref="MecariNativeException"/>.</item>
    /// <item>Thread-safe anyway (engine calls are serialized by a lock), so the
    /// <see cref="IMecariBackend"/> contract holds if Unity ever enables WebGL threads.</item>
    /// </list>
    /// </remarks>
    [Preserve]
    public sealed class MecariWebGLBackend : IMecariBackend
    {
        private static readonly object s_sharedGate = new object();
        private static MecariWebGLBackend? s_shared;

        /// <summary>Process-wide instance.</summary>
        public static MecariWebGLBackend Shared
        {
            get
            {
                lock (s_sharedGate)
                {
                    return s_shared ??= new MecariWebGLBackend();
                }
            }
        }

        /// <summary>True in WebGL players (where the static C ABI is linked in).</summary>
        public static bool IsSupported => N.IsAvailable;

        private readonly object _gate = new object();
        private bool _loaded;
        private uint _abi;
        private string _buildInfo = string.Empty;

        private MecariWebGLBackend() { }

        public string Name => "webgl";

        public bool IsRealInference => true;

        public uint AbiVersion { get { EnsureLoaded(); return _abi; } }

        public string BuildInfoJson { get { EnsureLoaded(); return _buildInfo; } }

        /// <summary>Parsed <see cref="BuildInfoJson"/>.</summary>
        public MecariBuildInfo BuildInfo => MecariJsonParser.ParseBuildInfo(BuildInfoJson);

        /// <summary>Verifies the ABI version of the linked library (once).</summary>
        public void EnsureLoaded()
        {
            lock (_gate)
            {
                if (_loaded) return;
                if (!N.IsAvailable)
                {
                    throw new MecariNativeException(
                        "The uMecari WebGL backend is only available in WebGL players. In the Editor and on other platforms use the native backend.",
                        MecariStatusCode.Unimplemented);
                }
                uint abi;
                try
                {
                    abi = N.mecari_capi_abi_version();
                }
                catch (Exception e) when (e is EntryPointNotFoundException || e is DllNotFoundException)
                {
                    throw new MecariNativeException(
                        "libmecari_capi_webgl.a is not linked into this WebGL build. Install it under Packages/com.ayutaz.umecari/Runtime/Plugins/WebGL/ (native/webgl/install_webgl.sh) and rebuild.",
                        MecariStatusCode.FailedPrecondition, e);
                }
                if (abi != N.ExpectedAbiVersion)
                {
                    throw new MecariNativeException(
                        $"libmecari_capi_webgl.a implements C ABI v{abi}, but this version of uMecari requires ABI v{N.ExpectedAbiVersion}. Rebuild the WebGL archive for this package version.",
                        MecariStatusCode.FailedPrecondition);
                }
                _abi = abi;
                _buildInfo = PtrToUtf8Z(N.mecari_build_info()) ?? string.Empty;
                _loaded = true;
            }
        }

        public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
        {
            EnsureLoaded();
            if (modelBytes.Length == 0)
                throw new MecariModelException("Model data is empty.", MecariModelErrorKind.LoadFailed);
            // The C side copies the bytes; a managed copy is needed because the marshaller pins
            // arrays, not spans (no unsafe code in this assembly).
            byte[] data = modelBytes.ToArray();
            int status = N.mecari_engine_create(data, (UIntPtr)(uint)data.Length, maxDecompressedBytes, out IntPtr engine, out IntPtr err);
            string? msg = TakeError(err);
            if (status != 0)
            {
                if (engine != IntPtr.Zero) N.mecari_engine_destroy(engine);
                var code = (MecariStatusCode)status;
                string text = $"The WebGL library rejected the model ({code}): {msg ?? "no details"}";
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
            return new MecariWebGLEngineHandle(engine);
        }

        public string Normalize(string text, bool forBraille)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            EnsureLoaded();
            byte[] u = Utf8Z(text, out int len);
            int st = N.mecari_normalize(u, (UIntPtr)(uint)len, forBraille ? 1 : 0, out IntPtr outText, out UIntPtr outLen, out IntPtr err);
            return TakeResult(st, outText, outLen, err, "mecari_normalize");
        }

        public IReadOnlyList<string> SplitMoras(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            byte[] u = Utf8Z(pron, out int len);
            int st = N.mecari_split_moras_json(u, (UIntPtr)(uint)len, out IntPtr outJson, out UIntPtr outLen, out IntPtr err);
            return MecariJsonParser.ParseStringArray(TakeResult(st, outJson, outLen, err, "mecari_split_moras_json"));
        }

        public int CountMoras(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            byte[] u = Utf8Z(pron, out int len);
            return (int)(uint)N.mecari_count_moras(u, (UIntPtr)(uint)len);
        }

        public bool IsSpecialPron(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            EnsureLoaded();
            byte[] u = Utf8Z(pron, out int len);
            return N.mecari_is_special_pron(u, (UIntPtr)(uint)len) != 0;
        }

        // ---- registration -----------------------------------------------------------------

#if UNITY_WEBGL && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnWebGL()
        {
            // Idempotent; an explicit MecariBackends.Override (tests) still wins over this.
            if (!ReferenceEquals(MecariBackends.Registered, Shared))
                MecariBackends.Register(Shared);
        }
#endif

        // ---- helpers ----------------------------------------------------------------------

        /// <summary>UTF-8 bytes plus a trailing NUL (never an empty array, so the pointer is valid).</summary>
        internal static byte[] Utf8Z(string s, out int length)
        {
            length = Encoding.UTF8.GetByteCount(s);
            var b = new byte[length + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
            return b;
        }

        internal static byte[] Utf8Z(ReadOnlySpan<byte> bytes)
        {
            var b = new byte[bytes.Length + 1];
            bytes.CopyTo(b);
            return b;
        }

        internal static string? TakeError(IntPtr err)
        {
            if (err == IntPtr.Zero) return null;
            try { return PtrToUtf8Z(err); }
            finally { N.mecari_free(err); }
        }

        /// <summary>(status, buffer, length, error) to string; frees both buffers.</summary>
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
                    result = PtrToUtf8(buf, (int)n);
                }
            }
            finally
            {
                if (buf != IntPtr.Zero) N.mecari_free(buf);
            }
            if (status != 0)
                throw new MecariAnalysisException($"{function} failed ({(MecariStatusCode)status}): {msg ?? "no details"}", (MecariStatusCode)status);
            if (result == null)
                throw new MecariNativeException($"{function} returned OK but no output.", MecariStatusCode.Internal);
            return result;
        }

        internal static string PtrToUtf8(IntPtr p, int n)
        {
            if (n == 0) return string.Empty;
            var bytes = new byte[n];
            Marshal.Copy(p, bytes, 0, n);
            return Encoding.UTF8.GetString(bytes);
        }

        internal static string? PtrToUtf8Z(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            int n = 0;
            while (Marshal.ReadByte(p, n) != 0) n++;
            return PtrToUtf8(p, n);
        }
    }

    /// <summary>
    /// A model loaded in the WebGL heap. Calls are serialized by a lock (WebGL is single-threaded
    /// anyway); <see cref="Dispose"/> waits for an in-flight call and later calls throw
    /// <see cref="ObjectDisposedException"/>.
    /// </summary>
    public sealed class MecariWebGLEngineHandle : IMecariEngineHandle
    {
        private readonly object _gate = new object();
        private IntPtr _engine;
        private string? _infoJson;

        internal MecariWebGLEngineHandle(IntPtr engine)
        {
            _engine = engine;
        }

        ~MecariWebGLEngineHandle()
        {
            // Unreachable object: no call can be in flight.
            if (_engine != IntPtr.Zero) N.mecari_engine_destroy(_engine);
        }

        public bool IsDisposed { get { lock (_gate) return _engine == IntPtr.Zero; } }

        public string InfoJson
        {
            get
            {
                lock (_gate)
                {
                    if (_infoJson != null) return _infoJson;
                    IntPtr e = Live();
                    int st = N.mecari_engine_info_json(e, out IntPtr json, out UIntPtr len, out IntPtr err);
                    try { _infoJson = MecariWebGLBackend.TakeResult(st, json, len, err, "mecari_engine_info_json"); }
                    catch (MecariAnalysisException ex) { throw new MecariNativeException(ex.Message, ex.Status, ex); }
                    return _infoJson;
                }
            }
        }

        public string AnalyzeJson(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            byte[] u = MecariWebGLBackend.Utf8Z(text, out int len);
            return Analyze(u, len);
        }

        public string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text)
        {
            return Analyze(MecariWebGLBackend.Utf8Z(utf8Text), utf8Text.Length);
        }

        /// <summary>Runs the official CLI serialization ("mcorpus" or "ltsv") for one line.</summary>
        public string AnalyzeCorpus(string text, string outputFormat)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (outputFormat == null) throw new ArgumentNullException(nameof(outputFormat));
            byte[] u = MecariWebGLBackend.Utf8Z(text, out int len);
            byte[] f = MecariWebGLBackend.Utf8Z(outputFormat, out _);
            lock (_gate)
            {
                int st = N.mecari_engine_analyze_corpus(Live(), u, (UIntPtr)(uint)len, f, out IntPtr outText, out UIntPtr outLen, out IntPtr err);
                return MecariWebGLBackend.TakeResult(st, outText, outLen, err, "mecari_engine_analyze_corpus");
            }
        }

        private string Analyze(byte[] utf8z, int len)
        {
            lock (_gate)
            {
                int st = N.mecari_engine_analyze_json(Live(), utf8z, (UIntPtr)(uint)len, out IntPtr json, out UIntPtr outLen, out IntPtr err);
                return MecariWebGLBackend.TakeResult(st, json, outLen, err, "mecari_engine_analyze_json");
            }
        }

        private IntPtr Live()
        {
            if (_engine == IntPtr.Zero) throw new ObjectDisposedException(nameof(IMecariEngineHandle));
            return _engine;
        }

        public void Dispose()
        {
            IntPtr e;
            lock (_gate)
            {
                e = _engine;
                _engine = IntPtr.Zero;
            }
            if (e == IntPtr.Zero) return;
            N.mecari_engine_destroy(e);
            GC.SuppressFinalize(this);
        }
    }
}
