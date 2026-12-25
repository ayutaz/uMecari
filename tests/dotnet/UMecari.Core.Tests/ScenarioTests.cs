#nullable enable
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UMecari.Tests.Interop;

namespace UMecari.Tests
{
    public sealed class ScenarioTests
    {
        [TestCase(',')]
        [TestCase('\t')]
        public void Quoting(char separator)
        {
            var rows = new[] { new[] { "0001", "  <>", "a,b\tc\r\n\"quoted\"", "" }, new[] { "" } };
            var csv = ScenarioTable.Write(rows, separator);
            Assert.AreEqual(rows, ScenarioTable.Parse("\uFEFF" + csv, separator));
            Assert.Throws<FormatException>(() => ScenarioTable.Parse("a,\"b"));
            Assert.Throws<FormatException>(() => ScenarioTable.Parse("\"a\"b"));
            StringAssert.Contains("' =1", ScenarioTable.Write(new[] { new[] { " =1" } }, separator, true));
        }

        [Test]
        public void PreserveOutput()
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "original");
                Assert.Throws<IOException>(() => ScenarioTable.Save(path, "overwrite"));
                Assert.AreEqual("original", ScenarioTable.ReadUtf8(path));
                string marker = path + ".umecari-lock~";
                File.WriteAllText(marker, "other writer");
                try
                {
                    Assert.Throws<IOException>(() => ScenarioTable.Save(path, "conflict", true));
                    Assert.AreEqual("other writer", File.ReadAllText(marker));
                    Assert.AreEqual("original", ScenarioTable.ReadUtf8(path));
                }
                finally { File.Delete(marker); }
                Assert.Throws<System.Text.EncoderFallbackException>(() => ScenarioTable.Save(path, "\ud800", true));
                Assert.IsFalse(File.Exists(marker));
                Assert.AreEqual("original", ScenarioTable.ReadUtf8(path));
                ScenarioTable.Save(path, "replacement", true);
                Assert.AreEqual("replacement", ScenarioTable.ReadUtf8(path));
                File.WriteAllBytes(path, new byte[] { 255 });
                Assert.Throws<System.Text.DecoderFallbackException>(() => ScenarioTable.ReadUtf8(path));

                Directory.CreateDirectory(marker);
                try
                {
                    Assert.Catch<IOException>(() => ScenarioTable.Save(path, "blocked", true));
                    Assert.IsTrue(Directory.Exists(marker));
                    CollectionAssert.AreEqual(new byte[] { 255 }, File.ReadAllBytes(path));
                }
                finally { Directory.Delete(marker); }

                for (int attempt = 0; attempt < 16; attempt++)
                {
                    File.Delete(path);
                    int winners = 0;
                    int winner = -1;
                    System.Threading.Tasks.Parallel.For(0, 32, i =>
                    {
                        try { ScenarioTable.Save(path, $"row {i}"); }
                        catch (IOException) { return; }
                        System.Threading.Interlocked.Increment(ref winners);
                        System.Threading.Interlocked.Exchange(ref winner, i);
                    });
                    Assert.AreEqual(1, winners);
                    Assert.AreEqual($"row {winner}", ScenarioTable.ReadUtf8(path));
                    Assert.IsFalse(File.Exists(marker));
                }
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void DictionaryPriority()
        {
            var d = MecariDictionary.Parse("\uFEFF # note\n京\tきょう\n京都\tみやこ\n京都\tきょうと\t0\n");
            Assert.AreEqual(1, d.DuplicateCount);
            var quoted = MecariDictionary.Parse("\"京\"\"都\"\t\" みやこ \"\t\" 0 \"");
            Assert.AreEqual("みやこ", MecariDictionary.Parse(quoted.ToTsv()).Match("京\"都")[0].Reading);
            Assert.Throws<FormatException>(() => MecariDictionary.Parse(" 京都\tみやこ"));
            Assert.AreEqual(0, d.Match("東京都")[0].Accent);
            Assert.IsEmpty(d.Match("東京都", wholeKanjiRun: true));
            Assert.AreEqual("ひがし", d.Match("東京都", new[] { new MecariOverride(0, 2, "ひがし") })[0].Reading);
            Assert.Throws<ArgumentException>(() => d.Match("😀", new[] { new MecariOverride(0, 1, "あ") }));
            Assert.Throws<FormatException>(() => MecariDictionary.Parse("駅\tえ{き}"));
            Assert.AreEqual(d.ToTsv(), MecariDictionary.Parse(d.ToTsv()).ToTsv());
        }

