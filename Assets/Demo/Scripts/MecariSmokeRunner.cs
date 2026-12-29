#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UMecari;
using UMecari.Unity;
using UnityEngine;

namespace UMecari.Demo
{
    /// <summary>
    /// Headless smoke test used by CI player builds (Linux Mono / IL2CPP, WebGL).
    ///
    /// Command line (standalone player or editor batchmode):
    ///   -umecariSmoke -umecariModel &lt;model.bin.xz&gt; [-umecariText &lt;text&gt;] -umecariOut &lt;result.json&gt;
    ///   -umecariSmoke &lt;model.bin.xz&gt; &lt;result.json&gt;            (positional short form)
    /// Environment (used on iOS, where the player sees no command line arguments):
    ///   UMECARI_SMOKE_MODEL=&lt;model.bin.xz&gt; [UMECARI_SMOKE_OUT=&lt;result.json&gt;] [UMECARI_SMOKE_TEXT=&lt;text&gt;]
    ///
    /// Android and iOS only: streaming and streaming:readings select the bundled
    /// prons_pitch and readings models respectively. Other values are ordinary file paths.
    ///
    /// The runner analyzes the text with the REAL backend selected by uMecari (never the mock),
    /// writes a JSON report and quits with exit code 0 (success) or 1 (failure).
    ///
    /// On WebGL (no command line) it runs automatically when the build contains
    /// StreamingAssets/uMecari/mecari_prons_pitch.bin.xz and reports through the browser console
    /// with the markers UMECARI_SMOKE_OK / UMECARI_SMOKE_FAIL.
    ///
    /// Benchmark mode (<see cref="MecariBenchRunner"/>): -umecariBench &lt;corpus.tsv&gt; [-umecariModel
    /// &lt;model&gt;] [-umecariBenchIterations N] [-umecariBenchWarmup W] [-umecariBenchOut &lt;json&gt;], alone or
    /// after the smoke test when -umecariSmoke is given too; on WebGL the URL query ?umecariBench=1;
    /// on Android / iOS also a trigger file. The exit code is non-zero when either part failed.
    /// </summary>
    public static class MecariSmokeRunner
    {
        public const string DefaultText = "今日はいい天気ですね。";
        public const string WebGLModelPath = "uMecari/mecari_prons_pitch.bin.xz";

        /// <summary>True while a smoke run is active; the interactive demo UI stays idle then.</summary>
        public static bool IsRunning { get; private set; }

        private sealed class Options
        {
            public string? ModelPath;
            public string? OutFile;
            public string Text = DefaultText;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            IsRunning = true;
            MecariBenchRunner.Options? webBench = null;
            try { webBench = MecariBenchRunner.ParseQuery(Application.absoluteURL); }
            catch (Exception e) { Debug.LogError("UMECARI_BENCH_FAIL bad query: " + e.Message); }
            _ = RunWebGLAsync(webBench);
#else
            // iOS players get an empty Environment.GetCommandLineArgs() (IL2CPP does not see the
            // process argv), so environment variables are accepted as well, e.g.
            // `SIMCTL_CHILD_UMECARI_SMOKE_MODEL=... xcrun simctl launch <device> <bundle id>`.
            string[] args = Environment.GetCommandLineArgs();
            Options? options;
            MecariBenchRunner.Options? bench;
            try
            {
                options = ParseCommandLine(args) ?? ParseEnvironment();
                bench = MecariBenchRunner.ParseCommandLine(args) ?? MecariBenchRunner.ParseEnvironment();
            }
            catch (Exception e)
            {
                // Bad bench option values: report and quit with a failure instead of starting the demo.
                Debug.LogError("UMECARI_BENCH_FAIL " + e.Message);
                IsRunning = true;
                _ = QuitAsync(1);
                return;
            }
            if (options == null && bench == null)
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                _ = RunMobileTriggerAsync();
#endif
                return;
            }
            IsRunning = true;
            _ = RunAndQuitAsync(options, bench);
#endif
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        /// <summary>Android / iOS: a trigger file starts the benchmark (see <see cref="MecariBenchRunner"/>).</summary>
        private static async Task RunMobileTriggerAsync()
        {
            IsRunning = true;
            MecariBenchRunner.Options? bench = null;
            try { bench = await MecariBenchRunner.FindMobileTriggerAsync(); }
            catch (Exception e) { Debug.LogError("UMECARI_BENCH_FAIL " + e.Message); }
            if (bench == null) { IsRunning = false; return; }
            await RunAndQuitAsync(null, bench);
        }
#endif

