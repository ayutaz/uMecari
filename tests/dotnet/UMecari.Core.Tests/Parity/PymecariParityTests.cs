#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using UMecari.Interop;
using UMecari.Json;
using UMecari.Phonemes;

namespace UMecari.Tests.Parity
{
    /// <summary>
    /// Field-by-field parity of uMecari's C# conversion of the native analysis JSON with pymecari's Python
    /// conversion (pymecari @ b481dc94, Apache-2.0). The expected values in <c>Parity/Data/*expected*.json</c> were
    /// produced by running pymecari's own <c>_convert.build_result</c> (with the real native mora splitter) and
    /// <c>pymecari.phonemes</c> over the same raw JSON: pymecari's unit-test <c>native_outputs.json</c>, the four
    /// <c>tests/golden/&lt;model&gt;.jsonl</c> files (391 sentences each) and the accent-information edge cases in
    /// <c>edge_native_outputs.json</c> (8 sentences × 2 pitch models, analyzed with the real library). See
    /// <c>Parity/Data/README.md</c>.
    /// </summary>
    /// <remarks>
    /// Compared: result text / normalized text / trailing whitespace / pronunciation / has_pitch_accent; every token
    /// (surface, normalized surface, leading whitespace, UTF-16 and UTF-8 offsets, semiotic flags, pron) and every
    /// pron part (pron, moras, flags, accent type); every accent phrase (text, pron, kana moras, accent type,
    /// offsets, token indices, pitch pattern); flat phonemes (default / N variants / devoice / extended); prosody
    /// symbols (default / no N variants / devoice / extended / ESPnet style); per-mora A1/A2/A3 prosody; the
    /// question marker. Offsets: pymecari uses code point offsets, the expected files hold them converted to
    /// UTF-16 (uMecari's documented unit). pymecari reports a mora of a phrase with unknown accent as
    /// <c>accent_type = None, high = None</c>; uMecari as <see cref="MecariMoraProsody.HasAccentInfo"/> false with
    /// the placeholders <c>AccentType = 0</c> and <c>High = false</c> (docs/PHONEMES.md), and both are checked.
    /// </remarks>
    [TestFixture]
    public sealed class PymecariParityTests
    {
        public static readonly string[] GoldenModels = { "readings", "readings_pitch", "prons", "prons_pitch" };

