"""Minimal ctypes binding of the pymecari C ABI v1 (mecari_capi.h) used by
uMecari's compatibility tooling. Not a public API."""
from __future__ import annotations

import ctypes
import json
from typing import Any

_c_char_p_p = ctypes.POINTER(ctypes.c_void_p)


class MecariError(RuntimeError):
    def __init__(self, code: int, msg: str):
        super().__init__(f"[{code}] {msg}")
        self.code = code


class Lib:
    def __init__(self, path: str):
        self.lib = lib = ctypes.CDLL(path)
        lib.mecari_capi_abi_version.restype = ctypes.c_uint32
        lib.mecari_build_info.restype = ctypes.c_char_p
        lib.mecari_engine_create.argtypes = [ctypes.c_char_p, ctypes.c_size_t, ctypes.c_uint64,
                                             ctypes.POINTER(ctypes.c_void_p), _c_char_p_p]
        lib.mecari_engine_create.restype = ctypes.c_int
        lib.mecari_engine_destroy.argtypes = [ctypes.c_void_p]
        for fn in ("mecari_engine_info_json",):
            getattr(lib, fn).argtypes = [ctypes.c_void_p, _c_char_p_p, ctypes.POINTER(ctypes.c_size_t), _c_char_p_p]
            getattr(lib, fn).restype = ctypes.c_int
        lib.mecari_engine_analyze_json.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t,
                                                   _c_char_p_p, ctypes.POINTER(ctypes.c_size_t), _c_char_p_p]
        lib.mecari_engine_analyze_json.restype = ctypes.c_int
        lib.mecari_split_moras_json.argtypes = [ctypes.c_char_p, ctypes.c_size_t, _c_char_p_p,
                                                ctypes.POINTER(ctypes.c_size_t), _c_char_p_p]
        lib.mecari_split_moras_json.restype = ctypes.c_int
        lib.mecari_normalize.argtypes = [ctypes.c_char_p, ctypes.c_size_t, ctypes.c_int, _c_char_p_p,
                                         ctypes.POINTER(ctypes.c_size_t), _c_char_p_p]
        lib.mecari_normalize.restype = ctypes.c_int
        lib.mecari_free.argtypes = [ctypes.c_void_p]
        if lib.mecari_capi_abi_version() != 1:
            raise RuntimeError(f"unsupported ABI {lib.mecari_capi_abi_version()}")

    def build_info(self) -> dict[str, Any]:
        return json.loads(self.lib.mecari_build_info().decode("utf-8"))

    def _take(self, rc: int, out: ctypes.c_void_p, out_len: ctypes.c_size_t, err: ctypes.c_void_p) -> str:
        try:
            if rc != 0:
                msg = ctypes.string_at(err.value).decode("utf-8", "replace") if err.value else ""
                raise MecariError(rc, msg)
            return ctypes.string_at(out.value, out_len.value).decode("utf-8")
        finally:
            if out.value:
                self.lib.mecari_free(out)
            if err.value:
                self.lib.mecari_free(err)

    def split_moras(self, pron: str) -> list[str]:
        b = pron.encode("utf-8")
        out, err, n = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_size_t()
        rc = self.lib.mecari_split_moras_json(b, len(b), ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
        return json.loads(self._take(rc, out, n, err))

    def normalize(self, text: str, for_braille: bool = False) -> str:
        b = text.encode("utf-8")
        out, err, n = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_size_t()
        rc = self.lib.mecari_normalize(b, len(b), int(for_braille), ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
        return self._take(rc, out, n, err)


class Engine:
    def __init__(self, lib: Lib, model_bytes: bytes):
        self.lib = lib
        h, err = ctypes.c_void_p(), ctypes.c_void_p()
        rc = lib.lib.mecari_engine_create(model_bytes, len(model_bytes), 0, ctypes.byref(h), ctypes.byref(err))
        if rc != 0:
            msg = ctypes.string_at(err.value).decode() if err.value else ""
            if err.value:
                lib.lib.mecari_free(err)
            raise MecariError(rc, msg)
        self.h = h

    def info(self) -> dict[str, Any]:
        out, err, n = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_size_t()
        rc = self.lib.lib.mecari_engine_info_json(self.h, ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
        return json.loads(self.lib._take(rc, out, n, err))

    def analyze_raw(self, text: str) -> str:
        b = text.encode("utf-8")
        out, err, n = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_size_t()
        rc = self.lib.lib.mecari_engine_analyze_json(self.h, b, len(b), ctypes.byref(out), ctypes.byref(n), ctypes.byref(err))
        return self.lib._take(rc, out, n, err)

    def analyze(self, text: str) -> dict[str, Any]:
        return json.loads(self.analyze_raw(text))

    def close(self) -> None:
        if self.h:
            self.lib.lib.mecari_engine_destroy(self.h)
            self.h = None
