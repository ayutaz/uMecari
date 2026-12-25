"""Unity Editor integration probe using optional public display packages. Local projects only."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[2]
CODE = r'''
using System;
using System.IO;
using TMPro;
using TMP_Ruby;
using UMecari;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class RubyProbe
{
    public static void Run()
    {
        var canvas = new GameObject("Preview", typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var font = TMP_FontAsset.CreateFontAsset(Environment.GetEnvironmentVariable("RUBY_FONT"), 0,
            90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
        if (!font) throw new Exception("No font");
        string text = "今日、本を読む";
        var spans = new[]{new ScenarioRuby(0,2,"きょう"),new ScenarioRuby(3,4,"ほん"),new ScenarioRuby(5,6,"よ")};
        var styles = new[]{RubyFormat.Parentheses, RubyFormat.RubyTextMeshPro, RubyFormat.TextMeshProRuby};
        for (int i=0; i<styles.Length; i++)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(canvas.transform,false);
            TMP_Text label = i==1 ? (TMP_Text)go.AddComponent<RubyTextMeshProUGUI>() : go.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 40;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(940,130);
            label.rectTransform.anchoredPosition = new Vector2(0,140 - 140*i);
            string value = ScenarioRuby.Format(text,spans,styles[i]);
            string previous = null;
            for (int trial=0;trial<2;trial++)
            {
                if (i==0) { label.richText=false; label.SetText(value); }
                if (i==1) ((RubyTextMeshProUGUI)label).SetUneditedText(value);
                if (i==2) label.SetTextAndExpandRuby(value);
                Canvas.ForceUpdateCanvases();
                label.ForceMeshUpdate(true, true);
                string parsed=label.GetParsedText();
                if (label.textInfo.lineCount!=1 || !parsed.Contains("きょう") || !parsed.Contains("今日") ||
                    parsed.Contains("<") || label.textBounds.size.x<=0 || label.textBounds.size.x>940 ||
                    (previous!=null && parsed!=previous)) throw new Exception("Invalid layout " + i + " " + parsed);
                for(int j=0;j<label.textInfo.characterCount;j++)
                {
                    var c=label.textInfo.characterInfo[j];
                    if(c.character=='\u25A1' || c.character=='\uFFFD') throw new Exception("Missing glyph");
                }
                previous=parsed;
            }
            Debug.Log("RUBY_LAYOUT " + styles[i] + " " + label.textInfo.characterCount + " " + label.textBounds.size);
        }
        var symbols = TMP_FontAsset.CreateFontAsset(Environment.GetEnvironmentVariable("BRAILLE_FONT"), 0,
            90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
        if (!symbols) throw new Exception("No symbol font");
        font.fallbackFontAssetTable ??= new System.Collections.Generic.List<TMP_FontAsset>();
        font.fallbackFontAssetTable.Add(symbols);
        var panel = new GameObject("Cells", typeof(RectTransform));
        panel.transform.SetParent(canvas.transform,false);
        var cells = panel.AddComponent<TextMeshProUGUI>();
        cells.font = font;
        cells.richText = false;
        cells.fontSize = 40;
        cells.alignment = TextAlignmentOptions.Center;
        cells.rectTransform.sizeDelta = new Vector2(940,100);
        cells.rectTransform.anchoredPosition = new Vector2(0,-260);
        const string example = "⠞⠒⠈⠪⠒⠎⠀⠼⠃⠉⠩";
        cells.SetText(example);
        Canvas.ForceUpdateCanvases();
        cells.ForceMeshUpdate(true, true);
        if (cells.textInfo.characterCount!=example.Length || cells.GetParsedText()!=example)
            throw new Exception("Braille output mismatch");
        for (int i=0;i<example.Length;i++)
        {
            var c=cells.textInfo.characterInfo[i];
            if (c.character!=example[i] || !c.fontAsset || !c.fontAsset.HasCharacter(c.character))
                throw new Exception("Missing braille glyph " + i);
        }
        Debug.Log("BRAILLE_LAYOUT " + cells.textInfo.characterCount);
        var camera = new GameObject("Preview camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0,-60,-100);
        canvas.worldCamera=camera;
        camera.orthographic=true;
        camera.orthographicSize=300;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(0.055f,0.11f,0.16f);
        var rt=new RenderTexture(960,600,24);
        camera.targetTexture=rt;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,960,600),0,0);
        image.Apply();
        File.WriteAllBytes(Environment.GetEnvironmentVariable("RUBY_SHOT"),image.EncodeToPNG());
        RenderTexture.active=null;
        camera.targetTexture=null;
        rt.Release();
        Debug.Log("RUBY_PROBE_OK");
    }
}
'''


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for k in ("out", "editor", "tar", "essentials", "font", "symbols"):
        ap.add_argument("--" + k, type=Path, required=True)
    a = ap.parse_args()
    out = a.out.resolve()
    out.mkdir(parents=True)
    project = out / "Project"
    for d in ["Assets/Editor", "Packages", "ProjectSettings"]:
        (project / d).mkdir(parents=True)
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    # Only the local Essentials archive bundled by Unity. Keep imported data in this temporary project.
    with tarfile.open(a.essentials) as tar:
        paths = {p.name for p in tar if p.isfile()}
        for name in sorted(paths):
            if not name.endswith("/pathname"):
                continue
            base = name[:-8]
            path = (project / tar.extractfile(name).read().decode("utf8").strip()).resolve()
            if not path.is_relative_to(project / "Assets"):
                raise ValueError(path.name)
            path.parent.mkdir(parents=True, exist_ok=True)
            for ext in ("", ".meta"):
                key = base + "asset" + ext
                if key in paths:
                    Path(str(path) + ext).write_bytes(tar.extractfile(key).read())
    (project / "Assets/Editor/RubyProbe.cs").write_text(CODE, encoding="utf8")
    shutil.copy(a.tar, project / "Packages")
    deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
    deps.pop("com.unity.testtools.codecoverage", None)
    deps.update({
        "com.unity.modules.imageconversion": "1.0.0",
        "com.ayutaz.umecari": "file:" + a.tar.name,
        "jp.netsis.rubytext.abstractions": "https://github.com/jp-netsis/RubyTextAbstractions.git?path=/RubyTextAbstractions/PackageData#v0.3.0",
        "jp.netsis.rubytmp": "https://github.com/jp-netsis/RubyTextMeshPro.git?path=/Assets/RubyTextMeshPro#v2.2.0",
        "jp.amagamina.text-mesh-pro-ruby": "https://github.com/ina-amagami/TextMeshProRuby.git#36fa18c693df4dc383fe185a22b6247f8ad99cff"})
    (project / "Packages/manifest.json").write_text(json.dumps(dict(dependencies=deps)))
    env = dict(os.environ, RUBY_FONT=str(a.font.resolve()), BRAILLE_FONT=str(a.symbols.resolve()), RUBY_SHOT=str(out / "render.png"), UMECARI_OFFLINE="1")
    log = out / "render.log"
    subprocess.run([a.editor.resolve(), "-batchmode", "-quit", "-projectPath", project, "-executeMethod",
                    "RubyProbe.Run", "-logFile", log], env=env, check=True, timeout=900)
    data = log.read_text(encoding="utf8", errors="replace")
    lock = json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"]
    for key, digest in (("jp.netsis.rubytext.abstractions","63f52d9f5a926b2fa3ffb05b19a2eebb5b23a04d"),
                        ("jp.netsis.rubytmp","a7fbfa3f4b16d57d3342840740298b34d2d62376"),
                        ("jp.amagamina.text-mesh-pro-ruby","36fa18c693df4dc383fe185a22b6247f8ad99cff")):
        if lock[key]["hash"] != digest:
            raise ValueError(key)
    if "RUBY_PROBE_OK" not in data or not (out / "render.png").is_file() or "error CS" in data:
        raise RuntimeError("No valid layout")
    print("Ruby component probe passed")


if __name__ == "__main__":
    main()
