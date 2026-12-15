#nullable enable
using System;

namespace UMecari
{
    /// <summary>
    /// Describes one downloadable model file: where it lives, how large it is and its SHA256.
    /// Official specs come from <see cref="MecariModelCatalog"/>; custom specs (mirrors, private
    /// re-hosting, tests) can be created with the public constructor or <see cref="WithUrl"/>.
    /// </summary>
    public sealed class MecariModelSpec
    {
        public MecariModelSpec(
            MecariModel model,
            string name,
            string fileName,
            string sha256,
            long sizeBytes,
            string url,
            string release,
            MecariPronType pronType,
            bool hasPitchAccent,
            bool isRequired)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("name must not be empty", nameof(name));
            if (string.IsNullOrEmpty(fileName)) throw new ArgumentException("fileName must not be empty", nameof(fileName));
            if (!IsSafePathSegment(fileName))
                throw new ArgumentException("fileName must be a plain file name (no separators, ':', '..', control or reserved characters)", nameof(fileName));
            if (string.IsNullOrEmpty(release)) throw new ArgumentException("release must not be empty", nameof(release));
            if (!IsSafePathSegment(release))
                throw new ArgumentException("release must be a plain directory name (no separators, ':', '..', control or reserved characters)", nameof(release));
            if (sizeBytes <= 0) throw new ArgumentOutOfRangeException(nameof(sizeBytes), "sizeBytes must be positive");
            if (url is null) throw new ArgumentNullException(nameof(url));
            Sha256 = NormalizeSha256(sha256 ?? throw new ArgumentNullException(nameof(sha256)));
            Model = model;
            Name = name;
            FileName = fileName;
            SizeBytes = sizeBytes;
            Url = url;
            Release = release;
            PronType = pronType;
            HasPitchAccent = hasPitchAccent;
            IsRequired = isRequired;
        }

        public MecariModel Model { get; }

        /// <summary>Model key, e.g. "prons_pitch".</summary>
        public string Name { get; }

        /// <summary>File name inside the release, e.g. "mecari_prons_pitch.bin.xz".</summary>
        public string FileName { get; }

        /// <summary>Expected SHA256 of the file (lower-case hex, 64 chars).</summary>
        public string Sha256 { get; }

        /// <summary>Expected file size in bytes.</summary>
        public long SizeBytes { get; }

        /// <summary>Download URL.</summary>
        public string Url { get; }

        /// <summary>Upstream release tag, e.g. "models-20261212". Also the cache sub-directory.</summary>
        public string Release { get; }

        public MecariPronType PronType { get; }

        public bool HasPitchAccent { get; }

        /// <summary>Part of the required model set (everything except tenji).</summary>
        public bool IsRequired { get; }

        /// <summary>Same spec with a different download URL (e.g. a mirror). Integrity data is kept.</summary>
        public MecariModelSpec WithUrl(string url) =>
            new MecariModelSpec(Model, Name, FileName, Sha256, SizeBytes, url, Release, PronType, HasPitchAccent, IsRequired);

        /// <summary>Builds the <see cref="MecariModelInfo"/> for a model loaded from this spec.</summary>
        public MecariModelInfo ToModelInfo(string? path, MecariModelKind kind = MecariModelKind.Unknown) =>
            new MecariModelInfo(Name, Release, Sha256, path, PronType,
                kind != MecariModelKind.Unknown ? kind : (HasPitchAccent ? MecariModelKind.LinearAccent : MecariModelKind.LinearPronOnly),
                HasPitchAccent);

        public override string ToString() => $"{Name} ({FileName}, {SizeBytes} bytes, {Release})";

        // Characters invalid in a Windows file name, checked on every OS so that a spec is valid
        // (and stays inside the cache directory) on every platform. ':' also blocks drive-relative
        // paths such as "C:" / "C:x" and NTFS alternate data streams.
        private static readonly char[] s_reservedChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

        /// <summary>
        /// True when <paramref name="segment"/> is a single, non-rooted path component that
        /// <see cref="System.IO.Path.Combine(string, string)"/> keeps under its base directory.
        /// </summary>
        internal static bool IsSafePathSegment(string segment)
        {
            if (string.IsNullOrEmpty(segment) || segment == "." || segment == "..") return false;
            if (segment.IndexOfAny(s_reservedChars) >= 0) return false;
            if (segment.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return false;
            foreach (char c in segment)
            {
                if (c < 32) return false;
            }
            return !System.IO.Path.IsPathRooted(segment);
        }

        internal static string NormalizeSha256(string sha256)
        {
            if (sha256.Length != 64) throw new ArgumentException("sha256 must be 64 hex characters", nameof(sha256));
            var chars = new char[64];
            for (int i = 0; i < 64; i++)
            {
                char c = sha256[i];
                if (c >= '0' && c <= '9' || c >= 'a' && c <= 'f') chars[i] = c;
                else if (c >= 'A' && c <= 'F') chars[i] = (char)(c + 32);
                else throw new ArgumentException("sha256 must be hex", nameof(sha256));
            }
            return new string(chars);
        }
    }
}
