"""Isolated Windows authoring and SDK-free player acceptance with the checked-out sample."""
import argparse
import hashlib
import tarfile
import csv
import json
import os
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PKG = ROOT / "Packages/com.ayutaz.umecari"

AUTHOR = r'''
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UMecari;

public static class ScenarioAcceptance
{
    [Serializable] class Data
    {
        public int schemaVersion = 1;
        public string offsetUnit = "utf16";
        public string id, locale, text, display;
        public List<ScenarioRuby> ruby;
    }

    public static void Export()
    {
        string dir = Environment.GetEnvironmentVariable("SCENARIO_SAMPLE");
        var rows = ScenarioTable.Parse(ScenarioTable.ReadUtf8(Path.Combine(dir, "dialogue.csv")));
        var dict = MecariDictionary.Parse(ScenarioTable.ReadUtf8(Path.Combine(dir, "readings.tsv")));
        using var analyzer = MecariAnalyzer.CreateFromFile(Environment.GetEnvironmentVariable("SCENARIO_MODEL"));
        var json = new System.Text.StringBuilder();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var fields in rows.Skip(1))
        {
            if (fields[1] != "ja") continue;
            var spans = ScenarioRuby.Generate(fields[3], analyzer, dict);
            if (fields[0] == "0004" || fields[0] == "0005")
                spans = new List<ScenarioRuby> { new ScenarioRuby(0,1,fields[0]=="0004"?"はじめ":"いち","manual") };
            var data = new Data { id=fields[0], locale=fields[1], text=fields[3], ruby=spans,
                display=ScenarioRuby.Format(fields[3], spans) };
            json.Append(JsonUtility.ToJson(data)).Append('\n');
        }
        ScenarioTable.Save(Environment.GetEnvironmentVariable("SCENARIO_JSON"), json.ToString());
        Debug.Log("SCENARIO_EXPORT_MS " + timer.ElapsedMilliseconds);
    }
}
'''

LOCALIZATION = r'''
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UMecari.Samples;
public static class TableProbe
{
    public static void Run()
    {
        UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true);
        UnityEditor.AssetDatabase.SaveAssets();
        var c = LocalizationEditorSettings.CreateStringTableCollection("Dialogue","Assets",
            new[] { Locale.CreateLocale("ja"), Locale.CreateLocale("en") });
        var ja = (StringTable)c.GetTable("ja");
        var en = (StringTable)c.GetTable("en");
        const long id = 9007199254741009L;
        c.SharedData.AddKey("intro",id);
        const string source = "<b>{playerName}</b>さん、東京都に着きました。";
        ja.AddEntry(id,source).IsSmart = true;
        en.AddEntry(id,"Hello {playerName}").IsSmart = true;
        var before = LocalizationScenario.Rows(ja)[1];
        c.SharedData.RenameKey(id, "renamed");
        var after = LocalizationScenario.Rows(ja)[1];
        if (!before[0].EndsWith("/9007199254741009") || before[0]!=after[0] ||
            after[2]!="renamed" || after[3]!=source || after[4]!="true" ||
            !en.GetEntry(id).IsSmart || en.GetEntry(id).LocalizedValue!="Hello {playerName}")
            throw new System.Exception("Table identity or source changed");
        try { LocalizationScenario.Rows(en); throw new System.Exception("Non-Japanese accepted"); }
        catch (System.ArgumentException) {}
        UnityEngine.Debug.Log("SCENARIO_LOCALIZATION_OK");
    }
}
'''

BUILDER = r'''
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using System.Linq;

public static class DisplayBuild
{
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
        var display = new GameObject("Offline").AddComponent<OfflineDialogue>();
        display.dialogue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/dialogue.txt");
        if (!display.dialogue) throw new System.Exception("No exported dialogue");
        display.gameObject.AddComponent<DisplayProbe>();
        EditorSceneManager.SaveScene(scene, "Assets/Display.unity");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var report = BuildPipeline.BuildPlayer(new[]{"Assets/Display.unity"},
            System.Environment.GetEnvironmentVariable("DISPLAY_EXE"), BuildTarget.StandaloneWindows64, BuildOptions.None);
        System.IO.File.WriteAllLines("files.txt", report.GetFiles().Select(x=>x.path));
        if (report.summary.result != BuildResult.Succeeded) throw new System.Exception("Player build failed");
    }
}
'''

