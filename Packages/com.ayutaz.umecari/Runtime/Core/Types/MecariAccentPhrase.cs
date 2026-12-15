#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari
{
    /// <summary>Reference to one pron part inside a result.</summary>
    public readonly struct MecariPartRef
    {
        public MecariPartRef(int tokenIndex, int partIndex) { TokenIndex = tokenIndex; PartIndex = partIndex; }
        public int TokenIndex { get; }
        public int PartIndex { get; }
        public override string ToString() => $"({TokenIndex},{PartIndex})";
    }

    /// <summary>
    /// An accent phrase built from Mecari's <c>phrase_start</c> / <c>accent_type</c> predictions.
    /// The pitch pattern describes the lexical (Tokyo-dialect) accent rule; it is NOT an
    /// acoustic F0 estimate.
    /// </summary>
    public sealed class MecariAccentPhrase
    {
        public MecariAccentPhrase(
            int index,
            string text,
            string pronunciation,
            IReadOnlyList<string> moras,
            int? accentType,
            int start, int end,
            IReadOnlyList<int> tokenIndices,
            IReadOnlyList<MecariPartRef> parts)
        {
            Index = index;
            Text = text ?? throw new ArgumentNullException(nameof(text));
            Pronunciation = pronunciation ?? throw new ArgumentNullException(nameof(pronunciation));
            Moras = moras ?? throw new ArgumentNullException(nameof(moras));
            AccentType = accentType;
            Start = start; End = end;
            TokenIndices = tokenIndices ?? throw new ArgumentNullException(nameof(tokenIndices));
            Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        }

        public int Index { get; }

        /// <summary>Surface text of the phrase (original text).</summary>
        public string Text { get; }

        /// <summary>Pronunciation of the phrase (prons of the parts in the phrase concatenated).</summary>
        public string Pronunciation { get; }

        /// <summary>Kana moras of the phrase (what accent types count; non-kana units are dropped).</summary>
        public IReadOnlyList<string> Moras { get; }

        public int MoraCount => Moras.Count;

        /// <summary>
        /// Phrase-level accent nucleus: 1-based mora index after which the pitch falls;
        /// 0 = heiban (flat); null = unknown (never read null as 0).
        /// </summary>
        /// <remarks>
        /// null when no part of the phrase has accent information (models without pitch accent), and also, in a
        /// pitch-accent result, when the phrase contains a part without accent information (upstream returns
        /// <c>has_accent == false</c>, e.g. for a word longer than its accent limit) before any nucleus was found.
        /// A nucleus found in a part with accent information before such a part is kept. This is a uMecari rule;
        /// pymecari reports 0 for such phrases (see docs/PHONEMES.md).
        /// </remarks>
        public int? AccentType { get; }

        /// <summary>UTF-16 offsets of the phrase in the original text.</summary>
        public int Start { get; }
        public int End { get; }

        /// <summary>
        /// Contiguous token range from the first to the last token contributing a part. A token whose
        /// parts belong to two phrases appears in both, so neighbouring Start/End ranges can overlap.
        /// </summary>
        public IReadOnlyList<int> TokenIndices { get; }

        public IReadOnlyList<MecariPartRef> Parts { get; }

        /// <summary>
        /// Lexical high/low pattern per mora derived from <see cref="AccentType"/>
        /// (Tokyo rule: first mora low unless the nucleus is on it). Empty when AccentType is null.
        /// </summary>
        public IReadOnlyList<bool> GetPitchPattern() => MecariPitch.Pattern(MoraCount, AccentType);
    }

    /// <summary>Lexical pitch pattern helper (not acoustic F0).</summary>
    public static class MecariPitch
    {
        /// <summary>true = High, false = Low, per mora. Empty array when accentType is null.</summary>
        public static bool[] Pattern(int moraCount, int? accentType)
        {
            if (accentType is null || moraCount <= 0) return Array.Empty<bool>();
            int n = accentType.Value;
            var high = new bool[moraCount];
            for (int i = 0; i < moraCount; i++)
            {
                if (n == 1) high[i] = i == 0;
                else if (n == 0) high[i] = i > 0;
                else high[i] = i > 0 && i < n;
            }
            if (moraCount == 1 && n == 0) high[0] = false;
            return high;
        }
    }
}
