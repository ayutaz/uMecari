#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari.Unity
{
    /// <summary>Unity convenience factories for <see cref="MecariAnalyzer"/>.</summary>
    public static class MecariUnityAnalyzer
    {
        /// <summary>
        /// Creates an analyzer from a model shipped in StreamingAssets, e.g.
        /// <c>"uMecari/mecari_prons_pitch.bin.xz"</c>. On Editor/Standalone/iOS the file is loaded
        /// directly from disk; on Android/WebGL its bytes are fetched with UnityWebRequest and
        /// passed to <see cref="MecariAnalyzer.CreateFromBytes(byte[], MecariSettings?, string?)"/>.
        /// When the file name matches an official model, the analyzer is labelled with its catalog name.
        /// </summary>
        public static async Task<MecariAnalyzer> CreateFromStreamingAssetsAsync(string relativePath, MecariSettings? settings = null, CancellationToken cancellationToken = default)
        {
            if (!MecariStreamingAssets.RequiresWebRequest)
            {
                string path = await MecariStreamingAssets.GetFilePathAsync(relativePath, null, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
                return await MecariAnalyzer.CreateFromFileAsync(path, settings, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            }

            byte[] bytes = await MecariStreamingAssets.LoadBytesAsync(relativePath, null, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
            string? name = MecariModelCatalog.TryGetByFileName(relativePath, out var spec) ? spec.Name : null;
            return await CreateFromBytesAsync(bytes, settings, name, cancellationToken).ConfigureAwait(MecariMainThread.ContinueOnCapturedContext);
        }

        /// <summary>
        /// Creates an analyzer from model bytes obtained elsewhere (Addressables, AssetBundles,
        /// a <c>TextAsset</c> with a <c>.bytes</c> extension, your own server). The heavy native
        /// load runs on a worker thread except on WebGL, which has no threads.
        /// </summary>
        public static Task<MecariAnalyzer> CreateFromBytesAsync(byte[] modelBytes, MecariSettings? settings = null, string? modelName = null, CancellationToken cancellationToken = default)
        {
            if (modelBytes is null) throw new ArgumentNullException(nameof(modelBytes));
            cancellationToken.ThrowIfCancellationRequested();
            // Captures the shutdown generation here (not on the worker) and runs inline on WebGL.
            return MecariAnalyzer.CreateFromBytesOnWorker(modelBytes, settings, modelName, cancellationToken);
        }
    }
}
