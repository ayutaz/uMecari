#nullable enable
namespace UMecari
{
    /// <summary>Progress of a model download.</summary>
    public readonly struct MecariDownloadProgress
    {
        public MecariDownloadProgress(MecariModel model, long bytesReceived, long? totalBytes)
        {
            Model = model;
            BytesReceived = bytesReceived;
            TotalBytes = totalBytes;
        }

        public MecariModel Model { get; }

        /// <summary>Bytes present in the partial file so far (includes resumed bytes).</summary>
        public long BytesReceived { get; }

        /// <summary>Expected total size when known.</summary>
        public long? TotalBytes { get; }

        /// <summary>0..1 when <see cref="TotalBytes"/> is known, else null.</summary>
        public double? Fraction
        {
            get
            {
                if (TotalBytes is long t && t > 0)
                {
                    double f = (double)BytesReceived / t;
                    return f < 0 ? 0 : f > 1 ? 1 : f;
                }
                return null;
            }
        }

        public override string ToString() =>
            TotalBytes is long t ? $"{Model}: {BytesReceived}/{t}" : $"{Model}: {BytesReceived}";
    }
}
