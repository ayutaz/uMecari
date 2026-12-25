#if UMECARI_LOCALIZATION
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace UMecari.Samples
{
    // Optional display-only sample. Uses the actual resolved StringTable and ignores stale completions.
    public sealed class LocalizedDialogue : MonoBehaviour
    {
        #pragma warning disable CS0649 // JsonUtility populates these fields.
        [Serializable]
        sealed class Record
        {
            public int schemaVersion;
            public string id, locale, text, display, offsetUnit;
        }
        #pragma warning restore CS0649

        [Tooltip("JSON Lines exported using Parentheses, imported as a .txt file.")]
        public TextAsset dialogue;
        [Tooltip("Copy the stable collection GUID/entry ID from the exported row.")]
        public string entryId;
        public string playerName;
        public string fallbackText;
        public string Text { get; private set; }
        public string Status { get; private set; }
        int generation;
        TextAsset loaded;
        readonly Dictionary<(string, string), Record> rows = new Dictionary<(string, string), Record>();

        void OnEnable()
        {
            LocalizationSettings.SelectedLocaleChanged += Changed;
            Refresh();
        }

        void OnDisable()
        {
            generation++;
            LocalizationSettings.SelectedLocaleChanged -= Changed;
        }

        void Changed(Locale locale) => Refresh();

        void ReadFile()
        {
            if (dialogue == loaded) return;
            rows.Clear();
            loaded = null;
            if (!dialogue) return;
            foreach (var line in dialogue.text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var row = JsonUtility.FromJson<Record>(line);
                if (row == null || row.schemaVersion != 1 || row.offsetUnit != "utf16" ||
                    string.IsNullOrEmpty(row.id) || string.IsNullOrEmpty(row.locale) ||
                    row.text == null || row.display == null || rows.ContainsKey((row.id, row.locale)))
                    throw new FormatException();
                rows.Add((row.id, row.locale), row);
            }
            loaded = dialogue;
        }

        // Call on the main thread after changing any of the public fields.
        public void Refresh()
        {
            if (!isActiveAndEnabled) return;
            int request = ++generation;
            Text = fallbackText ?? "";
            Status = "Loading";
            var id = entryId ?? "";
            var nameValue = playerName ?? "";
            int slash = id.IndexOf('/');
            if (slash != 32 || !Guid.TryParseExact(id.Substring(0, slash), "N", out var guid) ||
                guid == Guid.Empty || !long.TryParse(id.Substring(slash + 1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var key) || key <= 0 ||
                id[slash + 1] == '0')
            {
                Status = "Check the collection GUID and entry ID.";
                return;
            }

            try
            {
                // Localization 1.5 auto-releases this operation in PlayMode. Read only in Completed.
                var handle = LocalizationSettings.StringDatabase.GetTableEntryAsync(guid, key);
                handle.Completed += op =>
                {
                    if (!this || !isActiveAndEnabled || request != generation) return;
                    if (op.Status != AsyncOperationStatus.Succeeded ||
                        op.Result.Table == null || op.Result.Entry == null)
                    {
                        Status = "Translation unavailable. Check Addressables and retry.";
                        return;
                    }
                    try
                    {
                        var table = op.Result.Table;
                        var entry = op.Result.Entry;
                        var raw = entry.LocalizedValue ?? "";
                        var code = table.LocaleIdentifier.Code;
                        bool named = raw.Contains("{playerName}");
                        object argument = named ? (object)new Dictionary<string, string> { ["playerName"] = nameValue } : nameValue;
                        Text = entry.IsSmart ? entry.GetLocalizedString(argument) : raw;
                        Status = "Translation";
                        var selected = LocalizationSettings.SelectedLocaleAsync.Result;
                        if (!selected || selected.Identifier.Code != code || selected is PseudoLocale ||
                            !(code == "ja" || code.StartsWith("ja-", StringComparison.OrdinalIgnoreCase)) ||
                            table.SharedData.TableCollectionNameGuid != guid || entry.KeyId != key ||
                            string.IsNullOrEmpty(raw) || !dialogue) return;
                        ReadFile();
                        if (!rows.TryGetValue((id, code), out var row) || row.text != raw) return;
                        if (!entry.IsSmart) Text = row.display;
                        else
                        {
                            // Do not project offsets into formatted output or parse user values twice.
                            string placeholder = named ? "{playerName}" : "{0}";
                            string rest = raw.Replace(placeholder, "");
                            Status = "Translation (complex Smart String)";
                            if (rest.Contains("{") || rest.Contains("}") ||
                                raw.Replace(placeholder, nameValue) != Text ||
                                row.display.Split(new[] { placeholder }, StringSplitOptions.None).Length !=
                                raw.Split(new[] { placeholder }, StringSplitOptions.None).Length) return;
                            Text = row.display.Replace(placeholder, nameValue);
                        }
                        Status = "Ruby";
                    }
                    catch (Exception) { Status = "Check formatting and the dialogue file."; }
                };
            }
            catch (Exception) { Status = "Check Localization settings and retry."; }
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true };
            GUILayout.Label(Text ?? "", style);
            if (Status != "Translation" && Status != "Ruby" && Status != "Loading")
                GUILayout.Label(Status ?? "", style);
        }
    }
}
#endif
