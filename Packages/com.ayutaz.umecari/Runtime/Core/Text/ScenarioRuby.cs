#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using UMecari.Text;

namespace UMecari
{
    public enum RubyFormat { Parentheses, Html, RubyTextMeshPro, TextMeshProRuby }

    [Serializable]
    public sealed class ScenarioRuby
    {
        public int start, end;
        public string reading = "";
        public string origin = "model";

        public ScenarioRuby(int start, int end, string reading, string origin = "model")
        {
            this.start = start;
            this.end = end;
            this.reading = reading;
            this.origin = origin;
        }

        /// <summary>Analyze only unprotected runs. The source remains the coordinate system.</summary>
        public static List<ScenarioRuby> Generate(string text, MecariAnalyzer analyzer, MecariDictionary dictionary,
            bool wholeKanjiRun = true, RubyOptions? options = null)
        {
            if (analyzer.ModelInfo.PronType != MecariPronType.Readings || !analyzer.Backend.IsRealInference)
                throw new ArgumentException("A real readings model is required.");
            options ??= new RubyOptions { KanjiOnly = true };
            var result = new List<ScenarioRuby>();
            void Analyze(int i, int end)
            {
                if (end <= i) return;
                string slice = text.Substring(i, end - i);
                if (!RubyBuilder.NeedsRuby(slice, options.KanjiOnly)) return;
                foreach (var s in RubyBuilder.Build(analyzer.Analyze(slice), options))
                {
                    if (s.HasRuby) result.Add(new ScenarioRuby(i, i + s.Text.Length, s.Ruby!));
                    i += s.Text.Length;
                }
                if (i != end) throw new FormatException("Token reconstruction failed.");
            }
            foreach (var run in PlainRuns(text))
            {
                int i = run.Start;
                foreach (var entry in dictionary.Match(text.Substring(i, run.End - i), null, wholeKanjiRun))
                {
                    int first = run.Start + entry.Start;
                    Analyze(i, first);
                    i = run.Start + entry.End;
                    result.Add(new ScenarioRuby(first, i, entry.Reading, "dictionary"));
                }
                Analyze(i, run.End);
            }
            // The engine may return an IVS or a combining mark as a separate unannotated token.
            // Keep the suffix with its original base, without changing native offsets or the reading.
            foreach (var span in result)
                while (RubyBuilder.IsAttached(text, span.end))
                    span.end += char.IsSurrogatePair(text, span.end) ? 2 : 1;
            Validate(text, result);
            return result;
        }

        static bool IsKnownTag(string tag) => tag is "color" or "size" or "link" or "b" or "i" or "u" or
            "s" or "nobr" or "ruby" or "r" or "rt" or "noparse" or "sprite" or "br" or "space";

