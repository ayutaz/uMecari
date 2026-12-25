"""Install a preview in clean Windows projects without the test framework. No global settings."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
NAME = "com.ayutaz.umecari"


def verify(path, digest):
    if hashlib.sha256(path.read_bytes()).hexdigest() != digest.lower():
        raise RuntimeError(f"hash mismatch {path.name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ("editor", "out", "tar", "model"):
        parser.add_argument("--" + arg, required=True, type=Path)
    for arg in ("version", "unity", "commit", "tar-sha", "dll-sha", "model-sha"):
        parser.add_argument("--" + arg, required=True)
    a = parser.parse_args()
    verify(a.tar, a.tar_sha)
    verify(a.model, a.model_sha)
    env = dict(os.environ, UMECARI_OFFLINE="1")
    for key in ("UMECARI_NATIVE_LIB", "UMECARI_TEST_MODEL_DIR", "UMECARI_REQUIRE_NATIVE"):
        env.pop(key, None)
    out = a.out.resolve()
    out.mkdir(parents=True)
    for mode in ("local-tarball", "git"):
        folder = out / mode
        project = folder / "Project"
        packages = project / "Packages"
        packages.mkdir(parents=True)
        (project / "ProjectSettings").mkdir()
        (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: " + a.unity + "\n")
        shutil.copytree(ROOT / "Assets", project / "Assets")
        deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
        deps.pop("com.unity.test-framework", None)
        deps.pop("com.unity.testtools.codecoverage", None)
        if mode == "git":
            deps[NAME] = f"https://github.com/ayutaz/uMecari.git#upm/v{a.version}"
        else:
            shutil.copy(a.tar, packages)
            deps[NAME] = "file:" + a.tar.name
        (packages / "manifest.json").write_text(json.dumps(dict(dependencies=deps)))
        game = folder / "Game/uMecariDemo.exe"
        game.parent.mkdir()
        subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-quit", "-projectPath", project,
                        "-buildTarget", "Win64", "-executeMethod", "UMecari.Editor.CI.BuildScript.Build",
                        "-umecariBackend", "Mono2x", "-customBuildPath", game, "-logFile", folder / "build.log"],
                       env=env, check=True, timeout=1200)
        lock = json.loads((packages / "packages-lock.json").read_text())["dependencies"][NAME]
        if lock["source"] != mode or (mode == "git" and lock["hash"] != a.commit):
            raise RuntimeError("unexpected lock")
        dll, = game.parent.rglob("mecari_capi.dll")
        verify(dll, a.dll_sha)
        report = folder / "smoke.json"
        subprocess.run([game, "-batchmode", "-nographics", "-logFile", folder / "player.log", "-umecariSmoke",
                        "-umecariModel", a.model.resolve(), "-umecariOut", report], env=env, check=True, timeout=150)
        subprocess.run([sys.executable, "-I", "-X", "utf8", ROOT / "scripts/ci/player_run.py", "check-smoke",
                        report, "--model", "prons_pitch", "--os", "windows-x64", "--backend", "mono",
                        "--unity", a.unity], check=True)
        print(mode, "verified", flush=True)


if __name__ == "__main__":
    main()
