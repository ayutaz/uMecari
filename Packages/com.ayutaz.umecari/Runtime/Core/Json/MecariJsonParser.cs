#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using UMecari.Backend;
using UMecari.Text;

namespace UMecari.Json
{
    /// <summary>Parsed <c>mecari_engine_info_json</c>.</summary>
    public readonly struct MecariEngineInfo
    {
        public MecariEngineInfo(bool hasPitchAccent, MecariPronType pronType, MecariModelKind modelKind)
        {
            HasPitchAccent = hasPitchAccent; PronType = pronType; ModelKind = modelKind;
        }
        public bool HasPitchAccent { get; }
        public MecariPronType PronType { get; }
        public MecariModelKind ModelKind { get; }
    }

    /// <summary>Parsed <c>mecari_build_info</c> (all fields optional).</summary>
    public sealed class MecariBuildInfo
    {
        public MecariBuildInfo(long? abiVersion, string? nativeVersion, string? upstreamCommit, string? compiler, IReadOnlyDictionary<string, object?> fields)
        {
            AbiVersion = abiVersion; NativeVersion = nativeVersion; UpstreamCommit = upstreamCommit; Compiler = compiler; Fields = fields;
        }
        public long? AbiVersion { get; }
        /// <summary>Version of the native wrapper (<c>pymecari_native_version</c> / <c>native_version</c>).</summary>
        public string? NativeVersion { get; }
        public string? UpstreamCommit { get; }
        public string? Compiler { get; }
        /// <summary>All top-level fields (string, long, double, bool, null, list, dictionary).</summary>
        public IReadOnlyDictionary<string, object?> Fields { get; }
    }

    /// <summary>
    /// Converts C ABI v1 JSON into uMecari result types. See
    /// <c>native/include/mecari_capi/mecari_capi.h</c> for the schema. Unknown fields are ignored.
    /// </summary>
    public static class MecariJsonParser
    {
        private static readonly IReadOnlyList<string> NoMoras = Array.Empty<string>();

        private sealed class RawPart
        {
            public string Pron = string.Empty;
            public bool IsSpecial, IsForeignScript, HasAccent, PhraseStart;
            // Missing field = 0, as pymecari _convert.py: int(raw.get("accent_type", 0)).
            public int? AccentType = 0;
        }

        private sealed class RawToken
        {
            public string? Surface, NormalizedSurface;
            public long OrigBegin = -1, OrigEnd = -1, NormBegin = -1, NormEnd = -1;
            public bool IsSemiotic;
            public string? SemioticType;
            public List<RawPart> Parts = new List<RawPart>();
        }

        /// <summary>Parses analysis JSON using <paramref name="backend"/> for mora splitting.</summary>
        public static MecariAnalysisResult ParseAnalysis(string json, string originalText, IMecariBackend backend, MecariModelInfo? model = null, bool keepRawJson = false)
        {
            if (backend == null) throw new ArgumentNullException(nameof(backend));
            return ParseAnalysis(json, originalText, backend.SplitMoras, model, keepRawJson);
        }

        /// <summary>
        /// Parses <c>mecari_engine_analyze_json</c> output for <paramref name="originalText"/>
        /// (the exact string whose UTF-8 encoding was analyzed).
        /// </summary>
        /// <param name="splitMoras">Mora splitter (official <c>SplitIntoMorasForRuby</c>); called once per distinct pron.</param>
        /// <param name="model">Model of the engine (from <c>mecari_engine_info_json</c>). Its
        /// <see cref="MecariModelInfo.HasPitchAccent"/> is used when the JSON has no <c>has_pitch_accent</c> field.</param>
        /// <exception cref="MecariAnalysisException">Malformed JSON or offsets inconsistent with the input.</exception>
        public static MecariAnalysisResult ParseAnalysis(string json, string originalText, Func<string, IReadOnlyList<string>> splitMoras, MecariModelInfo? model = null, bool keepRawJson = false)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (originalText == null) throw new ArgumentNullException(nameof(originalText));
            if (splitMoras == null) throw new ArgumentNullException(nameof(splitMoras));

