#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMecari.Phonemes;
using static UMecari.Core.Tests.Phonemes.PhonemeTestData;

namespace UMecari.Core.Tests.Phonemes
{
    /// <summary>
    /// Verbatim port of pymecari <c>tests/unit/test_phonemes.py</c>
    /// (https://github.com/ayutaz/pymecari, develop b481dc94e5ef91835de8b8875db15a5dc9c5ccbb).
    /// Test names keep the Python names. Expected prosody strings marked "pyopenjtalk" there were produced by
    /// running piper-plus' algorithm on pyopenjtalk-plus 0.4.1 labels for the same sentence, with the same accent
    /// phrases and nuclei. Python <c>ValueError</c> corresponds to <see cref="MecariException"/>.
    /// pymecari's <c>MoraProsody.accent_type</c> / <c>high</c> of <c>None</c> (unknown accent) are read through
    /// <see cref="Acc"/> / <see cref="High"/> (uMecari: <see cref="MecariMoraProsody.HasAccentInfo"/> false,
    /// docs/PHONEMES.md).
    /// </summary>
    [TestFixture]
    public class PymecariPhonemesTests
    {
        // 東京へ行きます: [とーきょー][え] / [いき][ます: nucleus 1 in the part = 3 in the phrase]
        private static MecariAnalysisResult Tokyo() =>
            Res("東京へ行きます", Start("とーきょー"), Cont("え"), Start("いき"), Cont("ます", 1));

        // 今日はいい天気ですね。散歩しましょうか？
        private static MecariAnalysisResult Kyou() => Res(
            "今日はいい天気ですね。散歩しましょうか？",
            Start("きょー", 1),
            Cont("わ"),
            Start("いい"),
            Start("てんき", 1),
            Cont("です"),
            Cont("ね"),
            Sil("sil-m"),
            Start("さんぽ"),
            Cont("し"),
            Cont("ましょ", 2),
            Cont("ー"),
            Cont("か"));

        private static string[] K(string kana, bool extended = false) =>
            MecariPhonemizer.KanaToPhonemes(kana, extended).ToArray();

        /// <summary>pymecari <c>MoraProsody.accent_type</c>: null when the accent is unknown.</summary>
        private static int? Acc(MecariMoraProsody m) => m.HasAccentInfo ? m.AccentType : (int?)null;

        /// <summary>pymecari <c>MoraProsody.high</c>: null when the accent is unknown.</summary>
        private static bool? High(MecariMoraProsody m) => m.HasAccentInfo ? m.High : (bool?)null;

        /// <summary>A regular part without accent information (e.g. over the accent limit); pymecari <c>unknown</c>.</summary>
        private static Part Unknown(string pron) => NoAccent(pron);

        private static readonly MecariProsodyOptions EspnetStyle = new MecariProsodyOptions { Style = MecariProsodyStyle.Espnet };

        // ------------------------------------------------------------------ kana

        [TestCase("とーきょー", "t o o ky o o")]
        [TestCase("トーキョー", "t o o ky o o")]
        [TestCase("がっこー", "g a cl k o o")]
        [TestCase("こんにちわ", "k o N n i ch i w a")]
        [TestCase("しゃしゅしぇしょ", "sh a sh u sh e sh o")]
        [TestCase("じゃじゅじぇじょぢづ", "j a j u j e j o j i z u")]
        [TestCase("ちゃちゅちぇちょつ", "ch a ch u ch e ch o ts u")]
        [TestCase("ツァツィツェツォ", "ts a ts i ts e ts o")]
        [TestCase("ティディトゥドゥ", "t i d i t u d u")]
        [TestCase("テュデュ", "ty u dy u")]
        [TestCase("ファフィフフェフォ", "f a f i f u f e f o")]
        [TestCase("ヴァヴィヴヴェヴォ", "v a v i v u v e v o")]
        [TestCase("ウィウェウォイェ", "w i w e w o y e")]
        [TestCase("スィズィ", "s i z i")]
        [TestCase("ヲヰヱヶ", "o i e k e")]
        [TestCase("クヮグヮ", "kw a gw a")]
        [TestCase("りゃみゅにょぴゃびゅひょぎゃきょ", "ry a my u ny o py a by u hy o gy a ky o")]
        [TestCase("ゔぁ", "v a")]
        [TestCase("ンー", "N N")] // OpenJTalk repeats the previous phoneme for ー
        [TestCase("ッー", "cl cl")]
        [TestCase("クァ", "k u a")] // not in OpenJTalk's table -> single characters
        public void test_kana_to_phonemes(string kana, string expected)
        {
            Assert.That(K(kana), Is.EqualTo(Sp(expected)));
        }

