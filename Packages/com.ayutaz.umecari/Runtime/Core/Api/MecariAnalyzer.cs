#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UMecari.Backend;
using UMecari.Json;

namespace UMecari
{
    /// <summary>
    /// A loaded Mecari model. Thread-safe: <see cref="Analyze"/> may be called from many threads
    /// at once. Dispose releases the native engine once in-flight calls have returned; later
    /// calls throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    public sealed class MecariAnalyzer : IDisposable
    {
        private readonly IMecariEngineHandle _engine;
        private readonly bool _keepRawJson;
        private readonly int _defaultMaxConcurrency;
        private int _disposed;

        private MecariAnalyzer(IMecariBackend backend, IMecariEngineHandle engine, MecariModelInfo info, MecariSettings settings)
        {
            Backend = backend;
            _engine = engine;
            ModelInfo = info;
            _keepRawJson = settings.KeepRawJson;
            _defaultMaxConcurrency = settings.DefaultMaxConcurrency > 0 ? settings.DefaultMaxConcurrency : Environment.ProcessorCount;
            MecariRuntime.Register(this);
        }

        /// <summary>Model information (engine info + catalog metadata when known).</summary>
        public MecariModelInfo ModelInfo { get; }

        /// <summary>The backend that runs this analyzer.</summary>
        public IMecariBackend Backend { get; }

        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        // ---- creation ----------------------------------------------------------------------

        /// <summary>
        /// Ensures an official model is cached (downloading and verifying it when needed via
        /// <c>settings.ModelManager ?? MecariModelManager.Default</c>), then loads it on a
        /// background thread.
        /// </summary>
        public static async Task<MecariAnalyzer> CreateAsync(MecariModel model, MecariSettings? settings = null, IProgress<MecariDownloadProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            settings ??= new MecariSettings();
            var manager = settings.ModelManager ?? MecariModelManager.Default;
            string path = await manager.EnsureModelAsync(model, progress, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var spec = manager.GetSpec(model);
            var s = settings;
            return await Task.Run(() =>
            {
                byte[] bytes = ReadModelFile(path);
                cancellationToken.ThrowIfCancellationRequested();
                return CreateCore(bytes, s, spec.Name, spec.Release, spec.Sha256, path);
            }, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Loads a model file (<c>.bin.xz</c> or <c>.bin</c>) on a background thread.</summary>
        public static Task<MecariAnalyzer> CreateFromFileAsync(string path, MecariSettings? settings = null, CancellationToken cancellationToken = default)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.Run(() =>
            {
                byte[] bytes = ReadModelFile(path);
                cancellationToken.ThrowIfCancellationRequested();
                return CreateCore(bytes, settings ?? new MecariSettings(), GuessModelName(path), null, null, path);
            }, cancellationToken);
        }

        /// <summary>Loads a model file synchronously (blocks; prefer <see cref="CreateFromFileAsync"/> on the main thread).</summary>
        public static MecariAnalyzer CreateFromFile(string path, MecariSettings? settings = null)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            byte[] bytes = ReadModelFile(path);
            return CreateCore(bytes, settings ?? new MecariSettings(), GuessModelName(path), null, null, path);
        }

        /// <summary>Creates an analyzer from model bytes (copied by the backend).</summary>
        public static MecariAnalyzer CreateFromBytes(byte[] modelBytes, MecariSettings? settings = null, string? modelName = null)
        {
            if (modelBytes == null) throw new ArgumentNullException(nameof(modelBytes));
            return CreateCore(modelBytes, settings ?? new MecariSettings(), modelName, null, null, null);
        }

        /// <summary>Creates an analyzer from model bytes (copied by the backend).</summary>
        public static MecariAnalyzer CreateFromBytes(ReadOnlySpan<byte> modelBytes, MecariSettings? settings = null, string? modelName = null)
        {
            return CreateCore(modelBytes, settings ?? new MecariSettings(), modelName, null, null, null);
        }

        private static MecariAnalyzer CreateCore(ReadOnlySpan<byte> bytes, MecariSettings settings, string? name, string? release, string? sha256, string? path)
        {
            var backend = settings.Backend ?? MecariBackends.Default;
            var engine = backend.CreateEngine(bytes, settings.MaxDecompressedBytes);
            try
            {
                var info = MecariJsonParser.ParseEngineInfo(engine.InfoJson);
                var modelInfo = new MecariModelInfo(name, release, sha256, path, info.PronType, info.ModelKind, info.HasPitchAccent);
                return new MecariAnalyzer(backend, engine, modelInfo, settings);
            }
            catch
            {
                engine.Dispose();
                throw;
            }
        }

        private static byte[] ReadModelFile(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (FileNotFoundException e)
            {
                throw new MecariModelException($"Model file not found: {path}", MecariModelErrorKind.NotFound, e);
            }
            catch (DirectoryNotFoundException e)
            {
                throw new MecariModelException($"Model file not found: {path}", MecariModelErrorKind.NotFound, e);
            }
        }

        /// <summary>"…/mecari_prons_pitch.bin.xz" → "prons_pitch" when it is an official model name.</summary>
        internal static string? GuessModelName(string path)
        {
            string file = Path.GetFileName(path);
            if (file.EndsWith(".xz", StringComparison.OrdinalIgnoreCase)) file = file.Substring(0, file.Length - 3);
            if (file.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) file = file.Substring(0, file.Length - 4);
            if (file.StartsWith("mecari_", StringComparison.Ordinal)) file = file.Substring("mecari_".Length);
            return MecariModelCatalog.TryParseName(file, out _) ? file : null;
        }

        // ---- analysis ----------------------------------------------------------------------

        /// <summary>Analyzes <paramref name="text"/> synchronously on the calling thread.</summary>
        /// <exception cref="MecariAnalysisException">The native library rejected the input or returned inconsistent data.</exception>
        public MecariAnalysisResult Analyze(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            ThrowIfDisposed();
            string json = _engine.AnalyzeJson(text);
            return MecariJsonParser.ParseAnalysis(json, text, Backend, ModelInfo, _keepRawJson);
        }

        /// <summary>
        /// Analyzes on a thread-pool thread. Cancellation is checked before the native call starts;
        /// a native call that is already running cannot be interrupted and runs to completion
        /// (its result is then discarded if the token was cancelled).
        /// </summary>
        public Task<MecariAnalysisResult> AnalyzeAsync(string text, CancellationToken cancellationToken = default)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            ThrowIfDisposed();
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<MecariAnalysisResult>(cancellationToken);
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Analyze(text);
            }, cancellationToken);
        }

        /// <summary>
        /// Analyzes many texts with bounded concurrency. Results keep the input order. On
        /// cancellation no new items are started, running items finish, and the task is cancelled.
        /// If an item fails, no new items are started and the first failure is thrown.
        /// </summary>
        /// <param name="maxConcurrency">0 = <see cref="MecariSettings.DefaultMaxConcurrency"/>.</param>
        public async Task<IReadOnlyList<MecariAnalysisResult>> AnalyzeBatchAsync(IEnumerable<string> texts, int maxConcurrency = 0, IProgress<MecariBatchProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            if (maxConcurrency < 0) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));
            ThrowIfDisposed();
            var items = new List<string>(texts);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] == null) throw new ArgumentException($"texts[{i}] is null.", nameof(texts));
            }
            int total = items.Count;
            var results = new MecariAnalysisResult[total];
            if (total == 0) return results;

            int limit = maxConcurrency > 0 ? maxConcurrency : _defaultMaxConcurrency;
            if (limit > total) limit = total;
            int completed = 0;

            using (var failed = new CancellationTokenSource())
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, failed.Token))
            using (var sem = new SemaphoreSlim(limit, limit))
            {
                var running = new List<Task>(total);
                Exception? scheduleError = null;
                try
                {
                    for (int i = 0; i < total; i++)
                    {
                        await sem.WaitAsync(linked.Token).ConfigureAwait(false);
                        int index = i;
                        running.Add(Task.Run(() =>
                        {
                            try
                            {
                                results[index] = Analyze(items[index]);
                                int done = Interlocked.Increment(ref completed);
                                progress?.Report(new MecariBatchProgress(done, total));
                            }
                            catch
                            {
                                failed.Cancel();
                                throw;
                            }
                            finally
                            {
                                sem.Release();
                            }
                        }));
                    }
                }
                catch (OperationCanceledException e)
                {
                    scheduleError = e;
                }

                // Always wait for started items so nothing touches the analyzer after we return.
                try
                {
                    await Task.WhenAll(running).ConfigureAwait(false);
                }
                catch
                {
                    // Prefer the first item failure over cancellation.
                    foreach (var t in running)
                    {
                        if (t.IsFaulted && t.Exception != null)
                        {
                            var inner = t.Exception.InnerExceptions.Count == 1 ? t.Exception.InnerException! : t.Exception;
                            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(inner).Throw();
                        }
                    }
                    throw;
                }
                if (scheduleError != null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw scheduleError;
                }
            }
            return results;
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MecariAnalyzer));
        }

        /// <summary>
        /// Releases the engine. Safe to call more than once and while other threads are
        /// analyzing: the native engine is destroyed after the last in-flight call returns.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _engine.Dispose(); }
            finally { MecariRuntime.Unregister(this); }
        }

        public override string ToString() => $"MecariAnalyzer({ModelInfo}, backend={Backend.Name}{(IsDisposed ? ", disposed" : "")})";
    }
}