            string? normalizedText = null;
            bool hasNormChanges = false;
            bool? hasPitchField = null;
            List<RawToken>? rawTokens = null;
            try
            {
                var r = new MecariJsonReader(json);
                r.ReadExpect(MecariJsonToken.StartObject);
                while (r.Read() && r.TokenType == MecariJsonToken.PropertyName)
                {
                    if (r.ValueEquals("normalized_text")) { r.Read(); normalizedText = r.GetString(); }
                    else if (r.ValueEquals("has_normalization_changes")) { r.Read(); hasNormChanges = r.GetBoolean(); }
                    else if (r.ValueEquals("has_pitch_accent")) { r.Read(); hasPitchField = r.GetBoolean(); }
                    else if (r.ValueEquals("tokens")) { rawTokens = ReadTokens(r); }
                    else r.Skip(); // includes trailing_whitespace: recomputed from offsets
                }
                if (r.TokenType != MecariJsonToken.EndObject) throw r.Error("Expected end of object");
                if (r.Read()) throw r.Error("Unexpected data after the JSON document");
            }
            catch (MecariJsonException e)
            {
                throw new MecariAnalysisException("Malformed analysis JSON from the native library: " + e.Message, MecariStatusCode.Internal, e);
            }
            if (normalizedText == null) throw Inconsistent("missing \"normalized_text\"");
            if (rawTokens == null) throw Inconsistent("missing \"tokens\"");
            // Missing field = the model's value (engine info), as pymecari _convert.py:
            // raw.get("has_pitch_accent", model.has_pitch_accent). false when no model info is given.
            bool hasPitch = hasPitchField ?? model?.HasPitchAccent ?? false;

            var orig = Utf8Offsets.Build(originalText);
            var norm = Utf8Offsets.Build(normalizedText);
            var moraCache = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

            var tokens = new MecariToken[rawTokens.Count];
            int prevEnd = 0;
            int prevNormEnd = 0;
            for (int ti = 0; ti < rawTokens.Count; ti++)
            {
                var rt = rawTokens[ti];
                if (rt.OrigBegin < 0 || rt.OrigEnd < 0 || rt.NormBegin < 0 || rt.NormEnd < 0)
                    throw Inconsistent($"token {ti} is missing byte offsets");
                if (rt.OrigBegin > rt.OrigEnd || rt.NormBegin > rt.NormEnd)
                    throw Inconsistent($"token {ti} has begin > end");
                if (!orig.TryToUtf16(rt.OrigBegin, out int start) || !orig.TryToUtf16(rt.OrigEnd, out int end))
                    throw Inconsistent($"token {ti} original byte range [{rt.OrigBegin},{rt.OrigEnd}) is outside the input ({orig.Utf8Length} bytes) or splits a character");
                if (!norm.TryToUtf16(rt.NormBegin, out int nStart) || !norm.TryToUtf16(rt.NormEnd, out int nEnd))
                    throw Inconsistent($"token {ti} normalized byte range [{rt.NormBegin},{rt.NormEnd}) is outside normalized_text ({norm.Utf8Length} bytes) or splits a character");
                if (start < prevEnd)
                    throw Inconsistent($"token {ti} overlaps the previous token");
                if (nStart < prevNormEnd)
                    throw Inconsistent($"token {ti} overlaps the previous token in normalized_text");

                string surface = originalText.Substring(start, end - start);
                if (rt.Surface != null && !orig.HasLoneSurrogates && !string.Equals(rt.Surface, surface, StringComparison.Ordinal))
                    throw Inconsistent($"token {ti} surface \"{rt.Surface}\" does not match the input slice \"{surface}\"");
                string normSurface = normalizedText.Substring(nStart, nEnd - nStart);
                string leading = originalText.Substring(prevEnd, start - prevEnd);

                var parts = new MecariPronPart[rt.Parts.Count];
                for (int pi = 0; pi < parts.Length; pi++)
                {
                    var rp = rt.Parts[pi];
                    IReadOnlyList<string> moras;
                    if (rp.IsSpecial || rp.Pron.Length == 0) moras = NoMoras;
                    else if (!moraCache.TryGetValue(rp.Pron, out moras!))
                    {
                        moras = splitMoras(rp.Pron) ?? NoMoras;
                        moraCache[rp.Pron] = moras;
                    }
                    bool hasAccent = rp.HasAccent && hasPitch;
                    if (hasAccent && !rp.AccentType.HasValue)
                        throw Inconsistent($"token {ti} part {pi} has has_accent=true but accent_type=null");
                    if (hasAccent && rp.AccentType!.Value < 0)
                        throw Inconsistent($"token {ti} part {pi} has a negative accent_type");
                    parts[pi] = new MecariPronPart(rp.Pron, moras, rp.IsSpecial, rp.IsForeignScript, hasAccent, hasAccent && rp.PhraseStart,
                        hasAccent ? rp.AccentType : null);
                }

                tokens[ti] = new MecariToken(ti, surface, normSurface, leading, start, end,
                    (int)rt.OrigBegin, (int)rt.OrigEnd, nStart, nEnd, (int)rt.NormBegin, (int)rt.NormEnd,
                    rt.IsSemiotic, rt.SemioticType, parts);
                prevEnd = end;
                prevNormEnd = nEnd;
            }

