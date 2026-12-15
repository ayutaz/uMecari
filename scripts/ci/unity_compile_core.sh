#!/usr/bin/env bash
# License-free compile checks of Packages/com.ayutaz.umecari/Runtime/Core (UMecari.Core).
#
#   bash scripts/ci/unity_compile_core.sh              # netstandard2.1 + Unity define sets
#   bash scripts/ci/unity_compile_core.sh --aot        # .NET 8 trim / AOT / single-file analyzers
#   bash scripts/ci/unity_compile_core.sh --self-test  # negative controls (local only, slow)
#   options: --core-dir DIR (compile another copy of Runtime/Core), --only NAME (one define set)
#
# Default mode builds tests/ci/UnityCore/UMecari.Core.Unity.csproj (netstandard2.1 = Unity's
# .NET Standard 2.1 API level, C# 9, nullable, warnings as errors) once per define set below,
# so API / language use that only works on net8.0 (the tests/dotnet build) or only under some
# platform's #if branch is caught. No Unity DLL is used (UMecari.Core has noEngineReferences).
# It does not compile Runtime/Unity, Editor, Tests or Samples, and does not run IL2CPP.
#
# Needs the .NET SDK (8.0 or later) and nuget.org (netstandard2.1 / ILLink reference packs).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
unity_proj="$root/tests/ci/UnityCore/UMecari.Core.Unity.csproj"
aot_proj="$root/tests/ci/CoreAot/UMecari.Core.Aot.csproj"

# name|comma separated defines (added to UNITY_5_3_OR_NEWER;UNITY_2020_2_OR_NEWER;UNITY_6000_0_OR_NEWER)
DEFINE_SETS="
editor|UNITY_EDITOR
editor-webgl-target|UNITY_EDITOR,UNITY_WEBGL
editor-ios-target|UNITY_EDITOR,UNITY_IOS
standalone-linux|UNITY_STANDALONE,UNITY_STANDALONE_LINUX
standalone-win|UNITY_STANDALONE,UNITY_STANDALONE_WIN
standalone-osx|UNITY_STANDALONE,UNITY_STANDALONE_OSX
android-il2cpp|UNITY_ANDROID,ENABLE_IL2CPP
ios-il2cpp|UNITY_IOS,ENABLE_IL2CPP
webgl-il2cpp|UNITY_WEBGL,ENABLE_IL2CPP
"

mode=unity
core_dir="$root/Packages/com.ayutaz.umecari/Runtime/Core"
only=""
while [ $# -gt 0 ]; do
  case "$1" in
    --aot) mode=aot ;;
    --self-test) mode=self-test ;;
    --core-dir) core_dir="$(cd "$2" && pwd)"; shift ;;
    --only) only="$2"; shift ;;
    -h|--help) sed -n '2,16p' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
gha() { [ "${GITHUB_ACTIONS:-}" = "true" ]; }

restored_unity=""
# build_unity CORE_DIR NAME DEFINES LOG -> exit status of dotnet build
build_unity() {
  local dir="$1" name="$2" defines="$3" log="$4"
  if [ -z "$restored_unity" ]; then
    dotnet restore "$unity_proj" --verbosity quiet
    restored_unity=1
  fi
  # ',' and ';' both split -p: values on the MSBuild command line; %3B is an escaped ';'.
  dotnet build "$unity_proj" -c Release --no-restore --no-incremental --nologo \
    -p:CoreDir="$dir" -p:UnityDefines="${defines//,/%3B}" \
    -p:OutDir="$root/build/ci/unity-core/$name/" >"$log" 2>&1
}

