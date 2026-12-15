#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMecari.Phonemes;

namespace UMecari.Core.Tests.Phonemes
{
    /// <summary>
    /// Cross-checks against piper-plus (https://github.com/ayutaz/piper-plus, dev fdc3603) and dot-net-g2p
    /// (https://github.com/ayutaz/dot-net-g2p, main b5f886f) test data, plus uMecari-only helpers (PUA, basic
    /// question markers). The pymecari test suite itself is ported in <see cref="PymecariPhonemesTests"/>.
    /// </summary>
    [TestFixture]
    public class PiperPlusRulesTests
    {
        private static string N(params string[] tokens) => PhonemeTestData.Join(MecariPhonemizer.ApplyNVariants(tokens));

        // docs/spec/japanese-n-variant-contract.toml example_jp / example_phonemes.
        [TestCase("さんぽ", "s a N_m p o")]
        [TestCase("あんない", "a N_n n a i")]
        [TestCase("ぎんこう", "g i N_ng k o u")]
        [TestCase("ほん", "h o N_uvular")]
        public void NVariantContractExamples(string kana, string expected)
        {
            var ph = MecariPhonemizer.KanaToPhonemes(kana);
            Assert.That(PhonemeTestData.Join(MecariPhonemizer.ApplyNVariants(ph)), Is.EqualTo(expected));
        }

        // src/rust/piper-plus-g2p/src/japanese.rs unit tests.
        [Test]
        public void NVariantRustUnitTests()
        {
            Assert.That(N("^", "N", "w", "a", "$"), Is.EqualTo("^ N_uvular w a $"));          // test_n_before_w
            Assert.That(N("^", "N", "#", "[", "k", "a", "$"), Is.EqualTo("^ N_ng # [ k a $")); // test_n_skips_prosody_marks
            Assert.That(N("^", "N", "_", "p", "a", "$"), Is.EqualTo("^ N_m _ p a $"));         // test_n_skips_pause
            Assert.That(N("^", "N", "k", "a", "#", "N", "p", "o", "$"),
                Is.EqualTo("^ N_ng k a # N_m p o $"));                                           // test_multiple_n_replacements
            Assert.That(N("^", "k", "o", "N", "n", "i", "ch", "i", "w", "a", "$"),
                Is.EqualTo("^ k o N_n n i ch i w a $"));                                         // test_non_n_tokens_unchanged
        }

        // piper-plus src/python/g2p/tests/test_snapshots.py (pyopenjtalk output; Python style has no ^ / $).
        [Test]
        public void PiperPlusSnapshotKonnichiwa()
        {
            var r = PhonemeTestData.Res("こんにちは", PhonemeTestData.Start("こんにちわ"));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Is.EqualTo(PhonemeTestData.Sp("^ k o [ N_n n i ch i w a $")));
        }

        [Test]
        public void PiperPlusSnapshotArigatou()
        {
            var r = PhonemeTestData.Res("ありがとうございます",
                PhonemeTestData.Start("ありがとー", 2), PhonemeTestData.Start("ございます", 4));
            var got = MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Devoice = true });
            Assert.That(got.Skip(1).Take(got.Count - 2),
                Is.EqualTo(PhonemeTestData.Sp("a [ r i ] g a t o o g o [ z a i m a ] s U")));
        }

        // dot-net-g2p tests/DotNetG2P.Tests/Integration/PyOpenJTalkComparisonTests.cs (pyopenjtalk.g2p output),
        // with the input written as a Mecari prons pronunciation; "s U" needs the devoicing heuristic.
        [TestCase("ありがとー", "a r i g a t o o")]
        [TestCase("とーきょーと", "t o o ky o o t o")]
        [TestCase("じんこーちのー", "j i N k o o ch i n o o")]
        [TestCase("コンピュータ", "k o N py u u t a")]
        [TestCase("プログラミング", "p u r o g u r a m i N g u")]
        [TestCase("おはよーございます", "o h a y o o g o z a i m a s u")]
        public void PyOpenJTalkComparison(string kana, string expected)
        {
            Assert.That(MecariPhonemizer.KanaToPhonemes(kana), Is.EqualTo(PhonemeTestData.Sp(expected)));
        }

        [Test]
        public void PyOpenJTalkComparisonDevoiced()
        {
            var ph = MecariPhonemizer.DevoiceVowels(MecariPhonemizer.KanaToPhonemes("おはよーございます"));
            Assert.That(ph, Is.EqualTo(PhonemeTestData.Sp("o h a y o o g o z a i m a s U")));
        }

        [Test]
        public void NVariantConsecutiveNs()
        {
            // N is followed by N_* (not a skip token) -> N_uvular; matches the Python reverse pass.
            Assert.That(N("N", "N", "p", "a"), Is.EqualTo("N_uvular N_m p a"));
        }

        // src/python/g2p/tests/test_japanese.py TestGetQuestionType + _get_question_type docstring.
        [TestCase("今日は良い天気です。", "$")]
        [TestCase("元気ですか？", "?")]
        [TestCase("本当ですか？！", "?!")]
        [TestCase("本当?!", "?!")]
        [TestCase("そうなの？。", "?.")]
        [TestCase("そうだよね？～", "?~")]
        [TestCase("いいよね～？", "?~")]
        [TestCase("what?  ", "?")]
        [TestCase("", "$")]
        public void QuestionMarker(string text, string expected)
        {
            Assert.That(MecariPhonemizer.GetQuestionMarker(text), Is.EqualTo(expected));
        }

        [Test]
        public void QuestionMarkerBasicMode()
        {
            Assert.That(MecariPhonemizer.GetQuestionMarker("本当ですか？！", extended: false), Is.EqualTo("$"));
            Assert.That(MecariPhonemizer.GetQuestionMarker("本当ですか！？", extended: false), Is.EqualTo("?"));
            Assert.That(MecariPhonemizer.GetQuestionMarker("そうなの？。", extended: false), Is.EqualTo("$"));
        }

        // docs/api-reference/phoneme-mapping.md "日本語 (JA) — 29エントリ".
        [TestCase("cl", '')]
        [TestCase("ky", '')]
        [TestCase("ch", '')]
        [TestCase("ts", '')]
        [TestCase("sh", '')]
        [TestCase("ry", '')]
        [TestCase("?!", '')]
        [TestCase("?~", '')]
        [TestCase("N_m", '')]
        [TestCase("N_n", '')]
        [TestCase("N_ng", '')]
        [TestCase("N_uvular", '')]
        public void PuaEncoding(string token, char pua)
        {
            Assert.That(MecariPhonemeEncoding.Encode(token), Is.EqualTo(pua.ToString()));
            Assert.That(MecariPhonemeEncoding.Decode(pua.ToString()), Is.EqualTo(token));
            Assert.That(MecariPhonemeEncoding.HasPuaCode(token), Is.True);
        }

        [Test]
        public void PuaEncodingKeepsSingleCharTokens()
        {
            var tokens = new List<string> { "^", "k", "o", "[", "N_n", "n", "i", "ch", "i", "$" };
            var enc = MecariPhonemeEncoding.Encode(tokens);
            Assert.That(enc, Is.EqualTo(new[] { "^", "k", "o", "[", "", "n", "i", "", "i", "$" }));
            Assert.That(MecariPhonemeEncoding.Encode("N"), Is.EqualTo("N"));
            Assert.That(MecariPhonemeEncoding.Encode("pau"), Is.EqualTo("pau"));
        }
    }
}
