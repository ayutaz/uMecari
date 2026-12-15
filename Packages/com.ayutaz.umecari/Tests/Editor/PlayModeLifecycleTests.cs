using System.Collections;
using System.Text;
using NUnit.Framework;
using UMecari.Backend;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UMecari.Tests.Editor
{
    /// <summary>
    /// Enters and exits play mode repeatedly with an analyzer that is intentionally NOT
    /// disposed by user code, and checks that no analyzer survives play mode exit.
    ///
    /// With domain reload enabled the static registry is reset by the reload itself; with
    /// "Enter Play Mode Options" (domain reload disabled) the Unity layer (Runtime/Unity) is
    /// expected to call <see cref="MecariRuntime.ShutdownAll"/> when play mode exits.
    ///
    /// The enumerator body is unrolled and keeps no reference-type locals across the
    /// Enter/ExitPlayMode yields, because UTF has to restore it after a domain reload.
    /// The baseline is stored in SessionState for the same reason.
    /// </summary>
    public sealed class PlayModeLifecycleTests
    {
        private const string BaselineKey = "UMecari.Tests.Editor.PlayModeLifecycle.Baseline";

        // Keeps the play-mode analyzer reachable so it cannot be collected (and finalized) early.
        private static MecariAnalyzer s_LeakedAnalyzer;

        private static bool DomainReloadOnEnter =>
            !(EditorSettings.enterPlayModeOptionsEnabled
              && (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) != 0);

        [UnityTest]
        public IEnumerator EnterExitPlayMode_ThreeTimes_LeavesNoLiveAnalyzer()
        {
            Assume.That(Application.isPlaying, Is.False, "Must start in edit mode.");
            SessionState.SetInt(BaselineKey, MecariRuntime.LiveAnalyzerCount);

            // Cycle 1
            yield return new EnterPlayMode(DomainReloadOnEnter);
            CreateAnalyzerInPlayMode();
            yield return new ExitPlayMode();
            AssertNoLeak(1);

            // Cycle 2
            yield return new EnterPlayMode(DomainReloadOnEnter);
            CreateAnalyzerInPlayMode();
            yield return new ExitPlayMode();
            AssertNoLeak(2);

            // Cycle 3
            yield return new EnterPlayMode(DomainReloadOnEnter);
            CreateAnalyzerInPlayMode();
            yield return new ExitPlayMode();
            AssertNoLeak(3);

            SessionState.EraseInt(BaselineKey);
        }

        private static void CreateAnalyzerInPlayMode()
        {
            Assert.That(Application.isPlaying, Is.True, "Expected to be in play mode.");
            int before = MecariRuntime.LiveAnalyzerCount;

            s_LeakedAnalyzer = MecariAnalyzer.CreateFromBytes(
                Encoding.ASCII.GetBytes("uMecari-mock-model"),
                new MecariSettings { Backend = new MockBackend() });

            Assert.That(s_LeakedAnalyzer.Analyze("テスト").Text, Is.EqualTo("テスト"));
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.EqualTo(before + 1));
            // Intentionally not disposed: play mode exit must clean it up.
        }

        private static void AssertNoLeak(int cycle)
        {
            Assert.That(Application.isPlaying, Is.False, "Expected to be back in edit mode.");

            if (s_LeakedAnalyzer != null)
            {
                // No domain reload happened: the very same instance must have been disposed.
                Assert.That(s_LeakedAnalyzer.IsDisposed, Is.True,
                    $"Cycle {cycle}: analyzer created in play mode was not disposed on exit. " +
                    "Runtime/Unity should call MecariRuntime.ShutdownAll() on play mode exit.");
                s_LeakedAnalyzer = null;
            }

            // Normally 0. Analyzers owned by edit-mode tooling (e.g. an open Analyzer window)
            // are tolerated, so compare against the edit-mode baseline instead.
            int baseline = SessionState.GetInt(BaselineKey, 0);
            Assert.That(MecariRuntime.LiveAnalyzerCount, Is.LessThanOrEqualTo(baseline),
                $"Cycle {cycle}: live analyzers leaked across play mode exit (baseline {baseline}).");
        }
    }
}
