#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Interop;
using UMecari.Json;
using UMecari.Tests.Interop;

namespace UMecari.Tests.Golden
{
    /// <summary>
    /// Checks the managed parser against golden ABI v1 JSON produced by the real native library
    /// (tests/golden/*.jsonl), and, when the native library and models are available
    /// (UMECARI_NATIVE_LIB, UMECARI_TEST_MODEL_DIR), that live native output still equals the golden JSON.
    /// </summary>
    [TestFixture]
    public sealed class GoldenTests
    {
        public static readonly string[] Models = { "readings", "readings_pitch", "prons", "prons_pitch" };

        private sealed class Record
        {
            public string Id = "", Category = "", Text = "", Json = "";
        }

        private static string GoldenDir => Path.Combine(TestContext.CurrentContext.TestDirectory, "golden");

        private static List<Record> Load(string model)
        {
            string path = Path.Combine(GoldenDir, model + ".jsonl");
            if (!File.Exists(path)) Assert.Fail($"Golden file not found: {path} (the csproj copies tests/golden/** to the output directory)");
            var list = new List<Record>();
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                var d = (Dictionary<string, object?>)MecariJsonReader.ParseValue(line)!;
                list.Add(new Record
                {
                    Id = (string)d["id"]!,
                    Category = d.TryGetValue("category", out var c) ? c as string ?? "" : "",
                    Text = (string)d["text"]!,
                    Json = (string)d["json"]!,
                });
            }
            Assert.That(list, Is.Not.Empty, $"{path} is empty");
            return list;
        }

        /// <summary>Native backend when UMECARI_NATIVE_LIB points to a loadable library, else null.</summary>
        private static NativeBackend? TryNative()
        {
            string? lib = Environment.GetEnvironmentVariable("UMECARI_NATIVE_LIB");
            if (string.IsNullOrEmpty(lib) || !File.Exists(lib)) return null;
            return NativeBackend.Shared.TryEnsureLoaded(out _) ? NativeBackend.Shared : null;
        }

