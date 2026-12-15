#nullable enable
using System.Linq;
using NUnit.Framework;
using UMecari.Interop;
using UMecari.Json;
using UMecari.Phonemes;
using UMecari.Tests.Interop;
using static UMecari.Core.Tests.Phonemes.PhonemeTestData;

namespace UMecari.Core.Tests.Phonemes
{
    /// <summary>
    /// Accent-information edge cases that uMecari proposed to pymecari and pymecari adopted in b481dc9
    /// (docs/PHONEMES.md, docs/design/UPSTREAM_PROPOSALS.md): phrases without accent information are not heiban,
    /// ヵ / ヷ-ヺ are in the default kana table, and the marks of a mora without phonemes are kept. pymecari's own
    /// versions of these tests are ported in <see cref="PymecariPhonemesTests"/>.
    /// </summary>
    [TestFixture]
    public class ReviewAccentEdgeCaseTests
    {
        private static string Sym(MecariAnalysisResult r, MecariProsodyStyle style = MecariProsodyStyle.PiperPlus) =>
            Join(MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Style = style, NVariants = false }));

        // ------------------------------------------------------------------ unknown accent (no information)

        [Test]
        public void PhraseWithoutAccentInfo_IsUnknown_NotHeiban()
        {
            // Upstream gives has_accent=false for a part longer than its accent limit, even with a pitch model.
            var r = Res("x", NoAccent("あんちが"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.All.False);
            Assert.That(moras.Select(m => m.AccentType), Is.All.EqualTo(0)); // placeholder, not heiban
            Assert.That(moras.Select(m => m.High), Is.All.False);
            Assert.That(moras.Select(m => m.A1), Is.EqualTo(new[] { -3, -2, -1, 0 })); // heiban formula A2 - MoraCount
            Assert.That(moras.Select(m => m.A2), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(moras.Select(m => m.A3), Is.EqualTo(new[] { 4, 3, 2, 1 }));
            // No "[" (pymecari before b481dc9: "^ a [ N ch i g a $").
            Assert.That(Sym(r), Is.EqualTo("^ a N ch i g a $"));
            Assert.That(Sym(r, MecariProsodyStyle.Espnet), Is.EqualTo("^ a N ch i g a $"));
        }

        [Test]
        public void UnknownPhrase_FollowedByKnownPhrase_KeepsBoundaryButNoPitchMarks()
        {
            var r = Res("x", NoAccent("あい"), Start("ながい", 2));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.PhraseIndex), Is.EqualTo(new[] { 0, 0, 1, 1, 1 }));
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.EqualTo(new[] { false, false, true, true, true }));
            Assert.That(moras.Select(m => m.AccentType), Is.EqualTo(new[] { 0, 0, 2, 2, 2 }));
            Assert.That(Sym(r), Is.EqualTo("^ a i n a [ g a ] i $"));
            Assert.That(Sym(r, MecariProsodyStyle.Espnet), Is.EqualTo("^ a i # n a [ g a ] i $"));
        }

        [Test]
        public void OneMoraUnknownPhrase_KeepsPiperPlusBoundary()
        {
            var r = Res("x", NoAccent("き"), Start("はな"));
            Assert.That(Sym(r), Is.EqualTo("^ k # i # h a [ n a $"));
        }

        // ------------------------------------------------------------------ phrases mixing known and unknown parts

        [Test]
        public void MixedPhrase_HeibanSoFar_IsUnknown()
        {
            // これは<long word>です: one phrase, the long word has no accent information.
            var r = Res("x", Start("これ"), Cont("わ"), NoAccent("あんち"), Cont("です"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.PhraseIndex).Distinct(), Is.EqualTo(new[] { 0 }));
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.All.False);
            Assert.That(Sym(r), Does.Not.Contain("[").And.Not.Contain("]"));
        }

        [Test]
        public void MixedPhrase_NucleusBeforeUnknownPart_IsKnown()
        {
            var r = Res("x", Start("これ", 1), NoAccent("あい"), Cont("です"));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.All.True);
            Assert.That(moras.Select(m => m.AccentType), Is.All.EqualTo(1));
            Assert.That(moras.Select(m => m.High), Is.EqualTo(new[] { true, false, false, false, false, false }));
            Assert.That(Sym(r), Is.EqualTo("^ k o ] [ r e a i d e s u $"));
        }

        [Test]
        public void MixedPhrase_NucleusAfterUnknownPart_IsUnknown()
        {
            // The unknown part could hold the first down-step, so a later nucleus is not used.
            var r = Res("x", Start("これ"), NoAccent("あい"), Cont("です", 1));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.All.False);
            Assert.That(moras.Select(m => m.AccentType), Is.All.EqualTo(0));
            Assert.That(Sym(r), Is.EqualTo("^ k o r e a i d e s u $"));
        }

        [Test]
        public void KnownPhrases_Unchanged()
        {
            // Regression guard: ordinary results keep pymecari's output.
            var r = Res("東京へ行きます", Start("とーきょー"), Cont("え"), Start("いき"), Cont("ます", 1));
            Assert.That(MecariProsody.ComputeMoras(r).Select(m => m.HasAccentInfo), Is.All.True);
            Assert.That(Sym(r), Is.EqualTo("^ t o [ o ky o o e i [ k i m a ] s u $"));
        }

        // ------------------------------------------------------------------ kana table

        [TestCase("ヷヸヹヺヵ", "v a v i v e v o k a")]
        [TestCase("ゕゖゔ", "k a k e v u")]
        [TestCase("ヶ", "k e")]
        public void RareKana_ProducePhonemes(string kana, string expected)
        {
            Assert.That(Join(MecariPhonemizer.KanaToPhonemes(kana)), Is.EqualTo(expected));
            Assert.That(Join(MecariPhonemizer.KanaToPhonemes(kana, extended: true)), Is.EqualTo(expected));
        }

        [Test]
        public void EveryKanaCodePoint_ProducesPhonemes()
        {
            // ぁ..ゖ and ァ..ヺ (MecariKanaTable.IsKana) all have phonemes in the default table now.
            for (int c = 0x3041; c <= 0x3096; c++)
                Assert.That(MecariPhonemizer.KanaToPhonemes(((char)c).ToString()), Is.Not.Empty, $"U+{c:X4}");
            for (int c = 0x30A1; c <= 0x30FA; c++)
                Assert.That(MecariPhonemizer.KanaToPhonemes(((char)c).ToString()), Is.Not.Empty, $"U+{c:X4}");
        }

        [Test]
        public void RareKana_InResult_KeepNucleus()
        {
            // Real output for "ヷヸヹヺヵ" (prons_pitch): one part "ヷヸヹヺか", accent_type 3.
            var r = Res("ヷヸヹヺヵ", Start("ヷヸヹヺか", 3));
            Assert.That(Join(MecariPhonemizer.ToPhonemes(r)), Is.EqualTo("v a v i v e v o k a"));
            Assert.That(Sym(r), Is.EqualTo("^ v a [ v i v e ] v o k a $"));
        }

        // ------------------------------------------------------------------ marks of a mora without phonemes

        [Test]
        public void MoraWithoutPhonemes_AtStart_KeepsItsMarks()
        {
            // ー at the start has no phoneme; its nucleus "]" (and piper-plus' "[") are no longer dropped.
            var r = Res("x", Start("ーか", 1));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras[0].Phonemes, Is.Empty);
            Assert.That(moras[0].A1, Is.EqualTo(0));
            Assert.That(Sym(r), Is.EqualTo("^ ] [ k a $"));
            Assert.That(Sym(r, MecariProsodyStyle.Espnet), Is.EqualTo("^ ] k a $"));
        }

        [Test]
        public void MoraWithoutPhonemes_AfterPause_KeepsItsMarks()
        {
            var r = Res("x", Start("か"), Sil(), Start("ーか", 1));
            Assert.That(Sym(r), Is.EqualTo("^ k # a _ ] [ k a $"));
        }

        // ------------------------------------------------------------------ real library (prons_pitch)

        private static MecariAnalysisResult AnalyzeNative(string text)
        {
            var backend = NativeTestEnv.RequireNative();
            using var engine = backend.CreateEngine(NativeTestEnv.ModelBytes("prons_pitch"), 0);
            var info = MecariJsonParser.ParseEngineInfo(engine.InfoJson);
            var model = new MecariModelInfo(null, null, null, null, info.PronType, info.ModelKind, info.HasPitchAccent);
            return MecariJsonParser.ParseAnalysis(engine.AnalyzeJson(text), text, NativeBackend.Shared, model);
        }

        [Test]
        public void Native_LongForeignWord_IsUnknownInProsody()
        {
            var r = AnalyzeNative("Antidisestablishmentarianismantidisestablishmentarianism");
            Assert.That(r.HasPitchAccent, Is.True);
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(1));
            Assert.That(r.AccentPhrases[0].AccentType, Is.Null);
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras, Is.Not.Empty);
            Assert.That(moras.Select(m => m.HasAccentInfo), Is.All.False);
            Assert.That(moras.Select(m => m.High), Is.All.False);
            var sym = MecariPhonemizer.ToProsodySymbols(r);
            Assert.That(sym, Does.Not.Contain("[").And.Not.Contain("]"));
        }

        [Test]
        public void Native_LongForeignWordInsideSentence_PhraseIsUnknown()
        {
            var r = AnalyzeNative("これはAntidisestablishmentarianismantidisestablishmentarianismです");
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(1));
            Assert.That(r.AccentPhrases[0].AccentType, Is.Null);
            Assert.That(MecariProsody.ComputeMoras(r).Select(m => m.HasAccentInfo), Is.All.False);
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Does.Not.Contain("[").And.Not.Contain("]"));
        }

        [Test]
        public void Native_LongForeignWordThenKnownPhrases()
        {
            var r = AnalyzeNative("Antidisestablishmentarianismantidisestablishmentarianismは長い");
            Assert.That(r.AccentPhrases.Select(p => p.AccentType), Is.EqualTo(new int?[] { null, 0, 2 }));
            var moras = MecariProsody.ComputeMoras(r);
            Assert.That(moras.Select(m => m.PhraseIndex).Distinct(), Is.EqualTo(new[] { 0, 1, 2 }));
            foreach (var m in moras) Assert.That(m.HasAccentInfo, Is.EqualTo(m.PhraseIndex != 0), m.ToString());
            Assert.That(Join(MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { NVariants = false })),
                Does.EndWith("w # a # n a [ g a ] i $"));
        }

        [Test]
        public void Native_RareKana()
        {
            var r = AnalyzeNative("ヷヸヹヺヵ");
            Assert.That(Join(MecariPhonemizer.ToPhonemes(r)), Does.StartWith("v a v i v e v o"));
            Assert.That(MecariPhonemizer.ToProsodySymbols(r), Does.Contain("]"));
        }
    }
}
