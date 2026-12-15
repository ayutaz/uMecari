"""Generate pymecari reference outputs for uMecari's C# parity tests.

Runs pymecari's own conversion (pymecari._convert.build_result with the real native
mora splitter, pymecari.phonemes.*) over raw native analysis JSON:
  * pymecari tests/unit/data/native_outputs.json  -> parity_expected_native_outputs.json
  * uMecari tests/golden/<model>.jsonl            -> golden_expected_<model>.json

Usage:
  PYMECARI_NATIVE_LIB=<libmecari_capi.dylib> python3 -I make_parity_expected.py <uMecari root>
"""

from __future__ import annotations

import json
import os
import sys
from pathlib import Path

ROOT = Path(sys.argv[1]).resolve()
PYM = ROOT / "build" / "pymecari"
sys.path.insert(0, str(PYM / "src"))
assert os.environ.get("PYMECARI_NATIVE_LIB"), "set PYMECARI_NATIVE_LIB"

import pymecari  # noqa: E402
from pymecari import _native, phonemes as ph  # noqa: E402
from pymecari._convert import build_result  # noqa: E402
from pymecari.types import ModelInfo  # noqa: E402

OUT = ROOT / "tests" / "dotnet" / "UMecari.Core.Tests" / "Parity" / "Data"
OUT.mkdir(parents=True, exist_ok=True)

PIN = (PYM / ".git").exists() and os.popen(f"git -C {PYM} rev-parse HEAD").read().strip()


def u16(text: str, cp: int) -> int:
    return len(text[:cp].encode("utf-16-le")) // 2


SPLIT_TABLE: dict[str, list[str]] = {}


def native_split(pron: str) -> list[str]:
    if pron not in SPLIT_TABLE:
        SPLIT_TABLE[pron] = _native.split_moras(pron)
    return SPLIT_TABLE[pron]


def pitch(acc: int | None, count: int) -> list[bool]:
    # pymecari.phonemes.mora_prosody's `high` rule applied to an AccentPhrase.
    if acc is None:
        return []
    return [(acc == 1) if i == 1 else (acc == 0 or i <= acc) for i in range(1, count + 1)]


def j(tokens: list[str]) -> str:
    return " ".join(tokens)


def expected_for(text: str, raw: dict, model: ModelInfo) -> dict:
    r = build_result(raw, text, model, native_split)
    t = r.text
    nt = r.normalized_text
    out: dict = {
        "text": text,
        "normalized_text": nt,
        "has_pitch_accent": r.has_pitch_accent,
        "trailing_whitespace": r.trailing_whitespace,
        "pron": r.pron,
        # [surface, normalized_surface, leading_whitespace, start, end, byte_start, byte_end,
        #  norm_start, norm_end, norm_byte_start, norm_byte_end, is_semiotic, semiotic_type, pron,
        #  parts: [[pron, moras, is_special, is_foreign_script, has_accent, phrase_start, accent_type]]]
        "tokens": [
            [k.surface, k.normalized_surface, k.leading_whitespace, u16(t, k.start), u16(t, k.end),
             k.byte_start, k.byte_end, u16(nt, k.norm_start), u16(nt, k.norm_end),
             k.norm_byte_start, k.norm_byte_end, k.is_semiotic, k.semiotic_type, k.pron,
             [[p.pron, list(p.moras), p.is_special, p.is_foreign_script, p.has_accent,
               p.phrase_start, p.accent_type] for p in k.pron_parts]]
            for k in r.tokens
        ],
        # [text, pron, moras, accent_type, start, end, token_indices, pitch]
        "accent_phrases": [
            [a.text, a.pron, list(a.moras), a.accent_type, u16(t, a.start), u16(t, a.end),
             list(a.token_indices), pitch(a.accent_type, a.mora_count)]
            for a in r.accent_phrases
        ],
        "question_marker": ph.question_marker(text),
        "phonemes": {
            "default": j(ph.to_phonemes(r)),
            "n_variants": j(ph.to_phonemes(r, n_variants=True)),
            "devoice": j(ph.to_phonemes(r, devoice=True)),
            "extended": j(ph.to_phonemes(r, extended=True)),
        },
    }
    if r.has_pitch_accent:
        out["prosody"] = {
            "default": j(ph.to_prosody_symbols(r)),
            "no_n_variants": j(ph.to_prosody_symbols(r, n_variants=False)),
            "devoice": j(ph.to_prosody_symbols(r, devoice=True)),
            "extended": j(ph.to_prosody_symbols(r, extended=True)),
            "espnet": j(ph.to_prosody_symbols(r, style="espnet")),
        }
        out["mora_prosody"] = [
            [m.mora, list(m.phonemes), m.phrase_index, m.a1, m.a2, m.a3, m.accent_type,
             m.mora_count, m.high, m.pause_before]
            for m in ph.mora_prosody(r)
        ]
    return out


