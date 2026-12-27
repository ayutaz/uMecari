"""Check a single test process against source-reviewed suite minima and identities."""
import argparse
import hashlib
import json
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
    EDITOR + "Scenario_IndependentWorkRequiresExplicitChoice",
    EDITOR + "Scenario_ManualSpanDoesNotFreezeTheRow",
    EDITOR + "Scenario_LargeUnfilteredReviewUsesOriginalRows",
    EDITOR + "Scenario_ExportRejectsDeletedRowsAndUnmatchedLocale",
    EDITOR + "Scenario_PromotionRetainsCommentsAndExplicitAccents",
    EDITOR + "Scenario_RowVersionTracksNewAndDeletedMatches",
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
    "editor": (len(AUTHOR), AUTHOR),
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


# Reviewed preview-backed TRX identities from the Windows and Linux desktop
# references. The NUnit adapter sometimes escapes UTF-16 surrogate pairs.
# Update deliberately after reviewing additions and removals, never during a run.
RELEASE_IDENTITIES = {
    "desktop": {
        "f56fc403135fefece8c499fda5ba2714fd56f92aedea7e72ac26152f4b217739",
        "d1d50f809907501908bb069bb1857e02e385d46ad904a8e1fb2301e4c9b7b24f",
    },
    "missing": {"0caf6164a5602969c894a0cb5f06e355a0c828dbdcf4229139a5cd94eb6481e9"},
}


def release_identities(root, suite):
    classes = {}
    for node in root.findall(".//{*}UnitTest"):
        method = node.find("{*}TestMethod")
        key = node.get("id")
        require(key and key not in classes and method is not None and method.get("className"),
                "missing or duplicated TRX test definition")
        classes[key] = method.get("className").split(",")[0]
    identities = []
    for row in root.findall(".//{*}UnitTestResult"):
        key = row.get("testId")
        require(key in classes, "unknown TRX test ID")
        identities.append((classes[key], row.get("testName")))
    require(len(identities) == len(set(identities)) == len(classes), "duplicate or unused TRX identity")
    digest = hashlib.sha256(json.dumps(sorted(identities), ensure_ascii=True).encode()).hexdigest()
    require(digest in RELEASE_IDENTITIES[suite], f"unexpected test manifest {suite} {digest}")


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
    trx = ('<TestRun><ResultSummary outcome="Completed"><Counters passed="1" executed="1" total="1"/>'
           '</ResultSummary><UnitTest id="a"><TestMethod className="Sample"/></UnitTest>'
           '<UnitTestResult testId="a" testName="one" outcome="Passed"/></TestRun>')
    check(ET.fromstring(trx), 1, ["one"])
    for old, new in [('executed="1"', 'executed="0"'), ('outcome="Passed"', 'outcome="NotExecuted"'),
                     ('"Completed"', '"Failed"'), ('total="1"', 'total="0"')]:
        try:
            check(ET.fromstring(trx.replace(old, new)), 1, ["one"])
        except ValueError:
            continue
        raise AssertionError(new)
    for sample in (trx, trx.replace('testId="a"', 'testId="b"'), trx.replace('</TestRun>',
                   '<UnitTestResult testId="a" testName="one" outcome="Passed"/></TestRun>')):
        try:
            release_identities(ET.fromstring(sample), "missing")
        except ValueError:
            continue
        raise AssertionError("unexpected TRX identity accepted")
    print("result guard NUnit and TRX positive and 15 negative cases passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--suite", choices=SUITES)
    parser.add_argument("--release-identities", action="store_true")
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
        root = ET.parse(args.report).getroot()
        passed = check(root, *SUITES[args.suite], since)
        if args.release_identities:
            require(args.suite in RELEASE_IDENTITIES, "no reviewed release identities")
            release_identities(root, args.suite)
        print(args.suite, passed, "passed")
