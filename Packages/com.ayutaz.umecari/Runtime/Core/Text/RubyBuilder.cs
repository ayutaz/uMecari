#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;


namespace UMecari
{
    /// <summary>One piece of text, optionally annotated with a ruby (furigana) reading.</summary>
    public readonly struct RubySegment
    {
        public RubySegment(string text, string? ruby)
        {
            Text = text ?? string.Empty;
            Ruby = string.IsNullOrEmpty(ruby) ? null : ruby;
        }

        /// <summary>Base text (a slice of the original input).</summary>
        public string Text { get; }

        /// <summary>Reading to show above <see cref="Text"/>, or null for plain text.</summary>
        public string? Ruby { get; }

        public bool HasRuby => Ruby != null;

        public override string ToString() => HasRuby ? $"{Text}({Ruby})" : Text;
    }

    /// <summary>Options for <see cref="RubyBuilder.Build"/>.</summary>
    public sealed class RubyOptions
    {
        /// <summary>
        /// true: annotate only tokens that contain kanji. false (default): annotate every token
        /// that contains something other than kana / punctuation (kanji, Latin letters, digits).
        /// </summary>
        public bool KanjiOnly { get; set; }

        /// <summary>
        /// Move kana shared by surface and reading out of the ruby
        /// (食べる → 食(た)べる instead of 食べる(たべる)). Default true.
        /// </summary>
        public bool SplitOkurigana { get; set; } = true;

        /// <summary>Output readings in katakana instead of hiragana. Default false.</summary>
        public bool Katakana { get; set; }
    }

    /// <summary>
    /// Builds furigana (ruby) from a uMecari analysis result. Pure C#: no UnityEngine and no
    /// TextMeshPro dependency, available to all consumers of Core.
    /// Use a readings model (<see cref="MecariModel.Readings"/> or <see cref="MecariModel.ReadingsPitch"/>):
    /// they produce ruby-style readings (東京 = とうきょう, は = は). Prons models produce TTS
    /// pronunciations (とーきょー, わ), which are wrong as furigana.
    /// </summary>
    public static class RubyBuilder
    {
        static readonly RubyOptions DefaultOptions = new RubyOptions();

        /// <summary>
        /// Splits the ORIGINAL input text into plain and ruby segments using the token offsets
        /// (<see cref="MecariToken.Start"/> / <see cref="MecariToken.End"/>, UTF-16 indices).
        /// Concatenating every <see cref="RubySegment.Text"/> gives back <see cref="MecariAnalysisResult.Text"/>.
        /// </summary>
        public static List<RubySegment> Build(MecariAnalysisResult result, RubyOptions? options = null)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            options ??= DefaultOptions;

            var segments = new List<RubySegment>();
            string text = result.Text;
            int cursor = 0;
            bool useOffsets = true;

            foreach (MecariToken token in result.Tokens)
            {
                string surface;
                if (useOffsets && token.Start >= cursor && token.End >= token.Start && token.End <= text.Length)
                {
                    // Text between the previous token and this one (whitespace / skipped
                    // characters; normally equal to token.LeadingWhitespace).
                    if (token.Start > cursor) AddPlain(segments, text.Substring(cursor, token.Start - cursor));
                    surface = text.Substring(token.Start, token.End - token.Start);
                    cursor = token.End;
                }
                else
                {
                    // Defensive fallback; offsets should always be valid. Rebuild the text from
                    // LeadingWhitespace + Surface for the rest of the result instead of throwing.
                    useOffsets = false;
                    AddPlain(segments, token.LeadingWhitespace);
                    surface = token.Surface;
                }

                AddToken(segments, surface, token.Pronunciation, options);
            }

            // Text after the last token (normally equal to result.TrailingWhitespace).
            if (useOffsets)
            {
                if (cursor < text.Length) AddPlain(segments, text.Substring(cursor));
            }
            else
            {
                AddPlain(segments, result.TrailingWhitespace);
            }
            return segments;
        }

        // ------------------------------------------------------------------ output formats

        /// <summary>Plain text style: 漢字(かんじ).</summary>
        public static string ToParenthesized(IReadOnlyList<RubySegment> segments, string open = "(", string close = ")")
        {
            var sb = new StringBuilder();
            foreach (RubySegment s in segments)
            {
                sb.Append(s.Text);
                if (s.HasRuby) sb.Append(open).Append(s.Ruby!).Append(close);
            }
            return sb.ToString();
        }

