// Benchmark runner for mecari-csharp (pure C#/.NET port of Google Mecari).
//
// Usage:
//   MecariCSharpBench --corpus <file.lp> --model <mecari_*.bin[.xz]> --out <result.json>
//                     [--iterations N (default 5)] [--warmup N (default 1)]
//                     [--commit <sha>] [--model-name <name>] [--show <text>]...
//
// Measured API: Mecari.MecariAnalyzer.Analyze(string), which mirrors the C++
// mecari_analyze ProcessLine: NormalizeAndRewrite -> Analyze -> PredictAccents
// (pitch models only; no-op otherwise) -> PopulateAnalyzerResult, returning an
// AnnotatedSentence (tokens with surface, pron parts, reading parts, accents).

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Mecari;

namespace MecariCSharpBench;

internal static class Program
{
    private sealed record Sentence(string Id, string Category, string Text);

    private sealed class Options
    {
        public string Corpus = "";
        public string Model = "";
        public string Out = "";
        public int Iterations = 5;
        public int Warmup = 1;
        public string Commit = "unknown";
        public string? ModelName;
        public List<string> Show = new();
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
        // Invariant formatting for all numbers written to the console/JSON notes.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Options opt;
        try
        {
            opt = ParseArgs(args);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine("error: " + e.Message);
            Console.Error.WriteLine(
                "usage: MecariCSharpBench --corpus <file.lp> --model <path> --out <result.json> " +
                "[--iterations N] [--warmup N] [--commit SHA] [--model-name NAME] [--show TEXT]...");
            return 2;
        }

        List<Sentence> corpus = ReadLengthPrefixedCorpus(opt.Corpus);
        string modelName = opt.ModelName ?? DeriveModelName(opt.Model);

        using var proc = Process.GetCurrentProcess();
        long rssBeforeInit = RssKb(proc);

        // ---- init: file read + xz decompression + model construction ----
        long tInit0 = Stopwatch.GetTimestamp();
        byte[] fileBytes = File.ReadAllBytes(opt.Model);
        long tRead = Stopwatch.GetTimestamp();
        bool isXz = fileBytes.AsSpan().StartsWith(new byte[] { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 });
        byte[] modelBytes = isXz ? Xz.XzDecompress(fileBytes) : fileBytes;
        long tDecomp = Stopwatch.GetTimestamp();
        // LoadFromBytes skips decompression because the bytes are no longer xz.
        MecariAnalyzer analyzer = MecariAnalyzer.LoadFromBytes(modelBytes);
        long tInit1 = Stopwatch.GetTimestamp();
        long compressedSize = fileBytes.LongLength;
        long decompressedSize = modelBytes.LongLength;
        fileBytes = null!;
        modelBytes = null!; // the analyzer keeps its own reference to the buffer

        double fileReadMs = Ms(tInit0, tRead);
        double decompressMs = Ms(tRead, tDecomp);
        double buildMs = Ms(tDecomp, tInit1);
        double initMs = Ms(tInit0, tInit1);
        long rssAfterInit = RssKb(proc);

        Console.Error.WriteLine(
            $"[mecari-csharp] model={modelName} pitch={analyzer.HasPitchAccent} pron_type={analyzer.PronType} " +
            $"init_ms={initMs:F1} (read {fileReadMs:F1} + xz {decompressMs:F1} + build {buildMs:F1}) " +
            $"sentences={corpus.Count}");

        foreach (string text in opt.Show)
        {
            PrintAnalysis(analyzer, text);
        }

        // ---- warm-up (excluded) ----
        for (int w = 0; w < opt.Warmup; w++)
        {
            foreach (Sentence s in corpus)
            {
                try { analyzer.Analyze(s.Text); } catch { /* counted in the measured run */ }
            }
        }

