"""Build an isolated Unity 6 Windows Player with Localization and the SDK-free display sample."""
import argparse
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import Thread
import os
import re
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
        PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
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
            System.Environment.GetEnvironmentVariable("PROBE_EXE"), BuildTarget.StandaloneWindows64, BuildOptions.Development);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
'''

PROBE = r'''
using System.Collections;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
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
        // The optional remote catalog is served only on loopback. Lose it,
        // keep the regular translation available, then retry at the same URL.
        var path=System.Environment.GetEnvironmentVariable("PROBE_CATALOG");
        var old=UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler;
        bool failed=false;
        UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler=(op,e) =>
        {
            if (e.ToString().Contains(path)) failed=true;
            else if(old!=null) old(op,e);
            else Debug.LogException(e);
        };
        try
        {
            var request=Addressables.LoadContentCatalogAsync(path,false);
            yield return request;
            if(request.Status!=AsyncOperationStatus.Failed || !failed) { Application.Quit(4); yield break; }
            Addressables.Release(request);
        }
        finally { UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler=old; }
        view.entryId=prefix+(First+2);
        view.Refresh();
        yield return Expect("Ruby","東京(とうきょう)");
        System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("PROBE_RETRY"),"ready");
        var recovered=Addressables.LoadContentCatalogAsync(path,false);
        yield return recovered;
        if(recovered.Status!=AsyncOperationStatus.Succeeded || recovered.Result==null)
        { Application.Quit(5); yield break; }
        Addressables.RemoveResourceLocator(recovered.Result);
        Addressables.Release(recovered);
        Debug.Log("CATALOG_RECOVERED");

        // Check the Localization PlayMode auto-release contract without acquiring handles.
        var guid=System.Guid.ParseExact(prefix.Substring(0,32),"N");
        var observed=new AsyncOperationHandle[32];
        int cycles = int.Parse(System.Environment.GetEnvironmentVariable("PROBE_CYCLES"));
        for (int cycle = 1; cycle <= cycles; cycle++)
        {
            LocalizationSettings.SelectedLocale = en;
            yield return null;
            LocalizationSettings.SelectedLocale = ja;
            for (int batch = 0; batch < 128; batch++)
            {
                for (int j = 0; j < observed.Length; j++)
                {
                    view.entryId = prefix + (First + 2);
                    view.Refresh();
                    observed[j] = LocalizationSettings.StringDatabase.GetTableEntryAsync(guid, First + 2);
                }
                yield return Expect("Ruby", "東京(とうきょう)");
                yield return null;
                yield return null;
                foreach (var h in observed) if (h.IsValid()) { Application.Quit(6); yield break; }
            }
            // Diagnostic Player only. Measure comparable live sets between cycles.
            long managed = System.GC.GetTotalMemory(true);
            long allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            Debug.Log($"LOC_MEMORY {cycle} {managed} {allocated}");
        }
        Debug.Log("AUTO_RELEASE_OK " + (cycles * 4096));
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
    parser.add_argument("--memory-cycles", type=int, default=1, help="1..64 groups of 4096 refreshes")
    args = parser.parse_args()
    cycles = args.memory_cycles
    if not 1 <= cycles <= 64:
        parser.error("--memory-cycles must be in 1..64")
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
    env = dict(os.environ, PROBE_EXE=str(exe), PROBE_CYCLES=str(cycles))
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
    if any("mecari" in f.name.lower() and f.name not in ("UMecari.Samples.Localization.dll", "UMecari.Samples.Localization.pdb")
           for f in exe.parent.rglob("*")):
        raise RuntimeError("Unexpected inference files")
    requests = []
    marker = out / "retry"
    catalog = exe.parent / "Test_Data/StreamingAssets/aa/catalog.bin"

    class Handler(BaseHTTPRequestHandler):
        def do_GET(self):
            if self.path != "/catalog.bin":
                self.send_error(404)
                return
            ready = marker.is_file()
            requests.append(ready)
            data = catalog.read_bytes() if ready else b""
            self.send_response(200 if ready else 503)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
        env["PROBE_CATALOG"] = f"http://127.0.0.1:{server.server_port}/catalog.bin"
        env["PROBE_RETRY"] = str(marker)
        Thread(target=server.serve_forever, daemon=True).start()
        try:
            result = run("player", [exe, "-batchmode", "-nographics"], 180 + 30 * cycles)
        finally:
            server.shutdown()
    if (not requests or requests[0] or not requests[-1] or "CATALOG_RECOVERED" not in result or
            f"AUTO_RELEASE_OK {4096 * cycles}" not in result or
            f"LOCALIZATION_PLAYER_OK {13 + 128 * cycles}" not in result):
        raise RuntimeError("Player probe missing")
    samples = [list(map(int, row)) for row in re.findall(
        r"(?m)^LOC_MEMORY (\d+) (\d+) (\d+)\r?$", result)]
    if [row[0] for row in samples] != list(range(1, cycles + 1)) or any(
            min(row[1:]) <= 0 for row in samples):
        raise RuntimeError("Incomplete memory series")
    (out / "memory.json").write_text(json.dumps([
        dict(cycle=i, managed_bytes=m, unity_allocated_bytes=u) for i, m, u in samples], indent=2))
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
