# Player checks for development builds

Run from a checkout with Python 3.12 or later. Each output directory must be new. Keep all logs, player builds, test models and test-only archives outside the package. Run one Editor process at a time. Use the consumer package and the exact model hashes for the chosen release.

## Dynamic Linux candidate

On Windows with Linux Mono and IL2CPP modules installed, set `UNITY` to Unity 6000.3.19f1 and `LINUX_LIB` to the reviewed x86_64 ABI 1.9 library. Set `MODELS` to models-20261223 and `SPACES` to the verified Google Tenji whitespace model. The script verifies the fixture digests. In a Bash shell with Windows Python and WSL available, run

```sh
python -IB scripts/ci/extended_player.py --editor "$UNITY" --dll "$LINUX_LIB" \
  --models "$MODELS" --whitespace "$SPACES" --wsl Ubuntu --out build/linux-probe
```

Use an executable WSL mount. Both Players must pass separate rules-only and model processes. Inspect `PROBE_RULES_OK` and `PROBE_MODELS_OK`. A Windows Editor cross-build does not exercise the Linux Editor. Omit `--wsl` and supply the Windows DLL for the Windows probe. Keep these development libraries separate from the shipping pin.

## Android arm64

Build the IL2CPP demo APK. Set `TOOLS` to SDK build-tools 36.0.0, `READELF` to the NDK llvm-readelf executable and `PLUGIN` to the stripped arm64 plugin in the installed package. Pass each expected StreamingAssets model separately. Omit both model arguments for a model-free archive.

```sh
python -IB scripts/ci/check_android_apk.py --apk "$APK" --build-tools "$TOOLS" \
  --readelf "$READELF" --plugin "$PLUGIN" --model "$READINGS" --model "$PRONS_PITCH"
adb -s "$SERIAL" shell getconf PAGE_SIZE
adb -s "$SERIAL" shell getprop ro.product.cpu.abilist
```

Archive alignment, ELF LOAD alignment and runtime checks are independent. Record the actual page size and the native bridge, if any. Follow [the Android smoke steps](RELEASE_CHECKLIST.md) on the selected test device after boot completes. Use `adb -s "$SERIAL"` throughout and leave global settings unchanged. Check both pronunciations, backend, model and the original text after a cold restart. Never distribute a test APK containing models.

### Models inside the mobile application

Stage the verified `mecari_readings.bin.xz` and `mecari_prons_pitch.bin.xz` under
`Assets/StreamingAssets/uMecari/` in a dedicated demo consumer. Build without
`-umecariBench`. Use a clean test installation with no loose model files.
The mobile demo accepts `streaming:readings` and `streaming` as the model
argument. Both use the Unity StreamingAssets loader. Ordinary paths still
select the file loader. For Android run the following twice, choosing a
fresh output name and a cold start each time. Set `DEST` to the dedicated
test app's writable files directory and `ACTIVITY` to its launch component.

```sh
model=readings
selector=streaming:readings
# Second launch uses model=prons_pitch and selector=streaming.
adb -s "$SERIAL" shell am start -W -n "$ACTIVITY" -e unity \
  "'-umecariSmoke -umecariModel $selector -umecariOut $DEST/$model.json'"
# Wait for a new complete report. Fail on timeout or crash.
adb -s "$SERIAL" pull "$DEST/$model.json" "$OUT/$model.json"
python -IB scripts/ci/player_run.py check-smoke "$OUT/$model.json" \
  --os android-arm64 --backend il2cpp --model "$model" --unity "$PATCH"
```

For iOS set `UMECARI_SMOKE_MODEL` to the same selector and
`UMECARI_SMOKE_OUT` to a fresh relative filename in the app container.
Use `--os ios-simulator-arm64` or `--os ios-arm64` as appropriate.
Record the slice, device and launch evidence separately. Both report
`IPhonePlayer`, so the report alone cannot distinguish them.

## WebGL

Use the uncompressed smoke build with the uMecari template. The browser must be installed. Run each build with its own project and matching Player DAG. For example

```sh
uv run --no-project --with playwright python -IB scripts/ci/webgl_player.py \
  --player "$PLAYER" --bee "$PROJECT/Library/Bee" --archive em3 \
  --unity 6000.3.19f1 --channel chrome --out build/browser-em3
```

For 6000.5.11f1 use `--archive em4` and a fresh directory. Edge uses `--channel msedge`. The loopback test checks the initial load, reload, a missing model, an HTML response and restoration. The negative cases must set the DOM error state. The three normal runs must show real inference with the expected token surfaces and accents.

## Localization

Run `python -IB scripts/ci/localization_player.py --editor "$UNITY" --out build/localization-probe` on Windows. This creates a temporary consumer with Localization 1.5.8, generates its own Addressables, runs the display sample and removes Localization from this disposable consumer. The test uses authored display text. Use `scenario_player.py --localization` separately for real inference and scenario export. A successful headless Player does not establish font coverage or visual layout.
