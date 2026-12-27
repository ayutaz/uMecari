using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace UMecari.Tests.Editor
{
    /// <summary>
    /// Cheap editor-side checks: model catalog shape and the presence of the
    /// Tools > uMecari menu items (found via TypeCache, without executing them).
    /// </summary>
    public sealed class EditorSmokeTests
    {
        [Test]
        public void ModelCatalog_HasFiveModels_FourRequired()
        {
            IReadOnlyList<MecariModelSpec> all = MecariModelCatalog.All;

            Assert.That(all.Count, Is.EqualTo(5));
            Assert.That(all.Count(s => s.IsRequired), Is.EqualTo(4));
            Assert.That(MecariModelCatalog.Get(MecariModel.Tenji).IsRequired, Is.False);
            Assert.That(MecariModelCatalog.Release, Is.EqualTo("models-20261212"));

            foreach (MecariModelSpec spec in all)
            {
                Assert.That(spec.FileName, Is.Not.Null.And.Not.Empty, $"{spec.Model}: FileName");
                Assert.That(MecariModelCatalog.Get(spec.Model).Name, Is.EqualTo(spec.Name), $"{spec.Model}: Get() lookup");
            }
        }

        [Test]
        public void Scenario_ManualHistorySurvivesReorderAndConflict()
        {
            var w = UnityEngine.ScriptableObject.CreateInstance<UMecari.Editor.ScenarioWindow>();
            var path = System.IO.Path.GetTempFileName();
            try
            {
                var so = new SerializedObject(w);
                so.FindProperty("source").stringValue = path;
                so.ApplyModifiedPropertiesWithoutUndo();
                void Import(string csv)
                {
                    System.IO.File.WriteAllText(path, "id,locale,text\n" + csv);
                    typeof(UMecari.Editor.ScenarioWindow).GetMethod("Import",
                        BindingFlags.Instance | BindingFlags.NonPublic).Invoke(w, null);
                    so.Update();
                }
                SerializedProperty Row(int i) => so.FindProperty("review.lines").GetArrayElementAtIndex(i);
                string Reading(SerializedProperty line) => line.FindPropertyRelative("ruby")
                    .GetArrayElementAtIndex(0).FindPropertyRelative("reading").stringValue;
                Import("004,ja,一\n005,ja,一\n006,en,One");
                Assert.That(so.FindProperty("review.lines").arraySize, Is.EqualTo(2));
                for (int i = 0; i < 2; i++)
                {
                    Row(i).FindPropertyRelative("confirmed").boolValue = true;
                    var ruby = Row(i).FindPropertyRelative("ruby");
                    ruby.arraySize = 1;
                    var span = ruby.GetArrayElementAtIndex(0);
                    span.FindPropertyRelative("end").intValue = 1;
                    span.FindPropertyRelative("origin").stringValue = "manual";
                    span.FindPropertyRelative("reading").stringValue = i == 0 ? "はじめ" : "いち";
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                string json = EditorJsonUtility.ToJson(w);
                EditorJsonUtility.FromJsonOverwrite(json, w);
                Import("005,ja,一\n007,ja,東京\n004,ja,一");
                Assert.AreEqual("いち", Reading(Row(0)));
                Assert.AreEqual("はじめ", Reading(Row(2)));
                // Invalid replacements must not change the current review.
                var snapshot = EditorJsonUtility.ToJson(w);
                var import = typeof(UMecari.Editor.ScenarioWindow).GetMethod("Import",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var invalid in new[] { "id,locale,text,\n004,ja,一,x", "id,locale,text\n004,ja,一\n004,ja,二" })
                {
                    System.IO.File.WriteAllText(path, invalid);
                    var failure = Assert.Throws<TargetInvocationException>(() => import.Invoke(w, null));
                    Assert.IsInstanceOf<System.FormatException>(failure.InnerException);
                    Assert.AreEqual(snapshot, EditorJsonUtility.ToJson(w));
                }
                Import("004,ja,唯一\n005,ja,一");
                Assert.IsNotEmpty(Row(0).FindPropertyRelative("warning").stringValue);
                Assert.AreEqual(0, Row(0).FindPropertyRelative("ruby").arraySize);
                var history = so.FindProperty("review.history");
                Assert.AreEqual("はじめ", Reading(history.GetArrayElementAtIndex(history.arraySize - 1)));
                Import("004,ja,唯一\n005,ja,一\n007,ja,東京");
                Assert.AreEqual("いち", Reading(Row(1)));
                Assert.IsNotEmpty(Row(0).FindPropertyRelative("warning").stringValue);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(w);
                System.IO.File.Delete(path);
            }
        }

        [Test]
        public void Dictionary_SeparatePurposesAndScope()
        {
            var type = typeof(UMecari.Editor.ScenarioWindow).Assembly.GetType("UMecari.Editor.ProjectDictionaryWindow", true);
            var w = UnityEngine.ScriptableObject.CreateInstance(type);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Set(string key, object value) => type.GetField(key, flags).SetValue(w, value);
            void Import(string data) => Set("book", type.GetMethod("Merge", flags).Invoke(w, new object[]{data}));
            MecariDictionary Result() => (MecariDictionary)type.GetMethod("SelectEntries", flags).Invoke(w, null);
            try
            {
                Import("一\tいち\n東京\tとうきょう\n京都\tきょうと");
                Set("speech", true);
                Import("東京\tとーきょー");
                Set("speech", false);
                Set("scope", "人物");
                Import("一\tはじめ");
                Assert.AreEqual("はじめ", Result().Match("一")[0].Reading);
                Assert.AreEqual("とうきょう", Result().Match("東京")[0].Reading);
                Set("scope", "");
                Assert.AreEqual("いち", Result().Match("一")[0].Reading);
                Assert.Throws<TargetInvocationException>(() => Import("京都\tみやこ\t0"));
                Assert.AreEqual("きょうと", Result().Match("京都")[0].Reading);
                Set("speech", true);
                Assert.AreEqual("とーきょー", Result().Match("東京")[0].Reading);
                Assert.IsEmpty(Result().Match("一"));
            }
            finally { UnityEngine.Object.DestroyImmediate(w); }
        }

        [TestCase("Tools/uMecari/Dictionary")]
        [TestCase("Tools/uMecari/Analyzer")]
        [TestCase("Tools/uMecari/Scenario")]
        [TestCase("Tools/uMecari/Model Manager")]
        public void MenuItem_IsRegistered(string path)
        {
            HashSet<string> paths = CollectMenuItemPaths();
            Assert.That(paths, Does.Contain(path),
                $"Menu item '{path}' not found. uMecari menu items: {string.Join(", ", paths.Where(p => p.StartsWith("Tools/uMecari")))}");
        }

        /// <summary>
        /// All [MenuItem] paths in the domain, with any trailing shortcut suffix
        /// (e.g. " %#m" or " _F5") removed.
        /// </summary>
        private static HashSet<string> CollectMenuItemPaths()
        {
            var result = new HashSet<string>();
            foreach (MethodInfo method in TypeCache.GetMethodsWithAttribute<MenuItem>())
            {
                foreach (MenuItem attr in method.GetCustomAttributes<MenuItem>(false))
                {
                    if (attr.validate || string.IsNullOrEmpty(attr.menuItem)) continue;
                    result.Add(StripShortcut(attr.menuItem));
                }
            }
            return result;
        }

        [Test]
        public void Scenario_IndependentWorkRequiresExplicitChoice()
        {
            var w = UnityEngine.ScriptableObject.CreateInstance<UMecari.Editor.ScenarioWindow>();
            var a = System.IO.Path.GetTempFileName();
            var b = System.IO.Path.GetTempFileName();
            try
            {
                foreach (string file in new[] { a, b })
                    System.IO.File.WriteAllText(file, "id,locale,text\n0001,ja,一\n");
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var t = w.GetType();
                void Source(string path) => t.GetField("source", flags).SetValue(w, path);
                void Import() => t.GetMethod("Import", flags).Invoke(w, null);
                void Bind(bool retain) => t.GetMethod("Bind", flags).Invoke(w, new object[] { retain });
                Source(a);
                Import();
                var so = new SerializedObject(w);
                SerializedProperty Confirmed() => so.FindProperty("review.lines").GetArrayElementAtIndex(0)
                    .FindPropertyRelative("confirmed");
                Confirmed().boolValue = true;
                so.FindProperty("review.dictionary").stringValue = "一\tはじめ";
                so.ApplyModifiedPropertiesWithoutUndo();
                Source(b);
                Assert.IsInstanceOf<System.InvalidOperationException>(
                    Assert.Throws<TargetInvocationException>(() => Import()).InnerException);
                Bind(true);
                so.Update();
                Assert.True(Confirmed().boolValue);
                Source(a);
                Bind(false);
                so.Update();
                Assert.False(Confirmed().boolValue);
                Assert.IsEmpty(so.FindProperty("review.dictionary").stringValue);
                Assert.AreEqual(0, so.FindProperty("review.history").arraySize);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(w);
                System.IO.File.Delete(a);
                System.IO.File.Delete(b);
            }
        }

        [Test]
        public void Scenario_ManualSpanDoesNotFreezeTheRow()
        {
            var type = typeof(UMecari.Editor.ScenarioWindow);
            var lineType = type.GetNestedType("Line", BindingFlags.NonPublic);
            var line = System.Activator.CreateInstance(lineType, true);
            var manual = new ScenarioRuby(0, 1, "はじめ", "manual");
            lineType.GetField("ruby").SetValue(line, new List<ScenarioRuby> { manual, new ScenarioRuby(2, 3, "ほん") });
            void Apply(params ScenarioRuby[] proposal) =>
                type.GetMethod("ApplyProposal", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { line, proposal.ToList() });
            List<ScenarioRuby> Ruby() => (List<ScenarioRuby>)lineType.GetField("ruby").GetValue(line);
            Apply(new ScenarioRuby(0, 1, "いち"), new ScenarioRuby(2, 3, "もと", "dictionary"));
            Assert.AreEqual("一(はじめ)、本(もと)", ScenarioRuby.Format("一、本", Ruby()));
            manual.reading = "";
            Apply(new ScenarioRuby(2, 3, "ほん"));
            Assert.AreEqual("一、本(ほん)", ScenarioRuby.Format("一、本", Ruby()));
            Apply(new ScenarioRuby(0, 3, "まとめ"));
            Assert.True((bool)lineType.GetField("mergeConflict").GetValue(line));
            Assert.AreEqual("一、本(ほん)", ScenarioRuby.Format("一、本", Ruby()));
            Ruby().Clear();
            lineType.GetField("confirmed").SetValue(line, true);
            Apply(new ScenarioRuby(0, 1, "いち"));
            Assert.IsEmpty(Ruby());
        }

        [Test]
        public void Scenario_LargeUnfilteredReviewUsesOriginalRows()
        {
            var window = UnityEngine.ScriptableObject.CreateInstance<UMecari.Editor.ScenarioWindow>();
            try
            {
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var type = window.GetType();
                var review = type.GetField("review", flags).GetValue(window);
                var lines = (System.Collections.IList)review.GetType().GetField("lines").GetValue(review);
                var rowType = type.GetNestedType("Line", BindingFlags.NonPublic);
                for (int i = 0; i < 10000; i++)
                {
                    var line = System.Activator.CreateInstance(rowType, true);
                    rowType.GetField("id").SetValue(line, i.ToString());
                    rowType.GetField("text").SetValue(line, "test");
                    rowType.GetField("confirmed").SetValue(line, i != 9999);
                    lines.Add(line);
                }
                var select = type.GetMethod("VisibleRows", flags);
                Assert.NotNull(select, "Need a non-copying path for large unfiltered reviews");
                System.Collections.IList Rows() => (System.Collections.IList)select.Invoke(window, null);
                Assert.AreSame(lines, Rows());
                type.GetField("pending", flags).SetValue(window, true);
                Assert.AreEqual(1, Rows().Count);
                Assert.AreSame(lines[9999], Rows()[0]);
                Assert.AreSame(Rows(), Rows(), "Repaint must reuse the pending selection");
                type.GetField("filter", flags).SetValue(window, "9998");
                Assert.IsEmpty(Rows());
                type.GetField("pending", flags).SetValue(window, false);
                Assert.AreSame(lines[9998], Rows()[0]);
                Assert.AreSame(Rows(), Rows(), "Repaint must reuse the filtered selection");
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void Scenario_ExportRejectsDeletedRowsAndUnmatchedLocale()
        {
            var window = UnityEngine.ScriptableObject.CreateInstance<UMecari.Editor.ScenarioWindow>();
            string path = System.IO.Path.GetTempFileName();
            try
            {
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var type = window.GetType();
                type.GetField("source", flags).SetValue(window, path);
                const string header = "id,locale,text\n";
                System.IO.File.WriteAllText(path, header + "1,ja,一\n2,en,One\n");
                type.GetMethod("Import", flags).Invoke(window, null);
                var export = type.GetMethod("BuildOutput", flags);
                var dict = MecariDictionary.Parse("");
                var version = (System.Func<string,string>)type.GetMethod("RowVersion", flags)
                    .Invoke(window, new object[] { dict });
                var so = new SerializedObject(window);
                var line = so.FindProperty("review.lines").GetArrayElementAtIndex(0);
                line.FindPropertyRelative("fingerprint").stringValue = version("一");
                var ruby = line.FindPropertyRelative("ruby");
                ruby.arraySize = 1;
                var span = ruby.GetArrayElementAtIndex(0);
                span.FindPropertyRelative("end").intValue = 1;
                span.FindPropertyRelative("reading").stringValue = "いち";
                so.FindProperty("grade").intValue = 1;
                so.ApplyModifiedPropertiesWithoutUndo();
                string Output(bool table) => (string)export.Invoke(window, new object[] { table });
                StringAssert.Contains("\"hiddenRubyStarts\":[0]", Output(false));
                StringAssert.Contains("\"reading\":\"いち\"", Output(false));
                CollectionAssert.AreEqual(new[] { "2", "en", "One", "One" }, ScenarioTable.Parse(Output(true))[2]);
                type.GetField("grade", flags).SetValue(window, 0);
                StringAssert.Contains("\"hiddenRubyStarts\":[]", Output(false));
                StringAssert.Contains("一(いち)", Output(true));
                void Reject(bool table)
                {
                    var e = Assert.Throws<TargetInvocationException>(() => export.Invoke(window, new object[] { table }));
                    Assert.IsInstanceOf<System.InvalidOperationException>(e.InnerException);
                }
                type.GetField("target", flags).SetValue(window, "ja-JP");
                Reject(false);
                Reject(true);
                type.GetField("target", flags).SetValue(window, "ja");
                System.IO.File.WriteAllText(path, header + "2,en,One\n");
                Reject(false);
                Reject(true);
                type.GetMethod("Import", flags).Invoke(window, null);
                Reject(false);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
                System.IO.File.Delete(path);
            }
        }

        [Test]
        public void Scenario_PromotionRetainsCommentsAndExplicitAccents()
        {
            var method = typeof(UMecari.Editor.ScenarioWindow).GetMethod("Promote",
                BindingFlags.NonPublic | BindingFlags.Static);
            string Promote(string tsv, string word, string reading) =>
                (string)method.Invoke(null, new object[] { tsv, word, reading });
            const string old = "# names\r\n一\tいち\t0\r\n東京\tとうきょう\t1";
            Assert.AreEqual(old, Promote(old, "一", "いち"));
            string added = Promote(old, "京都", "きょうと");
            StringAssert.StartsWith(old + "\r\n", added);
            var entries = MecariDictionary.Parse(added);
            Assert.AreEqual(0, entries.Match("一")[0].Accent);
            Assert.AreEqual(1, entries.Match("東京")[0].Accent);
            Assert.AreEqual("きょうと", entries.Match("京都")[0].Reading);
            Assert.IsEmpty(entries.Match("東京都", wholeKanjiRun: true));
            string replaced = Promote(added, "一", "はじめ");
            StringAssert.StartsWith(added, replaced);
            var hit = MecariDictionary.Parse(replaced).Match("一")[0];
            Assert.AreEqual("はじめ", hit.Reading);
            Assert.IsNull(hit.Accent);
            Assert.AreEqual(replaced, Promote(replaced, "一", "はじめ"));
        }

        [Test]
        public void Scenario_RowVersionTracksNewAndDeletedMatches()
        {
            var w = UnityEngine.ScriptableObject.CreateInstance<UMecari.Editor.ScenarioWindow>();
            try
            {
                System.Func<string, string> Version(string text) => (System.Func<string, string>)
                    w.GetType().GetMethod("RowVersion", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(w, new object[] { MecariDictionary.Parse(text) });
                var empty = Version("");
                var city = Version("京都\tきょうと");
                var updated = Version("京都\tみやこ");
                Assert.AreEqual(empty("大阪"), city("大阪"));
                Assert.AreNotEqual(empty("京都"), city("京都"));
                Assert.AreNotEqual(city("京都"), updated("京都"));
                Assert.AreEqual(empty("<ruby=京都>東京</ruby>"), city("<ruby=京都>東京</ruby>"));
                Assert.AreEqual(empty("{京都}"), city("{京都}"));
                Assert.AreNotEqual(empty("😀京都"), city("😀京都"));
                Assert.AreEqual(city("東京都"), empty("東京都"));
                var serialized = new SerializedObject(w);
                serialized.FindProperty("review.wholeKanjiRun").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreNotEqual(Version("京都\tきょうと")("東京都"), Version("")("東京都"));
            }
            finally { UnityEngine.Object.DestroyImmediate(w); }
        }

        private static string StripShortcut(string menuItem)
        {
            int space = menuItem.LastIndexOf(' ');
            if (space < 0 || space == menuItem.Length - 1) return menuItem;
            char c = menuItem[space + 1];
            bool isShortcut = c == '%' || c == '#' || c == '&' || c == '_' || c == '^';
            return isShortcut ? menuItem.Substring(0, space) : menuItem;
        }
    }
}
