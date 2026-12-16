#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UMecari.Editor.CI
{
    /// <summary>
    /// CI entry points (project-only; not part of the UPM package).
    ///
    /// Build: used by GameCI unity-builder (buildMethod UMecari.Editor.CI.BuildScript.Build).
    ///   Reads -buildTarget / -customBuildPath / -customBuildName (passed by GameCI) and
    ///   -umecariBackend Mono2x|IL2CPP, -umecariWebGLCompression Disabled|Gzip|Brotli.
    ///   Benchmark builds (see Assets/Demo/Scripts/MecariBenchRunner.cs): with -umecariBench &lt;corpus.tsv&gt;
    ///   the corpus is copied to StreamingAssets/uMecari/bench/test_sentences.tsv for the build
    ///   (WebGL: run with ?umecariBench=1). For Android / iOS a trigger file
    ///   StreamingAssets/uMecari/bench/bench.txt is written as well (iterations / warmup from
    ///   -umecariBenchIterations / -umecariBenchWarmup), so the player benchmarks itself on launch and
    ///   quits; for Android / iOS / WebGL -umecariModel &lt;model.bin.xz&gt; is staged into
    ///   StreamingAssets/uMecari/ when it is not there yet. Everything staged is removed after the build.
    /// CreateDemoScene: regenerates Assets/Demo/Demo.unity and registers it in EditorBuildSettings.
    /// </summary>
    public static class BuildScript
    {
        public const string DemoScenePath = "Assets/Demo/Demo.unity";

        public static void Build()
        {
            string[] args = Environment.GetCommandLineArgs();
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string? targetArg = GetArg(args, "-buildTarget");
            if (!string.IsNullOrEmpty(targetArg) && Enum.TryParse(targetArg, true, out BuildTarget parsed)) target = parsed;
            var group = BuildPipeline.GetBuildTargetGroup(target);
            var named = NamedBuildTarget.FromBuildTargetGroup(group);

            string buildName = GetArg(args, "-customBuildName") ?? "uMecariDemo";
            string buildPath = GetArg(args, "-customBuildPath") ?? Path.Combine("build", target.ToString(), buildName);

            string? backend = GetArg(args, "-umecariBackend");
            if (!string.IsNullOrEmpty(backend))
            {
                var sb = string.Equals(backend, "IL2CPP", StringComparison.OrdinalIgnoreCase)
                    ? ScriptingImplementation.IL2CPP
                    : ScriptingImplementation.Mono2x;
                if (target == BuildTarget.WebGL || target == BuildTarget.iOS) sb = ScriptingImplementation.IL2CPP;
                PlayerSettings.SetScriptingBackend(named, sb);
            }

            string? compression = GetArg(args, "-umecariWebGLCompression");
            if (target == BuildTarget.WebGL && !string.IsNullOrEmpty(compression) &&
                Enum.TryParse(compression, true, out WebGLCompressionFormat format))
            {
                PlayerSettings.WebGL.compressionFormat = format;
            }

            if (target == BuildTarget.WebGL)
            {
                // Assets/WebGLTemplates/uMecari: mirrors UMECARI_SMOKE_OK/FAIL into #umecari-status.
                PlayerSettings.WebGL.template = "PROJECT:uMecari";
            }

            if (target == BuildTarget.Android)
            {
                PlayerSettings.SetScriptingBackend(named, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            }

            PlayerSettings.companyName = "uMecari";
            PlayerSettings.productName = "uMecariDemo";

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { DemoScenePath };

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                target = target,
                targetGroup = group,
                locationPathName = buildPath,
                options = BuildOptions.None,
            };

            Debug.Log($"[uMecari] Building {target} ({PlayerSettings.GetScriptingBackend(named)}) -> {buildPath}");
            var staged = StageBenchFiles(args, target);
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                RemoveStaged(staged);
            }
            Debug.Log($"[uMecari] Build result: {report.summary.result}, size {report.summary.totalSize} bytes, errors {report.summary.totalErrors}");
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Creates the demo scene (camera + MecariDemo) and registers it as the only build scene.</summary>
        [MenuItem("Tools/uMecari/Internal/Recreate Demo Scene")]
        public static void CreateDemoScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject("uMecari Demo");
            go.AddComponent<UMecari.Demo.MecariDemo>();
            Directory.CreateDirectory(Path.GetDirectoryName(DemoScenePath)!);
            EditorSceneManager.SaveScene(scene, DemoScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(DemoScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[uMecari] Demo scene created: " + DemoScenePath);
        }

        private const string BenchDir = "Assets/StreamingAssets/uMecari/bench";

        /// <summary>Copies the bench corpus (and for mobile / WebGL the model and trigger) into StreamingAssets.</summary>
        private static System.Collections.Generic.List<string> StageBenchFiles(string[] args, BuildTarget target)
        {
            var staged = new System.Collections.Generic.List<string>();
            string? corpus = GetArg(args, "-umecariBench");
            if (string.IsNullOrEmpty(corpus) || corpus!.StartsWith("-", StringComparison.Ordinal)) return staged;
            if (!File.Exists(corpus)) throw new FileNotFoundException("-umecariBench corpus not found", corpus);

            bool mobile = target == BuildTarget.Android || target == BuildTarget.iOS;
            bool bundled = mobile || target == BuildTarget.WebGL;
            // Remember the topmost folder created here (StreamingAssets itself may be new) so that the
            // cleanup leaves the tree as it was.
            string? created = null;
            for (string? d = BenchDir; !string.IsNullOrEmpty(d) && !Directory.Exists(d); d = Path.GetDirectoryName(d)?.Replace('\\', '/'))
                created = d;
            Directory.CreateDirectory(BenchDir);
            if (created != null) staged.Add(created);
            string corpusDest = BenchDir + "/test_sentences.tsv";
            File.Copy(corpus, corpusDest, true);
            staged.Add(corpusDest);

            string modelRel = UMecari.Demo.MecariSmokeRunner.WebGLModelPath;
            string? model = GetArg(args, "-umecariModel");
            if (bundled && !string.IsNullOrEmpty(model) && File.Exists(model))
            {
                modelRel = "uMecari/" + Path.GetFileName(model);
                string modelDest = "Assets/StreamingAssets/" + modelRel;
                if (!File.Exists(modelDest))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(modelDest)!);
                    File.Copy(model!, modelDest);
                    staged.Add(modelDest);
                }
            }

            if (mobile)
            {
                string trigger = BenchDir + "/bench.txt";
                File.WriteAllText(trigger,
                    "# Written by BuildScript (-umecariBench); see MecariBenchRunner.\n" +
                    "corpus=" + UMecari.Demo.MecariBenchRunner.DefaultCorpusPath + "\n" +
                    "model=" + modelRel + "\n" +
                    "iterations=" + (GetArg(args, "-umecariBenchIterations") ?? "5") + "\n" +
                    "warmup=" + (GetArg(args, "-umecariBenchWarmup") ?? "1") + "\n");
                staged.Add(trigger);
            }
            AssetDatabase.Refresh();
            Debug.Log("[uMecari] Staged for the benchmark build: " + string.Join(", ", staged));
            return staged;
        }

        private static void RemoveStaged(System.Collections.Generic.List<string> staged)
        {
            if (staged.Count == 0) return;
            for (int i = staged.Count - 1; i >= 0; i--)
            {
                string path = staged[i];
                if (File.Exists(path)) File.Delete(path);
                else if (Directory.Exists(path)) Directory.Delete(path, true);
                if (File.Exists(path + ".meta")) File.Delete(path + ".meta");
            }
            AssetDatabase.Refresh();
        }

        private static string? GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
