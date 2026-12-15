#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using UMecari;

namespace UMecari.Core.Tests.Models
{
    internal static class ModelTestUtil
    {
        public static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "umecari-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void TryDeleteDir(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static byte[] FakeBytes(int size, int seed = 1)
        {
            var rnd = new Random(seed);
            var b = new byte[size];
            rnd.NextBytes(b);
            return b;
        }

        public static MecariModelSpec FakeSpec(MecariModel model, byte[] content, string url = "http://fake.invalid/model.bin", string release = "test-release") =>
            new MecariModelSpec(model, "fake_" + model.ToString().ToLowerInvariant(), "fake_" + model + ".bin",
                MecariModelManager.ComputeSha256(content), content.Length, url, release, MecariPronType.Prons, false, true);

        public static MecariModelManager NewManager(string dir, IMecariModelDownloader downloader, MecariModelSpec spec)
        {
            return new MecariModelManager(dir, downloader, m => spec)
            {
                RetryBaseDelay = TimeSpan.FromMilliseconds(1),
                LockTimeout = TimeSpan.FromSeconds(30),
            };
        }

        public static int GetFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }
    }

    /// <summary>Scriptable fake transport.</summary>
    internal sealed class FakeDownloader : IMecariModelDownloader
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>Per-call behaviour; the argument is the 0-based call index.</summary>
        public Func<int, string, IProgress<long>?, CancellationToken, Task> Behavior { get; set; }

        public FakeDownloader(byte[] content, TimeSpan? delay = null)
        {
            Behavior = async (i, dest, p, ct) =>
            {
                if (delay is TimeSpan d) await Task.Delay(d, ct);
                await WriteAsync(dest, content, p, ct);
            };
        }

        public static async Task WriteAsync(string dest, byte[] content, IProgress<long>? p, CancellationToken ct, int chunk = 4096)
        {
            using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None);
            for (int off = 0; off < content.Length; off += chunk)
            {
                ct.ThrowIfCancellationRequested();
                int n = Math.Min(chunk, content.Length - off);
                await fs.WriteAsync(content, off, n, ct);
                p?.Report(off + n);
            }
        }

        public Task DownloadToFileAsync(string url, string destinationPath, long? expectedSize, IProgress<long>? bytesProgress, CancellationToken ct)
        {
            int i = Interlocked.Increment(ref _calls) - 1;
            return Behavior(i, destinationPath, bytesProgress, ct);
        }
    }

    /// <summary>Tiny HttpListener based server on 127.0.0.1 with Range support.</summary>
    internal sealed class LocalHttpServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Task _loop;
        private int _requests;

        public string BaseUrl { get; }
        public int Requests => Volatile.Read(ref _requests);
        public List<string?> RangeHeaders { get; } = new List<string?>();

        /// <summary>Handler for one request (index, context). Return true when handled.</summary>
        public Func<int, HttpListenerContext, Task>? Handler { get; set; }

        public LocalHttpServer()
        {
            int port = ModelTestUtil.GetFreePort();
            BaseUrl = $"http://127.0.0.1:{port}/";
            _listener.Prefixes.Add(BaseUrl);
            _listener.Start();
            _loop = Task.Run(LoopAsync);
        }

        private async Task LoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (Exception) { return; }
                int i = Interlocked.Increment(ref _requests) - 1;
                lock (RangeHeaders) RangeHeaders.Add(ctx.Request.Headers["Range"]);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (Handler != null) await Handler(i, ctx);
                        else ctx.Response.StatusCode = 404;
                    }
                    catch (Exception)
                    {
                    }
                    finally
                    {
                        try { ctx.Response.Close(); } catch (Exception) { }
                    }
                });
            }
        }

        /// <summary>Serves <paramref name="content"/> honouring a "bytes=N-" Range header.</summary>
        public static async Task ServeAsync(HttpListenerContext ctx, byte[] content, bool allowRange = true, int? stopAfter = null)
        {
            int start = 0;
            string? range = ctx.Request.Headers["Range"];
            if (allowRange && range != null && range.StartsWith("bytes=") && range.EndsWith("-"))
            {
                start = int.Parse(range.Substring(6, range.Length - 7));
                ctx.Response.StatusCode = 206;
                ctx.Response.AddHeader("Content-Range", $"bytes {start}-{content.Length - 1}/{content.Length}");
            }
            else
            {
                ctx.Response.StatusCode = 200;
            }
            int len = content.Length - start;
            ctx.Response.ContentLength64 = len;
            int toSend = stopAfter is int s ? Math.Min(s, len) : len;
            await ctx.Response.OutputStream.WriteAsync(content, start, toSend);
            if (toSend < len)
            {
                // Simulate a dropped connection.
                ctx.Response.Abort();
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); _listener.Close(); } catch (Exception) { }
            try { _loop.Wait(2000); } catch (Exception) { }
        }
    }
}
