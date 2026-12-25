"""Check the pinned ABI and the separately staged dynamic extensions. No network."""
import argparse
import ctypes
import hashlib
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[2]
RUNTIME = ROOT / "Packages/com.ayutaz.umecari/Runtime"
INVENTORY = json.loads(Path(__file__).with_name("upstream.json").read_text())
C = r"(?m)^[ \t]*MECARI_CAPI_EXPORT\s+[^;{}]*?\b(mecari_\w+)\s*\("
CS = r"\bextern\s+\w+\s+(mecari_\w+)\s*\("


def check(path, pattern, expected, digest=None):
    data = path.read_bytes().replace(b"\r\n", b"\n")
    names = re.findall(pattern, data.decode("utf-8-sig"))
    if not names or sorted(names) != sorted(expected):
        sys.exit(f"unexpected declarations in {path.name}: {sorted(set(names) ^ set(expected))}, check duplicates")
    if digest and hashlib.sha256(data).hexdigest() != digest:
        sys.exit(f"header content differs in {path.name}")
    print(path.name, len(names))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--header", type=Path)
    parser.add_argument("--library", type=Path)
    parser.add_argument("--revision", choices=INVENTORY, default="e7354d1")
    parser.add_argument("--exports", type=Path, help="actual platform symbol list, one name per line")
    args = parser.parse_args()
    pin = INVENTORY["b481dc9"]
    candidate = INVENTORY["e7354d1"]
    props = dict(line.split("=", 1) for line in (ROOT / "native/upstream/PYMECARI").read_text().splitlines()
                 if line and not line.startswith("#"))
    if (props["commit"], props["upstream_commit"]) != (pin["source"], pin["google"]):
        sys.exit("classify the new pin and its model release before updating the inventory")
    symbols = pin["functions"]
    check(ROOT / "native/include/mecari_capi/mecari_capi.h", C, symbols, pin["header"])
    symbol_list = r"(?m)^[ \t]*(mecari_\w+)[ \t]*$"
    check(ROOT / "native/capi/exported_symbols.txt", symbol_list, symbols)
    check(RUNTIME / "Core/Interop/NativeMethods.cs", CS, symbols)
    check(RUNTIME / "Unity/WebGL/MecariWebGLNativeMethods.cs", CS, symbols)
    optional = set(candidate["functions"]) - set(symbols) - {"mecari_engine_create_ex"}
    check(RUNTIME / "Core/Interop/OptionalNative.cs", CS, optional)
    check(RUNTIME / "Core/Models/MecariModelCatalog.cs",
          r'Make\(MecariModel\.\w+, "(\w+)"', ["readings", "readings_pitch", "prons", "prons_pitch", "tenji"])
    chosen = INVENTORY[args.revision]
    if args.header:
        check(args.header, C, chosen["functions"], chosen["header"])
    if args.exports:
        check(args.exports, symbol_list, chosen["functions"])
    if args.library:
        dll = ctypes.CDLL(str(args.library.resolve()))
        for name in chosen["functions"]:
            getattr(dll, name)
        dll.mecari_build_info.restype = ctypes.c_char_p
        info = json.loads(dll.mecari_build_info())
        minor = 0 if args.revision == "b481dc9" else dll.mecari_capi_abi_minor_version()
        if (dll.mecari_capi_abi_version(), minor, info["upstream_commit"]) != (
                1, chosen["minor"], chosen["google"]):
            sys.exit("wrong loaded ABI or Google pin")
        print("loaded", len(chosen["functions"]), "symbols", info["upstream_commit"])


if __name__ == "__main__":
    main()
