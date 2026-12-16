using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UMecari;
using UnityEngine;

namespace UMecari.Samples.Basic
{
    /// <summary>
    /// Minimal end-to-end uMecari sample.
    /// Downloads (first run only) and caches the <c>prons_pitch</c> model, analyzes the text
    /// typed into the box and shows the pronunciation (hiragana + katakana), the tokens and
    /// the accent phrases. Everything is drawn with IMGUI, so no scene setup is needed:
    /// create an empty GameObject and add this component.
    /// </summary>
    [AddComponentMenu("uMecari/Samples/Basic Analysis Sample")]
    public sealed class BasicAnalysisSample : MonoBehaviour
    {
        [Tooltip("Model to load. PronsPitch gives TTS-style pronunciations plus lexical pitch accent.")]
        [SerializeField] MecariModel model = MecariModel.PronsPitch;

        [Tooltip("Optional font with Japanese glyphs. The IMGUI default font may not render Japanese on every platform.")]
        [SerializeField] Font japaneseFont = null;

        [Tooltip("UI scale. 0 = automatic (based on Screen.dpi).")]
        [SerializeField, Range(0f, 4f)] float uiScale = 0f;

        [SerializeField, TextArea(2, 5)]
        string inputText = "東京都に住んでいます。今日はいい天気ですね。";

        MecariAnalyzer _analyzer;
        readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        bool _busy;
        bool _destroyed;

        string _status = "";
        bool _downloading;
        float _downloadFraction = -1f;
        string _downloadLabel = "";

        // Display strings are built once per result, not on every OnGUI call.
        string _modelLabel = "";
        string _hiragana = "";
        string _katakana = "";
        string _normalized = "";
        readonly List<string> _tokenLines = new List<string>();
        readonly List<string> _phraseLines = new List<string>();
        bool _hasResult;
        bool _hasPitchAccent;

        Vector2 _scroll;
        GUISkin _skin;
        GUIStyle _centered;

        // ------------------------------------------------------------------ lifecycle

