"""Create a clean GameCI project and verify the actual UPM cache against the staged tgz."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import shutil
import sys
import tarfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
from desktop_consumer import NAME, ROOT, checked, installed_matches

PLUGIN = "Runtime/Plugins/Linux/x86_64/libmecari_capi.so"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def prepare(project, archive, sha, unity):
    checked(archive, sha)
    if not re.fullmatch(r"6000\.\d+\.\d+f\d+", unity):
        raise ValueError("Unexpected Unity patch")
    with tarfile.open(archive) as package:
        manifest = json.load(package.extractfile("package/package.json"))
        expected = f"{NAME}-{manifest['version']}.tgz"
        if manifest["name"] != NAME or archive.name != expected:
            raise ValueError("Wrong package or version")
        if not package.getmember("package/" + PLUGIN).size:
            raise ValueError("Empty native library")
    project.mkdir()
    for folder in ("Assets", "Packages", "ProjectSettings"):
        (project / folder).mkdir()
    deps = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
    # Keep the test-only coverage package for the GameCI runner.
    deps[NAME] = "file:" + archive.name
    shutil.copyfile(archive, project / "Packages" / archive.name)
    (project / "Packages/manifest.json").write_text(json.dumps({"dependencies": deps, "testables": [NAME]}))
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: " + unity + "\n")


def verify(project, archive, sha):
    checked(archive, sha)
    checked(project / "Packages" / archive.name, sha)
    entry = json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"][NAME]
    if (entry["source"], entry["version"], entry["depth"]) != ("local-tarball", "file:" + archive.name, 0):
        raise ValueError("Wrong UPM dependency resolution")
    root = (project / "Library/PackageCache").resolve()
    cache, = root.glob(NAME + "@*")
    if cache.resolve().parent != root or (project / "Packages" / NAME).exists():
        raise ValueError("Unexpected package override")
    seen = set()
    with tarfile.open(archive) as package:
        for member in package:
            if member.isdir():
                continue
            parts = PurePosixPath(member.name).parts
            if (not member.isfile() or not parts or parts[0] != "package" or ".." in parts
                    or "\\" in member.name or parts in seen):
                raise ValueError("Invalid or duplicate package entry")
            seen.add(parts)
            file = cache.joinpath(*parts[1:]).resolve()
            if not file.is_relative_to(cache) or not installed_matches(
                    member.name, package.extractfile(member).read(), file.read_bytes()):
                raise ValueError("Installed package differs at " + member.name)
    print("Checked", len(seen), "package files, SHA-256", sha)


if __name__ == "__main__":
    action, archive_path, checksum, patch = sys.argv[1:]
    project_dir = Path("install-test")
    if action == "prepare":
        prepare(project_dir, Path(archive_path), checksum, patch)
    elif action == "verify":
        verify(project_dir, Path(archive_path), checksum)
    else:
        raise SystemExit("Expected prepare or verify")
