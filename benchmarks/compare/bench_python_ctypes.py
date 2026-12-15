#!/usr/bin/env python3
"""Benchmark of the mecari_capi C ABI called from Python through ctypes.

This is NOT pymecari (its Python binding is not released yet). It uses
uMecari's minimal ctypes binding (scripts/compat/mecari_ctypes.py) over the
same native library, so it measures "C ABI + ctypes call + UTF-8 encode/decode"
and, with --parse, also json.loads of the result.

Writes one JSON result in the common runner schema (see benchmarks/README.md).
"""
from __future__ import annotations

import argparse
import ctypes
import json
import os
import platform
import resource
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "compat"))
import mecari_ctypes  # noqa: E402


def load_lp(path: str) -> list[str]:
    data = Path(path).read_bytes()
    out, p = [], 0
    while p < len(data):
        eol = data.index(b"\n", p)
        n = int(data[p:eol].rsplit(b"\t", 1)[1])
        p = eol + 1
        out.append(data[p:p + n].decode("utf-8"))
        p += n + 1
    return out


def prefer_performance_cores() -> None:
    """macOS: QoS user-interactive for this thread (prefer P-cores); no-op elsewhere."""
    if sys.platform == "darwin":
        try:
            ctypes.CDLL(None).pthread_set_qos_class_self_np(0x21, 0)
        except Exception:
            pass


def rss_kb() -> int:
    """Current RSS in KiB (macOS: `ps`, Linux: /proc)."""
    try:
        if sys.platform.startswith("linux"):
            with open("/proc/self/statm") as f:
                return int(f.read().split()[1]) * (os.sysconf("SC_PAGE_SIZE") // 1024)
        import subprocess
        return int(subprocess.check_output(["ps", "-o", "rss=", "-p", str(os.getpid())]).strip())
    except Exception:
        return 0


def pct(v: list[float], q: float) -> float:
    if not v:
        return 0.0
    import math
    rank = max(1, min(len(v), math.ceil(q / 100 * len(v))))
    return v[rank - 1]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--lib", required=True)
    ap.add_argument("--model", required=True)
    ap.add_argument("--name", default="unknown")
    ap.add_argument("--corpus", required=True, help="length-prefixed corpus (.lp)")
    ap.add_argument("--out", required=True)
    ap.add_argument("--iterations", type=int, default=5)
    ap.add_argument("--warmup", type=int, default=1)
    ap.add_argument("--parse", action="store_true", help="also json.loads each result")
    a = ap.parse_args()

    prefer_performance_cores()
    texts = load_lp(a.corpus)
    lib = mecari_ctypes.Lib(a.lib)
    rss0 = rss_kb()
    t0 = time.perf_counter()
    model = Path(a.model).read_bytes()
    t1 = time.perf_counter()
    eng = mecari_ctypes.Engine(lib, model)
    t2 = time.perf_counter()
    del model
    rss1 = rss_kb()

    call = eng.analyze if a.parse else eng.analyze_raw
    for _ in range(a.warmup):
        for t in texts:
            call(t)

    lat, cpu, errors = [], [], 0
    load = os.getloadavg()[0] if hasattr(os, "getloadavg") else 0.0
    pc, tc = time.perf_counter, time.thread_time
    r0 = pc()
    for _ in range(a.iterations):
        for t in texts:
            c0 = tc()
            s = pc()
            try:
                call(t)
            except mecari_ctypes.MecariError:
                errors += 1
            e = pc()
            cpu.append((tc() - c0) * 1e6)
            lat.append((e - s) * 1e6)
    r1 = pc()
    rss2 = rss_kb()
    eng.close()

    lat_s, cpu_s = sorted(lat), sorted(cpu)
    res = {
        "runner": "python-ctypes" + ("-parse" if a.parse else ""),
        "label": f"C ABI via Python ctypes, {'+ json.loads' if a.parse else 'raw JSON'} (CPython {platform.python_version()}; not pymecari)",
        "output_scope": "mecari-analysis (ABI v1 JSON " + ("parsed with json.loads)" if a.parse else "string, not parsed)"),
        "model": a.name,
        "threads": 1,
        "corpus_sentences": len(texts),
        "iterations": a.iterations,
        "warmup_passes": a.warmup,
        "measured_calls": len(lat),
        "file_read_ms": (t1 - t0) * 1e3,
        "init_ms": (t2 - t1) * 1e3,
        "latency_us": {"p50": pct(lat_s, 50), "p95": pct(lat_s, 95), "p99": pct(lat_s, 99),
                       "mean": sum(lat) / len(lat), "min": lat_s[0], "max": lat_s[-1]},
        "cpu_us": {"p50": pct(cpu_s, 50), "p95": pct(cpu_s, 95), "p99": pct(cpu_s, 99),
                   "mean": sum(cpu) / len(cpu)},
        "throughput_sentences_per_s": len(lat) / (r1 - r0),
        "loadavg_1m": load,
        "rss_kb": {"before_init": rss0, "after_init": rss1, "after_run": rss2},
        "errors": errors,
        "runtime": f"CPython {platform.python_version()} ({platform.machine()})",
        "notes": "same native library as native-c; adds ctypes marshalling + UTF-8 encode/decode",
    }
    Path(a.out).write_text(json.dumps(res, indent=1) + "\n", encoding="utf-8")
    print(f"[{res['runner']}] {a.name} p50={res['latency_us']['p50']:.1f}us "
          f"thr={res['throughput_sentences_per_s']:.1f}/s", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
