#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace UMecari.Phonemes
{
    /// <summary>
    /// Kana tables and mora splitting. Port of pymecari <c>src/pymecari/phonemes.py</c>
    /// (https://github.com/ayutaz/pymecari, develop b481dc9): <c>_OJT_MORA_TABLE</c>, <c>_KANA_ADDITIONS</c>,
    /// <c>_EXTENDED_MORA_TABLE</c>, <c>split_moras</c>, <c>_mora_to_phonemes</c>.
    /// </summary>
    internal static class MecariKanaTable
    {
        public const char LongVowelMark = 'ー';
        public const string Pause = "pau";

        /// <summary>
        /// OpenJTalk <c>jpcommon_mora_list</c> (open_jtalk 1.11, jpcommon_rule_utf_8.h) plus ヵ and ヷ-ヺ
        /// (pymecari <c>_DEFAULT_TABLE</c> = <c>_OJT_MORA_TABLE</c> + <c>_KANA_ADDITIONS</c>).
        /// </summary>
        public static readonly Dictionary<string, string[]> OpenJTalk = BuildOpenJTalk();

        /// <summary><see cref="OpenJTalk"/> plus the pyopenjtalk-plus additions.</summary>
        public static readonly Dictionary<string, string[]> Extended = BuildExtended();

        private const string Yoon = "ぁぃぅぇぉゎゃゅょァィゥェォヮャュョ";
        private const string NoYoonAfterExtra = "ーッンっん";

        public static Dictionary<string, string[]> Get(bool extended) => extended ? Extended : OpenJTalk;

        public static bool IsYoon(char c) => Yoon.IndexOf(c) >= 0;

        public static bool IsNoYoonAfter(char c) => IsYoon(c) || NoYoonAfterExtra.IndexOf(c) >= 0;

        /// <summary>ぁ..ゖ, ァ..ヺ and ー.</summary>
        public static bool IsKana(char c) =>
            (c >= 'ぁ' && c <= 'ゖ') || (c >= 'ァ' && c <= 'ヺ') || c == LongVowelMark;

        public static string ToKatakana(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                sb.Append(c >= 'ぁ' && c <= 'ゖ' ? (char)(c + 0x60) : c);
            }
            return sb.ToString();
        }

        public static bool IsVowel(string phoneme)
        {
            switch (phoneme)
            {
                case "a":
                case "i":
                case "u":
                case "e":
                case "o":
                case "A":
                case "I":
                case "U":
                case "E":
                case "O":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Mecari <c>MoraIterator</c>: a kana followed by a small kana forms one mora unless the first
        /// one is itself small, ー, ッ or ン. Non-kana characters are dropped unless
        /// <paramref name="keepNonKana"/> (then each one is yielded alone).
        /// </summary>
        public static List<string> SplitMoras(string pron, bool keepNonKana)
        {
            var output = new List<string>(pron.Length);
            int i = 0, n = pron.Length;
            while (i < n)
            {
                char ch = pron[i];
                if (IsKana(ch))
                {
                    if (!IsNoYoonAfter(ch) && i + 1 < n && IsYoon(pron[i + 1]))
                    {
                        output.Add(pron.Substring(i, 2));
                        i += 2;
                    }
                    else
                    {
                        output.Add(ch.ToString());
                        i++;
                    }
                }
                else
                {
                    if (keepNonKana) output.Add(ch.ToString());
                    i++;
                }
            }
            return output;
        }

        /// <summary>
        /// Phonemes of one katakana mora; <paramref name="prev"/> is the previous phoneme.
        /// ー repeats the previous phoneme (even N / cl), nothing after a pause or at the start;
        /// unknown combinations fall back to the single characters (OpenJTalk behaviour).
        /// </summary>
        public static string[] MoraToPhonemes(string mora, string? prev, Dictionary<string, string[]> table)
        {
            if (mora.Length == 1 && mora[0] == LongVowelMark)
            {
                return prev != null && prev != Pause ? new[] { prev } : Array.Empty<string>();
            }
            if (table.TryGetValue(mora, out var hit)) return hit;
            var output = new List<string>(4);
            foreach (char ch in mora)
            {
                if (table.TryGetValue(ch.ToString(), out var one)) output.AddRange(one);
            }
            return output.ToArray();
        }

        private static Dictionary<string, string[]> BuildOpenJTalk()
        {
            var t = new Dictionary<string, string[]>(StringComparer.Ordinal);
            void A(string kana, params string[] ph) => t[kana] = ph;

            // ア行
            A("ア", "a"); A("イ", "i"); A("ウ", "u"); A("エ", "e"); A("オ", "o");
            A("ァ", "a"); A("ィ", "i"); A("ゥ", "u"); A("ェ", "e"); A("ォ", "o");
            A("イェ", "y", "e"); A("ウィ", "w", "i"); A("ウェ", "w", "e"); A("ウォ", "w", "o");
            // カ行
            A("カ", "k", "a"); A("キ", "k", "i"); A("ク", "k", "u"); A("ケ", "k", "e"); A("コ", "k", "o");
            A("ヶ", "k", "e");
            A("キャ", "ky", "a"); A("キュ", "ky", "u"); A("キェ", "ky", "e"); A("キョ", "ky", "o");
            A("クヮ", "kw", "a");
            A("ガ", "g", "a"); A("ギ", "g", "i"); A("グ", "g", "u"); A("ゲ", "g", "e"); A("ゴ", "g", "o");
            A("ギャ", "gy", "a"); A("ギュ", "gy", "u"); A("ギェ", "gy", "e"); A("ギョ", "gy", "o");
            A("グヮ", "gw", "a");
            // サ行
            A("サ", "s", "a"); A("シ", "sh", "i"); A("ス", "s", "u"); A("セ", "s", "e"); A("ソ", "s", "o");
            A("スィ", "s", "i");
            A("シャ", "sh", "a"); A("シュ", "sh", "u"); A("シェ", "sh", "e"); A("ショ", "sh", "o");
            A("ザ", "z", "a"); A("ジ", "j", "i"); A("ズ", "z", "u"); A("ゼ", "z", "e"); A("ゾ", "z", "o");
            A("ズィ", "z", "i");
            A("ジャ", "j", "a"); A("ジュ", "j", "u"); A("ジェ", "j", "e"); A("ジョ", "j", "o");
            // タ行
            A("タ", "t", "a"); A("チ", "ch", "i"); A("ツ", "ts", "u"); A("テ", "t", "e"); A("ト", "t", "o");
            A("チャ", "ch", "a"); A("チュ", "ch", "u"); A("チェ", "ch", "e"); A("チョ", "ch", "o");
            A("ツァ", "ts", "a"); A("ツィ", "ts", "i"); A("ツェ", "ts", "e"); A("ツォ", "ts", "o");
            A("ティ", "t", "i"); A("トゥ", "t", "u");
            A("テャ", "ty", "a"); A("テュ", "ty", "u"); A("テョ", "ty", "o");
            A("ダ", "d", "a"); A("ヂ", "j", "i"); A("ヅ", "z", "u"); A("デ", "d", "e"); A("ド", "d", "o");
            A("ディ", "d", "i"); A("ドゥ", "d", "u");
            A("デャ", "dy", "a"); A("デュ", "dy", "u"); A("デョ", "dy", "o");
            A("ッ", "cl");
            // ナ行
            A("ナ", "n", "a"); A("ニ", "n", "i"); A("ヌ", "n", "u"); A("ネ", "n", "e"); A("ノ", "n", "o");
            A("ニャ", "ny", "a"); A("ニュ", "ny", "u"); A("ニェ", "ny", "e"); A("ニョ", "ny", "o");
            // ハ行
            A("ハ", "h", "a"); A("ヒ", "h", "i"); A("フ", "f", "u"); A("ヘ", "h", "e"); A("ホ", "h", "o");
            A("ヒャ", "hy", "a"); A("ヒュ", "hy", "u"); A("ヒェ", "hy", "e"); A("ヒョ", "hy", "o");
            A("ファ", "f", "a"); A("フィ", "f", "i"); A("フェ", "f", "e"); A("フォ", "f", "o");
            A("バ", "b", "a"); A("ビ", "b", "i"); A("ブ", "b", "u"); A("ベ", "b", "e"); A("ボ", "b", "o");
            A("ビャ", "by", "a"); A("ビュ", "by", "u"); A("ビェ", "by", "e"); A("ビョ", "by", "o");
            A("パ", "p", "a"); A("ピ", "p", "i"); A("プ", "p", "u"); A("ペ", "p", "e"); A("ポ", "p", "o");
            A("ピャ", "py", "a"); A("ピュ", "py", "u"); A("ピェ", "py", "e"); A("ピョ", "py", "o");
            // マ行
            A("マ", "m", "a"); A("ミ", "m", "i"); A("ム", "m", "u"); A("メ", "m", "e"); A("モ", "m", "o");
            A("ミャ", "my", "a"); A("ミュ", "my", "u"); A("ミェ", "my", "e"); A("ミョ", "my", "o");
            // ヤ行
            A("ヤ", "y", "a"); A("ユ", "y", "u"); A("ヨ", "y", "o");
            A("ャ", "y", "a"); A("ュ", "y", "u"); A("ョ", "y", "o");
            // ラ行
            A("ラ", "r", "a"); A("リ", "r", "i"); A("ル", "r", "u"); A("レ", "r", "e"); A("ロ", "r", "o");
            A("リャ", "ry", "a"); A("リュ", "ry", "u"); A("リェ", "ry", "e"); A("リョ", "ry", "o");
            // ワ行
            A("ワ", "w", "a"); A("ヮ", "w", "a"); A("ヰ", "i"); A("ヱ", "e"); A("ヲ", "o");
            A("ン", "N");
            // ヴ
            A("ヴ", "v", "u"); A("ヴァ", "v", "a"); A("ヴィ", "v", "i"); A("ヴェ", "v", "e"); A("ヴォ", "v", "o");
            A("ヴャ", "by", "a"); A("ヴュ", "by", "u"); A("ヴョ", "by", "o");
            // pymecari _KANA_ADDITIONS (not OpenJTalk): kana that are not in jpcommon_mora_list but are kana for
            // Mecari (IsKana covers ァ..ヺ) and do reach the pron (e.g. ヷヸヹヺ are passed through unchanged).
            // Without these entries the mora silently produced no phoneme. Hiragana ゕ ゖ ゔ map to ヵ ヶ ヴ.
            A("ヵ", "k", "a");
            A("ヷ", "v", "a"); A("ヸ", "v", "i"); A("ヹ", "v", "e"); A("ヺ", "v", "o");
            return t;
        }

        private static Dictionary<string, string[]> BuildExtended()
        {
            var t = new Dictionary<string, string[]>(BuildOpenJTalk(), StringComparer.Ordinal);
            void A(string kana, params string[] ph) => t[kana] = ph;
            // pyopenjtalk-plus (tsukumijima/open_jtalk) additions; "fy" is not in piper-plus' inventory.
            A("クァ", "kw", "a"); A("クィ", "kw", "i"); A("クゥ", "kw", "u"); A("クェ", "kw", "e"); A("クォ", "kw", "o");
            A("グァ", "gw", "a"); A("グィ", "gw", "i"); A("グゥ", "gw", "u"); A("グェ", "gw", "e"); A("グォ", "gw", "o");
            A("デェ", "dy", "e"); A("シィ", "s", "i"); A("フュ", "fy", "u");
            A("ヂャ", "j", "a"); A("ヂュ", "j", "u"); A("ヂョ", "j", "o");
            return t;
        }
    }
}
