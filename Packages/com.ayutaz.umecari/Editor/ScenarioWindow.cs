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
            public bool confirmed, mergeConflict;
            public string brailleVersion, brailleProof, correctedKana;
            public List<string> kanaHistory = new List<string>();
        }

        [Serializable]
        sealed class Review
        {
            public int schemaVersion = 1;
            public List<Line> lines = new List<Line>();
            public List<Line> history = new List<Line>();
            public string dictionary = "";
            public string alwaysRuby = "", neverRuby = "";
            public bool wholeKanjiRun = true;
        }

        [Serializable]
        sealed class Data
        {
            public int schemaVersion = 1;
            public string offsetUnit = "utf16";
            public string id, locale, text, display, braille, spacedKana, reverse;
            public string sourceHash, brailleVersion;
            public List<ScenarioRuby> ruby;
            public List<int> hiddenRubyStarts;
        }

        [SerializeField] Review review = new Review();
        [SerializeField] string boundSource, source, idColumn = "id", textColumn = "text", localeColumn = "locale";
        [SerializeField] string target = "ja", filter = "", message = "";
        [SerializeField] bool pending, includeBraille, spreadsheet, checkpoint;
        bool boundary => review.wholeKanjiRun;
        [SerializeField] int grade, page;
        [SerializeField] RubyFormat format;
        Vector2 scroll, panelScroll;
        CancellationTokenSource operation;
        const int PageSize = 12;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [MenuItem("Tools/uMecari/Scenario")]
        public static void Open() => GetWindow<ScenarioWindow>("uMecari • 台詞");

        // Docked panes may be narrower than the floating window minimum.
        static readonly Vector2 PanelSize = new Vector2(660, 620);
        void OnEnable()
        {
            minSize = PanelSize;
            Undo.undoRedoPerformed += InvalidateSelection;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= InvalidateSelection;
            InvalidateSelection();
            operation?.Cancel();
        }

        // Object identity matters even when a replacement has the same number of rows.
        [NonSerialized] List<Line> selected, selectedFrom;
        [NonSerialized] string selectedFilter;
        [NonSerialized] bool selectedPending;

        void InvalidateSelection()
        {
            selected = selectedFrom = null;
        }

        void OnGUI()
        {
            if (operation != null)
            {
                EditorGUILayout.HelpBox(message, MessageType.Info);
                if (GUILayout.Button("中断")) operation.Cancel();
                return;
            }
            try
            {
                if (position.width >= PanelSize.x && position.height >= PanelSize.y)
                {
                    Draw();
                    return;
                }
                using var panel = new EditorGUILayout.ScrollViewScope(panelScroll);
                panelScroll = panel.scrollPosition;
                using var content = new EditorGUILayout.VerticalScope(
                    GUILayout.MinWidth(PanelSize.x), GUILayout.MinHeight(PanelSize.y));
                Draw();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { message = e.Message; }
        }

        void OpenReview(string path)
        {
            var saved = JsonUtility.FromJson<Review>(ScenarioTable.ReadUtf8(path));
            if (saved == null || saved.schemaVersion != 1 || saved.lines == null ||
                saved.lines.Any(x => x == null || x.text == null || x.id == null || x.locale == null))
                throw new FormatException("校正データを読み込めません。");
            var keys = new HashSet<(string,string)>();
            if (saved.history == null || saved.dictionary == null ||
                saved.lines.Any(x => !keys.Add((x.id, x.locale))))
                throw new FormatException("校正履歴または ID に問題があります。");
            MecariDictionary.Parse(saved.dictionary);
            foreach (var x in saved.lines.Concat(saved.history))
            {
                if (x == null || string.IsNullOrWhiteSpace(x.id) || string.IsNullOrWhiteSpace(x.locale) ||
                    x.text == null || x.sourceHash != Hash(x.text) || x.ruby == null || x.proposal == null)
                    throw new FormatException("校正本文の照合に失敗しました。");
                if (x.ruby.Count > 0) ScenarioRuby.Validate(x.text, x.ruby);
                if (x.proposal.Count > 0) ScenarioRuby.Validate(x.text, x.proposal);
            }
            Undo.RecordObject(this, "Open review");
            InvalidateSelection();
            review = saved;
            boundSource = null;
            page = 0;
        }

        void Draw()
        {
            EditorGUILayout.LabelField("1   台詞とモデル", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("CSV / TSV を選択"))
                {
                    var path = EditorUtility.OpenFilePanel("台詞", "", "");
                    if (path != "")
                    {
                        Undo.RecordObject(this, "Select scenario");
                        source = path;
                    }
                }
                if (GUILayout.Button("Model Manager")) MecariModelManagerWindow.Open();
                if (GUILayout.Button("校正ファイルを開く"))
                {
                    var path = EditorUtility.OpenFilePanel("校正", "", "json");
                    if (path != "")
                    {
                        OpenReview(path);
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
            if (NeedsBinding())
            {
                EditorGUILayout.HelpBox("台本が変わりました。新規なら辞書と校正を分けます。移動や再開なら同じ作品として引き継いでください。", MessageType.Warning);
                using var choice = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button("別作品として開始") &&
                    EditorUtility.DisplayDialog("別作品", "現在の未保存の校正と辞書を閉じます。必要なら先に別名保存してください。", "開始", "戻る"))
                    Bind(false);
                if (GUILayout.Button("同じ作品として引き継ぐ")) Bind(true);
            }
            else if (GUILayout.Button("取り込み / 差分を確認")) Import();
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
                if (GUILayout.Button("辞書を保存"))
                {
                    MecariDictionary.Parse(review.dictionary);
                    Save("dictionary", "tsv", review.dictionary);
                }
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
            review.alwaysRuby = EditorGUILayout.TextField("常に表示（語ごとに空白区切り）", review.alwaysRuby ?? "");
            review.neverRuby = EditorGUILayout.TextField("常に非表示（優先）", review.neverRuby ?? "");
            format = (RubyFormat)EditorGUILayout.EnumPopup("表示形式", format);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                filter = EditorGUILayout.TextField("検索", filter);
                pending = EditorGUILayout.ToggleLeft("未確定 / 警告", pending, GUILayout.Width(120));
                if (EditorGUI.EndChangeCheck())
                {
                    page = 0;
                    scroll = Vector2.zero;
                }
                if (GUILayout.Button("JSON Lines")) Export(false);
                if (GUILayout.Button("表示列を追加")) Export(true);
            }
            EditorGUILayout.HelpBox(message ?? "", MessageType.Info);
            var rows = VisibleRows();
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
            int first = page * PageSize;
            int end = Math.Min(first + PageSize, rows.Count);
            for (int i = first; i < end; i++)
            {
                var line = rows[i];
                bool wasConfirmed = line.confirmed;
                string warning = line.warning;
                DrawLine(line);
                if (line.confirmed != wasConfirmed || line.warning != warning) InvalidateSelection();
            }
        }

        List<Line> VisibleRows()
        {
            // Layout and repaint both run even when no rows have changed.
            if (!pending && string.IsNullOrEmpty(filter))
            {
                InvalidateSelection();
                return review.lines;
            }
            if (selectedFrom == review.lines && selectedFilter == filter && selectedPending == pending)
                return selected;

            var matches = new List<Line>();
            foreach (var line in review.lines)
            {
                if (pending && line.confirmed && string.IsNullOrEmpty(line.warning)) continue;
                if (string.IsNullOrEmpty(filter) || line.id.Contains(filter) || line.text.Contains(filter))
                    matches.Add(line);
            }
            selectedFrom = review.lines;
            selectedFilter = filter;
            selectedPending = pending;
            return selected = matches;
        }

        static string Promote(string dictionary, string word, string reading)
        {
            // Keep author comments, order, quoting and explicit accent 0. Only a
            // different reading needs a new, last-wins entry without an accent.
            var old = MecariDictionary.Parse(dictionary).Match(word);
            var entry = new MecariDictionary();
            entry.Add(word, reading);
            if (old.Count == 1 && old[0].Start == 0 && old[0].End == word.Length &&
                old[0].Reading == reading) return dictionary;
            string newline = dictionary.Contains("\r\n") ? "\r\n" : "\n";
            string separator = dictionary.Length == 0 || dictionary.EndsWith("\n", StringComparison.Ordinal) ||
                dictionary.EndsWith("\r", StringComparison.Ordinal) ? "" : newline;
            return dictionary + separator + entry.ToTsv().TrimEnd('\n') + newline;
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
                if (line.mergeConflict)
                {
                    EditorGUILayout.LabelField("以前の校正", ScenarioRuby.Format(line.text, line.ruby));
                    EditorGUILayout.LabelField("新しい提案", ScenarioRuby.Format(line.text, line.proposal));
                    if (GUILayout.Button("以前の行全体を確定")) Resolve(line, true);
                    if (GUILayout.Button("新しい提案に戻す")) Resolve(line, false);
                }
                else if (GUILayout.Button("警告を解除し再生成対象にする（旧本文は履歴に保持）"))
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
                    var current = RowVersion(MecariDictionary.Parse(review.dictionary));
                    string nextDictionary = Promote(review.dictionary, word, s.reading);
                    if (nextDictionary == review.dictionary)
                    {
                        message = "同じ読みが登録済みです。アクセント指定は保持します。";
                        continue;
                    }
                    var changed = RowVersion(MecariDictionary.Parse(nextDictionary));
                    var affected = review.lines.Where(x => current(x.text) != changed(x.text)).ToList();
                    string examples = string.Join("\n", affected.Take(5).Select(x => $"{x.id}  {x.text}"));
                    if (EditorUtility.DisplayDialog("辞書に追加",
                        $"{word} → {s.reading}\n末尾に追記します。同じ表記では新しい読みを優先し、アクセントは予測に戻ります。\n再生成対象 {affected.Count} 件（手修正は保持）\n{examples}", "追加", "戻る"))
                    {
                        Undo.RecordObject(this, "Add dictionary entry");
                        review.dictionary = nextDictionary;
                    }
                }
            }
            string display;
            try { display = Display(line); }
            catch (ArgumentException e) { EditorGUILayout.HelpBox(e.Message, MessageType.Warning); return; }
            EditorGUILayout.SelectableLabel(display, EditorStyles.wordWrappedLabel, GUILayout.MinHeight(30));
            if (includeBraille && !string.IsNullOrEmpty(line.braille))
            {
                EditorGUILayout.SelectableLabel($"{line.spacedKana}\n{line.braille}\n{line.reverse}", GUILayout.Height(62));
                string kana = EditorGUILayout.TextField("点字用かな", line.correctedKana ?? "");
                if (kana != line.correctedKana && !(kana == "" && line.correctedKana == null))
                {
                    Undo.RecordObject(this, "Edit braille kana");
                    line.correctedKana = kana;
                }
                if (!BrailleCurrent(line, BrailleVersion()))
                    EditorGUILayout.HelpBox("点字用かなまたは変換器が変わりました。再生成してください。空欄なら自動生成します。", MessageType.Warning);
                if (line.kanaHistory != null && line.kanaHistory.Count > 0 &&
                    GUILayout.Button("前回の点字用かなを復元"))
                {
                    Undo.RecordObject(this, "Restore braille kana");
                    line.correctedKana = line.kanaHistory[line.kanaHistory.Count - 1];
                }
            }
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

        void Resolve(Line line, bool keep)
        {
            Undo.RecordObject(this, "Resolve ruby conflict");
            review.history.Add(JsonUtility.FromJson<Line>(JsonUtility.ToJson(line)));
            if (!keep) line.ruby = Copy(line.proposal);
            line.confirmed = keep;
            line.mergeConflict = false;
            line.warning = "";
        }

        static void ApplyProposal(Line line, List<ScenarioRuby> proposal)
        {
            line.proposal = proposal;
            if (line.confirmed) return;
            var merged = Copy(proposal);
            foreach (var manual in line.ruby.Where(s => s.origin == "manual"))
            {
                var overlap = merged.Find(x => x.start < manual.end && manual.start < x.end);
                if (overlap != null)
                {
                    if (overlap.start != manual.start || overlap.end != manual.end)
                    {
                        line.mergeConflict = true;
                        line.warning = "手修正と新しい提案の範囲が異なります。行全体を確認してください。";
                        return;
                    }
                    merged.Remove(overlap);
                }
                merged.Add(manual);
            }
            merged.Sort((a, b) => a.start.CompareTo(b.start));
            line.ruby = merged;
        }

        static List<ScenarioRuby> Copy(List<ScenarioRuby> items) =>
            items.ConvertAll(s => new ScenarioRuby(s.start, s.end, s.reading, s.origin));

        char Separator => string.Equals(Path.GetExtension(source), ".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : ',';

        List<string[]> Read(out int id, out int locale, out int text)
        {
            var rows = ScenarioTable.Parse(ScenarioTable.ReadUtf8(source), Separator);
            if (rows.Count == 0 || rows[0].Any(string.IsNullOrWhiteSpace) || rows[0].Distinct().Count() != rows[0].Length) throw new FormatException("ヘッダーが空または重複しています。");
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

        // Paths are session guards only. Never serialize machine-specific paths into review files.
        bool NeedsBinding() => (review.lines.Count != 0 || review.history.Count != 0 || review.dictionary.Length != 0) &&
            !string.Equals(source, boundSource, StringComparison.Ordinal);

        void Bind(bool retain)
        {
            Read(out _, out _, out _);
            Undo.RecordObject(this, "Choose scenario");
            if (!retain) review = new Review();
            boundSource = source;
            Import();
        }

        void RequireBinding()
        {
            if (NeedsBinding()) throw new InvalidOperationException("別作品か同じ作品かを選んでください。");
        }

        void Import()
        {
            var rows = Read(out int id, out int locale, out int text);
            RequireBinding();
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
            Undo.RegisterCompleteObjectUndo(this, "Import scenario");
            var retained = new HashSet<Line>(next);
            history.AddRange(review.lines.Where(x => !retained.Contains(x)));
            boundSource = source;
            review.history = history;
            InvalidateSelection();
            review.lines = next;
            page = 0;
            message = $"日本語 {next.Count} 件。確定前に自動提案を確認してください。";
        }

        static string Hash(string text)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Utf8.GetBytes(text)));
        }

        string Display(Line line) => DisplayForExport(line, null);

        string DisplayForExport(Line line, List<int> hidden)
        {
            var always = new HashSet<string>((review.alwaysRuby ?? "").Split(' ', '　'));
            var never = new HashSet<string>((review.neverRuby ?? "").Split(' ', '　'));
            var visible = line.ruby.Where(s =>
            {
                string word = line.text.Substring(s.start, s.end - s.start);
                bool show = !never.Contains(word) &&
                    (grade == 0 || always.Contains(word) || MecariGrades.NeedsRuby(word, grade));
                if (!show && !string.IsNullOrEmpty(s.reading)) hidden?.Add(s.start);
                return show;
            }).ToList();
            return ScenarioRuby.Format(line.text, visible, format);
        }

        static string BrailleVersion() => Hash("braille-1\n" + Interop.NativeBackend.Shared.BuildInfoJson +
            "\n" + MecariOptionalModels.GetSha256(MecariOptionalModel.Tenji) +
            "\n" + MecariOptionalModels.GetSha256(MecariOptionalModel.Whitespace));

        static string Proof(Line line) => Hash(JsonUtility.ToJson(new BrailleRecord
        {
            source = line.sourceHash, version = line.brailleVersion, correction = line.correctedKana ?? "",
            kana = line.spacedKana, cells = line.braille, reverse = line.reverse
        }));

        [Serializable]
        sealed class BrailleRecord
        {
            public string source, version, correction, kana, cells, reverse;
        }

        static bool BrailleCurrent(Line line, string version) =>
            !string.IsNullOrEmpty(line.braille) && line.brailleVersion == version && line.brailleProof == Proof(line);

        // Use exactly the same protected runs and match priority as Generate. Changing a
        // shorter, shadowed entry must not invalidate a row until the winning entry changes.
        Func<string, string> RowVersion(MecariDictionary dictionary)
        {
            bool whole = boundary;
            string basis = "ruby-4\n" + MecariModelCatalog.Get(MecariModel.Readings).Sha256 + "\n" + whole;
            string empty = Hash(basis);
            if (dictionary.ToTsv().Length == 0) return _ => empty;
            return text =>
            {
                var key = new StringBuilder(basis);
                try
                {
                    foreach (var run in ScenarioRuby.PlainRuns(text))
                    {
                        var slice = text.Substring(run.Start, run.End - run.Start);
                        foreach (var hit in dictionary.Match(slice, wholeKanjiRun: whole))
                            key.Append(FormattableString.Invariant(
                                $"\n{run.Start + hit.Start}:{run.Start + hit.End}:{hit.Reading}"));
                    }
                }
                catch (FormatException)
                {
                    // Generate will report the malformed markup on just this row.
                    return Hash(basis + "\ninvalid");
                }
                return key.Length == basis.Length ? empty : Hash(key.ToString());
            };
        }

        string Version() => Hash("ruby-4\n" + MecariModelCatalog.Get(MecariModel.Readings).Sha256 +
            "\n" + boundary + "\n" + review.dictionary);

        void Generate(bool preview)
        {
            RequireBinding();
            string folder = checkpoint && !preview ? EditorUtility.OpenFolderPanel("中間保存先", "", "") : null;
            if (folder != "") GenerateRows(preview, folder);
        }

        async void GenerateRows(bool preview, string folder)
        {
            using var cancel = new CancellationTokenSource();
            operation = cancel;
            try
            {
                RequireBinding();
                string run = Guid.NewGuid().ToString("N");
                var dictionary = MecariDictionary.Parse(review.dictionary);
                string version = Version();
                var rowVersion = RowVersion(dictionary);
                string cellsVersion = includeBraille ? BrailleVersion() : null;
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
                    // Sparse edits can leave a partial batch. Never jump over a
                    // multiple of 64, where a complete checkpoint is due.
                    int batchSize = preview ? 1 : 32 - done % 32;
                    var targets = new List<Line>(batchSize);
                    // A fully cached review may contain thousands of dictionary matches.
                    // Bound that scan even when there is nothing to infer.
                    int limit = cursor + Math.Min(128, lines.Count - cursor);
                    while (cursor < limit && targets.Count < batchSize)
                    {
                        var line = lines[cursor++];
                        if (!string.IsNullOrEmpty(line.warning) || (line.fingerprint == rowVersion(line.text) &&
                            (braille == null || !line.confirmed || line.text.Length == 0 || BrailleCurrent(line, cellsVersion)))) continue;
                        targets.Add(line);
                    }
                    if (targets.Count == 0)
                    {
                        if (cursor == lines.Count) break;
                        await Task.Yield();
                        token.ThrowIfCancellationRequested();
                        if (review.lines != lines || Version() != version)
                            throw new InvalidOperationException("処理中に校正または辞書が変更されました。再開してください。");
                        continue;
                    }
                    var items = targets.Select(x => new Line { text = x.text, confirmed = x.confirmed, correctedKana = x.correctedKana }).ToArray();
                    var worker = Task.Run(() =>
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
                                bool corrected = !string.IsNullOrEmpty(item.correctedKana);
                                item.spacedKana = corrected ? item.correctedKana : braille.ToSpacedKana(item.text).Output;
                                item.braille = corrected ? MecariBraille.KanaToBraille(item.spacedKana).Output :
                                    braille.ToBraille(item.text).Output;
                                if (MecariBraille.KanaToBraille(item.spacedKana).Output != item.braille)
                                    throw new FormatException("点字変換結果が一致しません。");
                                item.reverse = MecariBraille.BrailleToHiragana(item.braille).Output;
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception e) { item.warning = e.Message; }
                        }
                    }, token);
                    bool completedInline = worker.IsCompleted;
                    await worker;
                    token.ThrowIfCancellationRequested();
                    if (review.lines != lines || Version() != version)
                        throw new InvalidOperationException("処理中に校正または辞書が変更されました。再開してください。");
                    for (int i = 0; i < items.Length; i++)
                    {
                        var line = targets[i];
                        var item = items[i];
                        if (line.text != item.text || line.confirmed != item.confirmed || line.correctedKana != item.correctedKana)
                            throw new InvalidOperationException("本文または確定状態が変更されました。再開してください。");
                        if (!string.IsNullOrEmpty(item.warning))
                        {
                            line.warning = item.warning;
                            continue;
                        }
                        ApplyProposal(line, item.proposal);
                        line.fingerprint = rowVersion(line.text);
                        if (item.braille != null)
                        {
                            line.kanaHistory ??= new List<string>();
                            if (!string.IsNullOrEmpty(line.spacedKana) && line.spacedKana != item.spacedKana)
                                line.kanaHistory.Add(line.spacedKana);
                            line.braille = item.braille;
                            line.spacedKana = item.spacedKana;
                            line.reverse = item.reverse;
                            line.brailleVersion = cellsVersion;
                            line.brailleProof = Proof(line);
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
                    // Task.Run normally returns on the next Editor update. Only yield
                    // again when a very short task finished on this same update.
                    if (completedInline) await Task.Yield();
                }
                message = $"処理 {done} 件、警告 {review.lines.Count(x => !string.IsNullOrEmpty(x.warning))} 件。";
            }
            catch (OperationCanceledException) { message = "中断しました。校正を保存して再開できます。"; }
            catch (Exception e) { message = e.Message; }
            finally { operation = null; InvalidateSelection(); if (this) Repaint(); }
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
            string content = BuildOutput(table);
            if (table) Save("display", Separator == ',' ? "csv" : "tsv", content);
            else Save("dialogue", "jsonl", content);
        }

        string BuildOutput(bool table)
        {
            var rows = Read(out int id, out int locale, out int text);
            RequireBinding();
            if (review.lines.Count == 0 || review.lines.Any(x => x.locale != target))
                throw new InvalidOperationException("対象言語の台詞がありません。言語と列を確認して取り込んでください。");
            var index = review.lines.ToDictionary(x => (x.id, x.locale));
            var output = new StringBuilder();
            var records = new List<string[]>();
            var rowVersion = RowVersion(MecariDictionary.Parse(review.dictionary));
            string cellsVersion = includeBraille ? BrailleVersion() : null;
            if (rows[0].Contains("umecari_display")) throw new FormatException("表示列が既にあります。");
            records.Add(rows[0].Concat(new[] { "umecari_display" }).ToArray());
            foreach (var row in rows.Skip(1))
            {
                if (row.Length == 1) { records.Add(row); continue; }
                string display = row[text];
                if (row[locale] == target)
                {
                    if (!index.TryGetValue((row[id], target), out var x) || x.text != row[text] ||
                        x.fingerprint != rowVersion(x.text) || !string.IsNullOrEmpty(x.warning) ||
                        (includeBraille && x.text.Length > 0 && (!x.confirmed || !BrailleCurrent(x, cellsVersion))))
                        throw new InvalidOperationException($"ID {row[id]} の再取込、生成または確認が必要です。");
                    index.Remove((row[id], target));
                    var hidden = table ? null : new List<int>();
                    display = DisplayForExport(x, hidden);
                    if (!table) output.Append(JsonUtility.ToJson(new Data
                    {
                        id = x.id, locale = x.locale, text = x.text, display = display,
                        sourceHash = x.sourceHash, brailleVersion = includeBraille ? x.brailleVersion : "",
                        ruby = x.ruby.Where(s => s.reading != "").ToList(), hiddenRubyStarts = hidden,
                        spacedKana = includeBraille ? x.spacedKana : "", braille = includeBraille ? x.braille : "",
                        reverse = includeBraille ? x.reverse : ""
                    })).Append('\n');
                }
                if (table) records.Add(row.Concat(new[] { display }).ToArray());
            }
            // Read rejects duplicate IDs within a locale. Any unmatched review row
            // therefore disappeared from the input since the last import.
            if (index.Count != 0)
                throw new InvalidOperationException($"ID {index.Values.First().id} が台本にありません。再度取り込んでください。");
            return table ? ScenarioTable.Write(records, Separator, spreadsheet) : output.ToString();
        }
    }
}
