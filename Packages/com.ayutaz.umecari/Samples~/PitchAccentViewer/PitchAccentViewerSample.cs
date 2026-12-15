using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UMecari;
using UnityEngine;

namespace UMecari.Samples.PitchAccent
{
    /// <summary>
    /// Visualizes Mecari's lexical pitch accent: for every accent phrase it draws one H/L box
    /// per mora (Tokyo-dialect rule derived from <see cref="MecariAccentPhrase.AccentType"/>)
    /// and a red bar after the accent nucleus. This is the LEXICAL accent predicted by the
    /// model, not an acoustic F0 contour.
    /// Create an empty GameObject and add this component; no scene setup is needed.
    /// </summary>
    [AddComponentMenu("uMecari/Samples/Pitch Accent Viewer Sample")]
    public sealed class PitchAccentViewerSample : MonoBehaviour
    {
        static readonly MecariModel[] Models = { MecariModel.ReadingsPitch, MecariModel.PronsPitch };
        static readonly string[] ModelLabels = { "ReadingsPitch (読み)", "PronsPitch (発音)" };

        [Tooltip("Model loaded at start. Only *_pitch models predict accent.")]
        [SerializeField] MecariModel initialModel = MecariModel.PronsPitch;

        [Tooltip("Optional font with Japanese glyphs. The IMGUI default font may not render Japanese on every platform.")]
        [SerializeField] Font japaneseFont = null;

        [Tooltip("UI scale. 0 = automatic (based on Screen.dpi).")]
        [SerializeField, Range(0f, 4f)] float uiScale = 0f;

        [SerializeField, TextArea(2, 5)]
        string inputText = "橋を渡る。箸で食べる。端に座る。";

        const float LabelWidth = 22f;
        const float CellWidth = 40f;
        const float RowHeight = 16f;
        const float MoraHeight = 24f;

        static readonly Color HighColor = new Color(0.95f, 0.55f, 0.2f);
        static readonly Color LowColor = new Color(0.3f, 0.6f, 0.95f);
        static readonly Color EmptyColor = new Color(1f, 1f, 1f, 0.08f);
        static readonly Color UnknownColor = new Color(0.5f, 0.5f, 0.5f, 0.35f);
        static readonly Color NucleusColor = new Color(0.9f, 0.1f, 0.1f);

        MecariAnalyzer _analyzer;
        MecariModel _currentModel;
        int _modelIndex = -1;
        int _pendingModelIndex = -1; // set in OnGUI, applied in Update (keeps IMGUI layout stable)
        readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        bool _busy;
        bool _destroyed;

        string _status = "";
        string _modelLabel = "";
        string _downloadLabel = "";
        MecariAnalysisResult _result;
        readonly List<string> _phraseHeaders = new List<string>();

        Vector2 _scroll;
        GUISkin _skin;
        GUIStyle _centered;
        GUIStyle _small;

        // ------------------------------------------------------------------ lifecycle

        void Start()
        {
            int index = Array.IndexOf(Models, initialModel);
            if (index < 0)
            {
                Debug.LogWarning($"[uMecari sample] {initialModel} has no pitch accent; using PronsPitch.");
                index = Array.IndexOf(Models, MecariModel.PronsPitch);
            }
            SwitchModel(index);
        }

