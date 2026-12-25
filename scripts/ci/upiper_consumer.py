"""Optional Windows PlayMode speech probe in a fresh consumer. Python 3.12+."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import zipfile

ROOT = Path(__file__).resolve().parents[2]
UPIPER = "3ede309eeef412d2f4ffcbf00daf24d891611671"
G2P = "0213e70db84321e582d7b1406ec86f4bc68fa252"


def git(repo, *args):
    return subprocess.check_output(["git", "-C", repo, *args])


def archive(repo, sha, path, target):
    # Read the pinned trees even if the user's checkout has local edits.
    data = git(repo, "archive", sha + ":" + path)
    with tarfile.open(fileobj=io.BytesIO(data)) as tree:
        tree.extractall(target, filter="data")


def verify(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError("Unexpected digest for " + path.name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ("out", "upiper", "g2p", "editor", "tar", "model"):
        parser.add_argument("--" + option, type=Path, required=True)
    parser.add_argument("--sha256", required=True)
    a = parser.parse_args()
    verify(a.tar, a.sha256)
    verify(a.model, "43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3")
    out = a.out.resolve()
    out.mkdir(parents=True)
    p = out / "Project"
    for sub in ("Assets/Editor", "Packages", "ProjectSettings"):
        (p / sub).mkdir(parents=True)
    (p / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.19f1\n")
    deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
    deps.pop("com.unity.testtools.codecoverage", None)
    upstream = json.loads(git(a.upiper, "show", UPIPER + ":Packages/manifest.json"))["dependencies"]
    for name, url in upstream.items():
        if name.startswith("com.dotnetg2p."):
            folder = url.split("path=")[1].split("#")[0]
            archive(a.g2p, G2P, folder, p / "Packages" / name)
    for name in ("com.unity.ugui", "com.unity.ai.inference", "com.unity.nuget.newtonsoft-json"):
        deps[name] = upstream[name]
    deps["com.unity.modules.audio"] = "1.0.0"
    archive(a.upiper, UPIPER, "Assets/uPiper", p / "Packages/com.ayutaz.upiper")
    shutil.copy(a.tar, p / "Packages")
    deps["com.ayutaz.umecari"] = "file:" + a.tar.name
    (p / "Packages/manifest.json").write_text(json.dumps(dict(dependencies=deps)))
    with tarfile.open(a.tar) as package:
        sample = package.extractfile("package/Samples~/uPiperIntegration/MecariUPiperPhonemizer.cs.txt")
        (p / "Assets/MecariUPiperPhonemizer.cs").write_bytes(sample.read())
    shutil.copy(Path(__file__).with_name("VoiceProbe.cs.txt"), p / "Assets/Editor/VoiceProbe.cs")
    log = out / "voice.log"
    env = dict(os.environ, UMECARI_OFFLINE="1", VOICE_PROBE=str(a.model.resolve()))
    env.pop("UMECARI_NATIVE_LIB", None)
    # Let the initial package import and domain reload finish before installing
    # the default voice dictionaries and entering PlayMode on the next launch.
    subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-projectPath", p,
                    "-quit", "-logFile", out / "import.log"], env=env, check=True, timeout=900)
    assets = p / "Assets/StreamingAssets"
    archive(a.upiper, UPIPER, "Assets/StreamingAssets", assets)
    dictionary = assets / "uPiper/OpenJTalk"
    with zipfile.ZipFile(dictionary / "naist_jdic.zip") as data:
        if any(Path(name).name != name for name in data.namelist()):
            raise ValueError("Unexpected dictionary layout")
        data.extractall(dictionary / "naist_jdic/open_jtalk_dic_utf_8-1.11")
    subprocess.run([a.editor.resolve(), "-batchmode", "-nographics", "-projectPath", p,
                    "-executeMethod", "VoiceProbe.Run", "-logFile", log], env=env, check=True, timeout=900)
    text = log.read_text(encoding="utf8", errors="replace")
    locks = json.loads((p / "Packages/packages-lock.json").read_text())["dependencies"]
    if locks["com.ayutaz.umecari"]["version"] != deps["com.ayutaz.umecari"]:
        raise RuntimeError("Unexpected package source")
    if ("VOICE_PROBE_OK" not in text or "error CS" in text or "Unknown phoneme:" in text or
            text.count("VOICE_ENCODE ") != 8 or "VOICE_DEFAULT_OK " not in text or "VOICE_MECARI_OK " not in text):
        raise RuntimeError("Check voice.log for compile, encoding or synthesis errors")
    print("PlayMode speech checks passed")


if __name__ == "__main__":
    main()