        // ---- measured run: single thread, one timing per call ----
        int n = corpus.Count;
        var latTicks = new long[checked(n * opt.Iterations)];
        int errors = 0;
        var errorSamples = new List<string>();
        long sink = 0;
        int k = 0;
        for (int it = 0; it < opt.Iterations; it++)
        {
            for (int i = 0; i < n; i++)
            {
                string text = corpus[i].Text;
                long t0 = Stopwatch.GetTimestamp();
                try
                {
                    AnnotatedSentence result = analyzer.Analyze(text);
                    long t1 = Stopwatch.GetTimestamp();
                    latTicks[k++] = t1 - t0;
                    sink += result.Tokens.Count;
                }
                catch (Exception e)
                {
                    long t1 = Stopwatch.GetTimestamp();
                    latTicks[k++] = t1 - t0;
                    errors++;
                    if (errorSamples.Count < 3)
                    {
                        errorSamples.Add($"{corpus[i].Id}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
        }
        long rssAfterRun = RssKb(proc);

        // ---- stats ----
        double tickToUs = 1_000_000.0 / Stopwatch.Frequency;
        var latUs = new double[latTicks.Length];
        double totalUs = 0;
        for (int i = 0; i < latTicks.Length; i++)
        {
            latUs[i] = latTicks[i] * tickToUs;
            totalUs += latUs[i];
        }
        Array.Sort(latUs);
        int m = latUs.Length;
        double totalSec = totalUs / 1e6;
        double throughput = totalSec > 0 ? m / totalSec : 0;

        string dotnetVer = Environment.Version.ToString();
        string scope = analyzer.HasPitchAccent
            ? "mecari-analysis (MecariAnalyzer.Analyze: NormalizeAndRewrite -> Analyze -> PredictAccents -> " +
              "AnnotatedSentence tokens with surface, pron parts, reading parts and context accent labels)"
            : "mecari-analysis (MecariAnalyzer.Analyze: NormalizeAndRewrite -> Analyze -> " +
              "AnnotatedSentence tokens with surface, pron parts and reading parts; model has no accent scorer)";

        var notes = new StringBuilder();
        notes.Append(
            $"init breakdown: file_read_ms={fileReadMs:F3}, xz_decompress_ms={decompressMs:F3} (managed SharpCompress), " +
            $"model_build_ms={buildMs:F3}; model file {compressedSize} B -> {decompressedSize} B. ");
        notes.Append(
            $"latency = wall time of one Analyze(string) call incl. UTF-16->UTF-8 conversion and result " +
            $"construction; total measured {totalSec:F3} s; tokens produced={sink}. ");
        notes.Append(
            $"Runtime: {(GCSettings.IsServerGC ? "server" : "workstation")} GC, tiered JIT/PGO defaults, " +
            $"{RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}; " +
            "ICU from the OS (macOS libicucore). Warm-up passes excluded from stats.");
        if (errorSamples.Count > 0)
        {
            notes.Append(" errors: ").Append(string.Join(" | ", errorSamples));
        }

        WriteJson(opt.Out, w =>
        {
            w.WriteString("runner", "mecari-csharp");
            w.WriteString("label", $"mecari-csharp {opt.Commit} (pure C#, .NET {dotnetVer})");
            w.WriteString("output_scope", scope);
            w.WriteString("model", modelName);
            w.WriteNumber("threads", 1);
            w.WriteNumber("corpus_sentences", n);
            w.WriteNumber("iterations", opt.Iterations);
            w.WriteNumber("warmup_passes", opt.Warmup);
            w.WriteNumber("measured_calls", m);
            w.WriteNumber("init_ms", R3(initMs));
            w.WriteStartObject("latency_us");
            w.WriteNumber("p50", R3(NearestRank(latUs, 50)));
            w.WriteNumber("p95", R3(NearestRank(latUs, 95)));
            w.WriteNumber("p99", R3(NearestRank(latUs, 99)));
            w.WriteNumber("mean", R3(m > 0 ? totalUs / m : 0));
            w.WriteNumber("min", R3(m > 0 ? latUs[0] : 0));
            w.WriteNumber("max", R3(m > 0 ? latUs[m - 1] : 0));
            w.WriteEndObject();
            w.WriteNumber("throughput_sentences_per_s", R3(throughput));
            w.WriteStartObject("rss_kb");
            w.WriteNumber("before_init", rssBeforeInit);
            w.WriteNumber("after_init", rssAfterInit);
            w.WriteNumber("after_run", rssAfterRun);
            w.WriteEndObject();
            w.WriteNumber("errors", errors);
            w.WriteString("runtime", RuntimeInformation.FrameworkDescription);
            w.WriteString("notes", notes.ToString());
        });

        Console.Error.WriteLine(
            $"[mecari-csharp] model={modelName} calls={m} p50={NearestRank(latUs, 50):F1}us " +
            $"mean={(m > 0 ? totalUs / m : 0):F1}us throughput={throughput:F1}/s errors={errors} -> {opt.Out}");
        GC.KeepAlive(analyzer);
        analyzer.Dispose();
        return 0;
    }

    // Nearest-rank percentile on a sorted array: rank = ceil(p/100 * n), 1-based.
    private static double NearestRank(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        int rank = (int)Math.Ceiling(p / 100.0 * sorted.Length);
        rank = Math.Clamp(rank, 1, sorted.Length);
        return sorted[rank - 1];
    }

    private static double Ms(long t0, long t1) => (t1 - t0) * 1000.0 / Stopwatch.Frequency;

    private static double R3(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    private static long RssKb(Process proc)
    {
        proc.Refresh();
        return proc.WorkingSet64 / 1024;
    }

    private static string DeriveModelName(string path)
    {
        string name = Path.GetFileName(path);
        foreach (string ext in new[] { ".bin.xz", ".bin" })
        {
            if (name.EndsWith(ext, StringComparison.Ordinal))
            {
                name = name[..^ext.Length];
                break;
            }
        }
        if (name.StartsWith("mecari_", StringComparison.Ordinal))
        {
            name = name["mecari_".Length..];
        }
        return name;
    }

    // Length-prefixed corpus: "<id>\t<category>\t<byte_len>\n" + byte_len bytes of UTF-8 + "\n".
    private static List<Sentence> ReadLengthPrefixedCorpus(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        var result = new List<Sentence>();
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        int pos = 0;
        while (pos < data.Length)
        {
            int nl = Array.IndexOf(data, (byte)'\n', pos);
            if (nl < 0)
            {
                throw new InvalidDataException($"corpus: truncated header at byte {pos}");
            }
            string header = utf8.GetString(data, pos, nl - pos);
            string[] parts = header.Split('\t');
            if (parts.Length != 3 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int len))
            {
                throw new InvalidDataException($"corpus: bad header '{header}' at byte {pos}");
            }
            int textStart = nl + 1;
            if (textStart + len + 1 > data.Length || data[textStart + len] != (byte)'\n')
            {
                throw new InvalidDataException($"corpus: record '{parts[0]}' is truncated or not newline-terminated");
            }
            result.Add(new Sentence(parts[0], parts[1], utf8.GetString(data, textStart, len)));
            pos = textStart + len + 1;
        }
        return result;
    }

    private static void PrintAnalysis(MecariAnalyzer analyzer, string text)
    {
        AnnotatedSentence s = analyzer.Analyze(text);
        var sb = new StringBuilder();
        sb.Append("[show] ").Append(text).Append('\n');
        var readingLine = new StringBuilder();
        foreach (Token t in s.Tokens)
        {
            var prons = string.Join("|", t.PronParts.Select(p => p.Pron));
            var accents = string.Join("|", t.PronParts.Select(p =>
                p.Accent == null ? "-" : $"{(p.Accent.BeginGroup ? "B" : "I")}{p.Accent.Type}"));
            var readings = t.ReadingParts.Count > 0 ? string.Join("|", t.ReadingParts.Select(p => p.Pron)) : prons;
            sb.Append("  ").Append(t.Surface).Append("\tpron=").Append(prons)
              .Append("\treading=").Append(readings).Append("\taccent=").Append(accents).Append('\n');
            readingLine.Append(readings.Replace("|", ""));
        }
        sb.Append("  => reading: ").Append(readingLine).Append('\n');
        Console.Error.Write(sb.ToString());
    }

    private static void WriteJson(string path, Action<Utf8JsonWriter> body)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions
               {
                   Indented = true,
                   Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
               }))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }
        fs.Write("\n"u8);
    }

    private static Options ParseArgs(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"missing value for {a}");
            switch (a)
            {
                case "--corpus": o.Corpus = Next(); break;
                case "--model": o.Model = Next(); break;
                case "--out": o.Out = Next(); break;
                case "--iterations": o.Iterations = PositiveInt(Next(), a, allowZero: false); break;
                case "--warmup": o.Warmup = PositiveInt(Next(), a, allowZero: true); break;
                case "--commit": o.Commit = Next(); break;
                case "--model-name": o.ModelName = Next(); break;
                case "--show": o.Show.Add(Next()); break;
                default: throw new ArgumentException($"unknown argument '{a}'");
            }
        }
        if (o.Corpus == "" || o.Model == "" || o.Out == "")
        {
            throw new ArgumentException("--corpus, --model and --out are required");
        }
        if (!File.Exists(o.Corpus)) throw new ArgumentException($"corpus not found: {o.Corpus}");
        if (!File.Exists(o.Model)) throw new ArgumentException($"model not found: {o.Model}");
        return o;
    }

    private static int PositiveInt(string s, string name, bool allowZero)
    {
        if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int v) || (!allowZero && v == 0))
        {
            throw new ArgumentException($"invalid value for {name}: '{s}'");
        }
        return v;
    }
}
