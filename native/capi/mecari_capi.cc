// Copyright 2026 uMecari authors.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// uMecari implementation of the pymecari C ABI v1
// (native/include/mecari_capi/mecari_capi.h, copied from ayutaz/pymecari).
//
// This is a minimal proof-of-concept implementation used until pymecari
// publishes language-neutral native artifacts. It wraps the official Mecari
// web demo engine (mecari::web_demo::MecariWebDemoEngine), i.e. exactly the
// upstream pipeline NormalizeAndRewrite -> Analyze -> PredictAccents -> token
// extraction mapped onto the original text. No inference logic lives here.
//
// Known differences from the header contract (see docs/NATIVE_REQUIREMENTS.md):
//  - mecari_engine_analyze_corpus returns MECARI_UNIMPLEMENTED (it needs the
//    protobuf-based CLI serializers, which would roughly double the binary).
//  - "semiotic_type" is always null (the web demo engine does not expose it).

#include "mecari_capi/mecari_capi.h"

#include <atomic>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <memory>
#include <string>
#include <utility>
#include <vector>

#include "absl/status/status.h"
#include "absl/status/statusor.h"
#include "absl/strings/string_view.h"
#include "mecari/input_normalization.h"
#include "mecari/pron_type.h"
#include "mecari/web_demo/mecari_web_demo_core.h"
#include "mecari/web_demo/wasm_icu_init.h"

#ifndef UMECARI_NATIVE_VERSION
#define UMECARI_NATIVE_VERSION "0.1.0"
#endif
#ifndef UMECARI_UPSTREAM_COMMIT
#define UMECARI_UPSTREAM_COMMIT "unknown"
#endif

#define UMECARI_STR2(x) #x
#define UMECARI_STR(x) UMECARI_STR2(x)

struct MecariEngine {
  mecari::web_demo::MecariWebDemoEngine engine;
  bool has_pitch_accent = false;
  mecari::PronType pron_type = mecari::PronType::kProns;
};

