#nullable enable
using System;
using System.Collections.Generic;
using UMecari;

namespace UMecari.Core.Tests.Phonemes
{
    /// <summary>
    /// One pron part, mirroring the <c>Part</c> fake of pymecari <c>tests/unit/test_phonemes.py</c> (develop e574794):
    /// defaults phrase_start=False, accent_type=0, has_accent=True, is_special=False.
    /// </summary>
    internal readonly struct Part
    {
        public Part(string pron, bool phraseStart = false, int? accentType = 0, bool hasAccent = true, bool isSpecial = false)
        {
            Pron = pron; PhraseStart = phraseStart; AccentType = accentType; HasAccent = hasAccent; IsSpecial = isSpecial;
        }

        public string Pron { get; }
        public bool PhraseStart { get; }
        public int? AccentType { get; }
        public bool HasAccent { get; }
        public bool IsSpecial { get; }
    }

    /// <summary>Builders that mirror the helpers of pymecari <c>tests/unit/test_phonemes.py</c>.</summary>
    internal static class PhonemeTestData
    {
        public static string[] Sp(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        public static string Join(IReadOnlyList<string> tokens) => string.Join(" ", tokens);

        public static Part Start(string pron, int accent = 0) => new Part(pron, phraseStart: true, accentType: accent);

        public static Part Cont(string pron, int accent = 0) => new Part(pron, phraseStart: false, accentType: accent);

        public static Part Sil(string pron = "sil-s") => new Part(pron, hasAccent: false, accentType: null, isSpecial: true);

        public static Part Special(string pron) => new Part(pron, hasAccent: false, accentType: null, isSpecial: true);

        public static Part NoAccent(string pron) => new Part(pron, hasAccent: false, accentType: null);

        /// <summary>One token per part (pymecari <c>res(text, *parts, pitch=True)</c>).</summary>
        public static MecariAnalysisResult Res(string text, params Part[] parts) => Res(text, true, parts);

        public static MecariAnalysisResult Res(string text, bool pitch, params Part[] parts)
        {
            var tokens = new List<MecariToken>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                var part = new MecariPronPart(p.Pron, Array.Empty<string>(), p.IsSpecial, false, p.HasAccent,
                    p.PhraseStart, p.AccentType);
                tokens.Add(new MecariToken(i, p.Pron, p.Pron, string.Empty, 0, 0, 0, 0, 0, 0, 0, 0, false, null,
                    new[] { part }));
            }
            return new MecariAnalysisResult(text, text, false, pitch, string.Empty, tokens,
                Array.Empty<MecariAccentPhrase>(), null, null);
        }
    }
}
