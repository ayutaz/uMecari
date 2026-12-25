#nullable enable
#if UMECARI_CANDIDATE
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace UMecari.Tests.Interop
{
    [TestFixture]
    public sealed class CandidateTests
    {
        private const string Kana = "とーきょーの 23く";
        private const string Cells = "⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩";
        private const string Source = "東京の23区";
        private static byte[] Data(string name) => File.ReadAllBytes(Path.Combine(
            Environment.GetEnvironmentVariable("UMECARI_CANDIDATE_MODELS")!, name + ".bin"));

        [Test]
        public async System.Threading.Tasks.Task OptionalCache()
        {
            string dir = Environment.GetEnvironmentVariable("UMECARI_CACHE_TEST_ROOT")!;
            var manager = new MecariModelManager(dir) { OfflineMode = true };
            foreach (MecariOptionalModel item in Enum.GetValues(typeof(MecariOptionalModel)))
            {
                string dest = MecariOptionalModels.PathFor(item, manager);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                string source = item == MecariOptionalModel.Whitespace ?
                    Environment.GetEnvironmentVariable("UMECARI_WHITESPACE")! :
                    Path.Combine(Environment.GetEnvironmentVariable("UMECARI_CANDIDATE_MODELS")!, Path.GetFileName(dest));
                File.Copy(source, dest);
                Assert.AreEqual(dest, await MecariOptionalModels.EnsureAsync(item, manager));
                var time = File.GetLastWriteTimeUtc(dest);
                using (var file = File.Open(dest, FileMode.Open, FileAccess.ReadWrite))
                {
                    int first = file.ReadByte();
                    file.Position = 0;
                    file.WriteByte((byte)(first ^ 1));
                }
                File.SetLastWriteTimeUtc(dest, time);
                var ex = Assert.ThrowsAsync<MecariModelException>(async () => await MecariOptionalModels.EnsureAsync(item, manager));
                Assert.AreEqual(MecariModelErrorKind.IntegrityMismatch, ex!.Kind);
                Assert.True(MecariOptionalModels.Delete(item, manager));
                Assert.False(File.Exists(dest));
                Assert.ThrowsAsync<MecariModelException>(async () => await MecariOptionalModels.EnsureAsync(item, manager));
            }
        }

        [Test]
        public void ExplicitLtsv()
        {
            const string sentence = "surface:東京\teos:true\n";
            using var a = MecariAnalyzer.CreateFromBytes(Data("mecari_prons_pitch"));
            if (Environment.GetEnvironmentVariable("UMECARI_EXPECT_MINOR") == "8")
            {
                Assert.Throws<NotSupportedException>(() => a.LtsvToCorpus(sentence));
                Assert.IsNotEmpty(a.Analyze("東京").Pronunciation);
                return;
            }
            var result = a.LtsvToCorpus(sentence, ltsv: true);
            StringAssert.StartsWith("surface:東京\t", result);
            StringAssert.EndsWith("\n\n", result);
            StringAssert.Contains("東京", a.LtsvToCorpus(sentence));
            Assert.AreEqual(a.LtsvToCorpus(sentence), a.LtsvToCorpus(result));
            var failure = Assert.Throws<MecariAnalysisException>(() => a.LtsvToCorpus("token_type:private", true));
            StringAssert.DoesNotContain("private", failure!.Message);
            Assert.Throws<MecariAnalysisException>(() => a.LtsvToCorpus(sentence + "surface:京都\teos:true\n"));
            Assert.Throws<ArgumentException>(() => a.LtsvToCorpus("\ud800"));
            a.Dispose();
            Assert.Throws<ObjectDisposedException>(() => a.LtsvToCorpus(sentence));
        }

        [Test]
        public void Rules()
        {
            Assert.AreEqual(Cells, MecariBraille.KanaToBraille(Kana).Output);
            Assert.AreEqual("とーきょーの　23く", MecariBraille.BrailleToHiragana(Cells).Output);
            Assert.Throws<ArgumentException>(() => MecariBraille.KanaToBraille("あ漢字"));
            Assert.Throws<ArgumentException>(() => MecariBraille.KanaToBraille("\ud800"));
            Assert.AreEqual("😀あ", MecariBraille.BrailleToHiragana("😀⠁").Output);
            foreach (string text in new[] { "", "  ", "きって", "がっこう", "12.5", "きゃく" })
            {
                var result = MecariBraille.KanaToBraille(text);
                if (text.Length > 0) Assert.AreEqual(text.Length, result.Edits.Last().End);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Japanese(bool align)
        {
            var model = Data("mecari_tenji");
            var spaces = File.ReadAllBytes(Environment.GetEnvironmentVariable("UMECARI_WHITESPACE")!);
            using var converter = new MecariBraille(model, spaces, align ? Data("mecari_pron_aligner") : null);
            var kana = converter.ToSpacedKana(Source);
            Assert.AreEqual(Kana, kana.Output);
            var direct = converter.ToBraille(Source);
            Assert.AreEqual(Cells, direct.Output);
            Assert.AreEqual(MecariBraille.KanaToBraille(kana.Output).Output, direct.Output);
            Assert.AreEqual(Source.Length, direct.Edits.Last().End);
            Assert.AreEqual(Cells.Length, direct.Edits.Last().OutputEnd);
            converter.Dispose();
            Assert.Throws<ObjectDisposedException>(() => converter.ToBraille(Source));
            Assert.Throws<ArgumentException>(() => new MecariBraille(model, Array.Empty<byte>()));
            Assert.Throws<ArgumentException>(() => new MecariBraille(Array.Empty<byte>(), spaces));
            Assert.Throws<ArgumentException>(() => new MecariBraille(Array.Empty<byte>(), Array.Empty<byte>()));
            Assert.Throws<MecariModelException>(() => new MecariBraille(model, new byte[32]));
        }

        [Test]
        public void Helpers()
        {
            using var aligner = new MecariPronAligner(Data("mecari_pron_aligner"));
            Assert.AreEqual("たけい", aligner.ToPron("武井", "たけい"));
            foreach (bool robust in new[] { false, true })
            {
                var parts = aligner.Align("東京", "とうきょう", out var cost, robust);
                Assert.NotNull(cost);
                Assert.AreEqual("東京", string.Concat(parts.Select(p => p.Surface)));
                Assert.AreEqual("とうきょう", string.Concat(parts.Select(p => p.Reading)));
            }
            using var converter = new MecariForeignConverter(Data("mecari_foreign_to_kana"));
            Assert.AreEqual("えんぺらー", converter.Convert("emperor")[0].Pron);
            Assert.IsEmpty(converter.Convert(""));
        }

        [TestCase("readings", MecariPronType.Readings)]
        [TestCase("readings_pitch", MecariPronType.Readings)]
        [TestCase("prons", MecariPronType.Prons)]
        [TestCase("prons_pitch", MecariPronType.Prons)]
        [TestCase("tenji", MecariPronType.Tenji)]
        public void FiveModels(string name, MecariPronType type)
        {
            using var a = MecariAnalyzer.CreateFromBytes(Data("mecari_" + name));
            Assert.AreEqual(type, a.ModelInfo.PronType);
            var input = new[] { "😀今日", "東京", "", "本", "東京" };
            var batch = a.AnalyzePronunciationBatch(input, 2);
            Assert.AreEqual(input.Select(t => a.Analyze(t).Pronunciation), batch.Select(x => x.Value));
            Assert.IsTrue(batch.All(x => x.Status == MecariStatusCode.Ok));
            var cancelled = a.AnalyzePronunciationBatch(input, 1, new System.Threading.CancellationToken(true));
            Assert.IsTrue(cancelled.All(x => x.Status == MecariStatusCode.Cancelled));
            Assert.IsNotEmpty(a.Compact("😀今日はｶﾞ"));
            Assert.AreEqual(name.EndsWith("_pitch", StringComparison.Ordinal), a.ModelInfo.HasPitchAccent);
            if (type == MecariPronType.Tenji)
                Assert.Throws<MecariAnalysisException>(() => a.ForeignToKana("emperor"));
            else
            {
                Assert.AreEqual("えんぺらー", a.ForeignToKana("emperor")[0].Pron);
                StringAssert.EndsWith("は晴れ\n", a.MarkupToCorpus("今日{こんにち}は晴れ"));
                StringAssert.Contains("surface:は晴れ\tpron:*\ttoken_type:LITERAL", a.MarkupToCorpus("今日{こんにち}は晴れ", true));
                Assert.IsNotEmpty(a.Diagnostics("東京"));
                var dictionary = MecariDictionary.Parse("今日\tこんにち");
                var changed = a.AnalyzeWith("今日は晴れ", dictionary);
                StringAssert.StartsWith("こんにち", changed.Pronunciation);
                if (a.ModelInfo.HasPitchAccent)
                {
                    var flat = a.AnalyzeWith("今日", MecariDictionary.Parse("今日\tこんにち\t0"));
                    Assert.AreEqual(0, flat.AccentPhrases[0].AccentType);
                }
                Assert.AreEqual("１２", a.Analyze("１２", false, false).NormalizedText);
            }
            foreach (var text in new[] { Source, "東京へ行く", "平成", "五", "十九", "三百五十五", "二〇二六",
                "〇三", "3000本", "3千3百円", "一万円", "12.5%", "1/3", "12:34", "東京  駅 " })
            {
                var r = a.Analyze(text);
                Assert.AreEqual(r.Pronunciation, a.AnalyzePronunciation(text));
                Assert.IsNotEmpty(r.Pronunciation);
                if (type == MecariPronType.Tenji) Assert.IsFalse(r.HasPitchAccent);
            }
        }
    }
}
#endif
