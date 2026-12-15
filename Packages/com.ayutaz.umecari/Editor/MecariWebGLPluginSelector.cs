#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace UMecari.Editor
{
    /// <summary>
    /// Keeps exactly one WebGL static archive in a player build: the one built with the Emscripten
    /// line of this editor (<c>libmecari_capi_webgl_em3.a</c> = Emscripten 3.x, Unity 6000.0–6000.4;
    /// <c>libmecari_capi_webgl_em4.a</c> = Emscripten 4.x, Unity 6000.5+).
    /// <para>
    /// The archives' PluginImporter <c>defineConstraints</c> are not applied to native static
    /// libraries: Unity 6000.3.19f1 passed both archives to <c>emar</c> and the link failed with
    /// <c>llvm-ar: error: ... 'coding.o': invalid relocation type: 26</c> (the em4 objects come from
    /// a newer LLVM). An include-in-build delegate is honoured for native plugins.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    internal sealed class MecariWebGLPluginSelector : IPreprocessBuildWithReport
    {
        internal const string ArchivePrefix = "libmecari_capi_webgl_";

#if UNITY_6000_5_OR_NEWER
        internal const string ActiveVariant = "em4";
#else
        internal const string ActiveVariant = "em3";
#endif

        static MecariWebGLPluginSelector() => Apply();

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => Apply();

        /// <summary>True when <paramref name="assetPath"/> is the WebGL archive for this editor (or not a uMecari WebGL archive).</summary>
        internal static bool ShouldInclude(string assetPath)
        {
            string file = Path.GetFileName(assetPath);
            if (!file.StartsWith(ArchivePrefix, StringComparison.Ordinal) || !file.EndsWith(".a", StringComparison.Ordinal)) return true;
            return string.Equals(file, ArchivePrefix + ActiveVariant + ".a", StringComparison.Ordinal);
        }

        private static void Apply()
        {
            foreach (var importer in PluginImporter.GetAllImporters())
            {
                string path = importer.assetPath;
                if (!Path.GetFileName(path).StartsWith(ArchivePrefix, StringComparison.Ordinal)) continue;
                bool include = ShouldInclude(path);
                importer.SetIncludeInBuildDelegate(_ => include);
            }
        }
    }
}