def dump(path: Path, header: dict, cases: list[dict]) -> None:
    # One case per line: diff-friendly, still one JSON document.
    with path.open("w", encoding="utf-8", newline="\n") as f:
        f.write("{\n")
        for k, v in header.items():
            f.write(f" {json.dumps(k)}: {json.dumps(v, ensure_ascii=False)},\n")
        f.write(' "cases": [\n')
        for i, c in enumerate(cases):
            sep = "," if i + 1 < len(cases) else ""
            f.write("  " + json.dumps(c, ensure_ascii=False, separators=(",", ":")) + sep + "\n")
        f.write(" ]\n}\n")


def header(source: str, model: str) -> dict:
    return {
        "generator": "pymecari._convert.build_result + pymecari.phonemes (native split_moras)",
        "pymecari_commit": PIN,
        "pymecari_native_build_info": json.loads(_native_build_info()),
        "source": source,
        "model": model,
        "offsets": "start/end/norm_start/norm_end converted from pymecari code point offsets to UTF-16",
        "pitch": "per accent phrase, pymecari mora_prosody 'high' rule applied to accent_type/mora count",
        "layout": "positional arrays; see Parity/Data/README.md",
    }


def _native_build_info() -> str:
    import ctypes
    lib = _native.load_library()
    lib.mecari_build_info.restype = ctypes.c_char_p
    return lib.mecari_build_info().decode()


def model_info(name: str, info: dict) -> ModelInfo:
    return ModelInfo(name, "golden", None, None, info["pron_type"], bool(info["has_pitch_accent"]))


def main() -> None:
    stats = {}
    # 1. pymecari's own unit-test native outputs.
    native = json.loads((PYM / "tests/unit/data/native_outputs.json").read_text("utf-8"))
    cases = []
    for model, entry in native.items():
        mi = model_info(model, entry["info"])
        for text, raw in entry["results"].items():
            c = {"model": model, "id": f"{model}:{len(cases)}"}
            c.update(expected_for(text, raw, mi))
            cases.append(c)
    dump(OUT / "parity_expected_native_outputs.json",
         header("pymecari tests/unit/data/native_outputs.json", "prons_pitch+readings"), cases)
    stats["native_outputs"] = len(cases)

    # 2. uMecari golden corpus.
    meta = json.loads((ROOT / "tests/golden/meta.json").read_text("utf-8"))
    for model, m in meta["models"].items():
        mi = model_info(model, m["info"])
        cases = []
        for line in (ROOT / "tests/golden" / f"{model}.jsonl").read_text("utf-8").splitlines():
            if not line.strip():
                continue
            row = json.loads(line)
            c = {"id": row["id"]}
            c.update(expected_for(row["text"], json.loads(row["json"]), mi))
            cases.append(c)
        dump(OUT / f"golden_expected_{model}.json",
             header(f"uMecari tests/golden/{model}.jsonl", model), cases)
        stats[model] = len(cases)

    # 3. Native split table (every pron seen), so C# can run offline with real split output.
    with (OUT / "native_split_moras.json").open("w", encoding="utf-8", newline="\n") as f:
        f.write("{\n")
        items = sorted(SPLIT_TABLE.items())
        for i, (k, v) in enumerate(items):
            sep = "," if i + 1 < len(items) else ""
            f.write(f" {json.dumps(k, ensure_ascii=False)}: {json.dumps(v, ensure_ascii=False)}{sep}\n")
        f.write("}\n")
    stats["split_table"] = len(SPLIT_TABLE)

    # Sanity: pure-Python splitter vs native splitter.
    diff = [(k, v, ph.split_moras(k, keep_non_kana=True)) for k, v in SPLIT_TABLE.items()
            if ph.split_moras(k, keep_non_kana=True) != v]
    stats["pure_vs_native_split_diffs"] = len(diff)
    print(json.dumps(stats, ensure_ascii=False))
    for d in diff[:20]:
        print("split diff:", d)


if __name__ == "__main__":
    main()