        /// <summary>
        /// HTML ruby markup: &lt;ruby&gt;漢字&lt;rp&gt;(&lt;/rp&gt;&lt;rt&gt;かんじ&lt;/rt&gt;&lt;rp&gt;)&lt;/rp&gt;&lt;/ruby&gt;.
        /// All text is HTML-escaped. Line breaks are kept as-is.
        /// </summary>
        public static string ToHtmlRuby(IReadOnlyList<RubySegment> segments)
        {
            var sb = new StringBuilder();
            foreach (RubySegment s in segments)
            {
                if (!s.HasRuby)
                {
                    AppendHtmlEscaped(sb, s.Text);
                    continue;
                }
                sb.Append("<ruby>");
                AppendHtmlEscaped(sb, s.Text);
                sb.Append("<rp>(</rp><rt>");
                AppendHtmlEscaped(sb, s.Ruby!);
                sb.Append("</rt><rp>)</rp></ruby>");
            }
            return sb.ToString();
        }

        /// <summary>
        /// TextMeshPro rich-text APPROXIMATION of ruby (TMP has no native ruby support):
        /// <c>&lt;nobr&gt;base&lt;space=-Xem&gt;&lt;voffset=1em&gt;&lt;size=50%&gt;ruby&lt;/size&gt;&lt;/voffset&gt;&lt;space=Yem&gt;&lt;/nobr&gt;</c>.
        /// Widths are estimated (full-width characters = 1em, others = 0.5em), so centering is only
        /// approximate with proportional fonts, and a reading wider than its base overlaps the
        /// neighbouring text slightly. Give the TMP text enough line spacing for the ruby line
        /// (see <paramref name="lineHeightPercent"/>). This method only builds a string; it does not
        /// reference TextMeshPro.
        /// </summary>
        /// <param name="rubySizePercent">Ruby font size relative to the base text.</param>
        /// <param name="rubyOffsetEm">Vertical offset of the ruby in em.</param>
        /// <param name="lineHeightPercent">If &gt; 0, prefixes a &lt;line-height=N%&gt; tag.</param>
        public static string ToTmpRichText(
            IReadOnlyList<RubySegment> segments,
            float rubySizePercent = 50f,
            float rubyOffsetEm = 1f,
            float lineHeightPercent = 0f)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            if (lineHeightPercent > 0f) sb.Append("<line-height=").Append(lineHeightPercent.ToString("0.##", inv)).Append("%>");

