#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari
{
    /// <summary>
    /// The official Mecari models of release <see cref="Release"/>
    /// (https://github.com/google/mecari/releases/tag/models-20261212, Apache-2.0).
    /// Sizes and SHA256 values match the release's SHA256SUMS.txt.
    /// </summary>
    public static class MecariModelCatalog
    {
        public const string Release = "models-20261212";

        /// <summary>Base URL of the release assets (ends with '/').</summary>
        public const string BaseUrl = "https://github.com/google/mecari/releases/download/" + Release + "/";

        private static readonly MecariModelSpec[] s_all =
        {
            Make(MecariModel.Readings, "readings", "mecari_readings.bin.xz", 14992092,
                "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca", MecariPronType.Readings, false, true),
            Make(MecariModel.ReadingsPitch, "readings_pitch", "mecari_readings_pitch.bin.xz", 25918132,
                "dfc832f0590f326f6d24915411004bd76af33cee17eac738635e97c1dd1bbfb8", MecariPronType.Readings, true, true),
            Make(MecariModel.Prons, "prons", "mecari_prons.bin.xz", 15010172,
                "c013b553e07ad08162434b6b8ae463d26247989891f819c89e9ad13f37e5bad5", MecariPronType.Prons, false, true),
            Make(MecariModel.PronsPitch, "prons_pitch", "mecari_prons_pitch.bin.xz", 25876900,
                "43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3", MecariPronType.Prons, true, true),
            Make(MecariModel.Tenji, "tenji", "mecari_tenji.bin.xz", 12631480,
                "f1babe0c5485d2df452e35390e4ceded6cd8b7457612b8beac3858b14745cb2e", MecariPronType.Tenji, false, false),
        };

        private static MecariModelSpec Make(MecariModel m, string name, string file, long size, string sha, MecariPronType pron, bool pitch, bool required) =>
            new MecariModelSpec(m, name, file, sha, size, BaseUrl + file, Release, pron, pitch, required);

        /// <summary>All official models (enum order).</summary>
        public static IReadOnlyList<MecariModelSpec> All => s_all;

        /// <summary>The required set (readings, readings_pitch, prons, prons_pitch).</summary>
        public static IReadOnlyList<MecariModelSpec> Required
        {
            get
            {
                var list = new List<MecariModelSpec>(4);
                foreach (var s in s_all) if (s.IsRequired) list.Add(s);
                return list;
            }
        }

        public static MecariModelSpec Get(MecariModel m)
        {
            int i = (int)m;
            if (i < 0 || i >= s_all.Length) throw new ArgumentOutOfRangeException(nameof(m), m, "Unknown MecariModel");
            return s_all[i];
        }

        /// <summary>
        /// Parses a model name. Accepts the key ("prons_pitch"), the enum name ("PronsPitch"),
        /// hyphenated keys ("prons-pitch") and release file names ("mecari_prons_pitch.bin.xz",
        /// "mecari_prons_pitch.bin"). Case-insensitive.
        /// </summary>
        public static bool TryParseName(string name, out MecariModel m)
        {
            m = default;
            if (string.IsNullOrWhiteSpace(name)) return false;
            string n = name.Trim().ToLowerInvariant().Replace('-', '_');
            if (n.EndsWith(".xz", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 3);
            if (n.EndsWith(".bin", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 4);
            if (n.StartsWith("mecari_", StringComparison.Ordinal)) n = n.Substring(7);
            foreach (var s in s_all)
            {
                if (n == s.Name || n == s.Model.ToString().ToLowerInvariant())
                {
                    m = s.Model;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Finds the official spec whose <see cref="MecariModelSpec.FileName"/> equals the file name part of <paramref name="pathOrFileName"/>.</summary>
        public static bool TryGetByFileName(string pathOrFileName, out MecariModelSpec spec)
        {
            spec = null!;
            if (string.IsNullOrEmpty(pathOrFileName)) return false;
            string file = System.IO.Path.GetFileName(pathOrFileName);
            foreach (var s in s_all)
            {
                if (string.Equals(s.FileName, file, StringComparison.OrdinalIgnoreCase))
                {
                    spec = s;
                    return true;
                }
            }
            return false;
        }
    }
}
