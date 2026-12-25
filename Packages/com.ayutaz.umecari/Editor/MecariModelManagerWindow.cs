using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    /// <summary>
    /// Tools > uMecari > Model Manager: download, verify, delete and locate the official
    /// Mecari model files in the editor cache (<c>persistentDataPath/uMecari</c>).
    /// </summary>
    public sealed class MecariModelManagerWindow : EditorWindow
    {
        sealed class RowState
        {
            public bool Busy;
            public string Operation;
            public CancellationTokenSource Cts;
            public LatestProgress<MecariDownloadProgress> Progress;
            public int SeenVersion;
            public string Message;
            public MessageType MessageType;
        }

        readonly Dictionary<MecariModel, RowState> _rows = new Dictionary<MecariModel, RowState>();
        Vector2 _scroll;
        string _globalError;
        CancellationTokenSource _optional;

        // Bumped when the window is disabled so that late continuations do nothing.
        int _generation;

        [MenuItem("Tools/uMecari/Model Manager")]
        public static void Open()
        {
            var window = GetWindow<MecariModelManagerWindow>();
            window.titleContent = new GUIContent("uMecari Models");
            window.minSize = new Vector2(520, 300);
            window.Show();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("uMecari Models");
        }

        void OnDisable()
        {
            _generation++;
            _optional?.Cancel();
            foreach (var row in _rows.Values)
            {
                CancelRow(row);
            }
            _rows.Clear();
        }

        void Update()
        {
            // Poll download progress reported from worker threads.
            bool repaint = false;
            foreach (var row in _rows.Values)
            {
                if (row.Busy && row.Progress != null && row.Progress.Version != row.SeenVersion)
                {
                    row.SeenVersion = row.Progress.Version;
                    repaint = true;
                }
            }
            if (repaint) Repaint();
        }

        RowState GetRow(MecariModel model)
        {
            if (!_rows.TryGetValue(model, out var row))
            {
                row = new RowState();
                _rows[model] = row;
            }
            return row;
        }

        static void CancelRow(RowState row)
        {
            try
            {
                row.Cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already finished.
            }
        }

        void OnGUI()
        {
            MecariModelManager manager;
            try
            {
                manager = MecariEditorModels.Manager;
            }
            catch (Exception e)
            {
                EditorGUILayout.HelpBox("Failed to create the model manager: " + MecariEditorModels.Describe(e), MessageType.Error);
                return;
            }

            DrawToolbar(manager);

            if (!string.IsNullOrEmpty(_globalError))
            {
                EditorGUILayout.HelpBox(_globalError, MessageType.Error);
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            IReadOnlyList<MecariModelSpec> specs = null;
            try
            {
                specs = MecariModelCatalog.All;
            }
            catch (Exception e)
            {
                EditorGUILayout.HelpBox("Failed to read the model catalog: " + MecariEditorModels.Describe(e), MessageType.Error);
            }

            if (specs != null)
            {
                foreach (var spec in specs)
                {
                    DrawRow(manager, spec);
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Extended native library only • optional data", EditorStyles.boldLabel);
            foreach (MecariOptionalModel item in Enum.GetValues(typeof(MecariOptionalModel)))
            {
                using var row = new EditorGUILayout.HorizontalScope();
                string path = MecariOptionalModels.PathFor(item, manager);
                EditorGUILayout.LabelField(Path.GetFileName(path));
                using var disabled = new EditorGUI.DisabledScope(_optional != null);
                if (GUILayout.Button(File.Exists(path) ? "Verify / repair" : "Download")) DownloadOptional(item, manager);
                if (File.Exists(path) && GUILayout.Button("Delete") &&
                    EditorUtility.DisplayDialog("Delete cached file?", Path.GetFileName(path), "Delete", "Cancel"))
                    MecariOptionalModels.Delete(item, manager);
            }
            if (_optional != null && GUILayout.Button("Cancel download")) _optional.Cancel();
            if (GUILayout.Button("Open Scenario")) ScenarioWindow.Open();
            MecariNativeStatus.DrawSection();

            EditorGUILayout.EndScrollView();
        }

        async void DownloadOptional(MecariOptionalModel item, MecariModelManager manager)
        {
            using var cancel = new CancellationTokenSource();
            _optional = cancel;
            _globalError = null;
            try { await MecariOptionalModels.EnsureAsync(item, manager, cancel.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { _globalError = e.Message; }
            finally { _optional = null; if (this) Repaint(); }
        }

        void DrawToolbar(MecariModelManager manager)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Model release", MecariModelCatalog.Release);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel("Cache folder");
                    EditorGUILayout.SelectableLabel(manager.CacheDirectory, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                    if (GUILayout.Button("Open", GUILayout.Width(60)))
                    {
                        OpenCacheFolder(manager.CacheDirectory);
                        GUIUtility.ExitGUI();
                    }
                }

                EditorGUI.BeginChangeCheck();
                bool offline = EditorGUILayout.Toggle(
                    new GUIContent("Offline mode", "When enabled, models are never downloaded; only cached files are used. Persisted in EditorPrefs."),
                    manager.OfflineMode);
                if (EditorGUI.EndChangeCheck())
                {
                    MecariEditorModels.OfflineMode = offline;
                    GUIUtility.ExitGUI();
                }
            }
        }

        void DrawRow(MecariModelManager manager, MecariModelSpec spec)
        {
            var model = spec.Model;
            var row = GetRow(model);

            bool cached = false;
            string path = null;
            string stateError = null;
            try
            {
                path = manager.GetModelPath(model);
                cached = manager.IsCached(model);
            }
            catch (Exception e)
            {
                stateError = MecariEditorModels.Describe(e);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"{spec.Name}  ({model})", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(spec.IsRequired ? "required" : "optional", EditorStyles.miniLabel);
                    var prev = GUI.color;
                    GUI.color = cached ? new Color(0.55f, 1f, 0.55f) : new Color(1f, 0.8f, 0.5f);
                    GUILayout.Label(cached ? "Cached" : "Not downloaded", EditorStyles.miniBoldLabel);
                    GUI.color = prev;
                }

                EditorGUILayout.LabelField("File", spec.FileName);
                EditorGUILayout.LabelField("Size", EditorUtility.FormatBytes(spec.SizeBytes));
                EditorGUILayout.LabelField("Release", $"{spec.Release}");
                EditorGUILayout.LabelField("Kind", $"{spec.PronType}, pitch accent: {(spec.HasPitchAccent ? "yes" : "no")}");
                DrawSelectable("SHA256", $"{spec.Sha256}");
                DrawSelectable("Path", path ?? "(unknown)");
                if (stateError != null)
                {
                    EditorGUILayout.HelpBox(stateError, MessageType.Error);
                }

                if (row.Busy)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        float fraction = 0f;
                        string text = row.Operation ?? "Working...";
                        if (row.Progress != null && row.Progress.TryGet(out var p))
                        {
                            fraction = MecariEditorModels.ProgressFraction(p);
                            text = $"{row.Operation}  {MecariEditorModels.FormatProgress(p)}";
                        }
                        var rect = GUILayoutUtility.GetRect(100, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                        EditorGUI.ProgressBar(rect, fraction, text);
                        using (new EditorGUI.DisabledScope(row.Cts == null || row.Cts.IsCancellationRequested))
                        {
                            if (GUILayout.Button("Cancel", GUILayout.Width(70)))
                            {
                                CancelRow(row);
                            }
                        }
                    }
                }
                else
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(manager.OfflineMode))
                        {
                            var label = new GUIContent(cached ? "Re-download" : "Download",
                                manager.OfflineMode ? "Disabled in offline mode." : spec.Url?.ToString());
                            if (GUILayout.Button(label))
                            {
                                StartDownload(manager, spec, force: cached);
                                // Row switches to the progress bar; avoid an IMGUI layout mismatch.
                                GUIUtility.ExitGUI();
                            }
                        }
                        using (new EditorGUI.DisabledScope(!cached))
                        {
                            if (GUILayout.Button("Verify SHA256"))
                            {
                                StartVerify(manager, spec);
                                GUIUtility.ExitGUI();
                            }
                            if (GUILayout.Button("Delete"))
                            {
                                DeleteModel(manager, spec);
                            }
                        }
                        if (GUILayout.Button("Reveal in Finder"))
                        {
                            Reveal(path, manager.CacheDirectory);
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                if (!string.IsNullOrEmpty(row.Message))
                {
                    EditorGUILayout.HelpBox(row.Message, row.MessageType);
                }
            }
        }

        static void DrawSelectable(string label, string value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                EditorGUILayout.SelectableLabel(value ?? string.Empty, EditorStyles.miniLabel, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
        }

        // ------------------------------------------------------------------ operations

        async void StartDownload(MecariModelManager manager, MecariModelSpec spec, bool force)
        {
            var row = GetRow(spec.Model);
            if (row.Busy) return;
            int generation = _generation;
            var cts = new CancellationTokenSource();
            row.Busy = true;
            row.Operation = force ? "Re-downloading" : "Downloading";
            row.Cts = cts;
            row.Progress = new LatestProgress<MecariDownloadProgress>();
            row.SeenVersion = 0;
            row.Message = null;
            try
            {
                // Runs on the main thread's synchronization context: the downloader may
                // rely on main-thread APIs. Progress is polled in Update().
                string file = await manager.DownloadAsync(spec.Model, force, row.Progress, cts.Token);
                if (generation != _generation) return;
                row.Message = "Downloaded: " + file;
                row.MessageType = MessageType.Info;
            }
            catch (Exception e)
            {
                if (generation != _generation) return;
                var inner = MecariEditorModels.Unwrap(e);
                row.Message = inner is OperationCanceledException ? "Download cancelled." : "Download failed: " + MecariEditorModels.Describe(inner);
                row.MessageType = inner is OperationCanceledException ? MessageType.Warning : MessageType.Error;
            }
            finally
            {
                cts.Dispose();
                if (generation == _generation)
                {
                    row.Busy = false;
                    row.Cts = null;
                    row.Progress = null;
                    if (this != null) Repaint();
                }
            }
        }

        async void StartVerify(MecariModelManager manager, MecariModelSpec spec)
        {
            var row = GetRow(spec.Model);
            if (row.Busy) return;
            int generation = _generation;
            var cts = new CancellationTokenSource();
            row.Busy = true;
            row.Operation = "Verifying SHA256";
            row.Cts = cts;
            row.Progress = null;
            row.Message = null;
            try
            {
                var token = cts.Token;
                // Hashing tens of MB: keep it off the main thread.
                bool ok = await Task.Run(() => manager.VerifyAsync(spec.Model, token), token);
                if (generation != _generation) return;
                row.Message = ok ? "SHA256 OK (" + spec.Sha256 + ")" : "SHA256 MISMATCH: the cached file does not match the catalog. Re-download it.";
                row.MessageType = ok ? MessageType.Info : MessageType.Error;
            }
            catch (Exception e)
            {
                if (generation != _generation) return;
                var inner = MecariEditorModels.Unwrap(e);
                row.Message = inner is OperationCanceledException ? "Verification cancelled." : "Verification failed: " + MecariEditorModels.Describe(inner);
                row.MessageType = inner is OperationCanceledException ? MessageType.Warning : MessageType.Error;
            }
            finally
            {
                cts.Dispose();
                if (generation == _generation)
                {
                    row.Busy = false;
                    row.Cts = null;
                    if (this != null) Repaint();
                }
            }
        }

        void DeleteModel(MecariModelManager manager, MecariModelSpec spec)
        {
            var row = GetRow(spec.Model);
            if (row.Busy) return;
            if (!EditorUtility.DisplayDialog(
                    "Delete model",
                    $"Delete the cached model file '{spec.FileName}'?\n\nAnalyzers that are already loaded keep working; the file will be downloaded again when needed.",
                    "Delete", "Cancel"))
            {
                return;
            }
            try
            {
                // Never wait for the model lock on the main thread: a download that holds it may need
                // the main thread (UnityWebRequest) to finish, which would deadlock the Editor.
                bool deleted = manager.Delete(spec.Model, TimeSpan.Zero);
                row.Message = deleted ? "Deleted." : "Nothing to delete.";
                row.MessageType = MessageType.Info;
            }
            catch (MecariModelException e) when (e.Kind == MecariModelErrorKind.Busy)
            {
                row.Message = "The model is in use (being downloaded or verified by another caller or process). Try again when it has finished.";
                row.MessageType = MessageType.Warning;
            }
            catch (Exception e)
            {
                row.Message = "Delete failed: " + MecariEditorModels.Describe(e);
                row.MessageType = MessageType.Error;
            }
            // DisplayDialog breaks the current IMGUI layout; leave this event cleanly.
            GUIUtility.ExitGUI();
        }

        void Reveal(string path, string cacheDirectory)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    EditorUtility.RevealInFinder(path);
                }
                else
                {
                    Directory.CreateDirectory(cacheDirectory);
                    EditorUtility.RevealInFinder(cacheDirectory);
                }
            }
            catch (Exception e)
            {
                _globalError = "Reveal failed: " + MecariEditorModels.Describe(e);
            }
        }

        void OpenCacheFolder(string cacheDirectory)
        {
            try
            {
                Directory.CreateDirectory(cacheDirectory);
                Application.OpenURL(new Uri(Path.GetFullPath(cacheDirectory)).AbsoluteUri);
                _globalError = null;
            }
            catch (Exception e)
            {
                _globalError = "Could not open the cache folder: " + MecariEditorModels.Describe(e);
            }
        }
    }
}
