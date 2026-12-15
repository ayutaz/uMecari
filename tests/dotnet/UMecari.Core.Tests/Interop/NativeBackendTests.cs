#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;
using UMecari.Interop;
using UMecari.Json;

namespace UMecari.Tests.Interop
{
    /// <summary>
    /// Real inference through libmecari_capi. Runs only when UMECARI_NATIVE_LIB and
    /// UMECARI_TEST_MODEL_DIR are set; otherwise every test is ignored.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class NativeBackendTests
    {
        private const string PitchModel = "prons_pitch";

        private static IMecariEngineHandle CreateEngine(string model, ulong maxDecompressed = 0)
        {
            var b = NativeTestEnv.RequireNative();
            return b.CreateEngine(NativeTestEnv.ModelBytes(model), maxDecompressed);
        }

        private static MecariAnalysisResult Analyze(IMecariEngineHandle engine, string text)
        {
            var info = MecariJsonParser.ParseEngineInfo(engine.InfoJson);
            var model = new MecariModelInfo(null, null, null, null, info.PronType, info.ModelKind, info.HasPitchAccent);
            return MecariJsonParser.ParseAnalysis(engine.AnalyzeJson(text), text, NativeBackend.Shared, model, keepRawJson: true);
        }

        private static void AssertConsistent(MecariAnalysisResult r)
        {
            var sb = new StringBuilder();
            int prevEnd = 0;
            foreach (var t in r.Tokens)
            {
                Assert.That(t.Start, Is.GreaterThanOrEqualTo(prevEnd));
                Assert.That(t.End, Is.GreaterThanOrEqualTo(t.Start));
                Assert.That(t.Surface, Is.EqualTo(r.Text.Substring(t.Start, t.End - t.Start)));
                Assert.That(t.NormalizedSurface, Is.EqualTo(r.NormalizedText.Substring(t.NormalizedStart, t.NormalizedEnd - t.NormalizedStart)));
                Assert.That(Encoding.UTF8.GetByteCount(r.Text.Substring(0, t.Start)), Is.EqualTo(t.Utf8Start));
                Assert.That(Encoding.UTF8.GetByteCount(r.Text.Substring(0, t.End)), Is.EqualTo(t.Utf8End));
                sb.Append(t.LeadingWhitespace).Append(t.Surface);
                prevEnd = t.End;
                foreach (var p in t.PronParts)
                {
                    if (!r.HasPitchAccent)
                    {
                        Assert.That(p.HasAccent, Is.False);
                        Assert.That(p.AccentType, Is.Null);
                    }
                    if (!p.HasAccent) Assert.That(p.AccentType, Is.Null);
                    if (p.IsSpecial) Assert.That(p.Moras, Is.Empty);
                    else Assert.That(string.Concat(p.Moras), Is.EqualTo(p.Pronunciation));
                }
            }
            sb.Append(r.TrailingWhitespace);
            Assert.That(sb.ToString(), Is.EqualTo(r.Text), "reconstruction identity");
            if (!r.HasPitchAccent) Assert.That(r.AccentPhrases, Is.Empty);
            foreach (var ph in r.AccentPhrases)
            {
                Assert.That(string.Concat(ph.Moras), Is.EqualTo(ph.Pronunciation));
                Assert.That(ph.Text, Is.EqualTo(r.Text.Substring(ph.Start, ph.End - ph.Start)));
                if (ph.AccentType.HasValue)
                    Assert.That(ph.AccentType.Value, Is.InRange(0, ph.MoraCount));
            }
        }

        private static string Dump(MecariAnalysisResult r)
        {
            var sb = new StringBuilder();
            foreach (var t in r.Tokens)
            {
                sb.Append($"tok[{t.Index}] '{t.Surface}' [{t.Start},{t.End}) bytes[{t.Utf8Start},{t.Utf8End}) sem={t.IsSemiotic}:{t.SemioticType}\n");
                foreach (var p in t.PronParts)
                    sb.Append($"    part '{p.Pronunciation}' moras=[{string.Join("|", p.Moras)}] special={p.IsSpecial} foreign={p.IsForeignScript} hasAccent={p.HasAccent} phraseStart={p.PhraseStart} accent={(p.AccentType?.ToString() ?? "null")}\n");
            }
            foreach (var ph in r.AccentPhrases)
                sb.Append($"phrase[{ph.Index}] '{ph.Text}' pron='{ph.Pronunciation}' moras={ph.MoraCount} accent={(ph.AccentType?.ToString() ?? "null")} tokens=[{string.Join(",", ph.TokenIndices)}]\n");
            return sb.ToString();
        }

        [Test]
        public void Abi_And_BuildInfo()
        {
            var b = NativeTestEnv.RequireNative();
            Assert.That(b.AbiVersion, Is.EqualTo(1u));
            Assert.That(b.BuildInfoJson, Does.StartWith("{"));
            var bi = b.BuildInfo;
            Assert.That(bi.AbiVersion, Is.EqualTo(1));
            TestContext.WriteLine(b.BuildInfoJson);
            // Static string: reading it repeatedly must be stable (never freed).
            Assert.That(NativeBackend.PtrToUtf8Z(NativeMethods.mecari_build_info()), Is.EqualTo(b.BuildInfoJson));
        }

        [TestCase("prons_pitch", true, MecariPronType.Prons, MecariModelKind.LinearAccent)]
        [TestCase("prons", false, MecariPronType.Prons, MecariModelKind.LinearPronOnly)]
        [TestCase("readings", false, MecariPronType.Readings, MecariModelKind.LinearPronOnly)]
        public void EngineInfo_MatchesModel(string model, bool pitch, MecariPronType pron, MecariModelKind kind)
        {
            using (var e = CreateEngine(model))
            {
                var info = MecariJsonParser.ParseEngineInfo(e.InfoJson);
                Assert.That(info.HasPitchAccent, Is.EqualTo(pitch));
                Assert.That(info.PronType, Is.EqualTo(pron));
                Assert.That(info.ModelKind, Is.EqualTo(kind));
                Assert.That(e.InfoJson, Is.SameAs(e.InfoJson), "info JSON is cached");
            }
        }

        [Test]
        public void Analyze_TokyoSentence_PitchModel()
        {
            using (var e = CreateEngine(PitchModel))
            {
                var r = Analyze(e, "東京都に行きます。");
                TestContext.WriteLine(Dump(r));
                AssertConsistent(r);
                Assert.That(r.HasPitchAccent, Is.True);
                Assert.That(r.Tokens, Is.Not.Empty);
                Assert.That(r.AccentPhrases, Is.Not.Empty);
                Assert.That(r.Pronunciation, Does.StartWith("とーきょーと"));
                Assert.That(r.AccentPhrases[0].Pronunciation, Does.StartWith("とーきょーと"));
                // Official demo renders 東京都 as ^とーきょ!ーと: nucleus after the 3rd mora.
                Assert.That(r.AccentPhrases[0].AccentType, Is.EqualTo(3));
                Assert.That(r.AccentPhrases.All(p => p.AccentType.HasValue), Is.True, "pitch model phrases have accent info");
                Assert.That(r.RawJson, Is.Not.Null);
            }
        }

        [TestCase("prons")]
        [TestCase("readings")]
        public void Analyze_NonPitchModel_HasNoAccent(string model)
        {
            using (var e = CreateEngine(model))
            {
                var r = Analyze(e, "東京都に行きます。");
                AssertConsistent(r);
                Assert.That(r.HasPitchAccent, Is.False);
                Assert.That(r.AccentPhrases, Is.Empty);
                Assert.That(r.Tokens.SelectMany(t => t.PronParts).All(p => p.AccentType == null && !p.HasAccent && !p.PhraseStart), Is.True);
                if (model == "readings") Assert.That(r.Pronunciation, Does.StartWith("とうきょうと"));
                else Assert.That(r.Pronunciation, Does.StartWith("とーきょーと"));
            }
        }

        [TestCase("今日は😀いい天気👨‍👩‍👧です")]
        [TestCase("一行目\r\n二行目\r\n")]
        [TestCase("Caféでコーヒー")]
        [TestCase("ﾊﾝｶｸｶﾀｶﾅとｶﾞｷﾞ")]
        [TestCase("１２３４円と2024年12月15日")]
        [TestCase("  前後に空白  ")]
        [TestCase("ABC株式会社のiPhone")]
        [TestCase("𠮷野家で食べた")]
        [TestCase("「引用」と（括弧）！？")]
        [TestCase("\t")]
        [TestCase("a")]
        public void Analyze_VariousInputs_AreConsistent(string text)
        {
            using (var e = CreateEngine(PitchModel))
            {
                var r = Analyze(e, text);
                TestContext.WriteLine(Dump(r));
                AssertConsistent(r);
            }
        }

        [Test]
        public void Analyze_FullWidthDigits_AreNormalized()
        {
            using (var e = CreateEngine(PitchModel))
            {
                var r = Analyze(e, "１２３");
                AssertConsistent(r);
                TestContext.WriteLine(r.NormalizedText + " changes=" + r.HasNormalizationChanges);
                Assert.That(r.NormalizedText, Is.Not.EqualTo(r.Text));
                Assert.That(r.HasNormalizationChanges, Is.True);
            }
        }

        [Test]
        public void Analyze_Empty_And_WhitespaceOnly()
        {
            using (var e = CreateEngine(PitchModel))
            {
                var r = Analyze(e, string.Empty);
                AssertConsistent(r);
                Assert.That(r.Tokens, Is.Empty);
                Assert.That(r.AccentPhrases, Is.Empty);

                var w = Analyze(e, " 　\n ");
                AssertConsistent(w);
                Assert.That(string.Concat(w.Tokens.Select(t => t.LeadingWhitespace + t.Surface)) + w.TrailingWhitespace, Is.EqualTo(" 　\n "));
            }
        }

        [Test]
        public void Analyze_LongText()
        {
            using (var e = CreateEngine(PitchModel))
            {
                string text = string.Concat(Enumerable.Repeat("吾輩は猫である。名前はまだ無い。😀 ", 200));
                var r = Analyze(e, text);
                AssertConsistent(r);
                Assert.That(r.Tokens.Count, Is.GreaterThan(1000));
            }
        }

        [Test]
        public void Analyze_EmbeddedNul()
        {
            using (var e = CreateEngine(PitchModel))
            {
                string text = "東京\0大阪";
                MecariAnalysisResult? r = null;
                try { r = Analyze(e, text); }
                catch (MecariAnalysisException ex)
                {
                    // Rejecting NUL is acceptable; crashing or truncating silently is not.
                    TestContext.WriteLine("NUL rejected: " + ex.Message);
                    return;
                }
                TestContext.WriteLine(Dump(r));
                AssertConsistent(r);
                Assert.That(r.Tokens.Last().End + r.TrailingWhitespace.Length, Is.EqualTo(text.Length), "input must not be truncated at NUL");
            }
        }

        [Test]
        public void AnalyzeJsonUtf8_InvalidUtf8_ThrowsInvalidArgument()
        {
            using (var e = CreateEngine(PitchModel))
            {
                foreach (var bad in new[]
                {
                    new byte[] { 0xFF },
                    new byte[] { 0xE6, 0x9D },                 // truncated 3-byte sequence
                    new byte[] { 0xC0, 0xAF },                 // overlong
                    new byte[] { 0xED, 0xA0, 0x80 },           // encoded surrogate
                    new byte[] { (byte)'a', 0x80, (byte)'b' }, // lone continuation
                })
                {
                    var ex = Assert.Throws<MecariAnalysisException>(() => e.AnalyzeJsonUtf8(bad))!;
                    Assert.That(ex.Status, Is.EqualTo(MecariStatusCode.InvalidArgument), ex.Message);
                }
                // Engine still usable afterwards.
                Assert.That(e.AnalyzeJsonUtf8(Encoding.UTF8.GetBytes("猫")), Does.Contain("\"tokens\""));
                Assert.That(e.AnalyzeJsonUtf8(ReadOnlySpan<byte>.Empty), Does.Contain("\"tokens\""));
            }
        }

        [Test]
        public void Analyze_LoneSurrogate_DoesNotThrow()
        {
            using (var e = CreateEngine(PitchModel))
            {
                // Encoded as U+FFFD by .NET; offsets must still map back.
                string text = "あ\uD800い";
                var r = Analyze(e, text);
                Assert.That(string.Concat(r.Tokens.Select(t => t.LeadingWhitespace + t.Surface)) + r.TrailingWhitespace, Is.EqualTo(text));
            }
        }

        [Test]
        public void CreateEngine_CorruptBytes_ThrowsModelException()
        {
            var b = NativeTestEnv.RequireNative();
            int baseline = MecariEngineSafeHandle.LiveCount;
            var rnd = new Random(42);
            var random = new byte[4096];
            rnd.NextBytes(random);
            var full = NativeTestEnv.ModelBytes(PitchModel);
            var truncated = full.Take(full.Length / 2).ToArray();
            var xzHeaderOnly = full.Take(64).ToArray();

            foreach (var bytes in new[] { random, truncated, xzHeaderOnly, new byte[] { 0 } })
            {
                var ex = Assert.Throws<MecariModelException>(() => b.CreateEngine(bytes, 0))!;
                Assert.That(ex.Kind, Is.EqualTo(MecariModelErrorKind.LoadFailed).Or.EqualTo(MecariModelErrorKind.TooLarge), ex.Message);
                TestContext.WriteLine(ex.Message);
            }
            var empty = Assert.Throws<MecariModelException>(() => b.CreateEngine(Array.Empty<byte>(), 0))!;
            Assert.That(empty.Kind, Is.EqualTo(MecariModelErrorKind.LoadFailed));
            Assert.That(MecariEngineSafeHandle.LiveCount, Is.EqualTo(baseline));
        }

        [Test]
        public void CreateEngine_MaxDecompressedTooSmall_ThrowsModelException()
        {
            var b = NativeTestEnv.RequireNative();
            var ex = Assert.Throws<MecariModelException>(() => b.CreateEngine(NativeTestEnv.ModelBytes(PitchModel), 1024))!;
            TestContext.WriteLine($"{ex.Kind}: {ex.Message}");
        }

        [Test]
        public void CreateDestroy_Repeated_ReleasesEngines()
        {
            NativeTestEnv.RequireNative();
            int baseline = MecariEngineSafeHandle.LiveCount;
            for (int i = 0; i < 20; i++)
            {
                var e = CreateEngine(PitchModel);
                Assert.That(MecariEngineSafeHandle.LiveCount, Is.EqualTo(baseline + 1));
                if (i % 2 == 0) Assert.That(e.AnalyzeJson("猫"), Does.Contain("\"tokens\""));
                e.Dispose();
                Assert.That(e.IsDisposed, Is.True);
                e.Dispose(); // idempotent
                Assert.That(MecariEngineSafeHandle.LiveCount, Is.EqualTo(baseline));
            }
        }

        [Test]
        public void CallsAfterDispose_ThrowObjectDisposed()
        {
            var e = CreateEngine(PitchModel);
            e.Dispose();
            Assert.Throws<ObjectDisposedException>(() => e.AnalyzeJson("猫"));
            Assert.Throws<ObjectDisposedException>(() => e.AnalyzeJsonUtf8(new byte[] { 0x41 }));
            Assert.Throws<ObjectDisposedException>(() => _ = ((NativeEngineHandle)e).AnalyzeCorpus("猫", "ltsv"));
        }

        [Test]
        public void ConcurrentAnalysis_IsConsistent()
        {
            using (var e = CreateEngine(PitchModel))
            {
                string[] texts = { "東京都に行きます。", "今日はいい天気です。", "吾輩は猫である。", "ABCと１２３" };
                var expected = texts.Select(t => e.AnalyzeJson(t)).ToArray();
                var errors = new List<string>();
                Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
                {
                    int k = i % texts.Length;
                    string json = e.AnalyzeJson(texts[k]);
                    if (json != expected[k]) lock (errors) errors.Add($"mismatch for {texts[k]}");
                });
                Assert.That(errors, Is.Empty);
            }
        }

