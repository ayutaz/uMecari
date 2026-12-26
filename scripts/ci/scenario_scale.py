"""Probe ScenarioWindow in a fresh Windows Editor before and after Localization removal."""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

PROBE = r'''
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UMecari;
using UMecari.Editor;

// Test harness only. Drive the same asynchronous window workflow without file dialogs.
public static class ScaleProbe
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Type Window = typeof(ScenarioWindow);
    static object Get(object o, string name) => o.GetType().GetField(name, Fields).GetValue(o);
    static void Set(object o, string name, object value) => o.GetType().GetField(name, Fields).SetValue(o,value);
    static string Out(string file) => Path.Combine(Environment.GetEnvironmentVariable("SCALE_OUT"),file);
    static void Check(bool ok) { if (!ok) throw new InvalidDataException("Scenario acceptance failed"); }
    [StructLayout(LayoutKind.Sequential)]
    struct Counters
    {
        public uint size, faults;
        public UIntPtr peak, current, paged, pagedNow, nonPaged, nonPagedNow, pageFile, pageFilePeak;
    }
    [DllImport("psapi.dll")]
    static extern bool GetProcessMemoryInfo(IntPtr handle, out Counters data, uint size);
    static long Peak()
    {
        using var p = Process.GetCurrentProcess();
        Check(GetProcessMemoryInfo(p.Handle, out var data, (uint)Marshal.SizeOf<Counters>()));
        long bytes = checked((long)data.peak.ToUInt64());
        Check(bytes>0);
        return bytes;
    }
    static double previous, gap;
    static int updates;
    static void Tick()
    {
        double t = EditorApplication.timeSinceStartup;
        gap = Math.Max(gap, t - previous);
        previous = t;
        updates++;
    }
    static async Task<string> Generate(int size, string mode, string resume = null)
    {
        var w = ScriptableObject.CreateInstance<ScenarioWindow>();
        try
        {
            if (resume != null)
                Window.GetMethod("OpenReview",Fields).Invoke(w,new object[]{resume});
            Set(w,"source",Out(size+".csv"));
            if (resume != null) Window.GetMethod("Bind",Fields).Invoke(w,new object[]{true});
            else Window.GetMethod("Import",Fields).Invoke(w,null);
            var review=Get(w,"review");
            var lines=(IList)Get(review,"lines");
            Check(lines.Count==size);
            string original=(string)Get(lines[0],"text");
            int before=lines.Cast<object>().Count(x=>!string.IsNullOrEmpty((string)Get(x,"fingerprint")));
            previous=EditorApplication.timeSinceStartup;
            updates=0;
            gap=0;
            EditorApplication.update+=Tick;
            var watch=Stopwatch.StartNew();
            Window.GetMethod("Generate",Fields).Invoke(w,new object[]{false});
            while (Get(w,"operation") is CancellationTokenSource c)
            {
                if (mode=="cancel" && !string.IsNullOrEmpty((string)Get(lines[63],"fingerprint")))
                    c.Cancel();
                await Task.Yield();
            }
            watch.Stop();
            Tick();
            EditorApplication.update-=Tick;
            int done=lines.Cast<object>().Count(x=>!string.IsNullOrEmpty((string)Get(x,"fingerprint")));
            int warnings=lines.Cast<object>().Count(x=>!string.IsNullOrEmpty((string)Get(x,"warning")));
            File.AppendAllText(Out("measures.jsonl"),JsonUtility.ToJson(new Metrics {
                size=size, mode=mode, before=before, done=done, warnings=warnings, updates=updates,
                ms=watch.ElapsedMilliseconds, maxUpdateGapMs=gap*1000, peakBytes=Peak() })+"\n");
            Check(warnings==0 && updates>1 && (mode=="cancel"?done>=64 && done<size:done==size));
            Check((string)Get(lines[0],"text")==original && ((IList)Get(lines[0],"ruby")).Count>0);
            if (mode=="resume") Check(before>=64 && before<size);
            if (mode != "cancel")
            {
                string output = (string)Window.GetMethod("BuildOutput",Fields).Invoke(w,new object[]{false});
                Check(output.Count(c=>c=='\n')==size);
                if (size == 1000 && mode == "full")
                {
                    // One stale line in the first scan, then 64 in the next.
                    // Saving by completed batch size alone can skip checkpoint 64.
                    Set(lines[0], "fingerprint", "");
                    for (int k = 128; k < 192; k++) Set(lines[k], "fingerprint", "");
                    string directory = Out("sparse");
                    Directory.CreateDirectory(directory);
                    Window.GetMethod("GenerateRows",Fields).Invoke(w,new object[]{false, directory});
                    while (Get(w,"operation") != null) await Task.Yield();
                    var saved = Directory.GetFiles(directory, "review-*-00000064.json");
                    if (saved.Length != 1)
                        throw new InvalidDataException("Sparse review missed checkpoint 64");
                    var partial = JsonUtility.FromJson(File.ReadAllText(saved[0]), review.GetType());
                    var partialLines = (IList)Get(partial,"lines");
                    Check(partialLines.Count == size && partialLines.Cast<object>().Count(
                        row => string.IsNullOrEmpty((string)Get(row,"fingerprint"))) == 1);
                    Check((string)Window.GetMethod("BuildOutput",Fields).Invoke(w,new object[]{false}) == output);
                    UnityEngine.Debug.Log("SPARSE_CHECKPOINT_OK");
                }
                return output;
            }
            return JsonUtility.ToJson(review);
        }
        finally { EditorApplication.update-=Tick; UnityEngine.Object.DestroyImmediate(w); }
    }
    [Serializable] class Metrics
    {
        public int size,before,done,warnings,updates;
        public string mode;
        public long ms,peakBytes;
        public double maxUpdateGapMs;
    }
    static async Task ReviewChanges()
    {
        var w=ScriptableObject.CreateInstance<ScenarioWindow>();
        try
        {
            File.WriteAllText(Out("a.csv"),"id,locale,text\n0001,ja,一、本\n0002,ja,東京\n");
            File.WriteAllText(Out("b.csv"),"id,locale,text\n0001,ja,一、本\n0002,ja,大阪\n");
            Set(w,"source",Out("a.csv"));
            Window.GetMethod("Import",Fields).Invoke(w,null);
            var review=Get(w,"review");
            var rows=(IList)Get(review,"lines");
            var first=rows[0];
            async Task RunBatch()
            {
                Window.GetMethod("Generate",Fields).Invoke(w,new object[]{false});
                while(Get(w,"operation")!=null) await Task.Yield();
                Check(rows.Cast<object>().All(row=>!string.IsNullOrEmpty((string)Get(row,"fingerprint")) &&
                    string.IsNullOrEmpty((string)Get(row,"warning"))));
            }
            Set(review,"dictionary","一\tいち\n本\tほん");
            await RunBatch();
            var firstRuby=((IList)Get(first,"ruby"))[0];
            Set(firstRuby,"origin","manual");
            Set(firstRuby,"reading","はじめ");
            var untouched=Get(rows[1],"proposal");
            Set(review,"dictionary","一\tいち\n本\tもと");
            await RunBatch();
            Check(ReferenceEquals(untouched,Get(rows[1],"proposal")));
            Check((string)Window.GetMethod("Display",Fields).Invoke(w,new[]{first})=="一(はじめ)、本(もと)");
            // Change display settings without generating a new proposal.
            object proposal = Get(first,"proposal");
            string Display() => (string)Window.GetMethod("Display",Fields).Invoke(w,new[]{first});
            Set(w,"grade",1);
            Check(Display()=="一、本");
            Set(review,"alwaysRuby","一 本");
            Set(review,"neverRuby","本");
            Check(Display()=="一(はじめ)、本");
            Set(w,"grade",0);
            Set(review,"alwaysRuby","");
            Set(review,"neverRuby","");
            Check(Display()=="一(はじめ)、本(もと)" && ReferenceEquals(proposal,Get(first,"proposal")));
            var promoted=(string)Window.GetMethod("Promote",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{"# names\n一\tいち\t0","一","はじめ"});
            Check(promoted.StartsWith("# names\n一\tいち\t0\n",StringComparison.Ordinal));
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(w,"Promote reading");
            Set(review,"dictionary",promoted);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Check((string)Get(Get(w,"review"),"dictionary")=="一\tいち\n本\tもと");
            Undo.PerformRedo();
            Check((string)Get(Get(w,"review"),"dictionary")==promoted);
            Undo.ClearUndo(w);
            first=((IList)Get(Get(w,"review"),"lines"))[0];
            Set(first,"confirmed",true);
            Set(w,"source",Out("b.csv"));
            try { Window.GetMethod("Import",Fields).Invoke(w,null); throw new InvalidDataException(); }
            catch(TargetInvocationException e) when(e.InnerException is InvalidOperationException) {}
            Window.GetMethod("Bind",Fields).Invoke(w,new object[]{false});
            var independent=((IList)Get(Get(w,"review"),"lines"))[0];
            Check(!(bool)Get(independent,"confirmed") && ((IList)Get(independent,"ruby")).Count==0);
            UnityEngine.Debug.Log("SCENARIO_REVIEW_OK");
        }
        finally { UnityEngine.Object.DestroyImmediate(w); }
    }

    public static async void Run()
    {
        try
        {
            var type=Window.Assembly.GetType("UMecari.Editor.MecariEditorModels");
            type.GetField("s_manager",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,
                new MecariModelManager(Out("cache")) { OfflineMode=true });
            await ReviewChanges();
            var dictType=Window.Assembly.GetType("UMecari.Editor.ProjectDictionaryWindow");
            var dict=ScriptableObject.CreateInstance(dictType);
            try
            {
                Set(dict,"speech",true);
                object Merge(string tsv) => dictType.GetMethod("Merge",Fields).Invoke(dict,new object[]{tsv});
                Set(dict,"book",Merge("東京\tとーきょー\t0"));
                var selected=(MecariDictionary)dictType.GetMethod("SelectEntries",Fields).Invoke(dict,null);
                Check(selected.Match("東京")[0].Accent==0);
                MecariDictionary Entries() => (MecariDictionary)dictType.GetMethod("SelectEntries",Fields).Invoke(dict,null);
                Undo.IncrementCurrentGroup();
                Undo.RegisterCompleteObjectUndo(dict,"Add scoped pronunciation");
                Set(dict,"book",Merge("一\tはじめ\t\n京都\tきょーと\t0"));
                var tsv=Entries().ToTsv();
                Check(MecariDictionary.Parse(tsv).Match("一")[0].Accent==null &&
                    Entries().Match("東京都",wholeKanjiRun:true).Count==0 &&
                    Entries().Match("😀京都",wholeKanjiRun:true)[0].Accent==0);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(Entries().Match("一").Count==0 && Entries().Match("東京")[0].Accent==0);
                Undo.PerformRedo();
                Check(Entries().ToTsv()==tsv);
                Undo.ClearUndo(dict);
                try { Merge("東京\tとーきょー\t5"); throw new InvalidDataException("Accent range"); }
                catch (TargetInvocationException ex) when (ex.InnerException is FormatException) {}
            }
            finally { UnityEngine.Object.DestroyImmediate(dict); }
            string checkpoint=Out("partial.json");
            if (!File.Exists(checkpoint))
            {
                await Generate(100,"full");
                ScenarioTable.Save(checkpoint,await Generate(1000,"cancel"));
            }
            else
            {
                var resumed=await Generate(1000,"resume",checkpoint);
                Check(resumed==await Generate(1000,"full"));
                await Generate(10000,"full");
            }
            UnityEngine.Debug.Log("SCENARIO_SCALE_OK");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); EditorApplication.Exit(2); }
    }
}
'''


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("out", "editor", "tar", "models"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--sha256", required=True)
    a = parser.parse_args()
    if hashlib.sha256(a.tar.read_bytes()).hexdigest() != a.sha256:
        raise ValueError("Unverified tarball")
    out = a.out.resolve()
    out.mkdir(parents=True)
    with tarfile.open(a.tar) as tar:
        tar.extractall(out, filter="data")
    src = out / "package/Samples~"
    model = a.models / "mecari_readings.bin.xz"
    if hashlib.sha256(model.read_bytes()).hexdigest() != "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca":
        raise ValueError("Unverified model")
    cache = out / "cache/models-20261212"
    cache.mkdir(parents=True)
    shutil.copy(model, cache)
    project = out / "Project"
    for name in ("Assets/Editor", "Packages", "ProjectSettings"):
        (project / name).mkdir(parents=True)
    shutil.copytree(src / "Localization", project / "Assets/Localization")
    shutil.copy(a.tar, project / "Packages")
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    (project / "Assets/Editor/ScaleProbe.cs").write_text(PROBE, encoding="utf8")
    with (src / "Scenario/dialogue.csv").open(encoding="utf8", newline="") as f:
        lines = [r["text"] for r in csv.DictReader(f) if r["locale"] == "ja"]
    for n in (100, 1000, 10000):
        with (out / f"{n}.csv").open("w", encoding="utf8", newline="") as f:
            writer = csv.writer(f)
            writer.writerow(["id", "locale", "text"])
            writer.writerows((str(i), "ja", lines[i % len(lines)]) for i in range(n))
    deps = json.loads((Path(__file__).resolve().parents[2] / "Packages/manifest.json").read_text())["dependencies"]
    deps.pop("com.unity.testtools.codecoverage", None)
    deps["com.ayutaz.umecari"] = "file:" + a.tar.name
    env = dict(os.environ, UMECARI_OFFLINE="1", SCALE_OUT=str(out))
    env.pop("UMECARI_NATIVE_LIB", None)
    if os.name == "nt":
        env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])
        env.setdefault("PUBLIC", str(Path(env["SYSTEMDRIVE"] + "/Users/Public")))
    for phase in ("installed", "removed"):
        if phase == "installed":
            deps["com.unity.localization"] = "1.5.8"
        else:
            deps.pop("com.unity.localization")
        (project / "Packages/manifest.json").write_text(json.dumps(dict(dependencies=deps)))
        log = out / (phase + ".log")
        subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-projectPath", project,
                        "-executeMethod", "ScaleProbe.Run", "-logFile", log], check=True, timeout=1200, env=env)
        lock = json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"]
        text = log.read_text(encoding="utf8", errors="replace")
        if ("com.unity.localization" in lock) != (phase == "installed") or "SCENARIO_SCALE_OK" not in text or "SCENARIO_REVIEW_OK" not in text or "error CS" in text:
            raise RuntimeError(phase)
        if phase == "removed" and "SPARSE_CHECKPOINT_OK" not in text:
            raise RuntimeError("Sparse generation did not run")
        print(phase, "passed", flush=True)
    data = [json.loads(x) for x in (out / "measures.jsonl").read_text().splitlines()]
    if [x["mode"] for x in data] != ["full", "cancel", "resume", "full", "full"]:
        raise RuntimeError("Incomplete scale run")


if __name__ == "__main__":
    main()
