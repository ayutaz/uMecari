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