        [TestCaseSource(nameof(Models))]
        public void Golden_ParsesAndSatisfiesInvariants(string model)
        {
            var records = Load(model);
            var native = TryNative();
            bool checkMoras = native != null;
            Func<string, IReadOnlyList<string>> split = native != null ? native.SplitMoras : MockBackend.SplitMorasSimple;
            bool pitchModel = model.EndsWith("_pitch", StringComparison.Ordinal);

            var failures = new List<string>();
            var whitespaceDiffs = new List<string>();
            int phrases = 0, tokensTotal = 0;
            foreach (var rec in records)
            {
                void Fail(string msg) => failures.Add($"[{rec.Id}] {msg}");
                MecariAnalysisResult r;
                try { r = MecariJsonParser.ParseAnalysis(rec.Json, rec.Text, split); }
                catch (Exception e) { Fail("parse failed: " + e.Message); continue; }

                var raw = (Dictionary<string, object?>)MecariJsonReader.ParseValue(rec.Json)!;
                var rawTokens = (List<object?>)raw["tokens"]!;
                if (rawTokens.Count != r.Tokens.Count) Fail("token count differs from raw JSON");
                if (r.HasPitchAccent != pitchModel) Fail($"has_pitch_accent={r.HasPitchAccent}");
                if (!string.Equals((string)raw["normalized_text"]!, r.NormalizedText, StringComparison.Ordinal)) Fail("normalized_text");

                var sb = new StringBuilder();
                for (int i = 0; i < r.Tokens.Count; i++)
                {
                    var t = r.Tokens[i];
                    var rt = (Dictionary<string, object?>)rawTokens[i]!;
                    tokensTotal++;
                    if (rec.Text.Substring(t.Start, t.End - t.Start) != t.Surface) Fail($"token {i} surface slice");
                    if ((string)rt["surface"]! != t.Surface) Fail($"token {i} surface != raw surface");
                    if (r.NormalizedText.Substring(t.NormalizedStart, t.NormalizedEnd - t.NormalizedStart) != t.NormalizedSurface) Fail($"token {i} normalized slice");
                    if ((string)rt["normalized_surface"]! != t.NormalizedSurface) Fail($"token {i} normalized_surface != raw");
                    if ((string)rt["leading_whitespace"]! != t.LeadingWhitespace)
                        whitespaceDiffs.Add($"[{rec.Id}] token {i} leading_whitespace raw={Escape((string)rt["leading_whitespace"]!)} slice={Escape(t.LeadingWhitespace)}");
                    sb.Append(t.LeadingWhitespace).Append(t.Surface);

                    string pron = string.Concat(t.PronParts.Where(p => !p.IsSpecial).Select(p => p.Pronunciation));
                    if (pron != t.Pronunciation) Fail($"token {i} pron");
                    foreach (var p in t.PronParts)
                    {
                        if (!pitchModel && (p.HasAccent || p.AccentType.HasValue || p.PhraseStart)) Fail($"token {i} has accent in non-pitch model");
                        if (p.IsSpecial && p.Moras.Count != 0) Fail($"token {i} special part has moras");
                        if (checkMoras && !p.IsSpecial && string.Concat(p.Moras) != p.Pronunciation) Fail($"token {i} moras do not concatenate to pron '{p.Pronunciation}'");
                        if (pitchModel && p.HasAccent && checkMoras && p.AccentType > p.Moras.Count) Fail($"token {i} accent_type {p.AccentType} > moras {p.Moras.Count}");
                    }
                }
                sb.Append(r.TrailingWhitespace);
                if (sb.ToString() != rec.Text) Fail("reconstruction identity");
                if ((string)raw["trailing_whitespace"]! != r.TrailingWhitespace)
                    whitespaceDiffs.Add($"[{rec.Id}] trailing_whitespace raw={Escape((string)raw["trailing_whitespace"]!)} slice={Escape(r.TrailingWhitespace)}");

                bool anyNonSpecial = r.Tokens.Any(t => t.PronParts.Any(p => !p.IsSpecial));
                if (!pitchModel && r.AccentPhrases.Count != 0) Fail("accent phrases in non-pitch model");
                if (pitchModel && anyNonSpecial && r.AccentPhrases.Count == 0) Fail("no accent phrases in pitch model");
                foreach (var ph in r.AccentPhrases)
                {
                    phrases++;
                    if (rec.Text.Substring(ph.Start, ph.End - ph.Start) != ph.Text) Fail($"phrase {ph.Index} text slice");
                    if (string.Concat(ph.Moras) != ph.Pronunciation && checkMoras) Fail($"phrase {ph.Index} moras");
                    if (ph.AccentType.HasValue && (ph.AccentType < 0 || (checkMoras && ph.AccentType > ph.MoraCount)))
                        Fail($"phrase {ph.Index} accent {ph.AccentType} out of range (moras {ph.MoraCount})");
                }
            }

            TestContext.Out.WriteLine($"{model}: {records.Count} records, {tokensTotal} tokens, {phrases} phrases, mora checks={(checkMoras ? "native" : "skipped")}");
            if (whitespaceDiffs.Count > 0)
            {
                TestContext.Out.WriteLine($"{whitespaceDiffs.Count} raw-vs-slice whitespace differences (informational; slices guarantee reconstruction):");
                foreach (var w in whitespaceDiffs.Take(20)) TestContext.Out.WriteLine("  " + w);
            }
            Assert.That(failures, Is.Empty, string.Join("\n", failures.Take(50)));
        }

        [TestCaseSource(nameof(Models))]
        public void Golden_LiveNativeOutputMatches(string model)
        {
            var native = TryNative();
            string? dir = Environment.GetEnvironmentVariable("UMECARI_TEST_MODEL_DIR");
            if (native == null || string.IsNullOrEmpty(dir)) NativeTestEnv.Skip("Needs a loadable UMECARI_NATIVE_LIB and UMECARI_TEST_MODEL_DIR.");
            string path = Path.Combine(dir!, "mecari_" + model + ".bin.xz");
            if (!File.Exists(path)) NativeTestEnv.Skip($"Model not found: {path}", optional: model != NativeTestEnv.RequiredModel);

            var records = Load(model);
            var diffs = new List<string>();
            using (var engine = native!.CreateEngine(File.ReadAllBytes(path), 0))
            {
                foreach (var rec in records)
                {
                    string live = engine.AnalyzeJson(rec.Text);
                    if (!string.Equals(live, rec.Json, StringComparison.Ordinal))
                        diffs.Add($"[{rec.Id}] {Escape(rec.Text)}");
                }
            }
            Assert.That(diffs, Is.Empty, $"{diffs.Count}/{records.Count} records differ from golden:\n" + string.Join("\n", diffs.Take(30)));
        }

        private static string Escape(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