        [Test]
        public void test_kana_extended_table()
        {
            Assert.That(K("クァルテット", extended: true), Is.EqualTo(Sp("kw a r u t e cl t o")));
            Assert.That(K("フュージョン", extended: true), Is.EqualTo(Sp("fy u u j o N")));
            Assert.That(K("ぢゃ", extended: true), Is.EqualTo(new[] { "j", "a" }));
            Assert.That(K("ヵ", extended: true), Is.EqualTo(new[] { "k", "a" }));
        }

        // Kana that OpenJTalk's table lacks but Mecari keeps in prons
        // ("ヷヸヹヺヵ" -> pron "ヷヸヹヺか"); in the default table too.
        [TestCase("ヵ", "k a")]
        [TestCase("ゕ", "k a")] // hiragana ゕ = katakana ヵ
        [TestCase("ヷ", "v a")]
        [TestCase("ヸ", "v i")]
        [TestCase("ヹ", "v e")]
        [TestCase("ヺ", "v o")]
        [TestCase("ヷヸヹヺか", "v a v i v e v o k a")]
        public void test_kana_outside_openjtalk_table(string kana, string expected)
        {
            Assert.That(K(kana), Is.EqualTo(Sp(expected)));
            Assert.That(K(kana, extended: true), Is.EqualTo(Sp(expected)));
        }

