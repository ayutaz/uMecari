"""Offline C vs isolated Python wheel comparison. Writes local references, never replaces golden."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import corpus
from mecari_ctypes import Engine, Lib

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def b64(value):
    return base64.b64encode(value.encode("utf8")).decode("ascii")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("wheel", type=Path, help="isolated extracted wheel root")
    ap.add_argument("models", type=Path)
    ap.add_argument("out", type=Path)
    ap.add_argument("--revision", choices=["v0.4.0", "4c65e4b", "e7354d1"], required=True)
    args = ap.parse_args()
    args.out.mkdir(parents=True)
    old = args.revision == "v0.4.0"
    pin = json.loads((ROOT / "scripts/ci/upstream.json").read_text())[args.revision]
    sys.path.insert(0, str(args.wheel.resolve()))
    os.environ.pop("PYMECARI_NATIVE_LIB", None)
    import pymecari
    from pymecari import _native
    path = Path(_native.load_library()._name).resolve()
    lib = Lib(str(path))
    info = lib.build_info()
    if (not path.is_relative_to(args.wheel.resolve()) or
            not Path(pymecari.__file__).resolve().is_relative_to(args.wheel.resolve()) or
            info != _native.build_info() or info["upstream_commit"] != pin["google"]):
        raise ValueError("wrong import or library")
    if _native.load_library().mecari_capi_abi_minor_version() != pin["minor"]:
        raise ValueError("unexpected native ABI minor")
    meta = dict(path=str(path), dll_sha=sha(path), module=pymecari.__file__, info=info,
                python=sys.version, models={})
    sums = (args.models / "SHA256SUMS.txt").read_text()
    cases = corpus.load(ROOT / "tests/golden/test_sentences.tsv")
    inputs = [(case.id, case.text) for case in cases]
    inputs.extend((f"extra-{i}", text) for i, text in enumerate([
        "東京の23区", "東京へ行く", "平成", "五", "十九", "三百五十五", "二〇二六", "〇三",
        "3000本", "3千3百円", "一万円", "12.5%", "1/3", "12:34", "東京  駅 ", "😀今日、本を読む",
        "一万一千円", "NISAを始める。", "3泊します。", "3階へ行く。", "この坂は急だ。", "荷物が重すぎる。"]))
    failures = []
    for name in ["readings", "readings_pitch", "prons", "prons_pitch", "tenji"]:
        model = args.models / ("mecari_" + name + (".bin.xz" if old else ".bin"))
        digest = sha(model)
        if digest + "  " + model.name not in sums:
            raise ValueError(model)
        engine = Engine(lib, model.read_bytes())
        meta["models"][name] = dict(file=str(model.resolve()), sha=digest, info=engine.info())
        analyzer = pymecari.Analyzer(model=name, model_path=model.resolve(), offline=True)
        try:
            with (args.out / (name + ".tsv")).open("x", encoding="ascii", newline="\n") as out:
                for key, text in inputs:
                    try:
                        raw = engine.analyze_raw(text)
                        value = analyzer.analyze(text)
                        if json.loads(raw)["normalized_text"] != value.normalized_text:
                            raise ValueError("normalization")
                        out.write("\t".join([key, b64(text), b64(raw), b64(value.pron)]) + "\n")
                    except Exception as e:
                        failures.append((name, key, type(e).__name__, str(e)[:120]))
        finally:
            analyzer.close()
            engine.close()
    meta.update(inputs=len(inputs), failures=failures)
    (args.out / "metadata.json").write_text(json.dumps(meta, indent=2), encoding="utf8")
    print(len(inputs), "inputs x 5 models,", len(failures), "failures")
    if failures:
        print(failures[:2])
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
