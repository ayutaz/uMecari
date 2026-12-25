using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    public sealed class ScenarioWindow : EditorWindow
    {
        [Serializable]
        sealed class Line
        {
            public string id, locale, text, sourceHash, fingerprint, warning, braille, spacedKana, reverse;
            public List<ScenarioRuby> proposal = new List<ScenarioRuby>();
            public List<ScenarioRuby> ruby = new List<ScenarioRuby>();
            public bool confirmed;
        }

        [Serializable]
        sealed class Review
        {
            public int schemaVersion = 1;
            public List<Line> lines = new List<Line>();
            public List<Line> history = new List<Line>();
            public string dictionary = "";
            public bool wholeKanjiRun = true;
        }

        [Serializable]
        sealed class Data
        {
            public int schemaVersion = 1;
            public string offsetUnit = "utf16";
            public string id, locale, text, display, braille, spacedKana, reverse;
            public List<ScenarioRuby> ruby;
        }

        [SerializeField] Review review = new Review();
        [SerializeField] string source, idColumn = "id", textColumn = "text", localeColumn = "locale";
        [SerializeField] string target = "ja", filter = "", message = "";
        [SerializeField] bool pending, includeBraille, spreadsheet, checkpoint;
        bool boundary => review.wholeKanjiRun;
        [SerializeField] int grade, page;
        [SerializeField] RubyFormat format;
        Vector2 scroll;
        CancellationTokenSource operation;
        const int PageSize = 12;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [MenuItem("Tools/uMecari/Scenario")]
        public static void Open() => GetWindow<ScenarioWindow>("uMecari • 台詞");

        void OnDisable() => operation?.Cancel();

        void OnGUI()
        {
            if (operation != null)
            {
                EditorGUILayout.HelpBox(message, MessageType.Info);
                if (GUILayout.Button("中断")) operation.Cancel();
                return;
            }
            try { Draw(); }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { message = e.Message; }
        }

        void Draw()
        {
            EditorGUILayout.LabelField("1   台詞とモデル", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("CSV / TSV を選択"))
                {
                    var path = EditorUtility.OpenFilePanel("台詞", "", "");
                    if (path != "") source = path;
                }
                if (GUILayout.Button("Model Manager")) MecariModelManagerWindow.Open();
                if (GUILayout.Button("校正ファイルを開く"))
                {
                    var path = EditorUtility.OpenFilePanel("校正", "", "json");
                    if (path != "")
                    {
                        var saved = JsonUtility.FromJson<Review>(ScenarioTable.ReadUtf8(path));
                        if (saved == null || saved.schemaVersion != 1 || saved.lines == null ||
                            saved.lines.Any(x => x == null || x.text == null || x.id == null || x.locale == null))
                            throw new FormatException("校正データを読み込めません。");
                        var keys = new HashSet<(string,string)>();
                        if (saved.history == null || saved.dictionary == null ||
                            saved.lines.Any(x => !keys.Add((x.id, x.locale))))
                            throw new FormatException("校正履歴または ID に問題があります。");
                        foreach (var x in saved.lines.Concat(saved.history))
                        {
                            if (x == null || string.IsNullOrWhiteSpace(x.id) || string.IsNullOrWhiteSpace(x.locale) ||
                                x.text == null || x.sourceHash != Hash(x.text) || x.ruby == null || x.proposal == null)
                                throw new FormatException("校正本文の照合に失敗しました。");
                            if (x.ruby.Count > 0) ScenarioRuby.Validate(x.text, x.ruby);
                            if (x.proposal.Count > 0) ScenarioRuby.Validate(x.text, x.proposal);
                        }
                        Undo.RecordObject(this, "Open review");
                        review = saved;
                        page = 0;
                    }
                }
            }
            EditorGUILayout.LabelField(Path.GetFileName(source) ?? "");
            using (new EditorGUILayout.HorizontalScope())
            {
                idColumn = EditorGUILayout.TextField(idColumn);
                localeColumn = EditorGUILayout.TextField(localeColumn);
                textColumn = EditorGUILayout.TextField(textColumn);
                target = EditorGUILayout.TextField(target);
            }
            if (GUILayout.Button("取り込み / 差分を確認")) Import();
            EditorGUILayout.LabelField("2   作品辞書（表記・読み・任意のアクセントをタブで区切る）", EditorStyles.boldLabel);
            string tsv = EditorGUILayout.TextArea(review.dictionary, GUILayout.Height(48));
            if (tsv != review.dictionary)
            {
                Undo.RecordObject(this, "Edit dictionary");
                review.dictionary = tsv;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                review.wholeKanjiRun = EditorGUILayout.ToggleLeft("隣が漢字なら適用しない", boundary);
                if (GUILayout.Button("作品辞書を編集")) ProjectDictionaryWindow.Open();
                if (GUILayout.Button("辞書を開く"))
                {
                    string path = EditorUtility.OpenFilePanel("辞書", "", "tsv");
                    if (path != "")
                    {
                        string value = ScenarioTable.ReadUtf8(path);
                        var parsed = MecariDictionary.Parse(value);
                        Undo.RecordObject(this, "Load dictionary");
                        review.dictionary = value;
                        message = $"重複 {parsed.DuplicateCount} 件（後勝ち）";
                    }
                }
                if (GUILayout.Button("辞書を保存")) Save("dictionary", "tsv", MecariDictionary.Parse(review.dictionary).ToTsv());
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("先頭1行を試す")) Generate(true);
                if (GUILayout.Button("差分生成 / 再開")) Generate(false);
                if (GUILayout.Button("校正を別名保存")) Save("review", "json", JsonUtility.ToJson(review, true));
            }
            checkpoint = EditorGUILayout.ToggleLeft("中間保存（64件ごとに新しい校正 JSON を作成）", checkpoint);
            spreadsheet = EditorGUILayout.ToggleLeft("表計算用に数式の先頭を保護（CSV / TSV のみ）", spreadsheet);
            includeBraille = EditorGUILayout.ToggleLeft("確定済みの平文に点字を追加（別途取得済みのデータと拡張 DLL が必要）", includeBraille);
            grade = EditorGUILayout.IntSlider("既習の学年まで除外", grade, 0, 6);
            format = (RubyFormat)EditorGUILayout.EnumPopup("表示形式", format);
            using (new EditorGUILayout.HorizontalScope())
            {
                filter = EditorGUILayout.TextField("検索", filter);
                pending = EditorGUILayout.ToggleLeft("未確定 / 警告", pending, GUILayout.Width(120));
                if (GUILayout.Button("JSON Lines")) Export(false);
                if (GUILayout.Button("表示列を追加")) Export(true);
            }
            EditorGUILayout.HelpBox(message ?? "", MessageType.Info);
            var rows = review.lines.Where(x => (x.id.Contains(filter) || x.text.Contains(filter)) &&
                (!pending || !x.confirmed || !string.IsNullOrEmpty(x.warning))).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("前")) page--;
                int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
                page = Mathf.Clamp(page, 0, pages - 1);
                GUILayout.Label($"{page + 1} / {pages}   {rows.Count}件");
                if (GUILayout.Button("次") && page < pages - 1) page++;
            }
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            foreach (var line in rows.Skip(page * PageSize).Take(PageSize)) DrawLine(line);
        }

        void DrawLine(Line line)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            EditorGUILayout.LabelField(line.id + (line.confirmed ? "   確定" : "   未確定"), EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(line.text, EditorStyles.wordWrappedLabel, GUILayout.MinHeight(32));
            if (!string.IsNullOrEmpty(line.warning))
            {
                EditorGUILayout.HelpBox(line.warning, MessageType.Warning);
                var old = review.history.LastOrDefault(x => x.id == line.id && x.locale == line.locale);
                if (old != null) EditorGUILayout.LabelField("旧本文", old.text);
                if (GUILayout.Button("警告を解除し再生成対象にする（旧本文は履歴に保持）"))
                {
                    Undo.RecordObject(this, "Clear conflict");
                    line.warning = line.fingerprint = "";
                }
                return;
            }
            if (string.IsNullOrEmpty(line.fingerprint)) return;
            EditorGUILayout.LabelField("提案", ScenarioRuby.Format(line.text, line.proposal));
            foreach (var s in line.ruby)
            {
                using var group = new EditorGUILayout.HorizontalScope();
                string word = line.text.Substring(s.start, s.end - s.start);
                string next = EditorGUILayout.TextField(word + " / " + s.origin, s.reading);
                if (next != s.reading)
                {
                    Undo.RecordObject(this, "Correct ruby");
                    s.reading = next;
                    s.origin = "manual";
                    line.confirmed = false;
                }
                if (GUILayout.Button("辞書へ", GUILayout.Width(68)))
                {
                    int count = review.lines.Count(x => x.text.Contains(word));
                    if (EditorUtility.DisplayDialog("辞書に追加", $"{word} → {s.reading}   表記を含む台詞 {count}件", "追加", "戻る"))
                    {
                        var d = MecariDictionary.Parse(review.dictionary);
                        d.Add(word, s.reading);
                        Undo.RecordObject(this, "Add dictionary entry");
                        review.dictionary = d.ToTsv();
                    }
                }
            }
            string display;
            try { display = ScenarioRuby.Format(line.text, line.ruby, format, grade); }
            catch (ArgumentException e) { EditorGUILayout.HelpBox(e.Message, MessageType.Warning); return; }
            EditorGUILayout.SelectableLabel(display, EditorStyles.wordWrappedLabel, GUILayout.MinHeight(30));
            if (!string.IsNullOrEmpty(line.braille))
                EditorGUILayout.SelectableLabel($"{line.spacedKana}\n{line.braille}\n{line.reverse}", GUILayout.Height(62));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("確定")) { Undo.RecordObject(this, "Confirm"); line.confirmed = true; }
                if (GUILayout.Button("ルビなしで確定"))
                {
                    Undo.RecordObject(this, "No ruby");
                    line.ruby.Clear();
                    line.confirmed = true;
                }
                if (GUILayout.Button("修正解除"))
                {
                    Undo.RecordObject(this, "Reset");
                    line.ruby = Copy(line.proposal);
                    line.confirmed = false;
                }
            }
        }

        static List<ScenarioRuby> Copy(List<ScenarioRuby> items) =>
            items.ConvertAll(s => new ScenarioRuby(s.start, s.end, s.reading, s.origin));

        char Separator => string.Equals(Path.GetExtension(source), ".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : ',';

        List<string[]> Read(out int id, out int locale, out int text)
        {
            var rows = ScenarioTable.Parse(ScenarioTable.ReadUtf8(source), Separator);
            if (rows.Count == 0 || rows[0].Distinct().Count() != rows[0].Length) throw new FormatException("ヘッダーが空または重複しています。");
            id = Array.IndexOf(rows[0], idColumn);
            locale = Array.IndexOf(rows[0], localeColumn);
            text = Array.IndexOf(rows[0], textColumn);
            if (id < 0 || locale < 0 || text < 0 || id == locale || locale == text || id == text)
                throw new FormatException("ID・言語・本文の列を確認してください。");
            if (target != "ja" && !target.StartsWith("ja-", StringComparison.Ordinal)) throw new FormatException("日本語の locale を指定してください。");
            var keys = new HashSet<(string, string)>();
            for (int i = 1; i < rows.Count; i++)
            {
                string[] row = rows[i];
                if (row.Length == 1 && row[0] == "") continue;
                if (row.Length != rows[0].Length || string.IsNullOrWhiteSpace(row[id]) || string.IsNullOrWhiteSpace(row[locale]) ||
                    !keys.Add((row[id], row[locale]))) throw new FormatException($"レコード {i + 1} の列数・ID・言語または重複を確認してください。");
            }
            return rows;
        }

        void Import()
        {
            var rows = Read(out int id, out int locale, out int text);
            var previous = review.lines.ToDictionary(x => (x.id, x.locale));
            var next = new List<Line>();
            var history = new List<Line>(review.history);
            foreach (var row in rows.Skip(1))
            {
                if (row.Length == 1 || row[locale] != target) continue;
                previous.TryGetValue((row[id], target), out var old);
                if (old == null)
                    old = history.LastOrDefault(x => x.id == row[id] && x.locale == target);
                if (old != null && old.text == row[text])
                {
                    history.Remove(old);
                    next.Add(old);
                    continue;
                }
                next.Add(new Line
                {
                    id = row[id], locale = target, text = row[text], sourceHash = Hash(row[text]),
                    warning = old != null && (!string.IsNullOrEmpty(old.warning) || old.confirmed || old.ruby.Any(x => x.origin == "manual"))
                        ? "本文変更。以前の校正は適用していません。旧本文は履歴に保持しています。" : ""
                });
            }
            Undo.RecordObject(this, "Import scenario");
            var retained = new HashSet<Line>(next);
            history.AddRange(review.lines.Where(x => !retained.Contains(x)));
            review.history = history;
            review.lines = next;
            page = 0;
            message = $"日本語 {next.Count} 件。確定前に自動提案を確認してください。";
        }

        static string Hash(string text)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Utf8.GetBytes(text)));
        }

        string Version() => Hash("ruby-2\n" + MecariModelCatalog.Get(MecariModel.Readings).Sha256 +
            "\n" + boundary + "\n" + review.dictionary);

        async void Generate(bool preview)
        {
            using var cancel = new CancellationTokenSource();
            operation = cancel;
            try
            {
                string folder = checkpoint && !preview ? EditorUtility.OpenFolderPanel("中間保存先", "", "") : null;
                if (folder == "") return;
                string run = Guid.NewGuid().ToString("N");
                var dictionary = MecariDictionary.Parse(review.dictionary);
                string version = Version();
                var token = cancel.Token;
                var manager = MecariEditorModels.Manager;
                using var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.Readings,
                    new MecariSettings { ModelManager = manager }, cancellationToken: token);
                if (includeBraille && (!File.Exists(MecariOptionalModels.PathFor(MecariOptionalModel.Tenji, manager)) ||
                    !File.Exists(MecariOptionalModels.PathFor(MecariOptionalModel.Whitespace, manager))))
                    throw new FileNotFoundException("Model Manager で Tenji と Whitespace を取得してください。");
                string model = includeBraille ? await MecariOptionalModels.EnsureAsync(MecariOptionalModel.Tenji, manager, token) : null;
                string spaces = includeBraille ? await MecariOptionalModels.EnsureAsync(MecariOptionalModel.Whitespace, manager, token) : null;
                using var braille = includeBraille ? await Task.Run(() => new MecariBraille(
                    File.ReadAllBytes(model), File.ReadAllBytes(spaces)), token) : null;
                int done = 0;
                bool wholeRun = boundary;
                var lines = review.lines;
                int cursor = 0;
                while (cursor < lines.Count)
                {
                    token.ThrowIfCancellationRequested();
                    // Snapshot only plain values. The worker never mutates the serialized review.
                    var targets = new List<Line>(32);
                    while (cursor < lines.Count && targets.Count < (preview ? 1 : 32))
                    {
                        var line = lines[cursor++];
                        if (!string.IsNullOrEmpty(line.warning) || (line.fingerprint == version &&
                            (braille == null || !line.confirmed || !string.IsNullOrEmpty(line.braille)))) continue;
                        targets.Add(line);
                    }
                    if (targets.Count == 0) break;
                    var items = targets.Select(x => new Line { text = x.text, confirmed = x.confirmed }).ToArray();
                    await Task.Run(() =>
                    {
                        foreach (var item in items)
                        {
                            token.ThrowIfCancellationRequested();
                            try
                            {
                                item.proposal = ScenarioRuby.Generate(item.text, analyzer, dictionary, wholeRun);
                                if (braille == null || !item.confirmed || item.text.Length == 0) continue;
                                if (item.text.IndexOfAny(new[] { '<', '{', '\\', '\r', '\n' }) >= 0)
                                    throw new FormatException("変数、改行、タグを解決してから点字を生成してください。");
                                item.spacedKana = braille.ToSpacedKana(item.text).Output;
                                item.braille = braille.ToBraille(item.text).Output;
                                if (MecariBraille.KanaToBraille(item.spacedKana).Output != item.braille)
                                    throw new FormatException("点字変換結果が一致しません。");
                                item.reverse = MecariBraille.BrailleToHiragana(item.braille).Output;
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception e) { item.warning = e.Message; }
                        }
                    }, token);
                    token.ThrowIfCancellationRequested();
                    if (review.lines != lines || Version() != version)
                        throw new InvalidOperationException("処理中に校正または辞書が変更されました。再開してください。");
                    for (int i = 0; i < items.Length; i++)
                    {
                        var line = targets[i];
                        var item = items[i];
                        if (line.text != item.text || line.confirmed != item.confirmed)
                            throw new InvalidOperationException("本文または確定状態が変更されました。再開してください。");
                        if (!string.IsNullOrEmpty(item.warning))
                        {
                            line.warning = item.warning;
                            continue;
                        }
                        line.proposal = item.proposal;
                        if (!line.confirmed && !line.ruby.Any(x => x.origin == "manual")) line.ruby = Copy(item.proposal);
                        line.fingerprint = version;
                        if (item.braille != null)
                        {
                            line.braille = item.braille;
                            line.spacedKana = item.spacedKana;
                            line.reverse = item.reverse;
                        }
                    }
                    done += items.Length;
                    message = $"処理 {done} 件   {targets[targets.Count - 1].id}";
                    if (preview) break;
                    if (folder != null && done % 64 == 0)
                    {
                        string json = JsonUtility.ToJson(review);
                        string path = Path.Combine(folder, $"review-{run}-{done:D8}.json");
                        await Task.Run(() => ScenarioTable.Save(path, json));
                    }
                    Repaint();
                    await Task.Yield();
                }
                message = $"処理 {done} 件、警告 {review.lines.Count(x => !string.IsNullOrEmpty(x.warning))} 件。";
            }
            catch (OperationCanceledException) { message = "中断しました。校正を保存して再開できます。"; }
            catch (Exception e) { message = e.Message; }
            finally { operation = null; if (this) Repaint(); }
        }

        void Save(string name, string extension, string content)
        {
            var path = EditorUtility.SaveFilePanel("別ファイルに保存", "", name, extension);
            if (path == "") return;
            ScenarioTable.Save(path, content);
            message = Path.GetFileName(path) + " を保存しました。";
        }

        void Export(bool table)
        {
            var rows = Read(out int id, out int locale, out int text);
            var index = review.lines.ToDictionary(x => (x.id, x.locale));
            var output = new StringBuilder();
            var records = new List<string[]>();
            string version = Version();
            if (rows[0].Contains("umecari_display")) throw new FormatException("表示列が既にあります。");
            records.Add(rows[0].Concat(new[] { "umecari_display" }).ToArray());
            foreach (var row in rows.Skip(1))
            {
                if (row.Length == 1) { records.Add(row); continue; }
                string display = row[text];
                if (row[locale] == target)
                {
                    if (!index.TryGetValue((row[id], target), out var x) || x.text != row[text] ||
                        x.fingerprint != version || !string.IsNullOrEmpty(x.warning) ||
                        (includeBraille && x.text.Length > 0 && (!x.confirmed || string.IsNullOrEmpty(x.braille))))
                        throw new InvalidOperationException($"ID {row[id]} の再取込、生成または確認が必要です。");
                    display = ScenarioRuby.Format(x.text, x.ruby, format, grade);
                    output.Append(JsonUtility.ToJson(new Data
                    {
                        id = x.id, locale = x.locale, text = x.text, display = display,
                        ruby = x.ruby.Where(s => s.reading != "").ToList(),
                        spacedKana = includeBraille ? x.spacedKana : "", braille = includeBraille ? x.braille : "",
                        reverse = includeBraille ? x.reverse : ""
                    })).Append('\n');
                }
                records.Add(row.Concat(new[] { display }).ToArray());
            }
            if (table) Save("display", Separator == ',' ? "csv" : "tsv", ScenarioTable.Write(records, Separator, spreadsheet));
            else Save("dialogue", "jsonl", output.ToString());
        }
    }
}
