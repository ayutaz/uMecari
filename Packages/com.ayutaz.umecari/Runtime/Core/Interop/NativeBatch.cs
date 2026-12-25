#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UMecari.Json;
using UMecari.Text;
using static UMecari.Interop.OptionalNative;

namespace UMecari
{
    public sealed partial class MecariAnalyzer
    {
        /// <summary>Ordered, per-line pronunciation or error. Synchronous, with native workers only.</summary>
        public IReadOnlyList<(MecariStatusCode Status, string Value)> AnalyzePronunciationBatch(
            IReadOnlyList<string> texts, int workers = 1, CancellationToken cancellationToken = default) =>
            Native.PronunciationBatch(texts, workers, cancellationToken);

        /// <summary>
        /// Analyze one complete LTSV sentence with the upstream corpus parser (dynamic ABI 1.9).
        /// Returns mcorpus by default. Sentence terminators are preserved in the native output.
        /// Input is explicit and is never inferred from plain dialogue.
        /// </summary>
        public string LtsvToCorpus(string sentence, bool ltsv = false, bool normalizeInput = true,
            bool predictAccents = true, bool applyMarkupConstraints = false, bool ignoreAccent = false)
        {
            uint flags = (normalizeInput ? 1u : 0u) | (predictAccents ? 2u : 0u) |
                         (applyMarkupConstraints ? 4u : 0u) | (ignoreAccent ? 8u : 0u);
            return Native.Invoke(sentence, ltsv ? NativeOperation.LtsvToLtsv : NativeOperation.LtsvToMcorpus, flags);
        }

        /// <summary>Explicit mcorpus input. Unannotated text is literal in this CLI-compatible operation.</summary>
        public string MarkupToCorpus(string markup, bool ltsv = false, bool ignoreAccent = false) =>
            Native.MarkupToCorpus(markup, ltsv, ignoreAccent);

        internal string Diagnostics(string text) => Native.Invoke(text, NativeOperation.Diagnostics);

        internal string Compact(string text)
        {
            var raw = Native.Invoke(text, NativeOperation.Compact);
            var root = (List<object?>)MecariJsonReader.ParseValue(raw)!;
            if (root.Count != 4 || root[0] is not string normalized || root[1] is not long flags ||
                (flags & ~3L) != 0 || root[2] is not string || root[3] is not List<object?> tokens)
                throw new FormatException("Unknown compact root.");
            var original = Utf8Offsets.Build(text);
            var rewritten = Utf8Offsets.Build(normalized);
            int first = 0, second = 0;
            foreach (var item in tokens)
            {
                var t = (List<object?>)item!;
                if (t.Count != 14 || t[2] is not string || t[11] is not long semiotic ||
                    semiotic < 0 || semiotic > 1 || !(t[12] == null || t[12] is string))
                    throw new FormatException("Unknown compact token.");
                int Check(Utf8Offsets map, string input, int index, int limit)
                {
                    int i = map.ToUtf16((long)t[index]!), j = map.ToUtf16((long)t[index + 1]!);
                    if (i < limit || i > j || input.Substring(i, j - i) != (string)t[(index - 3) / 2]! ||
                        Utf8Offsets.CodePointIndex(input, i) != (long)t[index + 4]! ||
                        Utf8Offsets.CodePointIndex(input, j) != (long)t[index + 5]!)
                        throw new FormatException("Invalid compact range.");
                    return j;
                }
                first = Check(original, text, 3, first);
                second = Check(rewritten, normalized, 5, second);
                foreach (var p in (List<object?>)t[13]!)
                {
                    var part = (List<object?>)p!;
                    if (part.Count != 4 || part[0] is not string || part[1] is not long bits ||
                        (bits & ~15L) != 0 || part[3] is not List<object?>)
                        throw new FormatException("Unknown compact part.");
                }
            }
            return raw;
        }
    }
}