        [Test]
        public void test_every_kana_is_covered()
        {
            // Every kana Mecari counts as a mora (ぁ U+3041 .. ゖ U+3096, ァ U+30A1 ..
            // ヺ U+30FA) produces phonemes with the default table.
            var missing = new List<string>();
            foreach (var (lo, hi) in new[] { (0x3041, 0x3097), (0x30A1, 0x30FB) })
            {
                for (int c = lo; c < hi; c++)
                {
                    string s = ((char)c).ToString();
                    if (K(s).Length == 0) missing.Add(s);
                }
            }
            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void test_hiragana_equals_katakana()
        {
            for (int c = 0x3041; c < 0x3097; c++)
            {
                string h = ((char)c).ToString();
                Assert.That(K(h), Is.EqualTo(K(((char)(c + 0x60)).ToString())), h);
            }
        }

        [Test]
        public void test_kana_punctuation_and_other_chars()
        {
            Assert.That(K("、あ。。い？"), Is.EqualTo(new[] { "a", "pau", "i" }));
            Assert.That(K("あABCい"), Is.EqualTo(new[] { "a", "i" }));
            Assert.That(K(""), Is.Empty);
            Assert.That(K("ー"), Is.Empty);
        }

        [Test]
        public void test_split_moras_matches_mecari()
        {
            Assert.That(MecariPhonemizer.SplitMoras("きゃっきゃ"), Is.EqualTo(new[] { "きゃ", "っ", "きゃ" }));
            Assert.That(MecariPhonemizer.SplitMoras("ティーカップ"), Is.EqualTo(new[] { "ティ", "ー", "カ", "ッ", "プ" }));
            // No yoon after ン / ッ / ー / another small kana.
            Assert.That(MecariPhonemizer.SplitMoras("ンャッャーャァィ"),
                Is.EqualTo(new[] { "ン", "ャ", "ッ", "ャ", "ー", "ャ", "ァ", "ィ" }));
            Assert.That(MecariPhonemizer.SplitMoras("aかb"), Is.EqualTo(new[] { "か" }));
            Assert.That(MecariPhonemizer.SplitMoras("aかb", keepNonKana: true), Is.EqualTo(new[] { "a", "か", "b" }));
        }

        // ------------------------------------------------------------------ helpers

        [TestCase("s a N p o", "s a N_m p o")]
        [TestCase("k o N n i", "k o N_n n i")]
        [TestCase("g e N k i", "g e N_ng k i")]
        [TestCase("h o N", "h o N_uvular")]
        [TestCase("h o N a", "h o N_uvular a")]
        [TestCase("h o N s a", "h o N_uvular s a")]
        [TestCase("s a [ N ] p o", "s a [ N_m ] p o")] // prosody symbols are skipped
        [TestCase("s a N _ p o", "s a N_m _ p o")] // piper-plus skips "_"
        [TestCase("s a N pau p o", "s a N_uvular pau p o")] // ... but not "pau"
        [TestCase("N N p", "N_uvular N_m p")]
        public void test_apply_n_variants(string tokens, string expected)
        {
            Assert.That(MecariPhonemizer.ApplyNVariants(Sp(tokens)), Is.EqualTo(Sp(expected)));
        }

        [Test]
        public void test_devoice_vowels()
        {
            IReadOnlyList<string> D(string s) => MecariPhonemizer.DevoiceVowels(Sp(s));
            Assert.That(D("d e s u"), Is.EqualTo(Sp("d e s U")));
            Assert.That(D("d e s u $"), Is.EqualTo(Sp("d e s U $")));
            Assert.That(D("d e s u ?"), Is.EqualTo(Sp("d e s u ?")));
            Assert.That(D("s u k i"), Is.EqualTo(Sp("s U k i")));
            Assert.That(D("k i cl t o"), Is.EqualTo(Sp("k I cl t o")));
            // Never two devoiced vowels in a row.
            Assert.That(D("k i k u ch i"), Is.EqualTo(Sp("k I k u ch I")));
            // Voiced neighbours block devoicing; symbols are transparent.
            Assert.That(D("g i k u"), Is.EqualTo(Sp("g i k U")));
            Assert.That(D("m a ] s u"), Is.EqualTo(Sp("m a ] s U")));
            Assert.That(D("s u ] k a"), Is.EqualTo(Sp("s U ] k a")));
        }

        [TestCase("行きます", "$")]
        [TestCase("行きます。", "$")]
        [TestCase("行く？", "?")]
        [TestCase("行く?", "?")]
        [TestCase("行く！？", "?!")]
        [TestCase("行く？！", "?!")]
        [TestCase("行く?!", "?!")]
        [TestCase("行く。？", "?.")]
        [TestCase("行く～？", "?~")]
        [TestCase("行く？ ", "?")]
        public void test_question_marker(string text, string expected)
        {
            Assert.That(MecariPhonemizer.GetQuestionMarker(text), Is.EqualTo(expected));
        }

        // ------------------------------------------------------------------ results

        [Test]
        public void test_to_phonemes_tokyo()
        {
            // pyopenjtalk.g2p: "t o o ky o o e i k i m a s U"
            Assert.That(MecariPhonemizer.ToPhonemes(Tokyo()), Is.EqualTo(Sp("t o o ky o o e i k i m a s u")));
            Assert.That(MecariPhonemizer.ToPhonemes(Tokyo(), new MecariPhonemeOptions { Devoice = true }),
                Is.EqualTo(Sp("t o o ky o o e i k i m a s U")));
        }

        [Test]
        public void test_to_phonemes_pauses_and_specials()
        {
            var r = Res(
                "、あ。。*い∅う。",
                Sil(),
                Start("あ"),
                Sil("sil-m"),
                Sil("sil-l"),
                Special("*"),
                Start("い"),
                Special("∅"),
                Cont("う"),
                Sil());
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(new[] { "a", "pau", "i", "u" }));
        }

        [Test]
        public void test_to_phonemes_without_pitch_accent()
        {
            var r = Res("東京", false, NoAccent("とーきょー"), NoAccent("え"));
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(Sp("t o o ky o o e")));
            Assert.That(Assert.Throws<MecariException>(() => MecariPhonemizer.ToProsodySymbols(r))!.Message, Does.Contain("pitch"));
            Assert.That(Assert.Throws<MecariException>(() => MecariProsody.ComputeMoras(r))!.Message, Does.Contain("pitch"));
        }

