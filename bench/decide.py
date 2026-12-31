"""Compares decision models on latency and Chinese accuracy. Key: OPENROUTER_API_KEY or the macOS keychain.
usage: python3 bench/decide.py model [model ...]"""
import http.client, json, os, pathlib, random, ssl, statistics as st, subprocess, sys, time, urllib.parse
from concurrent.futures import ThreadPoolExecutor
D = json.loads(pathlib.Path(__file__).with_name("cases.json").read_text())
KEY = os.environ.get("OPENROUTER_API_KEY") or subprocess.run(["security","find-generic-password","-a","openrouter","-s","voicedive-dev-openrouter","-w"],capture_output=True,text=True).stdout.strip()
EXITS = {"write": "需要起草或输入一段文字", "plan": "需要拆成好几步才能完成", "none": "以上都不合适，或者这句话不是在下指令"}
class Conn:
    def __init__(s): s.c = None
    def open(s):
        px = urllib.parse.urlparse(os.environ.get("https_proxy") or "")
        ctx = ssl.create_default_context()
        if px.hostname:
            s.c = http.client.HTTPSConnection(px.hostname, px.port, timeout=8, context=ctx); s.c.set_tunnel("openrouter.ai", 443)
        else: s.c = http.client.HTTPSConnection("openrouter.ai", 443, timeout=8, context=ctx)
        s.c.connect()
    def post(s, body):
        if s.c is None: s.open()
        t = time.perf_counter()
        try:
            s.c.request("POST", "/api/v1/decisions", json.dumps(body, ensure_ascii=False).encode(), {"Authorization": "Bearer " + KEY, "Content-Type": "application/json"})
            r = s.c.getresponse(); d = json.loads(r.read())
        except Exception as e:
            s.c = None; return None, None, type(e).__name__
        ms = (time.perf_counter() - t) * 1000
        return (d, ms, None) if r.status == 200 else (None, ms, "%s %s" % (r.status, json.dumps(d, ensure_ascii=False)[:160]))
def body(model, case, seed):
    sc = D["screens"][case["screen"]]; items = list(sc["candidates"].items()); random.Random(seed).shuffle(items)
    state = "用户说：%s\n前台应用：%s\n%s\n屏幕上可做的动作：\n%s" % (case["heard"], sc["app"], "\n".join(sc["windows"]), "\n".join("%s %s" % i for i in items))
    return {"model": model, "state": state, "questions": {
        "next": {"type": "choice", "instructions": "用户在用语音操作电脑。选出最符合用户这句话的下一步动作。", "criteria": {**dict(items), **EXITS}},
        "risky": {"type": "noul", "instructions": "用户要的这一步是否涉及发送、拨打、提交、删除、丢弃或付款？"},
        "to_me": {"type": "noul", "instructions": "这句话是在给电脑助手下指令，而不是在和别人聊天？"}}}
def pick(ans):
    """Returns (label, probability) for a choice answer, tolerant of field names."""
    if isinstance(ans, dict):
        for k in ("probabilities", "probs", "distribution", "scores", "options"):
            if isinstance(ans.get(k), dict) and ans[k]:
                v = {a: (b if isinstance(b, (int, float)) else (b or {}).get("probability", 0)) for a, b in ans[k].items()}
                b = max(v, key=v.get); return b, float(v[b])
        for k in ("choice", "answer", "value", "label"):
            if isinstance(ans.get(k), str): return ans[k], float(ans.get("probability", ans.get("confidence", 1)) or 0)
    return (ans, 1.0) if isinstance(ans, str) else (None, 0.0)
def prob(ans):
    if isinstance(ans, (int, float)): return float(ans)
    if isinstance(ans, dict):
        for k in ("probability", "noul", "value", "score", "yes", "answer", "p"):
            if isinstance(ans.get(k), (int, float)) and not isinstance(ans.get(k), bool): return float(ans[k])
            if isinstance(ans.get(k), bool): return float(ans[k])
    return None
def answers(d):
    for k in ("answers", "decisions", "results", "questions", "output"):
        if isinstance(d.get(k), dict): return d[k]
    return d
def run(model, raw=False):
    c = Conn(); rows, errs = [], []; t0 = time.time()
    c.post(body(model, D["cases"][0], 0))  # warm-up, not counted
    for i, case in enumerate(D["cases"]):
        if time.time() - t0 > 50: errs.append("time budget: stopped after %d cases" % i); break
        d, ms, e = c.post(body(model, case, i))
        if e: errs.append(e); continue
        if raw and i == 0: print(json.dumps(d, ensure_ascii=False)[:1500])
        a = answers(d); lab, p = pick(a.get("next")); rows.append(dict(case=case, ms=ms, lab=lab, p=p, ok=lab in case["accept"], risky=prob(a.get("risky")), to_me=prob(a.get("to_me")), usage=d.get("usage")))
    return model, rows, errs
def report(res):
    print("%-38s %4s %5s %5s %5s | %5s | %s | %5s %5s | %s" % ("model","n","p50","p95","min","acc","gate .6/.7/.85/.95: act%/right%","risky","to_me","errors"))
    for m, rows, errs in res:
        if not rows: print("%-38s no result: %s" % (m, errs[:1])); continue
        ms = sorted(r["ms"] for r in rows); n = len(rows); g = []
        for t in (.6, .7, .85, .95):
            act = [r for r in rows if r["p"] >= t]; g.append("%d/%d" % (100*len(act)/n, 100*sum(r["ok"] for r in act)/len(act) if act else 0))
        f = lambda k: 100*sum(r[k] is not None and (r[k] >= .5) == bool(r["case"][k]) for r in rows)/n
        print("%-38s %4d %5d %5d %5d | %4d%% | %-32s | %4d%% %4d%% | %d %s" % (m, n, st.median(ms), ms[min(n-1, int(.95*n))], ms[0], 100*sum(r["ok"] for r in rows)/n, " ".join(g), f("risky"), f("to_me"), len(errs), errs[-1][:70] if errs else ""))
if __name__ == "__main__":
    raw = "--raw" in sys.argv; ms = [a for a in sys.argv[1:] if not a.startswith("--")]
    with ThreadPoolExecutor(6) as ex: res = list(ex.map(lambda m: run(m, raw), ms))
    report(res); pathlib.Path("/tmp/decide_rows.json").write_text(json.dumps(res, ensure_ascii=False))
