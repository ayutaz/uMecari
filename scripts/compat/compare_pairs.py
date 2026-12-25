"""Compare engines and releases on the same inputs in separate processes. No golden writes."""
import argparse
from base64 import b64decode
from collections import Counter
import hashlib
import json
from pathlib import Path
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mecari_ctypes import Lib, Engine

NAMES = ("readings", "readings_pitch", "prons", "prons_pitch", "tenji")


def run(a):
    library = Lib(str(a.library.resolve()))
    meta = dict(sha256=sha(a.library), info=library.build_info(), models={})
    with (a.out / f"{a.key}.jsonl").open("x", encoding="utf8") as output:
        for name in NAMES:
            source, = a.models.glob("mecari_" + name + ".bin*")
            digest = sha(source)
            if digest + "  " + source.name not in (a.models / "SHA256SUMS.txt").read_text().splitlines():
                raise ValueError(source)
            engine = Engine(library, source.read_bytes())
            try:
                meta["models"][name] = dict(sha256=digest, info=engine.info())
                for line in (a.reference / (name + ".tsv")).read_text().splitlines():
                    key, input64, _, _ = line.split("\t")
                    text = b64decode(input64).decode()
                    raw = engine.analyze_raw(text)
                    output.write(json.dumps([name, key, text, raw], ensure_ascii=False) + "\n")
            finally:
                engine.close()
    (a.out / (a.key + ".json")).write_text(json.dumps(meta, indent=2), encoding="utf8")


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def compare(folder, old, new):
    counts = Counter()
    with (folder / (old + "-" + new + ".jsonl")).open("x", encoding="utf8") as changes:
        def lines(k):
            with (folder / f"{k}.jsonl").open(encoding="utf8") as file:
                for line in file:
                    yield json.loads(line)
        for first, second in zip(lines(old), lines(new), strict=True):
            if first[:3] != second[:3]:
                raise ValueError("input mismatch")
            counts["total"] += 1
            if first[3] != second[3]:
                counts[first[0]] += 1
                x, y = json.loads(first[3]), json.loads(second[3])
                fields = [k for k in sorted(x.keys() | y.keys()) if x.get(k) != y.get(k)]
                changes.write(json.dumps(dict(model=first[0], id=first[1], text=first[2], fields=fields,
                    before=x, after=y, status="needs-review"), ensure_ascii=False) + "\n")
    if counts["total"] < len(NAMES) * 413:
        raise ValueError("incomplete coverage")
    print(old, new, dict(counts), flush=True)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    for field in ("out", "reference", "library", "models"):
        cli.add_argument("--" + field, type=Path, required=field in ("out", "reference"))
    cli.add_argument("--key")
    cli.add_argument("--pair", nargs=3, action="append", metavar=("ID", "LIB", "MODELS"))
    args = cli.parse_args()
    if args.key:
        run(args)
    else:
        args.out.mkdir(parents=True)
        if len(args.pair or []) < 2:
            raise ValueError("need two or more --pair arguments")
        previous = None
        for key, library, models in args.pair:
            if not key.isalnum():
                raise ValueError(key)
            subprocess.run([sys.executable, "-IB", __file__, "--key", key, "--library", library, "--models",
                            models, "--reference", args.reference, "--out", args.out], check=True)
            if previous:
                compare(args.out, previous, key)
            previous = key
