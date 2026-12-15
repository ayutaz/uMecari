using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Backend;
using UnityEngine;

namespace UMecari.Tests
{
    /// <summary>
    /// Shared helpers for the runtime tests: locating real model files, creating the
    /// native backend (or ignoring the test when it is unavailable) and waiting on
    /// tasks from [UnityTest] coroutines without blocking the main thread.
    /// </summary>
    internal static class TestModels
    {
        /// <summary>Environment variable that points to a directory holding the model files.</summary>
        public const string ModelDirEnvVar = "UMECARI_TEST_MODEL_DIR";

        /// <summary>Default timeout used by <see cref="WaitForTask"/>.</summary>
        public const float DefaultTimeoutSeconds = 30f;

        /// <summary>Command-line argument (used by CI: <c>-umecariTestModelDir &lt;dir&gt;</c>) that points to the model directory.</summary>
        public const string ModelDirArg = "-umecariTestModelDir";

        /// <summary>
        /// Directory searched for model files, in priority order: the <c>-umecariTestModelDir</c>
        /// command-line argument, the <c>UMECARI_TEST_MODEL_DIR</c> environment variable, then
        /// <c>Application.persistentDataPath/uMecari</c> (the runtime model cache).
        /// </summary>
        public static string ModelDirectory
        {
            get
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == ModelDirArg && !string.IsNullOrEmpty(args[i + 1])) return args[i + 1];
                }

                string fromEnv = Environment.GetEnvironmentVariable(ModelDirEnvVar);
                if (!string.IsNullOrEmpty(fromEnv)) return fromEnv;
                return Path.Combine(Application.persistentDataPath, "uMecari");
            }
        }

        /// <summary>
        /// Returns true when the model file of <paramref name="model"/> exists in
        /// <see cref="ModelDirectory"/>, either flat (<c>&lt;dir&gt;/&lt;file&gt;</c>) or in the
        /// MecariModelManager cache layout (<c>&lt;dir&gt;/&lt;release&gt;/&lt;file&gt;</c>).
        /// On failure <paramref name="path"/> holds the flat candidate (for messages).
        /// </summary>
        public static bool TryGetModelPath(MecariModel model, out string path)
        {
            MecariModelSpec spec = MecariModelCatalog.Get(model);
            string dir = ModelDirectory;

            string cached = Path.Combine(dir, spec.Release, spec.FileName);
            if (File.Exists(cached))
            {
                path = cached;
                return true;
            }

            path = Path.Combine(dir, spec.FileName);
            return File.Exists(path);
        }

        /// <summary>
        /// Returns the native (P/Invoke) backend, or calls Assert.Ignore when the native
        /// library cannot be loaded on this platform / machine.
        /// </summary>
        public static IMecariBackend TryCreateNativeBackendOrIgnore()
        {
            IMecariBackend backend;
            try
            {
                // MecariBackends.Native throws MecariNativeException on WebGL (no native backend).
                backend = MecariBackends.Native;
                // Touch the native library so a missing / broken binary surfaces here.
                uint abi = backend.AbiVersion;
                if (abi == 0) Assert.Ignore("uMecari native library reported ABI version 0.");
            }
            catch (Exception e) when (IsNativeUnavailable(e))
            {
                Assert.Ignore($"uMecari native library is not available: {e.GetType().Name}: {e.Message}");
                throw; // unreachable: Assert.Ignore always throws
            }

            if (!backend.IsRealInference)
            {
                Assert.Ignore($"Backend '{backend.Name}' does not perform real inference.");
            }
            return backend;
        }

        /// <summary>
        /// Creates an analyzer on the native backend for <paramref name="model"/>, or calls
        /// Assert.Ignore when the native library or the model file is missing.
        /// </summary>
        public static MecariAnalyzer CreateNativeAnalyzerOrIgnore(MecariModel model)
        {
            IMecariBackend backend = TryCreateNativeBackendOrIgnore();
            if (!TryGetModelPath(model, out string path))
            {
                Assert.Ignore($"Model '{model}' not found at '{path}'. Pass {ModelDirArg} <dir>, set {ModelDirEnvVar}, or download the model first.");
            }

            try
            {
                return MecariAnalyzer.CreateFromFile(path, new MecariSettings { Backend = backend });
            }
            catch (Exception e) when (IsNativeUnavailable(e))
            {
                Assert.Ignore($"uMecari native library is not available: {e.GetType().Name}: {e.Message}");
                throw; // unreachable
            }
        }

        /// <summary>True for exceptions that mean "the native library is not usable here".</summary>
        public static bool IsNativeUnavailable(Exception e)
        {
            for (Exception cur = e; cur != null; cur = cur.InnerException)
            {
                if (cur is MecariNativeException
                    || cur is DllNotFoundException
                    || cur is EntryPointNotFoundException
                    || cur is BadImageFormatException)
                {
                    return true;
                }
                if (!(cur is TypeInitializationException) && !(cur is AggregateException))
                {
                    return false;
                }
            }
            return false;
        }

        /// <summary>
        /// Coroutine that yields one frame at a time until <paramref name="task"/> completes.
        /// Fails the test on timeout. Never calls Task.Wait (which could deadlock the main thread).
        /// </summary>
        public static IEnumerator WaitForTask(Task task, float timeoutSeconds = DefaultTimeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                if (sw.Elapsed.TotalSeconds > timeoutSeconds)
                {
                    Assert.Fail($"Task did not complete within {timeoutSeconds} s.");
                }
                yield return null;
            }
        }

        /// <summary>Unwraps the exception of a faulted task (first inner exception).</summary>
        public static Exception GetTaskException(Task task)
        {
            if (task.IsCanceled) return new OperationCanceledException();
            AggregateException agg = task.Exception;
            if (agg == null) return null;
            return agg.InnerExceptions.Count == 1 ? agg.InnerExceptions[0] : agg;
        }
    }
}