        private static string ParityDir([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
        private static string DataDir => Path.Combine(ParityDir(), "Data");
        private static string GoldenDir => Path.GetFullPath(Path.Combine(ParityDir(), "..", "..", "..", "golden"));

        // ------------------------------------------------------------------ data

        private static readonly Lazy<Dictionary<string, string[]>> SplitTable = new Lazy<Dictionary<string, string[]>>(() =>
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, "native_split_moras.json"), Encoding.UTF8));
            var d = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var p in doc.RootElement.EnumerateObject())
                d[p.Name] = p.Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
            return d;
        });

        /// <summary>Real native split output recorded by the generator (what pymecari's Analyzer uses).</summary>
        private static IReadOnlyList<string> TableSplit(string pron)
        {
            if (SplitTable.Value.TryGetValue(pron, out var m)) return m;
            throw new InvalidOperationException($"pron '{pron}' is not in native_split_moras.json (regenerate the parity data)");
        }

        private static readonly Dictionary<string, JsonDocument> Docs = new Dictionary<string, JsonDocument>(StringComparer.Ordinal);

        private static JsonDocument Doc(string file)
        {
            lock (Docs)
            {
                if (!Docs.TryGetValue(file, out var d))
                {
                    d = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, file), Encoding.UTF8));
                    Docs[file] = d;
                }
                return d;
            }
        }

        private static readonly Dictionary<string, Dictionary<string, (string Text, string Json)>> GoldenRaw =
            new Dictionary<string, Dictionary<string, (string, string)>>(StringComparer.Ordinal);

        private static (string Text, string Json) Golden(string model, string id)
        {
            lock (GoldenRaw)
            {
                if (!GoldenRaw.TryGetValue(model, out var map))
                {
                    map = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
                    foreach (var line in File.ReadLines(Path.Combine(GoldenDir, model + ".jsonl"), Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        using var d = JsonDocument.Parse(line);
                        var r = d.RootElement;
                        map[r.GetProperty("id").GetString()!] = (r.GetProperty("text").GetString()!, r.GetProperty("json").GetString()!);
                    }
                    GoldenRaw[model] = map;
                }
                return map[id];
            }
        }

        private static string NativeOutputsRaw(string rawFile, string model, string text)
        {
            var doc = Doc(rawFile);
            return doc.RootElement.GetProperty(model).GetProperty("results").GetProperty(text).GetRawText();
        }

        private static IEnumerable<TestCaseData> CasesOf(string file, string label)
        {
            var cases = Doc(file).RootElement.GetProperty("cases");
            for (int i = 0; i < cases.GetArrayLength(); i++)
            {
                string id = cases[i].GetProperty("id").GetString()!;
                yield return new TestCaseData(file, i).SetName($"Parity({label}:{id})");
            }
        }

        public static IEnumerable<TestCaseData> NativeOutputsCases() => CasesOf("parity_expected_native_outputs.json", "native_outputs");

        public static IEnumerable<TestCaseData> EdgeCases() => CasesOf("parity_expected_edge.json", "edge");

        public static IEnumerable<TestCaseData> GoldenCases()
        {
            foreach (var m in GoldenModels)
                foreach (var c in CasesOf($"golden_expected_{m}.json", m)) yield return c;
        }

        private static (string Text, string Json, JsonElement Expected) Load(string file, int index)
        {
            var root = Doc(file).RootElement;
            var e = root.GetProperty("cases")[index];
            string text = e.GetProperty("text").GetString()!;
            string json = file.StartsWith("golden_expected_", StringComparison.Ordinal)
                ? Golden(root.GetProperty("model").GetString()!, e.GetProperty("id").GetString()!).Json
                : NativeOutputsRaw(file == "parity_expected_edge.json" ? "edge_native_outputs.json" : "native_outputs.json",
                    e.GetProperty("model").GetString()!, text);
            return (text, json, e);
        }

        // ------------------------------------------------------------------ tests

        [TestCaseSource(nameof(NativeOutputsCases))]
        public void NativeOutputs(string file, int index) => RunCase(file, index, TableSplit);

        [TestCaseSource(nameof(GoldenCases))]
        public void Golden(string file, int index) => RunCase(file, index, TableSplit);

        [TestCaseSource(nameof(EdgeCases))]
        public void Edge(string file, int index) => RunCase(file, index, TableSplit);

        /// <summary>The edge cases really contain phrases with unknown accent (pymecari <c>MoraProsody.accent_type</c>
        /// None), so the null comparison of <see cref="Compare"/> is exercised.</summary>
        [Test]
        public void EdgeCases_ContainUnknownAccent()
        {
            int unknown = 0;
            foreach (var c in Doc("parity_expected_edge.json").RootElement.GetProperty("cases").EnumerateArray())
            {
                if (!c.TryGetProperty("mora_prosody", out var mp)) continue;
                foreach (var m in mp.EnumerateArray())
                    if (m[6].ValueKind == JsonValueKind.Null && m[8].ValueKind == JsonValueKind.Null) unknown++;
            }
            Assert.That(unknown, Is.GreaterThan(0));
        }

        /// <summary>uMecari's managed mora splitter agrees with the native splitter on every pron in the data.</summary>
        [Test]
        public void ManagedSplitMoras_MatchesNativeTable()
        {
            var diffs = new List<string>();
            foreach (var kv in SplitTable.Value)
            {
                var got = MecariPhonemizer.SplitMoras(kv.Key, keepNonKana: true);
                if (!got.SequenceEqual(kv.Value)) diffs.Add($"{kv.Key}: native=[{string.Join(",", kv.Value)}] managed=[{string.Join(",", got)}]");
            }
            Assert.That(SplitTable.Value.Count, Is.GreaterThan(1000));
            Assert.That(diffs, Is.Empty, string.Join("\n", diffs.Take(20)));
        }

        /// <summary>pymecari's split_moras.json (unit-test data) agrees with the recorded native table.</summary>
        [Test]
        public void PymecariSplitMorasJson_MatchesNativeTable()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, "split_moras.json"), Encoding.UTF8));
            int n = 0;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var exp = p.Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
                Assert.That(MecariPhonemizer.SplitMoras(p.Name, keepNonKana: true), Is.EqualTo(exp), p.Name);
                if (SplitTable.Value.TryGetValue(p.Name, out var t)) Assert.That(t, Is.EqualTo(exp), p.Name);
                n++;
            }
            Assert.That(n, Is.EqualTo(27));
        }

        /// <summary>With UMECARI_NATIVE_LIB: the live native splitter gives the recorded table, and all golden cases
        /// still match pymecari when the parser uses <see cref="NativeBackend.SplitMoras"/>.</summary>
        [Test]
        public void WithLiveNativeSplitter_AllCasesMatch()
        {
            string? lib = Environment.GetEnvironmentVariable("UMECARI_NATIVE_LIB");
            if (string.IsNullOrEmpty(lib) || !File.Exists(lib)) Assert.Ignore("UMECARI_NATIVE_LIB is not set.");
            if (!NativeBackend.Shared.TryEnsureLoaded(out var err)) Assert.Ignore("native library not loadable: " + err);
            var native = NativeBackend.Shared;

            var splitDiffs = new List<string>();
            foreach (var kv in SplitTable.Value)
            {
                var got = native.SplitMoras(kv.Key);
                if (!got.SequenceEqual(kv.Value)) splitDiffs.Add($"{kv.Key}: table=[{string.Join(",", kv.Value)}] live=[{string.Join(",", got)}]");
            }
            Assert.That(splitDiffs, Is.Empty, string.Join("\n", splitDiffs.Take(20)));

            var failures = new List<string>();
            int n = 0;
            foreach (var c in NativeOutputsCases().Concat(GoldenCases()).Concat(EdgeCases()))
            {
                string file = (string)c.Arguments[0]!;
                int index = (int)c.Arguments[1]!;
                var (text, json, exp) = Load(file, index);
                var r = MecariJsonParser.ParseAnalysis(json, text, native.SplitMoras);
                foreach (var f in Compare(r, exp)) failures.Add($"{c.TestName}: {f}");
                n++;
            }
            Assert.That(n, Is.EqualTo(4 + 4 * 391 + 16));
            Assert.That(failures, Is.Empty, string.Join("\n", failures.Take(30)));
        }

        // ------------------------------------------------------------------ comparison

        private static void RunCase(string file, int index, Func<string, IReadOnlyList<string>> split)
        {
            var (text, json, exp) = Load(file, index);
            var r = MecariJsonParser.ParseAnalysis(json, text, split);
            var failures = Compare(r, exp);
            Assert.That(failures, Is.Empty, $"{failures.Count} difference(s) for {Show(text)}:\n" + string.Join("\n", failures.Take(30)));
        }

        private static List<string> Compare(MecariAnalysisResult r, JsonElement e)
        {
            var f = new List<string>();
            void Eq<T>(string what, T expected, T actual)
            {
                if (!EqualityComparer<T>.Default.Equals(expected, actual)) f.Add($"{what}: pymecari={Show(expected)} uMecari={Show(actual)}");
            }
            void Seq(string what, IEnumerable<string> expected, IEnumerable<string> actual)
            {
                var a = expected.ToArray();
                var b = actual.ToArray();
                if (!a.SequenceEqual(b, StringComparer.Ordinal)) f.Add($"{what}: pymecari=[{string.Join(" ", a)}] uMecari=[{string.Join(" ", b)}]");
            }

            Eq("text", Str(e, "text"), r.Text);
            Eq("normalized_text", Str(e, "normalized_text"), r.NormalizedText);
            Eq("has_pitch_accent", e.GetProperty("has_pitch_accent").GetBoolean(), r.HasPitchAccent);
            Eq("trailing_whitespace", Str(e, "trailing_whitespace"), r.TrailingWhitespace);
            Eq("pron", Str(e, "pron"), r.Pronunciation);

            // tokens
            var toks = e.GetProperty("tokens");
            Eq("token count", toks.GetArrayLength(), r.Tokens.Count);
            for (int i = 0; i < Math.Min(toks.GetArrayLength(), r.Tokens.Count); i++)
            {
                var x = toks[i];
                var t = r.Tokens[i];
                string p = $"tokens[{i}]";
                Eq(p + ".surface", x[0].GetString(), t.Surface);
                Eq(p + ".normalized_surface", x[1].GetString(), t.NormalizedSurface);
                Eq(p + ".leading_whitespace", x[2].GetString(), t.LeadingWhitespace);
                Eq(p + ".start", x[3].GetInt32(), t.Start);
                Eq(p + ".end", x[4].GetInt32(), t.End);
                Eq(p + ".byte_start", x[5].GetInt32(), t.Utf8Start);
                Eq(p + ".byte_end", x[6].GetInt32(), t.Utf8End);
                Eq(p + ".norm_start", x[7].GetInt32(), t.NormalizedStart);
                Eq(p + ".norm_end", x[8].GetInt32(), t.NormalizedEnd);
                Eq(p + ".norm_byte_start", x[9].GetInt32(), t.NormalizedUtf8Start);
                Eq(p + ".norm_byte_end", x[10].GetInt32(), t.NormalizedUtf8End);
                Eq(p + ".is_semiotic", x[11].GetBoolean(), t.IsSemiotic);
                Eq(p + ".semiotic_type", x[12].ValueKind == JsonValueKind.Null ? null : x[12].GetString(), t.SemioticType);
                Eq(p + ".pron", x[13].GetString(), t.Pronunciation);
                Eq(p + ".index", i, t.Index);
                var parts = x[14];
                Eq(p + ".part count", parts.GetArrayLength(), t.PronParts.Count);
                for (int k = 0; k < Math.Min(parts.GetArrayLength(), t.PronParts.Count); k++)
                {
                    var y = parts[k];
                    var q = t.PronParts[k];
                    string pp = $"{p}.parts[{k}]";
                    Eq(pp + ".pron", y[0].GetString(), q.Pronunciation);
                    Seq(pp + ".moras", Strs(y[1]), q.Moras);
                    Eq(pp + ".is_special", y[2].GetBoolean(), q.IsSpecial);
                    Eq(pp + ".is_foreign_script", y[3].GetBoolean(), q.IsForeignScript);
                    Eq(pp + ".has_accent", y[4].GetBoolean(), q.HasAccent);
                    Eq(pp + ".phrase_start", y[5].GetBoolean(), q.PhraseStart);
                    Eq(pp + ".accent_type", NInt(y[6]), q.AccentType);
                }
            }

            // accent phrases
            var phr = e.GetProperty("accent_phrases");
            Eq("accent phrase count", phr.GetArrayLength(), r.AccentPhrases.Count);
            for (int i = 0; i < Math.Min(phr.GetArrayLength(), r.AccentPhrases.Count); i++)
            {
                var x = phr[i];
                var a = r.AccentPhrases[i];
                string p = $"accent_phrases[{i}]";
                Eq(p + ".text", x[0].GetString(), a.Text);
                Eq(p + ".pron", x[1].GetString(), a.Pronunciation);
                Seq(p + ".moras", Strs(x[2]), a.Moras);
                Eq(p + ".mora_count", x[2].GetArrayLength(), a.MoraCount);
                Eq(p + ".accent_type", NInt(x[3]), a.AccentType);
                Eq(p + ".start", x[4].GetInt32(), a.Start);
                Eq(p + ".end", x[5].GetInt32(), a.End);
                Seq(p + ".token_indices", x[6].EnumerateArray().Select(v => v.GetInt32().ToString()), a.TokenIndices.Select(v => v.ToString()));
                Seq(p + ".pitch", x[7].EnumerateArray().Select(v => v.GetBoolean() ? "H" : "L"), a.GetPitchPattern().Select(v => v ? "H" : "L"));
                Eq(p + ".index", i, a.Index);
            }

            // phonemes
            Eq("question_marker", Str(e, "question_marker"), MecariPhonemizer.GetQuestionMarker(r.Text));
            var ph = e.GetProperty("phonemes");
            Seq("phonemes.default", Split(ph, "default"), MecariPhonemizer.ToPhonemes(r));
            Seq("phonemes.n_variants", Split(ph, "n_variants"), MecariPhonemizer.ToPhonemes(r, new MecariPhonemeOptions { NVariants = true }));
            Seq("phonemes.devoice", Split(ph, "devoice"), MecariPhonemizer.ToPhonemes(r, new MecariPhonemeOptions { Devoice = true }));
            Seq("phonemes.extended", Split(ph, "extended"), MecariPhonemizer.ToPhonemes(r, new MecariPhonemeOptions { Extended = true }));

            if (e.TryGetProperty("prosody", out var pr))
            {
                Seq("prosody.default", Split(pr, "default"), MecariPhonemizer.ToProsodySymbols(r));
                Seq("prosody.no_n_variants", Split(pr, "no_n_variants"), MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { NVariants = false }));
                Seq("prosody.devoice", Split(pr, "devoice"), MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Devoice = true }));
                Seq("prosody.extended", Split(pr, "extended"), MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Extended = true }));
                Seq("prosody.espnet", Split(pr, "espnet"), MecariPhonemizer.ToProsodySymbols(r, new MecariProsodyOptions { Style = MecariProsodyStyle.Espnet }));

                var mp = e.GetProperty("mora_prosody");
                var moras = MecariProsody.ComputeMoras(r);
                Eq("mora_prosody count", mp.GetArrayLength(), moras.Count);
                for (int i = 0; i < Math.Min(mp.GetArrayLength(), moras.Count); i++)
                {
                    var x = mp[i];
                    var m = moras[i];
                    string p = $"mora_prosody[{i}]";
                    Eq(p + ".mora", x[0].GetString(), m.Mora);
                    Seq(p + ".phonemes", Strs(x[1]), m.Phonemes);
                    Eq(p + ".phrase_index", x[2].GetInt32(), m.PhraseIndex);
                    Eq(p + ".a1", x[3].GetInt32(), m.A1);
                    Eq(p + ".a2", x[4].GetInt32(), m.A2);
                    Eq(p + ".a3", x[5].GetInt32(), m.A3);
                    // pymecari None (unknown accent) = uMecari HasAccentInfo false + placeholders 0 / false.
                    Eq(p + ".accent_type", NInt(x[6]), m.HasAccentInfo ? m.AccentType : (int?)null);
                    Eq(p + ".mora_count", x[7].GetInt32(), m.MoraCount);
                    Eq(p + ".high", NBool(x[8]), m.HasAccentInfo ? m.High : (bool?)null);
                    if (!m.HasAccentInfo)
                    {
                        Eq(p + ".accent_type placeholder", 0, m.AccentType);
                        Eq(p + ".high placeholder", false, m.High);
                    }
                    Eq(p + ".pause_before", x[9].GetBoolean(), m.PauseBefore);
                }
            }
            else
            {
                // pymecari raises ValueError for prosody of a non-pitch result; uMecari throws MecariException.
                try { MecariPhonemizer.ToProsodySymbols(r); f.Add("prosody: pymecari raises for a non-pitch result, uMecari did not throw"); }
                catch (MecariException) { }
                try { MecariProsody.ComputeMoras(r); f.Add("mora_prosody: pymecari raises for a non-pitch result, uMecari did not throw"); }
                catch (MecariException) { }
            }
            return f;
        }

        private static string Str(JsonElement e, string name) => e.GetProperty(name).GetString()!;
        private static int? NInt(JsonElement e) => e.ValueKind == JsonValueKind.Null ? (int?)null : e.GetInt32();
        private static bool? NBool(JsonElement e) => e.ValueKind == JsonValueKind.Null ? (bool?)null : e.GetBoolean();
        private static IEnumerable<string> Strs(JsonElement e) => e.EnumerateArray().Select(v => v.GetString()!);

        private static IEnumerable<string> Split(JsonElement e, string name)
        {
            string s = e.GetProperty(name).GetString()!;
            return s.Length == 0 ? Array.Empty<string>() : s.Split(' ');
        }

        private static string Show(object? v) => v switch
        {
            null => "null",
            string s => "\"" + s.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"",
            bool b => b ? "true" : "false",
            _ => v.ToString() ?? "",
        };
    }
}
