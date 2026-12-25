#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UMecari.Interop;
using UMecari.Json;
using UMecari.Text;
using static UMecari.Interop.OptionalNative;

namespace UMecari
{
    /// <summary>One ICU edit in original and output UTF-16 coordinates, both end-exclusive.</summary>
    public readonly struct MecariEdit
    {
        public int Start { get; }
        public int End { get; }
        public int OutputStart { get; }
        public int OutputEnd { get; }
        public bool Changed { get; }

        internal MecariEdit(int start, int end, int first, int last, bool changed)
        {
            Start = start;
            End = end;
            OutputStart = first;
            OutputEnd = last;
            Changed = changed;
        }
    }

    public sealed class MecariConversion
    {
        public string Output { get; }
        public string? Diagnostics { get; }
        public IReadOnlyList<MecariEdit> Edits { get; }

        internal MecariConversion(string source, string json, bool kana = false)
        {
            var root = (Dictionary<string, object?>)MecariJsonReader.ParseValue(json)!;
            Output = (string)root["output"]!;
            Diagnostics = (string?)root["diagnostics"];
            var from = Utf8Offsets.Build(source);
            var to = Utf8Offsets.Build(Output);
            long prefix = (long)root["supported_prefix_bytes"]!;
            // Google returns only the first dictionary match, even on fully supported text.
            // Check all subsequent runs for dropped input, preserving insertion runs (e.g. 数符).
            from.ToUtf16(prefix);
            if (kana && source.Length != 0 && prefix == 0)
                throw new ArgumentException("Unsupported kana at UTF-16 index 0.", nameof(source));
            var edits = new List<MecariEdit>();
            long i = 0, j = 0;
            foreach (var item in (List<object?>)root["edits"]!)
            {
                var e = (Dictionary<string, object?>)item!;
                long a = (long)e["old_length"]!, b = (long)e["new_length"]!;
                if (a < 0 || b < 0 || (long)e["source_index"]! != i || (long)e["destination_index"]! != j)
                    throw new MecariAnalysisException("Non-contiguous edit stream.");
                long next = checked(i + a), dest = checked(j + b);
                if (kana && a > 0 && b == 0)
                    throw new ArgumentException($"Dropped input at UTF-16 index {from.ToUtf16(i)}.", nameof(source));
                edits.Add(new MecariEdit(from.ToUtf16(i), from.ToUtf16(next), to.ToUtf16(j),
                    to.ToUtf16(dest), (bool)e["has_change"]!));
                i = next;
                j = dest;
            }
            if (i != from.Utf8Length || j != to.Utf8Length)
                throw new MecariAnalysisException("Incomplete edit stream.");
            Edits = edits.AsReadOnly();
        }
    }

    internal enum AuxiliaryKind { Braille, Aligner, Foreign }

    internal sealed class AuxiliaryHandle : SafeHandle
    {
        private readonly AuxiliaryKind _kind;
        public override bool IsInvalid => handle == IntPtr.Zero;

        internal unsafe AuxiliaryHandle(AuxiliaryKind kind, byte[] model, byte[]? whitespace = null,
            byte[]? aligner = null) : base(IntPtr.Zero, true)
        {
            _kind = kind;
            if (model == null || model.Length == 0 || (kind == AuxiliaryKind.Braille &&
                (whitespace == null || whitespace.Length == 0)) || aligner?.Length == 0)
                throw new ArgumentException("A required model is empty or missing.");
            Require(kind == AuxiliaryKind.Aligner ? 4u : kind == AuxiliaryKind.Foreign ? 8u : 5u);
            fixed (byte* m = model, w = whitespace, a = aligner)
            {
                IntPtr ptr, err;
                UIntPtr n = (UIntPtr)(uint)model.Length;
                int code = kind == AuxiliaryKind.Braille
                    ? mecari_tenji_create(m, n, w, (UIntPtr)(uint)whitespace!.Length,
                        a, (UIntPtr)(uint)(aligner?.Length ?? 0), 0, out ptr, out err)
                    : kind == AuxiliaryKind.Aligner
                        ? mecari_pron_aligner_create(m, n, 0, out ptr, out err)
                        : mecari_foreign_to_kana_create(m, n, 0, out ptr, out err);
                SetHandle(ptr);
                var reason = NativeBackend.TakeError(err);
                if (code != 0 || IsInvalid)
                {
                    Dispose();
                    throw new MecariModelException(reason ?? $"Failed to load {kind} ({code}).");
                }
            }
        }

        protected override bool ReleaseHandle()
        {
            switch (_kind)
            {
                case AuxiliaryKind.Braille: mecari_tenji_destroy(handle); break;
                case AuxiliaryKind.Aligner: mecari_pron_aligner_destroy(handle); break;
                case AuxiliaryKind.Foreign: mecari_foreign_to_kana_destroy(handle); break;
            }
            return true;
        }

        internal static void Validate(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (Utf8Offsets.Build(text).HasLoneSurrogates) throw new ArgumentException("Unpaired surrogate.");
        }

