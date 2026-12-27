"""Run reviewed, model-free desktop Players without publishing a copy as a CI artifact."""
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import sys
import tempfile
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
import player_run as player

ROOT = Path(__file__).resolve().parents[2]
NAME = re.compile(r"umecari-player-(linux-x86_64|macos-arm64)-(mono|il2cpp)-(6000\.\d{1,2}\.\d{1,3}f\d{1,3})\.zip")
MAC = "macos-arm64"


def runner(label):
    if label == MAC:
        return "macos-15"
    if label == "linux-x86_64":
        return "ubuntu-24.04"
    raise ValueError("Unknown desktop runner")


def plan(names, assets):
    chosen = assets.split(",") if assets else [x for x in names if x.startswith("umecari-player-")]
    if not chosen or len(set(chosen)) != len(chosen) or names.count("SHA256SUMS") != 1:
        raise ValueError("Need unique players and one manifest")
    matrix = []
    for name in chosen:
        m = NAME.fullmatch(name)
        if not m or names.count(name) != 1:
            raise ValueError("Missing or invalid Player")
        matrix.append(dict(asset=name, runner=runner(m[1]), os=m[1], backend=m[2], unity=m[3]))
    return matrix


def checked_archive(root, name, digest):
    manifest = root / "SHA256SUMS"
    if player.sha256(manifest) != digest:
        raise ValueError("Manifest differs from dispatch input")
    hashes = {}
    for row in manifest.read_text(encoding="utf8").splitlines():
        m = re.fullmatch(r"([a-f0-9]{64})  (\S+)", row)
        if not m or not NAME.fullmatch(m[2]) or m[2] in hashes:
            raise ValueError("Invalid or duplicate checksum")
        hashes[m[2]] = m[1]
    if name not in hashes or hashes[name] != player.sha256(root / name):
        raise ValueError("Missing or different Player")
    return root / name


def catalog():
    data = (ROOT / "Packages/com.ayutaz.umecari/Runtime/Core/Models/MecariModelCatalog.cs").read_text(encoding="utf8")
    specs = re.findall(r'Make\(MecariModel\.\w+, "(\w+)", "mecari_\1\.bin\.xz", (\d+),\s*"([a-f0-9]{64})"', data)
    result = {name: (int(size), sha) for name, size, sha in specs}
    if len(specs) != len(result) or set(result) != set(player.EXPECTED) or 'Release = "models-20261212"' not in data:
        raise ValueError("Review the model set before changing the desktop suite")
    return result


def files(root, label):
    mac = label == MAC
    for path in root.rglob("*"):
        if path.is_symlink() or player.MODEL_RE.search(path.name) or path.suffix.lower() in {
                ".pdb", ".key", ".pem", ".log", ".ulf", ".alf", ".pfx"}:
            raise ValueError("Unexpected file in Player")
    exe, = (x for x in root.glob("*.app/Contents/MacOS/*" if mac else "*.x86_64") if x.is_file())
    lib, = root.rglob("libmecari_capi.dylib" if mac else "libmecari_capi.so")
    if not lib.is_file() or not exe.stat().st_size or not lib.stat().st_size:
        raise ValueError("Empty Player or native plugin")
    return exe, lib


def stage(root, archive):
    """Package only the runtime tree from a disposable build, including executable modes."""
    match = NAME.fullmatch(archive.name)
    if not match or archive.resolve().is_relative_to(root.resolve()):
        raise ValueError("Use a separate staging directory and the documented filename")
    paths = []
    for path in sorted(root.rglob("*")):
        relative = path.relative_to(root)
        if path.is_symlink():
            raise ValueError("Linked content must be inspected separately")
        if relative.parts[0].endswith(("_BackUpThisFolder_ButDontShipItWithYourGame", "_BurstDebugInformation_DoNotShip")):
            continue
        if path.is_file():
            paths.append((path, relative.as_posix()))
    if any(player.MODEL_RE.search(path.name) for path in root.rglob("*")):
        raise ValueError("Player directory contains a model")
    with tempfile.TemporaryDirectory() as tmp:
        candidate = Path(tmp) / archive.name
        with zipfile.ZipFile(candidate, "x", zipfile.ZIP_DEFLATED, compresslevel=3) as z:
            for path, name in paths:
                info = zipfile.ZipInfo(name)
                info.create_system = 3
                executable = (name.endswith((".x86_64", ".so", ".dylib")) or
                              "/Contents/MacOS/" in name or "/Contents/Frameworks/" in name)
                info.external_attr = (0o100755 if executable else 0o100644) << 16
                z.writestr(info, path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=3)
        unpacked = Path(tmp) / "extracted"
        if player.extract(candidate, unpacked):
            raise ValueError("Unexpected content in archive")
        files(unpacked, match[1])
        if match[1] == "linux-x86_64" and (unpacked / "GameAssembly.so").is_file() != (match[2] == "il2cpp"):
            raise ValueError("Linux scripting backend mismatch")
        with archive.open("xb") as f:
            f.write(candidate.read_bytes())
        print(player.sha256(archive) + "  " + archive.name)


