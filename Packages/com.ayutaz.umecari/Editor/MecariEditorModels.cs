using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    /// <summary>
    /// Editor-wide model manager shared by the uMecari editor windows.
    /// The cache directory is the same as the runtime default
    /// (<c>Application.persistentDataPath/uMecari</c>), so models downloaded in the
    /// editor are reused in Play Mode and vice versa.
    /// </summary>
    internal static class MecariEditorModels
    {
        internal const string OfflineModePrefKey = "UMecari.Editor.OfflineMode";
        internal const string CacheFolderName = "uMecari";

        static MecariModelManager s_manager;

        /// <summary>
        /// Cache directory used by the editor. Must be read on the main thread the first
        /// time (Application.persistentDataPath is main-thread only).
        /// </summary>
        public static string CacheDirectory => Path.Combine(Application.persistentDataPath, CacheFolderName);

        /// <summary>The shared manager. Created lazily on first access (main thread).</summary>
        public static MecariModelManager Manager
        {
            get
            {
                if (s_manager == null)
                {
                    // No ready-made editor factory is exposed by the Unity layer (contract:
                    // MecariModelManager(string cacheDirectory, IMecariModelDownloader? downloader)),
                    // so construct one with the Core default downloader.
                    var manager = new MecariModelManager(CacheDirectory);
                    if (EditorPrefs.GetBool(OfflineModePrefKey, false))
                    {
                        manager.OfflineMode = true;
                    }
                    s_manager = manager;
                }
                return s_manager;
            }
        }

        /// <summary>Offline mode persisted in EditorPrefs and applied to <see cref="Manager"/>.</summary>
        public static bool OfflineMode
        {
            get => Manager.OfflineMode;
            set
            {
                EditorPrefs.SetBool(OfflineModePrefKey, value);
                Manager.OfflineMode = value;
            }
        }

        /// <summary>Settings for an analyzer created by an editor window.</summary>
        public static MecariSettings CreateSettings(bool keepRawJson)
        {
            // Backend stays null = MecariBackends.Default. MockBackend is never selected here.
            return new MecariSettings
            {
                KeepRawJson = keepRawJson,
                ModelManager = Manager,
            };
        }

        /// <summary>Human readable text for an exception (unwraps aggregate / type-init wrappers).</summary>
        public static string Describe(Exception e)
        {
            if (e == null) return string.Empty;
            e = Unwrap(e);
            if (e is OperationCanceledException) return "Cancelled.";
            return $"{e.GetType().Name}: {e.Message}";
        }

        public static Exception Unwrap(Exception e)
        {
            while (true)
            {
                if (e is AggregateException agg && agg.InnerExceptions.Count == 1)
                {
                    e = agg.InnerExceptions[0];
                    continue;
                }
                if (e is TypeInitializationException tie && tie.InnerException != null)
                {
                    e = tie.InnerException;
                    continue;
                }
                if (e is System.Reflection.TargetInvocationException tia && tia.InnerException != null)
                {
                    e = tia.InnerException;
                    continue;
                }
                return e;
            }
        }

        /// <summary>One-line progress text for a download.</summary>
        public static string FormatProgress(MecariDownloadProgress p)
        {
            if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0)
            {
                return $"{EditorUtility.FormatBytes(p.BytesReceived)} / {EditorUtility.FormatBytes(p.TotalBytes.Value)}";
            }
            return EditorUtility.FormatBytes(p.BytesReceived);
        }

        public static float ProgressFraction(MecariDownloadProgress p)
        {
            if (p.Fraction.HasValue) return Mathf.Clamp01((float)p.Fraction.Value);
            if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0) return Mathf.Clamp01((float)((double)p.BytesReceived / p.TotalBytes.Value));
            return 0f;
        }
    }

    /// <summary>
    /// Thread-safe IProgress that only keeps the latest value. The owning window polls it
    /// from Update/OnGUI, so worker threads never touch Unity APIs.
    /// </summary>
    internal sealed class LatestProgress<T> : IProgress<T> where T : struct
    {
        readonly object _gate = new object();
        T _value;
        bool _hasValue;
        int _version;

        public void Report(T value)
        {
            lock (_gate)
            {
                _value = value;
                _hasValue = true;
                _version++;
            }
        }

        public bool TryGet(out T value)
        {
            lock (_gate)
            {
                value = _value;
                return _hasValue;
            }
        }

        /// <summary>Incremented on every report; lets the window repaint only on change.</summary>
        public int Version => Volatile.Read(ref _version);
    }
}
