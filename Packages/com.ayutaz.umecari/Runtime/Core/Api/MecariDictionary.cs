#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UMecari.Interop;
using UMecari.Json;
using UMecari.Text;

namespace UMecari
{
    public readonly struct MecariOverride
    {
        public int Start { get; }
        public int End { get; }
        public string Reading { get; }
        public int? Accent { get; }

        public MecariOverride(int start, int end, string reading, int? accent = null)
        {
            if (start < 0 || end <= start || accent < 0) throw new ArgumentOutOfRangeException();
            AuxiliaryHandle.Validate(reading);
            if (reading.Length == 0) throw new ArgumentException("Missing reading.");
            foreach (char c in reading)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || "{}()[]<>#\\^!*∅".IndexOf(c) >= 0)
                    throw new ArgumentException("Reserved reading character.");
            Start = start;
            End = end;
            Reading = reading;
            Accent = accent;
        }
    }

    /// <summary>One purpose-specific UTF-8 TSV dictionary. Later duplicate entries replace earlier ones.</summary>
    public sealed class MecariDictionary
    {
        private readonly SortedDictionary<string, MecariOverride> _entries =
            new SortedDictionary<string, MecariOverride>(StringComparer.Ordinal);
        public int DuplicateCount { get; private set; }

        public void Add(string surface, string reading, int? accent = null)
        {
            AuxiliaryHandle.Validate(surface);
            if (surface.Trim().Length == 0 || surface.Trim() != surface || surface.TrimStart().StartsWith("#", StringComparison.Ordinal) ||
                surface.IndexOfAny(new[] { '\t', '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("Invalid dictionary surface.");
            var entry = new MecariOverride(0, surface.Length, reading, accent);
            if (_entries.ContainsKey(surface)) DuplicateCount++;
            _entries[surface] = entry;
        }

        public static MecariDictionary Parse(string tsv)
        {
            var result = new MecariDictionary();
            int line = 0;
            foreach (var f in ScenarioTable.Parse(tsv, '\t'))
            {
                line++;
                if ((f.Length == 1 && string.IsNullOrWhiteSpace(f[0])) ||
                    f[0].TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                try
                {
                    if (f.Length != 2 && f.Length != 3) throw new FormatException("Expected 2 or 3 fields.");
                    result.Add(f[0], f[1].Trim(), f.Length == 3 && f[2].Trim() != ""
                        ? int.Parse(f[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture) : (int?)null);
                }
                catch (Exception e) when (e is ArgumentException || e is FormatException || e is OverflowException)
                {
                    throw new FormatException($"Dictionary line {line}: {e.Message}", e);
                }
            }
            return result;
        }

        public string ToTsv()
        {
            var rows = new List<string[]>();
            foreach (var pair in _entries)
                rows.Add(new[] { pair.Key, pair.Value.Reading,
                    pair.Value.Accent?.ToString(CultureInfo.InvariantCulture) ?? "" });
            return ScenarioTable.Write(rows, '\t');
        }

        public IReadOnlyList<MecariOverride> Match(string text, IEnumerable<MecariOverride>? overrides = null,
            bool wholeKanjiRun = false)
        {
            var map = Utf8Offsets.Build(text);
            var spans = overrides == null ? new List<MecariOverride>() : new List<MecariOverride>(overrides);
            spans.Sort((x, y) => x.Start.CompareTo(y.Start));
            int end = 0;
            foreach (var o in spans)
            {
                if (o.Start < end || o.Start >= o.End || !map.TryToUtf8(o.Start, out _) || !map.TryToUtf8(o.End, out _))
                    throw new ArgumentException("Overlapping override or invalid UTF-16 range.");
                end = o.End;
            }
            int next = 0;
            var result = new List<MecariOverride>();
            for (int i = 0; i < text.Length;)
            {
                int stop = next < spans.Count ? spans[next].Start : text.Length;
                if (i == stop)
                {
                    result.Add(spans[next]);
                    i = spans[next++].End;
                    continue;
                }
                MecariOverride best = default;
                foreach (var pair in _entries)
                {
                    int n = pair.Key.Length;
                    if (n <= best.End || n > stop - i || string.CompareOrdinal(text, i, pair.Key, 0, n) != 0) continue;
                    if (wholeKanjiRun && (HanBefore(text, i) || RubyBuilder.IsAttached(text, i) ||
                        RubyBuilder.IsAttached(text, i + n) ||
                        (i + n < text.Length && RubyBuilder.IsKanji(char.ConvertToUtf32(text, i + n))))) continue;
                    best = pair.Value;
                }
                if (best.End == 0) { i++; continue; }
                result.Add(new MecariOverride(i, i + best.End, best.Reading, best.Accent));
                i += best.End;
            }
            return result;
        }

        private static bool HanBefore(string text, int index)
        {
            while (index > 0)
            {
                index--;
                if (index > 0 && char.IsSurrogatePair(text, index - 1)) index--;
                if (!RubyBuilder.IsAttached(text, index))
                    return RubyBuilder.IsKanji(char.ConvertToUtf32(text, index));
            }
            return false;
        }
    }

    internal enum NativeOperation { Compact = 1, Pronunciation, Options, Markup, Foreign, Diagnostics, LtsvToMcorpus, LtsvToLtsv }

    public sealed partial class MecariAnalyzer
    {
        private NativeEngineHandle Native
        {
            get
            {
                ThrowIfDisposed();
                return _engine as NativeEngineHandle ?? throw new NotSupportedException("Requires a native engine with extended ABI.");
            }
        }

        public string AnalyzePronunciation(string text) => Native.Invoke(text, NativeOperation.Pronunciation);

        public IReadOnlyList<(string Surface, string? Pron)> ForeignToKana(string text) =>
            MecariForeignConverter.Parse(Native.Invoke(text, NativeOperation.Foreign));

        public MecariAnalysisResult Analyze(string text, bool normalizeInput, bool predictAccents)
        {
            uint flags = (normalizeInput ? 1u : 0u) | (predictAccents ? 2u : 0u);
            return MecariJsonParser.ParseAnalysis(Native.Invoke(text, NativeOperation.Options, flags),
                text, Backend, ModelInfo, _keepRawJson);
        }

        /// <summary>Constrain one line. Unannotated spans are analyzed by the native markup operation.</summary>
        public MecariAnalysisResult AnalyzeWith(string text, MecariDictionary dictionary,
            IEnumerable<MecariOverride>? overrides = null, bool ignoreAccent = false)
        {
            var selected = dictionary.Match(text, overrides);
            var original = Analyze(text);
            if (selected.Count == 0) return original;
            if (text.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ArgumentException("Constrained analysis requires a single line.");
            var markup = new StringBuilder();
            int cursor = 0;
            void Literal(int until)
            {
                for (; cursor < until; cursor++)
                {
                    char c = text[cursor];
                    if ("{}()[]<>#\\".IndexOf(c) >= 0) markup.Append('\\');
                    markup.Append(c);
                }
            }
            void Base(int until)
            {
                if (cursor == until) return;
                void AppendToken(MecariToken token, int offset)
                {
                    Literal(offset + token.End);
                    markup.Append('{');
                    bool first = true;
                    foreach (var part in token.PronParts)
                    {
                        if (string.IsNullOrEmpty(part.Pronunciation)) continue;
                        if (!first) markup.Append(' ');
                        first = false;
                        foreach (char c in part.Pronunciation)
                        {
                            if ("{}()[]<>#\\".IndexOf(c) >= 0) markup.Append('\\');
                            markup.Append(c);
                        }
                    }
                    markup.Append('}');
                }
                foreach (var token in original.Tokens)
                {
                    if (token.End <= cursor || token.Start >= until) continue;
                    if (token.Start >= cursor && token.End <= until) AppendToken(token, 0);
                    else
                    {
                        int offset = Math.Max(cursor, token.Start);
                        int length = Math.Min(until, token.End) - offset;
                        foreach (var fragment in Analyze(text.Substring(offset, length)).Tokens)
                            AppendToken(fragment, offset);
                    }
                }
                Literal(until);
            }
            foreach (var span in selected)
            {
                Base(span.Start);
                Literal(span.End);
                if (span.Accent is int accent)
                {
                    if (!ModelInfo.HasPitchAccent) throw new ArgumentException("Accent requires a pitch model.");
                    var moras = Backend.SplitMoras(span.Reading);
                    if (accent > moras.Count) throw new ArgumentException("Accent exceeds mora count.");
                    markup.Append("(^");
                    for (int i = 0; i < moras.Count; i++)
                    {
                        markup.Append(moras[i]);
                        if (i + 1 == accent) markup.Append('!');
                    }
                    markup.Append(')');
                }
                else markup.Append('{').Append(span.Reading).Append('}');
            }
            Base(text.Length);
            string json = Native.Invoke(markup.ToString(), NativeOperation.Markup, ignoreAccent ? 1u : 0u);
            var result = MecariJsonParser.ParseAnalysis(json, text, Backend, ModelInfo, _keepRawJson);
            if (result.NormalizedText != original.NormalizedText)
                throw new MecariAnalysisException("Override changed normalization. Expand the selected range.");
            return result;
        }
    }
}
