#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UMecari.Backend;

namespace UMecari.Benchmarks
{
    /// <summary>uMecari benchmark suite (plain .NET, real native library). See benchmarks/README.md.</summary>
    internal static class Program
    {
        internal static readonly string[] AllModels = { "readings", "readings_pitch", "prons", "prons_pitch" };

        private static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--memory-probe") return MemoryProbe.RunChild(args);
            Qos.PreferPerformanceCores();
            Options o;
            try { o = Options.Parse(args); }
            catch (Exception e)
            {
                Console.Error.WriteLine("error: " + e.Message);
                Options.PrintUsage();
                return 2;
            }

            if (o.Lib != null) Environment.SetEnvironmentVariable("UMECARI_NATIVE_LIB", Path.GetFullPath(o.Lib));
            var sentences = Corpus.Load(o.Corpus);
            Console.Error.WriteLine($"corpus: {sentences.Count} sentences from {o.Corpus}");

            var run = new BenchRun
            {
                DateUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                Machine = MachineInfo.Collect(),
                Options = new RunOptions
                {
                    Iterations = o.Iterations,
                    WarmupPasses = o.Warmup,
                    Quick = o.Quick,
                    Tag = o.Tag,
                    Concurrency = o.Concurrency,
                    Corpus = Path.GetFileName(o.Corpus),
                    CorpusSentences = sentences.Count,
                    CorpusUtf8Bytes = sentences.Sum(s => (long)Encoding.UTF8.GetByteCount(s.Text)),
                },
            };

            // Load the native library once so the first model's init is not charged with dlopen.
            var backend = MecariBackends.Native;
            var nb = backend as UMecari.Interop.NativeBackend;
            long rssBeforeLib = Mem.RssKb();
            var swLib = Stopwatch.StartNew();
            nb?.EnsureLoaded();
            swLib.Stop();
            string libPath = o.Lib != null ? Path.GetFullPath(o.Lib) : "(default search)";
            string repoRoot = FindRepoRoot();
            run.Native = new NativeInfo
            {
                Library = libPath.StartsWith(repoRoot, StringComparison.Ordinal) ? Path.GetRelativePath(repoRoot, libPath) : Path.GetFileName(libPath),
                LibraryBytes = File.Exists(libPath) ? new FileInfo(libPath).Length : (long?)null,
                LoadMs = swLib.Elapsed.TotalMilliseconds,
                RssDeltaKb = Mem.RssKb() - rssBeforeLib,
                BuildInfo = nb?.BuildInfoJson,
                AbiVersion = nb?.AbiVersion,
                LibrarySha256 = File.Exists(libPath) ? Sha256Hex(libPath) : null,
                RepoPin = ReadRepoPin(repoRoot),
            };
            ReadBuildInfoFile(libPath, run.Native);
            run.Sizes = Sizes.Collect(o.ModelsDir, o.PackageDir, AllModels);

            foreach (string m in o.Models)
            {
                string path = Path.Combine(o.ModelsDir, $"mecari_{m}.bin.xz");
                if (!File.Exists(path)) path = Path.Combine(o.ModelsDir, $"mecari_{m}.bin");
                if (!File.Exists(path))
                {
                    Console.Error.WriteLine($"[{m}] model not found in {o.ModelsDir}; skipped");
                    run.Models.Add(new ModelResult { Model = m, Skipped = "model file not found" });
                    continue;
                }
                run.Models.Add(ModelBench.Run(m, path, sentences, backend, o));
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Directory.CreateDirectory(o.OutDir);
            string platform = o.Platform ?? MachineInfo.PlatformId();
            string stem = $"{platform}-{DateTime.UtcNow:yyyyMMdd}{(o.Tag != null ? "-" + o.Tag : "")}";
            run.Platform = platform;
            string jsonPath = Path.Combine(o.OutDir, stem + ".json");
            string mdPath = Path.Combine(o.OutDir, stem + ".md");
            File.WriteAllText(jsonPath, Json.Serialize(run) + "\n", new UTF8Encoding(false));
            File.WriteAllText(mdPath, Report.Markdown(run), new UTF8Encoding(false));
            Console.Error.WriteLine($"wrote {jsonPath}");
            Console.Error.WriteLine($"wrote {mdPath}");
            Console.WriteLine(jsonPath);
            return 0;
        }

        private static string Sha256Hex(string path)
        {
            using var f = File.OpenRead(path);
            using var h = System.Security.Cryptography.SHA256.Create();
            return Convert.ToHexString(h.ComputeHash(f)).ToLowerInvariant();
        }