def verify_mac_architectures(exe, lib):
    subprocess.run(["lipo", exe, "-verify_arch", "arm64"], check=True)
    subprocess.run(["lipo", lib, "-verify_arch", "arm64", "x86_64"], check=True)
    for f in (exe, lib):
        subprocess.run(["lipo", f, "-archs"], check=True)


def run(root, archive):
    label, backend, unity = NAME.fullmatch(archive.name).groups()
    if (sys.platform, platform.machine()) != (("darwin", "arm64") if label == MAC else ("linux", "x86_64")):
        raise ValueError("Unexpected host architecture")
    dest = root / "player"
    if player.extract(archive, dest):
        raise ValueError("Archive rejected")
    exe, lib = files(dest, label)
    exe.chmod(0o755)
    print("DESKTOP_HOST", platform.system(), platform.release(), platform.machine(), archive.name,
          player.sha256(archive), player.sha256(lib), flush=True)
    if label == MAC:
        verify_mac_architectures(exe, lib)
        # A locally cross-built Player and its library can have different signatures.
        for f in (exe.parents[2], lib):
            result = subprocess.run(["codesign", "--verify", "--strict", f], capture_output=True, timeout=60)
            print("CODESIGN", f.name, "exit", result.returncode, flush=True)
        result = subprocess.run(["spctl", "--assess", "--type", "execute", "--verbose=4", exe.parents[2]],
                                capture_output=True, text=True, timeout=90)
        print("GATEKEEPER exit", result.returncode, "notarized source",
              "source=Notarized Developer ID" in result.stderr, flush=True)
    else:
        subprocess.run(["readelf", "-h", lib], check=True)
    env = {k: os.environ[k] for k in ("PATH", "LANG", "HOME", "TMPDIR", "DISPLAY") if k in os.environ}
    env["UMECARI_OFFLINE"] = "1"
    cases = []
    for name, (size, sha) in catalog().items():
        model = root / ("mecari_" + name + ".bin.xz")
        subprocess.run(["curl", "-fsSL", "--retry", "3", "--max-time", "120", "-o", model,
                        "https://github.com/google/mecari/releases/download/models-20261212/" + model.name],
                       check=True, env=env)
        if model.stat().st_size != size or player.sha256(model) != sha:
            raise ValueError("Model verification failed")
        cases.append((name, model, sha, False))
        if name == "prons_pitch":
            cases.append((name, model, sha, True))
    for name, model, sha, cold in cases:
        case = "temperature" if cold else name
        report = root / (case + ".json")
        args = [exe, "-batchmode", "-nographics", "-logFile", root / (case + ".log"),
                "-umecariSmoke", "-umecariModel", model, "-umecariOut", report]
        if cold:
            args.extend(["-umecariText", player.COLD])
        if label != MAC:
            args[:0] = ["xvfb-run", "-a"]
        subprocess.run(args, cwd=root, env=env, timeout=180, check=True, capture_output=True)
        data = json.loads(report.read_text(encoding="utf-8-sig"))
        errors = player.check_smoke(data, name, label, backend, unity, cold=cold)
        if errors:
            raise ValueError("Failed " + case + " smoke")
        print("DESKTOP_PASS", archive.name, case, sha, player.sha256(report), flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 2 or len(sys.argv) != (5 if sys.argv[1] == "run" else 4):
        raise SystemExit("Expected stage SOURCE ZIP, plan NAMES ASSETS, or run DIRECTORY ZIP_NAME MANIFEST_SHA256")
    if sys.argv[1] == "stage":
        stage(Path(sys.argv[2]), Path(sys.argv[3]))
    elif sys.argv[1] == "plan":
        print(json.dumps(plan(Path(sys.argv[2]).read_text().splitlines(), sys.argv[3])))
    elif sys.argv[1] == "run":
        with tempfile.TemporaryDirectory() as tmp:
            run(Path(tmp), checked_archive(Path(sys.argv[2]), sys.argv[3], sys.argv[4]))
    else:
        raise SystemExit("Expected stage, plan or run")
