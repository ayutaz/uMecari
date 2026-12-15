#!/usr/bin/env python3
"""Structural comparison: uMecari native C ABI (mecari_engine_analyze_json) vs the
official Mecari CLI (mecari_analyze_main --output_format=ltsv), same upstream
commit, same model, same normalization (both run NormalizeAndRewrite).

The CLI prints normalized surfaces, so CLI tokens are compared with
`normalized_surface`. LTSV pron syntax: `^` = accent phrase start (with accent),
`>` = accent info without phrase start, `!` after the accent nucleus mora; no `!`
with accent = heiban (0). Same interpretation as pymecari scripts/compare_with_cli.py.

Metrics: tokenization, pron, accent_nucleus, phrase_boundary, normalized_text.
Sentences the CLI cannot represent (empty, containing LF) are split / skipped the
same way as pymecari does.

Accepted difference (same as pymecari f64737d, compare_with_cli.py): the JSON API maps
tokens back onto the original text, so CLI tokens that come from one indivisible
normalization edit ("㈱" -> "(株)" gives CLI tokens "(", "株", ")") are one JSON token.
`tokenization` accepts such a merge only when the JSON token's original surface differs
from its normalized surface; these units are counted as "tolerated" and listed in the
report. `tokenization_exact` (informational, never fails) has no allowance. Every other
metric stays strict.

The official CLI is a Bazel binary that finds its ICU data through rules_cc runfiles.
Run it from bazel-bin (its `<cli>.runfiles` sibling is used automatically) or pass
--runfiles <dir> (exported as RUNFILES_DIR); a copied binary without runfiles crashes.

Usage: python3 -I scripts/compat/compare.py --lib <lib> --cli <mecari_analyze_main> \
         --model build/models/mecari_prons_pitch.bin.xz [--runfiles <dir>] \
         [--corpus tests/golden/test_sentences.tsv] [--report out.md] [--json out.json]
Exit: 0 all match (tolerated merges included), 1 differences / errors / nothing compared,
2 setup error.
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import tempfile
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import corpus  # noqa: E402
from mecari_ctypes import Engine, Lib, MecariError  # noqa: E402

REPO = Path(__file__).resolve().parents[2]
METRICS = ("tokenization", "pron", "accent_nucleus", "phrase_boundary", "normalized_text")
# Informational only (never fails a unit): token lists identical without the merge allowance.
INFO_METRICS = ("tokenization_exact",)


@dataclass(frozen=True)
class Part:
    pron: str
    has_accent: bool
    phrase_start: bool
    accent_type: int | None


@dataclass
class Tok:
    surface: str
    parts: list[Part]
    preceding_space: bool = False
    extra: dict[str, str] = field(default_factory=dict)
    orig: str | None = None  # JSON only: slice of the original (un-normalized) input


def parse_cli_part(raw: str, split_moras) -> Part:
    has_accent = phrase_start = False
    s = raw
    if s.startswith("^"):
        has_accent = phrase_start = True
        s = s[1:]
    elif s.startswith(">"):
        has_accent = True
        s = s[1:]
    accent: int | None = None
    if has_accent:
        if "!" in s:
            i = s.index("!")
            accent = len(split_moras(s[:i])) if i else 0
            s = s[:i] + s[i + 1:]
        else:
            accent = 0
    return Part(s, has_accent, phrase_start, accent)


def parse_ltsv(chunk: list[str], split_moras) -> list[Tok]:
    toks = []
    for line in chunk:
        fields = {}
        for f in line.split("\t"):
            k, _, v = f.partition(":")
            fields[k] = v
        prons = fields.pop("pron", None)
        parts = [parse_cli_part(p, split_moras) for p in prons.split(" ")] if prons else []
        toks.append(Tok(fields.pop("surface", ""), parts, fields.pop("has_preceding_space", "false") == "true", fields))
    return toks


def json_toks(res: dict) -> list[Tok]:
    norm = res.get("normalized_text", "").encode("utf-8")
    toks, prev = [], 0
    for t in res.get("tokens", []):
        nb, ne = t["norm_byte_begin"], t["norm_byte_end"]
        gap = norm[prev:nb]
        sp = len(gap) > 0 and gap.strip() == b""
        prev = ne
        parts = []
        for p in t.get("pron_parts", []):
            ha = bool(p.get("has_accent"))
            parts.append(Part(p["pron"], ha, bool(p.get("phrase_start")) if ha else False, p.get("accent_type") if ha else None))
        toks.append(Tok(t["normalized_surface"], parts, sp, orig=t.get("surface")))
    return toks


def group_cli_tokens(cli: list[Tok], ours: list[Tok]) -> list[list[int]] | None:
    """Assigns consecutive CLI tokens to each JSON token, or None if that is impossible.

    More than one CLI token per JSON token is accepted only where normalization changed
    the span (JSON original surface != normalized surface), as in pymecari."""
    groups: list[list[int]] = []
    i = 0
    for t in ours:
        if i >= len(cli):
            return None
        idx = [i]
        acc = cli[i].surface
        i += 1
        while acc != t.surface and i < len(cli) and len(acc) < len(t.surface):
            acc += (" " if cli[i].preceding_space else "") + cli[i].surface
            idx.append(i)
            i += 1
        if acc != t.surface:
            return None
        if len(idx) > 1 and (t.orig is None or t.orig == t.surface):
            return None  # merged although normalization did not change this span
        groups.append(idx)
    return groups if i == len(cli) else None


def compare(cli: list[Tok], ours: list[Tok], norm: str) -> dict[str, bool]:
    cp = [p for t in cli for p in t.parts]
    op = [p for t in ours for p in t.parts]
    return {
        "tokenization": group_cli_tokens(cli, ours) is not None,
        "tokenization_exact": [t.surface for t in cli] == [t.surface for t in ours],
        "pron": [p.pron for p in cp] == [p.pron for p in op],
        "accent_nucleus": [(p.has_accent, p.accent_type) for p in cp] == [(p.has_accent, p.accent_type) for p in op],
        "phrase_boundary": [p.phrase_start for p in cp] == [p.phrase_start for p in op],
        "normalized_text": "".join((" " if t.preceding_space else "") + t.surface for t in cli) == norm.rstrip(),
    }


def render(toks: list[Tok]) -> str:
    return " | ".join(
        t.surface + "/" + " ".join(("^" if p.phrase_start else (">" if p.has_accent else "")) + p.pron
                                    + (f"[{p.accent_type}]" if p.has_accent else "") for p in t.parts)
        for t in toks)


def cli_runfiles(cli: str, runfiles: str | None) -> str | None:
    """RUNFILES_DIR for the CLI: --runfiles, else an existing <cli>.runfiles sibling."""
    if runfiles:
        return runfiles
    sib = Path(cli + ".runfiles")
    return str(sib) if sib.is_dir() else None


def run_cli(cli: str, model: str, lines: list[str], runfiles: str | None = None) -> list[list[str]]:
    with tempfile.TemporaryDirectory() as d:
        inp, out = Path(d) / "in.txt", Path(d) / "out.ltsv"
        inp.write_bytes(b"".join(l.encode("utf-8") + b"\n" for l in lines))
        env = dict(os.environ)
        if runfiles:
            env["RUNFILES_DIR"] = runfiles
        p = subprocess.run([cli, f"--model={model}", f"--input={inp}", "--input_format=plain",
                            f"--output={out}", "--output_format=ltsv"], capture_output=True, env=env)
        if p.returncode != 0:
            hint = ""
            if p.returncode < 0 and not runfiles:
                hint = (" (killed by a signal; the CLI needs its Bazel runfiles for ICU data:"
                        " run it from bazel-bin or pass --runfiles)")
            raise RuntimeError(f"CLI failed rc={p.returncode}{hint}: {p.stderr.decode('utf-8', 'replace')[-2000:]}")
        text = out.read_bytes().decode("utf-8")
    chunks, cur = [], []
    for line in text.split("\n")[:-1]:
        if line == "":
            chunks.append(cur)
            cur = []
        else:
            cur.append(line)
    if len(chunks) != len(lines):
        raise RuntimeError(f"expected {len(lines)} sentences from CLI, got {len(chunks)}")
    return chunks


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--lib", required=True)
    ap.add_argument("--cli", required=True)
    ap.add_argument("--runfiles", help="RUNFILES_DIR for the CLI (default: <cli>.runfiles if present)")
    ap.add_argument("--model", required=True)
    ap.add_argument("--corpus", default=str(REPO / "tests/golden/test_sentences.tsv"))
    ap.add_argument("--report")
    ap.add_argument("--json")
    ap.add_argument("--max-examples", type=int, default=15)
    a = ap.parse_args()
    for path, what in ((a.lib, "--lib"), (a.cli, "--cli"), (a.model, "--model"), (a.corpus, "--corpus")):
        if not Path(path).is_file():
            print(f"error: {what} {path} not found", file=sys.stderr)
            return 2
    runfiles = cli_runfiles(a.cli, a.runfiles)
    if runfiles and not Path(runfiles).is_dir():
        print(f"error: --runfiles {runfiles} is not a directory", file=sys.stderr)
        return 2
    lib = Lib(a.lib)
    eng = Engine(lib, Path(a.model).read_bytes())
    units, skipped = [], []
    for s in corpus.load(a.corpus):
        if s.text == "":
            skipped.append((s.id, "empty: the CLI skips empty lines"))
            continue
        segs = [x for x in s.text.split("\n") if x != ""]
        if "\n" in s.text:
            skipped.append((s.id, f"contains LF: split into {len(segs)} CLI line(s)"))
        for k, seg in enumerate(segs, 1):
            units.append((s.id if len(segs) == 1 and "\n" not in s.text else f"{s.id}#{k}", s.category, seg))
    # The CLI reads with std::getline: whitespace-only lines are still analyzed.
    try:
        chunks = run_cli(a.cli, a.model, [u[2] for u in units], runfiles)
    except RuntimeError as e:
        print(f"error: {e}", file=sys.stderr)
        eng.close()
        return 2
    per_metric = Counter()
    per_cat = defaultdict(Counter)
    diffs, errors, tolerated = [], [], []
    for (uid, cat, text), chunk in zip(units, chunks):
        try:
            res = eng.analyze(text)
        except MecariError as e:
            errors.append({"id": uid, "error": str(e)})
            continue
        ours = json_toks(res)
        cli = parse_ltsv(chunk, lib.split_moras)
        r = compare(cli, ours, res["normalized_text"])
        ok = all(v for k, v in r.items() if k not in INFO_METRICS)
        per_cat[cat]["n"] += 1
        per_cat[cat]["ok"] += ok
        for m, v in r.items():
            per_metric[m] += v
        if ok and not r["tokenization_exact"]:
            tolerated.append({"id": uid, "category": cat, "text": text,
                              "cli": render(cli), "umecari": render(ours)})
        if not ok:
            diffs.append({"id": uid, "category": cat, "text": text, "metrics": r,
                          "cli": render(cli), "umecari": render(ours)})
    n = len(units) - len(errors)
    # Skips are not success: nothing compared (or any error / difference) fails.
    summary = {"units": len(units), "compared": n, "errors": len(errors), "skipped": len(skipped),
               "differences": len(diffs), "tolerated": len(tolerated),
               "all_match": n > 0 and not diffs and not errors,
               "metrics": {m: f"{per_metric[m]}/{n}" for m in METRICS + INFO_METRICS}}
    meta = {"build_info": lib.build_info(), "model": Path(a.model).name, "engine_info": eng.info()}
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    if a.json:
        Path(a.json).write_text(json.dumps({"meta": meta, "summary": summary, "diffs": diffs, "errors": errors,
                                            "tolerated": tolerated, "skipped": skipped},
                                           ensure_ascii=False, indent=2), encoding="utf-8")
    if a.report:
        lines = [f"# uMecari vs official CLI ({Path(a.model).name})", "",
                 f"- upstream commit: `{meta['build_info'].get('upstream_commit')}`",
                 f"- units compared: {n} (skipped {len(skipped)}, errors {len(errors)})",
                 f"- differences: {len(diffs)}, tolerated normalization merges: {len(tolerated)}", "",
                 "| metric | match |", "|---|---|"]
        lines += [f"| {m} | {per_metric[m]}/{n} |" for m in METRICS]
        lines += [f"| {m} (informational) | {per_metric[m]}/{n} |" for m in INFO_METRICS]
        lines += ["", "| category | all-match |", "|---|---|"]
        lines += [f"| {c} | {v['ok']}/{v['n']} |" for c, v in sorted(per_cat.items())]
        if errors:
            lines += ["", "## Errors", ""] + [f"- `{e['id']}`: {e['error']}" for e in errors[: a.max_examples]]
        if tolerated:
            lines += ["", f"## Tolerated: CLI tokens merged into one JSON token by normalization ({len(tolerated)})", "",
                      "The JSON API maps tokens onto the original text, so CLI tokens produced by one "
                      "indivisible normalization edit (e.g. `㈱` -> `(株)`) form one JSON token. "
                      "pron / accent / boundary are still compared strictly.", ""]
            for d in tolerated[: a.max_examples]:
                lines += [f"### {d['id']} ({d['category']})", f"- text: `{d['text']}`",
                          f"- cli: `{d['cli']}`", f"- umecari: `{d['umecari']}`", ""]
        if diffs:
            lines += ["", "## Differences (first examples)", ""]
            for d in diffs[: a.max_examples]:
                lines += [f"### {d['id']} ({d['category']})", f"- text: `{d['text']}`",
                          f"- failed: {', '.join(k for k, v in d['metrics'].items() if not v and k not in INFO_METRICS)}",
                          f"- cli: `{d['cli']}`", f"- umecari: `{d['umecari']}`", ""]
        Path(a.report).write_text("\n".join(lines) + "\n", encoding="utf-8")
    eng.close()
    return 0 if summary["all_match"] else 1


if __name__ == "__main__":
    sys.exit(main())
