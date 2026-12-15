/*
 * bench_capi: baseline benchmark of the mecari_capi C ABI (official Mecari C++
 * core, no managed layer). Used by uMecari's benchmark suite as the "native"
 * reference point.
 *
 * Build (macOS):  clang -O2 -std=c11 -I native/include benchmarks/native/bench_capi.c \
 *                   -L build/native/macos-arm64 -lmecari_capi \
 *                   -Wl,-rpath,@loader_path -o bench_capi
 * Build (Linux):  cc -O2 -std=gnu11 -I native/include benchmarks/native/bench_capi.c \
 *                   -L <dir> -lmecari_capi -Wl,-rpath,'$ORIGIN' -lpthread -o bench_capi
 *
 * Usage: bench_capi --model <m.bin.xz> --corpus <file.lp> --out <result.json>
 *                   [--name <model name>] [--iterations N] [--warmup N] [--threads T]
 *
 * The corpus is the length-prefixed format written by
 * benchmarks/compare/prepare_corpus.py:
 *   <id>\t<category>\t<byte_len>\n<byte_len bytes>\n
 *
 * Every measured call is mecari_engine_analyze_json + mecari_free (the same work
 * a binding has to do on the native side). Model load is measured separately.
 */
#if defined(__linux__)
#define _GNU_SOURCE
#endif
#include <errno.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

#if defined(__APPLE__)
#include <mach/mach.h>
#include <pthread/qos.h>
#endif

/* On Apple Silicon, ask for P-cores (QoS user-interactive) so that results do not depend on
 * whether the scheduler placed the thread on an efficiency core. No-op elsewhere. */
static void prefer_performance_cores(void) {
#if defined(__APPLE__)
  pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0);
#endif
}

#include "mecari_capi/mecari_capi.h"

typedef struct {
  char* text;
  size_t len;
} Sentence;

static double thread_cpu_s(void) {
  struct timespec ts;
  clock_gettime(CLOCK_THREAD_CPUTIME_ID, &ts);
  return (double)ts.tv_sec + (double)ts.tv_nsec * 1e-9;
}

static double now_s(void) {
  struct timespec ts;
  clock_gettime(CLOCK_MONOTONIC, &ts);
  return (double)ts.tv_sec + (double)ts.tv_nsec * 1e-9;
}

/* Current resident set size in KiB (0 if unknown). */
static long rss_kb(void) {
#if defined(__APPLE__)
  mach_task_basic_info_data_t info;
  mach_msg_type_number_t count = MACH_TASK_BASIC_INFO_COUNT;
  if (task_info(mach_task_self(), MACH_TASK_BASIC_INFO, (task_info_t)&info,
                &count) == KERN_SUCCESS)
    return (long)(info.resident_size / 1024);
  return 0;
#elif defined(__linux__)
  FILE* f = fopen("/proc/self/statm", "r");
  long pages = 0, resident = 0;
  if (!f) return 0;
  if (fscanf(f, "%ld %ld", &pages, &resident) != 2) resident = 0;
  fclose(f);
  return resident * 4; /* assume 4 KiB pages */
#else
  return 0;
#endif
}

static unsigned char* read_file(const char* path, size_t* out_len) {
  FILE* f = fopen(path, "rb");
  if (!f) return NULL;
  fseek(f, 0, SEEK_END);
  long n = ftell(f);
  fseek(f, 0, SEEK_SET);
  unsigned char* buf = (unsigned char*)malloc((size_t)n + 1);
  if (!buf || fread(buf, 1, (size_t)n, f) != (size_t)n) {
    fclose(f);
    free(buf);
    return NULL;
  }
  fclose(f);
  buf[n] = 0;
  *out_len = (size_t)n;
  return buf;
}

static Sentence* load_corpus(const char* path, size_t* count) {
  size_t len = 0;
  unsigned char* buf = read_file(path, &len);
  if (!buf) return NULL;
  size_t cap = 512, n = 0, p = 0;
  Sentence* s = (Sentence*)malloc(cap * sizeof(Sentence));
  while (p < len) {
    /* header line: id \t category \t byte_len \n */
    size_t eol = p;
    while (eol < len && buf[eol] != '\n') eol++;
    if (eol >= len) break;
    size_t last_tab = eol;
    while (last_tab > p && buf[last_tab - 1] != '\t') last_tab--;
    size_t blen = (size_t)strtoull((const char*)buf + last_tab, NULL, 10);
    p = eol + 1;
    if (p + blen > len) break;
    if (n == cap) {
      cap *= 2;
      s = (Sentence*)realloc(s, cap * sizeof(Sentence));
    }
    s[n].text = (char*)malloc(blen + 1);
    memcpy(s[n].text, buf + p, blen);
    s[n].text[blen] = 0;
    s[n].len = blen;
    n++;
    p += blen + 1; /* trailing \n */
  }
  free(buf);
  *count = n;
  return s;
}

