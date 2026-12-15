#nullable enable
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace UMecari.Benchmarks
{
    /// <summary>
    /// Measures RSS of one model in a fresh child process (`--memory-probe model corpus`), so the
    /// numbers are not distorted by memory the allocator kept from models loaded earlier.
    /// </summary>
    internal static class MemoryProbe
    {
        public static IsolatedMemory? Spawn(string modelPath, string corpusPath)
        {
            try
            {
                string self = Assembly.GetExecutingAssembly().Location;
                string? host = Environment.ProcessPath;
                if (host == null) return null;
                bool viaDotnet = Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
                var psi = new ProcessStartInfo(host)
                {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                };
                if (viaDotnet) psi.ArgumentList.Add(self);
                psi.ArgumentList.Add("--memory-probe");
                psi.ArgumentList.Add(modelPath);
                psi.ArgumentList.Add(corpusPath);
                using var p = Process.Start(psi);
                if (p == null) return null;
                string output = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) return null;
                string[] v = output.Trim().Split(' ');
                return new IsolatedMemory
                {
                    BeforeInitKb = long.Parse(v[0], CultureInfo.InvariantCulture),
                    AfterInitKb = long.Parse(v[1], CultureInfo.InvariantCulture),
                    AfterFirstPassKb = long.Parse(v[2], CultureInfo.InvariantCulture),
                    AfterDisposeKb = long.Parse(v[3], CultureInfo.InvariantCulture),
                };
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("memory probe failed: " + e.Message);
                return null;
            }
        }

        /// <summary>Child side: prints "before after_init after_first_pass after_dispose" in KiB.</summary>
        public static int RunChild(string[] args)
        {
            string model = args[1];
            var corpus = args.Length > 2 ? Corpus.Load(args[2]) : null;
            UMecari.Backend.MecariBackends.Native.ToString(); // resolve + load the native library first
            (UMecari.Backend.MecariBackends.Native as UMecari.Interop.NativeBackend)?.EnsureLoaded();
            long before = Mem.Rss(Mem.Snapshot());
            var analyzer = MecariAnalyzer.CreateFromBytes(File.ReadAllBytes(model), new MecariSettings { Backend = UMecari.Backend.MecariBackends.Native });
            long afterInit = Mem.Rss(Mem.Snapshot());
            if (corpus != null) foreach (var s in corpus) analyzer.Analyze(s.Text);
            long afterPass = Mem.Rss(Mem.Snapshot());
            analyzer.Dispose();
            long afterDispose = Mem.Rss(Mem.Snapshot());
            Console.WriteLine(string.Join(" ", before, afterInit, afterPass, afterDispose));
            return 0;
        }
    }
}
