#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace UMecari.Backend
{
    /// <summary>
    /// TEST ONLY. A fake backend that does NOT run Mecari: it emits deterministic, meaningless
    /// readings in the exact C ABI v1 JSON schema so that the managed layers (JSON parsing,
    /// offsets, accent phrases, async/batch/dispose plumbing) can be tested without the native
    /// library. Never use its output as Japanese readings. <see cref="IsRealInference"/> is
    /// false, and <see cref="MecariBackends"/> never selects it implicitly.
    /// </summary>
    /// <remarks>
    /// Fake output rules (stable, for assertions):
    /// <list type="bullet">
    /// <item>One token per code point (combining marks stay with their base); whitespace
    /// (char.IsWhiteSpace) is not tokenized and becomes leading/trailing whitespace.</item>
    /// <item>Hiragana/katakana map to themselves in hiragana; other letters/digits get a fake kana
    /// from a fixed table (<c>FakeKana[codePoint % FakeKana.Length]</c>); ASCII letters are
    /// <c>is_foreign_script</c>; punctuation/symbols get the special pron "∅".</item>
    /// <item>Pitch mode: every 3rd non-special token (0, 3, 6, ...) starts a phrase; the phrase
    /// starting at token index k has accent_type 1 on its first part when (k / 3) is odd, else 0.</item>
    /// <item>No normalization: normalized_text == input.</item>
    /// </list>
    /// </remarks>
    public sealed class MockBackend : IMecariBackend
    {
        /// <summary>Fake kana table (deliberately not related to real readings).</summary>
        public static readonly string[] FakeKana = { "か", "き", "く", "け", "こ", "さ", "し", "す", "せ", "そ", "きゃ", "しゅ" };

        public const string SpecialEmpty = "∅";

        private int _liveEngines;

        public MockBackend(bool hasPitchAccent = true, MecariPronType pronType = MecariPronType.Prons)
        {
            HasPitchAccent = hasPitchAccent;
            PronType = pronType;
        }

        public bool HasPitchAccent { get; }
        public MecariPronType PronType { get; }

        /// <summary>Optional artificial delay per AnalyzeJson call (tests of concurrency/cancellation).</summary>
        public TimeSpan AnalyzeDelay { get; set; }

        /// <summary>Total AnalyzeJson calls (all engines).</summary>
        public int AnalyzeCallCount => Volatile.Read(ref _analyzeCalls);
        private int _analyzeCalls;

        /// <summary>Total SplitMoras calls.</summary>
        public int SplitMorasCallCount => Volatile.Read(ref _splitCalls);
        private int _splitCalls;

        /// <summary>Engines created and not yet disposed.</summary>
        public int LiveEngineCount => Volatile.Read(ref _liveEngines);

        public string Name => "mock";

        public bool IsRealInference => false;

        public uint AbiVersion => 1;

        public string BuildInfoJson => "{\"abi_version\":1,\"native_version\":\"mock\",\"upstream_commit\":null,\"compiler\":\"none\",\"mock\":true}";

        /// <summary>
        /// Accepts any non-empty bytes. Bytes starting with "BAD" are rejected (to test model errors).
        /// </summary>
        public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
        {
            if (modelBytes.Length == 0) throw new MecariModelException("Model data is empty.", MecariModelErrorKind.LoadFailed);
            if (modelBytes.Length >= 3 && modelBytes[0] == (byte)'B' && modelBytes[1] == (byte)'A' && modelBytes[2] == (byte)'D')
                throw new MecariModelException("The mock backend rejected the model (INVALID_ARGUMENT): corrupt model", MecariModelErrorKind.LoadFailed);
            Interlocked.Increment(ref _liveEngines);
            return new MockEngine(this);
        }

        public string Normalize(string text, bool forBraille)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            return text;
        }

        public IReadOnlyList<string> SplitMoras(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            Interlocked.Increment(ref _splitCalls);
            return SplitMorasSimple(pron);
        }

        public int CountMoras(string pron) => SplitMorasSimple(pron ?? throw new ArgumentNullException(nameof(pron))).Count;

        public bool IsSpecialPron(string pron)
        {
            if (pron == null) throw new ArgumentNullException(nameof(pron));
            return pron == "∅" || pron == "*" || pron == "sil" || pron.StartsWith("sil-", StringComparison.Ordinal);
        }

        /// <summary>
        /// Simple kana mora split: small kana (ゃゅょぁぃぅぇぉゎ and katakana forms) join the
        /// preceding kana; every other code point is its own unit. Approximates, but is not, the
        /// official splitter.
        /// </summary>
        public static IReadOnlyList<string> SplitMorasSimple(string pron)
        {
            var list = new List<string>();
            for (int i = 0; i < pron.Length; i++)
            {
                int len = char.IsHighSurrogate(pron[i]) && i + 1 < pron.Length && char.IsLowSurrogate(pron[i + 1]) ? 2 : 1;
                string unit = pron.Substring(i, len);
                i += len - 1;
                if (len == 1 && IsSmallKana(unit[0]) && list.Count > 0 && IsKana(list[list.Count - 1][0]))
                    list[list.Count - 1] += unit;
                else
                    list.Add(unit);
            }
            return list;
        }

        private static bool IsSmallKana(char c) => "ゃゅょぁぃぅぇぉゎャュョァィゥェォヮ".IndexOf(c) >= 0;
        private static bool IsKana(char c) => (c >= 'ぁ' && c <= 'ゖ') || (c >= 'ァ' && c <= 'ヺ');

        internal string FakeAnalyzeJson(string text)
        {
            Interlocked.Increment(ref _analyzeCalls);
            var delay = AnalyzeDelay;
            if (delay > TimeSpan.Zero) Thread.Sleep(delay);

            var sb = new StringBuilder(64 + text.Length * 48);
            sb.Append("{\"mock\":true,\"normalized_text\":");
            AppendJsonString(sb, text);
            sb.Append(",\"has_normalization_changes\":false,\"has_pitch_accent\":");
            sb.Append(HasPitchAccent ? "true" : "false");

            int byteOffset = 0;
            int prevEndChar = 0;
            int nonSpecial = 0;
            var tokens = new StringBuilder();
            bool first = true;
            int i = 0;
            while (i < text.Length)
            {
                int start = i;
                int cp = CharExtensions.ConvertToUtf32OrReplacement(text, i, out int units);
                i += units;
                // keep combining marks with their base
                while (i < text.Length && IsCombining(text[i])) i++;
                string surface = text.Substring(start, i - start);
                int bytes = Encoding.UTF8.GetByteCount(surface);
                int byteStart = byteOffset;
                byteOffset += bytes;
                if (IsWhiteSpaceCp(cp)) continue;

                string leading = text.Substring(prevEndChar, start - prevEndChar);
                string pron;
                bool special = false, foreign = false;
                if (MecariKana.IsHiragana((char)cp) || MecariKana.IsKatakana((char)cp)) pron = MecariKana.ToHiragana(((char)cp).ToString());
                else if (cp < 0x10000 && (char.IsLetterOrDigit((char)cp)) || cp >= 0x10000 && !IsSymbolCp(text, start))
                {
                    pron = FakeKana[cp % FakeKana.Length];
                    foreign = cp < 0x80 && char.IsLetter((char)cp);
                }
                else { pron = SpecialEmpty; special = true; }

                if (!first) tokens.Append(',');
                first = false;
                tokens.Append("{\"surface\":");
                AppendJsonString(tokens, surface);
                tokens.Append(",\"normalized_surface\":");
                AppendJsonString(tokens, surface);
                tokens.Append(",\"leading_whitespace\":");
                AppendJsonString(tokens, leading);
                tokens.Append(",\"orig_byte_begin\":").Append(byteStart.ToString(CultureInfo.InvariantCulture));
                tokens.Append(",\"orig_byte_end\":").Append(byteOffset.ToString(CultureInfo.InvariantCulture));
                tokens.Append(",\"norm_byte_begin\":").Append(byteStart.ToString(CultureInfo.InvariantCulture));
                tokens.Append(",\"norm_byte_end\":").Append(byteOffset.ToString(CultureInfo.InvariantCulture));
                bool digit = cp < 0x80 && char.IsDigit((char)cp);
                tokens.Append(",\"is_semiotic\":").Append(digit ? "true" : "false");
                tokens.Append(",\"semiotic_type\":").Append(digit ? "\"CARDINAL\"" : "null");
                tokens.Append(",\"pron_parts\":[{\"pron\":");
                AppendJsonString(tokens, pron);
                tokens.Append(",\"is_special\":").Append(special ? "true" : "false");
                tokens.Append(",\"is_foreign_script\":").Append(foreign ? "true" : "false");
                bool hasAccent = HasPitchAccent && !special;
                bool phraseStart = false;
                int accentType = 0;
                if (hasAccent)
                {
                    if (nonSpecial % 3 == 0) { phraseStart = true; accentType = (nonSpecial / 3) % 2 == 1 ? 1 : 0; }
                    nonSpecial++;
                }
                tokens.Append(",\"has_accent\":").Append(hasAccent ? "true" : "false");
                tokens.Append(",\"phrase_start\":").Append(phraseStart ? "true" : "false");
                tokens.Append(",\"accent_type\":").Append(accentType.ToString(CultureInfo.InvariantCulture));
                tokens.Append(",\"future_field\":{\"x\":[1,2.5e3,null]}}]}");
                prevEndChar = i;
            }
            sb.Append(",\"trailing_whitespace\":");
            AppendJsonString(sb, text.Substring(prevEndChar));
            sb.Append(",\"tokens\":[").Append(tokens).Append("]}");
            return sb.ToString();
        }

        private static bool IsSymbolCp(string s, int index)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(s, index);
            return cat == UnicodeCategory.OtherSymbol || cat == UnicodeCategory.MathSymbol || cat == UnicodeCategory.CurrencySymbol || cat == UnicodeCategory.ModifierSymbol;
        }

        private static bool IsWhiteSpaceCp(int cp) => cp < 0x10000 && char.IsWhiteSpace((char)cp);

        private static bool IsCombining(char c)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            return cat == UnicodeCategory.NonSpacingMark || cat == UnicodeCategory.EnclosingMark || cat == UnicodeCategory.SpacingCombiningMark;
        }

        /// <summary>JSON string escaping as the native library does it (\uXXXX only for control characters).</summary>
        internal static void AppendJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private sealed class MockEngine : IMecariEngineHandle
        {
            private readonly MockBackend _owner;
            private int _disposed;
            private int _inFlight;
            private readonly object _gate = new object();

            public MockEngine(MockBackend owner) { _owner = owner; }

            public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

            public string InfoJson
            {
                get
                {
                    Enter();
                    try
                    {
                        string pron = _owner.PronType == MecariPronType.Readings ? "readings"
                            : _owner.PronType == MecariPronType.Prons ? "prons"
                            : _owner.PronType == MecariPronType.Tenji ? "tenji" : "unknown";
                        return "{\"has_pitch_accent\":" + (_owner.HasPitchAccent ? "true" : "false") +
                               ",\"pron_type\":\"" + pron + "\",\"model_kind\":\"" +
                               (_owner.HasPitchAccent ? "linear_accent" : "linear_pron_only") + "\",\"backend\":\"mock\"}";
                    }
                    finally { Exit(); }
                }
            }

            public string AnalyzeJson(string text)
            {
                if (text == null) throw new ArgumentNullException(nameof(text));
                Enter();
                try { return _owner.FakeAnalyzeJson(text); }
                finally { Exit(); }
            }

            public string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text)
            {
                string text;
                try
                {
                    text = new UTF8Encoding(false, true).GetString(utf8Text.ToArray());
                }
                catch (DecoderFallbackException e)
                {
                    throw new MecariAnalysisException("mecari_engine_analyze_json failed (InvalidArgument): invalid UTF-8 input", MecariStatusCode.InvalidArgument, e);
                }
                return AnalyzeJson(text);
            }

            private void Enter()
            {
                lock (_gate)
                {
                    if (_disposed != 0) throw new ObjectDisposedException(nameof(IMecariEngineHandle));
                    _inFlight++;
                }
            }

            private void Exit()
            {
                lock (_gate)
                {
                    _inFlight--;
                    if (_inFlight == 0 && _disposed != 0) Monitor.PulseAll(_gate);
                }
            }

            /// <summary>Marks disposed; waits for in-flight calls to finish (mirrors the native contract).</summary>
            public void Dispose()
            {
                lock (_gate)
                {
                    if (_disposed != 0) return;
                    _disposed = 1;
                    while (_inFlight > 0) Monitor.Wait(_gate);
                }
                Interlocked.Decrement(ref _owner._liveEngines);
            }
        }
    }

    internal static class CharExtensions
    {
        /// <summary>Code point at <paramref name="index"/>; lone surrogates become U+FFFD (as UTF-8 encoding does).</summary>
        public static int ConvertToUtf32OrReplacement(string s, int index, out int units)
        {
            char c = s[index];
            if (char.IsHighSurrogate(c) && index + 1 < s.Length && char.IsLowSurrogate(s[index + 1]))
            {
                units = 2;
                return char.ConvertToUtf32(c, s[index + 1]);
            }
            units = 1;
            return char.IsSurrogate(c) ? 0xFFFD : c;
        }
    }
}
