#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari.Phonemes
{
    /// <summary>
    /// Kana → phoneme conversion and piper-plus style prosody symbols for Mecari results.
    /// C# port of pymecari <c>src/pymecari/phonemes.py</c> (https://github.com/ayutaz/pymecari, develop b481dc9);
    /// the same inputs give the same outputs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use a <b>prons</b> model, ideally <see cref="MecariModel.PronsPitch"/>. Readings models output
    /// orthographic readings, NOT pronunciations: particles は/へ/を stay は/へ/を (pronounced わ/え/お) and long
    /// vowels are not elongated (東京 = とうきょう instead of とーきょー), so their phonemes are wrong for speech.
    /// </para>
    /// <para>
    /// Only the phoneme inventory and the kana table follow OpenJTalk (<c>jpcommon_rule_utf_8.h</c>). This is not
    /// OpenJTalk: Mecari segments, pronounces and places accent phrases differently. Mecari does not predict vowel
    /// devoicing, part of speech, breath groups or pause lengths; devoicing is only available as an explicit
    /// heuristic (<see cref="MecariDevoicing"/>, off by default).
    /// </para>
    /// </remarks>
    public static class MecariPhonemizer
    {
        /// <summary>Pause phoneme in phoneme lists.</summary>
        public const string Pause = MecariKanaTable.Pause;

        /// <summary>Symbols inserted by <see cref="ToProsodySymbols(MecariAnalysisResult)"/> (same set as piper-plus).</summary>
        public static IReadOnlyCollection<string> ProsodySymbols => SymbolSet;

        private static readonly HashSet<string> SymbolSet = new HashSet<string>(StringComparer.Ordinal)
        {
            "^", "$", "?", "?!", "?.", "?~", "_", "#", "[", "]",
        };

        private static readonly HashSet<string> PauseChars = new HashSet<string>(StringComparer.Ordinal)
        {
            "、", "。", "，", "．", ",", ".", "！", "？", "!", "?", "；", ";", "：", ":", "…", "‥",
        };

        /// <summary>
        /// Flat OpenJTalk-style phonemes (pymecari <c>to_phonemes</c> with defaults): Mecari pauses (<c>sil*</c> and
        /// <c>*</c>) become one <c>"pau"</c> between phonemes; <c>∅</c> produces nothing; no <c>sil</c>; plain
        /// <c>N</c>; no devoicing. Works with any model (see the class remarks about readings models).
        /// </summary>
        public static IReadOnlyList<string> ToPhonemes(MecariAnalysisResult result)
        {
            return ToPhonemes(result, null);
        }

        /// <summary>pymecari <c>to_phonemes(result, n_variants=, devoice=, extended=)</c>.</summary>
        public static IReadOnlyList<string> ToPhonemes(MecariAnalysisResult result, MecariPhonemeOptions? options)
        {
            if (result is null) throw new ArgumentNullException(nameof(result));
            options ??= new MecariPhonemeOptions();
            IReadOnlyList<string> output = MecariProsody.FlatPhonemes(result, options.Extended);
            if (options.Devoice) output = MecariDevoicing.Apply(output);
            if (options.NVariants) output = ApplyNVariants(output);
            return output;
        }

        /// <summary>
        /// Katakana or hiragana → OpenJTalk-style phonemes (pymecari <c>kana_to_phonemes</c>).
        /// <c>ー</c> repeats the previous phoneme (<c>トーキョー</c> → <c>t o o ky o o</c>, <c>ンー</c> → <c>N N</c>) and
        /// produces nothing at the start; <c>ッ</c> → <c>cl</c>, <c>ン</c> → <c>N</c>; unknown kana combinations fall back to
        /// the single characters (<c>クァ</c> → <c>k u a</c>). Punctuation (、。，．,.！？!?；;：:…‥) becomes <c>pau</c>
        /// between phonemes (leading, trailing and repeated pauses dropped); other characters are ignored.
        /// </summary>
        public static IReadOnlyList<string> KanaToPhonemes(string kana)
        {
            return KanaToPhonemes(kana, extended: false);
        }

        /// <summary>Same as <see cref="KanaToPhonemes(string)"/>; <paramref name="extended"/> adds the pyopenjtalk-plus table.</summary>
        public static IReadOnlyList<string> KanaToPhonemes(string kana, bool extended)
        {
            if (kana is null) throw new ArgumentNullException(nameof(kana));
            var table = MecariKanaTable.Get(extended);
            var output = new List<string>();
            bool pendingPause = false;
            foreach (var mora in MecariKanaTable.SplitMoras(MecariKanaTable.ToKatakana(kana), keepNonKana: true))
            {
                if (!MecariKanaTable.IsKana(mora[0]))
                {
                    if (PauseChars.Contains(mora) && output.Count > 0) pendingPause = true;
                    continue;
                }
                var phs = MecariKanaTable.MoraToPhonemes(mora, output.Count > 0 ? output[output.Count - 1] : null, table);
                if (phs.Length == 0) continue;
                if (pendingPause)
                {
                    output.Add(Pause);
                    pendingPause = false;
                }
                output.AddRange(phs);
            }
            return output;
        }

        /// <summary>Splits kana into moras like Mecari's <c>MoraIterator</c> (pymecari <c>split_moras</c>).</summary>
        public static IReadOnlyList<string> SplitMoras(string pron, bool keepNonKana = false)
        {
            if (pron is null) throw new ArgumentNullException(nameof(pron));
            return MecariKanaTable.SplitMoras(pron, keepNonKana);
        }

        /// <summary>
        /// Phonemes with piper-plus prosody symbols (pymecari <c>to_prosody_symbols</c> with defaults):
        /// <c>^</c> start, <c>$</c> end (<c>?</c> <c>?!</c> <c>?.</c> <c>?~</c> for questions), <c>_</c> pause, <c>#</c> accent phrase
        /// boundary, <c>[</c> pitch rise, <c>]</c> pitch fall; <c>N</c> replaced by its piper-plus variant.
        /// Multi-character tokens are not PUA-encoded (see <see cref="MecariPhonemeEncoding"/>).
        /// </summary>
        /// <exception cref="MecariException">The result comes from a model without pitch accent.</exception>
        public static IReadOnlyList<string> ToProsodySymbols(MecariAnalysisResult result)
        {
            return ToProsodySymbols(result, null);
        }

        /// <summary>pymecari <c>to_prosody_symbols(result, n_variants=, devoice=, extended=, style=)</c>.</summary>
        /// <exception cref="MecariException">The result comes from a model without pitch accent.</exception>
        public static IReadOnlyList<string> ToProsodySymbols(MecariAnalysisResult result, MecariProsodyOptions? options)
        {
            if (result is null) throw new ArgumentNullException(nameof(result));
            options ??= new MecariProsodyOptions();
            var moras = MecariProsody.ComputeMoras(result, options.Extended);
            var tokens = new List<string>(moras.Count * 3 + 2) { "^" };
            tokens.AddRange(MecariProsody.SymbolBody(moras, options.Style));
            tokens.Add(GetQuestionMarker(result.Text));
            IReadOnlyList<string> output = tokens;
            if (options.Devoice) output = MecariDevoicing.Apply(output);
            if (options.NVariants) output = ApplyNVariants(output);
            return output;
        }

        /// <summary>
        /// End-of-sentence symbol from the text ending (pymecari <c>question_marker</c> = piper-plus
        /// <c>_get_question_type</c>): <c>?!</c> (?! ！？ ？！), <c>?.</c> (?. 。？ ？。), <c>?~</c> (?~ ～？ ？～),
        /// <c>?</c> (? ？), else <c>$</c>. With <paramref name="extended"/> false every question gives <c>?</c>
        /// (uMecari extension for models without the extended markers).
        /// </summary>
        public static string GetQuestionMarker(string text, bool extended = true)
        {
            if (text is null) throw new ArgumentNullException(nameof(text));
            string s = text.Trim();
            if (extended)
            {
                if (EndsWithAny(s, "?!", "！？", "？！")) return "?!";
                if (EndsWithAny(s, "?.", "。？", "？。")) return "?.";
                if (EndsWithAny(s, "?~", "～？", "？～")) return "?~";
            }
            if (EndsWithAny(s, "?", "？")) return "?";
            return "$";
        }

        private static bool EndsWithAny(string s, params string[] suffixes)
        {
            foreach (var x in suffixes)
            {
                if (s.EndsWith(x, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// Replaces <c>N</c> with piper-plus' context-dependent variants (pymecari <c>apply_n_variants</c>):
        /// <c>N_m</c> before m/my/b/by/p/py, <c>N_n</c> before n/ny/t/ty/d/dy/ts/ch, <c>N_ng</c> before k/ky/kw/g/gy/gw,
        /// <c>N_uvular</c> otherwise (vowels, other consonants, end). Prosody symbols
        /// (<c>_ # [ ] ^ $ ? ?! ?. ?~</c>) are skipped when looking for the next phoneme; <c>pau</c> is not.
        /// </summary>
        public static IReadOnlyList<string> ApplyNVariants(IReadOnlyList<string> tokens)
        {
            if (tokens is null) throw new ArgumentNullException(nameof(tokens));
            var output = new string[tokens.Count];
            string? next = null;
            for (int i = tokens.Count - 1; i >= 0; i--)
            {
                string tok = tokens[i];
                if (tok == "N")
                {
                    string v;
                    switch (next)
                    {
                        case null: v = "N_uvular"; break;
                        case "m": case "my": case "b": case "by": case "p": case "py": v = "N_m"; break;
                        case "n": case "ny": case "t": case "ty": case "d": case "dy": case "ts": case "ch": v = "N_n"; break;
                        case "k": case "ky": case "kw": case "g": case "gy": case "gw": v = "N_ng"; break;
                        default: v = "N_uvular"; break;
                    }
                    output[i] = v;
                    next = v;
                }
                else
                {
                    output[i] = tok;
                    if (!SymbolSet.Contains(tok)) next = tok;
                }
            }
            return output;
        }

        /// <summary>Heuristic devoicing (<see cref="MecariDevoicing.Apply"/>, pymecari <c>devoice_vowels</c>).</summary>
        public static IReadOnlyList<string> DevoiceVowels(IReadOnlyList<string> tokens) => MecariDevoicing.Apply(tokens);
    }
}
