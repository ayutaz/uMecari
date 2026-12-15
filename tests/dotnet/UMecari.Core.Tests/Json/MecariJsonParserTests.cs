#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Json;
using static UMecari.Tests.Json.AbiJsonBuilder;

namespace UMecari.Tests.Json
{
    [TestFixture]
    public sealed class MecariJsonParserTests
    {
        private sealed class CountingSplitter
        {
            public readonly List<string> Calls = new List<string>();
            public IReadOnlyList<string> Split(string pron) { Calls.Add(pron); return MockBackend.SplitMorasSimple(pron); }
        }

        private static MecariAnalysisResult Parse(AbiJsonBuilder b, string text, CountingSplitter? s = null, bool keepRaw = false)
            => MecariJsonParser.ParseAnalysis(b.Build(), text, (s ?? new CountingSplitter()).Split, null, keepRaw);

        private static string Reconstruct(MecariAnalysisResult r)
            => string.Concat(r.Tokens.Select(t => t.LeadingWhitespace + t.Surface)) + r.TrailingWhitespace;

        // ---- offsets ------------------------------------------------------------------

        [Test]
        public void Basic_TokensAndOffsets()
        {
            string text = "東京都に行く";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 3, P("とうきょう", true, 0), P("と", false, 0));
            b.Token(3, 4, P("に"));
            b.Token(4, 6, P("いく", true, 0));
            var r = Parse(b, text, keepRaw: true);
            Assert.That(r.Text, Is.EqualTo(text));
            Assert.That(r.HasPitchAccent, Is.True);
            Assert.That(r.Tokens.Count, Is.EqualTo(3));
            var t0 = r.Tokens[0];
            Assert.That((t0.Start, t0.End, t0.Utf8Start, t0.Utf8End), Is.EqualTo((0, 3, 0, 9)));
            Assert.That(t0.Surface, Is.EqualTo("東京都"));
            Assert.That(t0.Pronunciation, Is.EqualTo("とうきょうと"));
            Assert.That(t0.PronParts[0].Moras, Is.EqualTo(new[] { "と", "う", "きょ", "う" }));
            Assert.That(t0.Index, Is.EqualTo(0));
            Assert.That(r.Tokens[2].Index, Is.EqualTo(2));
            Assert.That(r.Pronunciation, Is.EqualTo("とうきょうとにいく"));
            Assert.That(r.RawJson, Is.Not.Null);
            Assert.That(Reconstruct(r), Is.EqualTo(text));
        }

        [Test]
        public void RawJson_NotKeptByDefault()
        {
            var b = new AbiJsonBuilder("a");
            b.Token(0, 1, P("え"));
            Assert.That(Parse(b, "a").RawJson, Is.Null);
        }

