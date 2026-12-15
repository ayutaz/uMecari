using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari.Phonemes;
using UnityEngine.TestTools;

namespace UMecari.Tests
{
    /// <summary>
    /// Real-inference smoke tests on the native backend. Every test is ignored (not failed)
    /// when the native library or the model file is not available on this machine.
    /// Model files are looked up in -umecariTestModelDir, UMECARI_TEST_MODEL_DIR or Application.persistentDataPath/uMecari.
    /// </summary>
    public sealed class NativeBackendTests
    {
        private const string SampleText = "今日はいい天気ですね。";

        private readonly List<MecariAnalyzer> _created = new List<MecariAnalyzer>();

        [TearDown]
        public void TearDown()
        {
            foreach (MecariAnalyzer a in _created) a.Dispose();
            _created.Clear();
        }

        private MecariAnalyzer Create(MecariModel model)
        {
            MecariAnalyzer analyzer = TestModels.CreateNativeAnalyzerOrIgnore(model);
            _created.Add(analyzer);
            return analyzer;
        }

        [Test]
        public void PronsPitch_Analyze_ProducesTokensPronunciationAndAccentPhrases()
        {
            MecariAnalyzer analyzer = Create(MecariModel.PronsPitch);
            Assert.That(analyzer.Backend.IsRealInference, Is.True);

            MecariAnalysisResult result = analyzer.Analyze(SampleText);

            Assert.That(result.Text, Is.EqualTo(SampleText));
            Assert.That(result.HasPitchAccent, Is.True);
            Assert.That(result.Tokens.Count, Is.GreaterThan(0));
            Assert.That(result.Pronunciation, Is.Not.Empty);
            Assert.That(result.AccentPhrases.Count, Is.GreaterThan(0));

            foreach (MecariToken token in result.Tokens)
            {
                Assert.That(token.Surface, Is.EqualTo(result.Text.Substring(token.Start, token.End - token.Start)),
                    $"Token #{token.Index} surface does not match its UTF-16 offsets.");
            }
            foreach (MecariAccentPhrase phrase in result.AccentPhrases)
            {
                Assert.That(phrase.Text, Is.EqualTo(result.Text.Substring(phrase.Start, phrase.End - phrase.Start)),
                    $"Accent phrase #{phrase.Index} text does not match its UTF-16 offsets.");
            }
        }

        [Test]
        public void Readings_Analyze_HasNoAccentPhrases()
        {
            MecariAnalyzer analyzer = Create(MecariModel.Readings);

            MecariAnalysisResult result = analyzer.Analyze(SampleText);

            Assert.That(result.HasPitchAccent, Is.False);
            Assert.That(result.Tokens.Count, Is.GreaterThan(0));
            Assert.That(result.Pronunciation, Is.Not.Empty);
            Assert.That(result.AccentPhrases, Is.Empty);
        }

        [Test]
        public void PronsPitch_Phonemizer_ProducesPhonemes()
        {
            MecariAnalyzer analyzer = Create(MecariModel.PronsPitch);

            MecariAnalysisResult result = analyzer.Analyze(SampleText);
            IReadOnlyList<string> phonemes = MecariPhonemizer.ToPhonemes(result);

            Assert.That(phonemes, Is.Not.Null);
            Assert.That(phonemes.Count, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator PronsPitch_AnalyzeAsync_MatchesSync()
        {
            MecariAnalyzer analyzer = Create(MecariModel.PronsPitch);
            MecariAnalysisResult sync = analyzer.Analyze(SampleText);

            Task<MecariAnalysisResult> task = analyzer.AnalyzeAsync(SampleText);
            yield return TestModels.WaitForTask(task);

            Assert.That(task.Status, Is.EqualTo(TaskStatus.RanToCompletion), $"Task failed: {TestModels.GetTaskException(task)}");
            Assert.That(task.Result.Pronunciation, Is.EqualTo(sync.Pronunciation));
            Assert.That(task.Result.Tokens.Count, Is.EqualTo(sync.Tokens.Count));
        }
    }
}
