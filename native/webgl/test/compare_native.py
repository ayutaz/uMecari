#!/usr/bin/env python3
"""Compare the WebGL (wasm32) build with the native library byte for byte.

Usage:
  compare_native.py <native-lib> <capi_smoke.js> <model.bin.xz> [<model> ...]

<native-lib> is build/native/<label>/libmecari_capi.{dylib,so} (or mecari_capi.dll),
<capi_smoke.js> the node smoke test produced by native/webgl/build_webgl.sh.
For every model x sentence, the analysis JSON of mecari_engine_analyze_json
must be identical. Exits 1 on any difference.
"""
import ctypes
import subprocess
import sys

TEXTS = [
    "今日はいい天気ですね。",
    "2024年1月1日に東京タワーへ行きました",
    "ＡＩで日本語の読みとアクセントを推定する。",
    "Hello, 世界！ 3.14 円です",
]


def native_analyze(lib, model: bytes, text: str) -> str:
    eng = ctypes.c_void_p()
    err = ctypes.c_void_p()
    rc = lib.mecari_engine_create(model, len(model), 0, ctypes.byref(eng), ctypes.byref(err))
    if rc != 0:
        raise RuntimeError(f"mecari_engine_create -> {rc}")
    try:
        out = ctypes.c_void_p()
        n = ctypes.c_size_t()
        t = text.encode("utf-8")
        rc = lib.mecari_engine_analyze_json(eng, t, len(t), ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
        if rc != 0:
            raise RuntimeError(f"mecari_engine_analyze_json -> {rc}")
        s = ctypes.string_at(out, n.value).decode("utf-8")
        lib.mecari_free(out)
        return s
    finally:
        lib.mecari_engine_destroy(eng)


def wasm_analyze(smoke_js: str, model_path: str, text: str) -> str:
    p = subprocess.run(["node", smoke_js, model_path, text], capture_output=True, check=True)
    for line in p.stdout.decode("utf-8").splitlines():
        if line.startswith("analyze: "):
            return line[len("analyze: "):]
    raise RuntimeError("no analyze line in smoke output")


def main() -> int:
    if len(sys.argv) < 4:
        print(__doc__, file=sys.stderr)
        return 2
    lib = ctypes.CDLL(sys.argv[1])
    vp, sz = ctypes.c_void_p, ctypes.c_size_t
    lib.mecari_engine_create.argtypes = [ctypes.c_char_p, sz, ctypes.c_uint64, ctypes.POINTER(vp), ctypes.POINTER(vp)]
    lib.mecari_engine_analyze_json.argtypes = [vp, ctypes.c_char_p, sz, ctypes.POINTER(vp), ctypes.POINTER(sz), ctypes.POINTER(vp)]
    lib.mecari_engine_destroy.argtypes = [vp]
    lib.mecari_free.argtypes = [vp]
    smoke = sys.argv[2]
    same = total = 0
    for model_path in sys.argv[3:]:
        model = open(model_path, "rb").read()
        for text in TEXTS:
            total += 1
            a = native_analyze(lib, model, text)
            b = wasm_analyze(smoke, model_path, text)
            if a == b:
                same += 1
            else:
                print(f"DIFF {model_path} {text}\n  native: {a[:300]}\n  wasm:   {b[:300]}")
    print(f"identical {same}/{total}")
    return 0 if same == total else 1


if __name__ == "__main__":
    sys.exit(main())