namespace {

constexpr char kModelId[] = "m";
constexpr uint64_t kDefaultMaxDecompressedBytes = 512ULL << 20;

// Copies `s` into a NUL-terminated buffer allocated with malloc (released by
// mecari_free). Returns nullptr on allocation failure.
char* DupString(absl::string_view s) {
  char* p = static_cast<char*>(std::malloc(s.size() + 1));
  if (p == nullptr) return nullptr;
  if (!s.empty()) std::memcpy(p, s.data(), s.size());
  p[s.size()] = '\0';
  return p;
}

void SetError(char** err_msg, absl::string_view msg) {
  if (err_msg != nullptr) *err_msg = DupString(msg);
}

void ClearError(char** err_msg) {
  if (err_msg != nullptr) *err_msg = nullptr;
}

int ToCode(const absl::Status& status) {
  switch (status.code()) {
    case absl::StatusCode::kOk:
      return MECARI_OK;
    case absl::StatusCode::kCancelled:
      return MECARI_CANCELLED;
    case absl::StatusCode::kInvalidArgument:
      return MECARI_INVALID_ARGUMENT;
    case absl::StatusCode::kNotFound:
      return MECARI_NOT_FOUND;
    case absl::StatusCode::kResourceExhausted:
      return MECARI_RESOURCE_EXHAUSTED;
    case absl::StatusCode::kFailedPrecondition:
      return MECARI_FAILED_PRECONDITION;
    case absl::StatusCode::kOutOfRange:
      return MECARI_OUT_OF_RANGE;
    case absl::StatusCode::kUnimplemented:
      return MECARI_UNIMPLEMENTED;
    case absl::StatusCode::kInternal:
      return MECARI_INTERNAL;
    default:
      return MECARI_UNKNOWN;
  }
}

int Fail(char** err_msg, int code, absl::string_view msg) {
  SetError(err_msg, msg);
  return code;
}

int Fail(char** err_msg, const absl::Status& status) {
  return Fail(err_msg, ToCode(status), status.message());
}

int Emit(const std::string& s, char** out, size_t* out_len, char** err_msg) {
  if (out == nullptr) {
    return Fail(err_msg, MECARI_INVALID_ARGUMENT, "output pointer is NULL");
  }
  *out = DupString(s);
  if (*out == nullptr) {
    return Fail(err_msg, MECARI_RESOURCE_EXHAUSTED, "out of memory");
  }
  if (out_len != nullptr) *out_len = s.size();
  ClearError(err_msg);
  return MECARI_OK;
}

// Strict UTF-8 validation (RFC 3629): rejects overlong forms, surrogates and
// code points above U+10FFFF. Embedded NUL is valid.
bool IsValidUtf8(const unsigned char* s, size_t n) {
  size_t i = 0;
  while (i < n) {
    const unsigned char c = s[i];
    if (c < 0x80) {
      ++i;
      continue;
    }
    size_t len;
    uint32_t cp;
    if (c >= 0xC2 && c <= 0xDF) {
      len = 2;
      cp = c & 0x1F;
    } else if (c >= 0xE0 && c <= 0xEF) {
      len = 3;
      cp = c & 0x0F;
    } else if (c >= 0xF0 && c <= 0xF4) {
      len = 4;
      cp = c & 0x07;
    } else {
      return false;
    }
    if (n - i < len) return false;
    for (size_t k = 1; k < len; ++k) {
      const unsigned char cc = s[i + k];
      if ((cc & 0xC0) != 0x80) return false;
      cp = (cp << 6) | (cc & 0x3F);
    }
    if (len == 3 && (cp < 0x800 || (cp >= 0xD800 && cp <= 0xDFFF))) {
      return false;
    }
    if (len == 4 && (cp < 0x10000 || cp > 0x10FFFF)) return false;
    i += len;
  }
  return true;
}

bool CheckText(const char* text, size_t len, char** err_msg, int* code) {
  if (text == nullptr && len != 0) {
    *code = Fail(err_msg, MECARI_INVALID_ARGUMENT, "text is NULL");
    return false;
  }
  if (len != 0 &&
      !IsValidUtf8(reinterpret_cast<const unsigned char*>(text), len)) {
    *code = Fail(err_msg, MECARI_INVALID_ARGUMENT, "input is not valid UTF-8");
    return false;
  }
  return true;
}

absl::string_view View(const char* text, size_t len) {
  return len == 0 ? absl::string_view() : absl::string_view(text, len);
}

void AppendJsonString(std::string& out, absl::string_view s) {
  static constexpr char kHex[] = "0123456789abcdef";
  out.push_back('"');
  for (const char ch : s) {
    const unsigned char c = static_cast<unsigned char>(ch);
    switch (c) {
      case '"':
        out += "\\\"";
        break;
      case '\\':
        out += "\\\\";
        break;
      case '\n':
        out += "\\n";
        break;
      case '\r':
        out += "\\r";
        break;
      case '\t':
        out += "\\t";
        break;
      case '\b':
        out += "\\b";
        break;
      case '\f':
        out += "\\f";
        break;
      default:
        if (c < 0x20 || c == 0x7F) {
          out += "\\u00";
          out.push_back(kHex[c >> 4]);
          out.push_back(kHex[c & 0xF]);
        } else {
          out.push_back(ch);
        }
    }
  }
  out.push_back('"');
}

void AppendBool(std::string& out, bool b) { out += b ? "true" : "false"; }

const char* PronTypeName(mecari::PronType t) {
  switch (t) {
    case mecari::PronType::kProns:
      return "prons";
    case mecari::PronType::kReadings:
      return "readings";
    case mecari::PronType::kTenji:
      return "tenji";
  }
  return "unknown";
}

std::string BuildInfoJson() {
  std::string s = "{\"abi_version\":";
  s += std::to_string(MECARI_CAPI_ABI_VERSION);
  s += ",\"pymecari_native_version\":null";
  s += ",\"umecari_native_version\":";
  AppendJsonString(s, UMECARI_NATIVE_VERSION);
  s += ",\"implementation\":\"umecari-poc\"";
  s += ",\"upstream_commit\":";
  AppendJsonString(s, UMECARI_UPSTREAM_COMMIT);
  s += ",\"compiler\":";
#if defined(__clang__)
  AppendJsonString(s, "clang " __clang_version__);
#elif defined(_MSC_VER)
  AppendJsonString(s, "msvc " UMECARI_STR(_MSC_VER));
#else
  AppendJsonString(s, "unknown");
#endif
  s += ",\"analyze_corpus\":false";
  s += ",\"icu_data\":\"embedded-slice\"";
  s += "}";
  return s;
}

}  // namespace