        void Update()
        {
            if (_pendingModelIndex < 0) return;
            int index = _pendingModelIndex;
            _pendingModelIndex = -1;
            SwitchModel(index);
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

        // ------------------------------------------------------------------ uMecari calls

        /// <summary>UI entry point: disposes the current analyzer and loads another model.</summary>
        async void SwitchModel(int index)
        {
            // Re-selecting the current model is allowed only to retry after a failed load.
            if (_busy || _destroyed || (index == _modelIndex && _analyzer != null)) return;
            try
            {
                _modelIndex = index;
                await LoadModelAsync(Models[index]);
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

        async Task LoadModelAsync(MecariModel model)
        {
            // The toolbar is disabled while _busy, so no call is running on the old analyzer:
            // it can be disposed right away. Each analyzer holds a whole model in native memory,
            // so do not keep unused ones alive.
            MecariAnalyzer old = _analyzer;
            _analyzer = null;
            old?.Dispose();
            _result = null;
            _phraseHeaders.Clear();

            _busy = true;
            MecariAnalyzer created = null;
            try
            {
                _status = $"モデルを準備中 / Preparing '{model}' (downloaded on first use)...";
                _modelLabel = "";
                _downloadLabel = "";
                var progress = new Progress<MecariDownloadProgress>(p =>
                {
                    string total = p.TotalBytes.HasValue ? $" / {p.TotalBytes.Value / 1048576.0:0.0} MiB" : "";
                    string pct = p.Fraction.HasValue ? $" ({p.Fraction.Value * 100.0:0}%)" : "";
                    _downloadLabel = $"Downloading {p.Model}: {p.BytesReceived / 1048576.0:0.0} MiB{total}{pct}";
                });

                created = await MecariAnalyzer.CreateAsync(model, null, progress, _lifetimeCts.Token);
                if (_destroyed) return; // EndOperation disposes 'created'.

                _analyzer = created;
                _currentModel = model;
                _modelLabel = $"Model: {created.ModelInfo}   Backend: {created.Backend.Name}";
                _status = created.Backend.IsRealInference
                    ? "準備完了 / Ready"
                    : $"WARNING: backend '{created.Backend.Name}' is not real inference (test backend).";
            }
            finally
            {
                _downloadLabel = "";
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
                SetResult(result);
                _status = $"完了 / Done ({_currentModel})";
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

        void SetResult(MecariAnalysisResult result)
        {
            _result = result;
            _phraseHeaders.Clear();
            var sb = new StringBuilder();
            foreach (MecariAccentPhrase phrase in result.AccentPhrases)
            {
                sb.Clear();
                sb.Append("「").Append(phrase.Text).Append("」  ").Append(phrase.Pronunciation);
                sb.Append("   accent: ").Append(DescribeAccent(phrase.AccentType, phrase.MoraCount));
                IReadOnlyList<bool> pattern = phrase.GetPitchPattern();
                if (pattern.Count > 0)
                {
                    sb.Append("   ");
                    foreach (bool high in pattern) sb.Append(high ? 'H' : 'L');
                }
                _phraseHeaders.Add(sb.ToString());
            }
        }

        /// <summary>
        /// Human readable accent type. null means "unknown" and is never treated as 0 (heiban).
        /// </summary>
        static string DescribeAccent(int? accentType, int moraCount)
        {
            if (accentType is null) return "不明 / unknown (AccentType = null)";
            int n = accentType.Value;
            if (n == 0) return "0 平板 / heiban (flat)";
            if (n == 1) return "1 頭高 / atamadaka";
            if (n == moraCount) return $"{n} 尾高 / odaka (falls on the following particle)";
            if (n > 1 && n < moraCount) return $"{n} 中高 / nakadaka";
            return $"{n} (out of range for {moraCount} moras)";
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
            if (_centered == null) _centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            if (_small == null) _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };

            float scale = uiScale > 0f ? uiScale : Mathf.Clamp(Screen.dpi / 120f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var area = new Rect(10f, 10f, Screen.width / scale - 20f, Screen.height / scale - 20f);

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("uMecari — Pitch Accent Viewer");
            GUILayout.Label("語彙アクセント (音響的な F0 ではありません) / Lexical accent (not acoustic F0)");

            GUI.enabled = !_busy;
            int selected = GUILayout.Toolbar(Mathf.Max(_modelIndex, 0), ModelLabels);
            if (selected != _modelIndex && _modelIndex >= 0) _pendingModelIndex = selected;
            if (!_busy && _analyzer == null && _modelIndex >= 0 && GUILayout.Button("再読み込み / Retry loading"))
                _pendingModelIndex = _modelIndex;

            if (_modelLabel.Length > 0) GUILayout.Label(_modelLabel);
            GUILayout.Label(_status);
            if (_downloadLabel.Length > 0) GUILayout.Label(_downloadLabel);

            inputText = GUILayout.TextArea(inputText ?? string.Empty, GUILayout.MinHeight(48f));
            GUI.enabled = !_busy && _analyzer != null;
            if (GUILayout.Button("解析 / Analyze", GUILayout.Height(32f))) OnAnalyzeClicked();
            GUI.enabled = true;

            GUILayout.Label("Legend: orange = H (high), blue = L (low), red bar = accent nucleus (pitch falls after this mora), grey = unknown");

            if (_result != null)
            {
                _scroll = GUILayout.BeginScrollView(_scroll);
                if (!_result.HasPitchAccent)
                {
                    GUILayout.Label("This model has no pitch accent.");
                }
                else
                {
                    IReadOnlyList<MecariAccentPhrase> phrases = _result.AccentPhrases;
                    for (int i = 0; i < phrases.Count && i < _phraseHeaders.Count; i++)
                    {
                        GUILayout.Label(_phraseHeaders[i]);
                        DrawPitchGraph(phrases[i]);
                        GUILayout.Space(6f);
                    }
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        /// <summary>Draws an H row and an L row with one cell per mora, plus the nucleus marker.</summary>
        void DrawPitchGraph(MecariAccentPhrase phrase)
        {
            int moraCount = phrase.MoraCount;
            IReadOnlyList<bool> pattern = phrase.GetPitchPattern(); // empty when AccentType is null
            bool known = pattern.Count == moraCount && moraCount > 0;

            float width = LabelWidth + Mathf.Max(1, moraCount) * CellWidth;
            Rect r = GUILayoutUtility.GetRect(width, RowHeight * 2f + MoraHeight + 2f, GUILayout.ExpandWidth(false));
            if (Event.current.type != EventType.Repaint) return;

            GUI.Label(new Rect(r.x, r.y, LabelWidth, RowHeight), "H", _small);
            GUI.Label(new Rect(r.x, r.y + RowHeight, LabelWidth, RowHeight), "L", _small);

            for (int i = 0; i < moraCount; i++)
            {
                float x = r.x + LabelWidth + i * CellWidth;
                var high = new Rect(x + 1f, r.y + 1f, CellWidth - 2f, RowHeight - 2f);
                var low = new Rect(x + 1f, r.y + RowHeight + 1f, CellWidth - 2f, RowHeight - 2f);
                if (known)
                {
                    FillRect(high, pattern[i] ? HighColor : EmptyColor);
                    FillRect(low, pattern[i] ? EmptyColor : LowColor);
                }
                else
                {
                    // Unknown accent: draw neutral cells, do not guess a pattern.
                    FillRect(high, UnknownColor);
                    FillRect(low, UnknownColor);
                }
                GUI.Label(new Rect(x, r.y + RowHeight * 2f + 2f, CellWidth, MoraHeight), phrase.Moras[i], _centered);
            }

            // Nucleus marker: pitch falls after mora N (1-based). Heiban (0) and unknown (null) have none.
            if (known && phrase.AccentType is int nucleus && nucleus >= 1 && nucleus <= moraCount)
            {
                float bx = r.x + LabelWidth + nucleus * CellWidth - 2f;
                FillRect(new Rect(bx, r.y, 3f, RowHeight * 2f), NucleusColor);
            }
        }

        static void FillRect(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
