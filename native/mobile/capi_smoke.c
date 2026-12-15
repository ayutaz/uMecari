/* Copyright 2026 uMecari authors. Licensed under the Apache License 2.0. */
/* C ABI smoke test for mobile targets (no Python on device):
 *   capi_smoke <model.bin.xz> [text]
 * Prints build info, engine info and the analysis JSON of `text`, and checks
 * the error paths (corrupt model, invalid UTF-8, NULL engine) and the mora
 * helpers. Exits non-zero on the first failure. Linked statically against the
 * C ABI (iOS simulator: libmecari_capi.a; Android: //pymecari_native:capi_impl). */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

#if __has_include("pymecari/mecari_capi.h")
#include "pymecari/mecari_capi.h" /* Bazel: //pymecari_native:capi_header */
#else
#include "mecari_capi/mecari_capi.h" /* uMecari: native/include */
#endif

#define CHECK(cond, msg)                                 \
  do {                                                   \
    if (!(cond)) {                                       \
      fprintf(stderr, "FAILED: %s (line %d)\n", msg, __LINE__); \
      return 1;                                          \
    }                                                    \
  } while (0)

static unsigned char* read_file(const char* path, size_t* len) {
  FILE* f = fopen(path, "rb");
  if (!f) return NULL;
  if (fseek(f, 0, SEEK_END) != 0) { fclose(f); return NULL; }
  long n = ftell(f);
  if (n < 0 || fseek(f, 0, SEEK_SET) != 0) { fclose(f); return NULL; }
  unsigned char* buf = (unsigned char*)malloc(n > 0 ? (size_t)n : 1);
  if (buf && fread(buf, 1, (size_t)n, f) != (size_t)n) { free(buf); buf = NULL; }
  fclose(f);
  *len = (size_t)n;
  return buf;
}

static double now_ms(void) {
  struct timespec ts;
  clock_gettime(CLOCK_MONOTONIC, &ts);
  return ts.tv_sec * 1e3 + ts.tv_nsec / 1e6;
}

int main(int argc, char** argv) {
  if (argc < 2) {
    fprintf(stderr, "usage: %s <model.bin.xz> [text]\n", argv[0]);
    return 2;
  }
  const char* text = argc > 2 ? argv[2] : "今日はいい天気ですね。";
  char* err = NULL;
  char* out = NULL;
  size_t out_len = 0;
  int rc;

  CHECK(mecari_capi_abi_version() == MECARI_CAPI_ABI_VERSION, "abi version");
  printf("abi_version: %u\n", mecari_capi_abi_version());
  printf("build_info: %s\n", mecari_build_info());

  /* Corrupt model is rejected without crashing. */
  MecariEngine* eng = NULL;
  unsigned char bad[16] = {0};
  rc = mecari_engine_create(bad, sizeof bad, 0, &eng, &err);
  CHECK(rc == MECARI_INVALID_ARGUMENT && eng == NULL && err != NULL, "corrupt model rejected");
  printf("corrupt model -> %d: %s\n", rc, err);
  mecari_free(err);
  err = NULL;

  /* NULL engine. */
  rc = mecari_engine_analyze_json(NULL, "a", 1, &out, &out_len, &err);
  CHECK(rc != MECARI_OK && out == NULL, "NULL engine rejected");
  mecari_free(err);
  err = NULL;

  /* Real model. */
  size_t len = 0;
  unsigned char* model = read_file(argv[1], &len);
  CHECK(model != NULL, "read model");
  double t0 = now_ms();
  rc = mecari_engine_create(model, len, 0, &eng, &err);
  double t1 = now_ms();
  if (rc != MECARI_OK) fprintf(stderr, "create: %d %s\n", rc, err ? err : "");
  CHECK(rc == MECARI_OK && eng != NULL && err == NULL, "engine create");
  free(model);
  printf("engine_create: %.1f ms (%zu bytes)\n", t1 - t0, len);

  rc = mecari_engine_info_json(eng, &out, &out_len, &err);
  CHECK(rc == MECARI_OK && out != NULL && out_len == strlen(out), "engine info");
  printf("engine_info: %s\n", out);
  mecari_free(out);
  out = NULL;

  t0 = now_ms();
  rc = mecari_engine_analyze_json(eng, text, strlen(text), &out, &out_len, &err);
  t1 = now_ms();
  if (rc != MECARI_OK) fprintf(stderr, "analyze: %d %s\n", rc, err ? err : "");
  CHECK(rc == MECARI_OK && out != NULL && out_len > 2 && out[0] == '{', "analyze");
  printf("analyze (%.2f ms): %s\n", t1 - t0, out);
  mecari_free(out);
  out = NULL;

  /* Warm timing over 100 runs. */
  t0 = now_ms();
  for (int i = 0; i < 100; ++i) {
    rc = mecari_engine_analyze_json(eng, text, strlen(text), &out, &out_len, &err);
    CHECK(rc == MECARI_OK, "analyze loop");
    mecari_free(out);
    out = NULL;
  }
  printf("analyze x100: %.3f ms/call\n", (now_ms() - t0) / 100);

  rc = mecari_engine_analyze_corpus(eng, text, strlen(text), "ltsv", &out, &out_len, &err);
  CHECK(rc == MECARI_OK && out != NULL, "analyze corpus ltsv");
  printf("ltsv:\n%s\n", out);
  mecari_free(out);
  out = NULL;

  /* Invalid UTF-8 is rejected. */
  const char invalid[] = {'\xff', '\xfe', 'a', 0};
  rc = mecari_engine_analyze_json(eng, invalid, 3, &out, &out_len, &err);
  CHECK(rc == MECARI_INVALID_ARGUMENT && out == NULL && err != NULL, "invalid UTF-8 rejected");
  printf("invalid utf-8 -> %d: %s\n", rc, err);
  mecari_free(err);
  err = NULL;

  rc = mecari_normalize(text, strlen(text), 0, &out, &out_len, &err);
  CHECK(rc == MECARI_OK && out != NULL, "normalize");
  printf("normalize: %s\n", out);
  mecari_free(out);
  out = NULL;

  const char* pron = "キョーワ";
  size_t moras = mecari_count_moras(pron, strlen(pron));
  rc = mecari_split_moras_json(pron, strlen(pron), &out, &out_len, &err);
  CHECK(rc == MECARI_OK && out != NULL && moras == 3, "moras");
  printf("moras(%s) = %zu %s\n", pron, moras, out);
  mecari_free(out);
  out = NULL;
  printf("is_special_pron(%s) = %d\n", pron, mecari_is_special_pron(pron, strlen(pron)));

  mecari_engine_destroy(eng);
  mecari_engine_destroy(NULL);
  mecari_free(NULL);
  printf("OK\n");
  return 0;
}