            string trailing = originalText.Substring(prevEnd);
            IReadOnlyList<MecariAccentPhrase> phrases = hasPitch
                ? BuildAccentPhrases(originalText, tokens)
                : Array.Empty<MecariAccentPhrase>();

            return new MecariAnalysisResult(originalText, normalizedText, hasNormChanges, hasPitch, trailing,
                tokens, phrases, model, keepRawJson ? json : null);
        }

        /// <summary>
        /// Groups the pron parts of <paramref name="tokens"/> into accent phrases.
        /// </summary>
        /// <remarks>
        /// Ported 1:1 from pymecari <c>src/pymecari/_convert.py</c> (<c>build_accent_phrases</c>,
        /// pymecari develop @ b481dc94; semantics documented in pymecari docs/API.md and
        /// docs/design/accent_semantics.md, commit 5749f58), which derives them from upstream Mecari:
        /// <list type="number">
        /// <item>A part with accent information (<c>has_accent</c>) and <c>phrase_start</c> opens a
        /// new phrase; a regular part with no open phrase opens one implicitly.</item>
        /// <item>Pause parts (pron starting with "sil", upstream <c>IsSilPron</c>) and the unknown
        /// pron "*" close the current phrase and belong to no phrase. Other special / empty parts
        /// ("∅") are ignored: they neither close nor join a phrase.</item>
        /// <item><c>PronPart.accent_type</c> is the nucleus position in moras WITHIN the part
        /// (1-based; 0 = no nucleus inside this part). Upstream allows at most one down-pitch per
        /// phrase (<c>mecari/pitch_accent/japanese_accent_state.h</c>), so the phrase nucleus =
        /// kana moras of the phrase before the part + the part's accent_type (first non-zero one,
        /// clamped to the part's kana mora count). Example: いき(0) まし(1) た(0) → 2 + 1 = 3
        /// (いきま＼した).</item>
        /// <item>No nucleus → 0 (heiban) when some part of the phrase has accent information,
        /// otherwise null (unknown; never 0).</item>
        /// <item>A regular part WITHOUT accent information that has kana moras, inside a phrase of a
        /// pitch-accent result (upstream gives <c>has_accent == false</c> e.g. for a part longer than its accent
        /// limit), makes the phrase null (unknown), unless the nucleus was already found in a part with accent
        /// information before it. A nucleus found only after such a part is not used (the unknown part could
        /// have held the first down-step). uMecari's proposal, adopted by pymecari in b481dc9 (before that,
        /// pymecari reported 0 or the later nucleus).</item>
        /// <item><see cref="MecariAccentPhrase.Moras"/> keeps kana moras only (what accent_type counts;
        /// upstream <c>IsKana</c>: first character is kana or "ー"); <see cref="MecariAccentPhrase.Pronunciation"/>
        /// is the concatenation of the parts' prons.</item>
        /// <item><see cref="MecariAccentPhrase.TokenIndices"/> is the contiguous token range from the first
        /// to the last token contributing a part. A token whose parts belong to two phrases is in both,
        /// so <see cref="MecariAccentPhrase.Start"/>/<see cref="MecariAccentPhrase.End"/> of neighbours can overlap.</item>
        /// </list>
        /// </remarks>
        public static IReadOnlyList<MecariAccentPhrase> BuildAccentPhrases(string originalText, IReadOnlyList<MecariToken> tokens)
        {
            if (originalText == null) throw new ArgumentNullException(nameof(originalText));
            if (tokens == null) throw new ArgumentNullException(nameof(tokens));
            var result = new List<MecariAccentPhrase>();
            PhraseBuilder? cur = null;
            for (int ti = 0; ti < tokens.Count; ti++)
            {
                var t = tokens[ti];
                for (int pi = 0; pi < t.PronParts.Count; pi++)
                {
                    var p = t.PronParts[pi];
                    if (IsPausePron(p.Pronunciation))
                    {
                        if (cur != null) result.Add(cur.Build(result.Count, originalText, tokens));
                        cur = null;
                        continue;
                    }
                    if (p.IsSpecial || p.Pronunciation.Length == 0 || p.Pronunciation == "∅") continue;
                    if (p.HasAccent && p.PhraseStart)
                    {
                        if (cur != null) result.Add(cur.Build(result.Count, originalText, tokens));
                        cur = new PhraseBuilder();
                    }
                    else if (cur == null)
                    {
                        cur = new PhraseBuilder();
                    }
                    cur.Add(ti, pi, p);
                }
            }
            if (cur != null) result.Add(cur.Build(result.Count, originalText, tokens));
            return result;
        }