        internal static IEnumerable<(int Start, int End)> PlainRuns(string text)
        {
            int start = 0;
            var stack = new Stack<string>();
            int protectedDepth = 0;
            for (int i = 0; i < text.Length;)
            {
                int j = i;
                char c = text[i];
                bool visible = protectedDepth == 0;
                if (c == '\n' || c == '\r') j++;
                else if (c == '\\')
                {
                    j++;
                    if (j < text.Length) j += char.IsSurrogatePair(text, j) ? 2 : 1;
                    if (j < text.Length && text[j] == '[')
                    {
                        j = text.IndexOf(']', j) + 1;
                        if (j == 0) throw new FormatException($"Unclosed control at {i}.");
                    }
                }
                else if (c == '{')
                {
                    int depth = 0;
                    do
                    {
                        if (text[j] == '{') depth++;
                        if (text[j++] == '}') depth--;
                    } while (depth > 0 && j < text.Length);
                    if (depth > 0) throw new FormatException($"Unclosed variable at {i}.");
                }
                else if (c == '}' && visible) throw new FormatException($"Unexpected closing brace at {i}.");
                else if (c == '<' && i + 1 < text.Length && (text[i + 1] == '/' ||
                    (text[i + 1] >= 'A' && text[i + 1] <= 'Z') || (text[i + 1] >= 'a' && text[i + 1] <= 'z')))
                {
                    bool closing = text[++j] == '/';
                    if (closing) j++;
                    int a = j;
                    while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '-')) j++;
                    string tag = text.Substring(a, j - a).ToLowerInvariant();
                    // A less-than comparison such as x<y is ordinary dialogue.
                    if (!closing && j > a && (j == text.Length || char.IsWhiteSpace(text[j])) &&
                        !IsKnownTag(tag) && text.IndexOf('>', j) < 0)
                    {
                        i++;
                        continue;
                    }
                    char quote = '\0';
                    for (; j < text.Length; j++)
                    {
                        if (quote != '\0') { if (text[j] == quote) quote = '\0'; }
                        else if (text[j] == '"' || text[j] == '\'') quote = text[j];
                        else if (text[j] == '>') break;
                    }
                    if (j == text.Length) throw new FormatException($"Unclosed tag at {i}.");
                    bool protect = tag == "ruby" || tag == "r" || tag == "rt" || tag == "noparse";
                    if (closing)
                    {
                        if (stack.Count == 0 || stack.Pop() != tag) throw new FormatException($"Mismatched tag at {i}.");
                        if (protect) protectedDepth--;
                    }
                    else if (text[j - 1] != '/' && tag != "sprite" && tag != "br" && tag != "space")
                    {
                        if (!IsKnownTag(tag))
                            throw new FormatException($"Unknown tag at {i}.");
                        stack.Push(tag);
                        if (protect) protectedDepth++;
                    }
                    j++;
                }
                else { i++; continue; }
                if (visible && start < i) yield return (start, i);
                start = i = j;
            }
            if (stack.Count > 0) throw new FormatException("Unclosed rich text.");
            if (start < text.Length) yield return (start, text.Length);
        }

        public static void Validate(string text, IReadOnlyList<ScenarioRuby> spans)
        {
            var map = Utf8Offsets.Build(text);
            if (map.HasLoneSurrogates) throw new FormatException("Invalid UTF-16.");
            var runs = new List<(int Start, int End)>(PlainRuns(text));
            int last = 0;
            foreach (var s in spans)
            {
                if (s.start < last || s.end <= s.start || !map.TryToUtf8(s.start, out _) || !map.TryToUtf8(s.end, out _) ||
                    RubyBuilder.IsAttached(text, s.start) || RubyBuilder.IsAttached(text, s.end) ||
                    !runs.Exists(r => r.Start <= s.start && s.end <= r.End))
                    throw new FormatException("Overlapping, protected or invalid ruby range.");
                if (s.reading.Length != 0) _ = new MecariOverride(s.start, s.end, s.reading);
                last = s.end;
            }
        }

        /// <summary>Only pass trusted author text to rich-text components. Disable rich text for chat.</summary>
        public static string Format(string text, IReadOnlyList<ScenarioRuby> spans,
            RubyFormat format = RubyFormat.Parentheses, int completedGrade = 0)
        {
            if (completedGrade < 0 || completedGrade > 6) throw new ArgumentOutOfRangeException(nameof(completedGrade));
            Validate(text, spans);
            var output = new StringBuilder();
            int at = 0;
            string Escape(string s) => format == RubyFormat.Html ? System.Net.WebUtility.HtmlEncode(s) : s;
            foreach (var s in spans)
            {
                string word = text.Substring(s.start, s.end - s.start);
                if (s.reading == "" || (completedGrade > 0 && !MecariGrades.NeedsRuby(word, completedGrade))) continue;
                output.Append(Escape(text.Substring(at, s.start - at)));
                output.Append(format switch
                {
                    RubyFormat.Html => $"<ruby>{Escape(word)}<rt>{Escape(s.reading)}</rt></ruby>",
                    RubyFormat.RubyTextMeshPro => $"<ruby={s.reading}>{word}</ruby>",
                    RubyFormat.TextMeshProRuby => $"<r={s.reading}>{word}</r>",
                    _ => $"{word}({s.reading})"
                });
                at = s.end;
            }
            return output.Append(Escape(text.Substring(at))).ToString();
        }
    }
}
