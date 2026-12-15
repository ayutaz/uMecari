#nullable enable
#if UNITY_EDITOR
using UnityEditor;

namespace UMecari.Unity
{
    /// <summary>
    /// Editor-only lifecycle hooks: native analyzers hold unmanaged memory and native handles that
    /// must be released before a domain reload (script recompilation) and when leaving play mode,
    /// otherwise the editor leaks or crashes on reload. Both events call
    /// <see cref="MecariRuntime.ShutdownAll"/>. An analyzer still being created on a worker
    /// thread when this runs (e.g. <c>MecariAnalyzer.CreateAsync</c> loading a model while play
    /// mode exits) is disposed as soon as its creation finishes and that creation throws
    /// <see cref="System.OperationCanceledException"/> (shutdown generation in
    /// <see cref="MecariRuntime"/>), so no engine stays alive in Edit Mode.
    /// </summary>
    [InitializeOnLoad]
    internal static class MecariEditorLifecycle
    {
        static MecariEditorLifecycle()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnBeforeAssemblyReload()
        {
            MecariRuntime.ShutdownAll();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) MecariRuntime.ShutdownAll();
        }
    }
}
#endif
