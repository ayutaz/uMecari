#!/usr/bin/env python3
"""Convert tests/golden/test_sentences.tsv into a language-neutral corpus file
used by every benchmark runner (C, Python, .NET).

Format ("length-prefixed corpus", *.lp), one record per sentence:

    <id>\t<category>\t<byte_len>\n<byte_len bytes of UTF-8 text>\n

Escapes of the TSV (\\n, \\t, \\u{...}) are already resolved, so texts may
contain newlines/tabs; readers must use byte_len, not line splitting.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "compat"))
import corpus  # noqa: E402


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--corpus", default=str(ROOT / "tests/golden/test_sentences.tsv"))
    ap.add_argument("--out", required=True)
    ap.add_argument("--skip-empty", action="store_true", help="drop empty sentences")
    a = ap.parse_args()
    sents = corpus.load(a.corpus)
    n = 0
    with open(a.out, "wb") as f:
        for s in sents:
            b = s.text.encode("utf-8")
            if a.skip_empty and not b:
                continue
            f.write(f"{s.id}\t{s.category}\t{len(b)}\n".encode("utf-8"))
            f.write(b + b"\n")
            n += 1
    print(f"wrote {n} sentences to {a.out}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
