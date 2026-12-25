using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UMecari;

namespace UMecari.Samples.Furigana
{
    /// <summary>One piece of text, optionally annotated with a ruby (furigana) reading.</summary>
    public readonly struct FuriganaSegment
    {
        public FuriganaSegment(string text, string ruby)
        {
            Text = text ?? string.Empty;
            Ruby = string.IsNullOrEmpty(ruby) ? null : ruby;
        }

        /// <summary>Base text (a slice of the original input).</summary>
        public string Text { get; }

        /// <summary>Reading to show above <see cref="Text"/>, or null for plain text.</summary>
        public string Ruby { get; }

        public bool HasRuby => Ruby != null;

        public override string ToString() => HasRuby ? $"{Text}({Ruby})" : Text;
    }

    /// <summary>Options for <see cref="FuriganaBuilder.Build"/>.</summary>
    public sealed class FuriganaOptions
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
    /// TextMeshPro dependency, so it can be copied into any project.
    /// Use a readings model (<see cref="MecariModel.Readings"/> or <see cref="MecariModel.ReadingsPitch"/>):
    /// they produce ruby-style readings (東京 = とうきょう, は = は). Prons models produce TTS
    /// pronunciations (とーきょー, わ), which are wrong as furigana.
    /// </summary>
    public static class FuriganaBuilder
    {
        public static List<FuriganaSegment> Build(MecariAnalysisResult result, FuriganaOptions options = null)
        {
            options ??= new FuriganaOptions();
            return RubyBuilder.Build(result, new RubyOptions
            {
                KanjiOnly = options.KanjiOnly,
                Katakana = options.Katakana,
                SplitOkurigana = options.SplitOkurigana
            }).ConvertAll(s => new FuriganaSegment(s.Text, s.Ruby));
        }

        static List<RubySegment> Convert(IReadOnlyList<FuriganaSegment> segments)
        {
            var list = new List<RubySegment>(segments.Count);
            foreach (var s in segments) list.Add(new RubySegment(s.Text, s.Ruby));
            return list;
        }

        public static string ToParenthesized(IReadOnlyList<FuriganaSegment> segments, string open = "(", string close = ")") =>
            RubyBuilder.ToParenthesized(Convert(segments), open, close);

        public static string ToHtmlRuby(IReadOnlyList<FuriganaSegment> segments) =>
            RubyBuilder.ToHtmlRuby(Convert(segments));

        public static string ToTmpRichText(IReadOnlyList<FuriganaSegment> segments,
            float rubySizePercent = 50f, float rubyOffsetEm = 1f, float lineHeightPercent = 0f) =>
            RubyBuilder.ToTmpRichText(Convert(segments), rubySizePercent, rubyOffsetEm, lineHeightPercent);

        public static bool NeedsRuby(string text, bool kanjiOnly) => RubyBuilder.NeedsRuby(text, kanjiOnly);
    }
}