        [Test]
        public void Ranges()
        {
            var spans = new[] { new ScenarioRuby(2, 4, "きょう"), new ScenarioRuby(5, 6, "ほん"), new ScenarioRuby(7, 8, "よ") };
            const string s = "😀今日、本を読む";
            Assert.AreEqual("😀<ruby=きょう>今日</ruby>、<ruby=ほん>本</ruby>を<ruby=よ>読</ruby>む",
                ScenarioRuby.Format(s, spans, RubyFormat.RubyTextMeshPro));
            StringAssert.Contains("<r=きょう>今日</r>", ScenarioRuby.Format(s, spans, RubyFormat.TextMeshProRuby));
            Assert.AreEqual(s, ScenarioRuby.Format(s, spans, completedGrade: 6));
            Assert.Throws<FormatException>(() => ScenarioRuby.Format(s, new[] { new ScenarioRuby(1, 3, "あ") }));
            Assert.Throws<FormatException>(() => ScenarioRuby.Format("<ruby=きょう>今日</ruby>", new[] { new ScenarioRuby(10, 12, "あ") }));
            Assert.Throws<FormatException>(() => ScenarioRuby.Format("{name}", new[] { new ScenarioRuby(1, 2, "あ") }));
            Assert.Throws<FormatException>(() => ScenarioRuby.Format("<b>東京", Array.Empty<ScenarioRuby>()));
        }

        [Test]
        public void Grades()
        {
            var counts = new int[6];
            for (int i = 0; i <= char.MaxValue; i++)
                if (MecariGrades.LearnedIn((char)i) is int g) counts[g - 1]++;
            Assert.AreEqual(new[] { 80, 160, 200, 202, 193, 191 }, counts);
            Assert.IsTrue(MecariGrades.NeedsRuby("今日", 1));
            Assert.IsFalse(MecariGrades.NeedsRuby("今日", 2));
            Assert.IsTrue(MecariGrades.NeedsRuby("𠮷野家", 6));
        }

        [Test]
        public void NativeRuby()
        {
            using var analyzer = MecariAnalyzer.CreateFromFile(NativeTestEnv.RequireModel("readings"));
            var d = MecariDictionary.Parse("京都\tみやこ");
            var cases = new[] { "😀今日、本を読む", "<b>{playerName}</b>さん、東京都に着きました。",
                "<color=\"a>b\">京都</color>", "<ruby=きょう>今日</ruby>は晴れ", "ｶﾞ㍿𠮷野家",
                "か\u3099葛\U000E0100👩‍💻", "京都,大阪の順です。\r\n明日は出発です。", "　空  " };
            foreach (string text in cases)
            {
                var spans = ScenarioRuby.Generate(text, analyzer, d);
                var rendered = ScenarioRuby.Format(text, spans);
                foreach (var span in spans) rendered = rendered.Replace("(" + span.reading + ")", "");
                Assert.AreEqual(text, rendered);
                if (text.Contains("東京都")) Assert.IsFalse(spans.Any(x => x.origin == "dictionary"));
                if (text.StartsWith("😀", StringComparison.Ordinal))
                    Assert.AreEqual((2, 4, "きょう"), (spans[0].start, spans[0].end, spans[0].reading));
            }
        }
    }
}
