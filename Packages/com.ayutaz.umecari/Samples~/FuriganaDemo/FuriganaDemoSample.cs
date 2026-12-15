using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UMecari;
using UnityEngine;

namespace UMecari.Samples.Furigana
{
    /// <summary>
    /// Furigana (ruby) demo. Analyzes the text with a readings model and uses
    /// <see cref="FuriganaBuilder"/> to output:
    /// (a) plain "漢字(かんじ)" text, (b) HTML &lt;ruby&gt; markup and (c) a TextMeshPro rich-text
    /// approximation, plus an IMGUI preview with the readings drawn above the text.
    /// Create an empty GameObject and add this component; no scene setup is needed.
    /// </summary>
    [AddComponentMenu("uMecari/Samples/Furigana Demo Sample")]
    public sealed class FuriganaDemoSample : MonoBehaviour
    {
        [Tooltip("Use a readings model (Readings / ReadingsPitch). Prons models output TTS pronunciations (とーきょー, わ), not furigana.")]
        [SerializeField] MecariModel model = MecariModel.Readings;

        [Tooltip("Optional font with Japanese glyphs. The IMGUI default font may not render Japanese on every platform.")]
        [SerializeField] Font japaneseFont = null;

        [Tooltip("UI scale. 0 = automatic (based on Screen.dpi).")]
        [SerializeField, Range(0f, 4f)] float uiScale = 0f;

        [SerializeField, TextArea(2, 5)]
        string inputText = "東京駅で美味しいお茶を飲みました。 明日は5月3日、Unityで遊ぶ予定です。";

        [SerializeField] bool kanjiOnly;
        [SerializeField] bool splitOkurigana = true;
        [SerializeField] bool katakanaRuby;

#if UMECARI_TMP
        [Tooltip("Optional TextMeshPro text that receives the rich-text ruby approximation (requires UMECARI_TMP, see README).")]
        [SerializeField] TMPro.TMP_Text tmpTarget;
#endif

        MecariAnalyzer _analyzer;
        readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        bool _busy;
        bool _destroyed;

        string _status = "";
        string _downloadLabel = "";
        MecariAnalysisResult _result;
        List<FuriganaSegment> _segments = new List<FuriganaSegment>();
        string _parenthesized = "";
        string _html = "";
        string _tmp = "";

        // Preview layout units: (base, ruby). Plain text is split per character so it can wrap.
        readonly List<KeyValuePair<string, string>> _previewUnits = new List<KeyValuePair<string, string>>();

        Vector2 _scroll;
        GUISkin _skin;
        GUIStyle _baseStyle;
        GUIStyle _rubyStyle;

        // ------------------------------------------------------------------ lifecycle

