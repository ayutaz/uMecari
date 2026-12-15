#!/usr/bin/env python3
"""Compare a native library's output with tests/golden (REAL library only, never MockBackend).

Analyzes every sentence of the golden corpus with the given library and model(s) and requires the
analysis JSON (or the error code) to be byte-identical to tests/golden/<model>.jsonl, which was
generated from the pymecari-built library on macOS arm64. Catches platform-specific divergence
that a one-sentence smoke test cannot (e.g. compiler-dependent evaluation order on Windows).

Usage: python3 -I scripts/compat/check_golden.py --lib <libmecari_capi> --models-dir build/models \
          [--models prons_pitch] [--golden tests/golden] [--show 10]
Exit status 1 if any sentence differs.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mecari_ctypes import Engine, Lib, MecariError  # noqa: E402

REPO = Path(__file__).resolve().parents[2]


def pron(analysis_json: str) -> str:
    try:
        doc = json.loads(analysis_json)
        return "".join(p.get("pron") or "" for t in doc.get("tokens", []) for p in t.get("pron_parts", []))
    except (ValueError, AttributeError):
        return "?"


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--lib", required=True)
    ap.add_argument("--models-dir", required=True)
    ap.add_argument("--models", default="prons_pitch")
    ap.add_argument("--golden", default=str(REPO / "tests/golden"))
    ap.add_argument("--show", type=int, default=10, help="differences to print per model")
    a = ap.parse_args()
    lib = Lib(a.lib)
    print(f"build_info: {lib.build_info()}")
    failed = False
    for name in a.models.split(","):
        golden = [json.loads(line) for line in (Path(a.golden) / f"{name}.jsonl").read_text(encoding="utf-8").splitlines() if line]
        eng = Engine(lib, (Path(a.models_dir) / f"mecari_{name}.bin.xz").read_bytes())
        diffs = []
        for rec in golden:
            try:
                got = {"json": eng.analyze_raw(rec["text"])}
            except MecariError as e:
                got = {"error": {"code": e.code, "message": str(e)}}
            want = {k: rec[k] for k in ("json", "error") if k in rec}
            if got != want:
                diffs.append((rec, got))
        eng.close()
        print(f"{name}: {len(golden) - len(diffs)}/{len(golden)} identical to {Path(a.golden).name}/{name}.jsonl")
        for rec, got in diffs[: a.show]:
            want_p = pron(rec["json"]) if "json" in rec else f"error {rec['error']['code']}"
            got_p = pron(got["json"]) if "json" in got else f"error {got['error']['code']}: {got['error']['message']}"
            print(f"  DIFF {rec['id']}: {rec['text']}\n    golden: {want_p}\n    got:    {got_p}")
        failed = failed or bool(diffs)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
