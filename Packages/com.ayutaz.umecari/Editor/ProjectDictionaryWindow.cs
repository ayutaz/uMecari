using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    internal sealed class ProjectDictionaryWindow : EditorWindow
    {
        [Serializable]
        sealed class Entry
        {
            public string surface = "", reading = "", pronunciation = "", accent = "", scope = "", note = "";
        }

        [Serializable]
        sealed class Book
        {
            public int schemaVersion = 1;
            public List<Entry> entries = new List<Entry>();
        }

        [SerializeField] Book book = new Book();
        [SerializeField] string filter = "", scope = "", example = "東京都と京都", report = "";
        [SerializeField] bool speech, boundary = true;
        [SerializeField] int page;
        Vector2 scroll;

        [MenuItem("Tools/uMecari/Dictionary")]
        internal static void Open() => GetWindow<ProjectDictionaryWindow>("uMecari • 作品辞書");

        static int? Validate(Entry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.surface) || entry.reading == null ||
                entry.pronunciation == null || entry.scope == null || entry.accent == null ||
                entry.scope.Trim() != entry.scope || entry.scope.Any(char.IsControl))
                throw new FormatException("表記と範囲を確認してください。");
            if (entry.reading == "" && entry.pronunciation == "")
                throw new FormatException("読みまたは発音が必要です。");
            int? accent = null;
            if (entry.accent != "")
            {
                if (entry.pronunciation == "" ||
                    !int.TryParse(entry.accent, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                    value > Interop.NativeBackend.Shared.CountMoras(entry.pronunciation))
                    throw new FormatException("アクセントは発音を入力し、0 からモーラ数までの値を指定します。");
                accent = value;
            }
            var check = new MecariDictionary();
            if (entry.reading != "") check.Add(entry.surface, entry.reading);
            if (entry.pronunciation != "") check.Add(entry.surface, entry.pronunciation, accent);
            return accent;
        }

        static Book Checked(Book data)
        {
            if (data == null || data.schemaVersion != 1 || data.entries == null)
                throw new FormatException("作品辞書の形式が不正です。");
            var seen = new HashSet<(string,string)>();
            int i = 0;
            foreach (var e in data.entries)
            {
                i++;
                try { Validate(e); }
                catch (Exception ex) { throw new FormatException($"項目 {i}   {ex.Message}", ex); }
                if (!seen.Add((e.scope,e.surface))) throw new FormatException($"項目 {i}   同じ範囲に表記「{e.surface}」が重複しています。");
            }
            return new Book { entries = data.entries.OrderBy(x => x.scope, StringComparer.Ordinal)
                .ThenBy(x => x.surface, StringComparer.Ordinal).ToList() };
        }

        MecariDictionary SelectEntries()
        {
            var data = Checked(book);
            var result = new MecariDictionary();
            if (scope != "" && !data.entries.Any(x => x.scope == scope))
                throw new FormatException("一致する範囲がありません。");
            // Empty scope sorts first. A scoped entry only overrides its populated field.
            foreach (var e in data.entries)
            {
                if (e.scope != "" && e.scope != scope) continue;
                if (speech && e.pronunciation != "") result.Add(e.surface, e.pronunciation,
                    e.accent == "" ? (int?)null : int.Parse(e.accent, CultureInfo.InvariantCulture));
                if (!speech && e.reading != "") result.Add(e.surface, e.reading);
            }
            return result;
        }

        Book Merge(string tsv)
        {
            var rows = ScenarioTable.Parse(MecariDictionary.Parse(tsv).ToTsv(), '\t');
            var copy = Checked(JsonUtility.FromJson<Book>(JsonUtility.ToJson(book)));
            foreach (var row in rows)
            {
                if (row.Length == 1 && row[0] == "") continue;
                var found = copy.entries.FirstOrDefault(x => x.surface == row[0] && x.scope == scope);
                if (found == null)
                {
                    found = new Entry { surface = row[0], scope = scope };
                    copy.entries.Add(found);
                }
                if (speech) { found.pronunciation = row[1]; found.accent = row[2]; }
                else
                {
                    if (row[2] != "") throw new FormatException("アクセント列がある場合は発音として取り込んでください。");
                    found.reading = row[1];
                }
            }
            return Checked(copy);
        }

        string Preview()
        {
            var dict = SelectEntries();
            var hits = dict.Match(example, null, boundary);
            var lines = hits.Select(x => $"[{x.Start},{x.End}) {example.Substring(x.Start,x.End-x.Start)} → {x.Reading}");
            return $"一致 {hits.Count} 件、範囲による上書き {dict.DuplicateCount} 件\n" + string.Join("\n", lines.Take(10));
        }

        void OnGUI()
        {
            try { Draw(); }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { report = e.Message; }
        }

        void Draw()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("作品 JSON を開く"))
                {
                    var path = EditorUtility.OpenFilePanel("作品辞書", "", "json");
                    if (path != "")
                    {
                        var next = Checked(JsonUtility.FromJson<Book>(ScenarioTable.ReadUtf8(path)));
                        if (book.entries.Count == 0 || EditorUtility.DisplayDialog("現在の辞書を置換", $"{next.entries.Count} 件。未保存の編集は Undo で戻せます。", "開く", "戻る"))
                        {
                            Undo.RecordObject(this, "Open project dictionary");
                            book = next;
                            page = 0;
                            report = "";
                        }
                    }
                }
                if (GUILayout.Button("作品 JSON を別名保存"))
                {
                    var data = JsonUtility.ToJson(Checked(book), true);
                    var path = EditorUtility.SaveFilePanel("全項目を保存", "", "project-dictionary", "json");
                    if (path != "") ScenarioTable.Save(path, data);
                }
                if (GUILayout.Button("台詞を開く")) ScenarioWindow.Open();
            }
            EditorGUI.BeginChangeCheck();
            scope = EditorGUILayout.TextField("範囲（空欄は共通）", scope);
            speech = EditorGUILayout.ToggleLeft("発音・アクセント用 TSV（オフで表示用の読み）", speech);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("TSV を取り込む"))
                {
                    var path = EditorUtility.OpenFilePanel("選択中の用途と範囲に反映", "", "tsv");
                    if (path != "")
                    {
                        string raw = ScenarioTable.ReadUtf8(path);
                        var next = Merge(raw);
                        int replaced = next.entries.Count(x => book.entries.Any(y => x.surface == y.surface &&
                            x.scope == y.scope && (x.reading != y.reading || x.pronunciation != y.pronunciation || x.accent != y.accent)));
                        string diff = $"新規 {next.entries.Count-book.entries.Count} 件、変更 {replaced} 件、TSV 内重複 {MecariDictionary.Parse(raw).DuplicateCount} 件（後勝ち）";
                        if (EditorUtility.DisplayDialog(speech ? "発音を反映" : "読みを反映", diff, "反映", "戻る"))
                        {
                            Undo.RecordObject(this, "Import project entries");
                            book = next;
                            report = diff;
                        }
                    }
                }
                if (GUILayout.Button("用途別 TSV を保存"))
                {
                    var data = SelectEntries().ToTsv();
                    if (data.Length == 0) throw new FormatException("出力する項目がありません。");
                    if (EditorUtility.DisplayDialog("共通と指定範囲を統合", "選択した用途だけを出力します。備考・範囲などの情報は作品 JSON に保存してください。", "続行", "戻る"))
                    {
                        var path = EditorUtility.SaveFilePanel("別ファイルに保存", "", speech ? "prons" : "readings", "tsv");
                        if (path != "") ScenarioTable.Save(path, data);
                    }
                }
            }
            example = EditorGUILayout.TextField("適用例", example);
            boundary = EditorGUILayout.ToggleLeft("隣が漢字なら適用しない", boundary);
            if (EditorGUI.EndChangeCheck()) report = "";
            if (GUILayout.Button("全項目を検査して適用例を更新")) report = Preview();
            if (!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report, MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                filter = EditorGUILayout.TextField("検索", filter);
                if (GUILayout.Button("追加", GUILayout.Width(64)))
                {
                    Undo.RecordObject(this, "Add project entry");
                    book.entries.Insert(0,new Entry {scope=scope});
                    filter = report = "";
                    page = 0;
                }
            }
            var visible = book.entries.Where(e => e.surface.Contains(filter) || e.reading.Contains(filter) ||
                e.pronunciation.Contains(filter) || (e.note ?? "").Contains(filter)).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                int pages = Math.Max(1,(visible.Count + 9)/10);
                if (GUILayout.Button("前")) page--;
                if (GUILayout.Button("次")) page++;
                page = Mathf.Clamp(page,0,pages-1);
                GUILayout.Label($"{page+1} / {pages}   {visible.Count} 件");
            }
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            foreach (var entry in visible.Skip(page*10).Take(10))
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                void Edit(string label, ref string value)
                {
                    string next = EditorGUILayout.TextField(label, value ?? "");
                    if (next == (value ?? "")) return;
                    Undo.RecordObject(this, "Edit project entry");
                    report = "";
                    value = next;
                }
                Edit("表記", ref entry.surface);
                Edit("ふりがな", ref entry.reading);
                Edit("発音", ref entry.pronunciation);
                Edit("アクセント（空欄は予測）", ref entry.accent);
                Edit("範囲", ref entry.scope);
                Edit("備考", ref entry.note);
                if (GUILayout.Button("削除"))
                {
                    Undo.RecordObject(this,"Delete project entry");
                    book.entries.Remove(entry);
                    report = "";
                }
            }
        }
    }
}
