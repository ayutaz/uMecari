#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UMecari.Tests.Json
{
    /// <summary>Hand-written ABI v1 JSON for parser tests (byte offsets computed from UTF-16 spans).</summary>
    internal sealed class AbiJsonBuilder
    {
        internal sealed class Part
        {
            public string Pron = "";
            public bool Special, Foreign, HasAccent, PhraseStart;
            public int? AccentType;
            public bool OmitAccentType;
        }

        internal sealed class Tok
        {
            public int Start, End, NStart, NEnd;
            public long? OB, OE, NB, NE; // raw overrides
            public string? Surface;      // override
            public bool Semiotic;
            public string? SemioticType;
            public List<Part> Parts = new List<Part>();
        }

        private readonly string _text;
        private readonly string _norm;
        private readonly bool _pitch;
        private readonly List<Tok> _tokens = new List<Tok>();
        public bool UnknownFields = true;

        public AbiJsonBuilder(string text, string? normalized = null, bool pitch = true)
        {
            _text = text; _norm = normalized ?? text; _pitch = pitch;
        }

        public Tok Token(int start, int end, params Part[] parts) => Token(start, end, start, end, parts);

        public Tok Token(int start, int end, int nStart, int nEnd, params Part[] parts)
        {
            var t = new Tok { Start = start, End = end, NStart = nStart, NEnd = nEnd };
            t.Parts.AddRange(parts);
            _tokens.Add(t);
            return t;
        }

        public static Part P(string pron, bool phraseStart = false, int? accent = 0, bool hasAccent = true)
            => new Part { Pron = pron, PhraseStart = phraseStart, AccentType = accent, HasAccent = hasAccent };

        public static Part S(string pron = "∅") => new Part { Pron = pron, Special = true };

        private static int B(string s, int i) => Encoding.UTF8.GetByteCount(s.Substring(0, i));

        public string Build()
        {
            var sb = new StringBuilder("{");
            if (UnknownFields) sb.Append("\"zzz_top\":{\"a\":[1,\"]\"]},");
            sb.Append("\"normalized_text\":"); Str(sb, _norm);
            sb.Append(",\"has_normalization_changes\":").Append(_text != _norm ? "true" : "false");
            sb.Append(",\"has_pitch_accent\":").Append(_pitch ? "true" : "false");
            sb.Append(",\"trailing_whitespace\":\"IGNORED\"");
            sb.Append(",\"tokens\":[");
            for (int i = 0; i < _tokens.Count; i++)
            {
                var t = _tokens[i];
                if (i > 0) sb.Append(',');
                sb.Append('{');
                if (UnknownFields) sb.Append("\"zzz_tok\":[{}],");
                sb.Append("\"surface\":"); Str(sb, t.Surface ?? _text.Substring(t.Start, t.End - t.Start));
                sb.Append(",\"normalized_surface\":"); Str(sb, _norm.Substring(t.NStart, t.NEnd - t.NStart));
                sb.Append(",\"leading_whitespace\":\"ignored\"");
                sb.Append(",\"orig_byte_begin\":").Append(N(t.OB ?? B(_text, t.Start)));
                sb.Append(",\"orig_byte_end\":").Append(N(t.OE ?? B(_text, t.End)));
                sb.Append(",\"norm_byte_begin\":").Append(N(t.NB ?? B(_norm, t.NStart)));
                sb.Append(",\"norm_byte_end\":").Append(N(t.NE ?? B(_norm, t.NEnd)));
                sb.Append(",\"is_semiotic\":").Append(t.Semiotic ? "true" : "false");
                sb.Append(",\"semiotic_type\":");
                if (t.SemioticType == null) sb.Append("null"); else Str(sb, t.SemioticType);
                sb.Append(",\"pron_parts\":[");
                for (int j = 0; j < t.Parts.Count; j++)
                {
                    var p = t.Parts[j];
                    if (j > 0) sb.Append(',');
                    sb.Append("{\"pron\":"); Str(sb, p.Pron);
                    sb.Append(",\"is_special\":").Append(p.Special ? "true" : "false");
                    sb.Append(",\"is_foreign_script\":").Append(p.Foreign ? "true" : "false");
                    bool ha = _pitch && p.HasAccent && !p.Special;
                    sb.Append(",\"has_accent\":").Append(ha ? "true" : "false");
                    sb.Append(",\"phrase_start\":").Append(ha && p.PhraseStart ? "true" : "false");
                    if (!p.OmitAccentType)
                    {
                        sb.Append(",\"accent_type\":");
                        if (p.AccentType.HasValue) sb.Append(N(p.AccentType.Value)); else sb.Append("null");
                    }
                    if (UnknownFields) sb.Append(",\"zzz_part\":-1.5e3");
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }
}
