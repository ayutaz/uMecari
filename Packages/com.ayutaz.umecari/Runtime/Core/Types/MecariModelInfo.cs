#nullable enable
namespace UMecari
{
    /// <summary>Information about the model that produced a result.</summary>
    public sealed class MecariModelInfo
    {
        public MecariModelInfo(
            string? name,
            string? release,
            string? sha256,
            string? path,
            MecariPronType pronType,
            MecariModelKind modelKind,
            bool hasPitchAccent)
        {
            Name = name; Release = release; Sha256 = sha256; Path = path;
            PronType = pronType; ModelKind = modelKind; HasPitchAccent = hasPitchAccent;
        }

        /// <summary>Model key such as "prons_pitch", or null for custom bytes.</summary>
        public string? Name { get; }
        /// <summary>Upstream model release, e.g. "models-20261212".</summary>
        public string? Release { get; }
        /// <summary>SHA256 (lower-case hex) of the model file when known.</summary>
        public string? Sha256 { get; }
        /// <summary>Path of the loaded file when loaded from a file.</summary>
        public string? Path { get; }
        /// <summary>Reported by the native library (<c>mecari_engine_info_json</c>).</summary>
        public MecariPronType PronType { get; }
        public MecariModelKind ModelKind { get; }
        public bool HasPitchAccent { get; }

        public override string ToString() => $"{Name ?? "(custom)"} [{PronType}, pitch={HasPitchAccent}]";
    }
}
