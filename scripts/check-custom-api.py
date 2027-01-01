"""Rehearses the app against made-up model services on this Mac: what it sends, what it makes of odd answers, and that no key gets out.

    python3 scripts/check-custom-api.py .build/debug/VoiceDive
"""
import json
import os
import re
import subprocess
import sys
import threading
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

MODELS, CHAT = "GET /fixture/v1/models", "/fixture/v1/chat/completions"


class Fixture(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        # Some editors look at every newly opened port. Only their bare request for "/" is let through, never one for a redirect target.
        probe = (self.path == "/" and self.headers.get("User-Agent") == "cursor-port-probe"
                 and "Authorization" not in self.headers and "Cookie" not in self.headers
                 and "Transfer-Encoding" not in self.headers and self.headers.get("Content-Length", "0") == "0")
        if probe:
            self.send_error(404)
            return
        self.server.calls.append("GET " + self.path)
        if (self.path != "/fixture/v1/models"
                or self.headers.get("Authorization") != "Bearer mock-custom"
                or self.headers.get("Content-Length", "0") != "0"
                or "Transfer-Encoding" in self.headers or "Cookie" in self.headers):
            self.server.calls.append("bad request")
            self.send_error(400)
            return
        scenario = self.server.scenario
        if scenario == "timeout":
            self.server.over.wait(17)
            return
        self.send_response(scenario if isinstance(scenario, int) else 200)
        if scenario in (307, 308):
            self.send_header("Location", self.server.destination)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write({
            "listed": b'{"data":[{"id":"fixture-model"}]}', "wrong": b'{"data":[{"id":"fixture-model"}]}', "chatty": b'{"data":[{"id":"fixture-model"}]}',
            "missing": b'{"data":[{"id":"other"},{"id":"fixture-model-2"}]}',
            "invalid": b'{"error":"mock-custom"}',
        }.get(scenario, b'mock-custom'))

    def piece(self, text=None, end=None, **more):
        self.wfile.write(("data: " + json.dumps({"choices": [{"delta": {} if text is None else {"content": text}, "finish_reason": end}], **more}) + "\n\n").encode())

    def do_POST(self):
        self.server.calls.append(self.path)
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        plain = "temperature" not in body and "stream_options" not in body
        if (self.path != CHAT or self.headers.get("Authorization") != "Bearer mock-custom"
                or body.get("model") != "fixture-model" or body.get("stream") is not True
                or {"reasoning", "usage", "max_tokens"} & set(body) or not body.get("messages")
                or not all(isinstance(m.get("content"), str) for m in body["messages"])):
            self.server.calls.append("bad request")
            self.send_error(400)
            return
        scenario = self.server.scenario
        if scenario == "strict" and not plain or scenario == "missing":
            self.send_error(400)
            return
        if plain and scenario != "strict":
            self.server.calls.append("settings left out for no reason")
        if isinstance(scenario, int) and scenario != 404:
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
            "length": b'data: {"choices":[{"delta":{"content":"TYPE partial"}}]}\n\ndata: {"choices":[{"delta":{},"finish_reason":"length"}]}\n\ndata: [DONE]\n\n',
        }
        if scenario in failures:
            self.wfile.write(failures[scenario])
            return
        question = body["messages"][1]["content"]
        if "Reply with one line" in body["messages"][0]["content"]:   # asked for the next step
            button = re.search(r"^(c\d+) Click the (%s) button$" % ("Share" if scenario == "wrong" else "New Folder"), question, re.M)
            line = "Of course! Here we go" if scenario == "chatty" else f"{button[1]} 0.95 0.02 0.9" if button else "answer 0.9 0 0"
            parts = [line]
        else:
            parts = ["SAY fixture-", "reply\nDONE\n"]
        if scenario == "think":
            parts = ["<thi", "nk>OPEN partial\n", "STEP partial</think>", "\n\n"] + parts
        for i, part in enumerate(parts):
            self.piece(part, **({"usage": {"prompt_tokens": 10, "completion_tokens": i + 1, "total_tokens": 11 + i}} if scenario == "totals" else {}))
        if scenario in ("stop", "listed", "invalid", 404):
            self.piece(end="stop")
        else:
            self.wfile.write(b"data: [DONE]\n\n")


