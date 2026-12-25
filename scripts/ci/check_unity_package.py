#!/usr/bin/env python3
"""Static checks of the uMecari UPM package that need neither Unity nor a Unity license.

Usage:
  python3 -I scripts/ci/check_unity_package.py --package-dir Packages/com.ayutaz.umecari [--repo-root .]
  python3 -I scripts/ci/check_unity_package.py --self-test      # every rule must fail on a broken copy

Works on the repository (pull requests) and on an extracted release tarball
(release.yml: --package-dir <extracted package dir>). --repo-root defaults to the repository
that contains this script; it adds Assets/, the PluginImporter templates (native/unity-meta,
native/webgl/unity-meta) and the Plugins.meta written by the install scripts.

Rules (rule id in brackets, printed with every error):
  [meta]          every file / folder in the package has a .meta (same rule as release.yml:
                  hidden names, *~ names and anything under a *~ folder are exempt)
  [guid]          every .meta has a 32-hex-digit guid; GUIDs are unique across the package,
                  Assets/ and the PluginImporter templates installed as Runtime/Plugins/<path>;
                  an already installed meta must keep its template's GUID
  [plugin]        PluginImporter platforms / CPU / OS / defineConstraints of every template and
                  of every installed native plugin match EXPECTED_PLUGINS (no extra platform on)
  [asmdef]        asmdef JSON parses, names are unique, references resolve (by name or GUID:),
                  no cycles, no player assembly references an Editor-only one,
                  UMecari.Core has noEngineReferences: true
  [package]       package.json parses, has name / version / unity, every samples[].path exists
  [core-unity]    no UnityEngine / UnityEditor identifier in Runtime/Core code (comments and
                  strings ignored)
  [core-nullable] the first line of every Runtime/Core .cs is `#nullable enable`
  [core-task-run] no Task.Run( / Task.Factory.StartNew( in Runtime/Core code that is compiled
                  for a WebGL player (preprocessor evaluated with UNITY_WEBGL, no UNITY_EDITOR),
                  except inside MecariTaskRunner
  [unity-configureawait] no ConfigureAwait(false) in Runtime/Unity code (comments ignored)

Standard library only (runs with python3 -I on a bare GitHub runner).
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import sys
import tempfile
import uuid
from pathlib import Path

GUID_RE = re.compile(r"^[0-9a-f]{32}$")

# Template path (relative to Runtime/Plugins, without .meta) -> expected importer settings.
# "enabled": the exact set of (platform, target) pairs with enabled: 1, each with the settings
# that must have these values. Every other platform entry must be disabled.
EXPECTED_PLUGINS = {
    "macOS/libmecari_capi.dylib": {
        "defines": [],
        "enabled": {
            ("Editor", "Editor"): {"CPU": "AnyCPU", "OS": "OSX"},
            ("Standalone", "OSXUniversal"): {"CPU": "AnyCPU"},
        },
    },
    "Linux/x86_64/libmecari_capi.so": {
        "defines": [],
        "enabled": {
            ("Editor", "Editor"): {"CPU": "x86_64", "OS": "Linux"},
            ("Standalone", "Linux64"): {"CPU": "x86_64"},
        },
    },
    "Windows/x86_64/mecari_capi.dll": {
        "defines": [],
        "enabled": {
            ("Editor", "Editor"): {"CPU": "x86_64", "OS": "Windows"},
            ("Standalone", "Win64"): {"CPU": "x86_64"},
        },
    },
    "Android/arm64-v8a/libmecari_capi.so": {
        "defines": [],
        "enabled": {("Android", "Android"): {"CPU": "ARM64"}},
    },
    "iOS/libmecari_capi.a": {
        "defines": [],
        "enabled": {("iPhone", "iOS"): {"CPU": "ARM64"}},
    },
    "iOS/Simulator/libmecari_capi.a": {
        "defines": [],
        "enabled": {("iPhone", "iOS"): {"CPU": "ARM64Simulator"}},
    },
    "WebGL/libmecari_capi_webgl_em3.a": {
        "defines": ["!UNITY_6000_5_OR_NEWER"],
        "enabled": {("WebGL", "WebGL"): {}},
    },
    "WebGL/libmecari_capi_webgl_em4.a": {
        "defines": ["UNITY_6000_5_OR_NEWER"],
        "enabled": {("WebGL", "WebGL"): {}},
    },
}

# Assemblies provided by Unity packages that asmdefs here may reference by name.
EXTERNAL_ASSEMBLIES = {"UnityEngine.TestRunner", "UnityEditor.TestRunner"}
EXTERNAL_PRECOMPILED = {"nunit.framework.dll"}

# Defines of a WebGL player build (Core's async APIs must run inline there).
WEBGL_PLAYER_DEFINES = {
    "UNITY_5_3_OR_NEWER", "UNITY_2020_2_OR_NEWER", "UNITY_6000_0_OR_NEWER",
    "UNITY_WEBGL", "ENABLE_IL2CPP",
}


class Report:
    def __init__(self) -> None:
        self.errors: list[tuple[str, str]] = []
        self.notes: list[str] = []
        self.github = os.environ.get("GITHUB_ACTIONS") == "true"

    def error(self, rule: str, msg: str) -> None:
        self.errors.append((rule, msg))

    def note(self, msg: str) -> None:
        self.notes.append(msg)

    def rules(self) -> set[str]:
        return {r for r, _ in self.errors}

    def print(self, stream=sys.stdout) -> None:
        for n in self.notes:
            print(f"note: {n}", file=stream)
        for rule, msg in self.errors:
            if self.github:
                print(f"::error title=check_unity_package [{rule}]::{msg}", file=stream)
            else:
                print(f"ERROR [{rule}] {msg}", file=stream)


# --------------------------------------------------------------------------------------------
# Minimal YAML reader for Unity .meta files (block mappings / sequences, Unity's "- " at the
# parent key's indent, quoted scalars and one-line flow [] / {}). Not a general YAML parser.
# --------------------------------------------------------------------------------------------

class MetaParseError(Exception):
    pass


def _scalar(s: str):
    s = s.strip()
    if s.startswith("'") and s.endswith("'") and len(s) >= 2:
        return s[1:-1].replace("''", "'")
    if s.startswith('"') and s.endswith('"') and len(s) >= 2:
        return s[1:-1].replace('\\"', '"').replace("\\\\", "\\")
    if s.startswith("[") and s.endswith("]"):
        inner = s[1:-1].strip()
        return [] if not inner else [_scalar(x) for x in inner.split(",")]
    if s.startswith("{") and s.endswith("}"):
        inner = s[1:-1].strip()
        out = {}
        if inner:
            for part in inner.split(","):
                k, _, v = part.partition(":")
                out[k.strip()] = _scalar(v)
        return out
    return s


def _split_key(content: str):
    # "key: value" or "key:" (a value may itself contain ": ", e.g. quoted strings).
    if content.endswith(":"):
        return content[:-1].strip(), None
    i = content.find(": ")
    if i < 0:
        raise MetaParseError(f"not a mapping entry: {content!r}")
    return content[:i].strip(), content[i + 2:]


def parse_meta(text: str):
    lines = []
    for raw in text.splitlines():
        if not raw.strip() or raw.lstrip().startswith("#") or raw.startswith(("%", "---")):
            continue
        indent = len(raw) - len(raw.lstrip(" "))
        lines.append([indent, raw.strip()])
    pos = [0]

    def parse_block(indent):
        if pos[0] < len(lines) and lines[pos[0]][0] == indent and (
                lines[pos[0]][1] == "-" or lines[pos[0]][1].startswith("- ")):
            return parse_seq(indent)
        return parse_map(indent)

    def parse_value(rest, indent):
        if rest is not None and rest.strip() != "":
            return _scalar(rest)
        if pos[0] < len(lines):
            nind, ncont = lines[pos[0]]
            if nind > indent:
                return parse_block(nind)
            if nind == indent and (ncont == "-" or ncont.startswith("- ")):
                return parse_seq(indent)
        return ""

    def parse_map(indent):
        out = {}
        while pos[0] < len(lines):
            ind, cont = lines[pos[0]]
            if ind < indent or (ind == indent and (cont == "-" or cont.startswith("- "))):
                break
            if ind > indent:
                raise MetaParseError(f"unexpected indent at {cont!r}")
            key, rest = _split_key(cont)
            pos[0] += 1
            out[key] = parse_value(rest, indent)
        return out

    def parse_seq(indent):
        out = []
        while pos[0] < len(lines):
            ind, cont = lines[pos[0]]
            if ind != indent or not (cont == "-" or cont.startswith("- ")):
                break
            rest = cont[1:].strip()
            if not rest:
                pos[0] += 1
                out.append(parse_value(None, indent))
            elif re.match(r"^[^'\"\[{][^:]*:( |$)", rest):
                lines[pos[0]] = [indent + 2, rest]  # "- key: v" -> mapping at indent + 2
                out.append(parse_map(indent + 2))
            else:
                pos[0] += 1
                out.append(_scalar(rest))
        return out

    result = parse_block(0) if lines else {}
    if pos[0] != len(lines):
        raise MetaParseError(f"unparsed content at {lines[pos[0]][1]!r}")
    return result


def read_meta(path: Path):
    return parse_meta(path.read_text(encoding="utf-8-sig"))


# --------------------------------------------------------------------------------------------
# Paths
# --------------------------------------------------------------------------------------------

def _tilde_or_hidden(rel_parts) -> bool:
    return any(p.startswith(".") or p.endswith("~") for p in rel_parts)


def iter_meta_files(root: Path):
    """Every .meta Unity would import under root (skips hidden and *~ folders)."""
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = sorted(d for d in dirnames if not d.startswith(".") and not d.endswith("~"))
        for f in sorted(filenames):
            if f.endswith(".meta") and not f.startswith("."):
                yield Path(dirpath) / f


def check_meta_presence(pkg: Path, rep: Report) -> int:
    """Mirror of release.yml's find rule:
    find . -mindepth 1 -not -name '*.meta' -not -name '.*' -not -path '*~/*' -not -name '*~'
    and `[ -f "$p.meta" ]` for each result."""
    n = 0
    for dirpath, dirnames, filenames in os.walk(pkg):
        dirnames.sort()
        d = Path(dirpath)
        rel_dir = d.relative_to(pkg)
        under_tilde = any(p.endswith("~") for p in rel_dir.parts)
        for name in sorted(dirnames) + sorted(filenames):
            if name.endswith(".meta") or name.startswith(".") or name.endswith("~") or under_tilde:
                continue
            n += 1
            if not (d / (name + ".meta")).is_file():
                rep.error("meta", f"missing .meta: {(rel_dir / name).as_posix()}")
    return n


def default_repo_root() -> Path | None:
    root = Path(__file__).resolve().parent.parent.parent
    return root if (root / "native" / "unity-meta").is_dir() else None


def template_dirs(repo: Path):
    return [repo / "native" / "unity-meta", repo / "native" / "webgl" / "unity-meta"]


# --------------------------------------------------------------------------------------------
# GUIDs
# --------------------------------------------------------------------------------------------

def meta_guid(path: Path, rep: Report, label: str):
    try:
        data = read_meta(path)
    except (MetaParseError, UnicodeDecodeError) as e:
        rep.error("guid", f"{label}: cannot parse .meta: {e}")
        return None, None
    guid = data.get("guid") if isinstance(data, dict) else None
    if not isinstance(guid, str) or not GUID_RE.match(guid):
        rep.error("guid", f"{label}: missing or invalid guid {guid!r}")
        return None, data
    return guid, data


def check_guids(pkg: Path, pkg_name: str, repo: Path | None, rep: Report) -> int:
    assets: dict[str, tuple[str, str]] = {}  # project path -> (guid, source label)

    for m in iter_meta_files(pkg):
        rel = m.relative_to(pkg).as_posix()
        g, _ = meta_guid(m, rep, f"package {rel}")
        if g:
            assets[f"Packages/{pkg_name}/{rel}"] = (g, f"package {rel}")

    if repo is not None:
        if (repo / "Assets").is_dir():
            for m in iter_meta_files(repo / "Assets"):
                rel = m.relative_to(repo).as_posix()
                g, _ = meta_guid(m, rep, rel)
                if g:
                    assets[rel] = (g, rel)
        # Templates as installed by scripts/install_native.sh / native/webgl/install_webgl.sh.
        for tdir in template_dirs(repo):
            if not tdir.is_dir():
                continue
            for m in iter_meta_files(tdir):
                rel = m.relative_to(tdir).as_posix()
                label = m.relative_to(repo).as_posix()
                g, _ = meta_guid(m, rep, label)
                if not g:
                    continue
                key = f"Packages/{pkg_name}/Runtime/Plugins/{rel}"
                if key in assets and assets[key][1].startswith("package "):
                    if assets[key][0] != g:
                        rep.error("guid", f"installed {key} has guid {assets[key][0]}, template {label} has {g}")
                    continue  # already installed: same asset
                if key in assets:
                    if assets[key][0] != g:
                        rep.error("guid", f"{label} and {assets[key][1]} install to {key} with different GUIDs")
                    continue
                assets[key] = (g, label)
        # Plugins.meta written by the install scripts (heredoc).
        plugins_key = f"Packages/{pkg_name}/Runtime/Plugins.meta"
        for script in (repo / "scripts" / "install_native.sh", repo / "native" / "webgl" / "install_webgl.sh"):
            if not script.is_file():
                continue
            for g in re.findall(r"^guid: ([0-9a-f]{32})\s*$", script.read_text(encoding="utf-8"), re.M):
                label = f"{script.relative_to(repo).as_posix()} (Plugins.meta)"
                if plugins_key in assets:
                    if assets[plugins_key][0] != g:
                        rep.error("guid", f"{label} writes guid {g}, but {assets[plugins_key][1]} has {assets[plugins_key][0]}")
                else:
                    assets[plugins_key] = (g, label)

    by_guid: dict[str, list[str]] = {}
    for key, (g, label) in assets.items():
        by_guid.setdefault(g, []).append(label)
    for g, labels in sorted(by_guid.items()):
        if len(labels) > 1:
            rep.error("guid", f"duplicate guid {g}: " + ", ".join(sorted(labels)))
    return len(assets)


# --------------------------------------------------------------------------------------------
# PluginImporter
# --------------------------------------------------------------------------------------------

def check_plugin_meta(rel: str, path: Path, label: str, rep: Report) -> None:
    exp = EXPECTED_PLUGINS.get(rel)
    if exp is None:
        rep.error("plugin", f"{label}: native plugin {rel} is not in EXPECTED_PLUGINS (scripts/ci/check_unity_package.py)")
        return
    try:
        data = read_meta(path)
    except (MetaParseError, UnicodeDecodeError) as e:
        rep.error("plugin", f"{label}: cannot parse: {e}")
        return
    imp = data.get("PluginImporter") if isinstance(data, dict) else None
    if not isinstance(imp, dict):
        rep.error("plugin", f"{label}: no PluginImporter section")
        return
    defines = imp.get("defineConstraints", [])
    defines = [] if defines == "" else defines
    if defines != exp["defines"]:
        rep.error("plugin", f"{label}: defineConstraints {defines!r}, expected {exp['defines']!r}")
    enabled: dict[tuple[str, str], dict] = {}
    pdata = imp.get("platformData", [])
    if not isinstance(pdata, list):
        rep.error("plugin", f"{label}: platformData is not a list")
        return
    for entry in pdata:
        try:
            first = entry["first"]
            second = entry["second"]
            (plat, target), = first.items()
        except (KeyError, TypeError, ValueError):
            rep.error("plugin", f"{label}: malformed platformData entry {entry!r}")
            continue
        if str(second.get("enabled", "0")) == "1":
            settings = second.get("settings", {})
            enabled[(plat, target or "")] = settings if isinstance(settings, dict) else {}
    want = exp["enabled"]
    for key in sorted(set(enabled) - set(want)):
        rep.error("plugin", f"{label}: platform {key[0]}: {key[1]} is enabled, expected only {sorted(want)}")
    for key, settings in want.items():
        if key not in enabled:
            rep.error("plugin", f"{label}: platform {key[0]}: {key[1]} must be enabled")
            continue
        for k, v in settings.items():
            got = enabled[key].get(k)
            if got != v:
                rep.error("plugin", f"{label}: {key[0]}: {key[1]} {k} = {got!r}, expected {v!r}")


def check_plugins(pkg: Path, repo: Path | None, rep: Report) -> int:
    n = 0
    if repo is not None:
        seen = set()
        for tdir in template_dirs(repo):
            if not tdir.is_dir():
                continue
            for m in iter_meta_files(tdir):
                text = m.read_text(encoding="utf-8-sig")
                if "PluginImporter:" not in text:
                    continue
                rel = m.relative_to(tdir).as_posix()[: -len(".meta")]
                seen.add(rel)
                check_plugin_meta(rel, m, m.relative_to(repo).as_posix(), rep)
                n += 1
        for rel in sorted(set(EXPECTED_PLUGINS) - seen):
            rep.error("plugin", f"no PluginImporter template for {rel} in native/unity-meta or native/webgl/unity-meta")
    plugins = pkg / "Runtime" / "Plugins"
    if plugins.is_dir():
        for m in iter_meta_files(plugins):
            if "PluginImporter:" not in m.read_text(encoding="utf-8-sig"):
                continue
            rel = m.relative_to(plugins).as_posix()[: -len(".meta")]
            check_plugin_meta(rel, m, f"package Runtime/Plugins/{rel}.meta", rep)
            n += 1
    return n


# --------------------------------------------------------------------------------------------
# asmdef / package.json
# --------------------------------------------------------------------------------------------

def check_asmdefs(pkg: Path, repo: Path | None, rep: Report) -> int:
    files = []
    for root, label_root in ((pkg, "package"), ((repo / "Assets") if repo else None, "Assets")):
        if root is None or not root.is_dir():
            continue
        for dirpath, dirnames, filenames in os.walk(root):
            dirnames[:] = sorted(d for d in dirnames if not d.startswith("."))
            for f in sorted(filenames):
                if f.endswith(".asmdef"):
                    p = Path(dirpath) / f
                    files.append((p, f"{label_root} {p.relative_to(root).as_posix()}"))
    defs = {}
    guids = {}
    for p, label in files:
        try:
            d = json.loads(p.read_text(encoding="utf-8-sig"))
        except (ValueError, UnicodeDecodeError) as e:
            rep.error("asmdef", f"{label}: invalid JSON: {e}")
            continue
        name = d.get("name")
        if not isinstance(name, str) or not name:
            rep.error("asmdef", f"{label}: no name")
            continue
        if name in defs:
            rep.error("asmdef", f"{label}: assembly name {name} also defined by {defs[name][1]}")
            continue
        defs[name] = (d, label)
        meta = p.with_name(p.name + ".meta")
        if meta.is_file():
            m = re.search(r"^guid: ([0-9a-f]{32})", meta.read_text(encoding="utf-8-sig"), re.M)
            if m:
                guids[m.group(1)] = name

    def editor_only(d):
        return d.get("includePlatforms") == ["Editor"]

    graph = {}
    for name, (d, label) in defs.items():
        edges = []
        for ref in d.get("references", []):
            target = None
            if isinstance(ref, str) and ref.startswith("GUID:"):
                target = guids.get(ref[5:].lower())
            elif ref in defs:
                target = ref
            elif ref in EXTERNAL_ASSEMBLIES:
                continue
            elif (((name == "UMecari.Samples.Localization.Editor" and editor_only(d)
                    and ref in ("Unity.Localization", "Unity.Localization.Editor"))
                   or (name == "UMecari.Samples.Localization" and not d.get("includePlatforms")
                       and ref in ("Unity.Localization", "Unity.ResourceManager")))
                  and d.get("defineConstraints") == ["UMECARI_LOCALIZATION"]
                  and d.get("versionDefines") == [{"name": "com.unity.localization",
                       "expression": "[1.5.8,2.0.0)", "define": "UMECARI_LOCALIZATION"}]):
                continue
            if target is None:
                rep.error("asmdef", f"{label}: reference {ref!r} does not resolve")
                continue
            edges.append(target)
            if editor_only(defs[target][0]) and not editor_only(d):
                rep.error("asmdef", f"{label}: player assembly {name} references Editor-only {target}")
        graph[name] = edges
        if d.get("overrideReferences"):
            for dll in d.get("precompiledReferences", []):
                if dll not in EXTERNAL_PRECOMPILED and not any(pkg.rglob(dll)):
                    rep.error("asmdef", f"{label}: precompiled reference {dll} not found")

    state: dict[str, int] = {}

    def visit(n, stack):
        state[n] = 1
        for t in graph.get(n, []):
            if state.get(t) == 1:
                rep.error("asmdef", "reference cycle: " + " -> ".join(stack[stack.index(t):] + [t]))
            elif state.get(t) is None:
                visit(t, stack + [t])
        state[n] = 2

    for n in sorted(graph):
        if n not in state:
            visit(n, [n])

    core = defs.get("UMecari.Core")
    if core is None:
        rep.error("asmdef", "UMecari.Core.asmdef not found")
    elif core[0].get("noEngineReferences") is not True:
        rep.error("asmdef", f"{core[1]}: UMecari.Core must have noEngineReferences: true")
    return len(defs)


def check_package_json(pkg: Path, rep: Report) -> str:
    pj = pkg / "package.json"
    try:
        data = json.loads(pj.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as e:
        rep.error("package", f"package.json: {e}")
        return "com.ayutaz.umecari"
    for k in ("name", "version", "unity", "displayName"):
        if not isinstance(data.get(k), str) or not data[k]:
            rep.error("package", f"package.json: missing {k}")
    for i, s in enumerate(data.get("samples", [])):
        path = s.get("path") if isinstance(s, dict) else None
        if not isinstance(path, str) or not path:
            rep.error("package", f"package.json: samples[{i}] has no path")
            continue
        target = (pkg / path).resolve()
        if pkg.resolve() not in target.parents or not target.is_dir():
            rep.error("package", f"package.json: samples[{i}] ({s.get('displayName')}) path {path} is not a folder in the package")
    return data.get("name") or "com.ayutaz.umecari"


# --------------------------------------------------------------------------------------------
# C# source rules
# --------------------------------------------------------------------------------------------

def strip_comments_and_strings(src: str) -> str:
    """Blank out comments and string / char literal contents, keeping every newline."""
    out = []
    i, n = 0, len(src)

    def blank(s):
        return "".join(c if c == "\n" else " " for c in s)

    while i < n:
        c = src[i]
        nxt = src[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = src.find("\n", i)
            j = n if j < 0 else j
            out.append(blank(src[i:j]))
            i = j
        elif c == "/" and nxt == "*":
            j = src.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(blank(src[i:j]))
            i = j
        elif c in "@$" or c == '"':
            m = re.match(r'(\$@|@\$|@|\$)?"', src[i:])
            if not m:
                out.append(c)
                i += 1
                continue
            verbatim = "@" in (m.group(1) or "")
            j = i + m.end()
            while j < n:
                if verbatim and src[j] == '"':
                    if j + 1 < n and src[j + 1] == '"':
                        j += 2
                        continue
                    break
                if not verbatim and src[j] == "\\":
                    j += 2
                    continue
                if not verbatim and src[j] == '"':
                    break
                if not verbatim and src[j] == "\n":
                    break
                j += 1
            out.append('"' + blank(src[i + 1:j]) + '"')
            i = j + 1
        elif c == "'":
            m = re.match(r"'(\\.[^']*|[^'\\\n])'", src[i:])
            if m:
                out.append("'" + blank(m.group(0)[1:-1]) + "'")
                i += m.end()
            else:
                out.append(c)
                i += 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


_TOKEN_RE = re.compile(r"\s*(\|\||&&|==|!=|!|\(|\)|[A-Za-z_][A-Za-z_0-9]*)")


def eval_pp(expr: str, defines: set[str]) -> bool:
    toks = []
    pos = 0
    expr = expr.strip()
    while pos < len(expr):
        m = _TOKEN_RE.match(expr, pos)
        if not m:
            raise ValueError(f"bad preprocessor expression: {expr!r}")
        toks.append(m.group(1))
        pos = m.end()
        while pos < len(expr) and expr[pos].isspace():
            pos += 1
    k = [0]

    def peek():
        return toks[k[0]] if k[0] < len(toks) else None

    def take():
        k[0] += 1
        return toks[k[0] - 1]

    def p_or():
        v = p_and()
        while peek() == "||":
            take()
            v = p_and() or v
        return v

    def p_and():
        v = p_eq()
        while peek() == "&&":
            take()
            v = p_eq() and v
        return v

    def p_eq():
        v = p_un()
        while peek() in ("==", "!="):
            op = take()
            w = p_un()
            v = (v == w) if op == "==" else (v != w)
        return v

    def p_un():
        t = take()
        if t == "!":
            return not p_un()
        if t == "(":
            v = p_or()
            if take() != ")":
                raise ValueError(f"unbalanced parentheses: {expr!r}")
            return v
        if t == "true":
            return True
        if t == "false":
            return False
        if t is None or not re.match(r"[A-Za-z_]", t):
            raise ValueError(f"bad preprocessor expression: {expr!r}")
        return t in defines

    v = p_or()
    if peek() is not None:
        raise ValueError(f"trailing tokens in {expr!r}")
    return v


def active_code(stripped: str, defines: set[str]) -> str:
    """Blank lines that are not compiled under `defines` (and all directive lines)."""
    defines = set(defines)
    stack = []  # (parent_active, branch_taken)
    active = True
    out = []
    for line in stripped.split("\n"):
        s = line.strip()
        m = re.match(r"#\s*(if|elif|else|endif|define|undef)\b(.*)", s)
        if m:
            kw, rest = m.group(1), m.group(2)
            if kw == "if":
                stack.append((active, False))
                taken = active and eval_pp(rest, defines)
                stack[-1] = (stack[-1][0], taken)
                active = taken
            elif kw == "elif":
                parent, taken = stack[-1]
                now = parent and not taken and eval_pp(rest, defines)
                stack[-1] = (parent, taken or now)
                active = now
            elif kw == "else":
                parent, taken = stack[-1]
                active = parent and not taken
                stack[-1] = (parent, True)
            elif kw == "endif":
                active = stack.pop()[0]
            elif active and kw == "define":
                defines.add(rest.strip())
            elif active and kw == "undef":
                defines.discard(rest.strip())
            out.append("")
            continue
        if s.startswith("#"):
            out.append("")  # #nullable, #pragma, #region ...
            continue
        out.append(line if active else "")
    return "\n".join(out)


def class_span(code: str, name: str):
    m = re.search(r"\bclass\s+" + re.escape(name) + r"\b", code)
    if not m:
        return None
    start = code.find("{", m.end())
    if start < 0:
        return None
    depth = 0
    for j in range(start, len(code)):
        if code[j] == "{":
            depth += 1
        elif code[j] == "}":
            depth -= 1
            if depth == 0:
                return (m.start(), j)
    return (m.start(), len(code))


def line_of(text: str, idx: int) -> int:
    return text.count("\n", 0, idx) + 1


def check_sources(pkg: Path, rep: Report) -> int:
    n = 0
    core = pkg / "Runtime" / "Core"
    for f in sorted(core.rglob("*.cs")) if core.is_dir() else []:
        n += 1
        rel = f.relative_to(pkg).as_posix()
        src = f.read_text(encoding="utf-8-sig")
        first = src.split("\n", 1)[0].rstrip("\r").rstrip()
        if first != "#nullable enable":
            rep.error("core-nullable", f"{rel}:1: first line must be `#nullable enable` (found {first!r})")
        stripped = strip_comments_and_strings(src)
        for m in re.finditer(r"\bUnity(Engine|Editor)\b", stripped):
            rep.error("core-unity", f"{rel}:{line_of(stripped, m.start())}: Runtime/Core must not use {m.group(0)}")
        try:
            code = active_code(stripped, WEBGL_PLAYER_DEFINES)
        except (ValueError, IndexError) as e:
            rep.error("core-task-run", f"{rel}: cannot evaluate preprocessor directives: {e}")
            continue
        span = class_span(code, "MecariTaskRunner")
        for m in re.finditer(r"\bTask\s*\.\s*(Run|Factory\s*\.\s*StartNew)\s*[<(]", code):
            if span and span[0] <= m.start() <= span[1]:
                continue
            rep.error("core-task-run", f"{rel}:{line_of(code, m.start())}: Task.{m.group(1)} is compiled into WebGL players; use MecariTaskRunner")
    unity = pkg / "Runtime" / "Unity"
    for f in sorted(unity.rglob("*.cs")) if unity.is_dir() else []:
        n += 1
        rel = f.relative_to(pkg).as_posix()
        stripped = strip_comments_and_strings(f.read_text(encoding="utf-8-sig"))
        for m in re.finditer(r"\.\s*ConfigureAwait\s*\(\s*false\s*\)", stripped):
            rep.error("unity-configureawait", f"{rel}:{line_of(stripped, m.start())}: ConfigureAwait(false) in Runtime/Unity; use MecariMainThread.ContinueOnCapturedContext")
    return n


# --------------------------------------------------------------------------------------------

def run_checks(pkg: Path, repo: Path | None, verbose: bool = True) -> Report:
    rep = Report()
    if not (pkg / "package.json").is_file():
        rep.error("package", f"{pkg}: no package.json (is --package-dir the package root?)")
        return rep
    if repo is None:
        rep.note("no --repo-root: Assets/, PluginImporter templates and install-script GUIDs not checked")
    name = check_package_json(pkg, rep)
    counts = {
        "meta": check_meta_presence(pkg, rep),
        "guid": check_guids(pkg, name, repo, rep),
        "plugin": check_plugins(pkg, repo, rep),
        "asmdef": check_asmdefs(pkg, repo, rep),
        "source": check_sources(pkg, rep),
    }
    if verbose:
        print(f"checked {pkg} (repo root: {repo}): {counts['meta']} package entries for .meta, "
              f"{counts['guid']} GUIDs, {counts['plugin']} PluginImporter metas, "
              f"{counts['asmdef']} asmdefs, {counts['source']} C# files")
    return rep


# --------------------------------------------------------------------------------------------
# Self-test: every rule must fire on a deliberately broken copy (and the clean copy must pass).
# --------------------------------------------------------------------------------------------

def _copy_fixture(repo: Path, pkg_rel: str, dst: Path) -> Path:
    for rel in (pkg_rel, "Assets", "native/unity-meta", "native/webgl/unity-meta"):
        src = repo / rel
        if src.is_dir():
            shutil.copytree(src, dst / rel, ignore=shutil.ignore_patterns(
                "*.dylib", "*.so", "*.dll", "*.a", "*.bin*", "Library", "Temp"))
    for rel in ("scripts/install_native.sh", "native/webgl/install_webgl.sh"):
        if (repo / rel).is_file():
            (dst / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(repo / rel, dst / rel)
    # Fresh state for Runtime/Plugins (gitignored on develop): install every template as
    # release.yml does, with placeholder binaries, so the installed-plugin path is exercised.
    plug = dst / pkg_rel / "Runtime" / "Plugins"
    if plug.exists():
        shutil.rmtree(plug)
    for tdir_rel in ("native/unity-meta", "native/webgl/unity-meta"):
        tdir = dst / tdir_rel
        for m in iter_meta_files(tdir):
            rel = m.relative_to(tdir)
            target = plug / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(m, target)
            asset = target.with_name(target.name[: -len(".meta")])
            if "folderAsset: yes" in m.read_text(encoding="utf-8"):
                asset.mkdir(parents=True, exist_ok=True)
            else:
                asset.write_bytes(b"placeholder")
    script = dst / "scripts" / "install_native.sh"
    g = re.search(r"^guid: ([0-9a-f]{32})", script.read_text(encoding="utf-8"), re.M).group(1)
    (plug.parent / "Plugins.meta").write_text(
        f"fileFormatVersion: 2\nguid: {g}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n", encoding="utf-8")
    return dst / pkg_rel


def _edit(path: Path, old: str, new: str, count: int = 1) -> None:
    t = path.read_text(encoding="utf-8")
    if old not in t:
        raise AssertionError(f"self-test fixture drift: {old!r} not in {path}")
    path.write_text(t.replace(old, new, count), encoding="utf-8")


def _add_cs(path: Path, content: str) -> None:
    path.write_text(content, encoding="utf-8")
    path.with_name(path.name + ".meta").write_text(
        f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\nMonoImporter:\n  serializedVersion: 2\n", encoding="utf-8")


def _first_guid(path: Path) -> str:
    return re.search(r"^guid: ([0-9a-f]{32})", path.read_text(encoding="utf-8"), re.M).group(1)


def self_test(repo: Path, pkg_rel: str) -> int:
    P = "PKG"  # placeholder in case descriptions

    cases = []

    def case(rule, desc):
        def deco(fn):
            cases.append((rule, desc, fn))
            return fn
        return deco

    @case("meta", "file without .meta")
    def _(r, p):
        (p / "Runtime/Core/Api/MecariAnalyzer.cs.meta").unlink()

    @case("meta", "folder without .meta")
    def _(r, p):
        (p / "Runtime/Core/Api.meta").unlink()

    @case("meta", "installed native plugin without .meta")
    def _(r, p):
        (p / "Runtime/Plugins/iOS/Simulator/libmecari_capi.a.meta").unlink()

    @case("guid", "duplicate GUID package <-> Assets")
    def _(r, p):
        g = _first_guid(r / "Assets/Demo.meta")
        _edit(p / "Runtime/Core.meta", _first_guid(p / "Runtime/Core.meta"), g)

    @case("guid", "duplicate GUID template (as installed) <-> package")
    def _(r, p):
        g = _first_guid(p / "Runtime/Core.meta")
        shutil.rmtree(p / "Runtime/Plugins/Linux")
        (p / "Runtime/Plugins/Linux.meta").unlink()
        _edit(r / "native/unity-meta/Linux.meta", _first_guid(r / "native/unity-meta/Linux.meta"), g)

    @case("guid", "installed meta GUID differs from its template")
    def _(r, p):
        f = p / "Runtime/Plugins/WebGL/libmecari_capi_webgl_em4.a.meta"
        _edit(f, _first_guid(f), uuid.uuid4().hex)

    @case("guid", "invalid GUID")
    def _(r, p):
        f = p / "Runtime/Unity.meta"
        _edit(f, _first_guid(f), "not-a-guid")

    @case("plugin", "iOS Simulator CPU ARM64 instead of ARM64Simulator (template)")
    def _(r, p):
        _edit(r / "native/unity-meta/iOS/Simulator/libmecari_capi.a.meta", "CPU: ARM64Simulator", "CPU: ARM64")

    @case("plugin", "Linux Editor disabled (template)")
    def _(r, p):
        _edit(r / "native/unity-meta/Linux/x86_64/libmecari_capi.so.meta",
              "      Editor: Editor\n    second:\n      enabled: 1", "      Editor: Editor\n    second:\n      enabled: 0")

    @case("plugin", "macOS Editor OS AnyOS (template)")
    def _(r, p):
        _edit(r / "native/unity-meta/macOS/libmecari_capi.dylib.meta", "OS: OSX", "OS: AnyOS")

    @case("plugin", "Windows 32-bit Standalone enabled (template)")
    def _(r, p):
        _edit(r / "native/unity-meta/Windows/x86_64/mecari_capi.dll.meta",
              "      Standalone: Win\n    second:\n      enabled: 0", "      Standalone: Win\n    second:\n      enabled: 1")

    @case("plugin", "Android ARMv7 instead of ARM64 (template)")
    def _(r, p):
        _edit(r / "native/unity-meta/Android/arm64-v8a/libmecari_capi.so.meta", "CPU: ARM64", "CPU: ARMv7")

    @case("plugin", "WebGL em4 without its define constraint (multi-line YAML, template)")
    def _(r, p):
        _edit(r / "native/webgl/unity-meta/WebGL/libmecari_capi_webgl_em4.a.meta",
              "  defineConstraints:\n  - UNITY_6000_5_OR_NEWER\n", "  defineConstraints: []\n")

    @case("plugin", "WebGL em3 constraint inverted (installed copy)")
    def _(r, p):
        _edit(p / "Runtime/Plugins/WebGL/libmecari_capi_webgl_em3.a.meta", "'!UNITY_6000_5_OR_NEWER'", "UNITY_6000_5_OR_NEWER")

    @case("plugin", "template missing")
    def _(r, p):
        (r / "native/unity-meta/Android/arm64-v8a/libmecari_capi.so.meta").unlink()

    @case("asmdef", "unresolved reference")
    def _(r, p):
        _edit(p / "Runtime/UMecari.Runtime.asmdef", '"UMecari.Core"', '"UMecari.Core",\n        "UMecari.DoesNotExist"')

    @case("asmdef", "unguarded Localization reference")
    def _(r, p):
        _edit(p / "Runtime/UMecari.Runtime.asmdef", '"UMecari.Core"', '"UMecari.Core", "Unity.Localization"')

    @case("asmdef", "unguarded Localization sample")
    def _(r, p):
        _edit(p / "Samples~/Localization/Runtime/UMecari.Samples.Localization.asmdef",
              '"defineConstraints": ["UMECARI_LOCALIZATION"]', '"defineConstraints": []')

    @case("asmdef", "Localization editor API in a player")
    def _(r, p):
        _edit(p / "Samples~/Localization/Runtime/UMecari.Samples.Localization.asmdef",
              '"Unity.ResourceManager"', '"Unity.Localization.Editor"')

    @case("asmdef", "player assembly references Editor-only assembly")
    def _(r, p):
        _edit(p / "Runtime/UMecari.Runtime.asmdef", '"UMecari.Core"', '"UMecari.Core",\n        "UMecari.Editor"')

    @case("asmdef", "reference cycle")
    def _(r, p):
        _edit(p / "Runtime/Core/UMecari.Core.asmdef", '"references": []', '"references": ["UMecari.Runtime"]')

    @case("asmdef", "UMecari.Core with noEngineReferences: false")
    def _(r, p):
        _edit(p / "Runtime/Core/UMecari.Core.asmdef", '"noEngineReferences": true', '"noEngineReferences": false')

    @case("package", "sample path that does not exist")
    def _(r, p):
        _edit(p / "package.json", '"Samples~/OfflineDemo"', '"Samples~/NoSuchSample"')

    @case("core-unity", "using UnityEngine in Runtime/Core")
    def _(r, p):
        _add_cs(p / "Runtime/Core/Api/SelfTestBad.cs", "#nullable enable\nusing UnityEngine;\nnamespace UMecari { }\n")

    @case("core-nullable", "Runtime/Core file whose first line is not #nullable enable")
    def _(r, p):
        _add_cs(p / "Runtime/Core/Api/SelfTestBad.cs", "// header\n#nullable enable\nnamespace UMecari { }\n")

    @case("core-task-run", "bare Task.Run in Runtime/Core")
    def _(r, p):
        _add_cs(p / "Runtime/Core/Api/SelfTestBad.cs",
                "#nullable enable\nusing System.Threading.Tasks;\nnamespace UMecari { internal static class SelfTestBad {\n"
                "  internal static Task F() => Task.Run(() => { });\n} }\n")

    @case("core-task-run", "Task.Run under #if UNITY_WEBGL (active in the player)")
    def _(r, p):
        _add_cs(p / "Runtime/Core/Api/SelfTestBad.cs",
                "#nullable enable\nusing System.Threading.Tasks;\nnamespace UMecari { internal static class SelfTestBad {\n"
                "#if UNITY_WEBGL\n  internal static Task F() => Task.Factory.StartNew(() => { });\n#endif\n} }\n")

    @case("unity-configureawait", "ConfigureAwait(false) in Runtime/Unity")
    def _(r, p):
        _add_cs(p / "Runtime/Unity/SelfTestBad.cs",
                "using System.Threading.Tasks;\nnamespace UMecari.Unity { internal static class SelfTestBad {\n"
                "  internal static async Task F(Task t) { await t.ConfigureAwait( false ); }\n} }\n")

    # Positive controls: must NOT produce errors.
    positives = []

    def positive(desc):
        def deco(fn):
            positives.append((desc, fn))
            return fn
        return deco

    @positive("Task.Run only in the #else of `#if UNITY_WEBGL && !UNITY_EDITOR`, UnityEngine and ConfigureAwait(false) only in comments / strings")
    def _(r, p):
        _add_cs(p / "Runtime/Core/Api/SelfTestGood.cs",
                "#nullable enable\nusing System.Threading.Tasks;\nnamespace UMecari { internal static class SelfTestGood {\n"
                "  // UnityEngine.Debug.Log(\"x\"); Task.Run(() => { });\n"
                "  internal const string S = \"UnityEditor Task.Run(\";\n"
                "  internal static Task F() {\n#if UNITY_WEBGL && !UNITY_EDITOR\n    return Task.CompletedTask;\n#else\n"
                "    return Task.Run(() => { });\n#endif\n  }\n} }\n")
        _add_cs(p / "Runtime/Unity/SelfTestGood.cs",
                "/// <c>ConfigureAwait(false)</c>\nnamespace UMecari.Unity { internal static class SelfTestGood {\n"
                "  internal const string S = @\"x.ConfigureAwait(false)\";\n} }\n")

    failures = 0
    with tempfile.TemporaryDirectory(prefix="check_unity_package_selftest_") as tmp:
        base = Path(tmp) / "base"
        pkg_base = _copy_fixture(repo, pkg_rel, base)
        rep = run_checks(pkg_base, base, verbose=False)
        if rep.errors:
            print("FAIL clean fixture has errors:")
            rep.print()
            failures += 1
        else:
            print("ok   clean fixture (installed Plugins, templates, Assets) passes")
        # The extracted-tarball interface: --package-dir only, no repo root.
        rep = run_checks(pkg_base, None, verbose=False)
        if rep.errors:
            print("FAIL clean fixture without --repo-root has errors:")
            rep.print()
            failures += 1
        else:
            print("ok   clean fixture without --repo-root passes")

        for i, (rule, desc, fn) in enumerate(cases + [(None, d, f) for d, f in positives]):
            work = Path(tmp) / f"c{i}"
            shutil.copytree(base, work)
            fn(work, work / pkg_rel)
            rep = run_checks(work / pkg_rel, work, verbose=False)
            if rule is None:
                ok = not rep.errors
                print(f"{'ok  ' if ok else 'FAIL'} positive control: {desc}")
            else:
                ok = rule in rep.rules()
                print(f"{'ok  ' if ok else 'FAIL'} [{rule}] {desc}")
                for r_, msg in rep.errors:
                    print(f"       -> [{r_}] {msg}")
            if not ok:
                rep.print()
                failures += 1
    total = len(cases) + len(positives) + 2
    print(f"self-test: {total - failures}/{total} passed")
    return 1 if failures else 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--package-dir", type=Path, help="UPM package root (folder with package.json)")
    ap.add_argument("--repo-root", type=Path, default=None,
                    help="repository root for Assets/ and native/*unity-meta templates "
                         "(default: the repository that contains this script, if any)")
    ap.add_argument("--no-repo", action="store_true", help="check the package alone")
    ap.add_argument("--self-test", action="store_true", help="prove every rule fails on broken copies")
    args = ap.parse_args(argv)

    repo = None if args.no_repo else (args.repo_root.resolve() if args.repo_root else default_repo_root())
    if args.self_test:
        if repo is None:
            ap.error("--self-test needs the repository (--repo-root)")
        return self_test(repo, "Packages/com.ayutaz.umecari")
    if args.package_dir is None:
        ap.error("--package-dir is required")
    rep = run_checks(args.package_dir.resolve(), repo)
    rep.print()
    if rep.errors:
        print(f"{len(rep.errors)} error(s)", file=sys.stderr)
        return 1
    print("OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
