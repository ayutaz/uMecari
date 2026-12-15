using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UMecari;
using UnityEngine;
using UnityEngine.Networking;

namespace UMecari.Samples.Offline
{
    /// <summary>
    /// Offline demo: loads <c>StreamingAssets/uMecari/mecari_prons_pitch.bin.xz</c> that ships with
    /// the app and never touches the network. Create an empty GameObject and add this component.
    ///
    /// Loading from a file or from bytes bypasses <see cref="MecariModelManager"/> completely (no
    /// catalog lookup, no download, no cache), so <see cref="MecariModelManager.OfflineMode"/> does
    /// not need to be set. OfflineMode only matters for <see cref="MecariAnalyzer.CreateAsync"/>,
    /// where it turns a missing cache entry into an error instead of a download.
    /// </summary>
    [AddComponentMenu("uMecari/Samples/Offline Demo Sample")]
    public sealed class OfflineDemoSample : MonoBehaviour
    {
        const string FolderName = "uMecari";

        [Tooltip("File name inside StreamingAssets/uMecari/.")]
        [SerializeField] string modelFileName = "mecari_prons_pitch.bin.xz";

        [Tooltip("Check the file size and SHA256 against MecariModelCatalog before loading (detects truncated/corrupted copies).")]
        [SerializeField] bool verifySha256 = true;

        [Tooltip("Optional font with Japanese glyphs. The IMGUI default font may not render Japanese on every platform.")]
        [SerializeField] Font japaneseFont = null;

        [Tooltip("UI scale. 0 = automatic (based on Screen.dpi).")]
        [SerializeField, Range(0f, 4f)] float uiScale = 0f;

        [SerializeField, TextArea(2, 5)]
        string inputText = "ネットワークなしで読みとアクセントを推定します。";

        MecariAnalyzer _analyzer;
        readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        bool _busy;
        bool _destroyed;

        string _status = "";
        string _source = "";
        string _modelLabel = "";
        string _katakana = "";
        string _phrases = "";

        Vector2 _scroll;
        GUISkin _skin;

        /// <summary>
        /// Android: StreamingAssets is inside the APK/AAB (a "jar:file://" URL), so System.IO cannot
        /// open it. WebGL: StreamingAssets is an HTTP URL on the web server. On both, the bytes must be
        /// fetched with UnityWebRequest. Everywhere else (Editor, desktop, iOS) it is a normal
        /// directory and the file can be read directly.
        /// </summary>
        static bool StreamingAssetsIsUrl =>
            Application.platform == RuntimePlatform.Android ||
            Application.platform == RuntimePlatform.WebGLPlayer;

        // ------------------------------------------------------------------ lifecycle