        /// <summary>Upstream <c>IsSilPron</c> (japanese_allowed_accent_labels.cc): "sil*" and "*".</summary>
        internal static bool IsPausePron(string pron) => pron.StartsWith("sil", StringComparison.Ordinal) || pron == "*";

        /// <summary>Upstream <c>IsKana</c> (japanese_moras.cc): first character is kana or "ー".</summary>
        internal static bool IsKanaMora(string mora)
        {
            if (mora.Length == 0) return false;
            char c = mora[0];
            return (c >= '\u3041' && c <= '\u3096') || (c >= '\u30A1' && c <= '\u30FA') || c == '\u30FC';
        }

        private sealed class PhraseBuilder
        {
            private readonly StringBuilder _pron = new StringBuilder();
            private readonly List<string> _moras = new List<string>();
            private readonly List<MecariPartRef> _parts = new List<MecariPartRef>();
            private bool _anyAccent;
            private bool _unknownBeforeNucleus;
            private int? _nucleus;
            private int _first = -1, _last = -1;

            public void Add(int tokenIndex, int partIndex, MecariPronPart p)
            {
                int kanaMoras = 0;
                for (int i = 0; i < p.Moras.Count; i++)
                {
                    if (IsKanaMora(p.Moras[i])) kanaMoras++;
                }
                if (p.HasAccent)
                {
                    _anyAccent = true;
                    int local = p.AccentType ?? 0;
                    if (local > 0 && _nucleus == null && !_unknownBeforeNucleus) _nucleus = _moras.Count + Math.Min(local, kanaMoras);
                }
                else if (kanaMoras > 0 && (_nucleus == null || _nucleus.Value <= 0))
                {
                    // A part without kana moras (e.g. Latin letters left as-is) cannot hold the nucleus, so it
                    // does not make the phrase unknown (same rule as MecariProsody and pymecari).
                    _unknownBeforeNucleus = true;
                }
                if (_first < 0) _first = tokenIndex;
                _last = tokenIndex;
                _pron.Append(p.Pronunciation);
                for (int i = 0; i < p.Moras.Count; i++)
                {
                    if (IsKanaMora(p.Moras[i])) _moras.Add(p.Moras[i]);
                }
                _parts.Add(new MecariPartRef(tokenIndex, partIndex));
            }