@contextmanager
def listening():
    with ThreadingHTTPServer(("127.0.0.1", 0), Fixture) as server:
        server.calls, server.over = [], threading.Event()
        server.daemon_threads = True
        thread = threading.Thread(target=server.serve_forever, args=(0.05,), daemon=True)
        thread.start()
        try:
            yield server
        finally:
            server.over.set()
            server.shutdown()
            thread.join()


def run(case):
    kind, scenario, expected, calls = case
    with listening() as server, listening() as other:
        server.scenario = scenario
        server.destination = ("/must-not-follow" if scenario == 307 else
                              f"http://127.0.0.1:{other.server_port}/must-not-follow")
        env = dict(os.environ, VOICEDIVE_FIXTURE_PORT=str(server.server_port))
        for key in ("VOICEDIVE_ALOUD", "OPENROUTER_API_KEY", "VOICEDIVE_FILM", "VOICEDIVE_OWN"):
            env.pop(key, None)
        said = "--test-connection" if kind == "test" else "What time is the review on Friday?"
        result = subprocess.run(
            [sys.argv[1], "-lang", "en", "--rehearse", said],
            input="mock-router\n", text=True, capture_output=True, timeout=50, env=env)
        out, name = result.stdout + result.stderr, f"{kind} {scenario}"
        if result.returncode:
            return f"FAIL {name}: exit {result.returncode}"
        if other.calls or server.calls != calls:
            return f"FAIL {name}: asked {server.calls}, redirect target {other.calls}"
        if "mock-router" in out or "mock-custom" in out:
            return f"FAIL {name}: a key was printed"
        if expected not in result.stdout or "partial" in result.stdout:
            return f"FAIL {name}: expected “{expected}”, got:\n{result.stdout}"
        return f"ok   {name}: {len(calls)} request{'s' * (len(calls) != 1)}"


# Trying a service out: its list of models first, then a button on a made-up screen.
TEST = [("test", s, words, calls) for s, words, calls in [
    ("listed", "It works", [MODELS, CHAT]), ("invalid", "It works", [MODELS, CHAT]), (404, "It works", [MODELS, CHAT]),
    ("wrong", "picked the wrong button", [MODELS, CHAT]), ("chatty", "right form", [MODELS, CHAT]),
    ("missing", "no such model. It has: fixture-model-2, other", [MODELS, CHAT, CHAT]),
    (401, "key is wrong", [MODELS]), (403, "key is wrong", [MODELS]), (429, "Too many requests", [MODELS]), (503, "has a fault", [MODELS]),
    (307, "redirects", [MODELS]), (308, "redirects", [MODELS]), ("timeout", "No answer in time", [MODELS])]]
# A sentence: one request for the next step, then one for the answer. A service on this Mac gets them one after the other.
TALK = [("talk", s, words, calls) for s, words, calls in [
    ("done", "fixture-reply", [CHAT] * 2), ("stop", "fixture-reply", [CHAT] * 2), ("think", "fixture-reply", [CHAT] * 2),
    ("strict", "fixture-reply", [CHAT] * 3), ("totals", "used 23 tokens", [CHAT] * 2),
    (307, "model service error 307", [CHAT] * 2), (308, "model service error 308", [CHAT] * 2), (429, "too many requests", [CHAT] * 2), (401, "the key is not valid", [CHAT] * 2),
    ("empty", "invalid or incomplete streaming reply", [CHAT] * 2), ("error", "invalid or incomplete streaming reply", [CHAT] * 2),
    ("malformed", "invalid or incomplete streaming reply", [CHAT] * 2), ("cut", "invalid or incomplete streaming reply", [CHAT] * 2), ("length", "cut the reply short", [CHAT] * 2)]]

if __name__ == "__main__":
    with ThreadPoolExecutor(6) as pool:
        results = list(pool.map(run, TEST + TALK))
    print("\n".join(results))
    bad = sum(r.startswith("FAIL") for r in results)
    print(f"{len(results) - bad} of {len(results)} passed")
    sys.exit(bool(bad))
