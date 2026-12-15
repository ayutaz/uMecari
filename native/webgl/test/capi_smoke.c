/* Copyright 2026 uMecari authors. Licensed under the Apache License 2.0. */
/* ABI smoke test: capi_smoke <model> [text]  -> prints build info, engine info
 * and analysis JSON; exits non-zero on any failure. Also exercises error paths
 * (invalid UTF-8, embedded NUL, corrupt model, NULL engine). */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#if __has_include("pymecari/mecari_capi.h")
#include "pymecari/mecari_capi.h"
#else
#include "mecari_capi/mecari_capi.h"
#endif

static unsigned char* read_file(const char* path, size_t* len) {
  FILE* f = fopen(path, "rb");
  if (!f) return NULL;
  fseek(f, 0, SEEK_END);
  long n = ftell(f);
  fseek(f, 0, SEEK_SET);
  unsigned char* buf = (unsigned char*)malloc(n > 0 ? (size_t)n : 1);
  if (buf && fread(buf, 1, (size_t)n, f) != (size_t)n) {
    free(buf);
    buf = NULL;
  }
  fclose(f);
  *len = (size_t)n;
  return buf;
}

#define CHECK(cond, msg)                         \
  do {                                           \
    if (!(cond)) {                               \
      fprintf(stderr, "FAILED: %s\n", msg);      \
      return 1;                                  \
    }                                            \
  } while (0)

int main(int argc, char** argv) {
  if (argc < 2) {
    fprintf(stderr, "usage: %s <model> [text]\n", argv[0]);
    return 2;
  }
  const char* text = argc > 2 ? argv[2] : "今日はいい天気ですね。";
  CHECK(mecari_capi_abi_version() == MECARI_CAPI_ABI_VERSION, "abi version");
  printf("build_info: %s\n", mecari_build_info());

  char* err = NULL;
  MecariEngine* eng = NULL;
  unsigned char bad[16] = {0};
  int rc = mecari_engine_create(bad, sizeof bad, 0, &eng, &err);
  CHECK(rc == MECARI_INVALID_ARGUMENT && eng == NULL && err != NULL,
        "corrupt model rejected");
  printf("corrupt model -> %d: %s\n", rc, err);
  mecari_free(err);
  err = NULL;

  size_t len = 0;
  unsigned char* model = read_file(argv[1], &len);
  CHECK(model != NULL, "read model");
  rc = mecari_engine_create(model, len, 0, &eng, &err);
  if (rc != MECARI_OK) fprintf(stderr, "create: %d %s\n", rc, err ? err : "");
  CHECK(rc == MECARI_OK && eng != NULL && err == NULL, "engine create");
  free(model);

  char* out = NULL;
  size_t out_len = 0;
  rc = mecari_engine_info_json(eng, &out, &out_len, &err);
  CHECK(rc == MECARI_OK && out != NULL && strlen(out) == out_len, "info json");
  printf("engine_info: %s\n", out);
  mecari_free(out);

  rc = mecari_engine_analyze_json(eng, text, strlen(text), &out, &out_len,
                                  &err);
  if (rc != MECARI_OK) fprintf(stderr, "analyze: %d %s\n", rc, err ? err : "");
  CHECK(rc == MECARI_OK && out != NULL && strlen(out) == out_len, "analyze");
  printf("analyze: %s\n", out);
  mecari_free(out);

  rc = mecari_engine_analyze_json(eng, "", 0, &out, &out_len, &err);
  CHECK(rc == MECARI_OK, "analyze empty");
  mecari_free(out);

  const char invalid[] = {'a', (char)0xC3, (char)0x28, 0};
  rc = mecari_engine_analyze_json(eng, invalid, 3, &out, &out_len, &err);
  CHECK(rc == MECARI_INVALID_ARGUMENT && err != NULL, "invalid utf-8 rejected");
  mecari_free(err);
  err = NULL;

  const char nul[] = {'a', 0, 'b'};
  rc = mecari_engine_analyze_json(eng, nul, 3, &out, &out_len, &err);
  printf("embedded NUL -> %d\n", rc);
  if (rc == MECARI_OK) mecari_free(out);
  mecari_free(err);
  err = NULL;

  rc = mecari_normalize("ＡＢＣ１２３", strlen("ＡＢＣ１２３"), 0, &out,
                        &out_len, &err);
  CHECK(rc == MECARI_OK, "normalize");
  printf("normalize: %s\n", out);
  mecari_free(out);

  rc = mecari_split_moras_json("きょーわ", strlen("きょーわ"), &out, &out_len,
                               &err);
  CHECK(rc == MECARI_OK, "split moras");
  printf("split_moras: %s count=%zu special(sil*)=%d\n", out,
         mecari_count_moras("きょーわ", strlen("きょーわ")),
         mecari_is_special_pron("sil*", 4));
  mecari_free(out);

  rc = mecari_engine_analyze_corpus(eng, text, strlen(text), "ltsv", &out,
                                    &out_len, &err);
  printf("analyze_corpus -> %d\n", rc);
  mecari_free(err);
  err = NULL;

  rc = mecari_engine_info_json(NULL, &out, &out_len, &err);
  CHECK(rc == MECARI_INVALID_ARGUMENT, "NULL engine");
  mecari_free(err);

  mecari_engine_destroy(eng);
  mecari_engine_destroy(NULL);
  mecari_free(NULL);
  printf("OK\n");
  return 0;
}
