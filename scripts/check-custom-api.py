"""Exercise the app's debug rehearsal against a loopback-only chat completions fixture."""
import json
import os
import subprocess
import sys
import threading
from http.server import BaseHTTPRequestHandler, HTTPServer


class Fixture(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        self.server.calls.append("unexpected GET")
        self.send_error(404)

    def do_POST(self):
        self.server.calls.append(self.path)
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if (self.path != "/fixture/v1/chat/completions"
                or self.headers.get("Authorization") != "Bearer mock-custom"
                or body.get("model") != "fixture-model" or body.get("stream") is not True
                or "reasoning" in body or "usage" in body or not body.get("messages")):
            self.server.calls.append("bad request")
            self.send_error(400)
            return
        if self.server.redirect:
            self.send_response(307)
            self.send_header("Location", "/must-not-follow")
            self.end_headers()
            return
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.end_headers()
        for prefix, part in [("data:", "SAY fixture-"), ("data: ", "reply\nDONE\n")]:
            payload = {"choices": [{"delta": {"content": part}}]}
            self.wfile.write((prefix + json.dumps(payload) + "\n\n").encode())
        self.wfile.write(b"data: [DONE]\n\n")


def run(redirect):
    with HTTPServer(("127.0.0.1", 0), Fixture) as server:
        server.calls = []
        server.redirect = redirect
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        env = dict(os.environ, VOICEDIVE_FIXTURE_PORT=str(server.server_port))
        for key in ("VOICEDIVE_ALOUD", "OPENROUTER_API_KEY", "VOICEDIVE_FILM"):
            env.pop(key, None)
        try:
            result = subprocess.run(
                [sys.argv[1], "-lang", "en", "--rehearse", "What time is the review on Friday?"],
                input="mock-router\n", text=True, capture_output=True, timeout=35, env=env, check=True)
        finally:
            server.shutdown()
            thread.join()
        if server.calls != ["/fixture/v1/chat/completions"]:
            raise SystemExit("FAIL: unexpected number, destination, method, credentials or payload")
        if any(secret in result.stdout + result.stderr for secret in ("mock-router", "mock-custom")):
            raise SystemExit("FAIL: credential printed")
        if ("307" if redirect else "fixture-reply") not in result.stdout:
            raise SystemExit("FAIL: missing expected reply or error in rehearsal")
        print("PASS", "307 blocked" if redirect else "rehearsal + SSE", "1 request")


if __name__ == "__main__":
    run(False)
    run(True)