        [Test]
        public void DisposeDuringConcurrentAnalysis_IsSafe()
        {
            NativeTestEnv.RequireNative();
            int baseline = MecariEngineSafeHandle.LiveCount;
            for (int round = 0; round < 5; round++)
            {
                var e = CreateEngine(PitchModel);
                string text = string.Concat(Enumerable.Repeat("東京都に行きます。", 50));
                using (var start = new ManualResetEventSlim(false))
                {
                    int ok = 0, disposed = 0;
                    var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
                    {
                        start.Wait();
                        for (int i = 0; i < 20; i++)
                        {
                            try
                            {
                                string json = e.AnalyzeJson(text);
                                Assert.That(json, Does.Contain("\"tokens\""));
                                Interlocked.Increment(ref ok);
                            }
                            catch (ObjectDisposedException)
                            {
                                Interlocked.Increment(ref disposed);
                            }
                        }
                    })).ToArray();
                    start.Set();
                    Thread.Sleep(5 + round * 5);
                    e.Dispose();
                    Task.WaitAll(tasks);
                    Assert.That(ok + disposed, Is.EqualTo(8 * 20));
                    TestContext.WriteLine($"round {round}: ok={ok} disposed={disposed}");
                }
                Assert.That(MecariEngineSafeHandle.LiveCount, Is.EqualTo(baseline), "engine destroyed after the last in-flight call");
            }
        }

        [Test]
        public void Finalizer_ReleasesUndisposedEngine()
        {
            NativeTestEnv.RequireNative();
            int baseline = MecariEngineSafeHandle.LiveCount;
            CreateAndDrop();
            for (int i = 0; i < 10 && MecariEngineSafeHandle.LiveCount != baseline; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.That(MecariEngineSafeHandle.LiveCount, Is.EqualTo(baseline));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void CreateAndDrop()
        {
            var e = CreateEngine(PitchModel);
            e.AnalyzeJson("猫");
        }

        [Test]
        public void MoraHelpers()
        {
            var b = NativeTestEnv.RequireNative();
            Assert.That(b.SplitMoras("きょーと"), Is.EqualTo(new[] { "きょ", "ー", "と" }));
            Assert.That(b.SplitMoras("がっこう"), Is.EqualTo(new[] { "が", "っ", "こ", "う" }));
            Assert.That(b.SplitMoras(string.Empty), Is.Empty);
            Assert.That(b.CountMoras("きょーと"), Is.EqualTo(3));
            Assert.That(b.CountMoras(string.Empty), Is.EqualTo(0));
            Assert.That(b.IsSpecialPron("∅"), Is.True);
            Assert.That(b.IsSpecialPron("*"), Is.True);
            Assert.That(b.IsSpecialPron("か"), Is.False);
            Assert.That(b.IsSpecialPron(string.Empty), Is.False);
            TestContext.WriteLine("SplitMoras(ABC) = " + string.Join("|", b.SplitMoras("ABC")));
            TestContext.WriteLine("SplitMoras(ヴァイオリン) = " + string.Join("|", b.SplitMoras("ヴァイオリン")));
        }

        [Test]
        public void Normalize_Sanity()
        {
            var b = NativeTestEnv.RequireNative();
            string n = b.Normalize("ﾃｽﾄ１２３", false);
            TestContext.WriteLine("Normalize = " + n);
            Assert.That(n, Is.Not.Empty);
            Assert.That(n, Is.Not.EqualTo("ﾃｽﾄ１２３"));
            Assert.That(b.Normalize(string.Empty, false), Is.EqualTo(string.Empty));
            Assert.That(b.Normalize("猫", true), Is.Not.Null);
            Assert.That(b.Normalize("a\0b", false), Is.Not.Null);
        }

        [TestCase("ltsv")]
        [TestCase("mcorpus")]
        public void AnalyzeCorpus_Formats(string format)
        {
            using (var e = CreateEngine(PitchModel))
            {
                string s;
                try { s = ((NativeEngineHandle)e).AnalyzeCorpus("東京都に行きます。", format); }
                catch (MecariAnalysisException ex) when (ex.Status == MecariStatusCode.Unimplemented)
                {
                    Assert.Ignore("mecari_engine_analyze_corpus is not built into this native library: " + ex.Message);
                    return;
                }
                TestContext.WriteLine(s);
                Assert.That(s, Is.Not.Empty);
            }
        }

        [Test]
        public void AnalyzeCorpus_UnknownFormat_Throws()
        {
            using (var e = CreateEngine(PitchModel))
            {
                Assert.Throws<MecariAnalysisException>(() => ((NativeEngineHandle)e).AnalyzeCorpus("猫", "no_such_format"));
            }
        }

        [Test]
        public void Analyzer_EndToEnd_WithNativeBackend()
        {
            NativeTestEnv.RequireNative();
            var path = NativeTestEnv.RequireModel(PitchModel);
            using (var a = MecariAnalyzer.CreateFromFile(path, new MecariSettings { Backend = NativeBackend.Shared }))
            {
                Assert.That(a.Backend.IsRealInference, Is.True);
                Assert.That(a.ModelInfo.HasPitchAccent, Is.True);
                Assert.That(a.ModelInfo.Path, Is.EqualTo(path));
                var r = a.Analyze("東京都に行きます。");
                AssertConsistent(r);
                var batch = a.AnalyzeBatchAsync(new[] { "猫", "犬", "東京" }, 2).GetAwaiter().GetResult();
                Assert.That(batch.Select(x => x.Text), Is.EqualTo(new[] { "猫", "犬", "東京" }));
            }
        }
    }
}