PROBE = r'''
using System.Collections;
using UnityEngine;

public class DisplayProbe : MonoBehaviour
{
    IEnumerator Start()
    {
        var display = GetComponent<OfflineDialogue>();
        if (!display || !display.dialogue || !display.dialogue.text.Contains("一(はじめ)"))
        {
            Application.Quit(2);
            yield break;
        }
        // Bound the panel to leave both the text viewport and Next button on screen.
        if (OfflineDialogue.PanelHeight(280, 450) != 280 ||
            OfflineDialogue.PanelHeight(800, 450) != 426 ||
            OfflineDialogue.PanelHeight(10, 450) != 210)
        {
            Application.Quit(6);
            yield break;
        }
        var first = JsonUtility.FromJson<OfflineDialogue.Line>(display.dialogue.text.Split('\n')[0]);
        if (OfflineDialogue.Reveal(first,1) != "" || OfflineDialogue.Reveal(first,2) != "今日(きょう)" ||
            OfflineDialogue.Reveal(first,first.text.Length) != first.display)
        {
            Application.Quit(3);
            yield break;
        }
        // A grade-hidden reading may also appear literally in the author's text.
        const string hiddenJson = @"{""text"":""一(いち)と本"",""display"":""一(いち)と本(ほん)"",""ruby"":[{""start"":0,""end"":1,""reading"":""いち""},{""start"":6,""end"":7,""reading"":""ほん""}],""hiddenRubyStarts"":[0]}";
        var hidden = JsonUtility.FromJson<OfflineDialogue.Line>(hiddenJson);
        if (OfflineDialogue.Reveal(hidden, 1) != "一" ||
            OfflineDialogue.Reveal(hidden, 5) != "一(いち)" ||
            OfflineDialogue.Reveal(hidden, 7) != hidden.display)
        {
            Application.Quit(9);
            yield break;
        }
        foreach (var cluster in new[] { "葛\U000E0100", "か\u3099", "ｶﾞ", "👩‍💻", "🇯🇵", "👍🏽" })
        {
            var line = new OfflineDialogue.Line { text = cluster+"!", display = cluster+"!" };
            for (int k = 1; k < cluster.Length; k++)
                if (OfflineDialogue.Reveal(line, k) != "")
                {
                    Debug.LogError("Partial text element at " + k);
                    Application.Quit(4);
                    yield break;
                }
            if (OfflineDialogue.Reveal(line, cluster.Length) != cluster)
            {
                Application.Quit(5);
                yield break;
            }
        }
        for (int i=0;i<5;i++)
        {
            display.index=i;
            yield return null;
            yield return new WaitForEndOfFrame();
            if (i==0) ScreenCapture.CaptureScreenshot(System.Environment.GetEnvironmentVariable("SCENARIO_SHOT"));
        }
        // A short line would never exercise the scroll view. Supply a separate
        // fixture without modifying the export or its record count.
        display.enabled = false;
        var longLabel = new GameObject("Overflow");
        longLabel.SetActive(false);
        var large = longLabel.AddComponent<OfflineDialogue>();
        var sample = new OfflineDialogue.Line {
            schemaVersion = 1, id = "long", locale = "ja",
            text = new string('本', 280), display = string.Concat(System.Linq.Enumerable.Repeat("本(ほん)", 280))
        };
        large.dialogue = new TextAsset(JsonUtility.ToJson(sample));
        longLabel.SetActive(true);
        yield return null;
        yield return new WaitForEndOfFrame();
        var directory = System.IO.Path.GetDirectoryName(System.Environment.GetEnvironmentVariable("SCENARIO_SHOT"));
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(directory, "overflow.png"));
        yield return new WaitForSeconds(1);
        Debug.Log("SCENARIO_DISPLAY_OK");
        Application.Quit(0);
    }
}
'''