run_unity() {
  local failed=0 n=0 log name defines
  log="$(mktemp)"
  while IFS='|' read -r name defines; do
    [ -n "$name" ] || continue
    [ -z "$only" ] || [ "$only" = "$name" ] || continue
    n=$((n + 1))
    if gha; then echo "::group::$name ($defines)"; fi
    if build_unity "$core_dir" "$name" "$defines" "$log"; then
      echo "ok   $name: UNITY_5_3_OR_NEWER;UNITY_2020_2_OR_NEWER;UNITY_6000_0_OR_NEWER;${defines//,/;}"
      grep -E "warning|error" "$log" | sort -u || true
    else
      failed=$((failed + 1))
      echo "FAIL $name: UNITY_5_3_OR_NEWER;UNITY_2020_2_OR_NEWER;UNITY_6000_0_OR_NEWER;${defines//,/;}"
      grep -E "error|warning" "$log" | sort -u || true
      if gha; then grep -E ": error [A-Z]+[0-9]+" "$log" | sort -u | sed "s/^/::error title=Unity compile ($name)::/" || true; fi
    fi
    if gha; then echo "::endgroup::"; fi
  done <<<"$DEFINE_SETS"
  rm -f "$log"
  [ "$n" -gt 0 ] || { echo "no define set named '$only'" >&2; return 2; }
  echo "$((n - failed))/$n define sets compiled (netstandard2.1, C# 9, warnings as errors)"
  [ "$failed" -eq 0 ]
}

build_aot() {
  local dir="$1" log="$2"
  dotnet build "$aot_proj" -c Release --nologo -p:CoreDir="$dir" \
    -p:OutDir="$root/build/ci/core-aot/" >"$log" 2>&1
}

run_aot() {
  local log
  log="$(mktemp)"
  if build_aot "$core_dir" "$log"; then
    grep -E "warning|error" "$log" | sort -u || true
    echo "ok   trim / AOT / single-file analyzers: no warnings (net8.0, warnings as errors)"
    rm -f "$log"
  else
    cat "$log"
    if gha; then grep -E ": error [A-Z]+[0-9]+" "$log" | sort -u | sed "s/^/::error title=AOT analyzers::/" || true; fi
    rm -f "$log"
    return 1
  fi
}