        [Test]
        public void Emoji_SurrogatePairs()
        {
            string text = "😀あ👨‍👩‍👧い";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 2, S());
            b.Token(2, 3, P("あ", true));
            int zwjEnd = 3 + "👨‍👩‍👧".Length;
            b.Token(3, zwjEnd, S());
            b.Token(zwjEnd, zwjEnd + 1, P("い"));
            var r = Parse(b, text);
            Assert.That(r.Tokens[0].Surface, Is.EqualTo("😀"));
            Assert.That(r.Tokens[0].Utf8End, Is.EqualTo(4));
            Assert.That(r.Tokens[1].Start, Is.EqualTo(2));
            Assert.That(r.Tokens[2].Surface, Is.EqualTo("👨‍👩‍👧"));
            Assert.That(r.Tokens[3].Surface, Is.EqualTo("い"));
            Assert.That(Reconstruct(r), Is.EqualTo(text));
        }

        [Test]
        public void CombiningMarks()
        {
            string text = "e\u0301か\u3099";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 2, P("え", true));
            b.Token(2, 4, P("が"));
            var r = Parse(b, text);
            Assert.That(r.Tokens[0].Surface, Is.EqualTo("e\u0301"));
            Assert.That(r.Tokens[0].Utf8End, Is.EqualTo(3));
            Assert.That(r.Tokens[1].Surface, Is.EqualTo("か\u3099"));
            Assert.That(r.Tokens[1].Utf8End, Is.EqualTo(9));
        }

        [Test]
        public void Whitespace_CRLF_Reconstruction()
        {
            string text = "  あ\r\n\tい  \r\n";
            var b = new AbiJsonBuilder(text);
            b.Token(2, 3, P("あ", true));
            b.Token(6, 7, P("い"));
            var r = Parse(b, text);
            Assert.That(r.Tokens[0].LeadingWhitespace, Is.EqualTo("  "));
            Assert.That(r.Tokens[1].LeadingWhitespace, Is.EqualTo("\r\n\t"));
            Assert.That(r.TrailingWhitespace, Is.EqualTo("  \r\n"));
            Assert.That(Reconstruct(r), Is.EqualTo(text));
        }

        [Test]
        public void EmptyAndWhitespaceOnly()
        {
            var r = Parse(new AbiJsonBuilder(""), "");
            Assert.That(r.Tokens, Is.Empty);
            Assert.That(r.AccentPhrases, Is.Empty);
            Assert.That(r.TrailingWhitespace, Is.EqualTo(""));
            var w = Parse(new AbiJsonBuilder(" \n", ""), " \n");
            Assert.That(w.Tokens, Is.Empty);
            Assert.That(w.TrailingWhitespace, Is.EqualTo(" \n"));
            Assert.That(Reconstruct(w), Is.EqualTo(" \n"));
        }

        [Test]
        public void EmbeddedNulAndControlChars()
        {
            string text = "a\0b\u0001";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("え", true));
            b.Token(1, 2, S());
            b.Token(2, 3, P("び"));
            b.Token(3, 4, S());
            var r = Parse(b, text);
            Assert.That(r.Tokens[1].Surface, Is.EqualTo("\0"));
            Assert.That(r.Tokens[3].Surface, Is.EqualTo("\u0001"));
            Assert.That(Reconstruct(r), Is.EqualTo(text));
        }

        [Test]
        public void NormalizedOffsets_DifferFromOriginal()
        {
            // Full-width digits normalized to ASCII: original 3 bytes each, normalized 1 byte each.
            string text = "１２円";
            string norm = "12円";
            var b = new AbiJsonBuilder(text, norm);
            var t = b.Token(0, 2, 0, 2, P("じゅうに", true, 1));
            t.Semiotic = true; t.SemioticType = "CARDINAL";
            b.Token(2, 3, 2, 3, P("えん"));
            var r = Parse(b, text);
            Assert.That(r.NormalizedText, Is.EqualTo(norm));
            Assert.That(r.HasNormalizationChanges, Is.True);
            var t0 = r.Tokens[0];
            Assert.That(t0.Surface, Is.EqualTo("１２"));
            Assert.That(t0.NormalizedSurface, Is.EqualTo("12"));
            Assert.That((t0.Utf8Start, t0.Utf8End), Is.EqualTo((0, 6)));
            Assert.That((t0.NormalizedUtf8Start, t0.NormalizedUtf8End), Is.EqualTo((0, 2)));
            Assert.That((t0.NormalizedStart, t0.NormalizedEnd), Is.EqualTo((0, 2)));
            Assert.That(t0.IsSemiotic, Is.True);
            Assert.That(t0.SemioticType, Is.EqualTo("CARDINAL"));
            Assert.That(r.Tokens[1].SemioticType, Is.Null);
            Assert.That((r.Tokens[1].NormalizedUtf8Start, r.Tokens[1].NormalizedUtf8End), Is.EqualTo((2, 5)));
        }

        [Test]
        public void LoneSurrogate_InputSkipsSurfaceCheck()
        {
            // The native side sees U+FFFD (3 bytes) for a lone surrogate.
            string text = "a\uD800b";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("え", true));
            var t = b.Token(1, 2, S()); t.Surface = "\uFFFD";
            b.Token(2, 3, P("び"));
            var r = Parse(b, text);
            Assert.That(r.Tokens[1].Surface, Is.EqualTo("\uD800"));
            Assert.That(r.Tokens[2].Utf8Start, Is.EqualTo(4));
        }

        [Test]
        public void UnknownFields_Ignored_AndFieldOrderIrrelevant()
        {
            string json = "{\"tokens\":[{\"pron_parts\":[{\"accent_type\":2,\"x\":{\"y\":[1]},\"phrase_start\":true,\"has_accent\":true,\"pron\":\"あめ\",\"is_special\":false}]," +
                          "\"norm_byte_end\":3,\"new\":null,\"orig_byte_end\":3,\"norm_byte_begin\":0,\"orig_byte_begin\":0}]," +
                          "\"extra\":[true,false],\"has_pitch_accent\":true,\"normalized_text\":\"雨\"}";
            var r = MecariJsonParser.ParseAnalysis(json, "雨", MockBackend.SplitMorasSimple);
            Assert.That(r.Tokens[0].Surface, Is.EqualTo("雨"));
            Assert.That(r.Tokens[0].PronParts[0].AccentType, Is.EqualTo(2));
            Assert.That(r.AccentPhrases[0].AccentType, Is.EqualTo(2));
            Assert.That(r.HasNormalizationChanges, Is.False);
        }

        [Test]
        public void EscapedStringsInJson()
        {
            string text = "\"\\\n";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, S());
            b.Token(1, 2, S());
            var r = Parse(b, text);
            Assert.That(r.Tokens[0].Surface, Is.EqualTo("\""));
            Assert.That(r.Tokens[1].Surface, Is.EqualTo("\\"));
            Assert.That(r.TrailingWhitespace, Is.EqualTo("\n"));
        }

        // ---- invalid native data ------------------------------------------------------

        private static void AssertInconsistent(AbiJsonBuilder b, string text)
        {
            var e = Assert.Throws<MecariAnalysisException>(() => Parse(b, text));
            Assert.That(e!.Status, Is.EqualTo(MecariStatusCode.Internal));
        }

        [Test]
        public void Invalid_OutOfRange()
        {
            var b = new AbiJsonBuilder("ab");
            var t = b.Token(0, 2, P("え")); t.OE = 3;
            AssertInconsistent(b, "ab");
        }

        [Test]
        public void Invalid_NormOutOfRange()
        {
            var b = new AbiJsonBuilder("ab");
            var t = b.Token(0, 2, P("え")); t.NE = 30;
            AssertInconsistent(b, "ab");
        }

        [Test]
        public void Invalid_MidCodePoint()
        {
            var b = new AbiJsonBuilder("日本");
            var t = b.Token(0, 1, P("に")); t.OE = 2;
            AssertInconsistent(b, "日本");
        }

        [Test]
        public void Invalid_MidSurrogatePair()
        {
            var b = new AbiJsonBuilder("😀");
            var t = b.Token(0, 2, S()); t.OE = 2;
            AssertInconsistent(b, "😀");
        }

        [Test]
        public void Invalid_BeginAfterEnd()
        {
            var b = new AbiJsonBuilder("ab");
            var t = b.Token(0, 2, P("え")); t.OB = 2; t.OE = 1;
            AssertInconsistent(b, "ab");
        }

        [Test]
        public void Invalid_Overlap()
        {
            var b = new AbiJsonBuilder("abc");
            b.Token(0, 2, P("え"));
            b.Token(1, 3, P("び"));
            AssertInconsistent(b, "abc");
        }

        [Test]
        public void Invalid_SurfaceMismatch()
        {
            var b = new AbiJsonBuilder("ab");
            var t = b.Token(0, 2, P("え")); t.Surface = "xy";
            AssertInconsistent(b, "ab");
        }

        [Test]
        public void Invalid_NegativeAccentType()
        {
            var b = new AbiJsonBuilder("a");
            b.Token(0, 1, P("え", true, -1));
            AssertInconsistent(b, "a");
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("[]")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[]} trailing")]
        [TestCase("{\"normalized_text\":1,\"tokens\":[]}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[{\"orig_byte_begin\":-1}]}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[{\"orig_byte_begin\":1.5}]}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":{}}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[1]}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[{\"pron_parts\":[1]}]}")]
        [TestCase("{\"tokens\":[]}")]
        [TestCase("{\"normalized_text\":\"a\"}")]
        [TestCase("{\"normalized_text\":\"a\",\"tokens\":[{\"surface\":\"a\"}]}")]
        public void Malformed_Throws(string json)
        {
            Assert.Throws<MecariAnalysisException>(() => MecariJsonParser.ParseAnalysis(json, "a", MockBackend.SplitMorasSimple));
        }

        [Test]
        public void NullArguments()
        {
            Assert.Throws<ArgumentNullException>(() => MecariJsonParser.ParseAnalysis(null!, "a", MockBackend.SplitMorasSimple));
            Assert.Throws<ArgumentNullException>(() => MecariJsonParser.ParseAnalysis("{}", null!, MockBackend.SplitMorasSimple));
            Assert.Throws<ArgumentNullException>(() => MecariJsonParser.ParseAnalysis("{}", "a", (Func<string, IReadOnlyList<string>>)null!));
        }

        // ---- moras --------------------------------------------------------------------

        [Test]
        public void MoraCache_OncePerDistinctPron_NeverForSpecial()
        {
            string text = "雨雨、雨飴";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("あめ", true, 1));
            b.Token(1, 2, P("あめ", true, 1));
            b.Token(2, 3, S("sil-short"));
            b.Token(3, 4, P("あめ", true, 1));
            b.Token(4, 5, P("あめ", true, 0), S("*"), S("∅"));
            var s = new CountingSplitter();
            var r = Parse(b, text, s);
            Assert.That(s.Calls, Is.EqualTo(new[] { "あめ" }));
            Assert.That(r.Tokens[2].PronParts[0].Moras, Is.Empty);
            Assert.That(r.Tokens[2].PronParts[0].IsSpecial, Is.True);
            Assert.That(r.Tokens[2].Pronunciation, Is.EqualTo(""));
            Assert.That(r.Tokens[4].Pronunciation, Is.EqualTo("あめ"));
        }

        [Test]
        public void BackendOverload_UsesBackendSplitter()
        {
            var backend = new MockBackend();
            var b = new AbiJsonBuilder("雨");
            b.Token(0, 1, P("あめ", true, 1));
            var r = MecariJsonParser.ParseAnalysis(b.Build(), "雨", backend);
            Assert.That(backend.SplitMorasCallCount, Is.EqualTo(1));
            Assert.That(r.Tokens[0].PronParts[0].Moras.Count, Is.EqualTo(2));
        }

        // ---- accent phrases -----------------------------------------------------------

        [Test]
        public void Heiban_AllZero()
        {
            string text = "雨が";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("あめ", true, 0));
            b.Token(1, 2, P("が", false, 0));
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(1));
            var ph = r.AccentPhrases[0];
            Assert.That(ph.AccentType, Is.EqualTo(0));
            Assert.That(ph.Pronunciation, Is.EqualTo("あめが"));
            Assert.That(ph.Moras, Is.EqualTo(new[] { "あ", "め", "が" }));
            Assert.That(ph.MoraCount, Is.EqualTo(3));
            Assert.That(ph.Text, Is.EqualTo("雨が"));
            Assert.That((ph.Start, ph.End), Is.EqualTo((0, 2)));
            Assert.That(ph.TokenIndices, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(ph.GetPitchPattern(), Is.EqualTo(new[] { false, true, true }));
        }

        [Test]
        public void Nucleus_InLaterPart_IsOffsetPlusAccentType()
        {
            // とう (0) + きょうと (1): nucleus = 2 + 1 = 3 → とうきょ!うと
            string text = "東京都";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 2, P("とう", true, 0));
            b.Token(2, 3, P("きょうと", false, 1));
            var ph = Parse(b, text).AccentPhrases.Single();
            Assert.That(ph.Moras, Is.EqualTo(new[] { "と", "う", "きょ", "う", "と" }));
            Assert.That(ph.AccentType, Is.EqualTo(3));
            Assert.That(ph.GetPitchPattern(), Is.EqualTo(new[] { false, true, true, false, false }));
        }

        [Test]
        public void FirstPositiveWins()
        {
            string text = "abc";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("かき", true, 0));
            b.Token(1, 2, P("くけ", false, 2));
            b.Token(2, 3, P("こさ", false, 1));
            Assert.That(Parse(b, text).AccentPhrases.Single().AccentType, Is.EqualTo(4));
        }

        [Test]
        public void Atamadaka_FirstPart()
        {
            var b = new AbiJsonBuilder("ab");
            b.Token(0, 1, P("あめ", true, 1));
            b.Token(1, 2, P("が"));
            var ph = Parse(b, "ab").AccentPhrases.Single();
            Assert.That(ph.AccentType, Is.EqualTo(1));
            Assert.That(ph.GetPitchPattern(), Is.EqualTo(new[] { true, false, false }));
        }

        [Test]
        public void NoAccentInfo_IsNullNotZero()
        {
            string text = "ab";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("え", true, null, hasAccent: false));
            b.Token(1, 2, P("び", false, 3, hasAccent: false));
            var r = Parse(b, text);
            Assert.That(r.Tokens[1].PronParts[0].AccentType, Is.Null, "has_accent=false → part accent null");
            var ph = r.AccentPhrases.Single();
            Assert.That(ph.AccentType, Is.Null);
            Assert.That(ph.GetPitchPattern(), Is.Empty);
        }

        [Test]
        public void AccentTypeMissing_IsZero_LikePymecari()
        {
            // pymecari _convert.py: int(raw.get("accent_type", 0)) when has_accent.
            var b = new AbiJsonBuilder("ab");
            var p0 = P("え", true, null); p0.OmitAccentType = true;
            b.Token(0, 1, p0);
            var p1 = P("び", false, null); p1.OmitAccentType = true;
            b.Token(1, 2, p1);
            var r = Parse(b, "ab");
            Assert.That(r.Tokens[0].PronParts[0].HasAccent, Is.True);
            Assert.That(r.Tokens[0].PronParts[0].AccentType, Is.EqualTo(0));
            Assert.That(r.Tokens[1].PronParts[0].AccentType, Is.EqualTo(0));
            Assert.That(r.AccentPhrases.Single().AccentType, Is.EqualTo(0));
        }

        [Test]
        public void AccentTypeExplicitNull_WithHasAccent_Throws()
        {
            // pymecari raises AnalysisError (int(None)); uMecari throws MecariAnalysisException.
            var b = new AbiJsonBuilder("a");
            b.Token(0, 1, P("え", true, null));
            Assert.Throws<MecariAnalysisException>(() => Parse(b, "a"));
        }

        [Test]
        public void NonPitchModel_NoPhrases_PartsNull()
        {
            string text = "雨が";
            var b = new AbiJsonBuilder(text, pitch: false);
            b.Token(0, 1, P("あめ", true, 1));
            b.Token(1, 2, P("が", false, 0));
            var r = Parse(b, text);
            Assert.That(r.HasPitchAccent, Is.False);
            Assert.That(r.AccentPhrases, Is.Empty);
            foreach (var t in r.Tokens)
                foreach (var p in t.PronParts)
                {
                    Assert.That(p.HasAccent, Is.False);
                    Assert.That(p.AccentType, Is.Null);
                    Assert.That(p.PhraseStart, Is.False);
                }
        }

        [Test]
        public void NonPitchModel_ClaimedAccentIsDropped()
        {
            string json = "{\"normalized_text\":\"a\",\"has_pitch_accent\":false,\"tokens\":[{\"orig_byte_begin\":0,\"orig_byte_end\":1,\"norm_byte_begin\":0,\"norm_byte_end\":1," +
                          "\"pron_parts\":[{\"pron\":\"え\",\"has_accent\":true,\"phrase_start\":true,\"accent_type\":1}]}]}";
            var r = MecariJsonParser.ParseAnalysis(json, "a", MockBackend.SplitMorasSimple);
            Assert.That(r.Tokens[0].PronParts[0].AccentType, Is.Null);
            Assert.That(r.AccentPhrases, Is.Empty);
        }

        [Test]
        public void SpecialParts_Skipped_AndPhraseBoundaries()
        {
            string text = "雨、空。";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, P("あめ", true, 1));
            b.Token(1, 2, S("sil-short"));
            b.Token(2, 3, P("そら", true, 1));
            b.Token(3, 4, S());
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(2));
            var p0 = r.AccentPhrases[0];
            var p1 = r.AccentPhrases[1];
            Assert.That(p0.Index, Is.EqualTo(0));
            Assert.That(p1.Index, Is.EqualTo(1));
            Assert.That(p0.Text, Is.EqualTo("雨"));
            Assert.That(p0.TokenIndices, Is.EqualTo(new[] { 0 }));
            Assert.That(p1.Text, Is.EqualTo("空"));
            Assert.That(p1.TokenIndices, Is.EqualTo(new[] { 2 }));
            Assert.That(p1.Parts.Single(), Is.EqualTo(new MecariPartRef(2, 0)));
            Assert.That(r.Tokens[1].PronParts[0].HasAccent, Is.False);
        }

        [Test]
        public void LeadingSpecialAndNoPhraseStart_OpensPhraseAtFirstNonSpecial()
        {
            string text = "「雨」";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 1, S());
            b.Token(1, 2, P("あめ", false, 1));
            b.Token(2, 3, S());
            var ph = Parse(b, text).AccentPhrases.Single();
            Assert.That(ph.Text, Is.EqualTo("雨"));
            Assert.That(ph.AccentType, Is.EqualTo(1));
        }

        [Test]
        public void PhraseStartingMidToken_SharesToken()
        {
            string text = "東京都庁";
            var b = new AbiJsonBuilder(text);
            b.Token(0, 2, P("とう", true, 0), P("きょう", false, 0));
            b.Token(2, 4, P("と", false, 0), P("ちょう", true, 1));
            var r = Parse(b, text);
            Assert.That(r.AccentPhrases.Count, Is.EqualTo(2));
            var a = r.AccentPhrases[0];
            var c = r.AccentPhrases[1];
            Assert.That(a.Pronunciation, Is.EqualTo("とうきょうと"));
            Assert.That(a.AccentType, Is.EqualTo(0));
            Assert.That(a.TokenIndices, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(a.Parts, Is.EqualTo(new[] { new MecariPartRef(0, 0), new MecariPartRef(0, 1), new MecariPartRef(1, 0) }));
            Assert.That(c.Pronunciation, Is.EqualTo("ちょう"));
            Assert.That(c.AccentType, Is.EqualTo(1));
            Assert.That(c.TokenIndices, Is.EqualTo(new[] { 1 }));
            Assert.That(c.Parts.Single(), Is.EqualTo(new MecariPartRef(1, 1)));
            Assert.That((c.Start, c.End), Is.EqualTo((2, 4)), "covers the whole shared token");
            Assert.That(a.End, Is.EqualTo(4));
        }

        [Test]
        public void MixedAccentAndNoAccentParts()
        {
            var b = new AbiJsonBuilder("ab");
            b.Token(0, 1, P("えー", true, null, hasAccent: false));
            b.Token(1, 2, P("びー", false, 1));
            var ph = Parse(b, "ab").AccentPhrases.Single();
            // A nucleus found only after a part without accent information is not used, the phrase accent is
            // unknown (same rule as pymecari since b481dc9; before that pymecari gave 3).
            Assert.That(ph.AccentType, Is.Null);
            Assert.That(ph.MoraCount, Is.EqualTo(4));
        }

        [Test]
        public void NoAccentPartWithoutKanaMoras_DoesNotMakePhraseUnknown()
        {
            // Same rule as MecariProsody and pymecari: a has_accent == false part with no kana mora cannot hold
            // the nucleus, so the nucleus found after it is kept.
            var b = new AbiJsonBuilder("abc");
            b.Token(0, 1, P("えー", true, 0));
            b.Token(1, 2, P("A", false, null, hasAccent: false));
            b.Token(2, 3, P("びー", false, 1));
            var ph = Parse(b, "abc").AccentPhrases.Single();
            Assert.That(ph.AccentType, Is.EqualTo(3));
            Assert.That(ph.MoraCount, Is.EqualTo(4));
        }

        [Test]
        public void BuildAccentPhrases_Direct()
        {
            var b = new AbiJsonBuilder("ab");
            b.Token(0, 1, P("か", true, 0));
            b.Token(1, 2, P("き", true, 1));
            var r = Parse(b, "ab");
            var phrases = MecariJsonParser.BuildAccentPhrases("ab", r.Tokens);
            Assert.That(phrases.Select(p => p.AccentType), Is.EqualTo(new int?[] { 0, 1 }));
            Assert.That(MecariJsonParser.BuildAccentPhrases("", Array.Empty<MecariToken>()), Is.Empty);
        }

        [Test]
        public void PitchPattern_Helper()
        {
            Assert.That(MecariPitch.Pattern(4, 0), Is.EqualTo(new[] { false, true, true, true }));
            Assert.That(MecariPitch.Pattern(4, 1), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(MecariPitch.Pattern(4, 2), Is.EqualTo(new[] { false, true, false, false }));
            Assert.That(MecariPitch.Pattern(4, 4), Is.EqualTo(new[] { false, true, true, true }));
            Assert.That(MecariPitch.Pattern(1, 0), Is.EqualTo(new[] { false }));
            Assert.That(MecariPitch.Pattern(3, null), Is.Empty);
            Assert.That(MecariPitch.Pattern(0, 1), Is.Empty);
        }

        // ---- engine / build info ------------------------------------------------------

        [TestCase("{\"has_pitch_accent\":true,\"pron_type\":\"prons\",\"model_kind\":\"linear_accent\"}", true, MecariPronType.Prons, MecariModelKind.LinearAccent)]
        [TestCase("{\"has_pitch_accent\":false,\"pron_type\":\"readings\",\"model_kind\":\"linear_pron_only\",\"x\":[1]}", false, MecariPronType.Readings, MecariModelKind.LinearPronOnly)]
        [TestCase("{\"pron_type\":\"tenji\"}", false, MecariPronType.Tenji, MecariModelKind.Unknown)]
        [TestCase("{\"pron_type\":\"future\",\"model_kind\":\"transformer\"}", false, MecariPronType.Unknown, MecariModelKind.Unknown)]
        [TestCase("{\"pron_type\":null,\"model_kind\":null}", false, MecariPronType.Unknown, MecariModelKind.Unknown)]
        public void EngineInfo(string json, bool pitch, MecariPronType pron, MecariModelKind kind)
        {
            var i = MecariJsonParser.ParseEngineInfo(json);
            Assert.That(i.HasPitchAccent, Is.EqualTo(pitch));
            Assert.That(i.PronType, Is.EqualTo(pron));
            Assert.That(i.ModelKind, Is.EqualTo(kind));
        }

        [Test]
        public void EngineInfo_Malformed()
        {
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseEngineInfo("{"));
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseEngineInfo("[]"));
        }

        [Test]
        public void BuildInfo()
        {
            var bi = MecariJsonParser.ParseBuildInfo("{\"abi_version\":1,\"pymecari_native_version\":\"0.1.0\",\"upstream_commit\":\"8c688b8\",\"compiler\":\"clang 19.1.0\",\"extra\":{\"a\":1}}");
            Assert.That(bi.AbiVersion, Is.EqualTo(1));
            Assert.That(bi.NativeVersion, Is.EqualTo("0.1.0"));
            Assert.That(bi.UpstreamCommit, Is.EqualTo("8c688b8"));
            Assert.That(bi.Compiler, Is.EqualTo("clang 19.1.0"));
            Assert.That(bi.Fields.ContainsKey("extra"), Is.True);
            var bi2 = MecariJsonParser.ParseBuildInfo("{\"native_version\":\"2\",\"upstream_commit\":null}");
            Assert.That(bi2.NativeVersion, Is.EqualTo("2"));
            Assert.That(bi2.AbiVersion, Is.Null);
            Assert.That(bi2.UpstreamCommit, Is.Null);
            Assert.That(MecariJsonParser.ParseBuildInfo("[]").Fields, Is.Empty);
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseBuildInfo("{\"a\":"));
        }

        [Test]
        public void StringArray()
        {
            Assert.That(MecariJsonParser.ParseStringArray("[\"きょ\",\"う\",\"\\u30fc\",\"😀\"]"), Is.EqualTo(new[] { "きょ", "う", "ー", "😀" }));
            Assert.That(MecariJsonParser.ParseStringArray("[]"), Is.Empty);
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseStringArray("[1]"));
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseStringArray("{}"));
            Assert.Throws<MecariNativeException>(() => MecariJsonParser.ParseStringArray("[\"a\"] x"));
        }

        [Test]
        public void LargeInput_ManyTokens()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 2000; i++) sb.Append("あ😀 ");
            string text = sb.ToString();
            var b = new AbiJsonBuilder(text);
            for (int i = 0; i < 2000; i++)
            {
                int s = i * 4;
                b.Token(s, s + 1, P("あ", i % 3 == 0, i % 2));
                b.Token(s + 1, s + 3, S());
            }
            var r = Parse(b, text);
            Assert.That(r.Tokens.Count, Is.EqualTo(4000));
            Assert.That(Reconstruct(r), Is.EqualTo(text));
            Assert.That(r.Tokens[3999].Utf8End, Is.EqualTo(Encoding.UTF8.GetByteCount(text) - 1));
        }
    }
}