        private static Options? ParseCommandLine(string[] args)
        {
            int smoke = Array.IndexOf(args, "-umecariSmoke");
            if (smoke < 0) return null;

            var o = new Options();
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "-umecariModel": o.ModelPath = args[i + 1]; break;
                    case "-umecariOut": o.OutFile = args[i + 1]; break;
                    case "-umecariText": o.Text = args[i + 1]; break;
                }
            }

            // Positional short form: -umecariSmoke <modelPath> <outFile>
            if (o.ModelPath == null && smoke + 1 < args.Length && !args[smoke + 1].StartsWith("-", StringComparison.Ordinal))
                o.ModelPath = args[smoke + 1];
            if (o.OutFile == null && smoke + 2 < args.Length && !args[smoke + 2].StartsWith("-", StringComparison.Ordinal))
                o.OutFile = args[smoke + 2];
            return o;
        }

        /// <summary>
        /// Environment form: UMECARI_SMOKE_MODEL=&lt;model.bin.xz&gt; [UMECARI_SMOKE_OUT=&lt;result.json&gt;]
        /// [UMECARI_SMOKE_TEXT=&lt;text&gt;]. A relative UMECARI_SMOKE_OUT is resolved against
        /// Application.persistentDataPath.
        /// </summary>
        private static Options? ParseEnvironment()
        {
            string? model = Environment.GetEnvironmentVariable("UMECARI_SMOKE_MODEL");
            if (string.IsNullOrEmpty(model)) return null;

            var o = new Options { ModelPath = model };
            string? outFile = Environment.GetEnvironmentVariable("UMECARI_SMOKE_OUT");
            if (!string.IsNullOrEmpty(outFile))
                o.OutFile = Path.IsPathRooted(outFile) ? outFile : Path.Combine(Application.persistentDataPath, outFile);
            string? text = Environment.GetEnvironmentVariable("UMECARI_SMOKE_TEXT");
            if (!string.IsNullOrEmpty(text)) o.Text = text!;
            return o;
        }

        private static async Task RunAndQuitAsync(Options? options, MecariBenchRunner.Options? bench)
        {
            int exitCode = 0;
            if (options != null) exitCode = await RunSmokeAsync(options);
            if (bench != null)
            {
                bool benchOk = false;
                try { benchOk = await MecariBenchRunner.RunAsync(bench); }
                catch (Exception e) { Debug.LogException(e); }
                if (!benchOk) exitCode = 1;
            }
            await QuitAsync(exitCode);
        }

        private static Task QuitAsync(int exitCode)
        {
            MecariRuntime.ShutdownAll();
            IsRunning = false;
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(exitCode);
            else UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(exitCode);
#endif
            return Task.CompletedTask;
        }

        private static Task<MecariAnalyzer> OpenSmokeModelAsync(string path)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (path == "streaming")
                return MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(WebGLModelPath);
            if (path == "streaming:readings")
                return MecariUnityAnalyzer.CreateFromStreamingAssetsAsync("uMecari/mecari_readings.bin.xz");