extern "C" {

MECARI_CAPI_EXPORT uint32_t mecari_capi_abi_version(void) {
  return MECARI_CAPI_ABI_VERSION;
}

MECARI_CAPI_EXPORT const char* mecari_build_info(void) {
  // Function-local static: initialized once, thread-safe, never freed.
  static const std::string* const info = new std::string(BuildInfoJson());
  return info->c_str();
}

MECARI_CAPI_EXPORT int mecari_engine_create(const uint8_t* data, size_t len,
                                            uint64_t max_decompressed_bytes,
                                            MecariEngine** out_engine,
                                            char** err_msg) {
  ClearError(err_msg);
  if (out_engine == nullptr) {
    return Fail(err_msg, MECARI_INVALID_ARGUMENT, "out_engine is NULL");
  }
  *out_engine = nullptr;
  if (data == nullptr || len == 0) {
    return Fail(err_msg, MECARI_INVALID_ARGUMENT, "model data is empty");
  }
  if (absl::Status s = mecari::web_demo::EnsureIcuDataInitialized(); !s.ok()) {
    return Fail(err_msg, s);
  }
  const uint64_t limit = max_decompressed_bytes == 0
                             ? kDefaultMaxDecompressedBytes
                             : max_decompressed_bytes;
  auto engine = std::make_unique<MecariEngine>();
  const absl::string_view bytes(reinterpret_cast<const char*>(data), len);
  static constexpr absl::string_view kXzMagic("\xFD" "7zXZ\x00", 6);
  absl::Status status;
  if (bytes.size() >= kXzMagic.size() &&
      bytes.substr(0, kXzMagic.size()) == kXzMagic) {
    mecari::web_demo::StreamingXzDecompressor decompressor(
        static_cast<size_t>(limit));
    status = decompressor.FeedChunk(bytes);
    if (status.ok()) {
      status = engine->engine.LoadModelFromDecompressor(kModelId, decompressor);
    }
  } else {
    if (len > limit) {
      return Fail(err_msg, MECARI_RESOURCE_EXHAUSTED,
                  "model is larger than max_decompressed_bytes");
    }
    status = engine->engine.LoadModelBytes(kModelId, bytes);
  }
  if (!status.ok()) return Fail(err_msg, status);
  auto info = engine->engine.GetModelInfo(kModelId);
  if (!info.ok()) return Fail(err_msg, info.status());
  engine->has_pitch_accent = info->first;
  engine->pron_type = info->second;
  *out_engine = engine.release();
  return MECARI_OK;
}

MECARI_CAPI_EXPORT void mecari_engine_destroy(MecariEngine* engine) {
  delete engine;
}

MECARI_CAPI_EXPORT int mecari_engine_info_json(const MecariEngine* engine,
                                               char** out_json,
                                               size_t* out_len,
                                               char** err_msg) {
  ClearError(err_msg);
  if (engine == nullptr) {
    return Fail(err_msg, MECARI_INVALID_ARGUMENT, "engine is NULL");
  }
  std::string s = "{\"has_pitch_accent\":";
  AppendBool(s, engine->has_pitch_accent);
  s += ",\"pron_type\":\"";
  s += PronTypeName(engine->pron_type);
  s += "\",\"model_kind\":\"";
  s += engine->has_pitch_accent ? "linear_accent" : "linear_pron_only";
  s += "\"}";
  return Emit(s, out_json, out_len, err_msg);
}

MECARI_CAPI_EXPORT int mecari_engine_analyze_json(const MecariEngine* engine,
                                                  const char* text,
                                                  size_t text_len,
                                                  char** out_json,
                                                  size_t* out_len,
                                                  char** err_msg) {
  ClearError(err_msg);
  if (engine == nullptr) {
    return Fail(err_msg, MECARI_INVALID_ARGUMENT, "engine is NULL");
  }
  int code = MECARI_OK;
  if (!CheckText(text, text_len, err_msg, &code)) return code;
  if (absl::Status s = mecari::web_demo::EnsureIcuDataInitialized(); !s.ok()) {
    return Fail(err_msg, s);
  }
  const absl::string_view input = View(text, text_len);
  auto result = engine->engine.Analyze(kModelId, input);
  if (!result.ok()) return Fail(err_msg, result.status());

  std::string s;
  s.reserve(256 + input.size() * 24);
  s += "{\"normalized_text\":";
  AppendJsonString(s, result->normalized_text);
  s += ",\"has_normalization_changes\":";
  AppendBool(s, result->has_normalization_changes);
  s += ",\"has_pitch_accent\":";
  AppendBool(s, result->has_pitch_accent);
  s += ",\"trailing_whitespace\":";
  AppendJsonString(s, result->trailing_whitespace);
  s += ",\"tokens\":[";
  bool first_token = true;
  for (const auto& t : result->tokens) {
    if (!first_token) s.push_back(',');
    first_token = false;
    s += "{\"surface\":";
    AppendJsonString(s, t.surface);
    s += ",\"normalized_surface\":";
    AppendJsonString(s, t.normalized_surface);
    s += ",\"leading_whitespace\":";
    AppendJsonString(s, t.leading_whitespace);
    s += ",\"orig_byte_begin\":";
    s += std::to_string(t.orig_byte_begin);
    s += ",\"orig_byte_end\":";
    s += std::to_string(t.orig_byte_end);
    s += ",\"norm_byte_begin\":";
    s += std::to_string(t.norm_byte_begin);
    s += ",\"norm_byte_end\":";
    s += std::to_string(t.norm_byte_end);
    s += ",\"is_semiotic\":";
    AppendBool(s, t.is_semiotic);
    s += ",\"semiotic_type\":null,\"pron_parts\":[";
    bool first_part = true;
    for (const auto& p : t.pron_parts) {
      if (!first_part) s.push_back(',');
      first_part = false;
      s += "{\"pron\":";
      AppendJsonString(s, p.pronunciation);
      s += ",\"is_special\":";
      AppendBool(s, mecari::web_demo::MecariWebDemoEngine::IsSpecialPronunciation(
                        p.pronunciation));
      s += ",\"is_foreign_script\":";
      AppendBool(s, p.is_foreign_script);
      s += ",\"has_accent\":";
      AppendBool(s, p.has_accent);
      s += ",\"phrase_start\":";
      AppendBool(s, p.phrase_start);
      s += ",\"accent_type\":";
      s += std::to_string(static_cast<int>(p.accent_type));
      s.push_back('}');
    }
    s += "]}";
  }
  s += "]}";
  return Emit(s, out_json, out_len, err_msg);
}

MECARI_CAPI_EXPORT int mecari_engine_analyze_corpus(
    const MecariEngine* engine, const char* text, size_t text_len,
    const char* output_format, char** out, size_t* out_len, char** err_msg) {
  (void)engine;
  (void)text;
  (void)text_len;
  (void)output_format;
  if (out != nullptr) *out = nullptr;
  if (out_len != nullptr) *out_len = 0;
  return Fail(err_msg, MECARI_UNIMPLEMENTED,
              "mecari_engine_analyze_corpus is not available in the uMecari "
              "proof-of-concept native build");
}

MECARI_CAPI_EXPORT int mecari_normalize(const char* text, size_t text_len,
                                        int for_braille, char** out,
                                        size_t* out_len, char** err_msg) {
  ClearError(err_msg);
  int code = MECARI_OK;
  if (!CheckText(text, text_len, err_msg, &code)) return code;
  if (absl::Status s = mecari::web_demo::EnsureIcuDataInitialized(); !s.ok()) {
    return Fail(err_msg, s);
  }
  auto normalized = mecari::NormalizeAndRewrite(
      mecari::NormalizeTextOptions{.for_braille = for_braille != 0},
      View(text, text_len));
  if (!normalized.ok()) return Fail(err_msg, normalized.status());
  return Emit(*normalized, out, out_len, err_msg);
}

MECARI_CAPI_EXPORT int mecari_split_moras_json(const char* pron,
                                               size_t pron_len, char** out_json,
                                               size_t* out_len,
                                               char** err_msg) {
  ClearError(err_msg);
  int code = MECARI_OK;
  if (!CheckText(pron, pron_len, err_msg, &code)) return code;
  const std::vector<std::string> moras =
      mecari::web_demo::MecariWebDemoEngine::SplitIntoMorasForRuby(
          View(pron, pron_len));
  std::string s = "[";
  for (size_t i = 0; i < moras.size(); ++i) {
    if (i != 0) s.push_back(',');
    AppendJsonString(s, moras[i]);
  }
  s.push_back(']');
  return Emit(s, out_json, out_len, err_msg);
}

MECARI_CAPI_EXPORT size_t mecari_count_moras(const char* pron,
                                             size_t pron_len) {
  if (pron == nullptr || pron_len == 0) return 0;
  if (!IsValidUtf8(reinterpret_cast<const unsigned char*>(pron), pron_len)) {
    return 0;
  }
  return mecari::web_demo::MecariWebDemoEngine::CountMoras(
      View(pron, pron_len));
}

MECARI_CAPI_EXPORT int mecari_is_special_pron(const char* pron,
                                              size_t pron_len) {
  if (pron == nullptr || pron_len == 0) return 0;
  return mecari::web_demo::MecariWebDemoEngine::IsSpecialPronunciation(
             View(pron, pron_len))
             ? 1
             : 0;
}

MECARI_CAPI_EXPORT void mecari_free(void* ptr) { std::free(ptr); }

}  // extern "C"