            public MecariAccentPhrase Build(int index, string text, IReadOnlyList<MecariToken> tokens)
            {
                int? accent;
                if (!_anyAccent || _unknownBeforeNucleus) accent = null;
                else if (_nucleus == null || _nucleus.Value <= 0) accent = 0;
                else accent = _nucleus;
                int start = tokens[_first].Start;
                int end = tokens[_last].End;
                var tokenIndices = new int[_last - _first + 1];
                for (int i = 0; i < tokenIndices.Length; i++) tokenIndices[i] = _first + i;
                return new MecariAccentPhrase(index, text.Substring(start, end - start), _pron.ToString(),
                    _moras.ToArray(), accent, start, end, tokenIndices, _parts.ToArray());
            }
        }

        private static List<RawToken> ReadTokens(MecariJsonReader r)
        {
            r.Read();
            if (r.TokenType == MecariJsonToken.Null) return new List<RawToken>();
            if (r.TokenType != MecariJsonToken.StartArray) throw r.Error("\"tokens\" must be an array");
            var list = new List<RawToken>();
            while (r.Read() && r.TokenType != MecariJsonToken.EndArray)
            {
                if (r.TokenType != MecariJsonToken.StartObject) throw r.Error("token must be an object");
                var t = new RawToken();
                while (r.Read() && r.TokenType == MecariJsonToken.PropertyName)
                {
                    if (r.ValueEquals("surface")) { r.Read(); t.Surface = r.GetString(); }
                    else if (r.ValueEquals("normalized_surface")) { r.Read(); t.NormalizedSurface = r.GetString(); }
                    else if (r.ValueEquals("orig_byte_begin")) { r.Read(); t.OrigBegin = ReadOffset(r); }
                    else if (r.ValueEquals("orig_byte_end")) { r.Read(); t.OrigEnd = ReadOffset(r); }
                    else if (r.ValueEquals("norm_byte_begin")) { r.Read(); t.NormBegin = ReadOffset(r); }
                    else if (r.ValueEquals("norm_byte_end")) { r.Read(); t.NormEnd = ReadOffset(r); }
                    else if (r.ValueEquals("is_semiotic")) { r.Read(); t.IsSemiotic = r.GetBoolean(); }
                    else if (r.ValueEquals("semiotic_type")) { r.Read(); t.SemioticType = r.GetStringOrNull(); }
                    else if (r.ValueEquals("pron_parts")) { ReadParts(r, t.Parts); }
                    else r.Skip();
                }
                if (r.TokenType != MecariJsonToken.EndObject) throw r.Error("Expected end of token object");
                list.Add(t);
            }
            return list;
        }

        private static long ReadOffset(MecariJsonReader r)
        {
            long v = r.GetInt64();
            if (v < 0 || v > int.MaxValue) throw r.Error("Byte offset out of range");
            return v;
        }

        private static void ReadParts(MecariJsonReader r, List<RawPart> parts)
        {
            r.Read();
            if (r.TokenType == MecariJsonToken.Null) return;
            if (r.TokenType != MecariJsonToken.StartArray) throw r.Error("\"pron_parts\" must be an array");
            while (r.Read() && r.TokenType != MecariJsonToken.EndArray)
            {
                if (r.TokenType != MecariJsonToken.StartObject) throw r.Error("pron part must be an object");
                var p = new RawPart();
                while (r.Read() && r.TokenType == MecariJsonToken.PropertyName)
                {
                    if (r.ValueEquals("pron")) { r.Read(); p.Pron = r.GetString(); }
                    else if (r.ValueEquals("is_special")) { r.Read(); p.IsSpecial = r.GetBoolean(); }
                    else if (r.ValueEquals("is_foreign_script")) { r.Read(); p.IsForeignScript = r.GetBoolean(); }
                    else if (r.ValueEquals("has_accent")) { r.Read(); p.HasAccent = r.GetBoolean(); }
                    else if (r.ValueEquals("phrase_start")) { r.Read(); p.PhraseStart = r.GetBoolean(); }
                    else if (r.ValueEquals("accent_type"))
                    {
                        r.Read();
                        p.AccentType = r.TokenType == MecariJsonToken.Null ? (int?)null : r.GetInt32();
                    }
                    else r.Skip();
                }
                if (r.TokenType != MecariJsonToken.EndObject) throw r.Error("Expected end of pron part object");
                parts.Add(p);
            }
        }