#endif
            return MecariAnalyzer.CreateFromFileAsync(path);
        }

        private static async Task<int> RunSmokeAsync(Options options)
        {
            int exitCode = 1;
            string json;
            try
            {
                if (string.IsNullOrEmpty(options.ModelPath))
                    throw new ArgumentException("-umecariModel <path> is required.");
                using var analyzer = await OpenSmokeModelAsync(options.ModelPath!);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = await analyzer.AnalyzeAsync(options.Text);
                sw.Stop();
                bool ok = analyzer.Backend.IsRealInference && result.Tokens.Count > 0 && result.Pronunciation.Length > 0;
                json = BuildReport(ok, null, analyzer, result, sw.Elapsed.TotalMilliseconds);
                exitCode = ok ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                json = BuildReport(false, e.GetType().Name + ": " + e.Message, null, null, 0);
            }

            try
            {
                if (!string.IsNullOrEmpty(options.OutFile))
                {
                    string? dir = Path.GetDirectoryName(Path.GetFullPath(options.OutFile!));
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(options.OutFile!, json, new UTF8Encoding(false));
                }
                Debug.Log((exitCode == 0 ? "UMECARI_SMOKE_OK " : "UMECARI_SMOKE_FAIL ") + json);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            return exitCode;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static async Task RunWebGLAsync(MecariBenchRunner.Options? bench)
        {
            try
            {
                using var analyzer = await MecariUnityAnalyzer.CreateFromStreamingAssetsAsync(WebGLModelPath);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = await analyzer.AnalyzeAsync(DefaultText);
                sw.Stop();
                bool ok = analyzer.Backend.IsRealInference && result.Tokens.Count > 0;
                string json = BuildReport(ok, null, analyzer, result, sw.Elapsed.TotalMilliseconds);
                // Format: "UMECARI_SMOKE_OK <katakana reading> <json>". The WebGL template
                // (Assets/WebGLTemplates/uMecari) mirrors the marker into #umecari-status.
                Debug.Log((ok ? "UMECARI_SMOKE_OK " : "UMECARI_SMOKE_FAIL ") + MecariKana.ToKatakana(result.Pronunciation) + " " + json);
            }
            catch (Exception e)
            {
                Debug.LogError("UMECARI_SMOKE_FAIL " + e.GetType().Name + ": " + e.Message);
            }

            if (bench != null)
            {
                // Runs even when the smoke test failed: the benchmark reports its own failure
                // (UMECARI_BENCH_JSON with "ok": false) so the page never waits forever.
                try { await MecariBenchRunner.RunAsync(bench); }
                catch (Exception e) { Debug.LogError("UMECARI_BENCH_FAIL " + e.GetType().Name + ": " + e.Message); }
            }
            IsRunning = false;
        }
#endif

        /// <summary>Builds the smoke JSON report (hand-written writer: IL2CPP-safe, no reflection).</summary>
        public static string BuildReport(bool ok, string? error, MecariAnalyzer? analyzer, MecariAnalysisResult? result, double elapsedMs)
        {
            var w = new StringBuilder(1024);
            w.Append('{');
            Prop(w, "ok"); w.Append(ok ? "true" : "false");
            w.Append(','); Prop(w, "error"); Str(w, error);
            w.Append(','); Prop(w, "unityVersion"); Str(w, Application.unityVersion);
            w.Append(','); Prop(w, "platform"); Str(w, Application.platform.ToString());
#if ENABLE_IL2CPP
            w.Append(','); Prop(w, "scriptingBackend"); Str(w, "IL2CPP");
#else
            w.Append(','); Prop(w, "scriptingBackend"); Str(w, "Mono");
#endif
            if (analyzer != null)
            {
                w.Append(','); Prop(w, "backend"); Str(w, analyzer.Backend.Name);
                w.Append(','); Prop(w, "isRealInference"); w.Append(analyzer.Backend.IsRealInference ? "true" : "false");
                w.Append(','); Prop(w, "abiVersion"); w.Append(analyzer.Backend.AbiVersion.ToString(CultureInfo.InvariantCulture));
                w.Append(','); Prop(w, "model"); Str(w, analyzer.ModelInfo.Name);
            }
            else
            {
                w.Append(','); Prop(w, "isRealInference"); w.Append("false");
            }

            if (result != null)
            {
                w.Append(','); Prop(w, "elapsedMs"); w.Append(elapsedMs.ToString("0.###", CultureInfo.InvariantCulture));
                w.Append(','); Prop(w, "text"); Str(w, result.Text);
                w.Append(','); Prop(w, "pronunciation"); Str(w, result.Pronunciation);
                w.Append(','); Prop(w, "pronunciationKatakana"); Str(w, MecariKana.ToKatakana(result.Pronunciation));
                // "reading" = katakana form, the field name the CI workflows document.
                w.Append(','); Prop(w, "reading"); Str(w, MecariKana.ToKatakana(result.Pronunciation));
                w.Append(','); Prop(w, "tokens"); w.Append('[');
                for (int i = 0; i < result.Tokens.Count; i++)
                {
                    var t = result.Tokens[i];
                    if (i > 0) w.Append(',');
                    w.Append('{');
                    Prop(w, "surface"); Str(w, t.Surface);
                    w.Append(','); Prop(w, "pronunciation"); Str(w, t.Pronunciation);
                    w.Append(','); Prop(w, "katakana"); Str(w, MecariKana.ToKatakana(t.Pronunciation));
                    w.Append(','); Prop(w, "reading"); Str(w, MecariKana.ToKatakana(t.Pronunciation));
                    w.Append(','); Prop(w, "start"); w.Append(t.Start.ToString(CultureInfo.InvariantCulture));
                    w.Append(','); Prop(w, "end"); w.Append(t.End.ToString(CultureInfo.InvariantCulture));
                    w.Append(','); Prop(w, "utf8Start"); w.Append(t.Utf8Start.ToString(CultureInfo.InvariantCulture));
                    w.Append(','); Prop(w, "utf8End"); w.Append(t.Utf8End.ToString(CultureInfo.InvariantCulture));
                    w.Append(','); Prop(w, "isSemiotic"); w.Append(t.IsSemiotic ? "true" : "false");
                    w.Append('}');
                }
                w.Append(']');
                w.Append(','); Prop(w, "accentPhrases"); w.Append('[');
                for (int i = 0; i < result.AccentPhrases.Count; i++)
                {
                    var p = result.AccentPhrases[i];
                    if (i > 0) w.Append(',');
                    w.Append('{');
                    Prop(w, "text"); Str(w, p.Text);
                    w.Append(','); Prop(w, "pronunciation"); Str(w, p.Pronunciation);
                    w.Append(','); Prop(w, "moraCount"); w.Append(p.MoraCount.ToString(CultureInfo.InvariantCulture));
                    w.Append(','); Prop(w, "accentType");
                    if (p.AccentType.HasValue) w.Append(p.AccentType.Value.ToString(CultureInfo.InvariantCulture)); else w.Append("null");
                    w.Append(','); Prop(w, "pitch");
                    var hl = new StringBuilder();
                    foreach (bool h in p.GetPitchPattern()) hl.Append(h ? 'H' : 'L');
                    Str(w, hl.ToString());
                    w.Append('}');
                }
                w.Append(']');
            }
            w.Append('}');
            return w.ToString();
        }

        private static void Prop(StringBuilder w, string name)
        {
            Str(w, name);
            w.Append(':');
        }

        private static void Str(StringBuilder w, string? s) => JsonString(w, s);

        /// <summary>Appends <paramref name="s"/> as a JSON string literal (null → <c>null</c>).</summary>
        internal static void JsonString(StringBuilder w, string? s)
        {
            if (s == null) { w.Append("null"); return; }
            w.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': w.Append("\\\""); break;
                    case '\\': w.Append("\\\\"); break;
                    case '\n': w.Append("\\n"); break;
                    case '\r': w.Append("\\r"); break;
                    case '\t': w.Append("\\t"); break;
                    default:
                        if (c < 0x20) w.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else w.Append(c);
                        break;
                }
            }
            w.Append('"');
        }
    }
}
