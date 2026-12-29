#!/usr/bin/env python3
"""Helpers of .github/workflows/player-run.yml (Unity players from a draft release, run headless).

Standard library only; run with `python3 -I`. Every command prints GitHub `::error::` lines and
exits 1 on failure.

  plan --names-file F [--assets A,B]   matrix JSON (stdout) for the player zips to run
  extract ZIP DEST                     safe unzip (no absolute paths / `..` / links; keeps unix
                                       modes); fails if the zip contains a model file
  native-info PLAYER_DIR OS OUT_JSON   sha256 + mecari_build_info() of the native library bundled
                                       in the player (via scripts/compat/mecari_ctypes.py)
  check-smoke SMOKE_JSON --model M --os O --backend B --unity U [--case default|temperature]
                                       pass / fail of the smoke report written by the player
                                       (-umecariSmoke ... -umecariOut, Assets/Demo/Scripts/MecariSmokeRunner.cs)
  bench-summary BENCH_JSON             Markdown lines for the job summary (bench.json must parse)
  summary [SMOKE_JSON]                 Markdown job summary of one run (inputs from the environment)
  self-test                            negative controls of the checks above (local only)

Asset naming (see scripts/ci/stage_player.sh):
  umecari-player-<os>-<backend>-<unity>.zip
  os: linux-x86_64 | windows-x64, backend: mono | il2cpp, unity: 6000.x.yfz (e.g. 6000.3.19f1)
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import stat
import sys
import zipfile
from pathlib import Path, PurePosixPath

ASSET_RE = re.compile(
    r"^umecari-player-(?P<os>linux-x86_64|windows-x64)-(?P<backend>mono|il2cpp)"
    r"-(?P<unity>6000\.[0-9]{1,2}\.[0-9]{1,3}[abfp][0-9]{1,3})\.zip$"
)
RUNNERS = {"linux-x86_64": "ubuntu-24.04", "windows-x64": "windows-2022"}
PLATFORMS = {"linux-x86_64": "LinuxPlayer", "windows-x64": "WindowsPlayer", "macos-arm64": "OSXPlayer",
             "android-arm64": "Android", "ios-simulator-arm64": "IPhonePlayer", "ios-arm64": "IPhonePlayer"}
SCRIPTING = {"mono": "Mono", "il2cpp": "IL2CPP"}
LIB_NAMES = {"linux-x86_64": "libmecari_capi.so", "windows-x64": "mecari_capi.dll"}
MODEL_RE = re.compile(r"(\.bin|\.bin\.xz)$|^mecari_.*\.bin", re.IGNORECASE)

TEXT = "今日はいい天気ですね。"  # MecariSmokeRunner.DefaultText (the workflow passes no -umecariText)
# Pin b481dc9, models-20261212. Check each explicit model without changing what is downloaded.
PITCH = [("今日は", 1, "HLL"), ("いい", 1, "HL"), ("天気ですね", 1, "HLLLLL")]
PHRASE_PRONS = {
    "readings_pitch": ["きょうは", "いい", "てんきですね"],
    "prons_pitch": ["きょーわ", "いー", "てんきですね"],
}
# Independent input number-004 in tests/golden/prons_pitch.jsonl exercises
# the Windows EntryDecoder regression. Do not accept it for a default smoke.
COLD = "今朝の気温は-5度まで下がった。"
COLD_PITCH = [("今朝の", 1, "HLL"), ("気温は", 0, "LHHH"), ("-", 0, "LHHH"),
              ("5度まで", 1, "HLLL"), ("下がった", 2, "LHLL")]
COLD_PRONS = ["けさの", "きおんわ", "まいなす", "ごどまで", "さがった"]
EXPECTED = {
    "readings": ("きょうはいいてんきですね", []),
    "readings_pitch": ("きょうはいいてんきですね", PITCH),
    "prons": ("きょーわいーてんきですね", []),
    "prons_pitch": ("きょーわいーてんきですね", PITCH),
    "tenji": ("きょーわいいてんきですね", []),
}


def err(msg: str) -> None:
    print("::error::" + msg.replace("\n", " "), flush=True)


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


# ---------------------------------------------------------------- plan
def plan(names: list[str], assets: str) -> tuple[list[dict], list[str]]:
    errors: list[str] = []
    names = [n.strip() for n in names if n.strip()]
    if assets.strip():
        wanted = []
        for a in assets.split(","):
            a = a.strip()
            if not a:
                continue
            if not ASSET_RE.match(a):
                errors.append(f"asset name {a!r} does not match umecari-player-<linux-x86_64|windows-x64>-<mono|il2cpp>-<6000.x.yfz>.zip")
            elif a not in names:
                errors.append(f"asset {a!r} is not attached to the release")
            elif a not in wanted:
                wanted.append(a)
    else:
        wanted = []
        for n in names:
            if not n.startswith("umecari-player-"):
                continue  # SHA256SUMS and anything else that is not a player
            if ASSET_RE.match(n):
                wanted.append(n)
            else:
                errors.append(f"release asset {n!r} looks like a player but does not match the naming convention (only linux-x86_64 / windows-x64, mono / il2cpp, Unity 6000.x)")
    if not errors and not wanted:
        errors.append("no player asset to run (expected umecari-player-<os>-<backend>-<unity>.zip)")
    include = []
    for a in wanted:
        m = ASSET_RE.match(a)
        assert m
        include.append({
            "asset": a,
            "os": m["os"],
            "backend": m["backend"],
            "unity": m["unity"],
            "runner": RUNNERS[m["os"]],
        })
    return include, errors


def cmd_plan(args: list[str]) -> int:
    names_file, assets = None, ""
    it = iter(args)
    for a in it:
        if a == "--names-file":
            names_file = next(it)
        elif a == "--assets":
            assets = next(it)
        else:
            err(f"plan: unknown argument {a}")
            return 1
    if not names_file:
        err("plan: --names-file is required")
        return 1
    include, errors = plan(Path(names_file).read_text(encoding="utf-8").splitlines(), assets)
    for e in errors:
        err(e)
    if errors:
        return 1
    print(json.dumps(include, separators=(",", ":")))
    return 0


# ---------------------------------------------------------------- extract
def extract(zip_path: Path, dest: Path) -> list[str]:
    errors: list[str] = []
    dest.mkdir(parents=True, exist_ok=True)
    root = dest.resolve()
    with zipfile.ZipFile(zip_path) as z:
        infos = z.infolist()
        for i in infos:
            p = PurePosixPath(i.filename.replace("\\", "/"))
            if p.is_absolute() or ".." in p.parts or (p.parts and ":" in p.parts[0]):
                errors.append(f"unsafe path in zip: {i.filename!r}")
            mode = i.external_attr >> 16
            if stat.S_ISLNK(mode):
                errors.append(f"symbolic link in zip: {i.filename!r}")
            if not i.is_dir() and MODEL_RE.search(p.name):
                errors.append(f"model file in the player zip: {i.filename!r} (models must never be uploaded; the workflow downloads the model itself)")
        if errors:
            return errors
        for i in infos:
            target = (root / i.filename).resolve()
            if root != target and root not in target.parents:
                errors.append(f"unsafe path in zip: {i.filename!r}")
                return errors
            if i.is_dir():
                target.mkdir(parents=True, exist_ok=True)
                continue
            target.parent.mkdir(parents=True, exist_ok=True)
            with z.open(i) as src, target.open("wb") as out:
                while True:
                    chunk = src.read(1 << 20)
                    if not chunk:
                        break
                    out.write(chunk)
            mode = (i.external_attr >> 16) & 0o777
            if mode and os.name == "posix":
                os.chmod(target, mode | stat.S_IRUSR | stat.S_IWUSR)
    return errors


def cmd_extract(args: list[str]) -> int:
    if len(args) != 2:
        err("usage: extract ZIP DEST")
        return 1
    try:
        errors = extract(Path(args[0]), Path(args[1]))
    except zipfile.BadZipFile as e:
        errors = [f"not a valid zip: {e}"]
    for e in errors:
        err(e)
    if not errors:
        dest = Path(args[1])
        shown = sorted(str(p.relative_to(dest)).replace("\\", "/") for p in dest.glob("*")) + \
            sorted(str(p.relative_to(dest)).replace("\\", "/") for p in dest.glob("*/*"))
        print("extracted (two levels):")
        print("\n".join("  " + s for s in sorted(shown)[:80]))
    return 1 if errors else 0


# ---------------------------------------------------------------- native-info
def cmd_native_info(args: list[str]) -> int:
    if len(args) != 3:
        err("usage: native-info PLAYER_DIR OS OUT_JSON")
        return 1
    player, os_label, out = Path(args[0]), args[1], Path(args[2])
    if os_label not in LIB_NAMES:
        err(f"unknown os {os_label!r}")
        return 1
    libs = sorted(p for p in player.rglob(LIB_NAMES[os_label]) if p.is_file())
    if len(libs) != 1:
        err(f"expected exactly one {LIB_NAMES[os_label]} in the player, found {len(libs)}: {[str(p) for p in libs]}")
        return 1
    lib = libs[0]
    info: dict = {"path": str(lib.relative_to(player)).replace("\\", "/"), "size": lib.stat().st_size, "sha256": sha256(lib)}
    sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "compat"))
    try:
        from mecari_ctypes import Lib  # noqa: E402

        info["buildInfo"] = Lib(str(lib.resolve())).build_info()
    except Exception as e:  # reported, not fatal: the player run below is the real check
        info["buildInfo"] = None
        info["buildInfoError"] = f"{type(e).__name__}: {e}"
        print(f"::warning::could not read mecari_build_info from {lib}: {e}")
    out.write_text(json.dumps(info, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(info, ensure_ascii=False, indent=2))
    return 0


# ---------------------------------------------------------------- check-smoke
def check_smoke(r: object, model: str, os_label: str, backend: str, unity: str, *, cold: bool = False) -> list[str]:
    if not isinstance(r, dict):
        return ["report is not a JSON object"]
    e: list[str] = []
    if r.get("ok") is not True:
        e.append(f"ok != true (error: {r.get('error')!r})")
    if r.get("isRealInference") is not True:
        e.append("isRealInference != true")
    if r.get("backend") != "native":
        e.append(f"backend {r.get('backend')!r} != 'native'")
    if r.get("abiVersion") != 1:
        e.append(f"abiVersion {r.get('abiVersion')!r} != 1")
    if r.get("unityVersion") != unity:
        e.append(f"unityVersion {r.get('unityVersion')!r} != {unity!r} (asset name)")
    if os_label not in PLATFORMS or r.get("platform") != PLATFORMS.get(os_label):
        e.append(f"platform {r.get('platform')!r} != {PLATFORMS.get(os_label)!r}")
    if backend not in SCRIPTING or r.get("scriptingBackend") != SCRIPTING.get(backend):
        e.append(f"scriptingBackend {r.get('scriptingBackend')!r} != {SCRIPTING.get(backend)!r} (asset name)")
    text = COLD if cold else TEXT
    if cold and model != "prons_pitch":
        e.append("temperature regression requires prons_pitch")
    if r.get("text") != text:
        e.append(f"text {r.get('text')!r} != {text!r}")
    tokens = r.get("tokens")
    if not isinstance(tokens, list) or not tokens:
        e.append("no tokens")
        tokens = []
    if not cold and not any(isinstance(t, dict) and t.get("surface") == "天気" for t in tokens):
        e.append("token 天気 missing")
    if not cold and "テンキ" not in str(r.get("reading", "")):
        e.append(f"reading {r.get('reading')!r} does not contain テンキ")
    if r.get("model") != model or model not in EXPECTED:
        e.append("wrong model")
    cursor = 0
    for token in tokens:
        if not isinstance(token, dict) or not isinstance(token.get("surface"), str):
            e.append("invalid token")
            break
        start, end = token.get("start"), token.get("end")
        if (type(start) is not int or type(end) is not int or start != cursor or not start < end <= len(text)
                or text[start:end] != token["surface"]
                or token.get("utf8Start") != len(text[:start].encode())
                or token.get("utf8End") != len(text[:end].encode())):
            e.append("wrong token coordinates")
            break
        cursor = end
    if cursor != len(text):
        e.append("incomplete token coverage")
    exp = ("".join(COLD_PRONS), COLD_PITCH) if cold else EXPECTED.get(model)
    pronunciations = COLD_PRONS if cold else PHRASE_PRONS.get(model, [])
    if exp:
        pronunciation, expected_phrases = exp
        if r.get("pronunciation") != pronunciation:
            e.append(f"pronunciation {r.get('pronunciation')!r} != {pronunciation!r}")
        phrases = r.get("accentPhrases")
        got = []
        if not isinstance(phrases, list):
            e.append("missing accent phrase list")
        else:
            for index, p in enumerate(phrases):
                if not isinstance(p, dict) or type(p.get("accentType")) is not int:
                    e.append("invalid accent phrase")
                    break
                if (index >= len(pronunciations) or p.get("pronunciation") != pronunciations[index]
                        or type(p.get("moraCount")) is not int or p["moraCount"] != len(expected_phrases[index][2])):
                    e.append(f"wrong pronunciation or mora count in phrase {index}")
                got.append((str(p.get("text", "")).rstrip("。"), p.get("accentType"), p.get("pitch")))
        if got != expected_phrases:
            e.append(f"accent phrases {got!r} != {expected_phrases!r}")
    return e


def cmd_check_smoke(args: list[str]) -> int:
    path, opts = None, {"--model": "", "--os": "", "--backend": "", "--unity": "", "--case": "default"}
    it = iter(args)
    for a in it:
        if a in opts:
            opts[a] = next(it)
        elif path is None:
            path = a
        else:
            err(f"check-smoke: unexpected argument {a}")
            return 1
    if not path or not all(opts.values()):
        err("usage: check-smoke SMOKE_JSON --model M --os O --backend B --unity U [--case default|temperature]")
        return 1
    if opts["--case"] not in ("default", "temperature"):
        err("unknown smoke case")
        return 1
    if opts["--model"] not in EXPECTED:
        err(f"unknown model {opts['--model']!r}")
        return 1
    p = Path(path)
    if not p.is_file() or p.stat().st_size == 0:
        err(f"smoke report {path} missing or empty (the player did not write it)")
        return 1
    try:
        r = json.loads(p.read_text(encoding="utf-8-sig"))
    except ValueError as ex:
        err(f"smoke report is not valid JSON: {ex}")
        return 1
    errors = check_smoke(r, opts["--model"], opts["--os"], opts["--backend"], opts["--unity"],
                         cold=opts["--case"] == "temperature")
    for x in errors:
        err("smoke: " + x)
    if not errors:
        print(f"smoke report PASS: {r.get('text')} -> {r.get('pronunciation')} ({r.get('elapsedMs')} ms)")
    return 1 if errors else 0


# ---------------------------------------------------------------- bench-summary
def cmd_bench_summary(args: list[str]) -> int:
    if len(args) != 1:
        err("usage: bench-summary BENCH_JSON")
        return 1
    p = Path(args[0])
    if not p.is_file() or p.stat().st_size == 0:
        err(f"bench report {p} missing or empty (the player did not write it)")
        return 1
    try:
        b = json.loads(p.read_text(encoding="utf-8-sig"))
    except ValueError as ex:
        err(f"bench report is not valid JSON: {ex}")
        return 1
    if not isinstance(b, dict):
        err("bench report is not a JSON object")
        return 1
    if b.get("ok") is False:
        err(f"bench report says ok=false: {b.get('error')!r}")
        return 1
    print("| Field | Value |")
    print("|---|---|")
    shown = 0
    for k, v in b.items():
        if isinstance(v, (int, float, str, bool)) or v is None:
            print(f"| `{k}` | {json.dumps(v, ensure_ascii=False)} |")
            shown += 1
        elif isinstance(v, dict):
            for k2, v2 in v.items():
                if isinstance(v2, (int, float, str, bool)) or v2 is None:
                    print(f"| `{k}.{k2}` | {json.dumps(v2, ensure_ascii=False)} |")
                    shown += 1
        if shown >= 40:
            print("| … | see the bench.json artifact |")
            break
    return 0


# ---------------------------------------------------------------- summary
def cmd_summary(args: list[str]) -> int:
    """Markdown job summary of one player run. Inputs come from the environment (set by the
    workflow); reads out/smoke.json and out/bench-summary.md when they exist. Never fails."""
    env = os.environ.get
    smoke_path = Path(args[0]) if args else Path("out/smoke.json")
    try:
        r = json.loads(smoke_path.read_text(encoding="utf-8-sig"))
        if not isinstance(r, dict):
            r = {}
    except (OSError, ValueError):
        r = {}
    bi = next((r[k] for k in r if "buildinfo" in k.lower()), None)
    bench = env("BENCH") == "true"
    run_ok = env("RUN_OUTCOME") == "success"
    passed = run_ok and env("SMOKE_OUTCOME") == "success" and (not bench or env("BENCH_OUTCOME") == "success")
    if passed:
        result = "PASS"
    else:
        result = (f"FAIL (player: {env('RUN_OUTCOME') or 'not run'}, exit {env('EXIT_CODE') or 'n/a'}; "
                  f"smoke check: {env('SMOKE_OUTCOME') or 'not run'}"
                  + (f"; bench: {env('BENCH_OUTCOME') or 'not run'}" if bench else "") + ")")

    def v(x: object) -> str:
        if isinstance(x, bool):
            return "true" if x else "false"
        return "-" if x is None or x == "" else str(x).replace("|", "\\|")

    image = f"{env('RUNNER_LABEL') or '?'} ({env('ImageOS') or '?'} {env('ImageVersion') or '?'})"
    lines = [
        f"### {env('ASSET')}: {result}",
        "",
        "| | |",
        "|---|---|",
        f"| OS / runner image | {env('OS_LABEL')} on {image} |",
        f"| Unity / backend (asset name) | {env('UNITY')} / {env('BACKEND')} |",
        f"| Unity / platform / backend (player report) | {v(r.get('unityVersion'))} / {v(r.get('platform'))} / {v(r.get('scriptingBackend'))} |",
        f"| Zip | sha256 `{v(env('ZIP_SHA256'))}`, {env('CHECKSUM') or 'not downloaded'} |",
        f"| Native library in the player (mecari_build_info) | `{v(env('BUILD_INFO'))}` |",
        f"| Native build info in the player report | `{v(json.dumps(bi, ensure_ascii=False, separators=(',', ':')) if bi else None)}` |",
        f"| Model | {env('MODEL')} ({env('MODEL_RELEASE')}) |",
        f"| {TEXT} | {v(r.get('pronunciation'))} (backend {v(r.get('backend'))}, isRealInference {v(r.get('isRealInference'))}, "
        f"{v(r.get('elapsedMs'))} ms: a single call on a shared CI VM, not a benchmark) |",
        "",
    ]
    if bench:
        lines += [
            f"#### Benchmark ({env('BENCH_ITERATIONS')} iterations, warmup 1, corpus tests/golden/test_sentences.tsv)",
            "",
            "> GitHub-hosted runner (shared VM): these numbers are noisy and are NOT formal benchmark results.",
            "",
        ]
        bs = Path("out/bench-summary.md")
        lines.append(bs.read_text(encoding="utf-8") if bs.is_file() and bs.stat().st_size else
                     f"no benchmark report ({env('BENCH_OUTCOME') or 'not run'})")
        lines.append("")
    print("\n".join(lines))
    return 0


# ---------------------------------------------------------------- self-test
def cmd_self_test(_: list[str]) -> int:
    import tempfile

    fails = 0

    def expect(cond: bool, what: str) -> None:
        nonlocal fails
        print(("ok   " if cond else "FAIL ") + what)
        fails += 0 if cond else 1

    names = ["umecari-player-linux-x86_64-mono-6000.3.19f1.zip", "umecari-player-windows-x64-il2cpp-6000.3.19f1.zip", "SHA256SUMS"]
    inc, e = plan(names, "")
    expect(not e and [i["runner"] for i in inc] == ["ubuntu-24.04", "windows-2022"], "plan: all players, runners mapped")
    expect(bool(plan(names + ["umecari-player-macos-arm64-mono-6000.3.19f1.zip"], "")[1]), "plan: macOS player rejected")
    expect(bool(plan(names, "umecari-player-linux-x86_64-mono-6000.0.87f1.zip")[1]), "plan: asset not in release rejected")
    expect(bool(plan(names, "../x.zip")[1]), "plan: bad name rejected")
    expect(bool(plan(["SHA256SUMS"], "")[1]), "plan: nothing to run is an error")
    inc, e = plan(names, " umecari-player-windows-x64-il2cpp-6000.3.19f1.zip ,umecari-player-windows-x64-il2cpp-6000.3.19f1.zip")
    expect(not e and len(inc) == 1, "plan: explicit list, trimmed and de-duplicated")

    good = {
        "ok": True, "error": None, "unityVersion": "6000.3.19f1", "platform": "LinuxPlayer", "scriptingBackend": "Mono",
        "backend": "native", "isRealInference": True, "abiVersion": 1, "model": "prons_pitch", "text": TEXT,
        "pronunciation": "きょーわいーてんきですね", "reading": "キョーワイーテンキデスネ",
        "tokens": [{"surface": TEXT[a:b], "start": a, "end": b, "utf8Start": a * 3, "utf8End": b * 3}
                   for a, b in [(0, 2), (2, 3), (3, 5), (5, 7), (7, 9), (9, 10), (10, 11)]],
        "accentPhrases": [{"text": "今日は", "accentType": 1, "pitch": "HLL"}, {"text": "いい", "accentType": 1, "pitch": "HL"},
                          {"text": "天気ですね。", "accentType": 1, "pitch": "HLLLLL"}],
    }
    for phrase, pron in zip(good["accentPhrases"], PHRASE_PRONS["prons_pitch"]):
        phrase.update(pronunciation=pron, moraCount=len(phrase["pitch"]))
    args = ("prons_pitch", "linux-x86_64", "mono", "6000.3.19f1")
    expect(check_smoke(good, *args) == [], "smoke: good report passes")
    for key, value in (("moraCount", 99), ("pronunciation", "きょうは")):
        phrases = [dict(good["accentPhrases"][0], **{key: value}), *good["accentPhrases"][1:]]
        expect(bool(check_smoke(dict(good, accentPhrases=phrases), *args)), f"smoke: bad phrase {key}")
    for target, platform in [("android-arm64", "Android"), ("ios-simulator-arm64", "IPhonePlayer"),
                             ("ios-arm64", "IPhonePlayer")]:
        mobile = dict(good, platform=platform, scriptingBackend="IL2CPP")
        params = (args[0], target, "il2cpp", args[3])
        expect(not check_smoke(mobile, *params), f"smoke: {target}")
        expect(bool(check_smoke(good, *params)), f"smoke: desktop used for {target}")
    missing = dict(good, platform=None, scriptingBackend=None)
    expect(bool(check_smoke(missing, args[0], "unknown", "unknown", args[3])), "smoke: unknown target")
    expect(bool(check_smoke(dict(good, model="tenji"), *args)), "smoke: wrong model")
    expect(bool(check_smoke(dict(good, tokens=good["tokens"][:-1]), *args)), "smoke: truncated")
    for key, val in [("ok", False), ("isRealInference", False), ("backend", "mock"), ("unityVersion", "6000.0.87f1"),
                     ("scriptingBackend", "IL2CPP"), ("platform", "WindowsPlayer"), ("pronunciation", "きょうはいいてんきですね")]:
        bad = dict(good, **{key: val})
        expect(check_smoke(bad, *args) != [], f"smoke: {key}={val!r} fails")
    bad = dict(good, accentPhrases=[{"text": "今日は", "accentType": 0, "pitch": "LHH"}])
    expect(check_smoke(bad, *args) != [], "smoke: wrong accent fails")
    for name, (pron, pitch) in EXPECTED.items():
        phrases = [dict(x, pronunciation=s) for x, s in zip(good["accentPhrases"], PHRASE_PRONS.get(name, []))]
        sample = dict(good, model=name, pronunciation=pron, accentPhrases=phrases)
        params = (name, *args[1:])
        expect(not check_smoke(sample, *params), f"smoke: {name}")
        for invalid in (dict(sample, pronunciation="x"), dict(sample, accentPhrases=None),
                        dict(sample, accentPhrases=[None]),
                        dict(sample, accentPhrases=[] if pitch else good["accentPhrases"])):
            expect(bool(check_smoke(invalid, *params)), f"smoke: malformed {name}")

    with tempfile.TemporaryDirectory() as d:
        dp = Path(d)
        z1 = dp / "ok.zip"
        with zipfile.ZipFile(z1, "w") as z:
            info = zipfile.ZipInfo("p/uMecariDemo.x86_64")
            info.external_attr = (0o100755 << 16)
            z.writestr(info, b"x")
            z.writestr("p/uMecariDemo_Data/Plugins/libmecari_capi.so", b"y")
        expect(extract(z1, dp / "o1") == [], "extract: good zip")
        if os.name == "posix":
            expect(os.access(dp / "o1/p/uMecariDemo.x86_64", os.X_OK), "extract: exec bit kept")
        for name, member in [("trav.zip", "../evil"), ("abs.zip", "/etc/evil"), ("model.zip", "p/mecari_prons_pitch.bin.xz"),
                             ("raw.zip", "p/StreamingAssets/x.bin")]:
            zp = dp / name
            with zipfile.ZipFile(zp, "w") as z:
                z.writestr(member, b"x")
            expect(extract(zp, dp / ("o-" + name)) != [], f"extract: {member} rejected")
    print("self-test:", "FAILED" if fails else "passed")
    return 1 if fails else 0


COMMANDS = {
    "plan": cmd_plan,
    "extract": cmd_extract,
    "native-info": cmd_native_info,
    "check-smoke": cmd_check_smoke,
    "bench-summary": cmd_bench_summary,
    "summary": cmd_summary,
    "self-test": cmd_self_test,
}

if __name__ == "__main__":
    if len(sys.argv) < 2 or sys.argv[1] not in COMMANDS:
        print(__doc__)
        sys.exit(2)
    sys.exit(COMMANDS[sys.argv[1]](sys.argv[2:]))
