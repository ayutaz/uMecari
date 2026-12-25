"""Windows integration probe. Optionally cross-build a Linux Player and run it in WSL."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
NAME = "com.ayutaz.umecari"

PROBE = r'''
using System;
using System.IO;
using System.Threading;
using System.Linq;
using UMecari;
using UnityEngine;

public class NativeProbe : MonoBehaviour
{
    public static void Rules()
    {
        const string cells = "⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩";
        if (MecariBraille.KanaToBraille("とーきょーの 23く").Output != cells ||
            MecariBraille.BrailleToHiragana(cells).Output != "とーきょーの　23く")
            throw new Exception("rule conversion");
        try { MecariBraille.KanaToBraille("あ漢字"); throw new Exception("lost input"); }
        catch (ArgumentException) {}
        Debug.Log("PROBE_RULES_OK");
    }

    public static void Verify()
    {
        Rules();
        if (Environment.GetEnvironmentVariable("PROBE_RULES_ONLY") == "1") return;
        byte[] Data(string name) => File.ReadAllBytes(Path.Combine(Environment.GetEnvironmentVariable("PROBE_MODELS"), "mecari_" + name + ".bin"));
        for (int pass = 0; pass < 2; pass++)
        {
            using var converter = new MecariBraille(Data("tenji"), File.ReadAllBytes(Environment.GetEnvironmentVariable("PROBE_SPACES")),
                pass == 0 ? null : Data("pron_aligner"));
            var kana = converter.ToSpacedKana("東京の23区");
            var cells = converter.ToBraille("東京の23区");
            if (kana.Output != "とーきょーの 23く" || cells.Output != MecariBraille.KanaToBraille(kana.Output).Output ||
                cells.Edits.Last().OutputEnd != cells.Output.Length) throw new Exception("model conversion");
            using var aligner = new MecariPronAligner(Data("pron_aligner"));
            if (aligner.ToPron("武井","たけい") != "たけい") throw new Exception("aligner");
            foreach (var name in new[]{"readings","readings_pitch","prons","prons_pitch","tenji"})
            {
                using var analyzer = MecariAnalyzer.CreateFromBytes(Data(name));
                var inputs = new[]{"今日はいい天気ですね。","東京へ行く","東京の23区"};
#if TEST_LTSV
                if (name == "prons_pitch")
                {
                    const string source = "surface:東京\teos:true\n";
                    var sentence = analyzer.LtsvToCorpus(source, ltsv: true);
                    if (!sentence.StartsWith("surface:東京\t") || !sentence.EndsWith("\n\n") ||
                        analyzer.LtsvToCorpus(sentence) != analyzer.LtsvToCorpus(source))
                        throw new Exception("LTSV corpus");
                }
#endif
                var values = analyzer.AnalyzePronunciationBatch(inputs, 2);
                for (int i = 0; i < inputs.Length; i++)
                    if (values[i].Status != MecariStatusCode.Ok || values[i].Value != analyzer.Analyze(inputs[i]).Pronunciation)
                        throw new Exception("batch");
                if (analyzer.AnalyzePronunciationBatch(inputs,1,new CancellationToken(true)).Any(x=>x.Status!=MecariStatusCode.Cancelled))
                    throw new Exception("cancel");
                if (name == "readings" && !analyzer.AnalyzeWith("今日は晴れ",MecariDictionary.Parse("今日\tこんにち")).Pronunciation.StartsWith("こんにち"))
                    throw new Exception("dictionary");
                if (name == "prons_pitch" && analyzer.Analyze(inputs[0]).Pronunciation != "きょーわいーてんきですね")
                    throw new Exception("pronunciation");
            }
        }
        Debug.Log("PROBE_MODELS_OK");
    }

    void Start()
    {
        try { Verify(); Application.Quit(0); }
        catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
    }
}
'''

BUILDER = r'''
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ProbeBuild
{
    public static void Run()
    {
        foreach (var type in new[]{typeof(UMecari.Editor.BrailleWindow), typeof(UMecari.Editor.ScenarioWindow),
            typeof(UMecari.Editor.MecariModelManagerWindow)})
        {
            var window = EditorWindow.GetWindow(type);
            window.Show();
            window.Close();
        }
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64) NativeProbe.Verify();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
        new GameObject("Probe").AddComponent<NativeProbe>();
        EditorSceneManager.SaveScene(scene, "Assets/Probe.unity");
        string mode = System.Environment.GetEnvironmentVariable("PROBE_BACKEND");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,
            mode == "IL2CPP" ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
        var report = BuildPipeline.BuildPlayer(new[]{"Assets/Probe.unity"},
            System.Environment.GetEnvironmentVariable("PROBE_EXE"), EditorUserBuildSettings.activeBuildTarget, BuildOptions.None);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
'''


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for k in ("editor", "dll", "models", "whitespace", "out"):
        parser.add_argument("--" + k, type=Path, required=True)
    parser.add_argument("--wsl", help="WSL distribution to run the Linux Player, using --dll for the Linux .so")
    args = parser.parse_args()
    out = args.out.resolve()
    out.mkdir(parents=True)
    catalog = (ROOT / "Packages" / NAME / "Runtime/Core/Models/MecariOptionalModels.cs").read_text(encoding="utf8")
    assets = re.findall(r'\("([a-z_]+\.bin)", (\d+), "([0-9a-f]{64})"\)', catalog)
    if len(assets) != 8 or len({a[0] for a in assets}) != 8:
        raise ValueError("optional catalog")
    for name, length, digest in assets:
        path = args.whitespace if name == "ja_tenji_whitespace.bin" else args.models / name
        if path.stat().st_size != int(length) or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise ValueError(name)
    digest = hashlib.sha256(args.dll.read_bytes()).hexdigest()
    allowed = {"71f20cc84d781f747ac16119a88e1bc8b7fda4b7650a49a2f580072a4d38e4d4",
                      "8aa0e1becbb1dc1d23f7c2531c9cc6a3970419b9bbe908390fe8973ffbf50830"}
    if args.wsl:
        allowed = {"8734bd4061218789c3d2ba7407c8f87f421b82e5436300605f8809b53949909e"}
    if digest not in allowed:
        raise ValueError("review the new candidate DLL before replacing this fixture")
    project = out / "Project"
    for path in ("Assets/Editor", "Packages", "ProjectSettings"):
        (project / path).mkdir(parents=True)
    pkg = project / "Packages" / NAME
    shutil.copytree(ROOT / "Packages" / NAME, pkg, ignore=shutil.ignore_patterns("Plugins", "Plugins.meta"))
    dest = pkg / "Runtime/Plugins" / ("Linux" if args.wsl else "Windows") / "x86_64"
    dest.mkdir(parents=True)
    dll = dest / ("libmecari_capi.so" if args.wsl else "mecari_capi.dll")
    shutil.copy(args.dll, dll)
    (pkg / "Runtime/Plugins.meta").write_text("fileFormatVersion: 2\nguid: 7a9f1c3e5b2d4e6f8a0b1c2d3e4f5a6b\nfolderAsset: yes\n")
    for path in (dll, dest, dest.parent):
        meta = path.name + ".meta"
        source = ROOT / "native/unity-meta" / path.parent.relative_to(pkg / "Runtime/Plugins") / meta
        shutil.copy(source, path.parent / meta)
    manifest = json.loads((ROOT / "Packages/manifest.json").read_text())
    manifest.pop("testables")
    for key in ("com.unity.test-framework", "com.unity.testtools.codecoverage"):
        manifest["dependencies"].pop(key)
    (project / "Packages/manifest.json").write_text(json.dumps(manifest))
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    (project / "Assets/NativeProbe.cs").write_text(
        ("#define TEST_LTSV\n" if args.wsl or digest == "8aa0e1becbb1dc1d23f7c2531c9cc6a3970419b9bbe908390fe8973ffbf50830" else "") + PROBE,
        encoding="utf8")
    (project / "Assets/Editor/ProbeBuild.cs").write_text(BUILDER, encoding="utf8")
    env = dict(os.environ, UMECARI_OFFLINE="1", PROBE_MODELS=str(args.models.resolve()),
               PROBE_SPACES=str(args.whitespace.resolve()))
    env.pop("UMECARI_NATIVE_LIB", None)
    env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])

    wsl = ["wsl.exe", "-d", args.wsl, "--exec"]

    def linux_path(path):
        return subprocess.check_output(wsl + ["wslpath", "-a", path.resolve().as_posix()], text=True).strip()

    def run(label, cmd, rules=False):
        log = out / (label + ".log")
        building = label.startswith("build-")
        destination = log
        if args.wsl and not building:
            destination = linux_path(log)
            cmd = wsl + ["env", "-u", "UMECARI_NATIVE_LIB", "UMECARI_OFFLINE=1",
                         "PROBE_RULES_ONLY=" + ("1" if rules else "0"),
                         "PROBE_MODELS=" + ("" if rules else linux_path(args.models)),
                         "PROBE_SPACES=" + ("" if rules else linux_path(args.whitespace)),
                         "timeout", "180", linux_path(cmd[0])]
        proc = subprocess.run([*cmd, "-batchmode", "-nographics", "-logFile", destination],
                              env=dict(env, PROBE_RULES_ONLY="1" if rules else "0"), timeout=1800)
        content = log.read_text(encoding="utf8", errors="replace")
        if proc.returncode or (not (building and args.wsl) and (
                "PROBE_RULES_OK" not in content or ("PROBE_MODELS_OK" in content) == rules)):
            raise RuntimeError(label)
        print(label, "pass", flush=True)

    for mode in ("Mono", "IL2CPP"):
        exe = out / mode / ("Probe.x86_64" if args.wsl else "Probe.exe")
        env.update(PROBE_BACKEND=mode, PROBE_EXE=str(exe))
        run("build-" + mode, [args.editor.resolve(), "-quit", "-projectPath", project, "-buildTarget",
                             "StandaloneLinux64" if args.wsl else "Win64",
                             "-executeMethod", "ProbeBuild.Run"])
        dlls = list(exe.parent.rglob(dll.name))
        if len(dlls) != 1 or hashlib.sha256(dlls[0].read_bytes()).digest() != hashlib.sha256(dll.read_bytes()).digest():
            raise RuntimeError("wrong player DLL")
        run(mode + "-rules", [exe], True)
        run(mode + "-models", [exe])
        print(mode, "size bytes", sum(f.stat().st_size for f in exe.parent.rglob("*") if f.is_file()))


if __name__ == "__main__":
    main()
