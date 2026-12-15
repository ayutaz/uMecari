#nullable enable
using System;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Json;

namespace UMecari.Tests.Backend
{
    [TestFixture]
    public sealed class MockBackendTests
    {
        private static readonly byte[] Model = Encoding.ASCII.GetBytes("MOCKMODEL");

        [Test]
        public void Identity_IsNotRealInference()
        {
            var b = new MockBackend();
            Assert.That(b.IsRealInference, Is.False);
            Assert.That(b.Name, Is.EqualTo("mock"));
            Assert.That(b.AbiVersion, Is.EqualTo(1u));
            var info = MecariJsonParser.ParseBuildInfo(b.BuildInfoJson);
            Assert.That(info.AbiVersion, Is.EqualTo(1));
            Assert.That(info.NativeVersion, Is.EqualTo("mock"));
        }

        [TestCase(true, MecariPronType.Prons, MecariModelKind.LinearAccent)]
        [TestCase(false, MecariPronType.Readings, MecariModelKind.LinearPronOnly)]
        [TestCase(false, MecariPronType.Tenji, MecariModelKind.LinearPronOnly)]
        public void EngineInfo_ReflectsOptions(bool pitch, MecariPronType pron, MecariModelKind kind)
        {
            var b = new MockBackend(pitch, pron);
            using var e = b.CreateEngine(Model, 0);
            var info = MecariJsonParser.ParseEngineInfo(e.InfoJson);
            Assert.That(info.HasPitchAccent, Is.EqualTo(pitch));
            Assert.That(info.PronType, Is.EqualTo(pron));
            Assert.That(info.ModelKind, Is.EqualTo(kind));
        }

