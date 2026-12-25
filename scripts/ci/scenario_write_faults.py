"""Run the real scenario writer in isolated Linux processes. No Unity project or source files are modified."""
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time

CS = r"""
using System;
using System.IO;
using System.Runtime.InteropServices;
using UMecari;

class Writer
{
    [DllImport("libc", SetLastError = true)]
    static extern int setrlimit(int resource, ref Limits limit);
    [StructLayout(LayoutKind.Sequential)]
    struct Limits { public ulong Current, Maximum; }
    [DllImport("libc")] static extern IntPtr signal(int number, IntPtr action);

    static int Main(string[] args)
    {
        const string path = "review.json";
        if (args[0] == "recover")
        {
            ScenarioTable.Save("recovered.json", ScenarioTable.ReadUtf8(path));
            return 0;
        }
        if (args[0] == "limit")
        {
            var limit = new Limits { Current = 1024, Maximum = 1024 };
            // Linux x64 RLIMIT_FSIZE and SIGXFSZ. Limit this child only.
            if (signal(25, new IntPtr(1)) == new IntPtr(-1) || setrlimit(1, ref limit) != 0)
                throw new InvalidOperationException("Cannot limit output size");
        }
        try
        {
            ScenarioTable.Save(path, new string('文', args[0] == "kill" ? 16000000 : 65536), true);
        }
        // .NET 8 maps Linux EFBIG to ArgumentOutOfRangeException instead of IOException.
        catch (ArgumentOutOfRangeException e) when (args[0] == "limit" && e.ParamName == "value") { return 0; }
        catch (IOException) { return args[0] == "limit" || args[0] == "locked" ? 0 : 2; }
        return 1;
    }
}
"""


def require(ok, message):
    if not ok:
        raise RuntimeError(message)


def main():
    if sys.platform != "linux" or os.uname().machine != "x86_64":
        raise SystemExit("Linux x86_64 required")
    src = Path(__file__).resolve().parents[2] / "Packages/com.ayutaz.umecari/Runtime/Core/Text/ScenarioTable.cs"
    with tempfile.TemporaryDirectory(prefix="umecari-writer-") as tmp:
        root = Path(tmp)
        (root / "Writer.cs").write_text(CS, encoding="utf8")
        (root / "ScenarioTable.cs").write_bytes(src.read_bytes())
        (root / "Writer.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework>'
            '<OutputType>Exe</OutputType></PropertyGroup></Project>')
        subprocess.run(["dotnet", "build", "-c", "Release", "--source", tmp], cwd=root, check=True, timeout=120)
        cmd = ["dotnet", "bin/Release/net8.0/Writer.dll"]
        review = root / "review.json"
        marker = root / "review.json.umecari-lock~"
        original = '{"id":"0004","reading":"はじめ"}'.encode()
        review.write_bytes(original)
        subprocess.run([*cmd, "limit"], cwd=root, timeout=30, check=True)
        require(review.read_bytes() == original and not marker.exists() and not list(root.glob("*.partial")),
                "File size limit corrupted the original or left a lock")
        print("Size limit preserved the existing review")
        child = subprocess.Popen([*cmd, "kill"], cwd=root)
        try:
            end = time.monotonic() + 30
            while child.poll() is None and time.monotonic() < end:
                if any(p.stat().st_size > 0 for p in root.glob("*.partial")):
                    child.kill()
                    break
                time.sleep(0.0005)
            require(child.wait(timeout=10) == -signal.SIGKILL, "Did not interrupt an active write")
        finally:
            if child.poll() is None:
                child.kill()
                child.wait()
        require(marker.exists() and review.read_bytes() == original, "Lost the committed review")
        subprocess.run([*cmd, "locked"], cwd=root, timeout=30, check=True)
        require(marker.exists() and review.read_bytes() == original, "Unowned marker was removed")
        subprocess.run([*cmd, "recover"], cwd=root, timeout=30, check=True)
        require((root / "recovered.json").read_bytes() == original, "Recovery mismatch")
        print("Interrupted write, stale marker protection and recovery to a new file passed")


if __name__ == "__main__":
    main()
