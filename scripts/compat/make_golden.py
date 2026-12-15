#!/usr/bin/env python3
"""Generate golden JSONL files from the REAL native library (never MockBackend).

Usage: python3 -I scripts/compat/make_golden.py --lib <libmecari_capi> --models-dir build/models \
          [--models readings,readings_pitch,prons,prons_pitch] --out tests/golden
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import corpus  # noqa: E402
from mecari_ctypes import Engine, Lib, MecariError  # noqa: E402

REPO = Path(__file__).resolve().parents[2]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--lib", required=True)
    ap.add_argument("--models-dir", required=True)
    ap.add_argument("--models", default="readings,readings_pitch,prons,prons_pitch")
    ap.add_argument("--corpus", default=str(REPO / "tests/golden/test_sentences.tsv"))
    ap.add_argument("--out", default=str(REPO / "tests/golden"))
    a = ap.parse_args()
    lib = Lib(a.lib)
    sentences = corpus.load(a.corpus)
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    meta = {"build_info": lib.build_info(), "corpus": Path(a.corpus).name, "models": {}}
    for name in a.models.split(","):
        path = Path(a.models_dir) / f"mecari_{name}.bin.xz"
        data = path.read_bytes()
        eng = Engine(lib, data)
        meta["models"][name] = {"file": path.name, "sha256": hashlib.sha256(data).hexdigest(), "info": eng.info()}
        n = 0
        with open(out / f"{name}.jsonl", "w", encoding="utf-8", newline="\n") as f:
            for s in sentences:
                rec = {"id": s.id, "category": s.category, "text": s.text}
                try:
                    rec["json"] = eng.analyze_raw(s.text)
                except MecariError as e:
                    rec["error"] = {"code": e.code, "message": str(e)}
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
                n += 1
        eng.close()
        print(f"{name}: {n} sentences")
    (out / "meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
