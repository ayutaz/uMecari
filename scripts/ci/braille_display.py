"""Export actual conversions in a disposable authoring project and display them without any SDK."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).parent.resolve()))
from scenario_player import BUILDER

EXPORT = r'''
using System;
using System.IO;
using UnityEngine;
using UMecari;
public static class ExportCells
{
    [Serializable] class Record
    {
        public int schemaVersion = 1;
        public string id="tenji-001", locale="ja", text="東京の23区", display="東京の23区";
        public string offsetUnit="utf16", spacedKana, braille, reverse;
        public ScenarioRuby[] ruby=Array.Empty<ScenarioRuby>();
    }

    public static void Run()
    {
        var record = new Record();
        using var converter = new MecariBraille(File.ReadAllBytes(Environment.GetEnvironmentVariable("TENJI_MODEL")),
            File.ReadAllBytes(Environment.GetEnvironmentVariable("SPACE_MODEL")));
        record.spacedKana = converter.ToSpacedKana(record.text).Output;
        record.braille = converter.ToBraille(record.text).Output;
        record.reverse = MecariBraille.BrailleToHiragana(record.braille).Output;
        if (record.braille!=MecariBraille.KanaToBraille(record.spacedKana).Output) throw new Exception("Conversion mismatch");
        ScenarioTable.Save(Environment.GetEnvironmentVariable("CELL_JSON"),JsonUtility.ToJson(record)+"\n");
        Debug.Log("EXPORT_CELLS_OK");
    }
}
'''
PROBE = r'''
using UnityEngine;
using System.Collections;

public class DisplayProbe : MonoBehaviour
{
    IEnumerator Start()
    {
        var display=GetComponent<OfflineDialogue>();
        display.showBraille=true;
        var data=JsonUtility.FromJson<OfflineDialogue.Line>(display.dialogue.text);
        if (data.text!="東京の23区" || data.braille!="⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩")
        { Application.Quit(1); yield break; }
        for(int i=0;i<5;i++) yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(System.Environment.GetEnvironmentVariable("CELL_SHOT"));
        yield return new WaitForSeconds(1);
        Debug.Log("CELL_DISPLAY_OK");
        Application.Quit(0);
    }
}
'''


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ("editor", "extended", "out", "tenji", "spaces"):
        p.add_argument("--" + key, type=Path, required=True)
    a = p.parse_args()
    out = a.out.resolve()
    out.mkdir(parents=True)
    game = out / "Game/Dialogue.exe"
    game.parent.mkdir()
    source = a.extended / "Project"
    env = dict(os.environ, UMECARI_OFFLINE="1", TENJI_MODEL=str(a.tenji.resolve()), SPACE_MODEL=str(a.spaces.resolve()),
               CELL_JSON=str(out / "cells.jsonl"), CELL_SHOT=str(out / "cells.png"), DISPLAY_EXE=str(game))
    env.pop("UMECARI_NATIVE_LIB", None)
    for file, expected in ((a.tenji, "bffd8bcc0a4df0cf92d6f44b0c5e5b206e4fd532e7f493dc8912e54eb28a7125"),
                           (a.spaces, "8affe6b4b2e150c27d2a253635d698f6243c747f01b5fb174559274674f494ed"),
                           (source / "Packages/com.ayutaz.umecari/Runtime/Plugins/Windows/x86_64/mecari_capi.dll",
                            "71f20cc84d781f747ac16119a88e1bc8b7fda4b7650a49a2f580072a4d38e4d4")):
        if hashlib.sha256(file.read_bytes()).hexdigest() != expected:
            raise ValueError(file.name)
    for label in ("Author", "Display"):
        project = out / label
        (project / "Assets/Editor").mkdir(parents=True)
        (project / "ProjectSettings").mkdir()
        (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
        if label == "Author":
            shutil.copytree(source / "Packages", project / "Packages")
            (project / "Assets/Editor/ExportCells.cs").write_text(EXPORT, encoding="utf8")
            method = "ExportCells.Run"
        else:
            (project / "Packages").mkdir()
            modules = {"com.unity.modules." + key: "1.0.0" for key in ("imgui", "screencapture", "jsonserialize")}
            (project / "Packages/manifest.json").write_text(json.dumps(dict(dependencies=modules)))
            shutil.copy(ROOT / "Packages/com.ayutaz.umecari/Samples~/Scenario/OfflineDialogue.cs", project / "Assets")
            shutil.copy(out / "cells.jsonl", project / "Assets/dialogue.txt")
            (project / "Assets/Editor/DisplayBuild.cs").write_text(BUILDER)
            (project / "Assets/DisplayProbe.cs").write_text(PROBE, encoding="utf8")
            method = "DisplayBuild.Build"
        subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-projectPath", project, "-quit",
                        "-buildTarget", "Win64", "-executeMethod", method, "-logFile", out / (label + ".log")],
                       env=env, timeout=1200, check=True)
        record = json.loads((out / "cells.jsonl").read_text(encoding="utf8"))
        if (record["text"], record["spacedKana"], record["braille"], record["reverse"]) != (
                "東京の23区", "とーきょーの 23く", "⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩", "とーきょーの　23く"):
            raise RuntimeError("Changed output")
        print(label, "passed", flush=True)
    report = (out / "Display/files.txt").read_text(encoding="utf-8-sig").splitlines()
    if not report or any("mecari" in path.name.lower() or "whitespace.bin" in path.name or "UnityEditor" in path.name
                         for path in list(map(Path, report)) + list(game.parent.rglob("*"))):
        raise RuntimeError("Incorrect player contents")
    subprocess.run([game, "-screen-fullscreen", "0", "-screen-width", "800", "-screen-height", "450",
                    "-logFile", out / "player.log"], env=env, timeout=100, check=True)
    if "CELL_DISPLAY_OK" not in (out / "player.log").read_text(encoding="utf8") or not (out / "cells.png").is_file():
        raise RuntimeError("Missing display proof")
    print("Inspect cells.png before accepting the rendered glyphs")


if __name__ == "__main__":
    main()
