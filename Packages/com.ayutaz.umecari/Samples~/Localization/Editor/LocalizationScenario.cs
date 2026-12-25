#if UMECARI_LOCALIZATION
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace UMecari.Samples
{
    public sealed class LocalizationScenario : EditorWindow
    {
        Vector2 scroll;

        [MenuItem("Tools/uMecari/Localization")]
        static void Open() => GetWindow<LocalizationScenario>("Localization");

        void OnGUI()
        {
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            foreach (StringTable table in collection.StringTables)
            {
                var code = table.LocaleIdentifier.Code;
                if (code != "ja" && !code.StartsWith("ja-", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!GUILayout.Button($"{collection.TableCollectionName} / {code} → Scenario CSV")) continue;
                string path = EditorUtility.SaveFilePanel("Save a new CSV", "", "scenario", "csv");
                if (string.IsNullOrEmpty(path)) continue;
                ScenarioTable.Save(path, ScenarioTable.Write(Rows(table)));
            }
        }

        public static List<string[]> Rows(StringTable table)
        {
                string code = table.LocaleIdentifier.Code;
                if (code != "ja" && !code.StartsWith("ja-", System.StringComparison.OrdinalIgnoreCase))
                    throw new System.ArgumentException("Select a Japanese table.");
                var rows = new List<string[]> { new[] { "id", "locale", "key", "text", "smart" } };
                var shared = table.SharedData;
                if (shared.TableCollectionNameGuid == System.Guid.Empty)
                    throw new System.ArgumentException("Save the collection before exporting.");
                foreach (var key in shared.Entries)
                {
                    var entry = table.GetEntry(key.Id);
                    if (entry == null) continue;
                    rows.Add(new[] { shared.TableCollectionNameGuid.ToString("N") + "/" +
                        key.Id.ToString(CultureInfo.InvariantCulture), code, key.Key, entry.LocalizedValue ?? "",
                        entry.IsSmart ? "true" : "false" });
                }
                return rows;
        }
    }
}
#endif
