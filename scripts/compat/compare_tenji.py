"""Run the SDK against literal Google Tenji expectations from a pinned local checkout."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
from xml.sax.saxutils import quoteattr

REV = "18dbfae69ce89557cf8c4c9a14490e8ce2849590"
ROOT = Path(__file__).resolve().parents[2]

PROGRAM = r'''
using System;
using System.IO;
using System.Text;
using UMecari;
int failed = 0;
string Decode(string s) => Encoding.UTF8.GetString(Convert.FromBase64String(s));
foreach (var line in File.ReadLines("cases.tsv"))
{
    var f = line.Split('\t');
    var source = Decode(f[1]);
    try
    {
        string actual = f[0].StartsWith("kana_") ? MecariBraille.KanaToBraille(source).Output :
            MecariBraille.BrailleToHiragana(source).Output;
        bool ok = actual==Decode(f[2]);
        Console.WriteLine(f[0] + (ok ? " match" : " mismatch"));
        if (!ok) failed++;
    }
    catch (ArgumentException)
    {
        Console.WriteLine(f[0] + " rejected");
        failed++;
    }
}
return failed == 0 ? 0 : 1;
'''


def encode(quoted):
    return base64.b64encode(json.loads(quoted).encode("utf8")).decode("ascii")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for arg in ("checkout", "library", "out"):
        p.add_argument("--" + arg, required=True, type=Path)
    p.add_argument("--sha256", required=True)
    args = p.parse_args()
    out = args.out.resolve()
    out.mkdir(parents=True)
    if hashlib.sha256(args.library.read_bytes()).hexdigest() != args.sha256:
        raise ValueError("Library hash mismatch")
    cases = []
    for filename, function in (("kana_to_tenji", "KanaToTenji"), ("tenji_to_kana", "TenjiToHiragana")):
        # No network, source edits, test execution or dependence on the checkout's HEAD.
        data = subprocess.check_output(["git", "-C", args.checkout, "show",
                                        f"{REV}:tenji/{filename}_test.cc"]).decode("utf8")
        quoted = r'("(?:[^"\\]|\\.)*")'
        pattern = (r"(?m)^[ \t]*EXPECT_THAT\(\s*" + function + r"\(\s*" + quoted +
                   r"\s*\),\s*IsOkAndHolds\(\s*" + quoted + r"\s*\)\s*\);")
        hits = list(re.finditer(pattern, data))
        if not hits:
            raise RuntimeError("No literal fixtures")
        for hit in hits:
            number = 1 + data.count("\n", 0, hit.start())
            cases.append(f"{filename}:{number}\t{encode(hit[1])}\t{encode(hit[2])}\n")
        print(filename, len(hits), flush=True)
    (out / "cases.tsv").write_text("".join(cases), encoding="utf8")
    (out / "Program.cs").write_text(PROGRAM, encoding="utf8")
    path = quoteattr(str(ROOT / "Packages/com.ayutaz.umecari/Runtime/Core/**/*.cs"))
    (out / "Compare.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks><LangVersion>9.0</LangVersion>
<RollForward>Major</RollForward></PropertyGroup>
<ItemGroup><Compile Include={path} /></ItemGroup></Project>""", encoding="utf8")
    env = dict(os.environ, UMECARI_NATIVE_LIB=str(args.library.resolve()), UMECARI_OFFLINE="1")
    subprocess.run(["dotnet", "build", "-c", "Release"], cwd=out, env=env, check=True)
    with (out / "result.txt").open("w") as log:
        run = subprocess.run(["dotnet", "bin/Release/net8.0/Compare.dll"], cwd=out, env=env, stdout=log)
    results = (out / "result.txt").read_text().splitlines()
    if len(results) != len(cases) or run.returncode or not all(x.endswith(" match") for x in results):
        raise RuntimeError("Review unmatched or rejected upstream cases in result.txt")


if __name__ == "__main__":
    main()
