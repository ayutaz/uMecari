#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari.Phonemes
{
    /// <summary>
    /// OPTIONAL, HEURISTIC vowel devoicing (i/u → I/U). Off by default everywhere.
    /// Port of pymecari <c>devoice_vowels</c> (<c>src/pymecari/phonemes.py</c>, develop b481dc9).
    /// </summary>
    /// <remarks>
    /// Mecari does not predict vowel devoicing; this is a simple rule, not OpenJTalk's rule set:
    /// <list type="bullet">
    /// <item><description>only <c>i</c> / <c>u</c>;</description></item>
    /// <item><description>preceded by a voiceless consonant (k ky kw s sh t ty ch ts h hy f fy p py);</description></item>
    /// <item><description>followed by a voiceless consonant or <c>cl</c>, or by the end of the utterance / a pause
    /// (<c>pau</c>, <c>_</c>, <c>$</c>), but not before <c>?</c>;</description></item>
    /// <item><description>never two devoiced vowels in a row.</description></item>
    /// </list>
    /// Prosody symbols <c>[ ] #</c> and <c>^</c> are ignored when looking at neighbours.
    /// </remarks>
    public static class MecariDevoicing
    {
        private static readonly HashSet<string> VoicelessOnsets = new HashSet<string>(StringComparer.Ordinal)
        {
            "k", "ky", "kw", "s", "sh", "t", "ty", "ch", "ts", "h", "hy", "f", "fy", "p", "py",
        };

        /// <summary>Returns a copy of <paramref name="tokens"/> with likely devoiced vowels upper-cased.</summary>
        public static IReadOnlyList<string> Apply(IReadOnlyList<string> tokens)
        {
            if (tokens is null) throw new ArgumentNullException(nameof(tokens));
            var output = new string[tokens.Count];
            for (int i = 0; i < output.Length; i++) output[i] = tokens[i];

            int? lastDevoicedAt = null;
            int? prevVowelIdx = null;
            for (int i = 0; i < output.Length; i++)
            {
                string tok = output[i];
                if (!MecariKanaTable.IsVowel(tok)) continue;
                if (tok == "i" || tok == "u")
                {
                    string? prev = Neighbour(output, i, -1);
                    string? next = Neighbour(output, i, +1);
                    bool followsOk = next == null || VoicelessOnsets.Contains(next)
                        || next == "cl" || next == MecariKanaTable.Pause || next == "_" || next == "$";
                    bool consecutive = lastDevoicedAt != null && lastDevoicedAt == prevVowelIdx;
                    if (prev != null && VoicelessOnsets.Contains(prev) && followsOk && !consecutive)
                    {
                        output[i] = tok == "i" ? "I" : "U";
                        lastDevoicedAt = i;
                    }
                }
                prevVowelIdx = i;
            }
            return output;
        }

        private static string? Neighbour(string[] tokens, int start, int step)
        {
            for (int j = start + step; j >= 0 && j < tokens.Length; j += step)
            {
                string t = tokens[j];
                if (t != "[" && t != "]" && t != "#" && t != "^") return t;
            }
            return null;
        }
    }
}
