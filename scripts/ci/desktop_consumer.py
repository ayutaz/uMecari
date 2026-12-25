"""Install a pinned tarball into an isolated consumer and verify its actual Editor resolution."""
import argparse
import hashlib
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile

NAME = "com.ayutaz.umecari"
ROOT = Path(__file__).resolve().parents[2]

PROBE = r"""
using System;
using UnityEditor;
using UnityEngine;
using UMecari;

public static class ConsumerProbe
{
    public static void Run()
    {
        var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MecariAnalyzer).Assembly);
        if (info == null || info.name != "com.ayutaz.umecari" ||
            info.version != Environment.GetEnvironmentVariable("EXPECTED_PACKAGE") ||
            Application.unityVersion != Environment.GetEnvironmentVariable("EXPECTED_UNITY"))
            throw new InvalidOperationException("Wrong package or Editor");
        using (var engine = MecariAnalyzer.CreateFromFile(Environment.GetEnvironmentVariable("READINGS_FILE")))
        {
            if (!engine.Backend.IsRealInference || engine.Analyze("東京").Pronunciation != "とうきょう")
                throw new InvalidOperationException("Readings smoke failed");
        }
        foreach (string menu in Environment.GetEnvironmentVariable("UMECARI_MENUS").Split('|'))
            if (!EditorApplication.ExecuteMenuItem("Tools/uMecari/" + menu))
                throw new InvalidOperationException("Missing menu " + menu);
        System.IO.File.WriteAllText("resolved.txt", info.resolvedPath);
        Debug.Log("UMECARI_CONSUMER_OK");
    }
}
"""


def checked(path, digest):
    if hashlib.sha256(path.read_bytes()).hexdigest() != digest.lower():
        raise ValueError("Unexpected SHA-256 for " + path.name)


def installed_matches(member, expected, installed):
    if expected == installed:
        return True
    # UPM adds a cache fingerprint to the root manifest. Do not discard an
    # existing field, other metadata, dependency changes or source edits.
    if member != "package/package.json":
        return False
    source, cached = json.loads(expected), json.loads(installed)
    if not isinstance(source, dict) or not isinstance(cached, dict):
        return False
    fingerprint = cached.get("_fingerprint")
    if "_fingerprint" in source or not isinstance(fingerprint, str) or not re.fullmatch("[0-9a-f]{32}", fingerprint):
        return False
    del cached["_fingerprint"]
    return source == cached


def self_test():
    name = "package/package.json"
    source = b'{"version":"0.1.0","dependencies":{}}'
    cached = dict(json.loads(source), _fingerprint="ab" * 16)
    encoded = json.dumps(cached).encode()
    if not installed_matches(name, source, encoded):
        raise ValueError("Expected UPM metadata was rejected")
    for changes in ({"version": "0.0.1"}, {"dependencies": {"other": "1.0.0"}},
                    {"other": True}, {"_fingerprint": None}, {"_fingerprint": "invalid"}):
        if installed_matches(name, source, json.dumps(dict(cached, **changes)).encode()):
            raise ValueError("Unexpected manifest modification passed")
    if installed_matches("package/Runtime/a.cs", source, encoded):
        raise ValueError("Source modification passed")
    print("Installed file controls passed")


