#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari.Backend
{
    /// <summary>
    /// Platform abstraction. Implementations: NativeBackend (P/Invoke to mecari_capi),
    /// WebGLBackend (JS/WASM, planned), MockBackend (TESTS ONLY - not real inference).
    /// All methods must be thread-safe.
    /// </summary>
    public interface IMecariBackend
    {
        /// <summary>Short identifier, e.g. "native", "webgl", "mock".</summary>
        string Name { get; }

        /// <summary>True when the backend produces real Mecari inference (false for MockBackend).</summary>
        bool IsRealInference { get; }

        /// <summary>C ABI version of the loaded library (1 for ABI v1).</summary>
        uint AbiVersion { get; }

        /// <summary>Raw build-info JSON (static string from mecari_build_info).</summary>
        string BuildInfoJson { get; }

        /// <summary>
        /// Creates an engine from model bytes (.bin.xz or raw .bin). Bytes are copied.
        /// maxDecompressedBytes = 0 uses the library default.
        /// Throws <see cref="MecariModelException"/> on rejected models.
        /// </summary>
        IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes);

        /// <summary>Mecari input normalization (NormalizeAndRewrite).</summary>
        string Normalize(string text, bool forBraille);

        /// <summary>Official mora split (non-mora characters become individual code points).</summary>
        IReadOnlyList<string> SplitMoras(string pron);

        int CountMoras(string pron);

        bool IsSpecialPron(string pron);
    }

    /// <summary>
    /// A loaded model. Analyze/GetInfo may be called concurrently; Dispose waits for
    /// in-flight calls and must make later calls throw ObjectDisposedException.
    /// </summary>
    public interface IMecariEngineHandle : IDisposable
    {
        bool IsDisposed { get; }

        /// <summary>Raw JSON of mecari_engine_info_json.</summary>
        string InfoJson { get; }

        /// <summary>
        /// Raw ABI v1 analysis JSON (mecari_engine_analyze_json). Input is passed as
        /// UTF-8 with explicit byte length. Throws MecariAnalysisException on failure.
        /// </summary>
        string AnalyzeJson(string text);

        /// <summary>Same as AnalyzeJson but with caller-supplied UTF-8 bytes (allows invalid UTF-8 / embedded NUL tests).</summary>
        string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text);
    }
}