        [Test]
        public void test_to_phonemes_long_vowel_across_parts_and_after_pause()
        {
            var r = Res("x", Start("か"), Cont("ー"), Sil(), Start("ーい"));
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(new[] { "k", "a", "a", "pau", "i" }));
        }

        [Test]
        public void test_to_phonemes_n_variants()
        {
            var r = Res("散歩", Start("さんぽ"));
            Assert.That(MecariPhonemizer.ToPhonemes(r, new MecariPhonemeOptions { NVariants = true }), Is.EqualTo(Sp("s a N_m p o")));
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(Sp("s a N p o")));
        }

        [Test]
        public void test_mora_prosody_matches_openjtalk_a_fields()
        {
            var moras = MecariProsody.ComputeMoras(Tokyo());
            var got = moras.Select(m => (m.Mora, m.A1, m.A2, m.A3)).ToArray();
            // Values of pyopenjtalk's /A: fields for the same sentence.
            Assert.That(got, Is.EqualTo(new[]
            {
                ("ト", -4, 1, 5),
                ("ー", -3, 2, 4),
                ("キョ", -2, 3, 3),
                ("ー", -1, 4, 2),
                ("エ", 0, 5, 1),
                ("イ", -2, 1, 4),
                ("キ", -1, 2, 3),
                ("マ", 0, 3, 2),
                ("ス", 1, 4, 1),
            }));
            Assert.That(moras.Select(m => m.PhraseIndex), Is.EqualTo(new[] { 0, 0, 0, 0, 0, 1, 1, 1, 1 }));
            Assert.That(moras.Select(m => m.AccentType), Is.EqualTo(new[] { 0, 0, 0, 0, 0, 3, 3, 3, 3 }));
            Assert.That(moras.Select(m => m.High), Is.EqualTo(new[] { false, true, true, true, true, false, true, true, false }));
            Assert.That(moras[2].Phonemes, Is.EqualTo(new[] { "ky", "o" }));
            Assert.That(moras[3].Phonemes, Is.EqualTo(new[] { "o" }));
        }

        [Test]
        public void test_mora_prosody_pause_flags()
        {
            var moras = MecariProsody.ComputeMoras(Kyou());
            Assert.That(moras.Where(m => m.PauseBefore).Select(m => m.Mora), Is.EqualTo(new[] { "サ" }));
            Assert.That(moras[0].High, Is.True); // atamadaka: first mora high
        }

        [Test]
        public void test_to_prosody_symbols_tokyo_matches_pyopenjtalk()
        {
            // pyopenjtalk + piper-plus: ^ t o [ o ky o o e i [ k i m a ] s U $
            var expected = Sp("^ t o [ o ky o o e i [ k i m a ] s U $");
            Assert.That(MecariPhonemizer.ToProsodySymbols(Tokyo(), new MecariProsodyOptions { Devoice = true }), Is.EqualTo(expected));
            Assert.That(MecariPhonemizer.ToProsodySymbols(Tokyo()), Is.EqualTo(expected.Select(t => t != "U" ? t : "u")));
        }

        [Test]
        public void test_to_prosody_symbols_question_matches_pyopenjtalk()
        {
            // pyopenjtalk + piper-plus (before N variants):
            // ky o ] [ o w a i [ i t e ] [ N k i d e s U n e _ s a [ N p o sh i m a sh o ] o k a
            var expected = Sp(
                "^ ky o ] [ o w a i [ i t e ] [ N_ng k i d e s u n e _ " +
                "s a [ N_m p o sh i m a sh o ] o k a ?");
            Assert.That(MecariPhonemizer.ToProsodySymbols(Kyou()), Is.EqualTo(expected));
        }

        [Test]
        public void test_to_prosody_symbols_piper_plus_hash_rule()
        {
            // piper-plus emits "#" only when a2 == a3 and the next label starts a
            // phrase, i.e. around one-mora phrases (and after each of their phonemes).
            // pyopenjtalk + piper-plus for その目: "s o [ n o m # e"
            var r = Res("その目", Start("その"), Start("め", 1));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ s o [ n o m # e $")));
            r = Res("木と花", Start("き", 1), Start("と"), Start("はな"));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k # i # t # o # h a [ n a $")));
            // ESPnet's rule puts "#" after the last phoneme of every phrase instead.
            Assert.That(MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Style = MecariProsodyStyle.Espnet }),
                Is.EqualTo(Sp("^ k i # t o # h a [ n a $")));
        }

        [Test]
        public void test_to_prosody_symbols_espnet_style()
        {
            Assert.That(MecariPhonemizer.ToProsodySymbols(Tokyo(), new MecariProsodyOptions { Style = MecariProsodyStyle.Espnet }),
                Is.EqualTo(Sp("^ t o [ o ky o o e # i [ k i m a ] s u $")));
            // Atamadaka: ESPnet's elif chain emits only "]" after the first mora.
            var o = new MecariProsodyOptions { Style = MecariProsodyStyle.Espnet, NVariants = false };
            Assert.That(MecariPhonemizer.ToProsodySymbols(Kyou(), o).Take(5), Is.EqualTo(new[] { "^", "ky", "o", "]", "o" }));
            // (pymecari's style="other" ValueError has no C# counterpart: the style is an enum.)
        }

        [Test]
        public void test_yoon_attaches_to_previous_part()
        {
            // A part starting with a small kana joins the previous mora (Mecari's
            // AppendAsMoras); its local mora 1 is that joined mora.
            var r = Res("x", Start("き"), Cont("ゃく", 1));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.Mora), Is.EqualTo(new[] { "キャ", "ク" }));
            Assert.That(moras[0].AccentType, Is.EqualTo(1));
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(Sp("ky a k u")));
            // phrase_start on such a part cannot split the joined mora.
            var r2 = Res("x", Start("き"), Start("ゃく"));
            Assert.That(MecariProsody.ComputeMoras(r2).Select(m => m.PhraseIndex).Distinct(), Is.EqualTo(new[] { 0 }));
            // After ん a small kana stays a separate mora and may start a phrase.
            var r3 = Res("x", Start("ん"), Start("ゃ"));
            Assert.That(MecariProsody.ComputeMoras(r3).Select(m => m.PhraseIndex), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void test_accent_edge_cases()
        {
            // Only the first nucleus in a phrase is used; out-of-range types are ignored.
            var r = Res("x", Start("あい", 1), Cont("うえ", 2));
            Assert.That(MecariProsody.ComputeMoras(r).Select(m => m.AccentType).Distinct(), Is.EqualTo(new[] { 1 }));
            r = Res("x", Start("あい", 5));
            Assert.That(MecariProsody.ComputeMoras(r).Select(m => m.AccentType).Distinct(), Is.EqualTo(new[] { 0 }));
            // Parts without accent (e.g. too long for the accent model) continue the phrase.
            r = Res("x", Start("あ"), NoAccent("い"));
            Assert.That(MecariProsody.ComputeMoras(r).Select(m => m.PhraseIndex), Is.EqualTo(new[] { 0, 0 }));
            // Empty result.
            var empty = Res("");
            Assert.That(MecariPhonemizer.ToPhonemes(empty), Is.Empty);
            Assert.That(MecariPhonemizer.ToProsodySymbols(empty), Is.EqualTo(new[] { "^", "$" }));
        }

        [Test]
        public void test_katakana_prons_are_accepted()
        {
            var r = Res("東京へ行きます", Start("トーキョー"), Cont("エ"), Start("イキ"), Cont("マス", 1));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(MecariPhonemizer.ToProsodySymbols(Tokyo())));
        }

        [Test]
        public void test_part_relative_accent_type_example()
        {
            // 行きました: いき (^, 0) + まし (1) + た (0) -> phrase nucleus 3 (ま).
            var r = Res("行きました", Start("いき"), Cont("まし", 1), Cont("た"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.AccentType).Distinct(), Is.EqualTo(new[] { 3 }));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ i [ k i m a ] sh i t a $")));
        }

        // ------------------------------------------------------------------ accent information

        [Test]
        public void test_phrase_without_accent_information_is_unknown()
        {
            // No part of the phrase has accent information (upstream: a word longer
            // than the accent limit): unknown, not heiban, and no "[" / "]".
            var r = Res("x", Unknown("あいう"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(Acc), Is.EqualTo(new int?[] { null, null, null }));
            Assert.That(moras.Select(High), Is.EqualTo(new bool?[] { null, null, null }));
            // A1 uses the heiban formula as a placeholder; A2/A3 as usual.
            Assert.That(moras.Select(m => (m.A1, m.A2, m.A3)), Is.EqualTo(new[] { (-2, 1, 3), (-1, 2, 2), (0, 3, 1) }));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ a i u $")));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r, EspnetStyle), Is.EqualTo(Sp("^ a i u $")));
            // Known phrases around it keep their marks; "#" / "_" boundaries stay.
            r = Res("x", Start("はな"), Sil(), Unknown("あいう"), Sil(), Start("はな", 1));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ h a [ n a _ a i u _ h a ] [ n a $")));
            r = Res("x", Unknown("か"), Start("はな"));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k # a # h a [ n a $")));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r, EspnetStyle), Is.EqualTo(Sp("^ k a # h a [ n a $")));
        }

        [Test]
        public void test_unknown_part_before_nucleus_makes_phrase_unknown()
        {
            // これは<long word>です: one phrase; the unknown part could hold the fall.
            var r = Res("x", Start("これ"), Cont("わ"), Unknown("あんち"), Cont("です"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.PhraseIndex).Distinct(), Is.EqualTo(new[] { 0 }));
            Assert.That(moras.Select(Acc).Distinct(), Is.EqualTo(new int?[] { null }));
            Assert.That(moras.Select(High).Distinct(), Is.EqualTo(new bool?[] { null }));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k o r e w a a N_n ch i d e s u $")));
            // A nucleus found only after the unknown part is not used.
            r = Res("x", Start("これ"), Unknown("あんち"), Cont("です", 1));
            Assert.That(MecariProsody.ComputeMoras(r).Select(Acc).Distinct(), Is.EqualTo(new int?[] { null }));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Has.No.Member("]"));
            // A nucleus found before the unknown part is kept.
            r = Res("x", Start("これ", 1), Unknown("あんち"), Cont("です"));
            moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(Acc).Distinct(), Is.EqualTo(new int?[] { 1 }));
            Assert.That(High(moras[0]), Is.True);
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k o ] [ r e a N_n ch i d e s u $")));
        }

        [Test]
        public void test_unknown_part_without_kana_does_not_hide_the_accent()
        {
            // A part with no kana mora has no pitch to hide (and adds no mora).
            var r = Res("x", Start("これ"), Unknown("abc"), Cont("です", 1));
            Assert.That(MecariProsody.ComputeMoras(r).Select(Acc).Distinct(), Is.EqualTo(new int?[] { 3 }));
        }

        [Test]
        public void test_kana_outside_openjtalk_table_in_prosody()
        {
            // Real prons_pitch output for "ヷヸヹヺヵ": one part "ヷヸヹヺか", nucleus 3.
            var r = Res("ヷヸヹヺヵ", Start("ヷヸヹヺか", 3));
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(Sp("v a v i v e v o k a")));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ v a [ v i v e ] v o k a $")));
        }

        [Test]
        public void test_marks_of_phoneme_less_mora_are_kept()
        {
            // "ー" at the start of the utterance has no phonemes; its marks (here the
            // nucleus "]" and the rise "[") go right after the previous token.
            var r = Res("x", Start("ーか", 1));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ ] [ k a $")));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r, EspnetStyle), Is.EqualTo(Sp("^ ] k a $")));
            // Right after a pause: placed after "_".
            r = Res("x", Start("か"), Sil(), Start("ーい", 1));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k # a _ ] [ i $")));
            r = Res("x", Start("か"), Sil(), Start("ーい"));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(Sp("^ k # a _ [ i $")));
            // The phonemes themselves are unchanged (nothing for that "ー").
            Assert.That(MecariPhonemizer.ToPhonemes(r), Is.EqualTo(Sp("k a pau i")));
        }
    }
}