        async void Start()
        {
            try
            {
                await LoadModelAsync();
                if (_analyzer != null) await AnalyzeAsync();
            }
            catch (OperationCanceledException) when (_destroyed)
            {
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        void OnDestroy()
        {
            _destroyed = true;
            _lifetimeCts.Cancel();

            // Never dispose the analyzer while a call on it is still running: the pending
            // operation disposes it in EndOperation() when it completes.
            MecariAnalyzer analyzer = _analyzer;
            _analyzer = null;
            if (!_busy)
            {
                analyzer?.Dispose();
                _lifetimeCts.Dispose();
            }

            if (_skin != null) Destroy(_skin);
        }

        void EndOperation(MecariAnalyzer used)
        {
            _busy = false;
            if (used != null && !ReferenceEquals(used, _analyzer)) used.Dispose();
            if (_destroyed) _lifetimeCts.Dispose();
        }

        // ------------------------------------------------------------------ loading

        async Task LoadModelAsync()
        {
            // NOTE: the uMecari Unity layer (UMecari.Runtime) has no StreamingAssets helper at the
            // time of writing. If one is added, it can replace this method; the logic below only
            // uses the public MecariAnalyzer API.
            CancellationToken ct = _lifetimeCts.Token;
            string path = Path.Combine(Application.streamingAssetsPath, FolderName, modelFileName);
            _source = path;

            _busy = true;
            MecariAnalyzer created = null;
            try
            {
                if (!StreamingAssetsIsUrl)
                {
                    // Editor / desktop / iOS: a plain file.
                    if (!File.Exists(path))
                    {
                        _status = "モデルファイルがありません / Model file not found.\n" +
                                  $"Copy {modelFileName} to Assets/StreamingAssets/{FolderName}/ (see README).";
                        return;
                    }

                    if (verifySha256 && TryGetCatalogSpec(out MecariModelSpec spec))
                    {
                        _status = "SHA256 を確認中 / Verifying SHA256...";
                        await Task.Run(() =>
                        {
                            using (FileStream fs = File.OpenRead(path)) Verify(fs, spec);
                        }, ct);
                    }

                    _status = "モデルを読み込み中 / Loading model from file (no network)...";
                    // Reads and decompresses on a background thread.
                    created = await MecariAnalyzer.CreateFromFileAsync(path, null, ct);
                }
                else
                {
                    // Android / WebGL: fetch the bytes with UnityWebRequest (local, no internet access).
                    _status = "StreamingAssets から読み込み中 / Reading StreamingAssets...";
                    string url = path.Contains("://") ? path : "file://" + path;
                    byte[] bytes = await ReadStreamingAssetAsync(url, ct);

                    bool hasSpec = TryGetCatalogSpec(out MecariModelSpec spec);
                    string modelName = hasSpec ? spec.Name : null;

                    if (Application.platform == RuntimePlatform.WebGLPlayer)
                    {
                        // WebGL has no threads: verify and create on the main thread (the page
                        // freezes briefly). Requires the uMecari WebGL backend.
                        if (verifySha256 && hasSpec) Verify(new MemoryStream(bytes, false), spec);
                        created = MecariAnalyzer.CreateFromBytes(bytes, null, modelName);
                    }
                    else
                    {
                        _status = "モデルを読み込み中 / Loading model (no network)...";
                        created = await Task.Run(() =>
                        {
                            if (verifySha256 && hasSpec) Verify(new MemoryStream(bytes, false), spec);
                            ct.ThrowIfCancellationRequested();
                            return MecariAnalyzer.CreateFromBytes(bytes, null, modelName);
                        }, ct);
                    }
                }

                if (_destroyed) return; // EndOperation disposes 'created'.
                _analyzer = created;
                _modelLabel = $"Model: {created.ModelInfo}   Backend: {created.Backend.Name}";
                _status = created.Backend.IsRealInference
                    ? "準備完了 (オフライン) / Ready (offline)"
                    : $"WARNING: backend '{created.Backend.Name}' is not real inference (test backend).";
            }
            finally
            {
                EndOperation(created);
            }
        }

        /// <summary>Catalog entry for the configured file name (official models only).</summary>
        bool TryGetCatalogSpec(out MecariModelSpec spec)
        {
            foreach (MecariModelSpec s in MecariModelCatalog.All)
            {
                if (string.Equals(s.FileName, modelFileName, StringComparison.OrdinalIgnoreCase))
                {
                    spec = s;
                    return true;
                }
            }
            spec = null;
            return false;
        }

        /// <summary>Throws when the stream does not match the catalog size/SHA256 (e.g. a Git LFS pointer or a truncated copy).</summary>
        static void Verify(Stream stream, MecariModelSpec spec)
        {
            if (stream.Length != spec.SizeBytes)
                throw new MecariModelException(
                    $"{spec.FileName}: {stream.Length} bytes, expected {spec.SizeBytes}", MecariModelErrorKind.IntegrityMismatch);
            string hash = MecariModelManager.ComputeSha256(stream);
            if (!string.Equals(hash, spec.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new MecariModelException(
                    $"{spec.FileName}: SHA256 {hash}, expected {spec.Sha256}", MecariModelErrorKind.IntegrityMismatch);
        }

        /// <summary>Reads a StreamingAssets URL with UnityWebRequest without blocking the main thread.</summary>
        static Task<byte[]> ReadStreamingAssetAsync(string url, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return Task.FromCanceled<byte[]>(ct);
            var tcs = new TaskCompletionSource<byte[]>();
            var request = UnityWebRequest.Get(url);
            // Cancellation is requested on the main thread (OnDestroy), where Abort() is allowed.
            CancellationTokenRegistration registration = ct.Register(() => request.Abort());
            UnityWebRequestAsyncOperation op = request.SendWebRequest();
            // 'completed' fires on the main thread (immediately if the request is already done).
            op.completed += _ =>
            {
                registration.Dispose();
                try
                {
                    if (ct.IsCancellationRequested)
                        tcs.TrySetCanceled(ct);
                    else if (request.result != UnityWebRequest.Result.Success)
                        tcs.TrySetException(new MecariModelException(
                            $"Could not read {url}: {request.error}", MecariModelErrorKind.NotFound));
                    else
                        tcs.TrySetResult(request.downloadHandler.data);
                }
                finally
                {
                    request.Dispose();
                }
            };
            return tcs.Task;
        }

        // ------------------------------------------------------------------ analysis

        async Task AnalyzeAsync()
        {
            MecariAnalyzer analyzer = _analyzer;
            if (_busy || analyzer == null || _destroyed) return;

            _busy = true;
            try
            {
                MecariAnalysisResult result = await analyzer.AnalyzeAsync(inputText ?? string.Empty, _lifetimeCts.Token);
                if (_destroyed) return;
                _katakana = MecariKana.ToKatakana(result.Pronunciation);
                var sb = new System.Text.StringBuilder();
                foreach (MecariAccentPhrase p in result.AccentPhrases)
                {
                    // AccentType null = unknown (never 0).
                    sb.Append(p.Text).Append(" [").Append(p.AccentType.HasValue ? p.AccentType.Value.ToString() : "?").Append("]  ");
                }
                _phrases = sb.ToString();
            }
            finally
            {
                EndOperation(analyzer);
            }
        }

        async void OnAnalyzeClicked()
        {
            try
            {
                await AnalyzeAsync();
            }
            catch (OperationCanceledException) when (_destroyed)
            {
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        void ReportError(Exception e)
        {
            Debug.LogException(e);
            switch (e)
            {
                case MecariNativeException n:
                    _status = $"Native error ({n.Status}): {n.Message}\nThe mecari_capi native plugin may be missing for this platform.";
                    break;
                case MecariModelException m:
                    _status = $"Model error ({m.Kind}): {m.Message}";
                    break;
                default:
                    _status = $"{e.GetType().Name}: {e.Message}";
                    break;
            }
        }

        // ------------------------------------------------------------------ IMGUI

        void OnGUI()
        {
            if (japaneseFont != null)
            {
                if (_skin == null)
                {
                    _skin = Instantiate(GUI.skin);
                    _skin.font = japaneseFont;
                }
                GUI.skin = _skin;
            }

            float scale = uiScale > 0f ? uiScale : Mathf.Clamp(Screen.dpi / 120f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var area = new Rect(10f, 10f, Screen.width / scale - 20f, Screen.height / scale - 20f);

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("uMecari — Offline Demo (StreamingAssets, no network)");
            GUILayout.Label("Source: " + _source);
            if (_modelLabel.Length > 0) GUILayout.Label(_modelLabel);
            GUILayout.Label(_status);

            inputText = GUILayout.TextArea(inputText ?? string.Empty, GUILayout.MinHeight(48f));
            GUI.enabled = !_busy && _analyzer != null;
            if (GUILayout.Button("解析 / Analyze", GUILayout.Height(32f))) OnAnalyzeClicked();
            GUI.enabled = true;

            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_katakana.Length > 0) GUILayout.Label("カタカナ / Katakana:  " + _katakana);
            if (_phrases.Length > 0) GUILayout.Label("アクセント句 / Accent phrases [nucleus]:  " + _phrases);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
