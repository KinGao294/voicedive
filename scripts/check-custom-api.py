"""Exercise the app's debug rehearsal against a loopback-only chat completions fixture."""
import json
import os
import subprocess
import sys
import threading
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


class Fixture(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        # A cloud IDE can probe newly opened ports even when the app is idle.
        # Only exempt its anonymous root check, never either redirect target.
        probe = (self.path == "/" and self.headers.get("User-Agent") == "cursor-port-probe"
                 and "Authorization" not in self.headers and "Cookie" not in self.headers
                 and "Transfer-Encoding" not in self.headers and self.headers.get("Content-Length", "0") == "0")
        if not probe:
            self.server.calls.append("unexpected GET")
        self.send_error(404)

    def do_POST(self):
        self.server.calls.append(self.path)
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if (self.path != "/fixture/v1/chat/completions"
                or self.headers.get("Authorization") != "Bearer mock-custom"
                or body.get("model") != "fixture-model" or body.get("stream") is not True
                or "reasoning" in body or "usage" in body or not body.get("messages")
                or not all(isinstance(m.get("content"), str) for m in body["messages"])):
            self.server.calls.append("bad request")
            self.send_error(400)
            return
        scenario = self.server.scenario
        if isinstance(scenario, int):
            self.send_response(scenario)
            if 300 <= scenario < 400:
                self.send_header("Location", self.server.destination)
            self.end_headers()
            return
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.end_headers()
        failures = {
            "empty": b"data: [DONE]\n\n",
            "error": b'data: {"error":{"message":"mock-custom"}}\n\n',
            "malformed": b"data: bad-json\n\ndata: [DONE]\n\n",
            "cut": b'data: {"choices":[{"delta":{"content":"TYPE partial"}}]}\n\n',
        }
        if scenario in failures:
            self.wfile.write(failures[scenario])
            return
        for prefix, part in [("data:", "SAY fixture-"), ("data: ", "reply\nDONE\n")]:
            payload = {"choices": [{"delta": {"content": part}}]}
            self.wfile.write((prefix + json.dumps(payload) + "\n\n").encode())
        if scenario == "stop":
            self.wfile.write(b'data: {"choices":[{"delta":{},"finish_reason":"stop"}]}\n\n')
        else:
            self.wfile.write(b"data: [DONE]\n\n")


@contextmanager
def listening():
    with ThreadingHTTPServer(("127.0.0.1", 0), Fixture) as server:
        server.calls = []
        thread = threading.Thread(target=server.serve_forever, args=(0.05,), daemon=True)
        thread.start()
        try:
            yield server
        finally:
            server.shutdown()
            thread.join()


def run(scenario, expected):
    with listening() as server, listening() as other:
        server.scenario = scenario
        server.destination = ("/must-not-follow" if scenario == 307 else
                              f"http://127.0.0.1:{other.server_port}/must-not-follow")
        env = dict(os.environ, VOICEDIVE_FIXTURE_PORT=str(server.server_port))
        for key in ("VOICEDIVE_ALOUD", "OPENROUTER_API_KEY", "VOICEDIVE_FILM"):
            env.pop(key, None)
        result = subprocess.run(
            [sys.argv[1], "-lang", "en", "--rehearse", "What time is the review on Friday?"],
            input="mock-router\n", text=True, capture_output=True, timeout=35, env=env, check=True)
        if other.calls or server.calls != ["/fixture/v1/chat/completions"]:
            raise SystemExit(f"FAIL: {scenario} unexpected request or payload "
                             f"(source={len(server.calls)}, redirect target={len(other.calls)})")
        if any(secret in result.stdout + result.stderr for secret in ("mock-router", "mock-custom")):
            raise SystemExit("FAIL: credential printed")
        if expected not in result.stdout or "partial" in result.stdout:
            raise SystemExit(f"FAIL: {scenario} missing expected reply/error or ran a partial action")
        print("PASS", scenario, "one text-only request, no redirect or credential output")


if __name__ == "__main__":
    for case in ("done", "stop"):
        run(case, "fixture-reply")
    for status in (307, 308, 429):
        run(status, f"model service error {status}")
    run(401, "the key is not valid")
    for case in ("empty", "error", "malformed", "cut"):
        run(case, "invalid or incomplete streaming reply")
