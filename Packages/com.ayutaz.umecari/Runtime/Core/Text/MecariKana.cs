#nullable enable
using System;

namespace UMecari
{
    /// <summary>
    /// Hiragana / katakana conversion for Mecari output. Only the full-width kana blocks are
    /// converted; everything else (prolonged sound mark "ー", half-width katakana, kanji,
    /// Latin, symbols, special prons such as "∅") is returned unchanged.
    /// </summary>
    public static class MecariKana
    {
        // Hiragana U+3041..U+3096 (ぁ..ゖ, incl. ゔ U+3094, ゕ U+3095, ゖ U+3096)
        // <-> katakana U+30A1..U+30F6 (ァ..ヶ, incl. ヴ U+30F4, ヵ U+30F5, ヶ U+30F6).
        private const int Offset = 0x60;

        /// <summary>Converts hiragana to katakana (ゝゞ become ヽヾ).</summary>
        public static string ToKatakana(string s)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            int first = -1;
            for (int i = 0; i < s.Length; i++)
            {
                if (MapToKatakana(s[i]) != s[i]) { first = i; break; }
            }
            if (first < 0) return s;
            var buf = s.ToCharArray();
            for (int i = first; i < buf.Length; i++) buf[i] = MapToKatakana(buf[i]);
            return new string(buf);
        }

        /// <summary>
        /// Converts katakana to hiragana (ヽヾ become ゝゞ). ヷヸヹヺ, which have no single
        /// hiragana code point, are left as they are.
        /// </summary>
        public static string ToHiragana(string s)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            int first = -1;
            for (int i = 0; i < s.Length; i++)
            {
                if (MapToHiragana(s[i]) != s[i]) { first = i; break; }
            }
            if (first < 0) return s;
            var buf = s.ToCharArray();
            for (int i = first; i < buf.Length; i++) buf[i] = MapToHiragana(buf[i]);
            return new string(buf);
        }

        /// <summary>Converts one character to katakana (unchanged when not hiragana).</summary>
        public static char ToKatakana(char c)
        {
            return MapToKatakana(c);
        }

        /// <summary>Converts one character to hiragana (unchanged when not katakana).</summary>
        public static char ToHiragana(char c)
        {
            return MapToHiragana(c);
        }

        /// <summary>True for hiragana letters and the hiragana iteration marks.</summary>
        public static bool IsHiragana(char c) => (c >= 'ぁ' && c <= 'ゖ') || c == 'ゝ' || c == 'ゞ';

        /// <summary>True for full-width katakana letters and the katakana iteration marks.</summary>
        public static bool IsKatakana(char c) => (c >= 'ァ' && c <= 'ヺ') || c == 'ヽ' || c == 'ヾ';

        private static char MapToKatakana(char c)
        {
            if (c >= 'ぁ' && c <= 'ゖ') return (char)(c + Offset);
            if (c == 'ゝ') return 'ヽ'; // ゝ -> ヽ
            if (c == 'ゞ') return 'ヾ'; // ゞ -> ヾ
            return c;
        }

        private static char MapToHiragana(char c)
        {
            if (c >= 'ァ' && c <= 'ヶ') return (char)(c - Offset);
            if (c == 'ヽ') return 'ゝ'; // ヽ -> ゝ
            if (c == 'ヾ') return 'ゞ'; // ヾ -> ゞ
            return c;
        }
    }
}