        async void Start()
        {
            // async void is only used for Unity/UI entry points; every exception is caught here.
            try
            {
                await LoadModelAsync();
                if (_analyzer != null) await AnalyzeAsync();
            }
            catch (OperationCanceledException) when (_destroyed)
            {
                // Component destroyed while loading: nothing to report.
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

        /// <summary>Ends a running operation and performs disposal that was deferred while it ran.</summary>
        void EndOperation(MecariAnalyzer used)
        {
            _busy = false;
            // The analyzer used by the operation was released (OnDestroy) while it was running.
            if (used != null && !ReferenceEquals(used, _analyzer)) used.Dispose();
            if (_destroyed) _lifetimeCts.Dispose();
        }

        // ------------------------------------------------------------------ uMecari calls

        async Task LoadModelAsync()
        {
            _busy = true;
            MecariAnalyzer created = null;
            try
            {
                bool cached = false;
                try
                {
                    // MecariModelManager.Default is redirected to Application.persistentDataPath by the
                    // uMecari Unity layer (UMecari.Runtime) at startup.
                    cached = MecariModelManager.Default.IsCached(model);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[uMecari sample] Could not query the model cache: {e.Message}");
                }

                _status = cached
                    ? $"モデルを読み込み中 / Loading cached model '{model}'..."
                    : $"モデルをダウンロード中 / Downloading model '{model}' (first run only)...";
                _downloading = !cached;

                // Progress<T> is created on the main thread, so callbacks run on the main thread.
                var progress = new Progress<MecariDownloadProgress>(OnDownloadProgress);

                // settings = null: default settings and MecariModelManager.Default (download + cache).
                created = await MecariAnalyzer.CreateAsync(model, null, progress, _lifetimeCts.Token);
                if (_destroyed) return; // EndOperation disposes 'created'.

                _analyzer = created;
                _modelLabel = $"Model: {created.ModelInfo}   Backend: {created.Backend.Name}";
                _status = "準備完了 / Ready";
                if (!created.Backend.IsRealInference)
                {
                    // Samples must always run real inference. MockBackend is for tests only.
                    _status = $"WARNING: backend '{created.Backend.Name}' is not real inference (test backend). Results are fake.";
                }
            }
            finally
            {
                _downloading = false;
                EndOperation(created);
            }
        }

        async Task AnalyzeAsync()
        {
            MecariAnalyzer analyzer = _analyzer;
            if (_busy || analyzer == null || _destroyed) return;

            _busy = true;
            _status = "解析中 / Analyzing...";
            try
            {
                MecariAnalysisResult result = await analyzer.AnalyzeAsync(inputText ?? string.Empty, _lifetimeCts.Token);
                if (_destroyed) return;
                BuildDisplay(result);
                _status = "完了 / Done";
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

        void OnDownloadProgress(MecariDownloadProgress p)
        {
            _downloading = true;
            _downloadFraction = p.Fraction.HasValue ? (float)p.Fraction.Value : -1f;
            string received = FormatMiB(p.BytesReceived);
            _downloadLabel = p.TotalBytes.HasValue
                ? $"{p.Model}: {received} / {FormatMiB(p.TotalBytes.Value)}"
                : $"{p.Model}: {received}";
        }

        void BuildDisplay(MecariAnalysisResult result)
        {
            _hasResult = true;
            _hasPitchAccent = result.HasPitchAccent;

            // result.Pronunciation is hiragana; MecariKana converts between hiragana and katakana.
            _hiragana = MecariKana.ToHiragana(result.Pronunciation);
            _katakana = MecariKana.ToKatakana(result.Pronunciation);
            _normalized = result.HasNormalizationChanges ? result.NormalizedText : "";

            _tokenLines.Clear();
            var sb = new StringBuilder();
            foreach (MecariToken t in result.Tokens)
            {
                sb.Clear();
                sb.Append('#').Append(t.Index).Append("  「").Append(t.Surface).Append("」  ");
                sb.Append(t.Pronunciation.Length > 0 ? t.Pronunciation : "(no pronunciation)");
                sb.Append("  [").Append(t.Start).Append(", ").Append(t.End).Append(')');
                if (t.IsSemiotic) sb.Append("  semiotic=").Append(t.SemioticType ?? "?");
                if (t.LeadingWhitespace.Length > 0) sb.Append("  leading-ws=").Append(t.LeadingWhitespace.Length);

                // Pron parts: special parts ("∅", "*", "sil*") are not part of Pronunciation.
                if (t.PronParts.Count > 1 || (t.PronParts.Count == 1 && t.PronParts[0].IsSpecial))
                {
                    sb.Append("  parts:");
                    foreach (MecariPronPart part in t.PronParts)
                    {
                        sb.Append(' ').Append(part.Pronunciation);
                        if (part.IsSpecial) sb.Append("(special)");
                    }
                }
                _tokenLines.Add(sb.ToString());
            }

            _phraseLines.Clear();
            foreach (MecariAccentPhrase ap in result.AccentPhrases)
            {
                sb.Clear();
                sb.Append('#').Append(ap.Index).Append("  「").Append(ap.Text).Append("」  ");
                sb.Append(string.Join("・", ap.Moras));
                sb.Append("  accent=");
                // AccentType: null = unknown (never treat it as 0 / heiban).
                sb.Append(ap.AccentType.HasValue ? ap.AccentType.Value.ToString() : "unknown");
                IReadOnlyList<bool> pattern = ap.GetPitchPattern();
                if (pattern.Count > 0)
                {
                    sb.Append("  ");
                    foreach (bool high in pattern) sb.Append(high ? 'H' : 'L');
                }
                _phraseLines.Add(sb.ToString());
            }
        }

        void ReportError(Exception e)
        {
            Debug.LogException(e);
            _status = DescribeError(e);
        }

        static string DescribeError(Exception e)
        {
            switch (e)
            {
                case MecariNativeException n:
                    return $"Native error ({n.Status}): {n.Message}\n" +
                           "The mecari_capi native plugin may be missing for this platform.";
                case MecariModelException m:
                    return $"Model error ({m.Kind}): {m.Message}\n" +
                           "Check the network connection (first run downloads the model).";
                case MecariAnalysisException a:
                    return $"Analysis error ({a.Status}): {a.Message}";
                default:
                    return $"{e.GetType().Name}: {e.Message}";
            }
        }

        static string FormatMiB(long bytes) => $"{bytes / (1024.0 * 1024.0):0.0} MiB";

        // ------------------------------------------------------------------ IMGUI

        void OnGUI()
        {
            if (japaneseFont != null)
            {
                // Copy the skin instead of modifying the built-in one.
                if (_skin == null)
                {
                    _skin = Instantiate(GUI.skin);
                    _skin.font = japaneseFont;
                }
                GUI.skin = _skin;
            }
            if (_centered == null) _centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };

            float scale = uiScale > 0f ? uiScale : Mathf.Clamp(Screen.dpi / 120f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var area = new Rect(10f, 10f, Screen.width / scale - 20f, Screen.height / scale - 20f);

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("uMecari — Basic Analysis");
            if (_modelLabel.Length > 0) GUILayout.Label(_modelLabel);
            GUILayout.Label(_status);

            if (_downloading) DrawProgressBar(_downloadFraction, _downloadLabel);

            GUILayout.Label("テキスト / Text");
            inputText = GUILayout.TextArea(inputText ?? string.Empty, GUILayout.MinHeight(48f));

            GUI.enabled = !_busy && _analyzer != null;
            if (GUILayout.Button("解析 / Analyze", GUILayout.Height(32f))) OnAnalyzeClicked();
            GUI.enabled = true;

            if (_hasResult)
            {
                _scroll = GUILayout.BeginScrollView(_scroll);
                GUILayout.Label("ひらがな / Hiragana:  " + _hiragana);
                GUILayout.Label("カタカナ / Katakana:  " + _katakana);
                if (_normalized.Length > 0) GUILayout.Label("正規化 / Normalized:  " + _normalized);

                GUILayout.Space(8f);
                GUILayout.Label($"トークン / Tokens ({_tokenLines.Count})");
                foreach (string line in _tokenLines) GUILayout.Label(line);

                GUILayout.Space(8f);
                if (_hasPitchAccent)
                {
                    GUILayout.Label($"アクセント句 / Accent phrases ({_phraseLines.Count}) — lexical accent, not acoustic F0");
                    foreach (string line in _phraseLines) GUILayout.Label(line);
                }
                else
                {
                    GUILayout.Label("This model has no pitch accent (use a *_pitch model).");
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        void DrawProgressBar(float fraction, string label)
        {
            Rect r = GUILayoutUtility.GetRect(100f, 22f, GUILayout.ExpandWidth(true));
            GUI.Box(r, GUIContent.none);
            if (Event.current.type == EventType.Repaint)
            {
                // fraction < 0: total size unknown, draw an indeterminate bar.
                float f = fraction >= 0f ? Mathf.Clamp01(fraction) : Mathf.PingPong(Time.unscaledTime, 1f);
                Color old = GUI.color;
                GUI.color = new Color(0.3f, 0.65f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, (r.width - 4f) * f, r.height - 4f), Texture2D.whiteTexture);
                GUI.color = old;
            }
            string text = fraction >= 0f ? $"{label}  ({fraction * 100f:0}%)" : label;
            GUI.Label(r, text, _centered);
        }
    }
}
