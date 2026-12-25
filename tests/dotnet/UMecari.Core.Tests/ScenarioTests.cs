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
            Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioTable.Write(rows, '|'));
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
            Assert.AreEqual(1, d.Match("😀京都🎵", wholeKanjiRun: true).Count);
            Assert.IsEmpty(d.Match("𠮷京都", wholeKanjiRun: true));
            Assert.IsEmpty(d.Match("﨑京都", wholeKanjiRun: true));
            Assert.IsEmpty(d.Match("葛\U000E0100京都", wholeKanjiRun: true));
            Assert.IsEmpty(d.Match("京都\U000E0100", wholeKanjiRun: true));
            Assert.AreEqual(1, d.Match("☀️京都", wholeKanjiRun: true).Count);
            var speech = MecariDictionary.Parse("一\tはじめ\t0\n二\tに\t");
            var again = MecariDictionary.Parse(speech.ToTsv()).Match("一と二");
            Assert.AreEqual(0, again[0].Accent);
            Assert.IsNull(again[1].Accent);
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
            foreach (string marked in new[] { "葛\U000E0100", "か\u3099", "ｶﾞ", "木\uFE00" })
            {
                Assert.Throws<FormatException>(() => ScenarioRuby.Validate(marked,
                    new[] { new ScenarioRuby(0, 1, "あ") }), marked);
                ScenarioRuby.Validate(marked, new[] { new ScenarioRuby(0, marked.Length, "あ") });
            }
            Assert.AreEqual("x<y で今日(きょう)", ScenarioRuby.Format("x<y で今日",
                new[] { new ScenarioRuby(5, 7, "きょう") }));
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
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                ScenarioRuby.Format("今日", Array.Empty<ScenarioRuby>(), completedGrade: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                ScenarioRuby.Format("今日", Array.Empty<ScenarioRuby>(), completedGrade: 7));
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
            // Authored independently of analyzer output. Coordinates refer to the original UTF-16.
            var labels = new (string id, string text, (int start, int end, string reading)[] spans)[]
            {
                ("emoji", "😀今日、本を読む", new[] { (2, 4, "きょう"), (5, 6, "ほん"), (7, 8, "よ") }),
                ("okurigana", "食べる", new[] { (0, 1, "た") }),
                ("compound", "大人", new[] { (0, 2, "おとな") }),
                ("halfwidth", "ｶﾞ、東京", new[] { (3, 5, "とうきょう") }),
                ("name", "𠮷野家", new[] { (0, 4, "よしのや") }),
                ("ivs", "葛\U000E0100", new[] { (0, 3, "くず") }),
                ("combining", "か\u3099、京都", new[] { (3, 5, "きょうと") }),
                ("space", "  駅で会う ", new[] { (2, 3, "えき"), (4, 5, "あ") }),
                ("repeat", "本、本", new[] { (0, 1, "ほん"), (2, 3, "ほん") }),
                ("protected", "<b>今日</b>{本}", new[] { (3, 5, "きょう") }),
                ("empty", "", Array.Empty<(int, int, string)>()),
                ("control", "<ruby=えき>駅</ruby>{name}", Array.Empty<(int, int, string)>())
            };
            foreach (var dictionary in new[] { new MecariDictionary(),
                MecariDictionary.Parse("𠮷野家\tよしのや\n葛\U000E0100\tくず") })
            {
                int exact = 0, missing = 0, extra = 0, boundary = 0, reading = 0;
                foreach (var row in labels)
                {
                    var result = ScenarioRuby.Generate(row.text, analyzer, dictionary);
                    var plain = ScenarioRuby.Format(row.text, result);
                    foreach (var span in result.AsEnumerable().Reverse())
                        plain = plain.Remove(span.end + result.Where(x => x.end <= span.start)
                            .Sum(x => x.reading.Length + 2), span.reading.Length + 2);
                    Assert.AreEqual(row.text, plain, row.id);
                    var unmatched = result.ToList();
                    foreach (var label in row.spans)
                    {
                        var match = unmatched.Find(x => x.start == label.start && x.end == label.end);
                        if (match != null)
                        {
                            if (match.reading == label.reading) exact++;
                            else reading++;
                        }
                        else
                        {
                            match = unmatched.Find(x => x.start < label.end && x.end > label.start);
                            if (match == null) missing++;
                            else boundary++;
                        }
                        if (match != null) unmatched.Remove(match);
                    }
                    extra += unmatched.Count;
                }
                TestContext.Out.WriteLine($"labels={labels.Length} exact={exact} missing={missing} extra={extra} boundary={boundary} reading={reading}");
                Assert.AreEqual(labels.Sum(row => row.spans.Length), exact + missing + boundary + reading);
                if (dictionary.ToTsv() != "") Assert.AreEqual(0, missing + extra + boundary + reading);
            }

            var d = MecariDictionary.Parse("京都\tみやこ");
            var cases = new[] { "😀今日、本を読む", "<b>{playerName}</b>さん、東京都に着きました。",
                "<color=\"a>b\">京都</color>", "<ruby=きょう>今日</ruby>は晴れ", "ｶﾞ㍿𠮷野家",
                "か\u3099葛\U000E0100👩‍💻", "京都,大阪の順です。\r\n明日は出発です。", "　空  " };
            foreach (string text in cases)
            {
                var spans = ScenarioRuby.Generate(text, analyzer, d);
                if (text.Contains("葛")) Assert.IsTrue(spans.Any(x => x.start == 2 && x.end == 5),
                    "The Unicode variation selector belongs to its base kanji.");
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
