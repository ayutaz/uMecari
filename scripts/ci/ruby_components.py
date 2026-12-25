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
        // Exercise reuse after a different string, hard line breaks, wrapping and scale.
        cells.gameObject.SetActive(false);
        canvas.transform.localScale = Vector3.one * 1.2f;
        for (int pass=0;pass<2;pass++)
        {
            for(int i=0;i<styles.Length;i++)
            {
                var label=canvas.transform.GetChild(i).GetComponent<TMP_Text>();
                label.rectTransform.sizeDelta=new Vector2(pass==0?360:260,135);
                label.rectTransform.anchoredPosition=new Vector2(0,110-150*i);
                label.fontSize=28;
                label.enableAutoSizing=true;
                label.fontSizeMin=16;
                label.fontSizeMax=pass==0?28:32;
                label.lineSpacing=36;
                string source=pass==0?"国際宇宙ステーション\n東京":"東京から大阪へ東京から大阪へ";
                var marks=pass==0?new[]{new ScenarioRuby(0,4,"こくさいうちゅう"),new ScenarioRuby(11,13,"とうきょう")}:
                    new[]{new ScenarioRuby(0,2,"とうきょう"),new ScenarioRuby(4,6,"おおさか"),new ScenarioRuby(7,9,"とうきょう"),new ScenarioRuby(11,13,"おおさか")};
                string value=ScenarioRuby.Format(source,marks,styles[i]);
                string last=null;
                for(int trial=0;trial<2;trial++)
                {
                    if(i==0)label.SetText(value);
                    if(i==1)((RubyTextMeshProUGUI)label).SetUneditedText(value);
                    if(i==2)label.SetTextAndExpandRuby(value);
                    Canvas.ForceUpdateCanvases();
                    label.ForceMeshUpdate(true,true);
                    string parsed=label.GetParsedText();
                    var size=label.textBounds.size;
                    Debug.Log($"RUBY_STRESS {pass} {styles[i]} {label.textInfo.lineCount} {size} {label.fontSize} {parsed.Replace("\n","/")}");
                    string expected=i==0 ? value : pass==0 ? "国際宇宙こくさいうちゅうステーション\n東京とうきょう" :
                        "東京とうきょうから大阪おおさかへ東京とうきょうから大阪おおさかへ";
                    if((trial!=0 && last!=parsed) || parsed!=expected ||
                        label.textInfo.lineCount<2 || size.x<=0 || size.x>label.rectTransform.rect.width+1 ||
                        size.y>label.rectTransform.rect.height+1)
                        throw new Exception("Ruby layout out of bounds or missing text");
                    for(int j=0;j<label.textInfo.characterCount;j++)
                    {
                        var info=label.textInfo.characterInfo[j];
                        if(info.isVisible && (!info.fontAsset.HasCharacter(info.character) ||
                            info.character=='\u25A1' || info.character=='\uFFFD')) throw new Exception("Glyph " + j);
                    }
                    last=parsed;
                }
            }
            camera.Render();
            RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,960,600),0,0);
            image.Apply();
            File.WriteAllBytes(Path.ChangeExtension(Environment.GetEnvironmentVariable("RUBY_SHOT"),pass+".png"),image.EncodeToPNG());
        }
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
    if os.name == "nt":
        env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])
        env.setdefault("PUBLIC", str(Path(env["SYSTEMDRIVE"] + "/Users/Public")))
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
    images = [out / name for name in ("render.png", "render.0.png", "render.1.png")]
    if ("RUBY_PROBE_OK" not in data or data.count("RUBY_STRESS ") != 12 or "error CS" in data or
            not all(image.is_file() and image.stat().st_size > 0 for image in images)):
        raise RuntimeError("No valid layout")
    print("Ruby component probe passed")


if __name__ == "__main__":
    main()
