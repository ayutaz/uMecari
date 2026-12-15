#!/usr/bin/env python3
"""ABI smoke test of a built libmecari_capi via ctypes (all OSes).

Usage: python3 -I scripts/compat/smoke.py <library> <model.bin.xz> [text]
Checks ABI version, build info, engine info, analysis of a sentence (must
contain at least one token with a non-empty pronunciation), error paths
(corrupt model, invalid UTF-8) and normalization / mora utilities.
"""
from __future__ import annotations

import ctypes
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mecari_ctypes import Engine, Lib, MecariError  # noqa: E402


def main() -> int:
    lib_path, model = sys.argv[1], sys.argv[2]
    text = sys.argv[3] if len(sys.argv) > 3 else "今日はいい天気ですね。"
    lib = Lib(lib_path)
    print("build_info:", json.dumps(lib.build_info(), ensure_ascii=False))
    try:
        Engine(lib, b"\0" * 64)
        print("FAILED: corrupt model accepted"); return 1
    except MecariError as e:
        assert e.code == 3, e
        print("corrupt model ->", e)
    eng = Engine(lib, Path(model).read_bytes())
    print("engine_info:", eng.info())
    res = eng.analyze(text)
    toks = [(t["surface"], "".join(p["pron"] for p in t["pron_parts"] if not p["is_special"])) for t in res["tokens"]]
    print("tokens:", toks)
    assert toks and any(p for _, p in toks), "no pronunciation"
    raw = lib.lib
    out, err, n = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_size_t()
    rc = raw.mecari_engine_analyze_json(eng.h, b"a\xc3\x28", 3, ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
    assert rc == 3, f"invalid UTF-8 -> {rc}"
    if err.value:
        raw.mecari_free(err)
    print("invalid utf-8 -> 3 OK")
    print("normalize:", lib.normalize("ＡＢＣ１２３"))
    print("split_moras:", lib.split_moras("きょーわ"))
    eng.close()
    print("OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