            float rubyScale = rubySizePercent / 100f;
            foreach (RubySegment s in segments)
            {
                if (!s.HasRuby)
                {
                    AppendTmpEscaped(sb, s.Text);
                    continue;
                }

                float baseWidth = EstimateWidthEm(s.Text);
                float rubyWidth = EstimateWidthEm(s.Ruby!) * rubyScale;
                // After the base the pen is at baseWidth. Move back so the ruby is centred on the
                // base, draw it, then move to the end of the base again.
                float back = -(baseWidth + rubyWidth) / 2f;
                float forward = (baseWidth - rubyWidth) / 2f;

                sb.Append("<nobr>");
                AppendTmpEscaped(sb, s.Text);
                sb.Append("<space=").Append(back.ToString("0.###", inv)).Append("em>");
                sb.Append("<voffset=").Append(rubyOffsetEm.ToString("0.###", inv)).Append("em>");
                sb.Append("<size=").Append(rubySizePercent.ToString("0.##", inv)).Append("%>");
                AppendTmpEscaped(sb, s.Ruby!);
                sb.Append("</size></voffset>");
                sb.Append("<space=").Append(forward.ToString("0.###", inv)).Append("em>");
                sb.Append("</nobr>");
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ ruby rules

        static void AddToken(List<RubySegment> segments, string surface, string reading, RubyOptions options)
        {
            // Empty pronunciation: punctuation, symbols, special parts ("∅", "*", "sil*").
            if (string.IsNullOrEmpty(reading) || !NeedsRuby(surface, options.KanjiOnly))
            {
                AddPlain(segments, surface);
                return;
            }

            string readingHira = MecariKana.ToHiragana(reading);
            if (MecariKana.ToHiragana(surface) == readingHira)
            {
                AddPlain(segments, surface);
                return;
            }

            int prefix = 0, suffix = 0;
            if (options.SplitOkurigana)
            {
                // Strip kana shared at both ends (お茶 → お + 茶(ちゃ), 食べる → 食(た) + べる).
                // Equal characters are always kana because the reading is kana. Keep at least one
                // character on both sides so the ruby never becomes empty. Compared char by char
                // on the original surface so indices always match the surface string.
                int max = Math.Min(surface.Length, readingHira.Length) - 1;
                while (prefix < max && ToHiraganaChar(surface[prefix]) == readingHira[prefix]) prefix++;
                while (suffix < max - prefix &&
                       ToHiraganaChar(surface[surface.Length - 1 - suffix]) == readingHira[readingHira.Length - 1 - suffix])
                    suffix++;
            }

            string head = surface.Substring(0, prefix);
            string core = surface.Substring(prefix, surface.Length - prefix - suffix);
            string tail = surface.Substring(surface.Length - suffix);
            string ruby = readingHira.Substring(prefix, readingHira.Length - prefix - suffix);

            if (!NeedsRuby(core, options.KanjiOnly))
            {
                // Should not happen for real data; fall back to annotating the whole token.
                head = tail = string.Empty;
                core = surface;
                ruby = readingHira;
            }

            AddPlain(segments, head);
            segments.Add(new RubySegment(core, options.Katakana ? MecariKana.ToKatakana(ruby) : ruby));
            AddPlain(segments, tail);
        }

        static void AddPlain(List<RubySegment> segments, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int last = segments.Count - 1;
            if (last >= 0 && !segments[last].HasRuby)
            {
                // Merge consecutive plain segments.
                segments[last] = new RubySegment(segments[last].Text + text, null);
                return;
            }
            segments.Add(new RubySegment(text, null));
        }

        /// <summary>
        /// True when the text contains something worth annotating: kanji (always), or with
        /// kanjiOnly == false any character that is not kana, whitespace, punctuation or a symbol.
        /// </summary>
        public static bool NeedsRuby(string text, bool kanjiOnly)
        {
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                if (IsKanji(cp)) return true;
                if (kanjiOnly || IsKana(cp) || cp > 0xFFFF) continue;
                char c = (char)cp;
                if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c)) continue;
                return true; // Latin letters, digits, ...
            }
            return false;
        }

        /// <summary>Full-width katakana ァ..ヶ to hiragana; any other character unchanged.</summary>
        static char ToHiraganaChar(char c) => c >= '\u30A1' && c <= '\u30F6' ? (char)(c - 0x60) : c;

        static bool IsKana(int cp) =>
            (cp >= 0x3041 && cp <= 0x309F) ||  // hiragana (incl. ゝゞ゛゜)
            (cp >= 0x30A0 && cp <= 0x30FF) ||  // katakana (incl. ー・ヽヾ)
            (cp >= 0x31F0 && cp <= 0x31FF) ||  // katakana phonetic extensions
            (cp >= 0xFF66 && cp <= 0xFF9F);    // half-width katakana

        // UTF-16 scalar boundaries alone still allow a suffix to be separated from its base.
        internal static bool IsAttached(string text, int index)
        {
            if (index <= 0 || index >= text.Length) return false;
            if (text[index] == '\uFF9E' || text[index] == '\uFF9F') return true;
            var category = CharUnicodeInfo.GetUnicodeCategory(text, index);
            return category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark ||
                category == UnicodeCategory.EnclosingMark;
        }

        internal static bool IsKanji(int cp) =>
            (cp >= 0x4E00 && cp <= 0x9FFF) ||   // CJK unified ideographs
            (cp >= 0x3400 && cp <= 0x4DBF) ||   // extension A
            (cp >= 0xF900 && cp <= 0xFAFF) ||   // compatibility ideographs
            (cp >= 0x20000 && cp <= 0x3FFFF) || // extensions B and later (surrogate pairs)
            cp == 0x3005 || cp == 0x3006 || cp == 0x3007; // 々 〆 〇

        /// <summary>Rough text width in em: full-width characters 1em, everything else 0.5em.</summary>
        static float EstimateWidthEm(string s)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    cp = char.ConvertToUtf32(s[i], s[i + 1]);
                    i++;
                }
                bool wide = (cp >= 0x1100 && cp <= 0x115F) || (cp >= 0x2E80 && cp <= 0xA4CF) ||
                            (cp >= 0xAC00 && cp <= 0xD7A3) || (cp >= 0xF900 && cp <= 0xFAFF) ||
                            (cp >= 0xFE30 && cp <= 0xFE4F) || (cp >= 0xFF00 && cp <= 0xFF60) ||
                            (cp >= 0xFFE0 && cp <= 0xFFE6) || cp >= 0x20000;
                w += wide ? 1f : 0.5f;
            }
            return w;
        }

        static void AppendHtmlEscaped(StringBuilder sb, string s)
        {
            foreach (char c in s)
            {
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&#39;"); break;
                    default: sb.Append(c); break;
                }
            }
        }

        /// <summary>Wraps every '&lt;' in &lt;noparse&gt; so user text is never parsed as TMP tags.</summary>
        static void AppendTmpEscaped(StringBuilder sb, string s)
        {
            foreach (char c in s)
            {
                if (c == '<') sb.Append("<noparse><</noparse>");
                else sb.Append(c);
            }
        }
    }
}
