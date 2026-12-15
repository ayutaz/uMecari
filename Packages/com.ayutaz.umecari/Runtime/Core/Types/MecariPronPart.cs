#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari
{
    /// <summary>
    /// One pronunciation part of a token, exactly as predicted by Mecari
    /// (C ABI v1 <c>tokens[].pron_parts[]</c>).
    /// </summary>
    public sealed class MecariPronPart
    {
        public MecariPronPart(
            string pronunciation,
            IReadOnlyList<string> moras,
            bool isSpecial,
            bool isForeignScript,
            bool hasAccent,
            bool phraseStart,
            int? accentType)
        {
            Pronunciation = pronunciation ?? throw new ArgumentNullException(nameof(pronunciation));
            Moras = moras ?? throw new ArgumentNullException(nameof(moras));
            IsSpecial = isSpecial;
            IsForeignScript = isForeignScript;
            HasAccent = hasAccent;
            PhraseStart = phraseStart;
            AccentType = hasAccent ? accentType : null;
        }

        /// <summary>Reading (readings models) or pronunciation (prons models), hiragana as output by Mecari.</summary>
        public string Pronunciation { get; }

        /// <summary><see cref="Pronunciation"/> split into moras (official <c>SplitIntoMorasForRuby</c>).</summary>
        public IReadOnlyList<string> Moras { get; }

        /// <summary>True for the special pronunciations "∅", "*" and "sil*".</summary>
        public bool IsSpecial { get; }

        /// <summary>The part comes from foreign-script (e.g. Latin) to kana conversion.</summary>
        public bool IsForeignScript { get; }

        /// <summary>False when the model has no pitch accent. Then <see cref="AccentType"/> is null.</summary>
        public bool HasAccent { get; }

        /// <summary>An accent phrase starts at this part.</summary>
        public bool PhraseStart { get; }

        /// <summary>
        /// Accent nucleus of this part in moras as predicted by Mecari (part-local).
        /// 0 = heiban (flat). null = no accent information (never treat null as 0).
        /// This is not the phrase-level accent: see <see cref="MecariAccentPhrase.AccentType"/>.
        /// </summary>
        public int? AccentType { get; }
    }
}