        async void Start()
        {
            try
            {
                if (model != MecariModel.Readings && model != MecariModel.ReadingsPitch)
                    Debug.LogWarning($"[uMecari sample] {model} is not a readings model; furigana will show pronunciations.");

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

        // ------------------------------------------------------------------ uMecari calls

        async Task LoadModelAsync()
        {
            _busy = true;
            MecariAnalyzer created = null;
            try
            {
                _status = $"モデルを準備中 / Preparing '{model}' (downloaded on first use)...";
                var progress = new Progress<MecariDownloadProgress>(p =>
                {
                    string pct = p.Fraction.HasValue ? $" ({p.Fraction.Value * 100.0:0}%)" : "";
                    _downloadLabel = $"Downloading {p.Model}: {p.BytesReceived / 1048576.0:0.0} MiB{pct}";
                });

                created = await MecariAnalyzer.CreateAsync(model, null, progress, _lifetimeCts.Token);
                if (_destroyed) return; // EndOperation disposes 'created'.

                _analyzer = created;
                _status = created.Backend.IsRealInference
                    ? $"準備完了 / Ready ({created.ModelInfo})"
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
                _result = result;
                Rebuild();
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

        /// <summary>Rebuilds every output from the last result (options can change without re-analyzing).</summary>
        void Rebuild()
        {
            if (_result == null) return;
            var options = new FuriganaOptions
            {
                KanjiOnly = kanjiOnly,
                SplitOkurigana = splitOkurigana,
                Katakana = katakanaRuby,
            };
            _segments = FuriganaBuilder.Build(_result, options);
            _parenthesized = FuriganaBuilder.ToParenthesized(_segments);
            _html = FuriganaBuilder.ToHtmlRuby(_segments);
            _tmp = FuriganaBuilder.ToTmpRichText(_segments, lineHeightPercent: 150f);

#if UMECARI_TMP
            if (tmpTarget != null) tmpTarget.text = _tmp;
#endif

            _previewUnits.Clear();
            foreach (FuriganaSegment s in _segments)
            {
                if (s.HasRuby)
                {
                    _previewUnits.Add(new KeyValuePair<string, string>(s.Text, s.Ruby));
                    continue;
                }
                for (int i = 0; i < s.Text.Length; i++)
                {
                    int len = char.IsHighSurrogate(s.Text[i]) && i + 1 < s.Text.Length ? 2 : 1;
                    _previewUnits.Add(new KeyValuePair<string, string>(s.Text.Substring(i, len), null));
                    i += len - 1;
                }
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
            if (_baseStyle == null) _baseStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.LowerCenter, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
            if (_rubyStyle == null) _rubyStyle = new GUIStyle(_baseStyle) { fontSize = 11 };

            float scale = uiScale > 0f ? uiScale : Mathf.Clamp(Screen.dpi / 120f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var area = new Rect(10f, 10f, Screen.width / scale - 20f, Screen.height / scale - 20f);

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("uMecari — Furigana Demo");
            GUILayout.Label(_status);
            if (_downloadLabel.Length > 0) GUILayout.Label(_downloadLabel);

            inputText = GUILayout.TextArea(inputText ?? string.Empty, GUILayout.MinHeight(48f));
            GUI.enabled = !_busy && _analyzer != null;
            if (GUILayout.Button("ふりがなを付ける / Analyze", GUILayout.Height(32f))) OnAnalyzeClicked();
            GUI.enabled = true;

            GUILayout.BeginHorizontal();
            bool k = GUILayout.Toggle(kanjiOnly, "漢字のみ / Kanji only");
            bool o = GUILayout.Toggle(splitOkurigana, "送り仮名を分ける / Split okurigana");
            bool c = GUILayout.Toggle(katakanaRuby, "カタカナ / Katakana");
            GUILayout.EndHorizontal();
            if (k != kanjiOnly || o != splitOkurigana || c != katakanaRuby)
            {
                kanjiOnly = k;
                splitOkurigana = o;
                katakanaRuby = c;
                _rebuildRequested = true; // applied in Update so the layout of this frame stays stable
            }

            if (_result != null)
            {
                _scroll = GUILayout.BeginScrollView(_scroll);

                GUILayout.Label("Preview");
                DrawPreview(area.width - 40f);

                GUILayout.Space(8f);
                DrawOutput("(a) Plain text", _parenthesized);
                DrawOutput("(b) HTML <ruby>", _html);
                DrawOutput("(c) TextMeshPro rich text (approximation)", _tmp);

                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        bool _rebuildRequested;

        void Update()
        {
            if (!_rebuildRequested) return;
            _rebuildRequested = false;
            Rebuild();
        }

        static void DrawOutput(string title, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Copy", GUILayout.Width(60f))) GUIUtility.systemCopyBuffer = value;
            GUILayout.EndHorizontal();
            // Editable text area used as a selectable read-only box: edits are discarded.
            GUILayout.TextArea(value, GUILayout.MinHeight(40f));
        }

        /// <summary>Flow layout: each unit is a small ruby label above its base text; wraps at maxWidth.</summary>
        void DrawPreview(float maxWidth)
        {
            float lineWidth = 0f;
            GUILayout.BeginHorizontal();
            foreach (KeyValuePair<string, string> unit in _previewUnits)
            {
                if (unit.Key == "\r") continue;
                if (unit.Key == "\n")
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    lineWidth = 0f;
                    continue;
                }
                float w = _baseStyle.CalcSize(new GUIContent(unit.Key)).x;
                if (unit.Value != null) w = Mathf.Max(w, _rubyStyle.CalcSize(new GUIContent(unit.Value)).x);
                if (lineWidth + w > maxWidth && lineWidth > 0f)
                {
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    lineWidth = 0f;
                }
                lineWidth += w;

                GUILayout.BeginVertical(GUILayout.Width(w));
                GUILayout.Label(unit.Value ?? string.Empty, _rubyStyle, GUILayout.Width(w), GUILayout.Height(14f));
                GUILayout.Label(unit.Key, _baseStyle, GUILayout.Width(w));
                GUILayout.EndVertical();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
    }
}