        [Test]
        public void CreateEngine_EmptyBytes_ThrowsModelException()
        {
            var ex = Assert.Throws<MecariModelException>(() => new MockBackend().CreateEngine(ReadOnlySpan<byte>.Empty, 0));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.LoadFailed));
        }

        [Test]
        public void CreateEngine_BadPrefix_ThrowsModelException()
        {
            var b = new MockBackend();
            var ex = Assert.Throws<MecariModelException>(() => b.CreateEngine(Encoding.ASCII.GetBytes("BAD model"), 0));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.LoadFailed));
            Assert.That(b.LiveEngineCount, Is.EqualTo(0));
        }

        [Test]
        public void Json_IsValidAbiV1_AndParses()
        {
            var b = new MockBackend();
            using var e = b.CreateEngine(Model, 0);
            const string text = "今日は ABC、1🎉";
            string json = e.AnalyzeJson(text);
            // Generic JSON parse (structure) + typed parse.
            var root = (System.Collections.Generic.Dictionary<string, object?>)MecariJsonReader.ParseValue(json)!;
            Assert.That(root.ContainsKey("normalized_text"));
            Assert.That(root.ContainsKey("has_normalization_changes"));
            Assert.That(root.ContainsKey("has_pitch_accent"));
            Assert.That(root.ContainsKey("trailing_whitespace"));
            Assert.That(root.ContainsKey("tokens"));
            var tok0 = (System.Collections.Generic.Dictionary<string, object?>)((System.Collections.Generic.List<object?>)root["tokens"]!)[0]!;
            foreach (var k in new[] { "surface", "normalized_surface", "leading_whitespace", "orig_byte_begin", "orig_byte_end", "norm_byte_begin", "norm_byte_end", "is_semiotic", "semiotic_type", "pron_parts" })
                Assert.That(tok0.ContainsKey(k), k);

            var r = MecariJsonParser.ParseAnalysis(json, text, b);
            Assert.That(string.Concat(r.Tokens.Select(t => t.LeadingWhitespace + t.Surface)) + r.TrailingWhitespace, Is.EqualTo(text));
            Assert.That(r.Tokens.Select(t => t.Surface), Is.EqualTo(new[] { "今", "日", "は", "A", "B", "C", "、", "1", "🎉" }));
            Assert.That(r.Tokens[2].Pronunciation, Is.EqualTo("は"));
            Assert.That(r.Tokens[3].PronParts[0].IsForeignScript, Is.True);
            Assert.That(r.Tokens[6].PronParts[0].IsSpecial, Is.True);
            Assert.That(r.Tokens[7].IsSemiotic, Is.True);
            Assert.That(r.Tokens[7].SemioticType, Is.EqualTo("CARDINAL"));
            Assert.That(r.Tokens[8].PronParts[0].IsSpecial, Is.True, "emoji is a symbol -> special");
            Assert.That(r.Tokens[3].LeadingWhitespace, Is.EqualTo(" "));
        }

        [Test]
        public void Output_IsDeterministic()
        {
            var b1 = new MockBackend();
            var b2 = new MockBackend();
            using var e1 = b1.CreateEngine(Model, 0);
            using var e2 = b2.CreateEngine(Model, 0);
            const string text = "東京都に行きます。";
            Assert.That(e1.AnalyzeJson(text), Is.EqualTo(e2.AnalyzeJson(text)));
            Assert.That(e1.AnalyzeJson(text), Is.EqualTo(e1.AnalyzeJson(text)));
        }

        [Test]
        public void Pitch_ProducesPhrases_NonPitch_DoesNot()
        {
            const string text = "あいうえおかきく";
            var pitch = new MockBackend(true);
            using (var e = pitch.CreateEngine(Model, 0))
            {
                var r = MecariJsonParser.ParseAnalysis(e.AnalyzeJson(text), text, pitch);
                Assert.That(r.HasPitchAccent, Is.True);
                // phrases start at non-special tokens 0, 3, 6
                Assert.That(r.AccentPhrases.Count, Is.EqualTo(3));
                Assert.That(r.AccentPhrases.Select(p => p.AccentType), Is.EqualTo(new int?[] { 0, 1, 0 }));
                Assert.That(r.AccentPhrases[0].Pronunciation, Is.EqualTo("あいう"));
                Assert.That(r.Tokens.All(t => t.PronParts.All(p => p.HasAccent && p.AccentType.HasValue)));
            }
            var flat = new MockBackend(false);
            using (var e = flat.CreateEngine(Model, 0))
            {
                var r = MecariJsonParser.ParseAnalysis(e.AnalyzeJson(text), text, flat);
                Assert.That(r.HasPitchAccent, Is.False);
                Assert.That(r.AccentPhrases, Is.Empty);
                Assert.That(r.Tokens.All(t => t.PronParts.All(p => !p.HasAccent && p.AccentType == null)));
            }
        }

        [Test]
        public void AnalyzeJsonUtf8_InvalidUtf8_ThrowsInvalidArgument()
        {
            var b = new MockBackend();
            using var e = b.CreateEngine(Model, 0);
            var ex = Assert.Throws<MecariAnalysisException>(() => e.AnalyzeJsonUtf8(new byte[] { 0x61, 0xFF, 0xFE, 0x62 }));
            Assert.That(ex!.Status, Is.EqualTo(MecariStatusCode.InvalidArgument));
            Assert.Throws<MecariAnalysisException>(() => e.AnalyzeJsonUtf8(new byte[] { 0xE3, 0x81 })); // truncated
        }

        [Test]
        public void EmbeddedNul_IsEscapedAndRoundTrips()
        {
            var b = new MockBackend();
            using var e = b.CreateEngine(Model, 0);
            const string text = "a\0b";
            string json = e.AnalyzeJson(text);
            StringAssert.Contains("\\u0000", json);
            var r = MecariJsonParser.ParseAnalysis(json, text, b);
            Assert.That(string.Concat(r.Tokens.Select(t => t.LeadingWhitespace + t.Surface)) + r.TrailingWhitespace, Is.EqualTo(text));
            var r2 = MecariJsonParser.ParseAnalysis(e.AnalyzeJsonUtf8(Encoding.UTF8.GetBytes(text)), text, b);
            Assert.That(r2.Tokens.Count, Is.EqualTo(r.Tokens.Count));
        }

        [Test]
        public void SplitMorasSimple_JoinsSmallKana()
        {
            Assert.That(MockBackend.SplitMorasSimple("きゃっと"), Is.EqualTo(new[] { "きゃ", "っ", "と" }));
            Assert.That(MockBackend.SplitMorasSimple("シュークリーム"), Is.EqualTo(new[] { "シュ", "ー", "ク", "リ", "ー", "ム" }));
            Assert.That(MockBackend.SplitMorasSimple("ゃa🎉"), Is.EqualTo(new[] { "ゃ", "a", "🎉" }));
            Assert.That(MockBackend.SplitMorasSimple(""), Is.Empty);
            var b = new MockBackend();
            Assert.That(b.CountMoras("きょうと"), Is.EqualTo(3));
            Assert.That(b.SplitMoras("きょう").Count, Is.EqualTo(2));
            Assert.That(b.SplitMorasCallCount, Is.EqualTo(1));
        }

        [Test]
        public void IsSpecialPron_And_Normalize()
        {
            var b = new MockBackend();
            Assert.That(b.IsSpecialPron("∅"), Is.True);
            Assert.That(b.IsSpecialPron("*"), Is.True);
            Assert.That(b.IsSpecialPron("sil-short"), Is.True);
            Assert.That(b.IsSpecialPron("か"), Is.False);
            Assert.That(b.Normalize("ＡＢＣ", false), Is.EqualTo("ＡＢＣ"));
        }

        [Test]
        public void Engine_Dispose_IsIdempotent_AndBlocksLaterCalls()
        {
            var b = new MockBackend();
            var e = b.CreateEngine(Model, 0);
            Assert.That(b.LiveEngineCount, Is.EqualTo(1));
            e.Dispose();
            e.Dispose();
            Assert.That(e.IsDisposed, Is.True);
            Assert.That(b.LiveEngineCount, Is.EqualTo(0));
            Assert.Throws<ObjectDisposedException>(() => e.AnalyzeJson("a"));
            Assert.Throws<ObjectDisposedException>(() => _ = e.InfoJson);
        }
    }
}
