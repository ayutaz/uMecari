"""Check a single test process against source-reviewed suite minima and identities."""
import argparse
from collections import Counter
from datetime import datetime, timezone
from pathlib import Path
import xml.etree.ElementTree as ET

EDITOR = "UMecari.Tests.Editor.EditorSmokeTests."
WEBGL = "UMecari.Tests.Editor.MecariWebGLPluginSelectorTests."
# Fixed from the package's C# test declarations. Third-party suites (including
# Addressables example tests) cannot substitute for a package test.
PREVIEW = [
    EDITOR + "ModelCatalog_HasFiveModels_FourRequired",
    EDITOR + 'MenuItem_IsRegistered("Tools/uMecari/Analyzer")',
    EDITOR + 'MenuItem_IsRegistered("Tools/uMecari/Model Manager")',
    WEBGL + "ActiveVariant_MatchesEditorLine",
    "UMecari.Tests.Editor.PlayModeLifecycleTests.EnterExitPlayMode_ThreeTimes_LeavesNoLiveAnalyzer",
] + [WEBGL + f'ArchiveOfThisLine_IsIncluded_OtherLine_IsNot("{path}/WebGL/libmecari_capi_webgl_{{0}}.a")'
     for path in ("Packages/com.ayutaz.umecari/Runtime/Plugins", "Assets/Plugins")] + [
    WEBGL + f'OtherPlugins_AreNeverExcluded("{path}")' for path in (
        "Packages/com.ayutaz.umecari/Runtime/Plugins/macOS/libmecari_capi.dylib",
        "Packages/com.ayutaz.umecari/Runtime/Plugins/iOS/libmecari_capi.a",
        "Assets/Plugins/WebGL/libother.a", "Assets/Plugins/WebGL/libmecari_capi_webgl_em3.jslib")]
AUTHOR = PREVIEW + [
    EDITOR + "Scenario_ManualHistorySurvivesReorderAndConflict",
    EDITOR + 'MenuItem_IsRegistered("Tools/uMecari/Scenario")',
    EDITOR + "Dictionary_SeparatePurposesAndScope",
    EDITOR + 'MenuItem_IsRegistered("Tools/uMecari/Dictionary")',
]
PLAY = [f"UMecari.Tests.{suite}.{case}" for suite, tests in {
    "NativeBackendTests": (
        "PronsPitch_Analyze_ProducesTokensPronunciationAndAccentPhrases",
        "Readings_Analyze_HasNoAccentPhrases", "PronsPitch_Phonemizer_ProducesPhonemes",
        "PronsPitch_AnalyzeAsync_MatchesSync"),
    "LifecycleTests": (
        "RepeatedCreateDispose_ReturnsLiveCountToBaseline", "DoubleDispose_DoesNotUnregisterTwice",
        "ShutdownAll_DisposesEveryLiveAnalyzer", "ShutdownAll_RuntimeRemainsUsable"),
    "MockBackendApiTests": (
        "Backend_IsMock_AndNotRealInference", "Analyze_Sync_ReturnsConsistentResult",
        "AnalyzeAsync_CompletesFromCoroutine", "AnalyzeAsync_MatchesSyncAnalyze",
        "AnalyzeBatchAsync_PreservesOrder_AndReportsProgress", "AnalyzeBatchAsync_EmptyInput_ReturnsEmpty",
        "AnalyzeAsync_PreCancelledToken_Throws", "AnalyzeBatchAsync_PreCancelledToken_Throws",
        "Dispose_ThenAnalyze_ThrowsObjectDisposed", "Dispose_Twice_DoesNotThrow",
        "Dispose_ThenAnalyzeAsync_ThrowsObjectDisposed"),
    "PerformanceSanityTests": ("GcAllocation_RepeatedAnalyze_IsLogged",
                               "AnalyzeAsync_ReturnsWithoutBlockingMainThread"),
    "ReviewUnityGlueTests": (
        "GetFilePathAsync_FileIo_MatchingSpec_ReturnsPath", "GetFilePathAsync_FileIo_WrongSha_ThrowsIntegrityMismatch",
        "GetFilePathAsync_FileIo_WrongSize_ThrowsIntegrityMismatch", "GetFilePathAsync_FileIo_NoSpec_ReturnsPathWithoutHashing",
        "GetFilePathAsync_FileIo_Missing_ThrowsNotFound", "Extraction_ConcurrentCallers_ShareOneTask_NoTruncation",
        "Extraction_NewBuild_ReplacesCopyAtomically", "Extraction_MissingSource_FailsWithoutLeavingFiles",
        "Extraction_OffMainThread_Throws", "StallTimer_CountsRunningTime_ResetsOnProgress",
        "StallTimer_IgnoresSuspension_LongerThanTimeout", "StallTimer_RealStall_StillExceedsTimeout",
        "StallTimer_ClockGoingBackwards_IsIgnored"),
}.items() for case in tests]
SUITES = {
    "editor-preview": (11, PREVIEW),
    "editor": (15, AUTHOR),
    "play": (34, PLAY),
    "desktop": (2147, ["Abi_And_BuildInfo", "Analyze_TokyoSentence_PitchModel", "NativeRuby",
                       "DictionaryPriority", "Grades", "PreserveOutput"]),
    "missing": (1, ["NativeBackend_MissingLibrary_ThrowsMecariNativeExceptionWithHelp"]),
    "candidate": (11, ["ExplicitLtsv", "Rules", "Japanese(True)", "Japanese(False)", "Helpers", "OptionalCache"]),
    "wheel": (5, [f'Reference("{name}")' for name in
                  ("readings", "readings_pitch", "prons", "prons_pitch", "tenji")]),
}