def check(ok, message):
    if not ok:
        raise RuntimeError(message)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    install = cli.add_mutually_exclusive_group(required=True)
    install.add_argument("--plugins", type=Path)
    install.add_argument("--tar", type=Path)
    cli.add_argument("--sha256")
    for key in ("editor", "out", "models"):
        cli.add_argument("--" + key, type=Path, required=True)
    cli.add_argument("--localization", action="store_true")
    args = cli.parse_args()
    out = args.out.resolve()
    out.mkdir(parents=True)
    pkg = PKG
    if args.tar:
        check(args.sha256 and hashlib.sha256(args.tar.read_bytes()).hexdigest() == args.sha256, "tar hash")
        with tarfile.open(args.tar) as tar:
            tar.extractall(out / "unpacked", filter="data")
        pkg = out / "unpacked/package"
    check(hashlib.sha256((args.models / "mecari_readings.bin.xz").read_bytes()).hexdigest() ==
          "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca", "readings model")
    env = dict(os.environ, UMECARI_OFFLINE="1", SCENARIO_JSON=str(out / "dialogue.jsonl"),
               SCENARIO_MODEL=str(args.models.resolve() / "mecari_readings.bin.xz"),
               SCENARIO_SAMPLE=str(pkg / "Samples~/Scenario"), DISPLAY_EXE=str(out / "Game/Dialogue.exe"),
               SCENARIO_SHOT=str(out / "display.png"))
    env.pop("UMECARI_NATIVE_LIB", None)
    env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])
    env.setdefault("PUBLIC", str(Path(env["SYSTEMDRIVE"] + "/Users/Public")))

    def project(folder, deps):
        p = out / folder
        for d in ("Assets/Editor", "Packages", "ProjectSettings"):
            (p / d).mkdir(parents=True)
        (p / "Packages/manifest.json").write_text(json.dumps(deps))
        (p / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
        return p

    def editor(p, name, *extra):
        log = out / (name + ".log")
        subprocess.run([args.editor.resolve(), "-batchmode", "-nographics", "-projectPath", p,
                        "-logFile", log, *extra], timeout=1200, check=True, env=env)
        check("error CS" not in log.read_text(encoding="utf8", errors="replace"), name)
        print(name, "exit 0", flush=True)

    manifest = json.loads((ROOT / "Packages/manifest.json").read_text())
    manifest["dependencies"].pop("com.unity.testtools.codecoverage", None)
    if args.localization:
        manifest["dependencies"]["com.unity.localization"] = "1.5.8"
    if args.tar:
        manifest["dependencies"][PKG.name] = "file:" + args.tar.name
    a = project("Author", manifest)
    if args.tar:
        shutil.copy(args.tar, a / "Packages")
    else:
        dest = a / "Packages" / PKG.name
        shutil.copytree(PKG, dest, ignore=shutil.ignore_patterns("Plugins", "Plugins.meta"))
        shutil.copytree(args.plugins, dest / "Runtime/Plugins", dirs_exist_ok=True)
        shutil.copy(args.plugins.with_suffix(".meta"), dest / "Runtime")
    code = AUTHOR
    if args.localization:
        (a / "Assets/Editor/TableProbe.cs").write_text(LOCALIZATION, encoding="utf8")
        code = code.replace("string dir =", "TableProbe.Run(); string dir =")
    (a / "Assets/Editor/ScenarioAcceptance.cs").write_text(code, encoding="utf8")
    for sample in ("Scenario", "Dynamic", "FuriganaDemo", "Localization"):
        if (pkg / "Samples~" / sample).exists():
            shutil.copytree(pkg / "Samples~" / sample, a / "Assets" / sample)
    editor(a, "export", "-quit", "-executeMethod", "ScenarioAcceptance.Export")
    if args.tar:
        lock = json.loads((a / "Packages/packages-lock.json").read_text())["dependencies"][PKG.name]
        check(lock["source"] == "local-tarball" and lock["version"] == "file:" + args.tar.name, "wrong source")
        dll, = (a / "Library/PackageCache").glob(PKG.name + "@*/Runtime/Plugins/Windows/x86_64/mecari_capi.dll")
        check(dll.read_bytes() == (pkg / "Runtime/Plugins/Windows/x86_64/mecari_capi.dll").read_bytes(), "DLL mismatch")
    if args.localization:
        check("SCENARIO_LOCALIZATION_OK" in (out / "export.log").read_text(encoding="utf8", errors="replace"),
              "localization probe not executed")
    with (pkg / "Samples~/Scenario/dialogue.csv").open(encoding="utf8", newline="") as f:
        rows = [r for r in csv.DictReader(f) if r["locale"] == "ja"]
    data = [json.loads(x) for x in (out / "dialogue.jsonl").read_text(encoding="utf8").split("\n") if x]
    check(len(rows) >= 100 and len(rows) == len(data), "wrong record count")
    for r, x in zip(rows, data):
        check(all(r[k] == x[k] for k in ("id", "locale", "text")), "source mismatch")
        raw = r["text"].encode("utf-16-le")
        cursor = 0
        parts = []
        for span in x["ruby"]:
            end = 2 * span["end"]
            check(cursor <= 2 * span["start"] < end <= len(raw), "invalid range")
            parts.append(raw[cursor:end].decode("utf-16-le") + "(" + span["reading"] + ")")
            cursor = end
        check("".join(parts) + raw[cursor:].decode("utf-16-le") == x["display"], "display mismatch")
    check([x["display"] for x in data[3:5]] == ["一(はじめ)", "一(いち)"], "manual override mismatch")
    check(data[1]["display"].startswith("<b>{playerName}</b>"), "variable changed")
    check(data[6]["display"].startswith("<ruby=えき>駅</ruby>"), "double ruby")
    print(len(data), "verified records", flush=True)
    b = project("Display", {"dependencies": {"com.unity.modules.imgui": "1.0.0",
                "com.unity.modules.screencapture": "1.0.0", "com.unity.modules.jsonserialize": "1.0.0"}})
    shutil.copy(pkg / "Samples~/Scenario/OfflineDialogue.cs", b / "Assets")
    shutil.copy(out / "dialogue.jsonl", b / "Assets/dialogue.txt")
    (b / "Assets/Editor/DisplayBuild.cs").write_text(BUILDER)
    (b / "Assets/DisplayProbe.cs").write_text(PROBE, encoding="utf8")
    editor(b, "display-build", "-quit", "-buildTarget", "Win64", "-executeMethod", "DisplayBuild.Build")
    paths = (b / "files.txt").read_text(encoding="utf-8-sig").splitlines()
    check(paths, "empty build report")
    for path in [Path(x) for x in paths] + list((out / "Game").rglob("*")):
        check("mecari" not in path.name.lower() and not path.name.startswith("UnityEditor")
              and not path.name.endswith((".bin.xz", "whitespace.bin")), "unexpected player content")
    log = out / "display.log"
    subprocess.run([env["DISPLAY_EXE"], "-screen-fullscreen", "0", "-screen-width", "800",
                    "-screen-height", "450", "-logFile", log], timeout=120, check=True, env=env)
    content = log.read_text(encoding="utf8", errors="replace")
    check("SCENARIO_DISPLAY_OK" in content and "Exception:" not in content and
          all((out / filename).is_file() for filename in ("display.png", "overflow.png")),
          "missing display evidence")
    for mode, count in (("EditMode", 15), ("PlayMode", 34)):
        xml = out / (mode + ".xml")
        marker = out / (mode + ".started")
        marker.touch(exist_ok=False)
        editor(a, mode, "-runTests", "-testPlatform", mode, "-testResults", xml,
               "-umecariTestModelDir", args.models.resolve())
        import sys
        subprocess.run([sys.executable, "-I", Path(__file__).with_name("check_results.py"), "--report", xml,
                        "--suite", "play" if mode == "PlayMode" else "editor", "--started", marker,
                        "--exit-code", "0"], check=True)
        cases = list(ET.parse(xml).iter("test-case"))
        check(len(cases) >= count and all(x.get("result") == "Passed" for x in cases), mode)
        if mode == "PlayMode":
            check(sum("NativeBackendTests" in x.get("fullname", "") for x in cases) >= 4, "native missing")


if __name__ == "__main__":
    main()
