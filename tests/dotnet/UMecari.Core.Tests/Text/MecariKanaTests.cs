#nullable enable
using System;
using NUnit.Framework;

namespace UMecari.Tests.Text
{
    [TestFixture]
    public sealed class MecariKanaTests
    {
        [TestCase("とうきょう", "トウキョウ")]
        [TestCase("ぁあぃいゃゎ", "ァアィイャヮ")]
        [TestCase("ゔ", "ヴ")]
        [TestCase("ゕゖ", "ヵヶ")]
        [TestCase("ゝゞ", "ヽヾ")]
        [TestCase("とーきょー", "トーキョー")]
        [TestCase("東京abc。", "東京abc。")]
        [TestCase("ｶﾀｶﾅ", "ｶﾀｶﾅ")]
        [TestCase("∅", "∅")]
        [TestCase("", "")]
        public void ToKatakana(string input, string expected)
        {
            Assert.That(MecariKana.ToKatakana(input), Is.EqualTo(expected));
        }

        [TestCase("トウキョウ", "とうきょう")]
        [TestCase("ヴ", "ゔ")]
        [TestCase("ヵヶ", "ゕゖ")]
        [TestCase("ヽヾ", "ゝゞ")]
        [TestCase("ヷヸヹヺ", "ヷヸヹヺ")]
        [TestCase("ラーメン", "らーめん")]
        [TestCase("ｶﾀｶﾅ", "ｶﾀｶﾅ")]
        [TestCase("漢字Latin", "漢字Latin")]
        public void ToHiragana(string input, string expected)
        {
            Assert.That(MecariKana.ToHiragana(input), Is.EqualTo(expected));
        }

        [Test]
        public void RoundTrip_AllHiragana()
        {
            for (char c = 'ぁ'; c <= 'ゖ'; c++)
            {
                string s = c.ToString();
                Assert.That(MecariKana.ToHiragana(MecariKana.ToKatakana(s)), Is.EqualTo(s), ((int)c).ToString("X"));
            }
        }

        [Test]
        public void Unchanged_ReturnsSameInstance()
        {
            string s = "漢字ー";
            Assert.That(MecariKana.ToKatakana(s), Is.SameAs(s));
            string k = "カタカナ";
            Assert.That(MecariKana.ToKatakana(k), Is.SameAs(k));
            string h = "ひらがな";
            Assert.That(MecariKana.ToHiragana(h), Is.SameAs(h));
        }

        [Test]
        public void CharOverloads_And_Predicates()
        {
            Assert.That(MecariKana.ToKatakana('あ'), Is.EqualTo('ア'));
            Assert.That(MecariKana.ToHiragana('ア'), Is.EqualTo('あ'));
            Assert.That(MecariKana.ToHiragana('ー'), Is.EqualTo('ー'));
            Assert.That(MecariKana.IsHiragana('ゝ'), Is.True);
            Assert.That(MecariKana.IsHiragana('ア'), Is.False);
            Assert.That(MecariKana.IsKatakana('ヺ'), Is.True);
            Assert.That(MecariKana.IsKatakana('ー'), Is.False);
        }

        [Test]
        public void Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => MecariKana.ToKatakana(null!));
            Assert.Throws<ArgumentNullException>(() => MecariKana.ToHiragana(null!));
        }
    }
}
