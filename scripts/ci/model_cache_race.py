"""Interrupt one .NET cache writer and retry across processes with a local Readings model."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

CS = r"""
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UMecari;

sealed class CacheProbe : IMecariModelDownloader
{
    static string mode;

    public async Task DownloadToFileAsync(string url, string file, long? size,
        IProgress<long> progress, CancellationToken ct)
    {
        File.AppendAllText("requests", mode + "\n");
        byte[] data = File.ReadAllBytes("model");
        using var output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        output.Write(data, 0, 4096);
        output.Flush(true);
        if (mode == "hold")
        {
            File.WriteAllText("held", "1");
            await Task.Delay(60000, ct);
            throw new TimeoutException();
        }
        output.Write(data, 4096, data.Length - 4096);
    }

    static async Task Main(string[] args)
    {
        mode = args[0];
        const MecariModel model = MecariModel.Readings;
        var cache = new MecariModelManager("cache", new CacheProbe()) {
            OfflineMode = mode == "offline", AlwaysVerify = true,
            LockTimeout = TimeSpan.FromSeconds(30)
        };
        if (mode == "retry")
        {
            using var cts = new CancellationTokenSource(400);
            try
            {
                await cache.EnsureModelAsync(model, cancellationToken: cts.Token);
                throw new InvalidOperationException("Expected contention");
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                File.WriteAllText("cancelled", "1");
            }
        }
        var paths = await Task.WhenAll(cache.EnsureModelAsync(model), cache.EnsureModelAsync(model));
        if (paths[0] != paths[1] || File.Exists(paths[0] + ".partial") || !await cache.VerifyAsync(model))
            throw new InvalidDataException();
    }
}
"""


def wait_marker(path, process):
    deadline = time.monotonic() + 20
    while not path.is_file():
        if process.poll() is not None or time.monotonic() >= deadline:
            raise RuntimeError("Did not reach " + path.name)
        time.sleep(0.02)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--models", type=Path, required=True)
    args = parser.parse_args()
    data = (args.models / "mecari_readings.bin.xz").read_bytes()
    if hashlib.sha256(data).hexdigest() != "2f7ab8d895cc6bf65ac4885303ee4cee5c815306b47f6cbbb361aee460cbe6ca":
        raise ValueError("Expected models-20261212 Readings")
    core = Path(__file__).resolve().parents[2] / "Packages/com.ayutaz.umecari/Runtime/Core"
    with tempfile.TemporaryDirectory(prefix="umecari-cache-") as tmp:
        work = Path(tmp)
        for src in core.rglob("*.cs"):
            dest = work / "Core" / src.relative_to(core)
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, dest)
        (work / "model").write_bytes(data)
        (work / "Probe.cs").write_text(CS, encoding="utf8")
        (work / "Probe.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework>'
            '<OutputType>Exe</OutputType><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>')
        subprocess.run(["dotnet", "build", "-c", "Release", "--source", tmp], cwd=work, check=True, timeout=120)
        cmd = ["dotnet", "bin/Release/net8.0/Probe.dll"]
        # The only transport here copies the already verified local fixture.
        env = dict(os.environ, UMECARI_OFFLINE="0")
        owner = subprocess.Popen([*cmd, "hold"], cwd=work, env=env)
        retry = None
        try:
            wait_marker(work / "held", owner)
            retry = subprocess.Popen([*cmd, "retry"], cwd=work, env=env)
            wait_marker(work / "cancelled", retry)
            if owner.poll() is not None:
                raise RuntimeError("Writer exited before interruption")
            owner.kill()
            owner.wait(timeout=10)
            if retry.wait(timeout=45):
                raise RuntimeError("Retry failed")
        finally:
            for child in (owner, retry):
                if child is not None and child.poll() is None:
                    child.kill()
                    child.wait(timeout=10)
        subprocess.run([*cmd, "offline"], cwd=work, env=dict(env, UMECARI_OFFLINE="1"), check=True, timeout=45)
        if (work / "requests").read_text().splitlines() != ["hold", "retry"]:
            raise RuntimeError("Unexpected transport requests")
        print("Cancelled waiter, interrupted writer, retry and offline restart passed")


if __name__ == "__main__":
    main()
