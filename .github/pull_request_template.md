## Summary

<!-- What does this change and why? Link issues with "Fixes #123". -->

## Type

- [ ] Bug fix
- [ ] Feature
- [ ] Native / build (native/, scripts/)
- [ ] Docs / CI only

## Testing

<!-- How was it verified? Paste commands and results. -->

- [ ] `dotnet test tests/dotnet/UMecari.Core.Tests` passes
- [ ] `dotnet format tests/dotnet/UMecari.Core.Tests/UMecari.Core.Tests.csproj --verify-no-changes` passes
- [ ] Unity EditMode / PlayMode tests pass (or explain why not run)
- [ ] Native changes: `scripts/build_native.sh` + `scripts/smoke_native.sh` on the affected platform(s)

## Checklist

- [ ] Public API changes are reflected in docs and `CHANGELOG.md`
- [ ] Golden data under `tests/golden/` was produced by the real native library (never MockBackend)
- [ ] No model files (`*.bin`, `*.bin.xz`), secrets or Unity license files are committed
- [ ] New files under `Packages/com.ayutaz.umecari/` have `.meta` files
