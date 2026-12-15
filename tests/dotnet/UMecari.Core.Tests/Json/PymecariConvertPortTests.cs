#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using UMecari.Json;

namespace UMecari.Tests.Json
{
    /// <summary>
    /// Port of pymecari <c>tests/unit/test_convert.py</c> (develop @ b481dc94, Apache-2.0,
    /// pymecari authors). Each test names its Python original. Data files are copied verbatim
    /// into <c>Json/Data/pymecari/</c>. The Python byte-to-char mapper tests map onto
    /// <see cref="UMecari.Text.Utf8Offsets"/> (UTF-16 instead of code points).
    /// </summary>
    [TestFixture]
    public sealed class PymecariConvertPortTests
    {
        private static string DataDir([CallerFilePath] string file = "") => Path.Combine(Path.GetDirectoryName(file)!, "Data", "pymecari");

        private static readonly Lazy<JsonDocument> NativeOutputs = new Lazy<JsonDocument>(() =>
            JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir(), "native_outputs.json"), Encoding.UTF8)));

        private static readonly Lazy<Dictionary<string, string[]>> SplitTable = new Lazy<Dictionary<string, string[]>>(() =>
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir(), "split_moras.json"), Encoding.UTF8));
            var d = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var p in doc.RootElement.EnumerateObject())
                d[p.Name] = p.Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
            return d;
        });

        private const string Small = "ぁぃぅぇぉゃゅょゎゕゖァィゥェォャュョヮヵヶ";

        /// <summary>conftest.simple_split_moras.</summary>
        private static string[] SimpleSplit(string pron)
        {
            var o = new List<string>();
            foreach (char ch in pron)
            {
                if (Small.IndexOf(ch) >= 0 && o.Count > 0) o[o.Count - 1] += ch;
                else o.Add(ch.ToString());
            }
            return o.ToArray();
        }

        /// <summary>conftest.split_moras: real native split table, falling back to the simple split.</summary>
        private static IReadOnlyList<string> SplitMoras(string pron)
            => SplitTable.Value.TryGetValue(pron, out var m) && m.Length > 0 ? m : SimpleSplit(pron);

        private static IEnumerable<(string Text, string Json)> Results(string model)
        {
            foreach (var p in NativeOutputs.Value.RootElement.GetProperty(model).GetProperty("results").EnumerateObject())
                yield return (p.Name, p.Value.GetRawText());
        }

        private static MecariAnalysisResult Build(string model, string text)
        {
            string json = NativeOutputs.Value.RootElement.GetProperty(model).GetProperty("results").GetProperty(text).GetRawText();
            return MecariJsonParser.ParseAnalysis(json, text, SplitMoras);
        }

        // ------------------------------------------------------------------ offsets

        /// <summary>test_byte_to_char_matches_reference (UTF-16 indices here).</summary>
        [TestCase("")]
        [TestCase("abc")]
        [TestCase("東京")]
        [TestCase("a東b京c")]
        [TestCase("😀x😀")]
        [TestCase("é́")]
        [TestCase("ｶﾞ ㈱\n½")]
        [TestCase("\U0001f468‍\U0001f469")]
        public void ByteToChar_MatchesReference(string text)
        {
            var map = UMecari.Text.Utf8Offsets.Build(text);
            Assert.That(map.Utf8Length, Is.EqualTo(Encoding.UTF8.GetByteCount(text)));
            for (int i = 0; i <= text.Length; i++)
            {
                if (i > 0 && i < text.Length && char.IsLowSurrogate(text[i])) continue; // inside a pair
                int b = Encoding.UTF8.GetByteCount(text.Substring(0, i));
                Assert.That(map.ToUtf16(b), Is.EqualTo(i));
            }
        }

        /// <summary>test_byte_to_char_non_monotonic_queries.</summary>
        [Test]
        public void ByteToChar_NonMonotonicQueries()
        {
            var map = UMecari.Text.Utf8Offsets.Build("あいうえお");
            Assert.That(map.ToUtf16(15), Is.EqualTo(5));
            Assert.That(map.ToUtf16(3), Is.EqualTo(1));
            Assert.That(map.ToUtf16(9), Is.EqualTo(3));
        }

        /// <summary>test_byte_to_char_rejects_bad_offsets.</summary>
        [TestCase(-1)]
        [TestCase(16)]
        [TestCase(1)]
        [TestCase(2)]
        public void ByteToChar_RejectsBadOffsets(int offset)
        {
            var map = UMecari.Text.Utf8Offsets.Build("あいうえお");
            Assert.That(map.TryToUtf16(offset, out _), Is.False);
        }

        /// <summary>test_byte_to_char_is_linear.</summary>
        [Test]
        public void ByteToChar_IsLinear()
        {
            var text = new string('あ', 200_000);
            var map = UMecari.Text.Utf8Offsets.Build(text);
            for (int i = 0; i <= 600_000; i += 3) Assert.That(map.ToUtf16(i), Is.EqualTo(i / 3));
        }

        // ------------------------------------------------------------------ build_result

        private static void CheckOffsets(MecariAnalysisResult r)
        {
            byte[] data = Encoding.UTF8.GetBytes(r.Text);
            byte[] norm = Encoding.UTF8.GetBytes(r.NormalizedText);
            foreach (var t in r.Tokens)
            {
                Assert.That(r.Text.Substring(t.Start, t.End - t.Start), Is.EqualTo(t.Surface));
                Assert.That(Encoding.UTF8.GetString(data, t.Utf8Start, t.Utf8End - t.Utf8Start), Is.EqualTo(t.Surface));
                Assert.That(r.NormalizedText.Substring(t.NormalizedStart, t.NormalizedEnd - t.NormalizedStart), Is.EqualTo(t.NormalizedSurface));
                Assert.That(Encoding.UTF8.GetString(norm, t.NormalizedUtf8Start, t.NormalizedUtf8End - t.NormalizedUtf8Start), Is.EqualTo(t.NormalizedSurface));
            }
        }

        /// <summary>test_build_result_offsets_from_real_outputs.</summary>
        [TestCase("prons_pitch")]
        [TestCase("readings")]
        public void BuildResult_OffsetsFromRealOutputs(string model)
        {
            foreach (var (text, json) in Results(model))
            {
                var r = MecariJsonParser.ParseAnalysis(json, text, SplitMoras);
                Assert.That(r.Text, Is.EqualTo(text));
                CheckOffsets(r);
            }
        }

        /// <summary>test_normalization_changes_offsets.</summary>
        [Test]
        public void NormalizationChangesOffsets()
        {
            const string text = " ㈱ＡＢ  12月 ";
            var r = Build("prons_pitch", text);
            var kabu = r.Tokens[0];
            Assert.That((kabu.Surface, kabu.NormalizedSurface), Is.EqualTo(("㈱", "(株)")));
            Assert.That((kabu.Start, kabu.End), Is.EqualTo((1, 2)));
            Assert.That((kabu.NormalizedStart, kabu.NormalizedEnd), Is.EqualTo((0, 3)));
            var ab = r.Tokens[1];
            Assert.That((ab.Surface, ab.NormalizedSurface, ab.Start, ab.End), Is.EqualTo(("ＡＢ", "AB", 2, 4)));
            Assert.That(ab.Utf8End - ab.Utf8Start, Is.EqualTo(6));
            Assert.That(ab.NormalizedUtf8End - ab.NormalizedUtf8Start, Is.EqualTo(2));
            Assert.That(r.Tokens[2].LeadingWhitespace, Is.EqualTo("  "));
            Assert.That(r.TrailingWhitespace, Is.EqualTo(" "));
            string rebuilt = string.Concat(r.Tokens.Select(t => t.LeadingWhitespace + t.Surface));
            Assert.That(rebuilt + r.TrailingWhitespace, Is.EqualTo(text));
        }

        /// <summary>test_special_parts_and_token_pron.</summary>
        [Test]
        public void SpecialPartsAndTokenPron()
        {
            var r = Build("prons_pitch", " ㈱ＡＢ  12月 ");
            var parts = r.Tokens[0].PronParts;
            Assert.That(parts.Select(p => p.Pronunciation), Is.EqualTo(new[] { "∅", "かぶ", "sil-s" }));
            Assert.That(parts[0].IsSpecial, Is.True);
            Assert.That(parts[0].Moras, Is.Empty);
            Assert.That(parts[0].AccentType, Is.Null);
            Assert.That(parts[1].Moras, Is.EqualTo(new[] { "か", "ぶ" }));
            Assert.That(r.Tokens[0].Pronunciation, Is.EqualTo("かぶ"));
            Assert.That(r.Tokens[1].PronParts[0].IsForeignScript, Is.True);
        }

        /// <summary>test_readings_model_has_no_accent.</summary>
        [Test]
        public void ReadingsModelHasNoAccent()
        {
            var r = Build("readings", "今日は東京へ行く");
            Assert.That(r.HasPitchAccent, Is.False);
            Assert.That(r.AccentPhrases, Is.Empty);
            Assert.That(r.Tokens.SelectMany(t => t.PronParts).All(p => p.AccentType == null), Is.True);
            Assert.That(r.Pronunciation, Does.Contain("きょう"));
        }

        private static List<(string Text, string Pron, int? Accent, int[] Tokens)> Phrases(MecariAnalysisResult r)
            => r.AccentPhrases.Select(p => (p.Text, p.Pronunciation, p.AccentType, p.TokenIndices.ToArray())).ToList();

        /// <summary>test_real_output_accent_phrases.</summary>
        [Test]
        public void RealOutputAccentPhrases()
        {
            var got = Phrases(Build("prons_pitch", "東京に行きました。"));
            Assert.That(got.Count, Is.EqualTo(2));
            Assert.That((got[0].Text, got[0].Pron, got[0].Accent), Is.EqualTo(("東京に", "とーきょーに", (int?)0)));
            Assert.That(got[0].Tokens, Is.EqualTo(new[] { 0, 1 }));
            // いき(0) + まし(1) + た(0): nucleus = 2 + 1 = 3 (いきま\した)
            Assert.That((got[1].Text, got[1].Pron, got[1].Accent), Is.EqualTo(("行きました", "いきました", (int?)3)));
            Assert.That(got[1].Tokens, Is.EqualTo(new[] { 2, 3, 4 }));
        }

        /// <summary>test_phrase_boundary_inside_token.</summary>
        [Test]
        public void PhraseBoundaryInsideToken()
        {
            const string text = "今日は、いい天気😀です\n½と㍻";
            var r = Build("prons_pitch", text);
            var byPron = r.AccentPhrases.ToDictionary(p => p.Pronunciation);
            // "、" (sil-m) closes the phrase and belongs to no phrase
            Assert.That(byPron["きょーわ"].Text, Is.EqualTo("今日は"));
            Assert.That(byPron["きょーわ"].AccentType, Is.EqualTo(1));
            // 😀 = にっこり (continues 天気's phrase) + わらう (starts a new one)
            Assert.That(byPron["てんきにっこり"].AccentType, Is.EqualTo(3 + 1));
            int emoji = r.Tokens.First(t => t.Surface == "😀").Index;
            Assert.That(byPron["てんきにっこり"].TokenIndices, Does.Contain(emoji));
            Assert.That(byPron["わらうです"].TokenIndices, Does.Contain(emoji));
            Assert.That(byPron["わらうです"].Text, Is.EqualTo("😀です"));
            // ½ = に ぶん の | いち(2): the boundary is inside the token
            int half = r.Tokens.First(t => t.Surface == "½").Index;
            Assert.That(byPron["にぶんの"].AccentType, Is.EqualTo(0));
            Assert.That(byPron["いちと"].AccentType, Is.EqualTo(2));
            Assert.That(byPron["にぶんの"].TokenIndices, Does.Contain(half));
            Assert.That(byPron["いちと"].TokenIndices, Does.Contain(half));
            foreach (var p in r.AccentPhrases)
            {
                Assert.That(text.Substring(p.Start, p.End - p.Start), Is.EqualTo(p.Text));
                Assert.That(p.AccentType == null || (p.AccentType >= 0 && p.AccentType <= p.MoraCount), Is.True);
                Assert.That(p.TokenIndices, Is.Ordered);
            }
        }

        /// <summary>test_malformed_native_output.</summary>
        [TestCase("{}")]
        [TestCase("{\"normalized_text\":\"x\"}")]
        [TestCase("{\"normalized_text\":\"x\",\"tokens\":[{\"surface\":\"x\"}]}")]
        [TestCase("{\"normalized_text\":\"あ\",\"tokens\":[{\"surface\":\"あ\",\"normalized_surface\":\"あ\",\"orig_byte_begin\":0,\"orig_byte_end\":2,\"norm_byte_begin\":0,\"norm_byte_end\":3}]}")]
        public void MalformedNativeOutput(string json)
        {
            Assert.Throws<MecariAnalysisException>(() => MecariJsonParser.ParseAnalysis(json, "あ", SplitMoras));
        }

        // ------------------------------------------------------------------ accent phrases

        /// <summary>_make_part.</summary>
        private static MecariPronPart Part(string pron, bool start = false, int? acc = 0)
        {
            bool special = pron == "∅" || pron == "*" || pron.StartsWith("sil", StringComparison.Ordinal);
            bool hasAccent = acc != null && !special;
            var moras = special ? Array.Empty<string>() : SimpleSplit(pron);
            return new MecariPronPart(pron, moras, special, false, hasAccent, start && hasAccent, hasAccent ? acc : null);
        }

        /// <summary>_tokens.</summary>
        private static (string Text, MecariToken[] Tokens) Tokens(params (string Surface, MecariPronPart[] Parts)[] specs)
        {
            var text = new StringBuilder();
            var tokens = new List<MecariToken>();
            foreach (var (surface, parts) in specs)
            {
                int start = text.Length;
                int b0 = Encoding.UTF8.GetByteCount(text.ToString());
                text.Append(surface);
                int b1 = Encoding.UTF8.GetByteCount(text.ToString());
                tokens.Add(new MecariToken(tokens.Count, surface, surface, "", start, text.Length, b0, b1, start, text.Length, b0, b1, false, null, parts));
            }
            return (text.ToString(), tokens.ToArray());
        }

        private static (string Surface, MecariPronPart[] Parts) T(string surface, params MecariPronPart[] parts) => (surface, parts);

        private static List<(string Pron, int? Accent, int[] Tokens)> Summary((string Text, MecariToken[] Tokens) x)
            => MecariJsonParser.BuildAccentPhrases(x.Text, x.Tokens).Select(p => (p.Pronunciation, p.AccentType, p.TokenIndices.ToArray())).ToList();

        private static void AssertSummary(List<(string Pron, int? Accent, int[] Tokens)> got, params (string Pron, int? Accent, int[] Tokens)[] expected)
        {
            Assert.That(got.Count, Is.EqualTo(expected.Length), string.Join(" | ", got.Select(g => $"{g.Pron}:{g.Accent}")));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(got[i].Pron, Is.EqualTo(expected[i].Pron), $"phrase {i}");
                Assert.That(got[i].Accent, Is.EqualTo(expected[i].Accent), $"phrase {i}");
                Assert.That(got[i].Tokens, Is.EqualTo(expected[i].Tokens), $"phrase {i}");
            }
        }

        /// <summary>test_nucleus_in_first_part.</summary>
        [Test]
        public void NucleusInFirstPart()
        {
            var x = Tokens(T("グレブ", Part("ぐれぶ", start: true, acc: 2)), T("さん", Part("さん")));
            AssertSummary(Summary(x), ("ぐれぶさん", 2, new[] { 0, 1 }));
        }

        /// <summary>test_nucleus_in_later_part_is_offset_by_previous_moras.</summary>
        [Test]
        public void NucleusInLaterPart_IsOffsetByPreviousMoras()
        {
            var x = Tokens(T("ドクター", Part("どくたー", start: true, acc: 0)), T("カー", Part("かー", acc: 1)));
            AssertSummary(Summary(x), ("どくたーかー", 5, new[] { 0, 1 }));
        }

        /// <summary>test_only_first_nucleus_counts.</summary>
        [Test]
        public void OnlyFirstNucleusCounts()
        {
            var x = Tokens(T("あ", Part("あめ", start: true, acc: 1)), T("い", Part("いと", acc: 2)));
            AssertSummary(Summary(x), ("あめいと", 1, new[] { 0, 1 }));
        }

        /// <summary>test_heiban_vs_no_information.</summary>
        [Test]
        public void HeibanVsNoInformation()
        {
            var x = Tokens(T("東京", Part("とーきょー", start: true, acc: 0)));
            AssertSummary(Summary(x), ("とーきょー", 0, new[] { 0 }));
            var y = Tokens(T("x", Part("えっくす", acc: null)));
            AssertSummary(Summary(y), ("えっくす", null, new[] { 0 }));
        }

        /// <summary>test_part_without_accent_before_nucleus_makes_phrase_unknown.</summary>
        [Test]
        public void PartWithoutAccentBeforeNucleus_MakesPhraseUnknown()
        {
            // これは<word over the accent limit>です (one phrase in prons_pitch): the
            // part without accent information could hold the fall -> null, not 0.
            var x = Tokens(
                T("これ", Part("これ", start: true, acc: 0)),
                T("は", Part("わ", acc: 0)),
                T("Anti", Part("あんち", acc: null)),
                T("です", Part("です", acc: 0)));
            AssertSummary(Summary(x), ("これわあんちです", null, new[] { 0, 1, 2, 3 }));
            // A nucleus found only after that part is not used either.
            var y = Tokens(
                T("東京", Part("とーきょー", start: true, acc: 0)),
                T("x", Part("えっくす", acc: null)),
                T("か", Part("かー", acc: 1)));
            AssertSummary(Summary(y), ("とーきょーえっくすかー", null, new[] { 0, 1, 2 }));
        }

        /// <summary>test_nucleus_before_part_without_accent_is_kept.</summary>
        [Test]
        public void NucleusBeforePartWithoutAccent_IsKept()
        {
            var x = Tokens(
                T("これ", Part("これ", start: true, acc: 1)),
                T("Anti", Part("あんち", acc: null)),
                T("です", Part("です", acc: 0)));
            AssertSummary(Summary(x), ("これあんちです", 1, new[] { 0, 1, 2 }));
        }

        /// <summary>test_part_without_accent_and_without_kana_keeps_the_accent.</summary>
        [Test]
        public void PartWithoutAccentAndWithoutKana_KeepsTheAccent()
        {
            // No kana mora -> nothing whose pitch is unknown.
            var x = Tokens(
                T("これ", Part("これ", start: true, acc: 0)),
                T("abc", Part("abc", acc: null)),
                T("です", Part("です", acc: 1)));
            AssertSummary(Summary(x), ("これabcです", 3, new[] { 0, 1, 2 }));
        }

        /// <summary>test_pause_closes_phrase_and_empty_pron_is_ignored.</summary>
        [Test]
        public void PauseClosesPhrase_AndEmptyPronIsIgnored()
        {
            var x = Tokens(
                T("今日", Part("きょー", start: true, acc: 1)),
                T("、", Part("sil-s")),
                T("ジャン", Part("じゃん", start: false, acc: 1)), // implicit start after pause
                T("＝", Part("∅")),
                T("に", Part("に", acc: 0)),
                T("ニ", Part("に", start: true, acc: 0)));
            AssertSummary(Summary(x),
                ("きょー", 1, new[] { 0 }),
                ("じゃんに", 1, new[] { 2, 3, 4 }), // ∅ token inside the range is included
                ("に", 0, new[] { 5 }));
        }

        /// <summary>test_unknown_star_closes_phrase.</summary>
        [Test]
        public void UnknownStarClosesPhrase()
        {
            var x = Tokens(T("あ", Part("あ", start: true, acc: 0)), T("?", Part("*")), T("い", Part("い", acc: 0)));
            AssertSummary(Summary(x), ("あ", 0, new[] { 0 }), ("い", 0, new[] { 2 }));
        }

        /// <summary>test_boundary_inside_token_puts_token_in_both_phrases.</summary>
        [Test]
        public void BoundaryInsideToken_PutsTokenInBothPhrases()
        {
            var x = Tokens(T("½", Part("に", start: true), Part("ぶん", start: true, acc: 1)), T("と", Part("と")));
            var phrases = MecariJsonParser.BuildAccentPhrases(x.Text, x.Tokens);
            Assert.That(phrases.Select(p => (p.Pronunciation, p.AccentType, string.Join(",", p.TokenIndices), p.Text)),
                Is.EqualTo(new[] { ("に", (int?)0, "0", "½"), ("ぶんと", (int?)1, "0,1", "½と") }));
        }

        /// <summary>test_non_kana_moras_are_not_counted.</summary>
        [Test]
        public void NonKanaMorasAreNotCounted()
        {
            var part = new MecariPronPart("aきょ", new[] { "a", "きょ" }, false, true, true, true, 1);
            var x = Tokens(T("x", part));
            var phrase = MecariJsonParser.BuildAccentPhrases(x.Text, x.Tokens).Single();
            Assert.That(phrase.Moras, Is.EqualTo(new[] { "きょ" }));
            Assert.That(phrase.AccentType, Is.EqualTo(1));
            Assert.That(phrase.Pronunciation, Is.EqualTo("aきょ"));
        }

        /// <summary>test_nucleus_is_clamped_to_part_length.</summary>
        [Test]
        public void NucleusIsClampedToPartLength()
        {
            var x = Tokens(T("x", Part("あい", start: true, acc: 9)));
            AssertSummary(Summary(x), ("あい", 2, new[] { 0 }));
        }

        /// <summary>test_no_tokens.</summary>
        [Test]
        public void NoTokens()
        {
            Assert.That(MecariJsonParser.BuildAccentPhrases("", Array.Empty<MecariToken>()), Is.Empty);
        }
    }
}
