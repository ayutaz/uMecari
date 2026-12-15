// Benchmark runner for dot-net-g2p (Japanese G2P) as a comparison point in the uMecari
// benchmark suite. NOTE: this measures a *different task* than Mecari: dictionary-based
// G2P (MeCab-compatible lattice/Viterbi over naist-jdic + OpenJTalk NJD rules -> phonemes),
// not Mecari morphological analysis.
//
// Usage:
//   DotNetG2PBench --corpus <file.lp> --out <result.json> [--dict <dir>]
//                  [--iterations N (default 5)] [--warmup N (default 1)] [--source-rev <sha>]

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using DotNetG2P;
using DotNetG2P.MeCab;

internal static class Program
{
    private const string ApiUsed = "G2PEngine.ToPhonemes + MeCabTokenizer";

    private sealed class Options
    {
        public string? Corpus;
        public string? Out;
        public string? Dict;
        public int Iterations = 5;
        public int Warmup = 1;
        public string? SourceRev;
    }

    private readonly struct Sentence
    {
        public Sentence(string id, string category, string text)
        {
            Id = id;
            Category = category;
            Text = text;
        }

        public string Id { get; }
        public string Category { get; }
        public string Text { get; }
    }

    // macOS: QoS user-interactive for the measuring thread (prefer Apple Silicon P-cores), as in
    // every other runner of the suite. No-op elsewhere.
    [DllImport("/usr/lib/libSystem.dylib")]
    private static extern int pthread_set_qos_class_self_np(int qosClass, int relativePriority);

