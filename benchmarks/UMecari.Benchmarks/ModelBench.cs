#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UMecari.Backend;

namespace UMecari.Benchmarks
{
    /// <summary>All measurements for one model.</summary>
    internal static class ModelBench
    {
        public static ModelResult Run(string name, string path, List<Sentence> corpus, IMecariBackend backend, Options o)
        {
            var r = new ModelResult { Model = name, ModelFileBytes = new FileInfo(path).Length };
            string[] texts = corpus.Select(s => s.Text).ToArray();
            long inputChars = texts.Sum(t => (long)t.Length);
            Console.Error.WriteLine($"[{name}] {path}");

            // ---- memory in a fresh process (clean RSS deltas per model) ---------------------
            r.IsolatedMemory = MemoryProbe.Spawn(path, o.Corpus);
            if (r.IsolatedMemory != null)
                Console.Error.WriteLine($"[{name}] isolated RSS: +{r.IsolatedMemory.InitDeltaKb / 1024.0:F1} MiB at init, {r.IsolatedMemory.AfterFirstPassKb / 1024.0:F1} MiB after one pass");

            // ---- init: file read and engine creation measured separately -------------------
            r.MemoryBeforeInit = Mem.Snapshot();
            var sw = Stopwatch.StartNew();
            byte[] bytes = File.ReadAllBytes(path);
            r.FileReadMs = sw.Elapsed.TotalMilliseconds;
            var settings = new MecariSettings { Backend = backend };
            sw.Restart();
            var analyzer = MecariAnalyzer.CreateFromBytes(bytes, settings, name);
            r.InitMs = sw.Elapsed.TotalMilliseconds;
            r.PronType = analyzer.ModelInfo.PronType.ToString();
            r.HasPitchAccent = analyzer.ModelInfo.HasPitchAccent;
            byte[]? keepBytes = o.Quick ? null : bytes; // reused for the raw-engine run
            bytes = null!;
            r.MemoryAfterInit = Mem.Snapshot();
            r.EngineRssDeltaKb = Mem.Rss(r.MemoryAfterInit) - Mem.Rss(r.MemoryBeforeInit);
            // Native part ~= RSS delta minus managed heap delta (the model byte[] is still alive
            // when keepBytes != null, so subtract it explicitly).
            r.EngineNativeDeltaKb = r.EngineRssDeltaKb
                - (r.MemoryAfterInit.ManagedHeapKb - r.MemoryBeforeInit.ManagedHeapKb);
            Console.Error.WriteLine($"[{name}] read {r.FileReadMs:F1} ms, init {r.InitMs:F1} ms, RSS +{r.EngineRssDeltaKb / 1024.0:F1} MiB");

            // ---- first call (cold caches) --------------------------------------------------
            sw.Restart();
            analyzer.Analyze(texts.First(t => t.Length > 0));
            r.FirstCallMs = sw.Elapsed.TotalMilliseconds;

            // ---- warm-up --------------------------------------------------------------------
            for (int w = 0; w < o.Warmup; w++)
                foreach (string t in texts) analyzer.Analyze(t);

            // ---- single-thread latency, CPU time, allocations ------------------------------
            int calls = texts.Length * o.Iterations;
            var lat = new double[calls];
            var cpu = new double[calls];
            long tokens = 0;
            int errors = 0;
            r.LoadAvg1mBefore = MachineInfo.LoadAvg1m();
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            long wall0 = Stopwatch.GetTimestamp();
            int k = 0;
            for (int it = 0; it < o.Iterations; it++)
            {
                for (int i = 0; i < texts.Length; i++, k++)
                {
                    double c0 = ThreadCpu.NowUs();
                    long t0 = Stopwatch.GetTimestamp();
                    try
                    {
                        var res = analyzer.Analyze(texts[i]);
                        if (it == 0) tokens += res.Tokens.Count;
                    }
                    catch (MecariException)
                    {
                        errors++;
                    }
                    long t1 = Stopwatch.GetTimestamp();
                    cpu[k] = ThreadCpu.NowUs() - c0;
                    lat[k] = (t1 - t0) * 1e6 / Stopwatch.Frequency;
                }
            }
            double wallS = (Stopwatch.GetTimestamp() - wall0) / (double)Stopwatch.Frequency;
            long alloc1 = GC.GetAllocatedBytesForCurrentThread();
            r.AllocAnalyze = new AllocInfo
            {
                BytesPerCall = (alloc1 - alloc0) / (double)calls,
                BytesPerInputChar = (alloc1 - alloc0) / (double)(inputChars * o.Iterations),
                Gen0Collections = GC.CollectionCount(0) - g0,
                Gen1Collections = GC.CollectionCount(1) - g1,
                Gen2Collections = GC.CollectionCount(2) - g2,
            };
            r.MeasuredCalls = calls;
            r.Errors = errors;
            r.LatencyUs = Stats.Of(lat);
            r.CpuUs = ThreadCpu.Available ? Stats.Of(cpu) : null;
            r.SingleThreadSentencesPerSecond = calls / wallS;
            r.TokensPerSentence = tokens / (double)texts.Length;
            r.Categories = corpus
                .Select((s, i) => (s.Category, i))
                .GroupBy(x => x.Category)
                .Select(g =>
                {
                    var v = g.SelectMany(x => Enumerable.Range(0, o.Iterations).Select(it => lat[it * texts.Length + x.i])).ToArray();
                    var st = Stats.Of(v);
                    return new CategoryStat { Category = g.Key, Sentences = g.Count(), P50Us = st.P50, MeanUs = st.Mean };
                })
                .OrderByDescending(c => c.MeanUs)
                .ToList();
            Console.Error.WriteLine($"[{name}] Analyze p50 {r.LatencyUs.P50:F0} us, p95 {r.LatencyUs.P95:F0} us, p99 {r.LatencyUs.P99:F0} us, cpu p50 {r.CpuUs?.P50:F0} us, {r.AllocAnalyze.BytesPerCall:F0} B/call");

            // ---- AnalyzeBatchAsync throughput by maxConcurrency -----------------------------
            int reps = Math.Max(2, o.Iterations);
            var batch = Enumerable.Range(0, reps).SelectMany(_ => texts).ToList();
            int scalingRuns = o.Quick ? 1 : 3;
            foreach (int c in o.Concurrency)
            {
                var times = new List<double>();
                for (int rep = 0; rep < scalingRuns; rep++)
                {
                    var swb = Stopwatch.StartNew();
                    var results = analyzer.AnalyzeBatchAsync(batch, c).GetAwaiter().GetResult();
                    swb.Stop();
                    if (results.Count != batch.Count) throw new InvalidOperationException("batch result count mismatch");
                    times.Add(swb.Elapsed.TotalMilliseconds);
                }
                r.BatchAsync.Add(Point(c, batch.Count, times, r.BatchAsync));
                Console.Error.WriteLine($"[{name}] batch c={c}: {r.BatchAsync[r.BatchAsync.Count - 1].SentencesPerSecond:F0} sent/s (best of {scalingRuns})");
            }

            // ---- dedicated threads calling Analyze (shared analyzer) ------------------------
            foreach (int t in o.Concurrency)
            {
                var times = new List<double>();
                for (int rep = 0; rep < scalingRuns; rep++) times.Add(RunThreads(analyzer, batch, t));
                r.Threads.Add(Point(t, batch.Count, times, r.Threads));
                Console.Error.WriteLine($"[{name}] threads={t}: {r.Threads[r.Threads.Count - 1].SentencesPerSecond:F0} sent/s (best of {scalingRuns})");
            }

            r.MemoryAfterRun = Mem.Snapshot();
            analyzer.Dispose();
            analyzer = null!;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            r.MemoryAfterDispose = Mem.Snapshot();

            // ---- raw ABI JSON through the backend (no parsing): managed-layer overhead -----
            if (keepBytes != null)
            {
                using (var engine = backend.CreateEngine(keepBytes, 0))
                {
                    keepBytes = null;
                    for (int w = 0; w < o.Warmup; w++)
                        foreach (string t in texts) engine.AnalyzeJson(t);
                    var rl = new double[calls];
                    var rc = new double[calls];
                    long a0 = GC.GetAllocatedBytesForCurrentThread();
                    g0 = GC.CollectionCount(0); g1 = GC.CollectionCount(1); g2 = GC.CollectionCount(2);
                    k = 0;
                    for (int it = 0; it < o.Iterations; it++)
                    {
                        for (int i = 0; i < texts.Length; i++, k++)
                        {
                            double c0 = ThreadCpu.NowUs();
                            long t0 = Stopwatch.GetTimestamp();
                            try { engine.AnalyzeJson(texts[i]); } catch (MecariException) { }
                            long t1 = Stopwatch.GetTimestamp();
                            rc[k] = ThreadCpu.NowUs() - c0;
                            rl[k] = (t1 - t0) * 1e6 / Stopwatch.Frequency;
                        }
                    }
                    long a1 = GC.GetAllocatedBytesForCurrentThread();
                    r.RawJsonLatencyUs = Stats.Of(rl);
                    r.RawJsonCpuUs = ThreadCpu.Available ? Stats.Of(rc) : null;
                    r.AllocRawJson = new AllocInfo
                    {
                        BytesPerCall = (a1 - a0) / (double)calls,
                        BytesPerInputChar = (a1 - a0) / (double)(inputChars * o.Iterations),
                        Gen0Collections = GC.CollectionCount(0) - g0,
                        Gen1Collections = GC.CollectionCount(1) - g1,
                        Gen2Collections = GC.CollectionCount(2) - g2,
                    };
                    Console.Error.WriteLine($"[{name}] raw AnalyzeJson p50 {r.RawJsonLatencyUs.P50:F0} us, {r.AllocRawJson.BytesPerCall:F0} B/call");
                }
            }
            return r;
        }

