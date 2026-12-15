/* Copyright 2026 uMecari authors. Licensed under the Apache License 2.0. */
/* Cross-version shim: an archive built with emscripten 3.1.x (Unity
 * 6000.0-6000.3) imports the internal JS helper `_emscripten_err` (abseil raw
 * logging). emscripten 4.x (Unity 6000.5+) dropped it and only provides
 * `emscripten_err` (console.h even #defines the old name onto the new one, so
 * the definition below needs an asm label). Compile/link this ONLY with
 * emscripten >= 4; with 3.1.x the JS library already provides the symbol.
 * Verified: 3.1.38 archive + this shim linked by emcc 4.0.19 passes the node
 * smoke test with default, -fexceptions and -fwasm-exceptions links. */
#include <emscripten/console.h>

void umecari_emscripten_err_shim(const char* s) __asm__("_emscripten_err");
void umecari_emscripten_err_shim(const char* s) { emscripten_err(s); }
