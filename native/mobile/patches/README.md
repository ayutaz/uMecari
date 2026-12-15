# Mobile staging patches

Platform-port patches that pymecari does not carry yet, applied by `native/mobile/build_mobile.sh`
on top of the pinned pymecari workspace (`*.patch`, lexical order). Every patch here must be listed in
`docs/design/UPSTREAM_PROPOSALS.md` and removed once pymecari ships an equivalent.

Currently empty: `0200-android-gloop-bionic.patch` was removed when the pin moved to pymecari
`b481dc9`, which ships the same fix as `patches/0004-gloop-android-bionic.patch`.
