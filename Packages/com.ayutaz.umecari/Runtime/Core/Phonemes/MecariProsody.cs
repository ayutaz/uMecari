#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari.Phonemes
{
    /// <summary>Which rule set inserts the prosody symbols.</summary>
    public enum MecariProsodyStyle
    {
        /// <summary>
        /// piper-plus' exact conditions (independent ifs, in the order <c>]</c>, <c>#</c>, <c>[</c>), including its
        /// <c>#</c> condition <c>a2 == a3 &amp;&amp; a2_next == 1</c>, which in practice fires only around one-mora
        /// accent phrases (and after each of their phonemes). Use this for models trained with piper-plus.
        /// </summary>
        PiperPlus = 0,

        /// <summary>
        /// ESPnet <c>pyopenjtalk_g2p_prosody</c> (Kurihara et al. 2021): an elif chain with <c>#</c> after the
        /// last phoneme of every accent phrase that is not followed by a pause.
        /// </summary>
        Espnet = 1,
    }

    /// <summary>Options of <see cref="MecariPhonemizer.ToPhonemes(MecariAnalysisResult, MecariPhonemeOptions?)"/>.</summary>
    public sealed class MecariPhonemeOptions
    {
        /// <summary>Replace <c>N</c> with <c>N_m</c>/<c>N_n</c>/<c>N_ng</c>/<c>N_uvular</c> (piper-plus). Default false.</summary>
        public bool NVariants { get; set; }

        /// <summary>Apply the heuristic <see cref="MecariDevoicing"/>. Default false.</summary>
        public bool Devoice { get; set; }

        /// <summary>Use the pyopenjtalk-plus table additions (クァ → kw a, フュ → fy u, ...). Default false.</summary>
        public bool Extended { get; set; }
    }

    /// <summary>Options of <see cref="MecariPhonemizer.ToProsodySymbols(MecariAnalysisResult, MecariProsodyOptions?)"/>.</summary>
    public sealed class MecariProsodyOptions
    {
        /// <summary>Replace <c>N</c> with piper-plus' variants. Default true (piper-plus always does).</summary>
        public bool NVariants { get; set; } = true;

        /// <summary>Apply the heuristic <see cref="MecariDevoicing"/>. Default false.</summary>
        public bool Devoice { get; set; }

        /// <summary>Use the pyopenjtalk-plus table additions. Default false.</summary>
        public bool Extended { get; set; }

        /// <summary>Default <see cref="MecariProsodyStyle.PiperPlus"/>.</summary>
        public MecariProsodyStyle Style { get; set; } = MecariProsodyStyle.PiperPlus;
    }

    /// <summary>
    /// One mora with OpenJTalk-like A1/A2/A3 accent features (pymecari <c>MoraProsody</c>).
    /// </summary>
    public sealed class MecariMoraProsody
    {
        internal MecariMoraProsody(string mora, IReadOnlyList<string> phonemes, int phraseIndex,
            int a1, int a2, int a3, int accentType, int moraCount, bool high, bool pauseBefore, bool hasAccentInfo)
        {
            Mora = mora; Phonemes = phonemes; PhraseIndex = phraseIndex;
            A1 = a1; A2 = a2; A3 = a3;
            AccentType = accentType; MoraCount = moraCount; High = high; PauseBefore = pauseBefore;
            HasAccentInfo = hasAccentInfo;
        }

        /// <summary>The mora in katakana, as split by Mecari (e.g. "キョ").</summary>
        public string Mora { get; }

        /// <summary>Phonemes of this mora (no devoicing, <c>N</c> not specialised). May be empty (ー after a pause).</summary>
        public IReadOnlyList<string> Phonemes { get; }

        /// <summary>0-based index of the accent phrase in the result.</summary>
        public int PhraseIndex { get; }

        /// <summary><c>A2 - AccentType</c>, or <c>A2 - MoraCount</c> for heiban and, as a placeholder, for a phrase
        /// without accent information (<see cref="HasAccentInfo"/> false). 0 = nucleus (or the last mora of a flat /
        /// unknown phrase). Not clipped to ±49. Same value as pymecari <c>MoraProsody.a1</c>.</summary>
        public int A1 { get; }

        /// <summary>1-based mora position in the accent phrase (forward).</summary>
        public int A2 { get; }

        /// <summary>1-based mora position in the accent phrase (backward; 1 = last mora).</summary>
        public int A3 { get; }

        /// <summary>
        /// Phrase-level nucleus mora (1-based), 0 = heiban <b>only when <see cref="HasAccentInfo"/> is true</b>.
        /// When <see cref="HasAccentInfo"/> is false the accent is unknown and this is 0 as a placeholder: do not read
        /// it as heiban. pymecari <c>MoraProsody.accent_type</c> = <c>HasAccentInfo ? AccentType : None</c>.
        /// </summary>
        public int AccentType { get; }

        /// <summary>
        /// False when Mecari gave no accent information for this mora's accent phrase (the counterpart of
        /// <see cref="MecariAccentPhrase.AccentType"/> == null), e.g. a word longer than upstream's accent limit
        /// (<c>has_accent == false</c> parts). Then <see cref="AccentType"/> is 0 (placeholder), <see cref="A1"/> is
        /// computed as for heiban, <see cref="High"/> is false for every mora, and
        /// <see cref="MecariPhonemizer.ToProsodySymbols(MecariAnalysisResult)"/> emits no <c>[</c> / <c>]</c> for the
        /// phrase (only <c>#</c> / <c>_</c> boundaries). Same rule as pymecari (b481dc9), which reports these moras
        /// with <c>accent_type</c> and <c>high</c> of <c>None</c> instead of a separate flag.
        /// </summary>
        public bool HasAccentInfo { get; }

        /// <summary>Number of moras in the phrase.</summary>
        public int MoraCount { get; }

        /// <summary>Tokyo-style pitch: the first mora is high only for accent 1; later moras are high up to the
        /// nucleus (all of them for heiban). False for every mora when <see cref="HasAccentInfo"/> is false
        /// (pymecari <c>MoraProsody.high</c> = <c>HasAccentInfo ? High : None</c>).</summary>
        public bool High { get; }

        /// <summary>A pause (Mecari <c>sil*</c> / <c>*</c> pron) precedes this mora.</summary>
        public bool PauseBefore { get; }

        public override string ToString() => $"{Mora} a1={A1} a2={A2} a3={A3}";
    }

    /// <summary>
    /// Accent phrases and A1/A2/A3 computed from Mecari's pron parts. Port of pymecari
    /// <c>src/pymecari/phonemes.py</c> (develop b481dc9) <c>_build_phrases</c>, <c>mora_prosody</c> and
    /// <c>_symbols_for_mora_stream</c>.
    /// </summary>
    /// <remarks>
    /// Accent semantics (Mecari): <see cref="MecariPronPart.AccentType"/> is the down-pitch mora index within that
    /// part (1-based; 0 = no fall inside the part). A part with <see cref="MecariPronPart.PhraseStart"/> (and
    /// <see cref="MecariPronPart.HasAccent"/>) begins a new phrase; a pause also ends the phrase. The phrase nucleus is
    /// the number of moras of the phrase before the part plus the part's accent type; the first non-zero, in-range
    /// value in the phrase wins. Phrases are built from the pron parts directly (not from
    /// <see cref="MecariAnalysisResult.AccentPhrases"/>) so that the result matches pymecari exactly. A phrase without
    /// accent information is not treated as heiban (<see cref="MecariMoraProsody.HasAccentInfo"/>; pymecari: None),
    /// and the marks of a mora without phonemes are kept (docs/PHONEMES.md).
    /// </remarks>
    public static class MecariProsody
    {
        private sealed class Phrase
        {
            public readonly List<string> Moras = new List<string>();
            public int Accent;
            public bool PauseBefore;
            /// <summary>Some part of the phrase has accent information.</summary>
            public bool AnyAccent;
            /// <summary>A regular part without accent information was added before any nucleus was found.</summary>
            public bool UnknownBeforeNucleus;

            /// <summary>
            /// pymecari <c>_Phrase.accent_known</c> (same rule as <see cref="Json.MecariJsonParser.BuildAccentPhrases"/>):
            /// known when some part has accent information and no part without it precedes the nucleus.
            /// </summary>
            public bool HasAccentInfo => AnyAccent && !UnknownBeforeNucleus;
        }

        /// <summary>sil, sil-s, sil-m, sil-l; "*" (unknown) is also read as a pause by the upstream TTS pipeline.</summary>
        internal static bool IsPausePron(string pron) => pron.StartsWith("sil", StringComparison.Ordinal) || pron == "*";

        internal static bool IsSpecialPron(string pron) =>
            pron == "∅" || pron == "*" || pron.StartsWith("sil", StringComparison.Ordinal);

        /// <summary>
        /// Per-mora accent features (pymecari <c>mora_prosody</c>).
        /// </summary>
        /// <exception cref="MecariException">The result comes from a model without pitch accent.</exception>
        public static IReadOnlyList<MecariMoraProsody> ComputeMoras(MecariAnalysisResult result, bool extended = false)
        {
            if (result is null) throw new ArgumentNullException(nameof(result));
            RequirePitch(result);
            var table = MecariKanaTable.Get(extended);
            var output = new List<MecariMoraProsody>();
            string? prev = null;
            var phrases = BuildPhrases(result);
            for (int p = 0; p < phrases.Count; p++)
            {
                var phrase = phrases[p];
                int count = phrase.Moras.Count;
                bool known = phrase.HasAccentInfo;
                int acc = known ? phrase.Accent : 0;
                for (int i = 1; i <= count; i++)
                {
                    string mora = phrase.Moras[i - 1];
                    var phs = MecariKanaTable.MoraToPhonemes(mora, i == 1 && phrase.PauseBefore ? null : prev, table);
                    if (phs.Length > 0) prev = phs[phs.Length - 1];
                    bool high = known && (i == 1 ? acc == 1 : (acc == 0 || i <= acc));
                    output.Add(new MecariMoraProsody(mora, phs, p, i - (acc != 0 ? acc : count), i, count - i + 1,
                        acc, count, high, phrase.PauseBefore && i == 1, known));
                }
            }
            return output;
        }

        internal static void RequirePitch(MecariAnalysisResult result)
        {
            if (!result.HasPitchAccent)
            {
                throw new MecariException(
                    "This function needs a pitch-accent model result (e.g. prons_pitch); got a result without pitch accents" +
                    (result.Model?.Name != null ? $" (model '{result.Model.Name}')" : string.Empty) + ".");
            }
        }

        /// <summary>Flat phonemes (pymecari <c>to_phonemes</c> before devoicing / N variants).</summary>
        internal static List<string> FlatPhonemes(MecariAnalysisResult result, bool extended)
        {
            var table = MecariKanaTable.Get(extended);
            var output = new List<string>();
            foreach (var phrase in BuildPhrases(result))
            {
                if (phrase.PauseBefore && output.Count > 0) output.Add(MecariKanaTable.Pause);
                string? prev = phrase.PauseBefore ? null : (output.Count > 0 ? output[output.Count - 1] : null);
                foreach (var mora in phrase.Moras)
                {
                    var phs = MecariKanaTable.MoraToPhonemes(mora, prev, table);
                    output.AddRange(phs);
                    if (phs.Length > 0) prev = phs[phs.Length - 1];
                }
            }
            return output;
        }

        /// <summary>Phonemes with prosody symbols but without <c>^</c> and the end marker.</summary>
        internal static List<string> SymbolBody(IReadOnlyList<MecariMoraProsody> seq, MecariProsodyStyle style)
        {
            var tokens = new List<string>(seq.Count * 3);
            for (int k = 0; k < seq.Count; k++)
            {
                var m = seq[k];
                if (m.PauseBefore && tokens.Count > 0) tokens.Add("_");
                bool hasNext = k + 1 < seq.Count && !seq[k + 1].PauseBefore;
                // -1 stands for a following pau / sil label (A:xx).
                int a2NextMora = hasNext ? seq[k + 1].A2 : -1;
                if (m.Phonemes.Count == 0)
                {
                    // A mora without phonemes (ー at the start or after a pause)
                    // still ends where its marks belong, so they are attached after the previous token instead of
                    // being dropped (e.g. the "]" of a nucleus on that mora).
                    AddMarks(tokens, m, a2NextMora, true, style);
                    continue;
                }
                for (int j = 0; j < m.Phonemes.Count; j++)
                {
                    tokens.Add(m.Phonemes[j]);
                    // One OpenJTalk label per phoneme: the next label is the next phoneme of the same mora
                    // unless this is the mora's last one.
                    bool last = j + 1 == m.Phonemes.Count;
                    int a2Next = last ? a2NextMora : m.A2;
                    AddMarks(tokens, m, a2Next, last, style);
                }
            }
            return tokens;
        }

        private static void AddMarks(List<string> tokens, MecariMoraProsody m, int a2Next, bool lastInMora, MecariProsodyStyle style)
        {
            // No pitch marks ("[" / "]") for a phrase without accent information;
            // the phrase boundary "#" is still emitted.
            bool pitch = m.HasAccentInfo;
            if (style == MecariProsodyStyle.PiperPlus) PiperPlusMarks(tokens, m.A1, m.A2, m.A3, a2Next, pitch);
            else EspnetMarks(tokens, m.A1, m.A2, m.A3, a2Next, lastInMora, pitch);
        }

        private static void PiperPlusMarks(List<string> tokens, int a1, int a2, int a3, int a2Next, bool pitch)
        {
            if (pitch && a1 == 0 && a2Next == a2 + 1) tokens.Add("]");
            if (a2 == a3 && a2Next == 1) tokens.Add("#");
            if (pitch && a2 == 1 && a2Next == a2 + 1) tokens.Add("[");
        }

        private static void EspnetMarks(List<string> tokens, int a1, int a2, int a3, int a2Next, bool lastInMora, bool pitch)
        {
            if (a3 == 1 && a2Next == 1 && lastInMora) tokens.Add("#");
            else if (pitch && a1 == 0 && a2Next == a2 + 1) tokens.Add("]");
            else if (pitch && a2 == 1 && a2Next == a2 + 1) tokens.Add("[");
        }

        private static List<Phrase> BuildPhrases(MecariAnalysisResult result)
        {
            var phrases = new List<Phrase>();
            Phrase? cur = null;
            bool pendingPause = false;
            foreach (var token in result.Tokens)
            {
                foreach (var part in token.PronParts)
                {
                    string pron = part.Pronunciation;
                    if (part.IsSpecial || IsSpecialPron(pron))
                    {
                        if (IsPausePron(pron))
                        {
                            cur = null;
                            pendingPause = phrases.Count > 0;
                        }
                        continue;
                    }
                    var local = MecariKanaTable.SplitMoras(MecariKanaTable.ToKatakana(pron), keepNonKana: false);
                    if (local.Count == 0) continue;

                    bool attach = false;
                    if (cur != null && cur.Moras.Count > 0 && local[0].Length > 0 && MecariKanaTable.IsYoon(local[0][0]))
                    {
                        string lastMora = cur.Moras[cur.Moras.Count - 1];
                        char lastChar = lastMora[lastMora.Length - 1];
                        attach = MecariKanaTable.IsKana(lastChar) && !MecariKanaTable.IsNoYoonAfter(lastChar);
                    }
                    bool startsPhrase = part.HasAccent && part.PhraseStart && !attach;
                    if (cur == null || startsPhrase)
                    {
                        cur = new Phrase { PauseBefore = pendingPause };
                        phrases.Add(cur);
                        pendingPause = false;
                        attach = false;
                    }

                    int baseCount = cur.Moras.Count;
                    int firstIndex;
                    if (attach)
                    {
                        cur.Moras[baseCount - 1] += local[0];
                        for (int i = 1; i < local.Count; i++) cur.Moras.Add(local[i]);
                        firstIndex = baseCount; // local mora 1 -> phrase mora `baseCount`
                    }
                    else
                    {
                        cur.Moras.AddRange(local);
                        firstIndex = baseCount + 1;
                    }

                    if (!part.HasAccent)
                    {
                        // A part without accent information (e.g. a word longer
                        // than upstream's accent limit) makes the phrase accent unknown unless the nucleus was
                        // already found before it.
                        if (cur.Accent == 0) cur.UnknownBeforeNucleus = true;
                        continue;
                    }
                    cur.AnyAccent = true;
                    int accentType = part.AccentType ?? 0;
                    if (accentType > 0 && accentType <= local.Count && cur.Accent == 0 && !cur.UnknownBeforeNucleus)
                    {
                        cur.Accent = firstIndex + accentType - 1;
                    }
                }
            }
            return phrases;
        }
    }
}