# --- negative controls ------------------------------------------------------------------------
# Each case copies Runtime/Core, adds one file and expects the given build to FAIL with the given
# diagnostic; the untouched copy must pass the same build. Not run in CI (several minutes).
self_test() {
  local tmp failures=0 total=0
  tmp="$(mktemp -d "${TMPDIR:-/tmp}/unity_compile_core_selftest.XXXXXX")"

  # expect KIND NAME DEFINES EXPECTED_CODE DESCRIPTION FILE_CONTENT
  expect() {
    local kind="$1" name="$2" defines="$3" code="$4" desc="$5" content="$6" dir log rc
    total=$((total + 1))
    dir="$tmp/case$total"
    cp -R "$core_dir" "$dir"
    printf '%s\n' "$content" >"$dir/SelfTestBad.cs"
    log="$tmp/case$total.log"
    rc=0
    if [ "$kind" = aot ]; then build_aot "$dir" "$log" || rc=$?; else build_unity "$dir" "$name" "$defines" "$log" || rc=$?; fi
    if [ "$rc" -ne 0 ] && grep -q "error $code" "$log"; then
      echo "ok   [$kind/$name] $desc -> $(grep -oE "error ${code}[^[]*" "$log" | head -1)"
    else
      failures=$((failures + 1))
      echo "FAIL [$kind/$name] $desc: expected build failure with $code (exit $rc)"
      grep -E "error|warning" "$log" | sort -u | head -20 || true
    fi
  }
  # pass KIND NAME DEFINES DESCRIPTION FILE_CONTENT (empty content = untouched copy)
  pass() {
    local kind="$1" name="$2" defines="$3" desc="$4" content="$5" dir log rc
    total=$((total + 1))
    dir="$tmp/case$total"
    cp -R "$core_dir" "$dir"
    [ -z "$content" ] || printf '%s\n' "$content" >"$dir/SelfTestGood.cs"
    log="$tmp/case$total.log"
    rc=0
    if [ "$kind" = aot ]; then build_aot "$dir" "$log" || rc=$?; else build_unity "$dir" "$name" "$defines" "$log" || rc=$?; fi
    if [ "$rc" -eq 0 ]; then echo "ok   [$kind/$name] $desc compiles"; else
      failures=$((failures + 1)); echo "FAIL [$kind/$name] $desc should compile"; grep -E "error|warning" "$log" | sort -u | head -20 || true; fi
  }

  local hdr='#nullable enable
namespace UMecari { internal static class SelfTest {'
  pass unity editor UNITY_EDITOR "positive control: untouched Runtime/Core" ""
  pass unity webgl-il2cpp UNITY_WEBGL,ENABLE_IL2CPP "positive control: untouched Runtime/Core" ""
  expect unity editor UNITY_EDITOR CS0117 "net6+ API Random.Shared (not in netstandard2.1)" \
    "$hdr internal static int F() => System.Random.Shared.Next(); } }"
  expect unity editor UNITY_EDITOR CS0117 "net6+ API ArgumentNullException.ThrowIfNull" \
    "$hdr internal static void F(object o) => System.ArgumentNullException.ThrowIfNull(o); } }"
  expect unity editor UNITY_EDITOR CS0117 "net5+ API Convert.ToHexString" \
    "$hdr internal static string F(byte[] b) => System.Convert.ToHexString(b); } }"
  expect unity editor UNITY_EDITOR CS0234 "net7+ type System.Text.Json (not referenced in Unity)" \
    "$hdr internal static string F() => System.Text.Json.JsonSerializer.Serialize(1); } }"
  pass unity editor UNITY_EDITOR "net8-only API only under #if UNITY_WEBGL && !UNITY_EDITOR (Editor set)" \
    "$hdr
#if UNITY_WEBGL && !UNITY_EDITOR
  internal static int F() => System.Random.Shared.Next();
#endif
} }"
  expect unity webgl-il2cpp UNITY_WEBGL,ENABLE_IL2CPP CS0117 "same file, WebGL player set (define matrix matters)" \
    "$hdr
#if UNITY_WEBGL && !UNITY_EDITOR
  internal static int F() => System.Random.Shared.Next();
#endif
} }"
  expect unity ios-il2cpp UNITY_IOS,ENABLE_IL2CPP CS0117 "net8-only API under #if UNITY_IOS, iOS player set" \
    "$hdr
#if UNITY_IOS
  internal static int F() => System.Random.Shared.Next();
#endif
} }"
  expect unity editor UNITY_EDITOR CS8600 "nullable warning (warnings are errors)" \
    "$hdr internal static string F(string? s) { string t = s; return t; } } }"
  expect unity editor UNITY_EDITOR CS8773 "C# 10 feature (file-scoped namespace; LangVersion 9)" \
    '#nullable enable
namespace UMecari.SelfTest;
internal static class X { }'
  pass aot - - "positive control: untouched Runtime/Core (AOT analyzers)" ""
  expect aot - - IL2057 "Type.GetType with a non-constant name (trim analyzer)" \
    "$hdr internal static System.Type? F(string n) => System.Type.GetType(n); } }"
  expect aot - - IL2026 "Assembly.GetTypes, RequiresUnreferencedCode (trim analyzer)" \
    "$hdr internal static int F() => typeof(SelfTest).Assembly.GetTypes().Length; } }"
  expect aot - - IL3050 "MakeGenericType (AOT analyzer)" \
    "$hdr internal static System.Type F(System.Type t) => typeof(System.Collections.Generic.List<>).MakeGenericType(t); } }"
  expect aot - - IL3000 "Assembly.Location (single-file analyzer)" \
    "$hdr internal static string F() => typeof(SelfTest).Assembly.Location; } }"

  rm -rf "$tmp"
  echo "self-test: $((total - failures))/$total passed"
  [ "$failures" -eq 0 ]
}

case "$mode" in
  unity) run_unity ;;
  aot) run_aot ;;
  self-test) self_test ;;
esac
