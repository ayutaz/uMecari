#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using UMecari.Backend;

namespace UMecari.Tests.Api
{
    internal static class ApiTestHelpers
    {
        public static readonly byte[] FakeModel = Encoding.ASCII.GetBytes("MOCK-MODEL-BYTES");

        public static MecariAnalyzer CreateMock(MockBackend? backend = null, bool keepRaw = false, int defaultConcurrency = 0)
        {
            var s = new MecariSettings { Backend = backend ?? new MockBackend(), KeepRawJson = keepRaw };
            if (defaultConcurrency > 0) s.DefaultMaxConcurrency = defaultConcurrency;
            return MecariAnalyzer.CreateFromBytes(FakeModel, s);
        }

        public static string Reconstruct(MecariAnalysisResult r)
        {
            var sb = new StringBuilder();
            foreach (var t in r.Tokens) sb.Append(t.LeadingWhitespace).Append(t.Surface);
            sb.Append(r.TrailingWhitespace);
            return sb.ToString();
        }
    }

    /// <summary>Wraps a MockBackend and records the peak number of concurrent AnalyzeJson calls.</summary>
    internal sealed class ConcurrencyCountingBackend : IMecariBackend
    {
        private readonly MockBackend _inner;
        private int _current;
        private int _peak;
        private int _calls;

        public ConcurrencyCountingBackend(MockBackend inner) { _inner = inner; }

        public int Peak => Volatile.Read(ref _peak);
        public int Calls => Volatile.Read(ref _calls);
        public TimeSpan Delay { get; set; }

        public string Name => "counting-mock";
        public bool IsRealInference => false;
        public uint AbiVersion => 1;
        public string BuildInfoJson => _inner.BuildInfoJson;
        public IMecariEngineHandle CreateEngine(ReadOnlySpan<byte> modelBytes, ulong maxDecompressedBytes)
            => new Engine(this, _inner.CreateEngine(modelBytes, maxDecompressedBytes));
        public string Normalize(string text, bool forBraille) => _inner.Normalize(text, forBraille);
        public IReadOnlyList<string> SplitMoras(string pron) => _inner.SplitMoras(pron);
        public int CountMoras(string pron) => _inner.CountMoras(pron);
        public bool IsSpecialPron(string pron) => _inner.IsSpecialPron(pron);

        private sealed class Engine : IMecariEngineHandle
        {
            private readonly ConcurrencyCountingBackend _o;
            private readonly IMecariEngineHandle _e;
            public Engine(ConcurrencyCountingBackend o, IMecariEngineHandle e) { _o = o; _e = e; }
            public bool IsDisposed => _e.IsDisposed;
            public string InfoJson => _e.InfoJson;
            public string AnalyzeJson(string text)
            {
                int now = Interlocked.Increment(ref _o._current);
                Interlocked.Increment(ref _o._calls);
                int peak;
                while (now > (peak = Volatile.Read(ref _o._peak)) && Interlocked.CompareExchange(ref _o._peak, now, peak) != peak) { }
                try
                {
                    if (_o.Delay > TimeSpan.Zero) Thread.Sleep(_o.Delay);
                    return _e.AnalyzeJson(text);
                }
                finally { Interlocked.Decrement(ref _o._current); }
            }
            public string AnalyzeJsonUtf8(ReadOnlySpan<byte> utf8Text) => _e.AnalyzeJsonUtf8(utf8Text);
            public void Dispose() => _e.Dispose();
        }
    }
}
