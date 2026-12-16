using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using UMecari;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UMecari.Samples.Batch
{
    /// <summary>
    /// Batch analysis with progress and cancellation.
    /// Analyzes every non-empty line of the text area with
    /// <see cref="MecariAnalyzer.AnalyzeBatchAsync"/>, shows a progress bar, a Cancel button and
    /// the elapsed time. Create an empty GameObject and add this component.
    /// </summary>
    [AddComponentMenu("uMecari/Samples/Batch Analysis Sample")]
    public sealed class BatchAnalysisSample : MonoBehaviour
    {
        [Tooltip("Model to load (downloaded and cached on first use).")]
        [SerializeField] MecariModel model = MecariModel.PronsPitch;

        [Tooltip("Optional font with Japanese glyphs. The IMGUI default font may not render Japanese on every platform.")]
        [SerializeField] Font japaneseFont = null;

        [Tooltip("UI scale. 0 = automatic (based on Screen.dpi).")]
        [SerializeField, Range(0f, 4f)] float uiScale = 0f;

        [Tooltip("Maximum parallel analyses. 0 = MecariSettings.DefaultMaxConcurrency.")]
        [SerializeField, Range(0, 32)] int maxConcurrency = 0;

        [Tooltip("Analyze the list this many times (to make the batch long enough to see progress / cancel).")]
        [SerializeField, Range(1, 200)] int repeat = 20;

        [Tooltip("Maximum number of result rows drawn (drawing thousands of IMGUI labels is slow).")]
        [SerializeField] int maxRowsShown = 200;

        [SerializeField, TextArea(6, 12)]
        string sentences =
            "東京都に住んでいます。\n" +
            "今日はいい天気ですね。\n" +
            "明日の会議は午後3時から始まります。\n" +
            "このリンゴは一個100円です。\n" +
            "彼は日本語を勉強しています。\n" +
            "新しいゲームを作りました。\n" +
            "駅まで歩いて10分かかります。\n" +
            "吾輩は猫である。名前はまだ無い。";

        MecariAnalyzer _analyzer;
        readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        CancellationTokenSource _runCts;
        bool _busy;
        bool _destroyed;
        bool _runRequested; // set by the Run button, started in Update (keeps IMGUI layout stable)

        string _status = "";
        string _downloadLabel = "";
        int _completed;
        int _total;
        readonly Stopwatch _stopwatch = new Stopwatch();
        readonly List<string> _rows = new List<string>();
        int _resultCount;

        Vector2 _inputScroll;
        Vector2 _resultScroll;
        GUISkin _skin;
        GUIStyle _centered;

        // ------------------------------------------------------------------ lifecycle

        async void Start()
        {
            try
            {
                await LoadModelAsync();
            }
            catch (OperationCanceledException) when (_destroyed)
            {
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        void Update()
        {
            if (!_runRequested) return;
            _runRequested = false;
            RunBatch();
        }

        void OnDestroy()
        {
            _destroyed = true;
            _lifetimeCts.Cancel(); // also cancels _runCts (linked)

            // Never dispose the analyzer while the batch is still running: the pending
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
                    ? $"準備完了 / Ready ({created.ModelInfo}, backend {created.Backend.Name})"
                    : $"WARNING: backend '{created.Backend.Name}' is not real inference (test backend).";
            }
            finally
            {
                _downloadLabel = "";
                EndOperation(created);
            }
        }

        /// <summary>UI entry point for the Run button (started from Update).</summary>
        async void RunBatch()
        {
            MecariAnalyzer analyzer = _analyzer;
            if (_busy || analyzer == null || _destroyed) return;

            List<string> texts = CollectTexts();
            if (texts.Count == 0)
            {
                _status = "入力が空です / No sentences";
                return;
            }

            _busy = true;
            _rows.Clear();
            _resultCount = 0;
            _completed = 0;
            _total = texts.Count;
            _status = $"解析中 / Analyzing {texts.Count} sentences...";

            // Per-run source linked to the component lifetime: Cancel button or OnDestroy.
            _runCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            // Created on the main thread: progress callbacks are posted back to the main thread.
            var progress = new Progress<MecariBatchProgress>(p =>
            {
                // Callbacks can arrive out of order; never move the bar backwards.
                if (p.Completed > _completed) _completed = p.Completed;
                _total = p.Total;
            });

            _stopwatch.Restart();
            try
            {
                IReadOnlyList<MecariAnalysisResult> results =
                    await analyzer.AnalyzeBatchAsync(texts, maxConcurrency, progress, _runCts.Token);
                _stopwatch.Stop();
                if (_destroyed) return;

                ShowResults(results);
                _completed = results.Count;
                double ms = _stopwatch.Elapsed.TotalMilliseconds;
                _status = $"完了 / Done: {results.Count} sentences in {ms:0} ms ({ms / Math.Max(1, results.Count):0.00} ms/sentence)";
            }
            catch (OperationCanceledException)
            {
                _stopwatch.Stop();
                if (!_destroyed)
                    _status = $"キャンセルしました / Cancelled after {_stopwatch.Elapsed.TotalMilliseconds:0} ms ({_completed}/{_total} done)";
            }
            catch (Exception e)
            {
                _stopwatch.Stop();
                if (!_destroyed) ReportError(e);
                else Debug.LogException(e);
            }
            finally
            {
                _runCts.Dispose();
                _runCts = null;
                EndOperation(analyzer);
            }
        }

        void CancelBatch()
        {
            // Analyses already running finish; the batch then completes with OperationCanceledException.
            _runCts?.Cancel();
            _status = "キャンセル中 / Cancelling...";
        }

        List<string> CollectTexts()
        {
            var lines = new List<string>();
            foreach (string raw in (sentences ?? string.Empty).Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Trim().Length > 0) lines.Add(line);
            }
            var texts = new List<string>(lines.Count * Mathf.Max(1, repeat));
            for (int r = 0; r < Mathf.Max(1, repeat); r++) texts.AddRange(lines);
            return texts;
        }

        void ShowResults(IReadOnlyList<MecariAnalysisResult> results)
        {
            _rows.Clear();
            _resultCount = results.Count;
            int shown = Mathf.Min(results.Count, Mathf.Max(0, maxRowsShown));
            for (int i = 0; i < shown; i++)
            {
                MecariAnalysisResult r = results[i];
                string accent = r.HasPitchAccent ? $"  [{r.AccentPhrases.Count} accent phrases]" : "";
                _rows.Add($"{i + 1}. {r.Text}\n    → {MecariKana.ToKatakana(r.Pronunciation)}{accent}");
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
            if (_centered == null) _centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };

            float scale = uiScale > 0f ? uiScale : Mathf.Clamp(Screen.dpi / 120f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var area = new Rect(10f, 10f, Screen.width / scale - 20f, Screen.height / scale - 20f);

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("uMecari — Batch Analysis");
            GUILayout.Label(_status);
            if (_downloadLabel.Length > 0) GUILayout.Label(_downloadLabel);

            GUILayout.Label("1行に1文 / One sentence per line");
            GUI.enabled = !_busy;
            _inputScroll = GUILayout.BeginScrollView(_inputScroll, GUILayout.Height(120f));
            sentences = GUILayout.TextArea(sentences ?? string.Empty, GUILayout.ExpandHeight(true));
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Repeat ×{repeat}", GUILayout.Width(100f));
            repeat = Mathf.RoundToInt(GUILayout.HorizontalSlider(repeat, 1f, 200f));
            GUILayout.Label(maxConcurrency == 0 ? "Concurrency: default" : $"Concurrency: {maxConcurrency}", GUILayout.Width(150f));
            maxConcurrency = Mathf.RoundToInt(GUILayout.HorizontalSlider(maxConcurrency, 0f, 16f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = !_busy && _analyzer != null;
            if (GUILayout.Button("実行 / Run", GUILayout.Height(32f))) _runRequested = true;
            GUI.enabled = _busy && _runCts != null && !_runCts.IsCancellationRequested;
            if (GUILayout.Button("キャンセル / Cancel", GUILayout.Height(32f))) CancelBatch();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (_total > 0) DrawProgressBar();
            if (_stopwatch.IsRunning) GUILayout.Label($"経過 / Elapsed: {_stopwatch.Elapsed.TotalSeconds:0.00} s");

            if (_rows.Count > 0)
            {
                string more = _resultCount > _rows.Count ? $" (showing first {_rows.Count} of {_resultCount})" : "";
                GUILayout.Label($"結果 / Results{more}");
                _resultScroll = GUILayout.BeginScrollView(_resultScroll);
                foreach (string row in _rows) GUILayout.Label(row);
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        void DrawProgressBar()
        {
            float fraction = _total > 0 ? Mathf.Clamp01((float)_completed / _total) : 0f;
            Rect r = GUILayoutUtility.GetRect(100f, 22f, GUILayout.ExpandWidth(true));
            GUI.Box(r, GUIContent.none);
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(0.3f, 0.65f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, (r.width - 4f) * fraction, r.height - 4f), Texture2D.whiteTexture);
                GUI.color = old;
            }
            GUI.Label(r, $"{_completed} / {_total}  ({fraction * 100f:0}%)", _centered);
        }
    }
}
