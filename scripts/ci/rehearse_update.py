"""Local-only Windows rehearsal of an upgrade, old sample preservation and rollback."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[2]
NAME = "com.ayutaz.umecari"
OLD = "0.1.0-preview.2"
LOCAL = "0.1.0-preview.3.local.3"

PROBE = r'''
using System;
using System.IO;
using System.Linq;
using UMecari;
using UnityEditor.PackageManager.UI;
using UnityEngine;
public static class UpgradeProbe
{
    public static void Run()
    {
        string version = Environment.GetEnvironmentVariable("CHECK_VERSION");
        string stage = Environment.GetEnvironmentVariable("CHECK_STAGE");
        var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MecariAnalyzer).Assembly);
        if (info.version != version || info.name != "com.ayutaz.umecari")
            throw new Exception("Wrong package resolution");
        using var analyzer = MecariAnalyzer.CreateFromFile(Environment.GetEnvironmentVariable("CHECK_MODEL"));
        if (!analyzer.Backend.IsRealInference || analyzer.Analyze("今日はいい天気ですね。").Pronunciation != "きょーわいーてんきですね")
            throw new Exception("Runtime mismatch");
        if (stage == "old" || stage == "samples")
        {
            var samples = Sample.FindByPackage(info.name, info.version).ToList();
            if (samples.Count != (stage == "old" ? 6 : 9)) throw new Exception("Sample inventory");
            foreach (var s in samples)
            {
                if (stage == "old" && s.displayName != "Furigana Demo") continue;
                if (!s.Import(Sample.ImportOptions.None)) throw new Exception("Import failed " + s.displayName);
            }
        }
        Debug.Log("UPGRADE_OK " + stage + " " + version);
    }
}
'''


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for k in ("editor", "out", "assets", "model"):
        parser.add_argument("--" + k, type=Path, required=True)
    parser.add_argument("--tar", type=Path, help="test an exact archive from this checkout")
    parser.add_argument("--sha256")
    a = parser.parse_args()
    if (a.tar is None) != (a.sha256 is None):
        parser.error("--tar and --sha256 must be provided together")
    if a.tar and sha(a.tar) != a.sha256:
        raise ValueError("Candidate digest mismatch")
    out = a.out.resolve()
    out.mkdir(parents=True)
    old = a.assets / f"{NAME}-{OLD}.tgz"
    if sha(old) != "d0c4f615c65d981fc64c8d790effe116f60824988898a75d5708cbf3ba8e8bee":
        raise ValueError("Wrong preview")
    if sha(a.model) != "43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3":
        raise ValueError("Wrong preview model")
    with tarfile.open(old) as archive:
        archive.extractall(out / "preview", filter="data")
    package = out / "package"
    shutil.copytree(ROOT / "Packages" / NAME, package, ignore=shutil.ignore_patterns("Plugins", "Plugins.meta"))
    for p in (out / "preview/package").rglob("*.meta"):
        if "Plugins" in p.parts or p.name == "Plugins.meta":
            continue
        if p.read_bytes().split(b"guid: ")[1][:32] != (package / p.relative_to(out / "preview/package")).read_bytes().split(b"guid: ")[1][:32]:
            raise ValueError(p.name)
    shutil.copytree(out / "preview/package/Runtime/Plugins", package / "Runtime/Plugins")
    shutil.copy(out / "preview/package/Runtime/Plugins.meta", package / "Runtime")
    meta = package / "package.json"
    data = json.loads(meta.read_text())
    if a.tar:
        new = a.tar.resolve()
        with tarfile.open(new) as archive:
            manifest = json.load(archive.extractfile("package/package.json"))
        version = manifest["version"]
        if version == OLD or new.name != f"{NAME}-{version}.tgz":
            raise ValueError("Expected a separately versioned candidate")
        data["version"] = version
        if data != manifest:
            raise ValueError("Manifest drift")
    else:
        version = LOCAL
        data["version"] = version
        meta.write_text(json.dumps(data, indent=2) + "\n")
        subprocess.run([shutil.which("npm.cmd"), "pack", "--offline", "--ignore-scripts", "--silent",
                        "--pack-destination", out], cwd=package, check=True)
        new = out / f"{NAME}-{version}.tgz"
    candidate_version = version
    with tarfile.open(new) as archive:
        expected = {p.relative_to(out).as_posix() for p in package.rglob("*") if p.is_file()}
        names = [entry.name for entry in archive if entry.isfile()]
        if sorted(names) != sorted(expected) or any(not (x.isdir() or x.isfile()) for x in archive):
            raise ValueError("Candidate file inventory differs from the checkout")
        archive.extractall(out / "extract", filter="data")
    for p in package.rglob("*"):
        if p.is_file() and p != meta and sha(p) != sha(out / "extract" / p.relative_to(out)):
            raise RuntimeError("pack drift " + p.name)
    if a.tar and sha(new) != a.sha256:
        raise ValueError("Candidate changed during verification")
    digests = {old: sha(old), new: sha(new)}
    print("local", digests[new], flush=True)
    env = dict(os.environ, UMECARI_OFFLINE="1", CHECK_MODEL=str(a.model.resolve()))
    env.pop("UMECARI_NATIVE_LIB", None)
    old_hashes = {}
    for stage, tgz in (("old", old), ("upgrade", new), ("rollback", old), ("samples", new), ("reopen", new)):
        project = out / ("Consumer" if stage in ("old", "upgrade", "rollback") else "Fresh")
        pkg = project / "Packages"
        if not project.exists():
            for folder in ("Assets/Editor", "ProjectSettings", "Packages"):
                (project / folder).mkdir(parents=True)
            (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
            (project / "Assets/Editor/UpgradeProbe.cs").write_text(PROBE, encoding="utf8")
        if not (pkg / tgz.name).exists():
            shutil.copy(tgz, pkg)
        if sha(pkg / tgz.name) != digests[tgz]:
            raise RuntimeError("Installed archive digest mismatch")
        deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
        deps.pop("com.unity.test-framework", None)
        deps.pop("com.unity.testtools.codecoverage", None)
        deps[NAME] = "file:" + tgz.name
        (pkg / "manifest.json").write_text(json.dumps(dict(dependencies=deps)))
        log = out / (stage + ".log")
        version = OLD if tgz == old else candidate_version
        subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-quit", "-projectPath", project,
                        "-executeMethod", "UpgradeProbe.Run", "-logFile", log],
                       env=dict(env, CHECK_STAGE=stage, CHECK_VERSION=version), timeout=900, check=True)
        content = log.read_text(encoding="utf8", errors="replace")
        if "UPGRADE_OK " + stage + " " + version not in content or "error CS" in content:
            raise RuntimeError(stage)
        lock = out / (stage + ".json")
        shutil.copy(pkg / "packages-lock.json", lock)
        if json.loads(lock.read_text())["dependencies"][NAME]["version"] != deps[NAME]:
            raise RuntimeError("Incorrect lock")
        dll, = (project / "Library/PackageCache").glob(NAME + "@*/Runtime/Plugins/Windows/x86_64/mecari_capi.dll")
        if sha(dll) != "9e0acc9e654dbcb9fd21edaa459ba975938608b013d698e6e88271fe56018e90":
            raise RuntimeError("Unexpected native binary")
        if stage == "old":
            old_hashes = {p: sha(p) for p in (project / "Assets/Samples").rglob("*.cs")}
            if not old_hashes:
                raise RuntimeError("Old sample was not imported")
        if any(sha(p) != h for p, h in old_hashes.items()):
            raise RuntimeError("Old sample changed")
        print(stage, version, "pass", flush=True)


if __name__ == "__main__":
    main()
