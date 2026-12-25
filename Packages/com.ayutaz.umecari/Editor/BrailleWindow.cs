using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    public sealed class BrailleWindow : EditorWindow
    {
        string source = "東京の23区", kana = "とーきょーの 23く", cells = "", reverse = "", warning = "";
        CancellationTokenSource operation;

        [MenuItem("Tools/uMecari/Braille")]
        public static void Open() => GetWindow<BrailleWindow>("uMecari • 日本語点字");

        void OnDisable() => operation?.Cancel();

        void OnGUI()
        {
            EditorGUILayout.HelpBox("拡張ネイティブライブラリが必要です。逆変換で元の漢字は復元できません。", MessageType.Info);
            using (new EditorGUI.DisabledScope(operation != null))
            {
                EditorGUILayout.LabelField("原文");
                source = EditorGUILayout.TextArea(source);
                if (GUILayout.Button("原文から変換（取得済みの Tenji と Whitespace）")) ConvertSource();
                if (GUILayout.Button("Model Manager")) MecariModelManagerWindow.Open();
                EditorGUILayout.LabelField("分かち書き済みかな");
                kana = EditorGUILayout.TextArea(kana);
                if (GUILayout.Button("かなから変換（モデル不要）"))
                {
                    warning = reverse = cells = "";
                    try
                    {
                        cells = MecariBraille.KanaToBraille(kana).Output;
                        reverse = MecariBraille.BrailleToHiragana(cells).Output;
                    }
                    catch (Exception e) { warning = e.Message; }
                }
                EditorGUILayout.LabelField("日本語点字");
                cells = EditorGUILayout.TextArea(cells);
                if (GUILayout.Button("逆変換（モデル不要）"))
                {
                    warning = reverse = "";
                    try { reverse = MecariBraille.BrailleToHiragana(cells).Output; }
                    catch (Exception e) { warning = e.Message; }
                }
                EditorGUILayout.LabelField("逆変換");
                EditorGUILayout.SelectableLabel(reverse, EditorStyles.wordWrappedLabel);
            }
            if (operation != null && GUILayout.Button("中断")) operation.Cancel();
            if (!string.IsNullOrEmpty(warning)) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }

        async void ConvertSource()
        {
            using var cancel = new CancellationTokenSource();
            operation = cancel;
            warning = kana = cells = reverse = "";
            try
            {
                var token = cancel.Token;
                var cache = MecariEditorModels.Manager;
                var offline = new MecariModelManager(cache.CacheDirectory) { OfflineMode = true };
                string model = await MecariOptionalModels.EnsureAsync(MecariOptionalModel.Tenji, offline, token);
                string spaces = await MecariOptionalModels.EnsureAsync(MecariOptionalModel.Whitespace, offline, token);
                string text = source;
                var result = await Task.Run(() =>
                {
                    using var converter = new MecariBraille(File.ReadAllBytes(model), File.ReadAllBytes(spaces));
                    var spaced = converter.ToSpacedKana(text);
                    token.ThrowIfCancellationRequested();
                    var direct = converter.ToBraille(text);
                    if (direct.Output != MecariBraille.KanaToBraille(spaced.Output).Output)
                        throw new FormatException("直接変換と二段変換が一致しません。");
                    return (spaced.Output, direct.Output, MecariBraille.BrailleToHiragana(direct.Output).Output);
                }, token);
                token.ThrowIfCancellationRequested();
                (kana, cells, reverse) = result;
            }
            catch (OperationCanceledException) { warning = "中断しました。"; }
            catch (Exception e) { warning = e.Message; }
            finally { operation = null; if (this) Repaint(); }
        }
    }
}
