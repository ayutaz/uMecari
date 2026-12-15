#nullable enable
using System;
using System.Text;
using System.Threading;
using UMecari;
using UnityEngine;

namespace UMecari.Demo
{
    /// <summary>
    /// Minimal interactive demo (IMGUI) used by the repository's demo scene.
    /// Downloads/caches the prons_pitch model on first use and shows the pronunciation,
    /// tokens and lexical pitch pattern. The CI smoke test lives in <see cref="MecariSmokeRunner"/>.
    /// </summary>
    public sealed class MecariDemo : MonoBehaviour
    {
        [SerializeField] private MecariModel model = MecariModel.PronsPitch;
        [SerializeField, TextArea] private string text = MecariSmokeRunner.DefaultText;
        [Tooltip("Optional font with Japanese glyphs (the default IMGUI font may lack them on some platforms).")]
        [SerializeField] private Font? japaneseFont;

        private MecariAnalyzer? _analyzer;
        private CancellationTokenSource? _cts;
        private bool _busy;
        private string _status = "Press Analyze / 解析ボタンを押してください";
        private string _output = string.Empty;
        private Vector2 _scroll;

        private async void Analyze()
        {
            if (_busy) return;
            _busy = true;
            _cts ??= new CancellationTokenSource();
            try
            {
                if (_analyzer == null)
                {
                    _status = "Loading model / モデル読み込み中...";
                    var progress = new Progress<MecariDownloadProgress>(p =>
                        _status = p.Fraction.HasValue
                            ? $"Downloading {p.Model}: {p.Fraction.Value:P0}"
                            : $"Downloading {p.Model}: {p.BytesReceived / 1024} KiB");
                    _analyzer = await MecariAnalyzer.CreateAsync(model, null, progress, _cts.Token);
                    if (this == null) { _analyzer.Dispose(); return; }
                }

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = await _analyzer.AnalyzeAsync(text, _cts.Token);
                sw.Stop();
                if (this == null) return;
                _status = $"{_analyzer.Backend.Name} (real={_analyzer.Backend.IsRealInference}) {sw.Elapsed.TotalMilliseconds:0.0} ms";
                _output = Format(result);
            }
            catch (OperationCanceledException)
            {
                _status = "Cancelled";
            }
            catch (Exception e)
            {
                _status = "Error: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                _busy = false;
            }
        }

        private static string Format(MecariAnalysisResult r)
        {
            var sb = new StringBuilder();
            sb.Append("Pronunciation: ").AppendLine(r.Pronunciation);
            sb.Append("Katakana: ").AppendLine(MecariKana.ToKatakana(r.Pronunciation));
            sb.AppendLine();
            sb.AppendLine("Tokens:");
            foreach (var t in r.Tokens)
                sb.Append("  ").Append(t.Surface).Append(" / ").Append(t.Pronunciation)
                  .Append("  [").Append(t.Start).Append(',').Append(t.End).AppendLine(")");
            if (r.AccentPhrases.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Accent phrases (lexical accent, not acoustic F0):");
                foreach (var p in r.AccentPhrases)
                {
                    sb.Append("  ").Append(p.Text).Append(" ").Append(p.Pronunciation)
                      .Append(" accent=").Append(p.AccentType.HasValue ? p.AccentType.Value.ToString() : "?")
                      .Append(" ");
                    foreach (bool h in p.GetPitchPattern()) sb.Append(h ? 'H' : 'L');
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        private void OnGUI()
        {
            if (MecariSmokeRunner.IsRunning)
            {
                GUILayout.Label("Running smoke test...");
                return;
            }

            if (japaneseFont != null) GUI.skin.font = japaneseFont;
            GUILayout.BeginArea(new Rect(10, 10, Screen.width - 20, Screen.height - 20));
            GUILayout.Label("uMecari demo (unofficial) - model: " + model);
            text = GUILayout.TextArea(text, GUILayout.MinHeight(48));
            GUI.enabled = !_busy;
            if (GUILayout.Button("Analyze / 解析", GUILayout.Height(32))) Analyze();
            GUI.enabled = true;
            GUILayout.Label(_status);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label(_output);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            // Dispose waits for in-flight native calls, so this is safe even while busy.
            _analyzer?.Dispose();
            _analyzer = null;
        }
    }
}
