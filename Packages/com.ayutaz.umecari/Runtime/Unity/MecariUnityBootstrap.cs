#nullable enable
using System.IO;
using UnityEngine;

namespace UMecari.Unity
{
    /// <summary>
    /// Unity startup glue:
    /// <list type="bullet">
    /// <item>Before the first scene loads, installs <see cref="MecariModelManager.Default"/> rooted at
    /// <c>Application.persistentDataPath/uMecari</c> with a <see cref="UnityWebRequestModelDownloader"/>,
    /// unless the application already assigned <see cref="MecariModelManager.Default"/>
    /// (e.g. from a <c>SubsystemRegistration</c> or <c>AfterAssembliesLoaded</c> hook). Assigning
    /// it later (e.g. in <c>Awake</c>) simply replaces this default.</item>
    /// <item>Disposes every live analyzer on <c>Application.quitting</c>
    /// (<see cref="MecariRuntime.ShutdownAll"/>).</item>
    /// </list>
    /// Nothing here touches the network.
    /// </summary>
    public static class MecariUnityBootstrap
    {
        /// <summary>Sub-directory of <c>Application.persistentDataPath</c> used for the model cache.</summary>
        public const string CacheFolderName = "uMecari";

        /// <summary>The cache directory the bootstrap uses on this platform.</summary>
        public static string DefaultCacheDirectory => Path.Combine(Application.persistentDataPath, CacheFolderName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            MecariMainThread.Capture();
            InstallDefaultManager();

            // Idempotent with "Enter Play Mode Options" (no domain reload): never subscribe twice.
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        /// <summary>
        /// Installs the platform default manager. Returns false when the application assigned
        /// <see cref="MecariModelManager.Default"/> explicitly. Call from the main thread.
        /// </summary>
        public static bool InstallDefaultManager()
        {
            var manager = new MecariModelManager(DefaultCacheDirectory, new UnityWebRequestModelDownloader());
            return MecariModelManager.SetPlatformDefault(manager);
        }

        private static void OnQuitting()
        {
            MecariRuntime.ShutdownAll();
        }
    }
}