        internal unsafe string Invoke(string text, string second = "", bool alternate = false, bool flag = false)
        {
            Validate(text);
            Validate(second);
            using var input = new NativeBackend.Utf8Buffer(text);
            using var other = new NativeBackend.Utf8Buffer(second);
            bool added = false;
            try
            {
                DangerousAddRef(ref added);
                fixed (byte* p = input.PinnableSpan, q = other.PinnableSpan)
                {
                    IntPtr buf, err;
                    UIntPtr len, n = (UIntPtr)(uint)input.Length, m = (UIntPtr)(uint)other.Length;
                    uint flags = flag ? 1u : 0u;
                    int code;
                    if (_kind == AuxiliaryKind.Aligner)
                        code = alternate
                            ? mecari_pron_aligner_to_pron(handle, p, n, q, m, flags, out buf, out len, out err)
                            : mecari_pron_aligner_align(handle, p, n, q, m, flags, out buf, out len, out err);
                    else if (_kind == AuxiliaryKind.Foreign)
                        code = mecari_foreign_to_kana_convert(handle, p, n, out buf, out len, out err);
                    else
                        code = alternate
                            ? mecari_tenji_japanese_to_tenji(handle, p, n, out buf, out len, out err)
                            : mecari_tenji_japanese_to_kana(handle, p, n, out buf, out len, out err);
                    return NativeBackend.TakeResult(code, buf, len, err, _kind.ToString());
                }
            }
            finally { if (added) DangerousRelease(); }
        }
    }

    /// <summary>Opt-in Google Tenji conversion. The two static rules need no model.</summary>
    public sealed class MecariBraille : IDisposable
    {
        private readonly AuxiliaryHandle _handle;

        public MecariBraille(byte[] tenji, byte[] whitespace, byte[]? aligner = null) =>
            _handle = new AuxiliaryHandle(AuxiliaryKind.Braille, tenji, whitespace, aligner);

        public static MecariConversion KanaToBraille(string spacedKana) => Rules(spacedKana, false);
        public static MecariConversion BrailleToHiragana(string text) => Rules(text, true);
        public MecariConversion ToSpacedKana(string text) => new MecariConversion(text, _handle.Invoke(text));
        public MecariConversion ToBraille(string text) => new MecariConversion(text, _handle.Invoke(text, alternate: true));
        public void Dispose() => _handle.Dispose();

        private static unsafe MecariConversion Rules(string text, bool reverse)
        {
            AuxiliaryHandle.Validate(text);
            Require(5);
            using var input = new NativeBackend.Utf8Buffer(text);
            fixed (byte* p = input.PinnableSpan)
            {
                IntPtr buf, err;
                UIntPtr len, n = (UIntPtr)(uint)input.Length;
                int code = reverse
                    ? mecari_tenji_to_hiragana(p, n, out buf, out len, out err)
                    : mecari_tenji_kana_to_tenji(p, n, out buf, out len, out err);
                return new MecariConversion(text, NativeBackend.TakeResult(code, buf, len, err, "Tenji"), !reverse);
            }
        }
    }

    public sealed class MecariPronAligner : IDisposable
    {
        private readonly AuxiliaryHandle _handle;
        public MecariPronAligner(byte[] model) => _handle = new AuxiliaryHandle(AuxiliaryKind.Aligner, model);

        public string ToPron(string surface, string reading, bool forBraille = false) =>
            _handle.Invoke(surface, reading, true, forBraille);

        public IReadOnlyList<(string Surface, string Reading)> Align(string surface, string reading,
            out long? cost, bool robust = false)
        {
            var data = (Dictionary<string, object?>)MecariJsonReader.ParseValue(
                _handle.Invoke(surface, reading, false, robust))!;
            cost = (long?)data["cost"];
            var result = new List<(string, string)>();
            foreach (var item in (List<object?>)data["alignment"]!)
            {
                var pair = (List<object?>)item!;
                result.Add(((string)pair[0]!, (string)pair[1]!));
            }
            return result.AsReadOnly();
        }

        public void Dispose() => _handle.Dispose();
    }

    public sealed class MecariForeignConverter : IDisposable
    {
        private readonly AuxiliaryHandle _handle;
        public MecariForeignConverter(byte[] model) => _handle = new AuxiliaryHandle(AuxiliaryKind.Foreign, model);
        public IReadOnlyList<(string Surface, string? Pron)> Convert(string text) => Parse(_handle.Invoke(text));
        internal static IReadOnlyList<(string Surface, string? Pron)> Parse(string json)
        {
            var result = new List<(string, string?)>();
            foreach (var item in (List<object?>)MecariJsonReader.ParseValue(json)!)
            {
                var word = (Dictionary<string, object?>)item!;
                result.Add(((string)word["surface"]!, (string?)word["pron"]));
            }
            return result.AsReadOnly();
        }

        public void Dispose() => _handle.Dispose();
    }
}
