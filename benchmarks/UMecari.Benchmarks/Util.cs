#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UMecari.Benchmarks
{
    internal sealed class Sentence
    {
        public Sentence(string id, string category, string text) { Id = id; Category = category; Text = text; }
        public string Id { get; }
        public string Category { get; }
        public string Text { get; }
    }

    /// <summary>
    /// Loads tests/golden/test_sentences.tsv (escapes \\ \n \r \t \u{HEX}) or the length-prefixed
    /// .lp format written by benchmarks/compare/prepare_corpus.py.
    /// </summary>
    internal static class Corpus
    {
        public static List<Sentence> Load(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            return path.EndsWith(".lp", StringComparison.OrdinalIgnoreCase) ? LoadLp(data) : LoadTsv(data);
        }

        private static List<Sentence> LoadLp(byte[] data)
        {
            var list = new List<Sentence>();
            int p = 0;
            while (p < data.Length)
            {
                int eol = Array.IndexOf(data, (byte)'\n', p);
                if (eol < 0) break;
                string[] head = Encoding.UTF8.GetString(data, p, eol - p).Split('\t');
                int n = int.Parse(head[2], CultureInfo.InvariantCulture);
                p = eol + 1;
                list.Add(new Sentence(head[0], head[1], Encoding.UTF8.GetString(data, p, n)));
                p += n + 1;
            }
            return list;
        }

        private static List<Sentence> LoadTsv(byte[] data)
        {
            var list = new List<Sentence>();
            bool header = false;
            foreach (string line in Encoding.UTF8.GetString(data).Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cols = line.Split('\t');
                if (!header)
                {
                    if (cols.Length != 3 || cols[0] != "id") throw new FormatException("unexpected corpus header");
                    header = true;
                    continue;
                }
                list.Add(new Sentence(cols[0], cols[1], Unescape(cols[2])));
            }
            return list;
        }

        internal static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[++i];
                switch (e)
                {
                    case '\\': sb.Append('\\'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int close = s.IndexOf('}', i);
                        int cp = int.Parse(s.Substring(i + 2, close - i - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        sb.Append(char.ConvertFromUtf32(cp));
                        i = close;
                        break;
                    default: throw new FormatException("bad escape \\" + e);
                }
            }
            return sb.ToString();
        }
    }

    internal static class Stats
    {
        /// <summary>Nearest-rank percentiles.</summary>
        public static LatencyStats Of(double[] values)
        {
            var v = (double[])values.Clone();
            Array.Sort(v);
            double P(double q) => v.Length == 0 ? 0 : v[Math.Min(v.Length, Math.Max(1, (int)Math.Ceiling(q / 100.0 * v.Length))) - 1];
            return new LatencyStats
            {
                P50 = P(50), P95 = P(95), P99 = P(99),
                Mean = v.Length == 0 ? 0 : v.Average(),
                Min = v.Length == 0 ? 0 : v[0],
                Max = v.Length == 0 ? 0 : v[v.Length - 1],
            };
        }
    }

    /// <summary>Per-thread CPU time via clock_gettime(CLOCK_THREAD_CPUTIME_ID) (macOS/Linux).</summary>
    internal static class ThreadCpu
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Timespec { public long Sec; public long Nsec; }

        [DllImport("libc", EntryPoint = "clock_gettime")]
        private static extern int clock_gettime(int clockId, out Timespec ts);

        private static readonly int ClockId =
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 16 :
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? 3 : -1;

        public static readonly bool Available = Probe();

        private static bool Probe()
        {
            if (ClockId < 0) return false;
            try { return clock_gettime(ClockId, out _) == 0; }
            catch (Exception) { return false; }
        }

        public static double NowUs()
        {
            if (!Available) return 0;
            clock_gettime(ClockId, out var ts);
            return ts.Sec * 1e6 + ts.Nsec / 1e3;
        }
    }

    internal static class Mem
    {
        public static long RssKb()
        {
            using var p = Process.GetCurrentProcess();
            p.Refresh();
            return p.WorkingSet64 / 1024;
        }

        /// <summary>RSS from `ps -o rss=` (macOS/Linux), as an independent cross-check.</summary>
        public static long? PsRssKb()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return null;
            string? s = Sh.Run("ps", $"-o rss= -p {Environment.ProcessId}");
            return long.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : (long?)null;
        }

        public static MemorySnapshot Snapshot()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return new MemorySnapshot
            {
                WorkingSetKb = RssKb(),
                PsRssKb = PsRssKb(),
                ManagedHeapKb = GC.GetTotalMemory(false) / 1024,
            };
        }

        public static long Rss(MemorySnapshot s) => s.PsRssKb ?? s.WorkingSetKb;
    }

    internal static class Sh
    {
        public static string? Run(string file, string args, int timeoutMs = 10000)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                };
                using var p = Process.Start(psi);
                if (p == null) return null;
                string o = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch (Exception) { } return null; }
                return p.ExitCode == 0 ? o.Trim() : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    internal sealed class MachineInfo
    {
        public string Os { get; set; } = "";
        public string? OsVersion { get; set; }
        public string Arch { get; set; } = "";
        public string? Model { get; set; }
        public string? Cpu { get; set; }
        public int LogicalCpus { get; set; }
        public int? PerformanceCores { get; set; }
        public int? EfficiencyCores { get; set; }
        public long? MemoryBytes { get; set; }
        public string Runtime { get; set; } = "";
        public bool ServerGc { get; set; }
        public double LoadAvg1mAtStart { get; set; }
        public string? CiRunner { get; set; }
        public string? GitSha { get; set; }

        [DllImport("libc")]
        private static extern int getloadavg([Out] double[] loadavg, int nelem);

        public static double LoadAvg1m()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return double.NaN;
            try
            {
                var v = new double[3];
                return getloadavg(v, 3) > 0 ? v[0] : double.NaN;
            }
            catch (Exception) { return double.NaN; }
        }

        public static string PlatformId()
        {
            string os = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macos"
                : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "linux"
                : RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" : "unknown";
            return os + "-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        }

        public static MachineInfo Collect()
        {
            var m = new MachineInfo
            {
                Os = RuntimeInformation.OSDescription,
                Arch = RuntimeInformation.ProcessArchitecture.ToString(),
                LogicalCpus = Environment.ProcessorCount,
                Runtime = RuntimeInformation.FrameworkDescription,
                ServerGc = System.Runtime.GCSettings.IsServerGC,
                LoadAvg1mAtStart = LoadAvg1m(),
                CiRunner = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
                    ? $"{Environment.GetEnvironmentVariable("RUNNER_OS")}/{Environment.GetEnvironmentVariable("RUNNER_ARCH")} {Environment.GetEnvironmentVariable("ImageOS")} {Environment.GetEnvironmentVariable("ImageVersion")}".Trim()
                    : null,
                GitSha = Environment.GetEnvironmentVariable("GITHUB_SHA") ?? Sh.Run("git", "rev-parse --short HEAD"),
            };
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                m.Model = Sh.Run("sysctl", "-n hw.model");
                m.Cpu = Sh.Run("sysctl", "-n machdep.cpu.brand_string");
                m.OsVersion = "macOS " + Sh.Run("sw_vers", "-productVersion") + " (" + Sh.Run("sw_vers", "-buildVersion") + ")";
                if (long.TryParse(Sh.Run("sysctl", "-n hw.memsize"), out long mem)) m.MemoryBytes = mem;
                if (int.TryParse(Sh.Run("sysctl", "-n hw.perflevel0.physicalcpu"), out int p)) m.PerformanceCores = p;
                if (int.TryParse(Sh.Run("sysctl", "-n hw.perflevel1.physicalcpu"), out int e)) m.EfficiencyCores = e;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                try
                {
                    m.Cpu = File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':')[1].Trim();
                    string? mt = File.ReadLines("/proc/meminfo").FirstOrDefault(l => l.StartsWith("MemTotal", StringComparison.Ordinal));
                    if (mt != null) m.MemoryBytes = long.Parse(mt.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture) * 1024;
                    m.OsVersion = File.ReadLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))?.Substring(12).Trim('"');
                }
                catch (Exception) { }
            }
            else
            {
                m.Cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
            }
            return m;
        }
    }

    internal static class Sizes
    {
        public static SizeInfo Collect(string modelsDir, string packageDir, string[] models)
        {
            var s = new SizeInfo();
            foreach (string m in models)
            {
                string p = Path.Combine(modelsDir, $"mecari_{m}.bin.xz");
                if (!File.Exists(p)) continue;
                s.ModelFileBytes[m] = new FileInfo(p).Length;
                // xz --robot --list: "totals <streams> <blocks> <compressed> <uncompressed> ..."
                string? xz = Sh.Run("xz", $"--robot --list \"{p}\"");
                string? totals = xz?.Split('\n').FirstOrDefault(l => l.StartsWith("totals", StringComparison.Ordinal));
                if (totals != null)
                {
                    var cols = totals.Split('\t');
                    if (cols.Length > 4 && long.TryParse(cols[4], out long u)) s.ModelDecompressedBytes[m] = u;
                }
            }
            if (Directory.Exists(packageDir))
            {
                string plugins = Path.Combine(packageDir, "Runtime", "Plugins") + Path.DirectorySeparatorChar;
                long with = 0, without = 0;
                int files = 0;
                foreach (string f in Directory.EnumerateFiles(packageDir, "*", SearchOption.AllDirectories))
                {
                    long len = new FileInfo(f).Length;
                    with += len;
                    files++;
                    bool isPluginBinary = f.StartsWith(plugins, StringComparison.Ordinal)
                        && !f.EndsWith(".meta", StringComparison.Ordinal) && !f.EndsWith(".cs", StringComparison.Ordinal)
                        && !f.EndsWith(".md", StringComparison.Ordinal);
                    if (!isPluginBinary) without += len;
                    else
                    {
                        string rel = f.Substring(plugins.Length);
                        string[] parts = rel.Split(Path.DirectorySeparatorChar);
                        string key = parts.Length > 2 ? parts[0] + "/" + parts[1] : parts[0];
                        s.PluginBytesByPlatform.TryGetValue(key, out long cur);
                        s.PluginBytesByPlatform[key] = cur + len;
                    }
                }
                s.PackageBytesWithPlugins = with;
                s.PackageBytesWithoutPlugins = without;
                s.PackageFiles = files;
            }
            return s;
        }
    }

    internal static class Json
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = null,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Opts);
    }
}
