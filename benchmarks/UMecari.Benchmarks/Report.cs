#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace UMecari.Benchmarks
{
    /// <summary>Markdown summary of a <see cref="BenchRun"/>.</summary>
    internal static class Report
    {
        private static string F(double v, int d = 1) =>
            double.IsNaN(v) || double.IsInfinity(v) ? "n/a" : v.ToString("N" + d.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        private static string Short(string sha) => sha.Length > 7 && sha.All(Uri.IsHexDigit) ? "`" + sha.Substring(0, 7) + "`" : sha;

        private static string MiB(long bytes) => F(bytes / 1048576.0, 1) + " MiB";
        private static string KbToMiB(long kb) => F(kb / 1024.0, 1);

        public static string Markdown(BenchRun r)
        {
            var sb = new StringBuilder();
            var m = r.Machine;
            sb.AppendLine($"# uMecari benchmark ({r.Platform}, {r.DateUtc})");
            sb.AppendLine();
            if (r.Options.Quick)
            {
                sb.AppendLine("> **Quick smoke run** (1 measured pass, reduced scaling runs): checks that the harness works end to end. These are not benchmark results.");
                sb.AppendLine();
            }
            sb.AppendLine("| Machine | |");
            sb.AppendLine("|---|---|");
            sb.AppendLine($"| Model / CPU | {m.Model ?? "-"} / {m.Cpu ?? "-"} |");
            sb.AppendLine($"| Cores | {m.LogicalCpus} logical" + (m.PerformanceCores != null ? $" ({m.PerformanceCores}P + {m.EfficiencyCores}E)" : "") + " |");
            sb.AppendLine($"| Memory | {(m.MemoryBytes != null ? F(m.MemoryBytes.Value / 1073741824.0, 0) + " GiB" : "-")} |");
            sb.AppendLine($"| OS | {m.OsVersion ?? m.Os} ({m.Arch}) |");
            sb.AppendLine($"| Runtime | {m.Runtime} (server GC: {m.ServerGc}) |");
            sb.AppendLine($"| Load avg (1 min) at start | {F(m.LoadAvg1mAtStart, 2)} |");
            if (m.CiRunner != null) sb.AppendLine($"| CI runner | {m.CiRunner} |");
            if (m.GitSha != null) sb.AppendLine($"| Commit | {m.GitSha} |");
            string pin = r.Native.PymecariCommit ?? "(no build_info.json next to the library)";
            sb.AppendLine($"| Native library | pymecari {Short(pin)}" + (r.Native.UpstreamCommit != null ? $", google/mecari {Short(r.Native.UpstreamCommit)}" : "")
                + (r.Native.RepoPin != null && r.Native.PymecariCommit != null && r.Native.RepoPin != r.Native.PymecariCommit ? $" (**differs from the checkout's pin {Short(r.Native.RepoPin)}**)" : "")
                + (r.Native.LibrarySha256 != null ? $", sha256 `{r.Native.LibrarySha256.Substring(0, 12)}…`" : "") + " |");
            sb.AppendLine($"| Corpus | {r.Options.Corpus}: {r.Options.CorpusSentences} sentences, {r.Options.CorpusUtf8Bytes} UTF-8 bytes |");
            sb.AppendLine($"| Iterations / warm-up | {r.Options.Iterations} / {r.Options.WarmupPasses} full passes{(r.Options.Quick ? " (quick)" : "")} |");
            sb.AppendLine();

            sb.AppendLine("## Sizes");
            sb.AppendLine();
            sb.AppendLine("| Item | Size |");
            sb.AppendLine("|---|---:|");
            if (r.Native.LibraryBytes != null) sb.AppendLine($"| Native library ({System.IO.Path.GetFileName(r.Native.Library)}) | {MiB(r.Native.LibraryBytes.Value)} |");
            foreach (var kv in r.Sizes.ModelFileBytes)
            {
                string dec = r.Sizes.ModelDecompressedBytes.TryGetValue(kv.Key, out long d) ? $" (decompressed {MiB(d)})" : "";
                sb.AppendLine($"| Model mecari_{kv.Key}.bin.xz | {MiB(kv.Value)}{dec} |");
            }
            if (r.Sizes.PackageBytesWithoutPlugins != null)
            {
                sb.AppendLine($"| UPM package without native plugins | {MiB(r.Sizes.PackageBytesWithoutPlugins.Value)} |");
                if (r.Sizes.PluginBytesByPlatform.Count > 0)
                    sb.AppendLine($"| UPM package with native plugins | {MiB(r.Sizes.PackageBytesWithPlugins!.Value)} ({r.Sizes.PackageFiles} files) |");
                else
                    sb.AppendLine($"| UPM package with native plugins | n/a: no native plugins in this checkout ({r.Sizes.PackageFiles} files) |");
            }
            foreach (var kv in r.Sizes.PluginBytesByPlatform.OrderBy(k => k.Key, StringComparer.Ordinal))
                sb.AppendLine($"| Plugins/{kv.Key} | {MiB(kv.Value)} |");
            sb.AppendLine();
            sb.AppendLine($"Native library load (dlopen + ABI check): {F(r.Native.LoadMs, 1)} ms.");
            sb.AppendLine();

            var ok = r.Models.Where(x => x.Skipped == null).ToList();
            sb.AppendLine("## Model load and memory");
            sb.AppendLine();
            sb.AppendLine("RSS columns come from a fresh child process per model (`--memory-probe`): RSS before init, the increase caused by `CreateFromBytes`, RSS after one pass over the corpus, and after `Dispose`. The in-process deltas of later models are understated because the allocator reuses memory freed by earlier models.");
            sb.AppendLine();
            sb.AppendLine("| Model | File read (ms) | Init `CreateFromBytes` (ms) | First call (ms) | RSS before (MiB) | RSS +init (MiB) | RSS after 1 pass (MiB) | RSS after Dispose (MiB) |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var x in ok)
            {
                var im = x.IsolatedMemory;
                sb.AppendLine($"| {x.Model} | {F(x.FileReadMs)} | {F(x.InitMs)} | {F(x.FirstCallMs)} | " +
                    (im != null ? $"{KbToMiB(im.BeforeInitKb)} | {KbToMiB(im.InitDeltaKb)} | {KbToMiB(im.AfterFirstPassKb)} | {KbToMiB(im.AfterDisposeKb)} |"
                                : $"- | {KbToMiB(x.EngineRssDeltaKb)} (in-process) | - | - |"));
            }
            sb.AppendLine();

            sb.AppendLine("## Single-sentence latency (one thread, warm)");
            sb.AppendLine();
            sb.AppendLine("`Analyze` = full `MecariAnalyzer.Analyze` (P/Invoke + JSON parse + result objects). `raw` = `AnalyzeJson` only (P/Invoke + UTF-8 marshalling). Wall clock in µs; CPU = thread CPU time.");
            sb.AppendLine();
            sb.AppendLine("| Model | p50 | p95 | p99 | mean | CPU p50 | raw p50 | raw mean | sent/s (1 thread) | load avg |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var x in ok)
            {
                var l = x.LatencyUs!;
                sb.AppendLine($"| {x.Model} | {F(l.P50, 0)} | {F(l.P95, 0)} | {F(l.P99, 0)} | {F(l.Mean, 0)} | {(x.CpuUs != null ? F(x.CpuUs.P50, 0) : "n/a")} | {(x.RawJsonLatencyUs != null ? F(x.RawJsonLatencyUs.P50, 0) : "-")} | {(x.RawJsonLatencyUs != null ? F(x.RawJsonLatencyUs.Mean, 0) : "-")} | {F(x.SingleThreadSentencesPerSecond, 0)} | {F(x.LoadAvg1mBefore, 1)} |");
            }
            sb.AppendLine();

            sb.AppendLine("## Managed allocations and GC");
            sb.AppendLine();
            sb.AppendLine("| Model | Analyze: bytes/call | bytes/input char | Gen0/1/2 GCs | raw AnalyzeJson: bytes/call | tokens/sentence |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|");
            foreach (var x in ok)
            {
                var a = x.AllocAnalyze!;
                sb.AppendLine($"| {x.Model} | {F(a.BytesPerCall, 0)} | {F(a.BytesPerInputChar, 0)} | {a.Gen0Collections}/{a.Gen1Collections}/{a.Gen2Collections} (in {x.MeasuredCalls} calls) | {(x.AllocRawJson != null ? F(x.AllocRawJson.BytesPerCall, 0) : "-")} | {F(x.TokensPerSentence, 1)} |");
            }
            sb.AppendLine();

            if (ok.Count > 0)
            {
                var workers = ok[0].BatchAsync.Select(p => p.Workers).ToList();
                sb.AppendLine("## Throughput scaling (sentences/s, best of N runs; speedup vs 1 worker)");
                sb.AppendLine();
                sb.AppendLine("| Model | API | " + string.Join(" | ", workers.Select(w => $"{w}")) + " |");
                sb.AppendLine("|---|---|" + string.Concat(workers.Select(_ => "---:|")));
                foreach (var x in ok)
                {
                    sb.AppendLine($"| {x.Model} | `AnalyzeBatchAsync(maxConcurrency)` | " + string.Join(" | ", x.BatchAsync.Select(p => $"{F(p.SentencesPerSecond, 0)} (x{F(p.Speedup, 2)})")) + " |");
                    sb.AppendLine($"| {x.Model} | dedicated threads, shared analyzer | " + string.Join(" | ", x.Threads.Select(p => $"{F(p.SentencesPerSecond, 0)} (x{F(p.Speedup, 2)})")) + " |");
                }
                sb.AppendLine();

                var first = ok[0];
                sb.AppendLine($"## Latency by category ({first.Model}, mean µs, slowest first)");
                sb.AppendLine();
                sb.AppendLine("| Category | Sentences | p50 | mean |");
                sb.AppendLine("|---|---:|---:|---:|");
                foreach (var c in first.Categories)
                    sb.AppendLine($"| {c.Category} | {c.Sentences} | {F(c.P50Us, 0)} | {F(c.MeanUs, 0)} |");
                sb.AppendLine();
            }

            foreach (var x in r.Models.Where(x => x.Skipped != null))
                sb.AppendLine($"- {x.Model}: skipped ({x.Skipped})");
            return sb.ToString();
        }
    }
}