    private static void PreferPerformanceCores()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return;
        try { pthread_set_qos_class_self_np(0x21, 0); } catch (Exception) { }
    }

    private static int Main(string[] args)
    {
        PreferPerformanceCores();
        Options opt;
        try
        {
            opt = ParseArgs(args);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine("error: " + e.Message);
            Console.Error.WriteLine("usage: DotNetG2PBench --corpus <file.lp> --out <result.json> [--dict <dir>] [--iterations N] [--warmup N] [--source-rev <sha>]");
            return 2;
        }

        List<Sentence> corpus;
        try
        {
            corpus = ReadCorpus(opt.Corpus!);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: failed to read corpus '{opt.Corpus}': {e.Message}");
            return 2;
        }
        if (corpus.Count == 0)
        {
            Console.Error.WriteLine("error: corpus is empty");
            return 2;
        }

        string? dictPath = opt.Dict;
        if (string.IsNullOrEmpty(dictPath))
        {
            if (!NaistJdicLocator.TryResolve(out dictPath) || dictPath == null)
            {
                Console.Error.WriteLine("error: naist-jdic dictionary not found. Pass --dict <dir> or set DOTNETG2P_NAIST_JDIC_PATH / NAIST_JDIC_PATH.");
                return 2;
            }
        }
        dictPath = Path.GetFullPath(dictPath);
        foreach (var f in new[] { "sys.dic", "matrix.bin", "char.bin", "unk.dic" })
        {
            if (!File.Exists(Path.Combine(dictPath, f)))
            {
                Console.Error.WriteLine($"error: dictionary directory '{dictPath}' is missing {f}");
                return 2;
            }
        }

        var proc = Process.GetCurrentProcess();
        long rssBeforeInit = ReadRssKb(proc);

        // --- init: dictionary load + engine construction (measured once) ---
        MeCabTokenizer tokenizer;
        G2PEngine engine;
        var initSw = Stopwatch.StartNew();
        try
        {
            tokenizer = new MeCabTokenizer(dictPath);
            engine = new G2PEngine(tokenizer);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: failed to initialize dot-net-g2p with dictionary '{dictPath}': {e}");
            return 3;
        }
        initSw.Stop();
        double initMs = initSw.Elapsed.TotalMilliseconds;
        long rssAfterInit = ReadRssKb(proc);

        // First call on a fixed short string: materializes the tokenizer's Lazy<LatticeBuilder> /
        // Lazy<ViterbiDecoder> and JITs the pipeline. Reported in notes, NOT in init_ms.
        var firstSw = Stopwatch.StartNew();
        string firstOut;
        try
        {
            firstOut = engine.ToPhonemes("今日は良い天気です");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: first G2P call failed: {e}");
            return 3;
        }
        firstSw.Stop();
        double firstCallMs = firstSw.Elapsed.TotalMilliseconds;
        Console.Error.WriteLine($"[dot-net-g2p] init {initMs:F1} ms, first call {firstCallMs:F1} ms: 今日は良い天気です -> {firstOut}");

        long checksum = 0;

        // --- warm-up passes (excluded from measurement) ---
        int warmupErrors = 0;
        for (int w = 0; w < opt.Warmup; w++)
        {
            for (int i = 0; i < corpus.Count; i++)
            {
                try
                {
                    checksum += engine.ToPhonemes(corpus[i].Text).Length;
                }
                catch (Exception)
                {
                    warmupErrors++;
                }
            }
        }

        // --- measured iterations (single-threaded, every call timed) ---
        int n = corpus.Count;
        long total = (long)n * opt.Iterations;
        var samples = new long[total];
        int errors = 0;
        string? firstError = null;
        long k = 0;
        long runStart = Stopwatch.GetTimestamp();
        var iterMs = new double[opt.Iterations];
        for (int it = 0; it < opt.Iterations; it++)
        {
            long itStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++)
            {
                string text = corpus[i].Text;
                long t0 = Stopwatch.GetTimestamp();
                try
                {
                    string r = engine.ToPhonemes(text);
                    long t1 = Stopwatch.GetTimestamp();
                    samples[k++] = t1 - t0;
                    checksum += r.Length;
                }
                catch (Exception e)
                {
                    long t1 = Stopwatch.GetTimestamp();
                    samples[k++] = t1 - t0;
                    errors++;
                    firstError ??= $"{corpus[i].Id}: {e.GetType().Name}: {e.Message}";
                }
            }
            iterMs[it] = (Stopwatch.GetTimestamp() - itStart) * 1000.0 / Stopwatch.Frequency;
        }
        long runEnd = Stopwatch.GetTimestamp();
        Console.Error.WriteLine("[dot-net-g2p] per-iteration wall ms: " + string.Join(", ", Array.ConvertAll(iterMs, v => v.ToString("F1", CultureInfo.InvariantCulture))));

        long rssAfterRun = ReadRssKb(proc);

        double tickToUs = 1_000_000.0 / Stopwatch.Frequency;
        double runSeconds = (runEnd - runStart) / (double)Stopwatch.Frequency;
        Array.Sort(samples);
        double sumUs = 0;
        foreach (var s in samples) sumUs += s * tickToUs;

        double P(double pct) => NearestRank(samples, pct) * tickToUs;

        var latency = new (string, double)[]
        {
            ("p50", P(50)),
            ("p95", P(95)),
            ("p99", P(99)),
            ("mean", total > 0 ? sumUs / total : 0),
            ("min", total > 0 ? samples[0] * tickToUs : 0),
            ("max", total > 0 ? samples[total - 1] * tickToUs : 0),
        };
        double throughput = runSeconds > 0 ? total / runSeconds : 0;

        string version = GetLibraryVersion();
        int emptyCount = 0;
        foreach (var s in corpus) if (string.IsNullOrWhiteSpace(s.Text)) emptyCount++;

        var notes = new StringBuilder();
        notes.Append("dot-net-g2p referenced from source via ProjectReference (DotNetG2P.Core + DotNetG2P.MeCab), Release build");
        if (!string.IsNullOrEmpty(opt.SourceRev)) notes.Append(" @ ").Append(opt.SourceRev);
        notes.Append(". Pipeline per call: TextNormalizer -> pure-C# MeCab-compatible tokenizer (double-array trie + lattice/Viterbi over naist-jdic) -> OpenJTalk NJD rules (pronunciation, digits, accent phrase/type, vowel devoicing) -> space-separated phoneme string. ");
        notes.Append("Output is OpenJTalk-style phonemes, not Mecari tokens/POS; not comparable as an accuracy measure. ");
        notes.Append($"init_ms = MeCabTokenizer(dictPath) + G2PEngine construction only; the first call (lazy lattice/Viterbi construction + JIT) took {firstCallMs.ToString("F3", CultureInfo.InvariantCulture)} ms and is excluded. ");
        notes.Append("Throughput = measured calls / wall time of the measured loop. ");
        notes.Append("Per-iteration wall ms: ").Append(string.Join(", ", Array.ConvertAll(iterMs, v => v.ToString("F1", CultureInfo.InvariantCulture)))).Append(". ");
        notes.Append("Known upstream perf issue (dot-net-g2p " + version + "): LatticeBuilder reuses its endNodes buffer sized to the longest input seen so far and does not clear entries past the current text, and ViterbiDecoder.Decode iterates endNodes.Length (not textLength+2), so after one long input every later call re-relaxes the stale lattice; steady-state latencies here include that cost (a corpus without the long-* sentences runs ~3x faster per call). ");
        notes.Append($"{emptyCount} empty/whitespace-only sentence(s) are included (ToPhonemes returns \"\" without analysis). ");
        if (warmupErrors > 0) notes.Append($"warm-up errors: {warmupErrors}. ");
        if (firstError != null) notes.Append("first error: ").Append(firstError).Append(". ");
        notes.Append($"dict={dictPath}; checksum(output chars)={checksum}.");

        try
        {
            WriteJson(opt.Out!, version, Path.GetFileName(dictPath.TrimEnd(Path.DirectorySeparatorChar)), n, opt.Iterations, opt.Warmup, total,
                initMs, latency, throughput, rssBeforeInit, rssAfterInit, rssAfterRun, errors, notes.ToString());
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: failed to write '{opt.Out}': {e.Message}");
            return 4;
        }

        Console.Error.WriteLine($"[dot-net-g2p] {total} calls, p50 {latency[0].Item2:F1} us, {throughput:F1} sent/s, errors {errors} -> {opt.Out}");
        engine.Dispose();
        tokenizer.Dispose();
        return 0;
    }

    private static long NearestRank(long[] sorted, double pct)
    {
        if (sorted.Length == 0) return 0;
        long rank = (long)Math.Ceiling(pct / 100.0 * sorted.Length);
        if (rank < 1) rank = 1;
        if (rank > sorted.Length) rank = sorted.Length;
        return sorted[rank - 1];
    }

    private static long ReadRssKb(Process proc)
    {
        proc.Refresh();
        return proc.WorkingSet64 / 1024;
    }

    private static string GetLibraryVersion()
    {
        var asm = typeof(G2PEngine).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(info))
        {
            // Strip "+<commit>" build metadata for the label; the commit goes into notes via --source-rev.
            int plus = info!.IndexOf('+');
            return plus >= 0 ? info.Substring(0, plus) : info;
        }
        return asm.GetName().Version?.ToString() ?? "unknown";
    }

    private static Options ParseArgs(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next()
            {
                if (i + 1 >= args.Length) throw new ArgumentException($"missing value for {a}");
                return args[++i];
            }
            switch (a)
            {
                case "--corpus": o.Corpus = Next(); break;
                case "--out": o.Out = Next(); break;
                case "--dict": o.Dict = Next(); break;
                case "--iterations": o.Iterations = ParsePositive(a, Next(), allowZero: false); break;
                case "--warmup": o.Warmup = ParsePositive(a, Next(), allowZero: true); break;
                case "--source-rev": o.SourceRev = Next(); break;
                default: throw new ArgumentException($"unknown argument: {a}");
            }
        }
        if (string.IsNullOrEmpty(o.Corpus)) throw new ArgumentException("--corpus is required");
        if (string.IsNullOrEmpty(o.Out)) throw new ArgumentException("--out is required");
        return o;
    }

    private static int ParsePositive(string name, string v, bool allowZero)
    {
        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) || x < 0 || (!allowZero && x == 0))
            throw new ArgumentException($"invalid value for {name}: {v}");
        return x;
    }

    /// <summary>
    /// Reads the length-prefixed corpus: "&lt;id&gt;\t&lt;category&gt;\t&lt;byte_len&gt;\n" + byte_len bytes UTF-8 + "\n".
    /// </summary>
    private static List<Sentence> ReadCorpus(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        var list = new List<Sentence>();
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        int pos = 0;
        while (pos < data.Length)
        {
            int nl = Array.IndexOf(data, (byte)'\n', pos);
            if (nl < 0) throw new InvalidDataException($"truncated header at byte {pos}");
            string header = utf8.GetString(data, pos, nl - pos);
            string[] parts = header.Split('\t');
            if (parts.Length != 3 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int len))
                throw new InvalidDataException($"malformed header at byte {pos}: '{header}'");
            int start = nl + 1;
            if (start + len + 1 > data.Length || data[start + len] != (byte)'\n')
                throw new InvalidDataException($"record '{parts[0]}' body is truncated or not newline-terminated");
            list.Add(new Sentence(parts[0], parts[1], utf8.GetString(data, start, len)));
            pos = start + len + 1;
        }
        return list;
    }

    private static void WriteJson(string path, string version, string dictName, int n, int iterations, int warmup, long measured,
        double initMs, (string, double)[] latency, double throughput, long rssBefore, long rssAfterInit, long rssAfterRun,
        int errors, string notes)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var fs = File.Create(path);
        using var w = new Utf8JsonWriter(fs, new JsonWriterOptions
        {
            Indented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        w.WriteStartObject();
        w.WriteString("runner", "dot-net-g2p");
        w.WriteString("label", $"dot-net-g2p {version} (Japanese G2P, {ApiUsed})");
        w.WriteString("output_scope", "g2p-phonemes (different task: dictionary-based G2P, not Mecari analysis)");
        w.WriteString("model", $"naist-jdic ({dictName})");
        w.WriteNumber("threads", 1);
        w.WriteNumber("corpus_sentences", n);
        w.WriteNumber("iterations", iterations);
        w.WriteNumber("warmup_passes", warmup);
        w.WriteNumber("measured_calls", measured);
        w.WriteNumber("init_ms", Round3(initMs));
        w.WriteStartObject("latency_us");
        foreach (var (name, v) in latency) w.WriteNumber(name, Round3(v));
        w.WriteEndObject();
        w.WriteNumber("throughput_sentences_per_s", Round3(throughput));
        w.WriteStartObject("rss_kb");
        w.WriteNumber("before_init", rssBefore);
        w.WriteNumber("after_init", rssAfterInit);
        w.WriteNumber("after_run", rssAfterRun);
        w.WriteEndObject();
        w.WriteNumber("errors", errors);
        w.WriteString("runtime", RuntimeInformation.FrameworkDescription);
        w.WriteString("notes", notes);
        w.WriteEndObject();
        w.Flush();
        fs.WriteByte((byte)'\n');
    }

    private static double Round3(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}