static int cmp_double(const void* a, const void* b) {
  double x = *(const double*)a, y = *(const double*)b;
  return x < y ? -1 : x > y ? 1 : 0;
}

/* Nearest-rank percentile of a sorted array. */
static double pct(const double* v, size_t n, double q) {
  if (n == 0) return 0;
  size_t rank = (size_t)(q / 100.0 * (double)n + 0.999999999);
  if (rank < 1) rank = 1;
  if (rank > n) rank = n;
  return v[rank - 1];
}

typedef struct {
  const MecariEngine* engine;
  const Sentence* sentences;
  size_t nsent;
  size_t total_calls;
  atomic_size_t* next;
  double* lat_us; /* indexed by call number */
  double* cpu_us; /* thread CPU time per call */
  atomic_long* errors;
} Worker;

static void* worker_main(void* arg) {
  Worker* w = (Worker*)arg;
  prefer_performance_cores();
  for (;;) {
    size_t i = atomic_fetch_add(w->next, 1);
    if (i >= w->total_calls) break;
    const Sentence* s = &w->sentences[i % w->nsent];
    char* out = NULL;
    size_t out_len = 0;
    char* err = NULL;
    double c0 = thread_cpu_s();
    double t0 = now_s();
    int rc = mecari_engine_analyze_json(w->engine, s->text, s->len, &out,
                                        &out_len, &err);
    mecari_free(out);
    double t1 = now_s();
    double c1 = thread_cpu_s();
    if (rc != MECARI_OK) atomic_fetch_add(w->errors, 1);
    w->cpu_us[i] = (c1 - c0) * 1e6;
    mecari_free(err);
    w->lat_us[i] = (t1 - t0) * 1e6;
  }
  return NULL;
}

static void json_str(FILE* f, const char* s) {
  fputc('"', f);
  for (; *s; s++) {
    if (*s == '"' || *s == '\\') fputc('\\', f);
    if ((unsigned char)*s < 0x20) {
      fprintf(f, "\\u%04x", (unsigned char)*s);
      continue;
    }
    fputc(*s, f);
  }
  fputc('"', f);
}

