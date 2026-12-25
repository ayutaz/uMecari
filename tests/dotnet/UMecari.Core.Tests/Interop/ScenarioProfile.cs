#nullable enable
#if UMECARI_PROFILE
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace UMecari.Tests.Interop
{
    public sealed class ScenarioProfile
    {
        [Test]
        public void RepeatedLines()
        {
            string dir = Environment.GetEnvironmentVariable("UMECARI_SCENARIO")!;
            var rows = ScenarioTable.Parse(ScenarioTable.ReadUtf8(Path.Combine(dir, "dialogue.csv")))
                .Skip(1).Where(row => row[1] == "ja").ToArray();
            var dictionary = MecariDictionary.Parse(ScenarioTable.ReadUtf8(Path.Combine(dir, "readings.tsv")));
            var timer = Stopwatch.StartNew();
            using var analyzer = MecariAnalyzer.CreateFromFile(Environment.GetEnvironmentVariable("UMECARI_READINGS_FILE")!);
            var init = timer.Elapsed.TotalMilliseconds;
            string Render(int i)
            {
                string text = rows[i % rows.Length][3];
                return ScenarioRuby.Format(text, ScenarioRuby.Generate(text, analyzer, dictionary));
            }
            var warm = Enumerable.Range(0, rows.Length).Select(Render).ToArray();
            using var output = new StreamWriter(File.Open(Environment.GetEnvironmentVariable("UMECARI_PROFILE_FILE")!,
                FileMode.CreateNew, FileAccess.Write));
            using var process = Process.GetCurrentProcess();
            output.WriteLine("rows,trial,init_ms,elapsed_ms,p50_us,p95_us,p99_us,alloc_bytes,peak_working_set_bytes");
            foreach (int n in new[] { 100, 1000, 10000 })
            for (int trial = 1; trial <= 3; trial++)
            {
                var samples = new double[n];
                long before = GC.GetAllocatedBytesForCurrentThread();
                timer.Restart();
                for (int i = 0; i < n; i++)
                {
                    long start = Stopwatch.GetTimestamp();
                    var result = Render(i);
                    samples[i] = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
                    if (result != warm[i % rows.Length]) Assert.Fail($"Changed row {i}");
                }
                var total = timer.Elapsed.TotalMilliseconds;
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Array.Sort(samples);
                process.Refresh();
                output.WriteLine(FormattableString.Invariant($"{n},{trial},{init:F2},{total:F2},{samples[n/2-1]:F2},{samples[n*95/100-1]:F2},{samples[n*99/100-1]:F2},{allocated},{process.PeakWorkingSet64}"));
            }
        }
    }
}
#endif
