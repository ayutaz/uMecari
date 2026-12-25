# uMecari internal contract (cross-team)

This file fixes names/signatures shared between work streams. Change it only together
with every user of the changed item.

## Assemblies

| Assembly | Folder | Unity deps | Notes |
|---|---|---|---|
| `UMecari.Core` | `Packages/com.ayutaz.umecari/Runtime/Core/` | none (`noEngineReferences`) | Compiled by `tests/dotnet` too. C# 9, `#nullable enable` in each file. No LINQ-heavy reflection, no `System.Text.Json`, no `dynamic`. |
| `UMecari.Runtime` | `Packages/com.ayutaz.umecari/Runtime/Unity/` (+ `Runtime/Plugins/`) | UnityEngine | Unity glue: UnityWebRequest download, StreamingAssets, persistentDataPath, lifecycle, WebGL backend glue. References `UMecari.Core`. |
| `UMecari.Editor` | `Packages/com.ayutaz.umecari/Editor/` | UnityEditor | Windows under `Tools > uMecari`. |
| `UMecari.Tests.Editor` / `UMecari.Tests.Runtime` | `Packages/com.ayutaz.umecari/Tests/{Editor,Runtime}/` | UTF | |

Namespaces: public API in `UMecari`; backends in `UMecari.Backend`; P/Invoke in
`UMecari.Interop` (internal where possible); phonemes in `UMecari.Phonemes`;
Unity glue in `UMecari.Unity`; editor in `UMecari.Editor`.

## Folder ownership inside Runtime/Core

| Folder | Content |
|---|---|
| `Types/` | Result/data types + exceptions (fixed; see files) |
| `Backend/` | `IMecariBackend`, `IMecariEngineHandle` (fixed), `MockBackend`, `MecariBackends` (selection/registration) |
| `Interop/` | `NativeMethods` (P/Invoke), `MecariEngineSafeHandle`, `NativeBackend`, `NativeLibrary` resolution |
| `Json/` | Minimal IL2CPP-safe JSON reader + ABI v1 parser → `MecariAnalysisResult` (incl. accent phrase builder) |
| `Text/` | `Utf8Offsets` (UTF-8 byte ↔ UTF-16 index), `MecariKana` (ToKatakana/ToHiragana) |
| `Api/` | `MecariAnalyzer`, `MecariSettings`, `MecariRuntime` |
| `Models/` | `MecariModelSpec`, `MecariModelCatalog`, `MecariModelManager`, downloader abstraction |
| `Phonemes/` | `MecariPhonemizer`, kana→phoneme tables, prosody (A1/A2/A3, piper-plus symbols) |

## Shared signatures

```csharp
namespace UMecari
{
    // Api/
    public sealed class MecariSettings
    {
        public ulong MaxDecompressedBytes { get; set; }      // 0 = native default (512 MiB)
        public bool KeepRawJson { get; set; }                // default false
        public int DefaultMaxConcurrency { get; set; }       // default Environment.ProcessorCount
        public Backend.IMecariBackend? Backend { get; set; } // null = MecariBackends.Default
        public MecariModelManager? ModelManager { get; set; } // null = MecariModelManager.Default
    }

    public sealed class MecariAnalyzer : System.IDisposable
    {
        public static System.Threading.Tasks.Task<MecariAnalyzer> CreateAsync(MecariModel model, MecariSettings? settings = null, System.IProgress<MecariDownloadProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default);
        public static System.Threading.Tasks.Task<MecariAnalyzer> CreateFromFileAsync(string path, MecariSettings? settings = null, System.Threading.CancellationToken cancellationToken = default);
        public static MecariAnalyzer CreateFromFile(string path, MecariSettings? settings = null);
        public static MecariAnalyzer CreateFromBytes(byte[] modelBytes, MecariSettings? settings = null, string? modelName = null);
        public static MecariAnalyzer CreateFromBytes(System.ReadOnlySpan<byte> modelBytes, MecariSettings? settings = null, string? modelName = null);
        public MecariModelInfo ModelInfo { get; }
        public Backend.IMecariBackend Backend { get; }
        public bool IsDisposed { get; }
        public MecariAnalysisResult Analyze(string text);
        public System.Threading.Tasks.Task<MecariAnalysisResult> AnalyzeAsync(string text, System.Threading.CancellationToken cancellationToken = default);
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<MecariAnalysisResult>> AnalyzeBatchAsync(System.Collections.Generic.IEnumerable<string> texts, int maxConcurrency = 0, System.IProgress<MecariBatchProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default);
        public void Dispose();
    }
    public readonly struct MecariBatchProgress { public int Completed { get; } public int Total { get; } }

    public static class MecariRuntime
    {
        public static void ShutdownAll();  // disposes every live MecariAnalyzer (domain reload / quit)
        public static int LiveAnalyzerCount { get; }
    }

    // Models/
    public sealed class MecariModelSpec   // Model, Name ("prons_pitch"), FileName, Sha256, SizeBytes, Url, Release, PronType, HasPitchAccent, IsRequired
    public static class MecariModelCatalog { public const string Release = "models-20261212"; public static MecariModelSpec Get(MecariModel m); public static System.Collections.Generic.IReadOnlyList<MecariModelSpec> All { get; } public static bool TryParseName(string name, out MecariModel m); }
    public readonly struct MecariDownloadProgress { public MecariModel Model { get; } public long BytesReceived { get; } public long? TotalBytes { get; } public double? Fraction { get; } }
    public interface IMecariModelDownloader { System.Threading.Tasks.Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, System.IProgress<long>? bytesProgress, System.Threading.CancellationToken ct); }
    public sealed class MecariModelManager
    {
        public static MecariModelManager Default { get; set; }    // Core default: per-user cache dir; Unity layer replaces with persistentDataPath at startup
        public MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader = null);
        public string CacheDirectory { get; }
        public bool OfflineMode { get; set; }                     // also env UMECARI_OFFLINE=1
        public int MaxRetries { get; set; }
        public string GetModelPath(MecariModel model);
        public bool IsCached(MecariModel model);                  // file exists with expected size (cheap)
        public System.Threading.Tasks.Task<string> EnsureModelAsync(MecariModel model, System.IProgress<MecariDownloadProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default);
        public System.Threading.Tasks.Task<string> DownloadAsync(MecariModel model, bool force = false, System.IProgress<MecariDownloadProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default);
        public System.Threading.Tasks.Task<bool> VerifyAsync(MecariModel model, System.Threading.CancellationToken cancellationToken = default);
        public bool Delete(MecariModel model);                       // waits up to LockTimeout; not on the main thread
        public bool Delete(MecariModel model, TimeSpan lockTimeout); // TimeSpan.Zero: never blocks, throws Busy
        public static string ComputeSha256(System.IO.Stream stream);
    }

    // Text/
    public static class MecariKana { public static string ToKatakana(string s); public static string ToHiragana(string s); }
}
namespace UMecari.Phonemes
{
    public static class MecariPhonemizer
    {
        public static System.Collections.Generic.IReadOnlyList<string> ToPhonemes(MecariAnalysisResult result);
        public static System.Collections.Generic.IReadOnlyList<string> KanaToPhonemes(string kana);
        public static System.Collections.Generic.IReadOnlyList<string> ToProsodySymbols(MecariAnalysisResult result);
    }
}
```

