#nullable enable
using System.Linq;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Json;
using static UMecari.Tests.Json.AbiJsonBuilder;

namespace UMecari.Tests.Json
{
    /// <summary>
    /// Accent phrases with parts that have no accent information (uMecari's rule, adopted by pymecari in b481dc9;
    /// docs/PHONEMES.md) and the <c>has_pitch_accent</c> fallback to the model info.
    /// </summary>
    [TestFixture]
    public sealed class ReviewAccentPhraseTests
    {
        private static MecariAnalysisResult Parse(AbiJsonBuilder b, string text, MecariModelInfo? model = null)
            => MecariJsonParser.ParseAnalysis(b.Build(), text, MockBackend.SplitMorasSimple, model);

        private static Part Unknown(string pron) => P(pron, false, 0, hasAccent: false);

        private static MecariModelInfo Model(bool pitch) =>
            new MecariModelInfo("test", null, null, null, MecariPronType.Prons,
                pitch ? MecariModelKind.LinearAccent : MecariModelKind.LinearPronOnly, pitch);

        [Test]
        public void MixedPhrase_HeibanSoFar_IsNull()
        {
            // これは<long word>です (real shape: the long word has has_accent=false, accent_type 0).
            string text = "abcd";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("これ", true, 0));
            b.Token(1, 2, P("わ"));
            b.Token(2, 3, Unknown("あんち"));
            b.Token(3, 4, P("です"));
            var r = Parse(b, text);
            Assert.That(r.Tokens[2].PronParts[0].HasAccent, Is.False);
            Assert.That(r.Tokens[2].PronParts[0].AccentType, Is.Null);
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(1));
            Assert.That(r.AccentPhrases[0].AccentType, Is.Null); // pymecari before b481dc9: 0
            Assert.That(r.AccentPhrases[0].GetPitchPattern(), Is.Empty);
            Assert.That(r.AccentPhrases[0].MoraCount, Is.EqualTo(8));
        }

        [Test]
        public void MixedPhrase_NucleusBeforeUnknownPart_IsKnown()
        {
            string text = "abc";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("これ", true, 1));
            b.Token(1, 2, Unknown("あい"));
            b.Token(2, 3, P("です"));
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Single().AccentType, Is.EqualTo(1));
        }

        [Test]
        public void MixedPhrase_NucleusAfterUnknownPart_IsNull()
        {
            string text = "abc";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("これ", true, 0));
            b.Token(1, 2, Unknown("あい"));
            b.Token(2, 3, P("です", false, 1));
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Single().AccentType, Is.Null); // pymecari before b481dc9: 5
        }

        [Test]
        public void UnknownPartInsideOneToken_IsNull()
        {
            string text = "ab";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("あ", true, 0), Unknown("いう"));
            b.Token(1, 2, P("え"));
            Assert.That(Parse(b, text).AccentPhrases.Single().AccentType, Is.Null);
        }

        [Test]
        public void UnknownOnlyPhrase_ThenKnownPhrases()
        {
            string text = "abc";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, Unknown("あんち"));
            b.Token(1, 2, P("わ", true, 0));
            b.Token(2, 3, P("ながい", true, 2));
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Select(p => p.AccentType), Is.EqualTo(new int?[] { null, 0, 2 }));
        }

        [Test]
        public void SpecialPartsDoNotMakeThePhraseUnknown()
        {
            // ∅ (special, has_accent false) is ignored; heiban stays 0.
            string text = "ab";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("これ", true, 0), S("∅"));
            b.Token(1, 2, P("わ"));
            Assert.That(Parse(b, text).AccentPhrases.Single().AccentType, Is.EqualTo(0));
        }

        [Test]
        public void PhrasesWithAccentInfo_Unchanged()
        {
            string text = "abc";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("いき", true, 0));
            b.Token(1, 2, P("まし", false, 1));
            b.Token(2, 3, P("た"));
            Assert.That(Parse(b, text).AccentPhrases.Single().AccentType, Is.EqualTo(3));
            var b2 = new AbiJsonBuilder("a");
            b2.Token(0, 1, P("はな", true, 0));
            Assert.That(Parse(b2, "a").AccentPhrases.Single().AccentType, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ has_pitch_accent fallback

        private static string WithoutPitchField(AbiJsonBuilder b)
        {
            string json = b.Build();
            string field = ",\"has_pitch_accent\":true";
            Assert.That(json, Does.Contain(field));
            return json.Replace(field, string.Empty);
        }

        [Test]
        public void MissingHasPitchAccent_UsesModelInfo()
        {
            var b = new AbiJsonBuilder("a");
            b.Token(0, 1, P("はな", true, 2));
            string json = WithoutPitchField(b);

            var withPitch = MecariJsonParser.ParseAnalysis(json, "a", MockBackend.SplitMorasSimple, Model(true));
            Assert.That(withPitch.HasPitchAccent, Is.True);
            Assert.That(withPitch.Tokens[0].PronParts[0].HasAccent, Is.True);
            Assert.That(withPitch.AccentPhrases.Single().AccentType, Is.EqualTo(2));

            var noPitch = MecariJsonParser.ParseAnalysis(json, "a", MockBackend.SplitMorasSimple, Model(false));
            Assert.That(noPitch.HasPitchAccent, Is.False);
            Assert.That(noPitch.Tokens[0].PronParts[0].AccentType, Is.Null);
            Assert.That(noPitch.AccentPhrases, Is.Empty);

            var noModel = MecariJsonParser.ParseAnalysis(json, "a", MockBackend.SplitMorasSimple, null);
            Assert.That(noModel.HasPitchAccent, Is.False);
        }

        [Test]
        public void PresentHasPitchAccent_WinsOverModelInfo()
        {
            var b = new AbiJsonBuilder("a", pitch: false);
            b.Token(0, 1, P("はな", true, 2));
            var r = Parse(b, "a", Model(true));
            Assert.That(r.HasPitchAccent, Is.False);
            var b2 = new AbiJsonBuilder("a");
            b2.Token(0, 1, P("はな", true, 2));
            Assert.That(Parse(b2, "a", Model(false)).HasPitchAccent, Is.True);
        }
    }
}
