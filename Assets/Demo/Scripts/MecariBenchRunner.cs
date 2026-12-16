#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UMecari;
using UMecari.Unity;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UMecari.Demo
{
    /// <summary>
    /// Latency benchmark of a Unity player (or the Editor in batchmode) with the REAL backend.
    /// Started by <see cref="MecariSmokeRunner"/>; with the smoke options the smoke test runs first.
    ///
    /// <para><b>Triggers</b></para>
    /// <list type="bullet">
    /// <item>Command line (desktop players, Editor batchmode; Android via the <c>unity</c> intent extra,
    ///   <c>adb shell am start ... -e unity "'-umecariBench ... '"</c>):
    ///   <c>-umecariBench &lt;corpus.tsv&gt; [-umecariModel &lt;model.bin.xz&gt;] [-umecariBenchIterations N (5)]
    ///   [-umecariBenchWarmup W (1)] [-umecariBenchOut &lt;result.json&gt;]</c>.
    ///   May be combined with <c>-umecariSmoke</c>.</item>
    /// <item>Environment (iOS Simulator: <c>SIMCTL_CHILD_UMECARI_BENCH_CORPUS=...</c>):
    ///   <c>UMECARI_BENCH_CORPUS</c>, <c>UMECARI_BENCH_MODEL</c> (falls back to <c>UMECARI_SMOKE_MODEL</c>),
    ///   <c>UMECARI_BENCH_ITERATIONS</c>, <c>UMECARI_BENCH_WARMUP</c>, <c>UMECARI_BENCH_OUT</c>.</item>
    /// <item>Trigger file (Android / iOS players, e.g. physical devices): the first of
    ///   <c>Application.persistentDataPath/umecari-bench.txt</c> (push it with adb / Xcode) and
    ///   <c>StreamingAssets/uMecari/bench/bench.txt</c> (written by BuildScript for Android / iOS builds
    ///   made with <c>-umecariBench</c>). Lines <c>key=value</c>: <c>corpus</c>, <c>model</c>,
    ///   <c>iterations</c>, <c>warmup</c>, <c>out</c>; <c>#</c> starts a comment. The run quits the app.</item>
    /// <item>WebGL: URL query <c>?umecariBench=1[&amp;iterations=N][&amp;warmup=W][&amp;corpus=&lt;StreamingAssets path&gt;]
    ///   [&amp;model=&lt;StreamingAssets path&gt;]</c>; runs after the smoke test.</item>
    /// </list>
    /// <para>
    /// Paths: an absolute path that exists is read from disk; anything else is a path relative to
    /// StreamingAssets (UnityWebRequest on Android / WebGL). Defaults when not given: corpus
    /// <see cref="DefaultCorpusPath"/>, model <see cref="MecariSmokeRunner.WebGLModelPath"/> (both in
    /// StreamingAssets). A relative output path is resolved against
    /// <c>Application.persistentDataPath</c>; on Android / iOS the default output is
    /// <c>Application.persistentDataPath/umecari-bench.json</c>.
    /// </para>
    /// <para><b>Measurement</b>: model bytes are read (<c>file_read_ms</c>), the engine is built with the
    /// synchronous <see cref="MecariAnalyzer.CreateFromBytes(byte[], MecariSettings?, string?)"/>
    /// (<c>init_ms</c>), the first non-empty sentence is analyzed once (<c>first_call_ms</c>), then W
    /// warm-up passes and N measured passes over every corpus sentence with the synchronous
    /// <see cref="MecariAnalyzer.Analyze"/> on the main thread (wall clock per call, Stopwatch). The
    /// player yields one frame between passes (outside the timings). Percentiles are nearest rank, as in
    /// benchmarks/UMecari.Benchmarks. The run fails when the backend is not real inference.</para>
    ///
    /// <para><b>Result JSON</b>: the common runner schema of benchmarks/README.md
    /// (<c>umecari-runner/1</c>; one object = one runner x one model), written to the output file and
    /// logged as one line <c>UMECARI_BENCH_JSON &lt;json&gt;</c> without a stack trace:</para>
    /// <code>
    /// { "schema": "umecari-runner/1", "runner": "unity-mono-macos-arm64", "label": "...",
    ///   "output_scope": "mecari-analysis (parsed MecariAnalysisResult with tokens/accent phrases)",
    ///   "model": "prons_pitch", "threads": 1, "corpus_sentences": 391, "iterations": 5, "warmup_passes": 1,
    ///   "measured_calls": 1955, "file_read_ms": 2.1, "init_ms": 330.5, "first_call_ms": 3.2,
    ///   "latency_us": { "p50", "p95", "p99", "mean", "min", "max" }, "throughput_sentences_per_s": 0,
    ///   "errors": 0, "runtime": "Unity 6000.0.87f1 Mono", "platform": "macos-arm64" (as in runner),
    ///   "unity_platform": "OSXPlayer" (Application.platform),
    ///   "unity_version": "6000.0.87f1", "scripting_backend": "Mono"|"IL2CPP", "mecari_backend": "native"|"webgl",
    ///   "is_real_inference": true, "native_build_info": "{...}", "date_utc": "...",
    ///   "device": "Apple M4 Max (Mac16,6), 16 logical CPUs, 65536 MB, Mac OS X 26.2.0",
    ///   "device_info": { "os", "device_model", "processor_type", "processor_count", "system_memory_mb", "arch" },
    ///   "ok": true, "error": null, "corpus": "test_sentences.tsv", "model_file_bytes": 0,
    ///   "development_build": false, "batch_mode": true, "notes": "..." }
    /// </code>
    /// <para>"runner" = <c>unity-&lt;mono|il2cpp&gt;-&lt;platform&gt;</c>, platform e.g. macos-arm64,
    /// windows-x64, linux-x64, android-arm64, ios-arm64, ios-sim-arm64, webgl (always il2cpp), or
    /// editor-&lt;os&gt;-&lt;arch&gt; in the Editor. "ok"/"error"/"corpus"/"model_file_bytes"/
    /// "development_build"/"batch_mode" are extra keys of this runner.</para>
    /// </summary>
    public static class MecariBenchRunner
    {
        public const string DefaultCorpusPath = "uMecari/bench/test_sentences.tsv";
        public const string StreamingTriggerPath = "uMecari/bench/bench.txt";
        public const string PersistentTriggerFile = "umecari-bench.txt";
        public const string DefaultOutFile = "umecari-bench.json";
        public const string Marker = "UMECARI_BENCH_JSON ";
        public const string Schema = "umecari-runner/1";
        public const string OutputScope = "mecari-analysis (parsed MecariAnalysisResult with tokens/accent phrases)";

        public sealed class Options
        {
            public string? CorpusPath;
            public string? ModelPath;
            public int Iterations = 5;
            public int Warmup = 1;
            public string? OutFile;
        }

        // ---- option parsing ------------------------------------------------------------------

        /// <summary>Command-line form; null when <c>-umecariBench</c> is absent.</summary>
        public static Options? ParseCommandLine(string[] args)
        {
            int bench = Array.IndexOf(args, "-umecariBench");
            if (bench < 0) return null;
            var o = new Options();
            if (bench + 1 < args.Length && !args[bench + 1].StartsWith("-", StringComparison.Ordinal))
                o.CorpusPath = args[bench + 1];
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "-umecariModel": o.ModelPath = args[i + 1]; break;
                    case "-umecariBenchIterations": o.Iterations = ParseCount(args[i + 1], "-umecariBenchIterations", 1); break;
                    case "-umecariBenchWarmup": o.Warmup = ParseCount(args[i + 1], "-umecariBenchWarmup", 0); break;
                    case "-umecariBenchOut": o.OutFile = ResolveOut(args[i + 1]); break;
                }
            }
            return o;
        }

        /// <summary>Environment form (iOS Simulator); null when UMECARI_BENCH_CORPUS is unset.</summary>
        public static Options? ParseEnvironment()
        {
            string? corpus = Environment.GetEnvironmentVariable("UMECARI_BENCH_CORPUS");
            if (string.IsNullOrEmpty(corpus)) return null;
            var o = new Options { CorpusPath = corpus };
            string? model = Environment.GetEnvironmentVariable("UMECARI_BENCH_MODEL");
            if (string.IsNullOrEmpty(model)) model = Environment.GetEnvironmentVariable("UMECARI_SMOKE_MODEL");
            if (!string.IsNullOrEmpty(model)) o.ModelPath = model;
            string? n = Environment.GetEnvironmentVariable("UMECARI_BENCH_ITERATIONS");
            if (!string.IsNullOrEmpty(n)) o.Iterations = ParseCount(n!, "UMECARI_BENCH_ITERATIONS", 1);
            string? w = Environment.GetEnvironmentVariable("UMECARI_BENCH_WARMUP");
            if (!string.IsNullOrEmpty(w)) o.Warmup = ParseCount(w!, "UMECARI_BENCH_WARMUP", 0);
            string? outFile = Environment.GetEnvironmentVariable("UMECARI_BENCH_OUT");
            if (!string.IsNullOrEmpty(outFile)) o.OutFile = ResolveOut(outFile!);
            ApplyMobileDefaults(o);
            return o;
        }

        /// <summary>Trigger-file form (key=value lines); see the class remarks.</summary>
        public static Options ParseTriggerFile(string content)
        {
            var o = new Options();
            foreach (string raw in content.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                if (value.Length == 0) continue;
                switch (key)
                {
                    case "corpus": o.CorpusPath = value; break;
                    case "model": o.ModelPath = value; break;
                    case "iterations": o.Iterations = ParseCount(value, "iterations", 1); break;
                    case "warmup": o.Warmup = ParseCount(value, "warmup", 0); break;
                    case "out": o.OutFile = ResolveOut(value); break;
                }
            }
            ApplyMobileDefaults(o);
            return o;
        }

        /// <summary>WebGL form: <c>?umecariBench=1&amp;iterations=N&amp;warmup=W&amp;corpus=..&amp;model=..</c>; null without umecariBench.</summary>
        public static Options? ParseQuery(string url)
        {
            int q = url.IndexOf('?');
            if (q < 0) return null;
            string query = url.Substring(q + 1);
            int hash = query.IndexOf('#');
            if (hash >= 0) query = query.Substring(0, hash);
            Options? o = null;
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (string part in query.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                string key = Uri.UnescapeDataString(eq < 0 ? part : part.Substring(0, eq));
                string value = eq < 0 ? "" : Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
                pairs.Add(new KeyValuePair<string, string>(key, value));
                if (key == "umecariBench" && value != "0" && value != "false") o = new Options();
            }
            if (o == null) return null;
            foreach (var kv in pairs)
            {
                if (kv.Value.Length == 0) continue;
                switch (kv.Key)
                {
                    case "iterations": o.Iterations = ParseCount(kv.Value, "iterations", 1); break;
                    case "warmup": o.Warmup = ParseCount(kv.Value, "warmup", 0); break;
                    case "corpus": o.CorpusPath = kv.Value; break;
                    case "model": o.ModelPath = kv.Value; break;
                }
            }
            return o;
        }

        /// <summary>
        /// Android / iOS players: looks for a trigger file (persistent data first, then StreamingAssets).
        /// Returns null when there is none. Never throws.
        /// </summary>
        public static async Task<Options?> FindMobileTriggerAsync()
        {
            try
            {
                string persistent = Path.Combine(Application.persistentDataPath, PersistentTriggerFile);
                if (File.Exists(persistent))
                {
                    Debug.Log("[uMecari bench] trigger file " + persistent);
                    return ParseTriggerFile(File.ReadAllText(persistent, Encoding.UTF8));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[uMecari bench] cannot read the trigger file in persistentDataPath: " + e.Message);
            }

            try
            {
                byte[] bytes = await MecariStreamingAssets.LoadBytesAsync(StreamingTriggerPath);
                Debug.Log("[uMecari bench] trigger file StreamingAssets/" + StreamingTriggerPath);
                return ParseTriggerFile(Encoding.UTF8.GetString(bytes));
            }
            catch (Exception)
            {
                return null; // no trigger in StreamingAssets: normal demo start
            }
        }

        private static void ApplyMobileDefaults(Options o)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            o.OutFile ??= Path.Combine(Application.persistentDataPath, DefaultOutFile);
#endif
        }

        private static int ParseCount(string s, string name, int min)
        {
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) || v < min)
                throw new ArgumentException($"{name}: expected an integer >= {min}, got \"{s}\"");
            return v;
        }

        private static string ResolveOut(string path) =>
            Path.IsPathRooted(path) ? path : Path.Combine(Application.persistentDataPath, path);

        // ---- run -----------------------------------------------------------------------------

        private sealed class Sentence
        {
            public Sentence(string id, string category, string text) { Id = id; Category = category; Text = text; }
            public string Id { get; }
            public string Category { get; }
            public string Text { get; }
        }

        private sealed class ModelResult
        {
            public string Model = "";
            public long ModelFileBytes;
            public double FileReadMs, InitMs, FirstCallMs, TotalMs;
            public int MeasuredCalls, Errors;
            public double[] Latencies = Array.Empty<double>(); // microseconds
        }

        /// <summary>Runs the benchmark, writes / logs the JSON report. Returns true on success.</summary>
        public static async Task<bool> RunAsync(Options o)
        {
            bool ok = false;
            string? error = null;
            MecariAnalyzer? analyzer = null;
            ModelResult? r = null;
            string corpusPath = string.IsNullOrEmpty(o.CorpusPath) ? DefaultCorpusPath : o.CorpusPath!;
            string modelPath = string.IsNullOrEmpty(o.ModelPath) ? MecariSmokeRunner.WebGLModelPath : o.ModelPath!;
            int corpusCount = 0;
            try
            {
                var corpus = LoadTsv(await ReadBytesAsync(corpusPath));
                corpusCount = corpus.Count;
                if (corpus.Count == 0) throw new FormatException("the corpus has no sentences: " + corpusPath);

                r = new ModelResult();
                var sw = Stopwatch.StartNew();
                byte[] modelBytes = await ReadBytesAsync(modelPath);
                r.FileReadMs = sw.Elapsed.TotalMilliseconds;
                r.ModelFileBytes = modelBytes.LongLength;
                r.Model = ModelName(modelPath);

                sw.Restart();
                analyzer = MecariAnalyzer.CreateFromBytes(modelBytes, null, MecariModelCatalog.TryGetByFileName(modelPath, out var spec) ? spec.Name : null);
                r.InitMs = sw.Elapsed.TotalMilliseconds;
                if (!analyzer.Backend.IsRealInference)
                    throw new InvalidOperationException($"backend \"{analyzer.Backend.Name}\" is not real inference; refusing to benchmark it");

                string first = corpus[0].Text;
                foreach (var s in corpus) if (s.Text.Length > 0) { first = s.Text; break; }
                sw.Restart();
                analyzer.Analyze(first);
                r.FirstCallMs = sw.Elapsed.TotalMilliseconds;

                for (int w = 0; w < o.Warmup; w++)
                {
                    await Task.Yield();
                    foreach (var s in corpus)
                    {
                        try { analyzer.Analyze(s.Text); } catch (MecariAnalysisException) { }
                    }
                }

                var lat = new double[o.Iterations * corpus.Count];
                int k = 0;
                long totalTicks = 0;
                for (int it = 0; it < o.Iterations; it++)
                {
                    await Task.Yield();
                    long pass0 = Stopwatch.GetTimestamp();
                    foreach (var s in corpus)
                    {
                        long t0 = Stopwatch.GetTimestamp();
                        try { analyzer.Analyze(s.Text); }
                        catch (MecariAnalysisException) { r.Errors++; }
                        long t1 = Stopwatch.GetTimestamp();
                        lat[k++] = (t1 - t0) * 1e6 / Stopwatch.Frequency; // microseconds
                    }
                    totalTicks += Stopwatch.GetTimestamp() - pass0;
                }
                r.Latencies = lat;
                r.MeasuredCalls = lat.Length;
                r.TotalMs = totalTicks * 1000.0 / Stopwatch.Frequency;
                ok = r.Errors == 0;
                if (!ok) error = $"{r.Errors} analysis error(s)";
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                error = e.GetType().Name + ": " + e.Message;
            }

            string json = BuildReport(ok, error, o, corpusPath, corpusCount, analyzer, r);
            analyzer?.Dispose();

            try
            {
                if (!string.IsNullOrEmpty(o.OutFile))
                {
                    string? dir = Path.GetDirectoryName(Path.GetFullPath(o.OutFile!));
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(o.OutFile!, json, new UTF8Encoding(false));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ok = false;
            }
            // One line, no stack trace: CI greps "UMECARI_BENCH_JSON " (browser console, logcat, player log).
            Debug.LogFormat(ok ? LogType.Log : LogType.Error, LogOption.NoStacktrace, null, "{0}{1}", Marker, json);
            return ok;
        }

        private static async Task<byte[]> ReadBytesAsync(string path)
        {
            if (Path.IsPathRooted(path) && File.Exists(path)) return File.ReadAllBytes(path);
            return await MecariStreamingAssets.LoadBytesAsync(path);
        }

        private static string ModelName(string path)
        {
            if (MecariModelCatalog.TryGetByFileName(path, out var spec)) return spec.Name;
            string file = Path.GetFileName(path);
            if (file.EndsWith(".xz", StringComparison.OrdinalIgnoreCase)) file = file.Substring(0, file.Length - 3);
            if (file.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) file = file.Substring(0, file.Length - 4);
            if (file.StartsWith("mecari_", StringComparison.Ordinal)) file = file.Substring("mecari_".Length);
            return file;
        }

        /// <summary>tests/golden/test_sentences.tsv: header "id\tcategory\ttext", '#' comments, escapes \\ \n \r \t \u{HEX}.</summary>
        private static List<Sentence> LoadTsv(byte[] data)
        {
            var list = new List<Sentence>();
            bool header = false;
            foreach (string raw in Encoding.UTF8.GetString(data).Split('\n'))
            {
                string line = raw.EndsWith("\r", StringComparison.Ordinal) ? raw.Substring(0, raw.Length - 1) : raw;
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cols = line.Split('\t');
                if (!header)
                {
                    if (cols.Length != 3 || cols[0] != "id") throw new FormatException("unexpected corpus header: " + line);
                    header = true;
                    continue;
                }
                if (cols.Length != 3) throw new FormatException("bad corpus line: " + line);
                list.Add(new Sentence(cols[0], cols[1], Unescape(cols[2])));
            }
            return list;
        }

        private static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char e = s[++i];
                switch (e)
                {
                    case '\\': sb.Append('\\'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int close = s.IndexOf('}', i);
                        if (i + 1 >= s.Length || s[i + 1] != '{' || close < 0) throw new FormatException("bad \\u escape in: " + s);
                        int cp = int.Parse(s.Substring(i + 2, close - i - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        sb.Append(char.ConvertFromUtf32(cp));
                        i = close;
                        break;
                    default: throw new FormatException("bad escape \\" + e);
                }
            }
            return sb.ToString();
        }

        // ---- report --------------------------------------------------------------------------

        /// <summary>"Mono" or "IL2CPP" (WebGL players are IL2CPP).</summary>
        public static string ScriptingBackendName
        {
            get
            {
#if ENABLE_IL2CPP || (UNITY_WEBGL && !UNITY_EDITOR)
                return "IL2CPP";
#else
                return "Mono";
#endif
            }
        }

        private static string ArchName()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return "wasm32"; // RuntimeInformation reports X86 there
#else
            var a = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
            switch (a)
            {
                case System.Runtime.InteropServices.Architecture.X64: return "x64";
                case System.Runtime.InteropServices.Architecture.X86: return "x86";
                case System.Runtime.InteropServices.Architecture.Arm64: return "arm64";
                case System.Runtime.InteropServices.Architecture.Arm: return "arm";
                default: return a.ToString().ToLowerInvariant();
            }
#endif
        }

        /// <summary>Player platform part of the runner name, e.g. macos-arm64, android-arm64, ios-sim-arm64, webgl.</summary>
        public static string PlatformName
        {
            get
            {
                string arch = ArchName();
                switch (Application.platform)
                {
                    case RuntimePlatform.OSXPlayer: return "macos-" + arch;
                    case RuntimePlatform.WindowsPlayer: return "windows-" + arch;
                    case RuntimePlatform.LinuxPlayer: return "linux-" + arch;
                    case RuntimePlatform.Android: return "android-" + arch;
                    case RuntimePlatform.IPhonePlayer:
                        // In the iOS Simulator SystemInfo.deviceModel is the host machine ("arm64" /
                        // "x86_64") instead of an "iPhone<N>,<M>" identifier.
                        string dm = SystemInfo.deviceModel ?? "";
                        bool sim = dm == "arm64" || dm == "x86_64" || dm.IndexOf("Simulator", StringComparison.OrdinalIgnoreCase) >= 0;
                        return (sim ? "ios-sim-" : "ios-") + arch;
                    case RuntimePlatform.WebGLPlayer: return "webgl";
                    case RuntimePlatform.OSXEditor: return "editor-macos-" + arch;
                    case RuntimePlatform.WindowsEditor: return "editor-windows-" + arch;
                    case RuntimePlatform.LinuxEditor: return "editor-linux-" + arch;
                    default: return Application.platform.ToString().ToLowerInvariant() + "-" + arch;
                }
            }
        }

        /// <summary>"unity-&lt;mono|il2cpp&gt;-&lt;platform&gt;", e.g. unity-il2cpp-android-arm64.</summary>
        public static string RunnerName => "unity-" + ScriptingBackendName.ToLowerInvariant() + "-" + PlatformName;

        private static string BuildReport(bool ok, string? error, Options o, string corpusPath, int corpusCount, MecariAnalyzer? analyzer, ModelResult? r)
        {
            string runtime = "Unity " + Application.unityVersion + " " + ScriptingBackendName;
            var w = new StringBuilder(2048);
            w.Append('{');
            P(w, "schema"); S(w, Schema);
            w.Append(','); P(w, "runner"); S(w, RunnerName);
            w.Append(','); P(w, "label"); S(w, "uMecari Unity player (" + runtime + ", " + PlatformName + "), synchronous MecariAnalyzer.Analyze on the main thread");
            w.Append(','); P(w, "output_scope"); S(w, OutputScope);
            w.Append(','); P(w, "model"); S(w, r?.Model ?? ModelName(string.IsNullOrEmpty(o.ModelPath) ? MecariSmokeRunner.WebGLModelPath : o.ModelPath!));
            w.Append(','); P(w, "threads"); Int(w, 1);
            w.Append(','); P(w, "corpus_sentences"); Int(w, corpusCount);
            w.Append(','); P(w, "iterations"); Int(w, o.Iterations);
            w.Append(','); P(w, "warmup_passes"); Int(w, o.Warmup);
            w.Append(','); P(w, "measured_calls"); Int(w, r?.MeasuredCalls ?? 0);
            if (r != null)
            {
                w.Append(','); P(w, "file_read_ms"); Num(w, r.FileReadMs);
                w.Append(','); P(w, "init_ms"); Num(w, r.InitMs);
                w.Append(','); P(w, "first_call_ms"); Num(w, r.FirstCallMs);
                var v = (double[])r.Latencies.Clone();
                Array.Sort(v);
                double sum = 0;
                foreach (double x in v) sum += x;
                w.Append(','); P(w, "latency_us"); w.Append('{');
                P(w, "p50"); Num(w, Percentile(v, 50));
                w.Append(','); P(w, "p95"); Num(w, Percentile(v, 95));
                w.Append(','); P(w, "p99"); Num(w, Percentile(v, 99));
                w.Append(','); P(w, "mean"); Num(w, v.Length == 0 ? 0 : sum / v.Length);
                w.Append(','); P(w, "min"); Num(w, v.Length == 0 ? 0 : v[0]);
                w.Append(','); P(w, "max"); Num(w, v.Length == 0 ? 0 : v[v.Length - 1]);
                w.Append('}');
                w.Append(','); P(w, "throughput_sentences_per_s"); Num(w, r.TotalMs > 0 ? r.MeasuredCalls * 1000.0 / r.TotalMs : 0);
                w.Append(','); P(w, "errors"); Int(w, r.Errors);
            }
            else
            {
                w.Append(','); P(w, "errors"); Int(w, 0);
            }
            w.Append(','); P(w, "runtime"); S(w, runtime);
            w.Append(','); P(w, "platform"); S(w, PlatformName);
            w.Append(','); P(w, "unity_platform"); S(w, Application.platform.ToString());
            w.Append(','); P(w, "unity_version"); S(w, Application.unityVersion);
            w.Append(','); P(w, "scripting_backend"); S(w, ScriptingBackendName);
            w.Append(','); P(w, "mecari_backend"); S(w, analyzer?.Backend.Name);
            w.Append(','); P(w, "is_real_inference"); Bool(w, analyzer != null && analyzer.Backend.IsRealInference);
            string? buildInfo = null;
            if (analyzer != null)
            {
                try { buildInfo = analyzer.Backend.BuildInfoJson; } catch (Exception) { }
            }
            w.Append(','); P(w, "native_build_info"); S(w, buildInfo);
            w.Append(','); P(w, "date_utc"); S(w, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            w.Append(','); P(w, "device"); S(w, string.Format(CultureInfo.InvariantCulture, "{0} ({1}), {2} logical CPUs, {3} MB, {4}",
                SystemInfo.processorType, SystemInfo.deviceModel, SystemInfo.processorCount, SystemInfo.systemMemorySize, SystemInfo.operatingSystem));
            w.Append(','); P(w, "device_info"); w.Append('{');
            P(w, "os"); S(w, SystemInfo.operatingSystem);
            w.Append(','); P(w, "device_model"); S(w, SystemInfo.deviceModel);
            w.Append(','); P(w, "processor_type"); S(w, SystemInfo.processorType);
            w.Append(','); P(w, "processor_count"); Int(w, SystemInfo.processorCount);
            w.Append(','); P(w, "system_memory_mb"); Int(w, SystemInfo.systemMemorySize);
            w.Append(','); P(w, "arch"); S(w, ArchName());
            w.Append('}');
            // Extra keys of this runner.
            w.Append(','); P(w, "ok"); Bool(w, ok);
            w.Append(','); P(w, "error"); S(w, error);
            w.Append(','); P(w, "corpus"); S(w, Path.GetFileName(corpusPath));
            w.Append(','); P(w, "model_file_bytes"); w.Append((r?.ModelFileBytes ?? 0).ToString(CultureInfo.InvariantCulture));
            w.Append(','); P(w, "development_build"); Bool(w, Debug.isDebugBuild);
            w.Append(','); P(w, "batch_mode"); Bool(w, Application.isBatchMode);
            string notes = "wall clock (Stopwatch) per Analyze call incl. JSON parse; one frame yielded between passes, outside the timings";
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browsers coarsen performance.now() (e.g. 100 us steps without cross-origin isolation).
            notes += "; WebGL: browser timer resolution limits per-call values (often 0.1 ms steps)";
#endif
            w.Append(','); P(w, "notes"); S(w, notes);
            w.Append('}');
            return w.ToString();
        }

        /// <summary>Nearest rank on a sorted array (same as benchmarks/UMecari.Benchmarks).</summary>
        private static double Percentile(double[] sorted, double q) =>
            sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length, Math.Max(1, (int)Math.Ceiling(q / 100.0 * sorted.Length))) - 1];

        private static void P(StringBuilder w, string name) { MecariSmokeRunner.JsonString(w, name); w.Append(':'); }
        private static void S(StringBuilder w, string? s) => MecariSmokeRunner.JsonString(w, s);
        private static void Bool(StringBuilder w, bool b) => w.Append(b ? "true" : "false");
        private static void Int(StringBuilder w, int i) => w.Append(i.ToString(CultureInfo.InvariantCulture));
        private static void Num(StringBuilder w, double d) => w.Append(d.ToString("0.####", CultureInfo.InvariantCulture));
    }
}
