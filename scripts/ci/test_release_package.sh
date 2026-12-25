#!/usr/bin/env bash
# Run only after verifying the extracted plugin and the model checksums.
set -euo pipefail
: "${PROJECT:?test project}" "${UMECARI_NATIVE_LIB:?packaged library}" "${UMECARI_TEST_MODEL_DIR:?verified models}"
test -s "$UMECARI_NATIVE_LIB"
for name in readings readings_pitch prons prons_pitch tenji; do
  test -s "$UMECARI_TEST_MODEL_DIR/mecari_$name.bin.xz"
done
root=TestResults/release-package
mkdir -p TestResults
mkdir "$root"
for suite in missing desktop; do
  (
    if [[ "$suite" == missing ]]; then
      unset UMECARI_NATIVE_LIB UMECARI_REQUIRE_NATIVE UMECARI_REQUIRE_ALL_MODELS
      filter='FullyQualifiedName~NativeBackend_MissingLibrary'
    else
      filter='FullyQualifiedName!~NativeBackend_MissingLibrary'
    fi
    dir="$root/$suite"
    mkdir "$dir"
    touch "$dir/start"
    code=0
    timeout 12m dotnet test "$PROJECT" -c Release -p:WarningsAsErrors=nullable \
      --filter "$filter" --logger "trx;LogFileName=results.trx" \
      --logger "console;verbosity=normal" --results-directory "$dir" || code=$?
    python3 -I scripts/ci/check_results.py --suite "$suite" --release-identities \
      --started "$dir/start" --report "$dir/results.trx" --exit-code "$code"
  )
done
