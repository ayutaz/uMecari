"""Loader of tests/golden/test_sentences.tsv (format from pymecari tests/data/README.md)."""
from __future__ import annotations

import re
from dataclasses import dataclass
from pathlib import Path

_ESC = re.compile(r"\\(u\{([0-9A-Fa-f]{1,6})\}|.)", re.DOTALL)
_SIMPLE = {"\\": "\\", "n": "\n", "r": "\r", "t": "\t"}


@dataclass(frozen=True)
class Sentence:
    id: str
    category: str
    text: str


def unescape(s: str) -> str:
    def repl(m: re.Match[str]) -> str:
        if m.group(2) is not None:
            cp = int(m.group(2), 16)
            if cp > 0x10FFFF or 0xD800 <= cp <= 0xDFFF:
                raise ValueError(m.group(0))
            return chr(cp)
        if m.group(1) in _SIMPLE:
            return _SIMPLE[m.group(1)]
        raise ValueError(m.group(0))
    return _ESC.sub(repl, s)


def load(path: str | Path) -> list[Sentence]:
    out: list[Sentence] = []
    header = False
    for line in Path(path).read_bytes().decode("utf-8").split("\n"):
        if not line or line.startswith("#"):
            continue
        cols = line.split("\t")
        if not header:
            assert cols == ["id", "category", "text"], cols
            header = True
            continue
        out.append(Sentence(cols[0], cols[1], unescape(cols[2])))
    return out
