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
            BuildReport report = BuildPipeline.BuildPlayer(options);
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

        private static string? GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
