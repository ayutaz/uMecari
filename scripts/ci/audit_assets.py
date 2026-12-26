"""Offline audit of a downloaded uMecari release and a fixed Git distribution."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
import struct
import sys
import tarfile
import zipfile

LABELS = """android-arm64 ios-arm64 ios-simulator-arm64 ios-xcframework
linux-aarch64 linux-x86_64 macos-arm64 macos-universal macos-x86_64
webgl-em3.1.38 webgl-em4.0.19 windows-x64""".split()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def checks(directory, manifest, expected):
    entries = {}
    for line in (directory / manifest).read_text(encoding="utf8").splitlines():
        m = re.fullmatch(r"([0-9a-f]{64}) [ *]([A-Za-z0-9._+-]+)", line)
        require(m and m[2] not in entries and m[2] not in (".", ".."), "invalid manifest")
        entries[m[2]] = m[1]
    require(set(entries) == set(expected) and entries, "unexpected manifest entries")
    for name, digest in entries.items():
        path = directory / name
        require(path.is_file() and not path.is_symlink(), name)
        require(hashlib.sha256(path.read_bytes()).hexdigest() == digest, name)
    return entries


def safe(name, seen):
    path = PurePosixPath(name)
    key = str(path).casefold()
    require(path.parts and not path.is_absolute() and ".." not in path.parts and
            key not in seen and "\\" not in name and ":" not in name and
            all(x == x.rstrip(" .") for x in path.parts), name)
    seen.add(key)
    return path


NOTICES = ("LICENSE.md", "Third Party Notices.md")


def check_notices(files, manifests):
    for name in NOTICES:
        require(name in files and files[name][1].strip(), "missing package notice " + name)
        digest = hashlib.sha256(files[name][1]).hexdigest()
        for label, sums in manifests.items():
            require(sums.get(name) == digest, f"{label} native notice missing or different: {name}")


def audit(root, version, dest, checkout, source=None):
    tgz = f"com.ayutaz.umecari-{version}.tgz"
    archives = [f"umecari-native-{label}-v{version}.zip" for label in LABELS]
    names = {tgz, *archives}
    require({p.name for p in root.iterdir()} == names | {"SHA256SUMS"}, "asset set")
    hashes = checks(root, "SHA256SUMS", names)
    print(json.dumps(hashes, indent=2))
    inventory = json.loads(Path(__file__).with_name("upstream.json").read_text())
    pin = inventory["b481dc9"]
    sources = set()
    libraries = {}
    framework = {}
    manifests = {}
    for label, filename in zip(LABELS, archives):
        with zipfile.ZipFile(root / filename) as z:
            seen = set()
            for item in z.infolist():
                safe(item.filename, seen)
                require(item.external_attr >> 28 != 10, "symlink")
            require(z.testzip() is None and any(n.endswith("build_info.json") for n in seen), filename)
            meta = json.loads(z.read("build_info.json"))
            sums = {}
            for line in z.read("SHA256SUMS").decode().splitlines():
                m = re.fullmatch(r"([0-9a-f]{64}) [ *](.+)", line)
                require(m and m[2] not in sums, "invalid inner checksum")
                sums[m[2]] = m[1]
                require(hashlib.sha256(z.read(m[2])).hexdigest() == m[1], "inner hash mismatch")
            names_inside = {x.filename for x in z.infolist() if not x.is_dir()}
            require(set(sums) <= names_inside and names_inside - set(sums) <=
                    {"SHA256SUMS", "build_info.json"}, "unchecked native payload")
            manifests[label] = sums
            for record in meta.get("slices", [meta]):
                require((record["abi_version"], record["pymecari_commit"], record["upstream_commit"]) ==
                        (1, pin["source"], pin["google"]), "inconsistent pin")
                sources.add(record["umecari_commit"])
                require(record.get("bazel"), "missing toolchain")
            platform = label
            if label.startswith("webgl-"):
                platform = "webgl-wasm32"
                require(meta["emscripten"] == label.split("-em")[1], "WebGL toolchain")
            if label == "ios-xcframework":
                platform = "ios-arm64"
                framework = sums
            else:
                binary = z.read(meta["library"])
                digest = hashlib.sha256(binary).hexdigest()
                libraries[label] = digest
                if label == "macos-universal":
                    require({s["platform"] for s in meta["slices"]} == {"macos-arm64", "macos-x86_64"}, "mac slices")
                    magic, count = struct.unpack_from(">II", binary)
                    require(magic == 0xcafebabe and count == 2, "fat Mach-O")
                    cpus = {struct.unpack_from(">I", binary, 8 + 20 * i)[0] for i in range(count)}
                    require(cpus == {0x01000007, 0x0100000c}, "universal architectures")
                else:
                    require(meta["sha256"] == digest, label)
                if label == "android-arm64":
                    require(binary[:6] == b"\x7fELF\x02\x01" and struct.unpack_from("<H", binary, 18)[0] == 183, "ELF")
                    off = struct.unpack_from("<Q", binary, 32)[0]
                    width, n = struct.unpack_from("<HH", binary, 54)
                    loads = [struct.unpack_from("<IIQQQQQQ", binary, off + i * width) for i in range(n)]
                    loads = [x for x in loads if x[0] == 1]
                    require(loads and all(x[-1] >= 16384 and (x[2]-x[3]) % 16384 == 0 for x in loads), "ELF alignment")
                    print("Android LOAD alignments", [x[-1] for x in loads])
            require(meta["platform"] == platform, label)
    require(len(sources) == 1 and re.fullmatch("[0-9a-f]{40}", next(iter(sources))), "source revision mismatch")
    if source is not None:
        require(sources == {source}, "unexpected source revision")
    print("source", next(iter(sources)))
    for folder, label in (("ios-arm64", "ios-arm64"), ("ios-arm64-simulator", "ios-simulator-arm64")):
        prefix = "MecariCapi.xcframework/" + folder + "/"
        require(framework[prefix + "libmecari_capi.a"] == libraries[label], "XCFramework library")
        require(framework[prefix + "Headers/mecari_capi/mecari_capi.h"] == pin["header"], "XCFramework header")
    seen = set()
    files = {}
    with tarfile.open(root / tgz, "r:gz") as tar:
        for member in tar:
            p = safe(member.name, seen)
            require(p.parts[0] == "package" and (member.isdir() or member.isfile()), str(p))
            if member.isfile():
                require(not p.name.lower().endswith((".bin", ".xz", ".pdb", ".ulf", ".alf", ".key", "build_info.json")), str(p))
                files[str(p.relative_to("package"))] = (bool(member.mode & 0o111), tar.extractfile(member).read())
        pkg = json.loads(files["package.json"][1])
        require((pkg["name"], pkg["version"]) == ("com.ayutaz.umecari", version), "package identity")
        plugins = {"Windows/x86_64/mecari_capi.dll": "windows-x64",
                   "Linux/x86_64/libmecari_capi.so": "linux-x86_64",
                   "macOS/libmecari_capi.dylib": "macos-universal",
                   "Android/arm64-v8a/libmecari_capi.so": "android-arm64",
                   "iOS/libmecari_capi.a": "ios-arm64", "iOS/Simulator/libmecari_capi.a": "ios-simulator-arm64",
                   "WebGL/libmecari_capi_webgl_em3.a": "webgl-em3.1.38",
                   "WebGL/libmecari_capi_webgl_em4.a": "webgl-em4.0.19"}
        for suffix, target in plugins.items():
            path = "Runtime/Plugins/" + suffix
            require(path + ".meta" in files and hashlib.sha256(files[path][1]).hexdigest() == libraries[target], path)
        # Both published previews predate standalone notices.
        if version not in ("0.1.0-preview.1", "0.1.0-preview.2"):
            check_notices(files, manifests)
        if checkout:
            tree = subprocess.check_output(["git", "-C", checkout, "ls-tree", "-rz", "HEAD"])
            git_files = {}
            for line in tree.decode().split("\0")[:-1]:
                meta, name = line.split("\t", 1)
                mode, kind, oid = meta.split()
                require(mode in ("100644", "100755") and kind == "blob", name)
                git_files[name] = (mode == "100755", (checkout / name).read_bytes())
            require(files == git_files, "Git bytes/mode mismatch " + str([k for k in files.keys() | git_files.keys() if files.get(k) != git_files.get(k)][:10]))
        dest.mkdir(parents=True, exist_ok=False)
        tar.extractall(dest, filter="data")
    print("verified", len(names), "assets,", len(files), "package files")


def self_test():
    files = {name: (False, name.encode()) for name in NOTICES}
    sums = {name: hashlib.sha256(data).hexdigest() for name, (_, data) in files.items()}
    check_notices(files, {label: sums for label in LABELS})
    for name in NOTICES:
        for fault in ("missing", "different", "empty"):
            package, broken = files.copy(), sums.copy()
            if fault == "missing":
                del broken[name]
            elif fault == "different":
                broken[name] = "0" * 64
            else:
                package[name] = (False, b"")
                broken[name] = hashlib.sha256(b"").hexdigest()
            try:
                check_notices(package, {"target": broken})
            except ValueError as exc:
                if name not in str(exc):
                    raise
            else:
                raise AssertionError(f"accepted {fault} {name}")
    print("Native notice controls passed")


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        self_test()
        sys.exit(0)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("version")
    parser.add_argument("dest", type=Path)
    parser.add_argument("--checkout", type=Path, help="fresh Git clone with core.autocrlf=false")
    parser.add_argument("--source", help="expected full uMecari commit of the native builds")
    a = parser.parse_args()
    audit(a.root, a.version, a.dest, a.checkout, a.source)
