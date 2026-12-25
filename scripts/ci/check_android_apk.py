"""Check the arm64 IL2CPP smoke APK with Android build-tools and the NDK."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import zipfile


def digest(data):
    return hashlib.sha256(data).hexdigest()


def inspect(apk, build_tools, readelf, plugin, models):
    subprocess.run([build_tools / "zipalign", "-c", "-P", "16", "-v", "4", apk],
                   check=True, stdout=subprocess.PIPE)
    manifest = subprocess.check_output([build_tools / "aapt", "dump", "badging", apk])
    platform = [line for line in manifest.decode("utf8", errors="replace").splitlines()
                if line.startswith(("sdkVersion:", "targetSdkVersion:", "native-code:"))]
    if len(platform) != 3 or "native-code: 'arm64-v8a'" not in platform:
        raise ValueError("Expected minSdk, targetSdk and arm64-v8a")
    wanted = {"assets/uMecari/" + path.name: digest(path.read_bytes()) for path in models}
    if len(wanted) != len(models):
        raise ValueError("Duplicate input model")
    libraries = {}
    actual = {}
    with zipfile.ZipFile(apk) as archive, tempfile.TemporaryDirectory() as temp:
        names = archive.namelist()
        if len(set(names)) != len(names):
            raise ValueError("Duplicate APK entries")
        for path in names:
            if path.startswith("assets/uMecari/") and path.endswith((".bin", ".bin.xz")):
                actual[path] = digest(archive.read(path))
            if not path.endswith(".so"):
                continue
            name = Path(path).name
            if path != "lib/arm64-v8a/" + name:
                raise ValueError("Unexpected library path " + path)
            binary = archive.read(path)
            if name == "libmecari_capi.so" and digest(binary) != digest(plugin.read_bytes()):
                raise ValueError("Mecari binary mismatch")
            lib = Path(temp) / "library.so"
            lib.write_bytes(binary)
            elf = subprocess.check_output([readelf, "-h", "-lW", lib], text=True)
            loads = [int(line.split()[-1], 16) for line in elf.splitlines()
                     if line.split()[:1] == ["LOAD"]]
            if "AArch64" not in elf or not loads or any(a < 16384 or a & (a - 1) for a in loads):
                raise ValueError("Check architecture and LOAD alignment for " + name)
            libraries[name] = {"sha256": digest(binary), "minAlignment": min(loads)}
    if not {"libil2cpp.so", "libunity.so", "libmecari_capi.so"} <= libraries.keys():
        raise ValueError("Missing IL2CPP, Unity or Mecari library")
    if actual != wanted:
        raise ValueError("StreamingAssets model mismatch")
    return {"apkSha256": digest(apk.read_bytes()), "platform": platform, "zipalign16K": True,
            "libraries": libraries, "models": actual}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ("apk", "build-tools", "readelf", "plugin"):
        parser.add_argument("--" + option, type=Path, required=True)
    parser.add_argument("--model", action="append", type=Path, default=[], dest="models")
    print(json.dumps(inspect(**vars(parser.parse_args())), indent=2))


if __name__ == "__main__":
    main()