## Native

- Library name for P/Invoke: `"mecari_capi"` (Windows `mecari_capi.dll`, Linux/Android `libmecari_capi.so`, macOS `libmecari_capi.dylib`); iOS uses `"__Internal"` (static link), selected with `#if UNITY_IOS && !UNITY_EDITOR`.
- Env var `UMECARI_NATIVE_LIB`: absolute path of the library (dotnet tests; uses `NativeLibrary.SetDllImportResolver` only when available, i.e. not in Unity).
- C ABI header (source of truth): `native/include/mecari_capi/mecari_capi.h` (copy of pymecari `native/include/pymecari/mecari_capi.h` at the pin in `native/upstream/PYMECARI`, ABI v1).
- The native library is built from **pymecari's** C ABI implementation (no uMecari C++): `scripts/build_native.sh <label>` → pymecari `scripts/build_native.py` at the pinned commit. Smoke: `scripts/smoke_native.sh <dir> <model>` (exports + `scripts/compat/smoke.py`).
- Accent semantics (pymecari 5749f58): part `accent_type` = nucleus position within the part (1-based), 0 = no nucleus in this part; phrase nucleus = mora offset of that part in the phrase + its accent_type; no nucleus in the phrase = 0 (heiban). `is_special`: ∅ * sil sil-s/m/l.
- Unknown accent (uMecari rule, deviates from pymecari; see docs/PHONEMES.md): a phrase whose non-special parts all have `has_accent=false`, or that contains such a part before any nucleus was found, has `AccentType == null` (never 0). `MecariMoraProsody.HasAccentInfo` is false for its moras and no `[` / `]` marks are emitted.
- Built library is placed by `scripts/build_native.sh` into `build/native/<platform>/` and copied (with its PluginImporter .meta from `native/unity-meta/`) into `Packages/com.ayutaz.umecari/Runtime/Plugins/<platform>/` by `scripts/install_native.sh` (gitignored on develop; release builds publish them).
  Platform dirs: `Windows/x86_64`, `Linux/x86_64`, `macOS` (universal or arm64), `Android/arm64-v8a`, `iOS`, `WebGL`.

## Tests

- `tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj` (net8.0, NUnit, LangVersion 9) compiles every `.cs` under `Runtime/Core/**` and its own tests. Subfolders per stream: `Json/`, `Api/`, `Interop/`, `Text/`, `Models/`, `Phonemes/`, `Backend/`.
- Golden data: `tests/golden/` (JSON lines produced by the real native library; never by MockBackend).
- MockBackend is test-only: `IsRealInference == false`, readings are deterministic fake kana, and it must never be selected implicitly.

## Development boundary

The shipping ABI, `MecariModel` and `MecariPronType` values remain fixed. Extended methods are available only on compatible dynamic libraries. Unsupported calls fail explicitly. [Function ownership and model boundaries](UPSTREAM_COVERAGE.md) and [Scenario schema](../../Packages/com.ayutaz.umecari/Documentation~/scenario.md) describe the experimental contracts.