        /// <summary>N dedicated threads share one analyzer; work is split by an atomic counter. Returns wall ms.</summary>
        private static double RunThreads(MecariAnalyzer analyzer, List<string> batch, int t)
        {
            int total = batch.Count;
            int next = -1;
            var threads = new Thread[t];
            using (var start = new ManualResetEventSlim(false))
            {
                for (int i = 0; i < t; i++)
                {
                    threads[i] = new Thread(() =>
                    {
                        Qos.PreferPerformanceCores();
                        start.Wait();
                        int j;
                        while ((j = Interlocked.Increment(ref next)) < total) analyzer.Analyze(batch[j]);
                    }) { IsBackground = true };
                    threads[i].Start();
                }
                var swt = Stopwatch.StartNew();
                start.Set();
                foreach (var th in threads) th.Join();
                swt.Stop();
                return swt.Elapsed.TotalMilliseconds;
            }
        }

        /// <summary>Best-of-N (fastest run) as the headline; the median run is kept for reference.</summary>
        private static ScalingPoint Point(int workers, int calls, List<double> wallMs, List<ScalingPoint> previous)
        {
            var sorted = wallMs.OrderBy(x => x).ToList();
            double best = sorted[0];
            double median = sorted[sorted.Count / 2];
            double sps = calls / (best / 1000.0);
            double baseSps = previous.Count > 0 && previous[0].Workers == 1 ? previous[0].SentencesPerSecond : (workers == 1 ? sps : double.NaN);
            double speedup = sps / baseSps;
            return new ScalingPoint
            {
                Workers = workers,
                Calls = calls,
                Runs = wallMs.Count,
                WallMs = best,
                MedianWallMs = median,
                SentencesPerSecond = sps,
                MedianSentencesPerSecond = calls / (median / 1000.0),
                Speedup = speedup,
                Efficiency = speedup / workers,
            };
        }
    }
}