int main(int argc, char** argv) {
  const char *model = NULL, *corpus = NULL, *outp = NULL, *name = "unknown";
  int iterations = 5, warmup = 1, threads = 1;
  for (int i = 1; i + 1 < argc; i += 2) {
    if (!strcmp(argv[i], "--model")) model = argv[i + 1];
    else if (!strcmp(argv[i], "--corpus")) corpus = argv[i + 1];
    else if (!strcmp(argv[i], "--out")) outp = argv[i + 1];
    else if (!strcmp(argv[i], "--name")) name = argv[i + 1];
    else if (!strcmp(argv[i], "--iterations")) iterations = atoi(argv[i + 1]);
    else if (!strcmp(argv[i], "--warmup")) warmup = atoi(argv[i + 1]);
    else if (!strcmp(argv[i], "--threads")) threads = atoi(argv[i + 1]);
    else {
      fprintf(stderr, "unknown arg %s\n", argv[i]);
      return 2;
    }
  }
  if (!model || !corpus || !outp || iterations < 1 || threads < 1) {
    fprintf(stderr,
            "usage: %s --model m.bin.xz --corpus c.lp --out r.json [--name n] "
            "[--iterations N] [--warmup N] [--threads T]\n",
            argv[0]);
    return 2;
  }

  prefer_performance_cores();
  size_t nsent = 0;
  Sentence* sentences = load_corpus(corpus, &nsent);
  if (!sentences || nsent == 0) {
    fprintf(stderr, "cannot load corpus %s\n", corpus);
    return 1;
  }

  long rss_before = rss_kb();
  double t0 = now_s();
  size_t mlen = 0;
  unsigned char* mbytes = read_file(model, &mlen);
  double t1 = now_s();
  if (!mbytes) {
    fprintf(stderr, "cannot read model %s: %s\n", model, strerror(errno));
    return 1;
  }
  MecariEngine* engine = NULL;
  char* err = NULL;
  int rc = mecari_engine_create(mbytes, mlen, 0, &engine, &err);
  double t2 = now_s();
  if (rc != MECARI_OK) {
    fprintf(stderr, "engine_create failed (%d): %s\n", rc, err ? err : "");
    return 1;
  }
  free(mbytes); /* bytes are copied by the library */
  long rss_after_init = rss_kb();

  /* warm-up: full passes over the corpus, single thread, not measured */
  for (int w = 0; w < warmup; w++) {
    for (size_t i = 0; i < nsent; i++) {
      char* out = NULL;
      size_t ol = 0;
      char* e = NULL;
      mecari_engine_analyze_json(engine, sentences[i].text, sentences[i].len,
                                 &out, &ol, &e);
      mecari_free(out);
      mecari_free(e);
    }
  }

  size_t total = nsent * (size_t)iterations;
  double* lat = (double*)calloc(total, sizeof(double));
  double* cpu = (double*)calloc(total, sizeof(double));
  double load_before[3] = {0, 0, 0};
  getloadavg(load_before, 3);
  atomic_size_t next = 0;
  atomic_long errors = 0;
  Worker w = {engine, sentences, nsent, total, &next, lat, cpu, &errors};
  pthread_t* th = (pthread_t*)malloc(sizeof(pthread_t) * (size_t)threads);
  double r0 = now_s();
  for (int t = 0; t < threads; t++) pthread_create(&th[t], NULL, worker_main, &w);
  for (int t = 0; t < threads; t++) pthread_join(th[t], NULL);
  double r1 = now_s();
  long rss_after_run = rss_kb();

  double sum = 0;
  for (size_t i = 0; i < total; i++) sum += lat[i];
  qsort(lat, total, sizeof(double), cmp_double);
  double csum = 0;
  for (size_t i = 0; i < total; i++) csum += cpu[i];
  qsort(cpu, total, sizeof(double), cmp_double);

  FILE* f = fopen(outp, "w");
  if (!f) {
    fprintf(stderr, "cannot write %s\n", outp);
    return 1;
  }
  char label[256];
  snprintf(label, sizeof label, "mecari_capi C ABI v%u (C, direct)",
           mecari_capi_abi_version());
  fprintf(f, "{\"runner\":\"native-c\",\"label\":");
  json_str(f, label);
  fprintf(f, ",\"output_scope\":\"mecari-analysis (ABI v1 JSON string; no parsing)\"");
  fprintf(f, ",\"model\":");
  json_str(f, name);
  fprintf(f,
          ",\"threads\":%d,\"corpus_sentences\":%zu,\"iterations\":%d,"
          "\"warmup_passes\":%d,\"measured_calls\":%zu",
          threads, nsent, iterations, warmup, total);
  fprintf(f, ",\"file_read_ms\":%.3f,\"init_ms\":%.3f", (t1 - t0) * 1e3,
          (t2 - t1) * 1e3);
  fprintf(f,
          ",\"latency_us\":{\"p50\":%.2f,\"p95\":%.2f,\"p99\":%.2f,\"mean\":%.2f,"
          "\"min\":%.2f,\"max\":%.2f}",
          pct(lat, total, 50), pct(lat, total, 95), pct(lat, total, 99),
          sum / (double)total, lat[0], lat[total - 1]);
  fprintf(f,
          ",\"cpu_us\":{\"p50\":%.2f,\"p95\":%.2f,\"p99\":%.2f,\"mean\":%.2f}",
          pct(cpu, total, 50), pct(cpu, total, 95), pct(cpu, total, 99),
          csum / (double)total);
  fprintf(f, ",\"throughput_sentences_per_s\":%.2f", (double)total / (r1 - r0));
  fprintf(f, ",\"loadavg_1m\":%.2f", load_before[0]);
  fprintf(f, ",\"rss_kb\":{\"before_init\":%ld,\"after_init\":%ld,\"after_run\":%ld}",
          rss_before, rss_after_init, rss_after_run);
  fprintf(f, ",\"errors\":%ld,\"runtime\":", (long)atomic_load(&errors));
  json_str(f, mecari_build_info());
  fprintf(f, ",\"notes\":\"model load = mecari_engine_create (XZ decompress + FlatBuffer verify); latency = analyze_json + free\"}\n");
  fclose(f);

  mecari_engine_destroy(engine);
  fprintf(stderr, "[native-c] %s threads=%d p50=%.1fus p95=%.1fus thr=%.1f/s init=%.1fms\n",
          name, threads, pct(lat, total, 50), pct(lat, total, 95),
          (double)total / (r1 - r0), (t2 - t1) * 1e3);
  return 0;
}
