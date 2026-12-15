#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace UMecari
{
    /// <summary>
    /// One token of an analysis result. Mecari does not predict part-of-speech or
    /// lemma, so no such fields exist here.
    /// </summary>
    public sealed class MecariToken
    {
        public MecariToken(
            int index,
            string surface,
            string normalizedSurface,
            string leadingWhitespace,
            int start, int end,
            int utf8Start, int utf8End,
            int normalizedStart, int normalizedEnd,
            int normalizedUtf8Start, int normalizedUtf8End,
            bool isSemiotic,
            string? semioticType,
            IReadOnlyList<MecariPronPart> pronParts)
        {
            Index = index;
            Surface = surface ?? throw new ArgumentNullException(nameof(surface));
            NormalizedSurface = normalizedSurface ?? throw new ArgumentNullException(nameof(normalizedSurface));
            LeadingWhitespace = leadingWhitespace ?? string.Empty;
            Start = start; End = end;
            Utf8Start = utf8Start; Utf8End = utf8End;
            NormalizedStart = normalizedStart; NormalizedEnd = normalizedEnd;
            NormalizedUtf8Start = normalizedUtf8Start; NormalizedUtf8End = normalizedUtf8End;
            IsSemiotic = isSemiotic;
            SemioticType = semioticType;
            PronParts = pronParts ?? throw new ArgumentNullException(nameof(pronParts));
            var sb = new StringBuilder();
            foreach (var p in pronParts)
            {
                if (!p.IsSpecial) sb.Append(p.Pronunciation);
            }
            Pronunciation = sb.ToString();
        }

        /// <summary>Index in <see cref="MecariAnalysisResult.Tokens"/>.</summary>
        public int Index { get; }

        /// <summary>Slice of the ORIGINAL input text: <c>Text.Substring(Start, End - Start)</c>.</summary>
        public string Surface { get; }

        /// <summary>Slice of <see cref="MecariAnalysisResult.NormalizedText"/>.</summary>
        public string NormalizedSurface { get; }

        /// <summary>Original text between the previous token and this token.</summary>
        public string LeadingWhitespace { get; }

        /// <summary>UTF-16 code unit offsets (C# string indices) into the original text.</summary>
        public int Start { get; }
        public int End { get; }

        /// <summary>UTF-8 byte offsets into the original text (as reported by the native library).</summary>
        public int Utf8Start { get; }
        public int Utf8End { get; }

        /// <summary>UTF-16 code unit offsets into the normalized text.</summary>
        public int NormalizedStart { get; }
        public int NormalizedEnd { get; }

        /// <summary>UTF-8 byte offsets into the normalized text.</summary>
        public int NormalizedUtf8Start { get; }
        public int NormalizedUtf8End { get; }

        /// <summary>Numbers, dates, times, amounts, ... (semiotic class).</summary>
        public bool IsSemiotic { get; }

        /// <summary>Semiotic class name (e.g. "CARDINAL") when reported, else null.</summary>
        public string? SemioticType { get; }

        public IReadOnlyList<MecariPronPart> PronParts { get; }

        /// <summary>Concatenation of the pronunciations of all non-special parts (hiragana).</summary>
        public string Pronunciation { get; }

        public override string ToString() => $"{Surface}/{Pronunciation}";
    }
}