        /// <summary>Parses <c>mecari_engine_info_json</c>. Unknown enum strings map to Unknown.</summary>
        public static MecariEngineInfo ParseEngineInfo(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            bool pitch = false;
            var pron = MecariPronType.Unknown;
            var kind = MecariModelKind.Unknown;
            try
            {
                var r = new MecariJsonReader(json);
                r.ReadExpect(MecariJsonToken.StartObject);
                while (r.Read() && r.TokenType == MecariJsonToken.PropertyName)
                {
                    if (r.ValueEquals("has_pitch_accent")) { r.Read(); pitch = r.GetBoolean(); }
                    else if (r.ValueEquals("pron_type")) { r.Read(); pron = ParsePronType(r.GetStringOrNull()); }
                    else if (r.ValueEquals("model_kind")) { r.Read(); kind = ParseModelKind(r.GetStringOrNull()); }
                    else r.Skip();
                }
            }
            catch (MecariJsonException e)
            {
                throw new MecariNativeException("Malformed engine info JSON from the native library: " + e.Message, MecariStatusCode.Internal, e);
            }
            return new MecariEngineInfo(pitch, pron, kind);
        }

        /// <summary>Parses the static <c>mecari_build_info</c> JSON.</summary>
        public static MecariBuildInfo ParseBuildInfo(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            object? v;
            try { v = MecariJsonReader.ParseValue(json); }
            catch (MecariJsonException e)
            {
                throw new MecariNativeException("Malformed build info JSON from the native library: " + e.Message, MecariStatusCode.Internal, e);
            }
            var d = v as Dictionary<string, object?> ?? new Dictionary<string, object?>();
            long? abi = d.TryGetValue("abi_version", out var a) && a is long al ? al : (long?)null;
            string? ver = (d.TryGetValue("native_version", out var nv) ? nv as string : null)
                          ?? (d.TryGetValue("pymecari_native_version", out var pv) ? pv as string : null);
            string? commit = d.TryGetValue("upstream_commit", out var c) ? c as string : null;
            string? compiler = d.TryGetValue("compiler", out var cc) ? cc as string : null;
            return new MecariBuildInfo(abi, ver, commit, compiler, d);
        }

        /// <summary>Parses the JSON string array returned by <c>mecari_split_moras_json</c>.</summary>
        public static string[] ParseStringArray(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            try
            {
                var r = new MecariJsonReader(json);
                r.ReadExpect(MecariJsonToken.StartArray);
                var list = new List<string>();
                while (r.Read() && r.TokenType != MecariJsonToken.EndArray) list.Add(r.GetString());
                if (r.Read()) throw r.Error("Unexpected data after the JSON document");
                return list.ToArray();
            }
            catch (MecariJsonException e)
            {
                throw new MecariNativeException("Malformed JSON array from the native library: " + e.Message, MecariStatusCode.Internal, e);
            }
        }

        public static MecariPronType ParsePronType(string? s)
        {
            switch (s)
            {
                case "readings": return MecariPronType.Readings;
                case "prons": return MecariPronType.Prons;
                case "tenji": return MecariPronType.Tenji;
                default: return MecariPronType.Unknown;
            }
        }

        public static MecariModelKind ParseModelKind(string? s)
        {
            switch (s)
            {
                case "linear_accent": return MecariModelKind.LinearAccent;
                case "linear_pron_only": return MecariModelKind.LinearPronOnly;
                default: return MecariModelKind.Unknown;
            }
        }

        private static MecariAnalysisException Inconsistent(string detail)
            => new MecariAnalysisException("Inconsistent analysis data from the native library: " + detail, MecariStatusCode.Internal);
    }
}
