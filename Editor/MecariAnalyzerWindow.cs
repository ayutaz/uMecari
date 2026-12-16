using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UMecari.Phonemes;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    /// <summary>
    /// Tools > uMecari > Analyzer: interactive Mecari analysis in the editor
    /// (readings / pronunciations, tokens with offsets, moras, lexical pitch accent,
    /// phonemes and raw JSON).
    /// </summary>
    public sealed class MecariAnalyzerWindow : EditorWindow
    {
        const string DefaultText = "今日はいい天気ですね。";

        // Persisted across domain reloads / editor restarts (window serialization).
        [SerializeField] string _text = DefaultText;
        [SerializeField] MecariModel _model = MecariModel.PronsPitch;
        [SerializeField] bool _katakana;
        [SerializeField] bool _showTokens = true;
        [SerializeField] bool _showMoras = true;
        [SerializeField] bool _showAccent = true;
        [SerializeField] bool _showPhonemes = true;
        [SerializeField] bool _showBackend = true;
        Vector2 _scroll;
        Vector2 _buildInfoScroll;
        bool _buildInfoFoldout;

        // Loaded analyzers, one per model. Disposed on disable / destroy / assembly reload.
        readonly Dictionary<MecariModel, MecariAnalyzer> _analyzers = new Dictionary<MecariModel, MecariAnalyzer>();

        // In-flight request state.
        bool _busy;
        string _status;
        CancellationTokenSource _cts;
        LatestProgress<MecariDownloadProgress> _downloadProgress;
        int _seenProgressVersion;
        // Bumped whenever analyzers are disposed so that late continuations do nothing.
        int _generation;

        // Last result.
        string _error;
        MecariAnalysisResult _result;
        MecariModel _resultModel;
        double _elapsedMs;
        double _loadMs;
        string _phonemes;
        string _prosody;
        string _phonemeError;
        string _backendName;
        bool _backendReal;
        uint _backendAbi;
        string _backendBuildInfo;
        string _modelInfo;
        string _copyMessage;

        GUIStyle _textAreaStyle;
        GUIStyle _wrapLabel;
        GUIStyle _centeredMini;

        [MenuItem("Tools/uMecari/Analyzer")]
        public static void Open()
        {
            var window = GetWindow<MecariAnalyzerWindow>();
            window.titleContent = new GUIContent("uMecari Analyzer");
            window.minSize = new Vector2(520, 400);
            window.Show();
        }

        // ------------------------------------------------------------------ lifecycle

        void OnEnable()
        {
            titleContent = new GUIContent("uMecari Analyzer");
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        void OnDisable()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            DisposeAnalyzers();
        }

        void OnDestroy()
        {
            DisposeAnalyzers();
        }

        void OnBeforeAssemblyReload()
        {
            DisposeAnalyzers();
        }

        void DisposeAnalyzers()
        {
            _generation++;
            try
            {
                _cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already finished.
            }
            _cts = null;
            _busy = false;
            _status = null;
            _downloadProgress = null;

            foreach (var analyzer in _analyzers.Values)
            {
                try
                {
                    analyzer.Dispose();
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[uMecari] Failed to dispose analyzer: " + MecariEditorModels.Describe(e));
                }
            }
            _analyzers.Clear();
        }

        void Update()
        {
            // Download progress is reported from worker threads; repaint on change only.
            var p = _downloadProgress;
            if (_busy && p != null && p.Version != _seenProgressVersion)
            {
                _seenProgressVersion = p.Version;
                Repaint();
            }
        }

        // ------------------------------------------------------------------ analysis

        async void AnalyzeClicked()
        {
            // async void: every exception must be caught here.
            if (_busy) return;
            _busy = true;
            _error = null;
            _copyMessage = null;
            int generation = _generation;
            var cts = new CancellationTokenSource();
            _cts = cts;
            var model = _model;
            var text = _text ?? string.Empty;
            try
            {
                var analyzer = await GetOrCreateAnalyzerAsync(model, generation, cts.Token);
                if (generation != _generation) return;

                _status = "Analyzing...";
                Repaint();
                var token = cts.Token;
                var sw = Stopwatch.StartNew();
                // Run off the main thread even if AnalyzeAsync completes synchronously.
                var result = await Task.Run(() => analyzer.AnalyzeAsync(text, token), token);
                sw.Stop();
                // Continuation runs on the main thread (Unity synchronization context).
                if (generation != _generation) return;
                SetResult(result, analyzer, model, sw.Elapsed.TotalMilliseconds);
            }
            catch (Exception e)
            {
                if (generation == _generation)
                {
                    _error = MecariEditorModels.Describe(e);
                }
            }
            finally
            {
                cts.Dispose();
                if (generation == _generation)
                {
                    _busy = false;
                    _status = null;
                    _cts = null;
                    _downloadProgress = null;
                }
                if (this != null) Repaint();
            }
        }

        async Task<MecariAnalyzer> GetOrCreateAnalyzerAsync(MecariModel model, int generation, CancellationToken ct)
        {
            if (_analyzers.TryGetValue(model, out var cached))
            {
                if (!cached.IsDisposed) return cached;
                _analyzers.Remove(model);
            }

            var manager = MecariEditorModels.Manager;
            if (!manager.IsCached(model))
            {
                if (manager.OfflineMode)
                {
                    throw new MecariModelException(
                        $"Model '{model}' is not cached and offline mode is enabled. Download it in Tools > uMecari > Model Manager or disable offline mode.",
                        MecariModelErrorKind.NotFound);
                }
                _status = "Downloading model...";
                _downloadProgress = new LatestProgress<MecariDownloadProgress>();
                _seenProgressVersion = 0;
                Repaint();
                // Stays on the main thread's context: the downloader may need main-thread APIs.
                await manager.EnsureModelAsync(model, _downloadProgress, ct);
                if (generation != _generation) throw new OperationCanceledException();
            }

            _status = "Loading model...";
            _downloadProgress = null;
            Repaint();
            var settings = MecariEditorModels.CreateSettings(keepRawJson: true);
            var sw = Stopwatch.StartNew();
            // The model is cached now, so CreateAsync only decompresses + loads; do that
            // on a worker thread to keep the editor responsive.
            var analyzer = await Task.Run(() => MecariAnalyzer.CreateAsync(model, settings, null, ct), ct);
            sw.Stop();
            if (generation != _generation)
            {
                // The window was closed / reloaded meanwhile: do not leak the native engine.
                analyzer.Dispose();
                throw new OperationCanceledException();
            }
            _loadMs = sw.Elapsed.TotalMilliseconds;
            _analyzers[model] = analyzer;
            return analyzer;
        }

        void SetResult(MecariAnalysisResult result, MecariAnalyzer analyzer, MecariModel model, double elapsedMs)
        {
            _result = result;
            _resultModel = model;
            _elapsedMs = elapsedMs;

            try
            {
                var b = analyzer.Backend;
                _backendName = b.Name;
                _backendReal = b.IsRealInference;
                _backendAbi = b.AbiVersion;
                _backendBuildInfo = b.BuildInfoJson;
            }
            catch (Exception e)
            {
                _backendName = "(error) " + MecariEditorModels.Describe(e);
                _backendReal = false;
                _backendAbi = 0;
                _backendBuildInfo = null;
            }

            try
            {
                var info = analyzer.ModelInfo;
                _modelInfo = info == null
                    ? "(none)"
                    : $"{info.Name ?? "(custom)"}  release={info.Release ?? "?"}  pron={info.PronType}  kind={info.ModelKind}  pitch={info.HasPitchAccent}";
            }
            catch (Exception e)
            {
                _modelInfo = "(error) " + MecariEditorModels.Describe(e);
            }

            // Phonemes / prosody: non-pitch models may throw; show the message instead.
            _phonemes = null;
            _prosody = null;
            _phonemeError = null;
            try
            {
                _phonemes = string.Join(" ", MecariPhonemizer.ToPhonemes(result));
            }
            catch (Exception e)
            {
                _phonemeError = "Phonemes: " + MecariEditorModels.Describe(e);
            }
            try
            {
                _prosody = string.Join(" ", MecariPhonemizer.ToProsodySymbols(result));
            }
            catch (Exception e)
            {
                _phonemeError = (_phonemeError == null ? string.Empty : _phonemeError + "\n") + "Prosody symbols: " + MecariEditorModels.Describe(e);
            }
        }

        void CopyJson()
        {
            if (_result?.RawJson == null)
            {
                _copyMessage = "No raw JSON is available for this result.";
                return;
            }
            EditorGUIUtility.systemCopyBuffer = _result.RawJson;
            _copyMessage = $"Copied {_result.RawJson.Length} characters of JSON to the clipboard.";
        }

        // ------------------------------------------------------------------ GUI

        void EnsureStyles()
        {
            if (_textAreaStyle == null) _textAreaStyle = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
            if (_wrapLabel == null) _wrapLabel = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = false };
            if (_centeredMini == null) _centeredMini = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
        }

        string Kana(string s) => _katakana && !string.IsNullOrEmpty(s) ? MecariKana.ToKatakana(s) : s ?? string.Empty;

        void OnGUI()
        {
            EnsureStyles();
            HandleShortcut();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawInput();
            DrawProgress();

            if (!string.IsNullOrEmpty(_error))
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }

            if (_result != null)
            {
                DrawResult(_result);
            }

            EditorGUILayout.Space();
            DrawLoadedAnalyzers();
            MecariNativeStatus.DrawSection();

            EditorGUILayout.EndScrollView();
        }

        void HandleShortcut()
        {
            // Ctrl/Cmd + Enter analyzes.
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && EditorGUI.actionKey)
            {
                if (!_busy) AnalyzeClicked();
                e.Use();
                // State changed after the layout pass; skip the rest of this event.
                GUIUtility.ExitGUI();
            }
        }

        void DrawInput()
        {
            EditorGUILayout.LabelField("Input text", EditorStyles.boldLabel);
            _text = EditorGUILayout.TextArea(_text ?? string.Empty, _textAreaStyle, GUILayout.MinHeight(60));

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_busy))
                {
                    _model = (MecariModel)EditorGUILayout.EnumPopup("Model", _model);
                }
                DrawModelState(_model);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _katakana = EditorGUILayout.ToggleLeft("Katakana", _katakana, GUILayout.Width(90));
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_busy))
                {
                    if (GUILayout.Button(new GUIContent("Analyze", "Ctrl/Cmd + Enter"), GUILayout.Width(100)))
                    {
                        AnalyzeClicked();
                        // Busy/progress controls appear now; avoid an IMGUI layout mismatch in this event.
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(_result?.RawJson == null))
                {
                    if (GUILayout.Button("Copy JSON", GUILayout.Width(100)))
                    {
                        CopyJson();
                        GUIUtility.ExitGUI();
                    }
                }
            }
            if (!string.IsNullOrEmpty(_copyMessage))
            {
                EditorGUILayout.LabelField(_copyMessage, EditorStyles.miniLabel);
            }
        }

        void DrawModelState(MecariModel model)
        {
            string state;
            try
            {
                if (_analyzers.ContainsKey(model))
                {
                    state = "loaded";
                }
                else if (MecariEditorModels.Manager.IsCached(model))
                {
                    state = "cached";
                }
                else
                {
                    var spec = MecariModelCatalog.Get(model);
                    state = MecariEditorModels.Manager.OfflineMode
                        ? "not cached (offline)"
                        : "will download " + EditorUtility.FormatBytes(spec.SizeBytes);
                }
            }
            catch (Exception e)
            {
                state = MecariEditorModels.Describe(e);
            }
            GUILayout.Label(state, EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
        }

        void DrawProgress()
        {
            if (!_busy) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                var rect = GUILayoutUtility.GetRect(100, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                var p = _downloadProgress;
                if (p != null && p.TryGet(out var value))
                {
                    EditorGUI.ProgressBar(rect, MecariEditorModels.ProgressFraction(value), $"{_status}  {MecariEditorModels.FormatProgress(value)}");
                }
                else
                {
                    EditorGUI.ProgressBar(rect, 0f, _status ?? "Working...");
                }
                using (new EditorGUI.DisabledScope(_cts == null || _cts.IsCancellationRequested))
                {
                    if (GUILayout.Button("Cancel", GUILayout.Width(70)))
                    {
                        try
                        {
                            _cts?.Cancel();
                        }
                        catch (ObjectDisposedException)
                        {
                            // Already finished.
                        }
                    }
                }
            }
        }

        void DrawResult(MecariAnalysisResult result)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Result ({_resultModel})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Elapsed", $"{_elapsedMs:F1} ms (analysis)" + (_loadMs > 0 ? $", last model load {_loadMs:F0} ms" : string.Empty));

            string readingLabel = IsReadingsModel(_resultModel) ? "Reading" : "Pronunciation";
            DrawSelectableRow(readingLabel, Kana(result.Pronunciation));
            DrawSelectableRow("Normalized text", result.NormalizedText + (result.HasNormalizationChanges ? "  (changed)" : string.Empty));

            _showTokens = EditorGUILayout.Foldout(_showTokens, $"Tokens ({result.Tokens.Count})", true, EditorStyles.foldoutHeader);
            if (_showTokens) DrawTokenTable(result);

            _showMoras = EditorGUILayout.Foldout(_showMoras, "Moras", true, EditorStyles.foldoutHeader);
            if (_showMoras) DrawMoras(result);

            _showAccent = EditorGUILayout.Foldout(_showAccent, $"Accent phrases ({result.AccentPhrases.Count})", true, EditorStyles.foldoutHeader);
            if (_showAccent) DrawAccentPhrases(result);

            _showPhonemes = EditorGUILayout.Foldout(_showPhonemes, "Phonemes / prosody", true, EditorStyles.foldoutHeader);
            if (_showPhonemes) DrawPhonemes();

            _showBackend = EditorGUILayout.Foldout(_showBackend, "Backend / model", true, EditorStyles.foldoutHeader);
            if (_showBackend) DrawBackendInfo();
        }

        static bool IsReadingsModel(MecariModel model) => model == MecariModel.Readings || model == MecariModel.ReadingsPitch;

        void DrawSelectableRow(string label, string value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                float height = Mathf.Max(EditorGUIUtility.singleLineHeight, _wrapLabel.CalcHeight(new GUIContent(value), Mathf.Max(100f, position.width - EditorGUIUtility.labelWidth - 40f)));
                EditorGUILayout.SelectableLabel(value ?? string.Empty, _wrapLabel, GUILayout.Height(height));
            }
        }

        // ---- token table

        static readonly string[] TokenHeaders = { "#", "Surface", "Normalized", "Pronunciation", "UTF-16", "UTF-8", "Semiotic" };
        static readonly float[] TokenWidths = { 28, 110, 110, 130, 70, 70, 110 };

        void DrawTokenTable(MecariAnalysisResult result)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                for (int c = 0; c < TokenHeaders.Length; c++)
                {
                    GUILayout.Label(TokenHeaders[c], EditorStyles.miniBoldLabel, GUILayout.Width(TokenWidths[c]));
                }
            }

            var zebra = EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.04f) : new Color(0f, 0f, 0f, 0.05f);
            for (int i = 0; i < result.Tokens.Count; i++)
            {
                var t = result.Tokens[i];
                var rowRect = EditorGUILayout.BeginHorizontal();
                if (i % 2 == 1 && Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(rowRect, zebra);
                }
                GUILayout.Label(t.Index.ToString(), GUILayout.Width(TokenWidths[0]));
                GUILayout.Label(Visible(t.Surface), GUILayout.Width(TokenWidths[1]));
                GUILayout.Label(Visible(t.NormalizedSurface), GUILayout.Width(TokenWidths[2]));
                GUILayout.Label(new GUIContent(Kana(t.Pronunciation), PartsTooltip(t)), GUILayout.Width(TokenWidths[3]));
                GUILayout.Label($"{t.Start}-{t.End}", GUILayout.Width(TokenWidths[4]));
                GUILayout.Label($"{t.Utf8Start}-{t.Utf8End}", GUILayout.Width(TokenWidths[5]));
                GUILayout.Label(t.IsSemiotic ? (t.SemioticType ?? "yes") : "-", GUILayout.Width(TokenWidths[6]));
                EditorGUILayout.EndHorizontal();
            }
        }

        static string Visible(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\u2205";
            return s.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }

        string PartsTooltip(MecariToken t)
        {
            var sb = new StringBuilder();
            foreach (var p in t.PronParts)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Kana(p.Pronunciation));
                if (p.IsSpecial) sb.Append(" [special]");
                if (p.IsForeignScript) sb.Append(" [foreign]");
                if (p.PhraseStart) sb.Append(" [phrase start]");
                if (p.HasAccent) sb.Append(" accent=").Append(p.AccentType.HasValue ? p.AccentType.Value.ToString() : "?");
            }
            return sb.ToString();
        }

        // ---- moras

        void DrawMoras(MecariAnalysisResult result)
        {
            var sb = new StringBuilder();
            int count = 0;
            foreach (var t in result.Tokens)
            {
                bool any = false;
                foreach (var p in t.PronParts)
                {
                    if (p.IsSpecial) continue;
                    foreach (var m in p.Moras)
                    {
                        if (!any && sb.Length > 0) sb.Append(" | ");
                        else if (any) sb.Append(' ');
                        sb.Append(Kana(m));
                        any = true;
                        count++;
                    }
                }
            }
            DrawSelectableRow($"{count} moras", sb.ToString());
        }

        // ---- accent phrases

        const float MoraCell = 26f;
        const float AxisWidth = 16f;
        const float PlotHeight = 56f;

        void DrawAccentPhrases(MecariAnalysisResult result)
        {
            EditorGUILayout.LabelField("lexical accent (not acoustic F0)", EditorStyles.miniBoldLabel);
            if (!result.HasPitchAccent)
            {
                EditorGUILayout.HelpBox("This model does not predict pitch accent. Use ReadingsPitch or PronsPitch.", MessageType.Info);
                return;
            }
            if (result.AccentPhrases.Count == 0)
            {
                EditorGUILayout.LabelField("(no accent phrases)", EditorStyles.miniLabel);
                return;
            }

            // Flow layout: phrases are placed left to right and wrap at the window width.
            float available = Mathf.Max(200f, position.width - 40f);
            float used = 0f;
            EditorGUILayout.BeginHorizontal();
            foreach (var phrase in result.AccentPhrases)
            {
                float width = Mathf.Max(110f, AxisWidth + Mathf.Max(1, phrase.MoraCount) * MoraCell + 12f);
                if (used > 0f && used + width > available)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    used = 0f;
                }
                DrawAccentPhrase(phrase, width);
                used += width + 4f;
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        void DrawAccentPhrase(MecariAccentPhrase phrase, float width)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(width)))
            {
                GUILayout.Label(new GUIContent(phrase.Text, $"UTF-16 {phrase.Start}-{phrase.End}, tokens {string.Join(",", phrase.TokenIndices)}"), EditorStyles.miniBoldLabel);
                string accent = phrase.AccentType switch
                {
                    null => "accent: unknown",
                    0 => "accent: 0 (heiban)",
                    int n => $"accent: {n}",
                };
                GUILayout.Label(accent, EditorStyles.miniLabel);

                var rect = GUILayoutUtility.GetRect(width - 8f, PlotHeight + 18f, GUILayout.Width(width - 8f));
                if (Event.current.type == EventType.Repaint)
                {
                    DrawPitchPlot(rect, phrase);
                }
            }
        }

        void DrawPitchPlot(Rect rect, MecariAccentPhrase phrase)
        {
            bool pro = EditorGUIUtility.isProSkin;
            var bg = pro ? new Color(0f, 0f, 0f, 0.18f) : new Color(1f, 1f, 1f, 0.5f);
            var lineColor = pro ? new Color(0.45f, 0.8f, 1f) : new Color(0.1f, 0.35f, 0.75f);
            var nucleusColor = new Color(0.95f, 0.3f, 0.25f);
            var guideColor = pro ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.08f);

            EditorGUI.DrawRect(rect, bg);

            var moras = phrase.Moras;
            int count = moras.Count;
            float x0 = rect.x + AxisWidth;
            float yHigh = rect.y + 10f;
            float yLow = rect.y + PlotHeight - 18f;
            var labelRow = new Rect(rect.x, rect.y + PlotHeight - 8f, rect.width, 22f);

            // Axis labels and guide lines.
            GUI.Label(new Rect(rect.x, yHigh - 8f, AxisWidth, 16f), "H", _centeredMini);
            GUI.Label(new Rect(rect.x, yLow - 8f, AxisWidth, 16f), "L", _centeredMini);
            EditorGUI.DrawRect(new Rect(x0, yHigh, count * MoraCell, 1f), guideColor);
            EditorGUI.DrawRect(new Rect(x0, yLow, count * MoraCell, 1f), guideColor);

            // Mora labels.
            for (int i = 0; i < count; i++)
            {
                GUI.Label(new Rect(x0 + i * MoraCell, labelRow.y, MoraCell, 18f), Kana(moras[i]), _centeredMini);
            }

            var pattern = phrase.GetPitchPattern();
            if (pattern.Count != count || count == 0)
            {
                GUI.Label(new Rect(x0, rect.y + (PlotHeight - 16f) * 0.5f, Mathf.Max(80f, count * MoraCell), 16f), "unknown", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            // Step line: one horizontal segment per mora, vertical joins at boundaries.
            const float thickness = 2f;
            for (int i = 0; i < count; i++)
            {
                float y = pattern[i] ? yHigh : yLow;
                float x = x0 + i * MoraCell;
                EditorGUI.DrawRect(new Rect(x + 2f, y - thickness * 0.5f, MoraCell - 4f, thickness), lineColor);
                // Dot at the mora center.
                EditorGUI.DrawRect(new Rect(x + MoraCell * 0.5f - 2.5f, y - 2.5f, 5f, 5f), lineColor);
                if (i > 0)
                {
                    float prevY = pattern[i - 1] ? yHigh : yLow;
                    // Bridge the gap between the previous segment end and this segment start.
                    EditorGUI.DrawRect(new Rect(x - 2f, prevY - thickness * 0.5f, 2f, thickness), lineColor);
                    EditorGUI.DrawRect(new Rect(x, y - thickness * 0.5f, 2f, thickness), lineColor);
                    if (pattern[i] != pattern[i - 1])
                    {
                        float top = Mathf.Min(prevY, y) - thickness * 0.5f;
                        float bottom = Mathf.Max(prevY, y) + thickness * 0.5f;
                        EditorGUI.DrawRect(new Rect(x - thickness * 0.5f, top, thickness, bottom - top), lineColor);
                    }
                }
            }

            // Accent nucleus: the pitch falls after mora N (1-based). 0 = heiban (no fall).
            int? nucleus = phrase.AccentType;
            if (nucleus.HasValue && nucleus.Value > 0 && nucleus.Value <= count)
            {
                float xn = x0 + nucleus.Value * MoraCell;
                EditorGUI.DrawRect(new Rect(xn - 1f, rect.y + 2f, 2f, yLow - rect.y), nucleusColor);
                EditorGUI.DrawRect(new Rect(xn - 4f, rect.y + 2f, 8f, 4f), nucleusColor);
            }
        }

        // ---- phonemes

        void DrawPhonemes()
        {
            if (_phonemes != null) DrawSelectableRow("Phonemes", _phonemes);
            if (_prosody != null) DrawSelectableRow("Prosody symbols", _prosody);
            if (!string.IsNullOrEmpty(_phonemeError))
            {
                EditorGUILayout.HelpBox(_phonemeError, MessageType.Warning);
            }
        }

        // ---- backend info

        void DrawBackendInfo()
        {
            EditorGUILayout.LabelField("Backend", _backendName ?? "-");
            EditorGUILayout.LabelField("Real inference", _backendReal ? "Yes" : "No");
            EditorGUILayout.LabelField("ABI version", _backendAbi.ToString());
            if (!_backendReal)
            {
                EditorGUILayout.HelpBox("This backend does not perform real Mecari inference. The output is NOT a real analysis.", MessageType.Warning);
            }
            DrawSelectableRow("Model", _modelInfo ?? "-");
            _buildInfoFoldout = EditorGUILayout.Foldout(_buildInfoFoldout, "Build info", true);
            if (_buildInfoFoldout)
            {
                _buildInfoScroll = EditorGUILayout.BeginScrollView(_buildInfoScroll, GUILayout.MaxHeight(90));
                EditorGUILayout.SelectableLabel(_backendBuildInfo ?? string.Empty, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
            }
        }

        void DrawLoadedAnalyzers()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var names = new List<string>();
                foreach (var key in _analyzers.Keys) names.Add(key.ToString());
                EditorGUILayout.LabelField("Loaded analyzers", names.Count == 0 ? "(none)" : string.Join(", ", names));
                using (new EditorGUI.DisabledScope(_busy || _analyzers.Count == 0))
                {
                    if (GUILayout.Button("Unload all", GUILayout.Width(90)))
                    {
                        DisposeAnalyzers();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }
    }
}
