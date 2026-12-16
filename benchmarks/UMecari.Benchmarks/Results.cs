#nullable enable
using System.Collections.Generic;

namespace UMecari.Benchmarks
{
    // Result types; serialized as snake_case JSON (schema "umecari-bench/1").

    internal sealed class BenchRun
    {
        public string Schema { get; set; } = "umecari-bench/1";
        public string Platform { get; set; } = "";
        public string DateUtc { get; set; } = "";
        public MachineInfo Machine { get; set; } = new MachineInfo();
        public RunOptions Options { get; set; } = new RunOptions();
        public NativeInfo Native { get; set; } = new NativeInfo();
        public SizeInfo Sizes { get; set; } = new SizeInfo();
        public List<ModelResult> Models { get; set; } = new List<ModelResult>();
    }

    internal sealed class RunOptions
    {
        public int Iterations { get; set; }
        public int WarmupPasses { get; set; }
        public bool Quick { get; set; }
        /// <summary>Free-form label of the run (--tag), e.g. a round number of run_local_formal.sh.</summary>
        public string? Tag { get; set; }
        public int[] Concurrency { get; set; } = new int[0];
        public string Corpus { get; set; } = "";
        public int CorpusSentences { get; set; }
        public long CorpusUtf8Bytes { get; set; }
    }

    internal sealed class NativeInfo
    {
        public string Library { get; set; } = "";
        public long? LibraryBytes { get; set; }
        public double LoadMs { get; set; }
        public long RssDeltaKb { get; set; }
        public uint? AbiVersion { get; set; }
        /// <summary>mecari_build_info() of the loaded library (includes pymecari_native_version).</summary>
        public string? BuildInfo { get; set; }
        /// <summary>SHA-256 of the library file that was benchmarked.</summary>
        public string? LibrarySha256 { get; set; }
        /// <summary>pymecari commit from build_info.json next to the library (written by scripts/build_native.sh), if present.</summary>
        public string? PymecariCommit { get; set; }
        /// <summary>google/mecari commit from build_info.json next to the library, if present.</summary>
        public string? UpstreamCommit { get; set; }
        /// <summary>pymecari commit pinned in native/upstream/PYMECARI of the checkout the benchmark ran from.</summary>
        public string? RepoPin { get; set; }
    }

    internal sealed class SizeInfo
    {
        public Dictionary<string, long> ModelFileBytes { get; set; } = new Dictionary<string, long>();
        public Dictionary<string, long> ModelDecompressedBytes { get; set; } = new Dictionary<string, long>();
        public long? PackageBytesWithoutPlugins { get; set; }
        public long? PackageBytesWithPlugins { get; set; }
        public int? PackageFiles { get; set; }
        public Dictionary<string, long> PluginBytesByPlatform { get; set; } = new Dictionary<string, long>();
    }

    internal sealed class LatencyStats
    {
        public double P50 { get; set; }
        public double P95 { get; set; }
        public double P99 { get; set; }
        public double Mean { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
    }

    internal sealed class MemorySnapshot
    {
        public long WorkingSetKb { get; set; }
        public long? PsRssKb { get; set; }
        public long ManagedHeapKb { get; set; }
    }

    internal sealed class IsolatedMemory
    {
        public long BeforeInitKb { get; set; }
        public long AfterInitKb { get; set; }
        public long AfterFirstPassKb { get; set; }
        public long AfterDisposeKb { get; set; }
        public long InitDeltaKb => AfterInitKb - BeforeInitKb;
    }

    internal sealed class AllocInfo
    {
        public double BytesPerCall { get; set; }
        public double BytesPerInputChar { get; set; }
        public int Gen0Collections { get; set; }
        public int Gen1Collections { get; set; }
        public int Gen2Collections { get; set; }
    }

    internal sealed class ScalingPoint
    {
        public int Workers { get; set; }
        public int Calls { get; set; }
        public int Runs { get; set; }
        /// <summary>Fastest of <see cref="Runs"/> runs.</summary>
        public double WallMs { get; set; }
        public double MedianWallMs { get; set; }
        public double SentencesPerSecond { get; set; }
        public double MedianSentencesPerSecond { get; set; }
        public double Speedup { get; set; }
        public double Efficiency { get; set; }
    }

    internal sealed class CategoryStat
    {
        public string Category { get; set; } = "";
        public int Sentences { get; set; }
        public double P50Us { get; set; }
        public double MeanUs { get; set; }
    }

    internal sealed class ModelResult
    {
        public string Model { get; set; } = "";
        public string? Skipped { get; set; }
        public string? PronType { get; set; }
        public bool HasPitchAccent { get; set; }
        public long ModelFileBytes { get; set; }
        public double FileReadMs { get; set; }
        public double InitMs { get; set; }
        public double FirstCallMs { get; set; }
        public MemorySnapshot? MemoryBeforeInit { get; set; }
        public MemorySnapshot? MemoryAfterInit { get; set; }
        public MemorySnapshot? MemoryAfterRun { get; set; }
        public MemorySnapshot? MemoryAfterDispose { get; set; }
        public long EngineRssDeltaKb { get; set; }
        /// <summary>RSS measured in a fresh child process (no allocator reuse from earlier models).</summary>
        public IsolatedMemory? IsolatedMemory { get; set; }
        public long EngineNativeDeltaKb { get; set; }
        public int MeasuredCalls { get; set; }
        public int Errors { get; set; }
        public double LoadAvg1mBefore { get; set; }
        /// <summary>MecariAnalyzer.Analyze (P/Invoke + JSON parse + result objects), wall clock.</summary>
        public LatencyStats? LatencyUs { get; set; }
        /// <summary>Same calls, thread CPU time (robust against a busy machine).</summary>
        public LatencyStats? CpuUs { get; set; }
        public double SingleThreadSentencesPerSecond { get; set; }
        /// <summary>IMecariEngineHandle.AnalyzeJson only (P/Invoke + UTF-8 marshalling; no parse).</summary>
        public LatencyStats? RawJsonLatencyUs { get; set; }
        public LatencyStats? RawJsonCpuUs { get; set; }
        public AllocInfo? AllocAnalyze { get; set; }
        public AllocInfo? AllocRawJson { get; set; }
        public double TokensPerSentence { get; set; }
        public List<CategoryStat> Categories { get; set; } = new List<CategoryStat>();
        public List<ScalingPoint> BatchAsync { get; set; } = new List<ScalingPoint>();
        public List<ScalingPoint> Threads { get; set; } = new List<ScalingPoint>();
    }
}
