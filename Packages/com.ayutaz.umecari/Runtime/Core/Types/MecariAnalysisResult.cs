#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace UMecari
{
    /// <summary>The result of analyzing one text.</summary>
    public sealed class MecariAnalysisResult
    {
        public MecariAnalysisResult(
            string text,
            string normalizedText,
            bool hasNormalizationChanges,
            bool hasPitchAccent,
            string trailingWhitespace,
            IReadOnlyList<MecariToken> tokens,
            IReadOnlyList<MecariAccentPhrase> accentPhrases,
            MecariModelInfo? model,
            string? rawJson)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            NormalizedText = normalizedText ?? throw new ArgumentNullException(nameof(normalizedText));
            HasNormalizationChanges = hasNormalizationChanges;
            HasPitchAccent = hasPitchAccent;
            TrailingWhitespace = trailingWhitespace ?? string.Empty;
            Tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
            AccentPhrases = accentPhrases ?? throw new ArgumentNullException(nameof(accentPhrases));
            Model = model;
            RawJson = rawJson;
            var sb = new StringBuilder();
            foreach (var t in tokens) sb.Append(t.Pronunciation);
            Pronunciation = sb.ToString();
        }

        /// <summary>Original input.</summary>
        public string Text { get; }
        /// <summary>Text after Mecari's input normalization.</summary>
        public string NormalizedText { get; }
        public bool HasNormalizationChanges { get; }
        /// <summary>Whether the model predicts pitch accent.</summary>
        public bool HasPitchAccent { get; }
        /// <summary>Original text after the last token.</summary>
        public string TrailingWhitespace { get; }
        public IReadOnlyList<MecariToken> Tokens { get; }
        /// <summary>Accent phrases; empty when the model has no pitch accent.</summary>
        public IReadOnlyList<MecariAccentPhrase> AccentPhrases { get; }
        public MecariModelInfo? Model { get; }
        /// <summary>Raw native JSON (ABI v1) when kept (see MecariSettings.KeepRawJson).</summary>
        public string? RawJson { get; }

        /// <summary>
        /// Reading of the whole text for readings models / pronunciation for prons models
        /// (hiragana, special parts skipped). Use <c>MecariKana.ToKatakana</c> for katakana.
        /// </summary>
        public string Pronunciation { get; }
    }
}
