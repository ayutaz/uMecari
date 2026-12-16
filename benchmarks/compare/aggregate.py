#!/usr/bin/env python3
"""Aggregate comparison-runner JSONs (common schema) into one JSON + Markdown table.

Usage: aggregate.py --out-dir <dir> [--runs <dir with *.json, searched recursively>]
                    [--runner-json <one common-schema JSON, e.g. a Unity player result>]...
                    [--umecari-json <UMecari.Benchmarks result>]... [--tag t] [--quick]

Input rows use the common runner schema of benchmarks/README.md ("umecari-runner/1").
Accepted aliases (normalized on load): latency_ms -> latency_us (x1000), model_load_ms -> init_ms.
Rows with "is_real_inference": false are rejected (MockBackend numbers are never reported).

When the same runner/model/threads appears several times (run_compare.sh --rounds, or several
--umecari-json files), the entry with the lowest wall-clock p50 is kept ("best of N rounds"):
on a shared machine interference only ever makes a run slower.
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import os
import platform
import re
import subprocess
import sys
from pathlib import Path

ORDER = ["native-c", "umecari-csharp", "umecari-csharp-raw", "python-ctypes", "python-ctypes-parse",
         "mecari-csharp", "dot-net-g2p"]


def sh(*cmd: str) -> str | None:
    try:
        return subprocess.check_output(cmd, stderr=subprocess.DEVNULL, timeout=10).decode().strip()
    except Exception:
        return None


def machine() -> dict:
    m = {"os": platform.platform(), "arch": platform.machine(), "logical_cpus": os.cpu_count(),
         "python": platform.python_version()}
    if sys.platform == "darwin":
        m.update(model=sh("sysctl", "-n", "hw.model"), cpu=sh("sysctl", "-n", "machdep.cpu.brand_string"),
                 memory_bytes=int(sh("sysctl", "-n", "hw.memsize") or 0),
                 os_version="macOS " + (sh("sw_vers", "-productVersion") or "?"))
    elif sys.platform.startswith("linux"):
        try:
            m["cpu"] = next(l.split(":", 1)[1].strip() for l in open("/proc/cpuinfo") if l.startswith("model name"))
        except Exception:
            pass
    if os.environ.get("GITHUB_ACTIONS") == "true":
        m["ci_runner"] = f"{os.environ.get('RUNNER_OS')}/{os.environ.get('RUNNER_ARCH')} {os.environ.get('ImageOS', '')}"
    if hasattr(os, "getloadavg"):
        m["loadavg_1m_at_aggregate"] = os.getloadavg()[0]
    return m


def platform_id() -> str:
    osn = {"darwin": "macos", "linux": "linux", "win32": "windows"}.get(sys.platform, sys.platform)
    arch = platform.machine().lower().replace("aarch64", "arm64").replace("amd64", "x64").replace("x86_64", "x64")
    return f"{osn}-{arch}"


def umecari_rows(path: str) -> list[dict]:
    """Convert a UMecari.Benchmarks result into common-schema rows."""
    run = json.loads(Path(path).read_text(encoding="utf-8"))
    rows = []
    for m in run.get("models", []):
        if m.get("skipped"):
            continue
        iso = m.get("isolated_memory")
        if iso:  # fresh child process per model (see UMecari.Benchmarks MemoryProbe)
            rss_before, rss_after = iso["before_init_kb"], iso["after_init_kb"]
        else:
            rss_before = m["memory_before_init"].get("ps_rss_kb") or m["memory_before_init"]["working_set_kb"]
            rss_after = m["memory_after_init"].get("ps_rss_kb") or m["memory_after_init"]["working_set_kb"]
        common = {
            "model": m["model"], "threads": 1, "corpus_sentences": run["options"]["corpus_sentences"],
            "iterations": run["options"]["iterations"], "warmup_passes": run["options"]["warmup_passes"],
            "measured_calls": m["measured_calls"], "file_read_ms": m["file_read_ms"], "init_ms": m["init_ms"],
            "first_call_ms": m.get("first_call_ms"),
            "rss_kb": {"before_init": rss_before, "after_init": rss_after},
            "runtime": run["machine"]["runtime"], "loadavg_1m": m.get("load_avg1m_before"),
        }
        rows.append(dict(common, runner="umecari-csharp", label="uMecari MecariAnalyzer.Analyze (C#, P/Invoke)",
                         output_scope="mecari-analysis (parsed MecariAnalysisResult with tokens/accent phrases)",
                         latency_us=m["latency_us"], cpu_us=m.get("cpu_us"),
                         throughput_sentences_per_s=m["single_thread_sentences_per_second"], errors=m["errors"]))
        if m.get("raw_json_latency_us"):
            lat = m["raw_json_latency_us"]
            rows.append(dict(common, runner="umecari-csharp-raw", label="uMecari IMecariEngineHandle.AnalyzeJson (C#, P/Invoke, no parse)",
                             output_scope="mecari-analysis (ABI v1 JSON string; no parsing)",
                             latency_us=lat, cpu_us=m.get("raw_json_cpu_us"),
                             throughput_sentences_per_s=1e6 / lat["mean"] if lat["mean"] else 0, errors=0))
    return rows


REQUIRED = ("runner", "model", "latency_us")


def normalize(row: dict, source: str) -> dict | None:
    """Bring a common-schema row (native-c, python-ctypes, Unity player runner, ...) into one shape."""
    r = dict(row)
    if r.get("is_real_inference") is False:
        print(f"aggregate: {source}: is_real_inference is false (not real Mecari inference); rejected", file=sys.stderr)
        return None
    if "latency_us" not in r and isinstance(r.get("latency_ms"), dict):
        r["latency_us"] = {k: v * 1000.0 for k, v in r["latency_ms"].items() if isinstance(v, (int, float))}
    if "init_ms" not in r and "model_load_ms" in r:
        r["init_ms"] = r["model_load_ms"]
    missing = [k for k in REQUIRED if k not in r]
    if missing:
        print(f"aggregate: {source}: missing {', '.join(missing)}; skipped", file=sys.stderr)
        return None
    r.setdefault("label", r["runner"])
    r.setdefault("output_scope", "mecari-analysis")
    r.setdefault("threads", 1)
    r.setdefault("errors", 0)
    return r


def is_unity(r: dict) -> bool:
    return str(r.get("runner", "")).startswith("unity-")


def scrub(text: str) -> str:
    """Remove machine-specific absolute paths (repo root, temp dirs, home) from reports."""
    root = str(Path(__file__).resolve().parents[2])
    text = text.replace(root, "<repo>")
    for tmp in filter(None, {os.environ.get("TMPDIR", "").rstrip("/"), "/private/tmp", "/tmp"}):
        text = re.sub(re.escape(tmp) + r"[^\s\"';,)]*", "<tmp>", text)
    return text.replace(os.path.expanduser("~"), "~")


def f(v, d=0) -> str:
    if v is None:
        return "-"
    return f"{v:,.{d}f}"


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--runs", help="directory of common-schema JSON files (searched recursively)")
    ap.add_argument("--runner-json", action="append", default=[], help="one common-schema JSON file (repeatable)")
    ap.add_argument("--out-dir", required=True)
    ap.add_argument("--umecari-json", action="append", default=[])
    ap.add_argument("--tag")
    ap.add_argument("--quick", action="store_true", help="mark the report as a quick smoke run (not benchmark results)")
    a = ap.parse_args()

    files = sorted(Path(a.runs).rglob("*.json")) if a.runs else []
    files += [Path(x) for x in a.runner_json]
    rows = []
    for p in files:
        try:
            doc = json.loads(p.read_text(encoding="utf-8"))
        except Exception as e:  # keep going; report the broken file
            print(f"aggregate: cannot read {p}: {e}", file=sys.stderr)
            continue
        for item in (doc if isinstance(doc, list) else [doc]):
            n = normalize(item, str(p))
            if n is not None:
                rows.append(n)
    for u in a.umecari_json:
        run = json.loads(Path(u).read_text(encoding="utf-8"))
        a.quick = a.quick or bool(run.get("options", {}).get("quick"))
        rows += umecari_rows(u)
    if not rows:
        print("aggregate: no results", file=sys.stderr)
        return 1

    # best of N rounds per (runner, model, threads)
    groups: dict = {}
    for r in rows:
        groups.setdefault((r["runner"], r.get("model"), r.get("threads", 1)), []).append(r)
    rows = []
    for g in groups.values():
        g.sort(key=lambda r: (r.get("latency_us") or {}).get("p50", float("inf")))
        best = dict(g[0])
        best["rounds"] = len(g)
        best["p50_all_rounds_us"] = [round((r.get("latency_us") or {}).get("p50", 0), 1) for r in g]
        rows.append(best)

    def key(r):
        base = r["runner"].split("-t")[0] if r["runner"].startswith("native-c-t") else r["runner"]
        return (r.get("model", ""), ORDER.index(base) if base in ORDER else 99, r.get("threads", 1))

    rows.sort(key=key)
    date = dt.datetime.now(dt.timezone.utc)
    stem = f"compare-{platform_id()}-{date:%Y%m%d}" + (f"-{a.tag}" if a.tag else "")
    out = Path(a.out_dir)
    out.mkdir(parents=True, exist_ok=True)
    doc = {"schema": "umecari-compare/1", "date_utc": date.strftime("%Y-%m-%dT%H:%M:%SZ"),
           "platform": platform_id(), "machine": machine(), "quick": a.quick, "results": rows}
    (out / f"{stem}.json").write_text(scrub(json.dumps(doc, indent=1, ensure_ascii=False)) + "\n", encoding="utf-8")

    md = [f"# Comparison ({platform_id()}, {doc['date_utc']})", ""]
    if a.quick:
        md += ["> **Quick smoke run**: checks that the runners work end to end. These are not benchmark results.", ""]
    mi = doc["machine"]
    md.append(f"Machine: {mi.get('model') or ''} {mi.get('cpu') or ''}, {mi.get('logical_cpus')} logical CPUs, "
              f"{mi.get('os_version') or mi.get('os')}. Same corpus for every runner; init excluded from latency; "
              "warm-up excluded; single thread unless `threads` > 1. Latency in µs (wall clock); "
              "CPU = per-thread CPU time of the call. "
              f"Each row is the best (lowest p50) of {max(r.get('rounds', 1) for r in rows)} round(s).")
    md.append("")
    unity = [r for r in rows if is_unity(r)]
    mecari = [r for r in rows if not is_unity(r) and not r["output_scope"].startswith("g2p")]
    other = [r for r in rows if not is_unity(r) and r["output_scope"].startswith("g2p")]
    hdr = ("| Model | Runner | Threads | Init (ms) | p50 | p95 | p99 | mean | CPU p50 | sent/s | RSS after init (MiB) | RSS Δ init (MiB) | errors |\n"
           "|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|")
    def line(r):
        lat = r.get("latency_us") or {}
        cpu = r.get("cpu_us") or {}
        rss = (r.get("rss_kb") or {}).get("after_init")
        rss0 = (r.get("rss_kb") or {}).get("before_init")
        drss = (rss - rss0) / 1024 if rss and rss0 else None
        return (f"| {r.get('model','-')} | {r['label']} | {r.get('threads',1)} | {f(r.get('init_ms'),1)} | {f(lat.get('p50'))} | "
                f"{f(lat.get('p95'))} | {f(lat.get('p99'))} | {f(lat.get('mean'))} | {f(cpu.get('p50'))} | "
                f"{f(r.get('throughput_sentences_per_s'))} | {f(rss/1024 if rss else None,1)} | {f(drss,1)} | {r.get('errors',0)} |")
    if mecari:
        md += ["## Mecari analysis (same task)", "", hdr] + [line(r) for r in mecari] + [""]
    if unity:
        # Unity player runners measure on their own device; the machine line above does not apply.
        md += ["## Unity players", "",
               "Measured inside a Unity player on the platform given in each row (not on the machine above). "
               "Latency in µs (wall clock).", "",
               "| Model | Runner | Platform | Unity | Scripting backend | Init (ms) | First call (ms) | p50 | p95 | p99 | mean | calls | errors |",
               "|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|"]
        for r in unity:
            lat = r.get("latency_us") or {}
            md.append(f"| {r.get('model','-')} | {r['runner']} | {r.get('platform','-')} | {r.get('unity_version','-')} | "
                      f"{r.get('scripting_backend','-')} | {f(r.get('init_ms'),1)} | {f(r.get('first_call_ms'),1)} | "
                      f"{f(lat.get('p50'))} | {f(lat.get('p95'))} | {f(lat.get('p99'))} | {f(lat.get('mean'))} | "
                      f"{r.get('measured_calls','-')} | {r.get('errors',0)} |")
        md.append("")
    if other:
        md += ["## Different output scope (not directly comparable)", "",
               "dot-net-g2p is a dictionary-based (naist-jdic) Japanese G2P; it produces phonemes, not Mecari tokens/readings/accents. "
               "Listed for order-of-magnitude context only.", "", hdr] + [line(r) for r in other] + [""]
    loads = [r.get("loadavg_1m") for r in rows if r.get("loadavg_1m") is not None]
    if loads:
        md.append(f"1-minute load average during runs: {min(loads):.1f}–{max(loads):.1f} "
                  f"(machine has {mi.get('logical_cpus')} logical CPUs).")
        md.append("")
    seen = set()
    for r in rows:
        n = r.get("notes")
        if not n or (r["runner"], n.split(";")[0][:60]) in seen:
            continue
        seen.add((r["runner"], n.split(";")[0][:60]))
        md.append(f"- **{r['runner']}** ({r.get('model','-')}): {n}")
    (out / f"{stem}.md").write_text(scrub("\n".join(md)) + "\n", encoding="utf-8")
    print(out / f"{stem}.md")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
