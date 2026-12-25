"""Run the imported dynamic sample in a disposable Windows Player, with and without cached data."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
PROBE = r'''
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UMecari;
using UMecari.Samples;

public sealed class DynamicProbe : MonoBehaviour
{
    // Test-only observation of the label backing fields. No private dependencies in the sample.
    static string Field(DynamicReading view, string name) => (string)typeof(DynamicReading)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
    static void Cache(string name)
    {
        MecariModelManager.Default = new MecariModelManager(
            System.IO.Path.Combine(Environment.GetEnvironmentVariable("PROBE_ROOT"), name))
            { OfflineMode = true, AlwaysVerify = true };
    }
    IEnumerator Start()
    {
        Cache("empty");
        var view = gameObject.AddComponent<DynamicReading>();
        view.text = "東京";
        float deadline = Time.realtimeSinceStartup + 25;
        while (!(Field(view,"status")??"").Contains("retry") && Time.realtimeSinceStartup < deadline)
            yield return null;
        if (Field(view,"display") != "東京" || !Field(view,"status").Contains("retry"))
        { Application.Quit(3); yield break; }
        view.enabled=false;
        Cache("cache");
        for(int iteration=0;iteration<2;iteration++)
        {
            view.enabled=true;
            for (int i=0;i<24;i++)
            {
                view.text = (i%3==0) ? "" : (i%3==1) ? "東京" : "京都";
                yield return null;
            }
            view.text = "今日、本を読む";
            deadline = Time.realtimeSinceStartup + 25;
            while (Field(view,"display")!="今日(きょう)、本(ほん)を読(よ)む" && Time.realtimeSinceStartup < deadline)
                yield return null;
            if(Field(view,"display")!="今日(きょう)、本(ほん)を読(よ)む" || MecariRuntime.LiveAnalyzerCount!=1)
            { Application.Quit(4); yield break; }
            view.text="";
            yield return null;
            yield return null;
            if(Field(view,"display")!="") { Application.Quit(5); yield break; }
            view.enabled=false;
            yield return null;
            if(MecariRuntime.LiveAnalyzerCount!=0) { Application.Quit(6); yield break; }
        }
        Debug.Log("DYNAMIC_OK");
        Application.Quit(0);
    }
}
'''
BUILDER = r'''
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class BuildDynamic
{
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
        new GameObject("Probe").AddComponent<DynamicProbe>();
        EditorSceneManager.SaveScene(scene,"Assets/Probe.unity");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        var build=BuildPipeline.BuildPlayer(new[]{"Assets/Probe.unity"},System.Environment.GetEnvironmentVariable("PROBE_EXE"),
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        if(build.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
'''


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    for key in ("editor", "rehearsal", "model", "out"):
        cli.add_argument("--" + key, type=Path, required=True)
    a = cli.parse_args()
    out = a.out.resolve()
    out.mkdir(parents=True)
    project = out / "Project"
    for d in ["Assets/Editor", "Packages", "ProjectSettings", "Game"]:
        (project / d).mkdir(parents=True)
    pkg = a.rehearsal / "Fresh/Packages"
    tgz, = pkg.glob("com.ayutaz.umecari-*.tgz")
    sample, = (a.rehearsal / "Fresh/Assets/Samples").rglob("DynamicReading.cs")
    shutil.copy(tgz, project / "Packages")
    shutil.copy(pkg / "manifest.json", project / "Packages")
    shutil.copy(sample, project / "Assets")
    (project / "Assets/DynamicProbe.cs").write_text(PROBE, encoding="utf8")
    (project / "Assets/Editor/BuildDynamic.cs").write_text(BUILDER, encoding="utf8")
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    folder = out / "cache/models-20261212"
    folder.mkdir(parents=True)
    if hashlib.sha256(a.model.read_bytes()).hexdigest() != "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca":
        raise ValueError("Unexpected Readings model")
    shutil.copy(a.model, folder / "mecari_readings.bin.xz")
    game = out / "Game/Probe.exe"
    game.parent.mkdir()
    env = dict(os.environ, PROBE_ROOT=str(out), PROBE_EXE=str(game), UMECARI_OFFLINE="1")
    env.pop("UMECARI_NATIVE_LIB", None)
    subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-projectPath", project, "-quit",
                    "-buildTarget", "Win64", "-executeMethod", "BuildDynamic.Run", "-logFile", out / "build.log"],
                   check=True, timeout=1200, env=env)
    log = out / "player.log"
    subprocess.run([game, "-batchmode", "-nographics", "-logFile", log], check=True, timeout=100, env=env)
    content = log.read_text(encoding="utf8", errors="replace")
    if "DYNAMIC_OK" not in content or "Exception:" in content:
        raise RuntimeError("Unexpected player log")
    print("Missing model fallback, rapid input, clear, disable and re-enable passed")


if __name__ == "__main__":
    main()
