#nullable enable
using System;

namespace UMecari
{
    /// <summary>Options for creating a <see cref="MecariAnalyzer"/>.</summary>
    public sealed class MecariSettings
    {
        /// <summary>Upper bound of the decompressed model size in bytes. 0 = native default (512 MiB).</summary>
        public ulong MaxDecompressedBytes { get; set; }

        /// <summary>Keep the raw native JSON in <see cref="MecariAnalysisResult.RawJson"/> (default false).</summary>
        public bool KeepRawJson { get; set; }

        /// <summary>Default parallelism of <see cref="MecariAnalyzer.AnalyzeBatchAsync"/> (default <see cref="Environment.ProcessorCount"/>).</summary>
        public int DefaultMaxConcurrency { get; set; } = Environment.ProcessorCount;

        /// <summary>Backend to use; null = <see cref="Backend.MecariBackends.Default"/>.</summary>
        public Backend.IMecariBackend? Backend { get; set; }

        /// <summary>Model manager used by <see cref="MecariAnalyzer.CreateAsync"/>; null = <see cref="MecariModelManager.Default"/>.</summary>
        public MecariModelManager? ModelManager { get; set; }

        /// <summary>Shallow copy.</summary>
        public MecariSettings Clone() => (MecariSettings)MemberwiseClone();
    }

    /// <summary>Progress of <see cref="MecariAnalyzer.AnalyzeBatchAsync"/>.</summary>
    public readonly struct MecariBatchProgress
    {
        public MecariBatchProgress(int completed, int total) { Completed = completed; Total = total; }

        /// <summary>Number of finished items.</summary>
        public int Completed { get; }

        /// <summary>Number of items in the batch.</summary>
        public int Total { get; }

        public override string ToString() => $"{Completed}/{Total}";
    }
}
