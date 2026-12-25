#nullable enable
#if UMECARI_CANDIDATE
using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UMecari.Json;

namespace UMecari.Tests.Interop
{
    public sealed class WheelTests
    {
        private static string Decode(string value) => Encoding.UTF8.GetString(Convert.FromBase64String(value));

        [TestCase("prons_pitch")]
        [TestCase("prons")]
        [TestCase("readings_pitch")]
        [TestCase("readings")]
        [TestCase("tenji")]
        public void Reference(string name)
        {
            string directory = Environment.GetEnvironmentVariable("UMECARI_REFERENCE")!;
            var meta = (System.Collections.Generic.Dictionary<string, object?>)
                MecariJsonReader.ParseValue(File.ReadAllText(Path.Combine(directory, "metadata.json")))!;
            Assert.AreEqual(meta["dll_sha"], MecariModelManager.ComputeSha256(File.ReadAllBytes(NativeTestEnv.LibPath!)));
            var models = (System.Collections.Generic.Dictionary<string, object?>)meta["models"]!;
            var model = (System.Collections.Generic.Dictionary<string, object?>)models[name]!;
            var bytes = File.ReadAllBytes((string)model["file"]!);
            Assert.AreEqual(model["sha"], MecariModelManager.ComputeSha256(bytes));
            using var analyzer = MecariAnalyzer.CreateFromBytes(bytes, new MecariSettings { KeepRawJson = true });
            int count = 0;
            foreach (string line in File.ReadLines(Path.Combine(directory, name + ".tsv")))
            {
                var fields = line.Split('\t');
                string input = Decode(fields[1]);
                var result = analyzer.Analyze(input);
                Assert.AreEqual(Decode(fields[2]), result.RawJson, fields[0]);
                Assert.AreEqual(Decode(fields[3]), result.Pronunciation, fields[0]);
                Assert.AreEqual(result.Pronunciation, analyzer.AnalyzePronunciation(input), fields[0]);
                count++;
            }
            Assert.GreaterOrEqual(count, 413);
            Assert.AreEqual(meta["inputs"], count);
        }
    }
}
#endif
