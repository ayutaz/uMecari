#nullable enable
namespace UMecari
{
    /// <summary>Kind of kana a model produces (mirrors upstream <c>mecari::PronType</c>).</summary>
    public enum MecariPronType
    {
        /// <summary>Not reported by the backend.</summary>
        Unknown = 0,
        /// <summary>Readings as used in ruby/furigana: no vowel elongation, particles as written (東京 = とうきょう, は = は).</summary>
        Readings = 1,
        /// <summary>Pronunciations as used in TTS: full vowel elongation, particles as pronounced (東京 = とーきょー, は = わ).</summary>
        Prons = 2,
        /// <summary>Pronunciations for Japanese Braille (partial elongation).</summary>
        Tenji = 3,
    }

    /// <summary>Kind of analyzer contained in a model file.</summary>
    public enum MecariModelKind
    {
        Unknown = 0,
        /// <summary>Linear node scorer + accent scorer (<c>*_pitch</c> models).</summary>
        LinearAccent = 1,
        /// <summary>Linear node scorer only (no pitch accent).</summary>
        LinearPronOnly = 2,
    }

    /// <summary>The official Mecari models (release <c>models-20261212</c>).</summary>
    public enum MecariModel
    {
        Readings = 0,
        ReadingsPitch = 1,
        Prons = 2,
        PronsPitch = 3,
        /// <summary>Braille (tenji) model. Optional, not part of the required set.</summary>
        Tenji = 4,
    }
}