        /// <summary>commit= line of native/upstream/PYMECARI (the pin of this checkout).</summary>
        private static string? ReadRepoPin(string repoRoot)
        {
            string p = Path.Combine(repoRoot, "native", "upstream", "PYMECARI");
            if (!File.Exists(p)) return null;
            string? line = File.ReadLines(p).FirstOrDefault(l => l.StartsWith("commit=", StringComparison.Ordinal));
            return line?.Substring("commit=".Length).Trim();
        }

        /// <summary>pymecari / upstream commits from build_info.json next to the library (scripts/build_native.sh, CI artifacts).</summary>
        private static void ReadBuildInfoFile(string libPath, NativeInfo info)
        {
            string? dir = Path.GetDirectoryName(libPath);
            string p = dir != null ? Path.Combine(dir, "build_info.json") : "build_info.json";
            if (!File.Exists(p)) return;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
                var root = doc.RootElement;
                if (root.TryGetProperty("pymecari_commit", out var pc)) info.PymecariCommit = pc.GetString();
                if (root.TryGetProperty("upstream_commit", out var uc)) info.UpstreamCommit = uc.GetString();
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("cannot read " + p + ": " + e.Message);
            }
        }

        internal static string FindRepoRoot()
        {
            foreach (string? start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                string? d = start;
                while (d != null)
                {
                    if (Directory.Exists(Path.Combine(d, "Packages", "com.ayutaz.umecari"))) return d;
                    d = Path.GetDirectoryName(d);
                }
            }
            return Directory.GetCurrentDirectory();
        }
    }

    internal sealed class Options
    {
        public string? Lib;
        public string ModelsDir = "";
        public string Corpus = "";
        public string OutDir = "";
        public string PackageDir = "";
        public string? Platform;
        public string? Tag;
        public int Iterations = 5;
        public int Warmup = 1;
        public bool Quick;
        public List<string> Models = new List<string>(Program.AllModels);
        public int[] Concurrency = { 1, 2, 4, 8 };

        public static void PrintUsage()
        {
            Console.Error.WriteLine(
                "usage: UMecari.Benchmarks [--lib <path to libmecari_capi>] [--models-dir <dir>] [--corpus <tsv|lp>]\n" +
                "         [--out-dir <dir>] [--package-dir <dir>] [--iterations N] [--warmup N]\n" +
                "         [--models readings,prons,...] [--concurrency 1,2,4,8] [--platform id] [--tag t] [--quick]\n" +
                "defaults: models-dir=build/models, corpus=tests/golden/test_sentences.tsv,\n" +
                "          out-dir=benchmarks/results, package-dir=Packages/com.ayutaz.umecari, iterations=5, warmup=1");
        }

        public static Options Parse(string[] args)
        {
            var o = new Options();
            string repo = Program.FindRepoRoot();
            o.Corpus = Path.Combine(repo, "tests", "golden", "test_sentences.tsv");
            o.OutDir = Path.Combine(repo, "benchmarks", "results");
            o.PackageDir = Path.Combine(repo, "Packages", "com.ayutaz.umecari");
            o.ModelsDir = Path.Combine(repo, "build", "models");
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} needs a value");
                switch (a)
                {
                    case "--lib": o.Lib = Next(); break;
                    case "--models-dir": o.ModelsDir = Next(); break;
                    case "--corpus": o.Corpus = Next(); break;
                    case "--out-dir": o.OutDir = Next(); break;
                    case "--package-dir": o.PackageDir = Next(); break;
                    case "--platform": o.Platform = Next(); break;
                    case "--tag": o.Tag = Next(); break;
                    case "--iterations": o.Iterations = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--warmup": o.Warmup = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--models": o.Models = Next().Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(); break;
                    case "--concurrency":
                        o.Concurrency = Next().Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                        break;
                    case "--quick": o.Quick = true; break;
                    case "-h": case "--help": PrintUsage(); Environment.Exit(0); break;
                    default: throw new ArgumentException("unknown argument " + a);
                }
            }
            if (o.Quick)
            {
                o.Iterations = 1;
                o.Concurrency = o.Concurrency.Where(c => c <= 4).ToArray();
            }
            if (o.Iterations < 1) throw new ArgumentException("--iterations must be >= 1");
            if (o.Concurrency.Length == 0 || o.Concurrency.Any(c => c < 1)) throw new ArgumentException("bad --concurrency");
            return o;
        }
    }
}