def require(value, reason):
    if not value:
        raise ValueError(reason)


def check(root, minimum, required, since=None):
    counts = Counter()
    trx = root.tag.split("}")[-1] == "TestRun"
    require(trx or root.tag == "test-run", "unknown format")
    headers = []
    expected = Counter(required)
    require(expected and minimum >= len(required), "invalid expected suite")
    for node in root.iter():
        tag = node.tag.split("}")[-1]
        if tag in ("test-suite", "test-run", "ResultSummary"):
            result = node.get("outcome" if tag == "ResultSummary" else "result")
            require(result in (("Passed", "Completed") if tag == "ResultSummary" else ("Passed",)), "suite failure")
        if tag == ("UnitTestResult" if trx else "test-case"):
            name = node.get("testName" if trx else "fullname")
            require(name and node.get("outcome" if trx else "result") == "Passed", f"non-pass {name}")
            counts[name] += 1
        if tag == ("Counters" if trx else "test-run"):
            headers.append(node)
    if not trx:
        require(all(n == 1 for n in counts.values()), "duplicated NUnit test identity")
    n = sum(counts.values())
    require(n >= minimum and not (expected - counts), f"passed={n}, missing={expected-counts}")
    require(len(headers) == 1, "missing or duplicated counters")
    header = headers[0]
    for field in (("total", "executed", "passed") if trx else ("total", "passed")):
        require(int(header.get(field, "-1")) == n, field)
    for key in ("failed", "error", "timeout", "aborted", "inconclusive", "notExecuted", "skipped", "notRunnable"):
        require(int(header.get(key, "0")) == 0, key)
    if trx:
        require(len(root.findall("{*}ResultSummary")) == 1, "missing summary")
    if since is not None:
        stamp = root.find("{*}Times").get("start") if trx else root.get("start-time")
        start = datetime.fromisoformat(stamp.replace("Z", "+00:00"))
        require(start.tzinfo and since - 1 <= start.timestamp() <= datetime.now(timezone.utc).timestamp(), "stale run")
    return n


def self_test():
    xml = ('<test-run result="Passed" passed="1" total="1"><test-suite result="Passed">'
           '<test-case fullname="sample" result="Passed"/></test-suite></test-run>')
    check(ET.fromstring(xml), 1, ["sample"])
    for old, new in (("sample", "other"), ('passed="1"', 'passed="0"'), ('total="1"', 'total="0"'),
                     ('suite result="Passed"', 'suite result="Failed"'),
                     ('"sample" result="Passed"', '"sample" result="Skipped"'),
                     ('"sample" result="Passed"', '"sample" result="Ignored"'),
                     ('"sample" result="Passed"', '"sample" result="Failed"'),
                     ('<test-case fullname="sample" result="Passed"/>', '')):
        try:
            check(ET.fromstring(xml.replace(old, new)), 1, ["sample"])
        except ValueError:
            continue
        raise AssertionError(new)
    print("result guard positive and 8 negative cases passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--suite", choices=SUITES)
    parser.add_argument("--report", type=Path)
    parser.add_argument("--started", type=Path, help="marker created immediately before launching tests")
    parser.add_argument("--exit-code", type=int)
    args = parser.parse_args()
    if args.self_test:
        self_test()
    else:
        require(args.exit_code == 0 and args.suite and args.report and args.started, "missing run evidence")
        since = args.started.stat().st_mtime
        require(args.report.stat().st_mtime >= since, "stale result file")
        print(args.suite, check(ET.parse(args.report).getroot(), *SUITES[args.suite], since), "passed")
