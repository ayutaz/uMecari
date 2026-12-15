#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari.Phonemes
{
    /// <summary>
    /// piper-plus Private Use Area encoding of multi-character Japanese tokens.
    /// Table: piper-plus <c>docs/api-reference/phoneme-mapping.md</c> "日本語 (JA) — 29エントリ"
    /// (canonical data <c>src/python/g2p/piper_plus_g2p/data/pua.json</c>), commit fdc3603.
    /// The code points are baked into trained models; never change them.
    /// </summary>
    public static class MecariPhonemeEncoding
    {
        private static readonly Dictionary<string, char> ToPua = new Dictionary<string, char>(StringComparer.Ordinal)
        {
            { "a:", '' }, { "i:", '' }, { "u:", '' }, { "e:", '' }, { "o:", '' },
            { "cl", '' }, { "ky", '' }, { "kw", '' }, { "gy", '' }, { "gw", '' },
            { "ty", '' }, { "dy", '' }, { "py", '' }, { "by", '' }, { "ch", '' },
            { "ts", '' }, { "sh", '' }, { "zy", '' }, { "hy", '' }, { "ny", '' },
            { "my", '' }, { "ry", '' }, { "?!", '' }, { "?.", '' }, { "?~", '' },
            { "N_m", '' }, { "N_n", '' }, { "N_ng", '' }, { "N_uvular", '' },
        };

        private static readonly Dictionary<char, string> FromPua = BuildReverse();

        private static Dictionary<char, string> BuildReverse()
        {
            var d = new Dictionary<char, string>();
            foreach (var kv in ToPua) d[kv.Value] = kv.Key;
            return d;
        }

        /// <summary>The PUA string for a multi-character token, or the token itself when it has no PUA code.</summary>
        public static string Encode(string token)
        {
            if (token is null) throw new ArgumentNullException(nameof(token));
            return ToPua.TryGetValue(token, out var c) ? c.ToString() : token;
        }

        /// <summary>Encodes every token (see <see cref="Encode(string)"/>).</summary>
        public static IReadOnlyList<string> Encode(IReadOnlyList<string> tokens)
        {
            if (tokens is null) throw new ArgumentNullException(nameof(tokens));
            var r = new string[tokens.Count];
            for (int i = 0; i < r.Length; i++) r[i] = Encode(tokens[i]);
            return r;
        }

        /// <summary>The original token for a single PUA character, or the input unchanged.</summary>
        public static string Decode(string token)
        {
            if (token is null) throw new ArgumentNullException(nameof(token));
            return token.Length == 1 && FromPua.TryGetValue(token[0], out var s) ? s : token;
        }

        /// <summary>True when <paramref name="token"/> has a piper-plus PUA code point.</summary>
        public static bool HasPuaCode(string token) => token != null && ToPua.ContainsKey(token);
    }
}
