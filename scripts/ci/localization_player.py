"""Build an isolated Unity 6 Windows Player with Localization and the SDK-free display sample."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SAMPLE = ROOT / "Packages/com.ayutaz.umecari/Samples~/Localization/Runtime"

BUILDER = r'''
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEditor.AddressableAssets.Settings;

public static class DialogueBuild
{
    static Locale Register(string code)
    {
        var locale = Locale.CreateLocale(code);
        AssetDatabase.CreateAsset(locale, "Assets/" + code + ".asset");
        LocalizationEditorSettings.AddLocale(locale);
        return locale;
    }

    public static void Run()
    {
        UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true);
        var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
        settings.GetStringDatabase().UseFallback = true;
        AssetDatabase.CreateAsset(settings, "Assets/Settings.asset");
        LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        var ja = Register("ja");
        var en = Register("en");
        var regional = Register("ja-JP");
        regional.Metadata.AddMetadata(new UnityEngine.Localization.Metadata.FallbackLocale { Locale = ja });
        EditorUtility.SetDirty(regional);
        AssetDatabase.SaveAssets();
        var tables = LocalizationEditorSettings.CreateStringTableCollection("Dialogue","Assets",new[]{ja,en});
        var japanese = (StringTable)tables.GetTable("ja");
        var english = (StringTable)tables.GetTable("en");
        var prefix = tables.SharedData.TableCollectionNameGuid.ToString("N") + "/";
        var rows = new System.Text.StringBuilder();
        string[] sources = { "{playerName}さん、東京", "{0}さん、東京", "東京", "大阪", "{0} {0.Length} 東京" };
        for (int i = 0; i < sources.Length; i++)
        {
            long key = DialogueProbe.First + i;
            tables.SharedData.AddKey("entry" + i, key);
            japanese.AddEntry(key, sources[i]).IsSmart = sources[i].Contains("{");
            english.AddEntry(key, "Hello {playerName}").IsSmart = true;
            var raw = i == 3 ? "東京" : sources[i];
            rows.Append(JsonUtility.ToJson(new DialogueProbe.Row {
                id = prefix + key, text = raw, display = raw.Replace("東京", "東京(とうきょう)")
            })).Append('\n');
        }
        tables.SharedData.RenameKey(DialogueProbe.First, "renamed");
        EditorUtility.SetDirty(japanese);
        EditorUtility.SetDirty(english);
        EditorUtility.SetDirty(tables.SharedData);
        AssetDatabase.SaveAssets();
        System.IO.File.WriteAllText("Assets/Lines.txt", rows.ToString());
        AssetDatabase.ImportAsset("Assets/Lines.txt");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
        var probe = new GameObject("Probe").AddComponent<DialogueProbe>();
        probe.prefix = prefix;
        probe.lines = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Lines.txt");
        EditorSceneManager.SaveScene(scene, "Assets/Test.unity");
        AddressableAssetSettings.BuildPlayerContent(out var content);
        if (!string.IsNullOrEmpty(content.Error)) throw new System.Exception(content.Error);
        var report = BuildPipeline.BuildPlayer(new[]{"Assets/Test.unity"},
            System.Environment.GetEnvironmentVariable("PROBE_EXE"), BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
'''

PROBE = r'''
using System.Collections;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UMecari.Samples;

public class DialogueProbe : MonoBehaviour
{
    public const long First = 9007199254741009L;
    [System.Serializable] public class Row
    {
        public string id, text, display;
        public string locale = "ja", offsetUnit = "utf16";
        public int schemaVersion = 1;
    }
    public string prefix;
    public TextAsset lines;
    LocalizedDialogue view;
    int checks;

    IEnumerator Expect(string status, string text)
    {
        yield return null;
        float limit = Time.realtimeSinceStartup + 10;
        while (view.Status == "Loading" && Time.realtimeSinceStartup < limit) yield return null;
        if (view.Status != status || view.Text != text)
        {
            Debug.LogError("Check " + checks + " got " + view.Status + " / " + view.Text);
            Application.Quit(2);
            yield break;
        }
        checks++;
    }

    IEnumerator Start()
    {
        yield return LocalizationSettings.InitializationOperation;
        var locales = LocalizationSettings.AvailableLocales;
        var ja = locales.GetLocale("ja");
        var en = locales.GetLocale("en");
        LocalizationSettings.SelectedLocale = ja;
        var go = new GameObject("Dialogue");
        go.SetActive(false);
        view = go.AddComponent<LocalizedDialogue>();
        view.dialogue = lines;
        view.entryId = prefix + First;
        view.playerName = "空";
        view.fallbackText = "original";
        go.SetActive(true);
        yield return Expect("Ruby", "空さん、東京(とうきょう)");
        LocalizationSettings.SelectedLocale = en;
        yield return Expect("Translation", "Hello 空");
        LocalizationSettings.SelectedLocale = ja;
        LocalizationSettings.SelectedLocale = en;
        LocalizationSettings.SelectedLocale = ja;
        view.playerName = "星{0}";
        view.Refresh();
        yield return Expect("Ruby", "星{0}さん、東京(とうきょう)");
        view.entryId = prefix + (First + 1);
        view.Refresh();
        yield return Expect("Ruby", "星{0}さん、東京(とうきょう)");
        view.entryId = prefix + (First + 3);
        view.Refresh();
        yield return Expect("Translation", "大阪");
        view.entryId = prefix + (First + 2);
        view.Refresh();
        yield return Expect("Ruby", "東京(とうきょう)");
        LocalizationSettings.SelectedLocale = locales.GetLocale("ja-JP");
        yield return Expect("Translation", "東京");
        LocalizationSettings.SelectedLocale = ja;
        view.entryId = prefix + (First + 4);
        view.playerName = "yuki";
        view.Refresh();
        yield return Expect("Translation (complex Smart String)", "yuki 4 東京");

        // A failed export must not erase the actual translation or poison a later refresh.
        view.entryId = prefix + (First + 2);
        view.dialogue = new TextAsset(lines.text + lines.text);
        view.Refresh();
        yield return Expect("Check formatting and the dialogue file.", "東京");
        view.dialogue = lines;
        view.Refresh();
        yield return Expect("Ruby", "東京(とうきょう)");
        view.entryId = prefix + "0" + First;
        view.Refresh();
        yield return Expect("Check the collection GUID and entry ID.", "original");
        view.entryId = prefix + First;
        view.Refresh();
        go.SetActive(false);
        yield return null;
        yield return null;
        if (view.Text != "original" || checks != 11) { Application.Quit(3); yield break; }
        go.SetActive(true);
        view.entryId = prefix + (First + 900);
        view.Refresh();
        yield return Expect("Translation unavailable. Check Addressables and retry.", "original");
        view.Refresh();
        Destroy(go);
        yield return null;
        yield return null;
        Debug.Log("LOCALIZATION_PLAYER_OK " + checks);
        Application.Quit(0);
    }
}
'''


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--editor", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    out.mkdir(parents=True)
    project = out / "Project"
    for folder in ("Assets/Editor", "Packages", "ProjectSettings"):
        (project / folder).mkdir(parents=True)
    shutil.copytree(SAMPLE, project / "Assets/Runtime")
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
    deps.pop("com.unity.testtools.codecoverage", None)
    deps["com.unity.localization"] = "1.5.8"
    manifest = project / "Packages/manifest.json"
    manifest.write_text(json.dumps({"dependencies": deps}))
    (project / "Assets/DialogueProbe.cs").write_text(PROBE, encoding="utf8")
    (project / "Assets/Editor/DialogueBuild.cs").write_text(BUILDER, encoding="utf8")
    exe = out / "Player/Test.exe"
    env = dict(os.environ, PROBE_EXE=str(exe))
    if os.name == "nt":
        env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])
        env.setdefault("PUBLIC", str(Path(env["SYSTEMDRIVE"] + "/Users/Public")))
    editor = [args.editor.resolve(), "-batchmode", "-nographics", "-quit", "-projectPath", project]

    def run(label, command, timeout):
        log = out / (label + ".log")
        subprocess.run(command + ["-logFile", log], env=env, check=True, timeout=timeout)
        data = log.read_text(encoding="utf8", errors="replace")
        if "error CS" in data or "Exception:" in data:
            raise RuntimeError(label)
        return data

    run("build", editor + ["-buildTarget", "Win64", "-executeMethod", "DialogueBuild.Run"], 1200)
    if any("mecari" in f.name.lower() and f.name != "UMecari.Samples.Localization.dll"
           for f in exe.parent.rglob("*")):
        raise RuntimeError("Unexpected inference files")
    if "LOCALIZATION_PLAYER_OK 12" not in run("player", [exe, "-batchmode", "-nographics"], 90):
        raise RuntimeError("Player probe missing")
    print("Player passed", flush=True)
    (project / "Assets/DialogueProbe.cs").unlink()
    (project / "Assets/Editor/DialogueBuild.cs").unlink()
    del deps["com.unity.localization"]
    manifest.write_text(json.dumps({"dependencies": deps}))
    run("removed", editor, 600)
    if "com.unity.localization" in json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"]:
        raise RuntimeError("Localization still installed")
    print("Removal passed")


if __name__ == "__main__":
    main()