namespace UMecari.Interop
{
    internal sealed partial class NativeEngineHandle
    {
        internal unsafe string MarkupToCorpus(string markup, bool ltsv, bool ignoreAccent)
        {
            Require(3);
            AuxiliaryHandle.Validate(markup);
            using var text = new NativeBackend.Utf8Buffer(markup);
            using var format = new NativeBackend.Utf8Buffer(ltsv ? "ltsv" : "mcorpus");
            bool added = AddRef();
            try
            {
                fixed (byte* p = text.PinnableSpan, f = format.PinnableSpan)
                {
                    int code = mecari_engine_analyze_markup_corpus(_handle.DangerousGetHandle(), p,
                        (UIntPtr)(uint)text.Length, f, ignoreAccent ? 1u : 0u, out var buf, out var len, out var err);
                    return NativeBackend.TakeResult(code, buf, len, err, "mecari_engine_analyze_markup_corpus");
                }
            }
            finally { if (added) _handle.DangerousRelease(); }
        }

        internal unsafe IReadOnlyList<(MecariStatusCode, string)> PronunciationBatch(
            IReadOnlyList<string> texts, int workers, CancellationToken token)
        {
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            int count = texts.Count;
            if (count > (1 << 20) || count < 0) throw new ArgumentOutOfRangeException(nameof(texts));
            if (workers < 1) throw new ArgumentOutOfRangeException(nameof(workers));
            Require(token.CanBeCanceled ? 8u : 1u);
            var results = new (MecariStatusCode, string)[count];
            if (count == 0) return results;
            var encoding = new UTF8Encoding(false, true);
            var offsets = new IntPtr[count];
            var sizes = new UIntPtr[count];
            var inputs = new string[count];
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                inputs[i] = texts[i] ?? throw new ArgumentException("Null batch item.");
                total = checked(total + encoding.GetByteCount(inputs[i]));
            }
            var bytes = new byte[checked(total + 1)];
            bool added = AddRef();
            IntPtr batch = IntPtr.Zero, flag = IntPtr.Zero;
            try
            {
                if (token.CanBeCanceled)
                {
                    flag = Marshal.AllocHGlobal(sizeof(int));
                    mecari_cancel_flag_store(flag, 0);
                }
                using var registration = token.Register(() => mecari_cancel_flag_store(flag, 1));
                fixed (byte* start = bytes)
                fixed (IntPtr* strings = offsets)
                fixed (UIntPtr* lengths = sizes)
                {
                    int at = 0;
                    for (int i = 0; i < count; i++)
                    {
                        offsets[i] = (IntPtr)(start + at);
                        int n = encoding.GetBytes(inputs[i], 0, inputs[i].Length, bytes, at);
                        sizes[i] = (UIntPtr)(uint)n;
                        at += n;
                    }
                    int code = mecari_engine_analyze_batch(_handle.DangerousGetHandle(), strings, lengths,
                        (UIntPtr)(uint)count, 2, (uint)workers, flag, out batch, out var error);
                    string? reason = NativeBackend.TakeError(error);
                    if (code != 0 || batch == IntPtr.Zero)
                        throw new MecariAnalysisException(reason ?? "Batch failed.", (MecariStatusCode)code);
                }
                UIntPtr actual = mecari_batch_view(batch, out var statuses, out var ranges, out var data, out var length);
                if ((ulong)actual != (ulong)count || statuses == null || ranges == null ||
                    (data == null && length != UIntPtr.Zero) || ranges[0] != 0 || ranges[count] != (ulong)length)
                    throw new MecariAnalysisException("Invalid native batch view.");
                for (int i = 0; i < count; i++)
                {
                    if (ranges[i] > ranges[i + 1] || ranges[i + 1] > (ulong)length)
                        throw new MecariAnalysisException("Invalid native batch offsets.");
                    int n = checked((int)(ranges[i + 1] - ranges[i]));
                    results[i] = ((MecariStatusCode)statuses[i], n == 0 ? "" :
                        encoding.GetString(data + checked((int)ranges[i]), n));
                }
                return results;
            }
            finally
            {
                if (flag != IntPtr.Zero) Marshal.FreeHGlobal(flag);
                if (batch != IntPtr.Zero) mecari_batch_destroy(batch);
                if (added) _handle.DangerousRelease();
            }
        }
    }
}
