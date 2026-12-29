"""Exercise an uncompressed uMecari WebGL smoke build on loopback with Playwright."""
import argparse
import functools
import http.server
import json
from pathlib import Path
import re
import threading


class Local(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.path == "/favicon.ico":
            self.send_response(204)
            self.end_headers()
        else:
            super().do_GET()


def verify(text, version):
    if not text.startswith("UMECARI_SMOKE_OK "):
        raise ValueError("Missing success marker")
    report = json.JSONDecoder().raw_decode(text[text.index("{"):])[0]
    accents = [(p["text"], p["accentType"], p["pitch"]) for p in report["accentPhrases"]]
    if (report["ok"] is not True or report["isRealInference"] is not True
            or report["backend"] != "webgl" or report["unityVersion"] != version
            or report["scriptingBackend"] != "IL2CPP" or report["model"] != "prons_pitch"
            or report["pronunciation"] != "きょーわいーてんきですね"
            or "".join(t["surface"] for t in report["tokens"]) != "今日はいい天気ですね。"
            or accents != [("今日は", 1, "HLL"), ("いい", 1, "HL"), ("天気ですね", 1, "HLLLLL")]):
        raise ValueError("Unexpected WebGL result")
    return report


def exercise(browser, url, args):
    page = browser.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)
    page.on("requestfailed", lambda r: errors.append(r.url))
    page.on("response", lambda r: errors.append(str(r.status) + " " + r.url) if r.status >= 400 else None)
    model = "**/mecari_prons_pitch.bin.xz"
    for label in ["initial", "reload", "missing", "html", "restored"]:
        errors.clear()
        page.unroute(model)
        inject = label in ("missing", "html")
        if inject:
            code = 404 if label == "missing" else 200
            page.route(model, lambda route: route.fulfill(status=code, body="<html>invalid model</html>",
                                                         content_type="text/html"))
        if label == "initial":
            page.goto(url)
        else:
            page.reload()
        page.wait_for_selector("#umecari-status[data-status=ok], #umecari-status[data-status=error]", timeout=180000)
        status = page.locator("#umecari-status")
        text = status.text_content()
        state = status.get_attribute("data-status")
        record = {"browser": browser.version, "status": state, "marker": text, "errors": list(errors)}
        (args.out / (label + ".json")).write_text(json.dumps(record, ensure_ascii=False), encoding="utf8")
        if inject:
            reason = "404" if label == "missing" else "FlatBuffer"
            if state != "error" or "UMECARI_SMOKE_FAIL" not in text or reason not in text:
                raise RuntimeError(label)
        else:
            if state != "ok" or errors:
                raise RuntimeError(label)
            verify(text, args.unity)
        print(label, state, flush=True)


def check_link(bee, archive):
    dag, = bee.glob("Player*.dag.json")
    linked = set(re.findall(rb"libmecari_capi_webgl(?:_em[0-9]+)?\.a", dag.read_bytes()))
    if linked != {f"libmecari_capi_webgl_{archive}.a".encode()}:
        raise ValueError("Unexpected WebGL archives in Player DAG")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("player", "bee", "out"):
        parser.add_argument("--" + key, type=Path, required=True)
    parser.add_argument("--unity", required=True)
    parser.add_argument("--archive", required=True, choices=("em3", "em4"))
    parser.add_argument("--channel", choices=("chrome", "msedge", "chromium"), default="chromium")
    args = parser.parse_args()
    check_link(args.bee, args.archive)
    from playwright.sync_api import sync_playwright

    args.out.mkdir(parents=True)
    handler = functools.partial(Local, directory=str(args.player.resolve()))
    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler) as server, sync_playwright() as pw:
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            browser = pw.chromium.launch(channel=args.channel, headless=True,
                                         args=["--enable-unsafe-swiftshader", "--use-angle=swiftshader"])
            try:
                exercise(browser, "http://127.0.0.1:" + str(server.server_port) + "/", args)
            finally:
                browser.close()
        finally:
            server.shutdown()


if __name__ == "__main__":
    main()