def run(args):
    model = args.models / "mecari_readings.bin.xz"
    checked(model, "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca")
    checked(args.tar, args.sha256)
    stages = []
    if args.preview:
        checked(args.preview, "d0c4f615c65d981fc64c8d790effe116f60824988898a75d5708cbf3ba8e8bee")
        stages.append(("preview", args.preview))
    stages.append(("candidate", args.tar))
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=False)
    project = out / "Project"
    for path in ("Assets/Editor", "Packages", "ProjectSettings"):
        (project / path).mkdir(parents=True)
    (project / "Assets/Editor/ConsumerProbe.cs").write_text(PROBE, encoding="utf8")
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: " + args.unity + "\n")
    manifest = json.loads((ROOT / "Packages/manifest.json").read_text())
    manifest["dependencies"].pop("com.unity.testtools.codecoverage", None)
    env = dict(os.environ, UMECARI_OFFLINE="1", EXPECTED_UNITY=args.unity, READINGS_FILE=str(model.resolve()))
    for key in ("UMECARI_NATIVE_LIB", "UMECARI_TEST_MODEL_DIR", "UMECARI_REQUIRE_NATIVE"):
        env.pop(key, None)
    if os.name == "nt":
        env.setdefault("ALLUSERSPROFILE", env["PROGRAMDATA"])
        env.setdefault("PUBLIC", str(Path(env["SYSTEMDRIVE"] + "/Users/Public")))

    def unity(label, *options):
        log = out / (label + ".log")
        if label in ("preview", "candidate"):
            (project / "resolved.txt").unlink(missing_ok=True)
        subprocess.run([args.editor.resolve(), "-batchmode", "-nographics", "-projectPath", project,
                        "-logFile", log, *options], env=env, check=True, timeout=1200)
        data = log.read_text(encoding="utf8", errors="replace")
        if "error CS" in data or "Exception:" in data:
            raise RuntimeError("See " + log.name)
        return data

    for stage, asset in stages:
        shutil.copy(asset, project / "Packages")
        spec = "file:" + asset.name
        manifest["dependencies"][NAME] = spec
        (project / "Packages/manifest.json").write_text(json.dumps(manifest))
        env["UMECARI_MENUS"] = "Model Manager|Analyzer|Native Status"
        if stage == "candidate":
            env["UMECARI_MENUS"] += "|Scenario|Dictionary"
        with tarfile.open(asset) as tar:
            package = json.load(tar.extractfile("package/package.json"))
            if package["name"] != NAME:
                raise ValueError("Unexpected package name")
            env["EXPECTED_PACKAGE"] = package["version"]
            if "UMECARI_CONSUMER_OK" not in unity(stage, "-quit", "-executeMethod", "ConsumerProbe.Run"):
                raise RuntimeError(stage)
            resolved = Path((project / "resolved.txt").read_text(encoding="utf-8-sig")).resolve()
            if not resolved.is_relative_to((project / "Library/PackageCache").resolve()):
                raise RuntimeError("Not a fresh package cache")
            lock = project / "Packages/packages-lock.json"
            shutil.copy(lock, out / (stage + ".lock.json"))
            entry = json.loads(lock.read_text())["dependencies"][NAME]
            if entry["source"] != "local-tarball" or entry["version"] != spec:
                raise RuntimeError("Unexpected dependency resolution")
            for member in tar:
                if member.isfile() and member.name.startswith("package/"):
                    file = (resolved / member.name[8:]).resolve()
                    if not file.is_relative_to(resolved) or not installed_matches(
                            member.name, tar.extractfile(member).read(), file.read_bytes()):
                        raise RuntimeError("Installed package differs at " + member.name)
        print(stage, package["version"], "verified", flush=True)

    for mode, suite in (("EditMode", "editor"), ("PlayMode", "play")):
        report = out / (mode + ".xml")
        start = out / (mode + ".start")
        start.touch(exist_ok=False)
        unity(mode, "-runTests", "-testPlatform", mode, "-testResults", report,
              "-umecariTestModelDir", args.models.resolve())
        subprocess.run([sys.executable, "-I", Path(__file__).with_name("check_results.py"),
                        "--suite", suite, "--started", start, "--report", report, "--exit-code", "0"], check=True)


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        self_test()
        sys.exit(0)
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("out", "editor", "models", "tar"):
        parser.add_argument("--" + key, type=Path, required=True)
    parser.add_argument("--preview", type=Path)
    parser.add_argument("--sha256", required=True)
    parser.add_argument("--unity", required=True)
    run(parser.parse_args())
