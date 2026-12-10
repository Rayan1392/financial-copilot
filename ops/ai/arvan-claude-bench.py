#!/usr/bin/env python3
"""Read-only latency/quality comparison: Claude (and GPT) models on ArvanCloud vs OpenAI via the ai-relay.

Run on the Iran prod server:   python3 arvan-claude-bench.py
Keys come from the environment or /opt/sapio/financial-copilot/.env and are never printed.
Optional env: ARVAN_MODELS="Model-A,Model-B" (default: Claude models listed by /v1/models + GPT-6-Luna),
              REPEATS=2, SKIP_OPENAI=1.
About 40 model calls in total (a few with ~20k input tokens). Output: a table on screen + /tmp/arvan-claude-bench-<time>.json.
"""
import json, os, re, sys, time, urllib.request, urllib.error

ENV_FILE = "/opt/sapio/financial-copilot/.env"
CORPUS = "/opt/sapio/financial-copilot/src/backend/FinancialCopilot.Application/AI/HelpAssistant/Corpus/frontend-guides.generated.md"
REPEATS = int(os.environ.get("REPEATS", "2"))
TIMEOUT = 120


def env_value(*names):
    """Like docker compose: the process environment wins, else the LAST line of .env that sets the name."""
    for n in names:
        if os.environ.get(n):
            return os.environ[n].strip(), n + " (shell)"
    found = {}
    try:
        for line in open(ENV_FILE, encoding="utf-8"):
            k, _, v = line.strip().partition("=")
            v = v.strip().strip('"').strip("'")
            if k in names and not k.startswith("#"):
                found[k] = v  # later lines override earlier ones
    except OSError:
        pass
    for n in names:
        if found.get(n):
            return found[n], n + " (.env)"
    return None, None


ARVAN_KEY, ARVAN_KEY_FROM = env_value("ARVAN_AI_API_KEY", "ARVAN_API_KEY", "ABRAVRAN_API_KEY")
ARVAN_BASE = ((env_value("ARVAN_AI_BASE_URL")[0]) or "https://api.arvancloudai.ir/v1/").rstrip("/") + "/"
OPENAI_KEY, _ = env_value("OPENAI_API_KEY")
OPENAI_BASE = ((env_value("AiModelProviders__Providers__0__Endpoint")[0]) or "https://ai-relay.sapioai.ir/v1/").rstrip("/") + "/"
if not ARVAN_KEY:
    sys.exit("No Arvan key: set ARVAN_AI_API_KEY in the environment or .env (never paste it in chat).")
if ARVAN_KEY.lower().startswith(("apikey ", "bearer ")):
    ARVAN_KEY = ARVAN_KEY.split(" ", 1)[1].strip()  # the header scheme is added here; a key saved with it would be sent twice
print(f"Arvan key from {ARVAN_KEY_FROM}, {len(ARVAN_KEY)} chars; Arvan base {ARVAN_BASE}; OpenAI base {OPENAI_BASE}")


def post(base, auth, path, body):
    data = json.dumps(body, ensure_ascii=False).encode("utf-8")
    req = urllib.request.Request(base + path, data=data, method="POST",
                                 headers={"Authorization": auth, "Content-Type": "application/json"})
    t0 = time.monotonic()
    try:
        with urllib.request.urlopen(req, timeout=TIMEOUT) as r:
            raw = r.read(); code = r.status
    except urllib.error.HTTPError as e:
        raw = e.read(); code = e.code
    except Exception as e:  # timeout, reset, DNS
        return {"http": 0, "sec": round(time.monotonic() - t0, 2), "error": type(e).__name__ + ": " + str(e)[:150], "req_kb": round(len(data) / 1024, 1)}
    sec = round(time.monotonic() - t0, 2)
    try:
        js = json.loads(raw)
    except Exception:
        return {"http": code, "sec": sec, "error": raw[:200].decode("utf-8", "replace"), "req_kb": round(len(data) / 1024, 1)}
    out = {"http": code, "sec": sec, "req_kb": round(len(data) / 1024, 1), "json": js}
    if code >= 400:
        out["error"] = json.dumps(js.get("error", js), ensure_ascii=False)[:300]
    return out


def responses_text(js):
    texts, calls = [], []
    for it in js.get("output") or []:
        if it.get("type") == "message":
            texts += [c.get("text") or "" for c in it.get("content") or []]
        elif it.get("type") == "function_call":
            calls.append(it)
    return " ".join(texts).strip(), calls


def chat_text(js):
    ch = (js.get("choices") or [{}])[0].get("message") or {}
    return (ch.get("content") or "").strip(), ch.get("tool_calls") or []


def usage(js):
    u = js.get("usage") or {}
    return u.get("input_tokens", u.get("prompt_tokens")), u.get("output_tokens", u.get("completion_tokens"))


# ---- prompts (Sapio-like) ----
try:
    corpus = open(CORPUS, encoding="utf-8").read()
except OSError:
    corpus = ("ساپیو دستیار هوش مصنوعی بازار سرمایه است. برای دیدن قیمت، نسبت P/E، گزارش ماهانه و پرتفوی صندوق‌ها "
              "نام نماد را بنویسید. اعتبار هر پرسش از کیف پول کم می‌شود و در تلگرام هم می‌توانید بپرسید. ") * 400
HELP_SYS = "تو دستیار راهنمای ساپیو هستی. فقط از متن راهنمای زیر جواب بده، کوتاه و فارسی. اگر جواب در راهنما نیست بگو.\n\n"
HELP_Q = "چطور حساب تلگرامم را به ساپیو وصل کنم و هر پرسش چقدر اعتبار مصرف می‌کند؟"


def help_input(kb):
    text = corpus.encode("utf-8")[: kb * 1024].decode("utf-8", "ignore")
    return HELP_SYS + text

INTERP_SYS = ("You classify Persian stock-market questions for Sapio. Return JSON only: "
              "{\"intent\": one of [price, pe_ratio, monthly_sales, fund_portfolio, option_hedge, unsupported], "
              "\"symbols\": [Persian ticker strings], \"period\": string or null}.")
INTERP_QS = ["پی به ای فولاد و فملی رو مقایسه کن", "فروش ماهانه شپنا در آبان چقدر بود؟",
             "برای ۲۰۰ میلیون وبملت چطور پوشش ریسک بگیرم؟"]
SCHEMA = {"type": "object", "additionalProperties": False, "required": ["intent", "symbols", "period"],
          "properties": {"intent": {"type": "string"}, "symbols": {"type": "array", "items": {"type": "string"}},
                         "period": {"type": ["string", "null"]}}}
TOOL = {"type": "function", "name": "get_price", "description": "Last price of a Tehran exchange symbol.",
        "parameters": {"type": "object", "properties": {"symbol": {"type": "string"}}, "required": ["symbol"], "additionalProperties": False}}
TOOL_SYS = "Always call get_price before answering a price question. Answer in Persian."
TOOL_Q = "قیمت فملی الان چنده؟"


def run_model(provider, base, auth, model, api):
    rows = []

    def rec(test, r, text="", extra=""):
        inp, outp = usage(r.get("json") or {})
        rows.append({"provider": provider, "model": model, "api": api, "test": test, "http": r["http"], "sec": r["sec"],
                     "req_kb": r.get("req_kb"), "in_tok": inp, "out_tok": outp,
                     "answer": (text or r.get("error") or "")[:220].replace("\n", " "), "note": extra})

    for rep in range(REPEATS):
        # 1) interpretation with strict json_schema
        q = INTERP_QS[rep % len(INTERP_QS)]
        if api == "responses":
            r = post(base, auth, "responses", {"model": model, "input": [{"role": "system", "content": INTERP_SYS}, {"role": "user", "content": q}],
                     "text": {"format": {"type": "json_schema", "name": "interp", "strict": True, "schema": SCHEMA}}, "max_output_tokens": 300})
            t, _ = responses_text(r.get("json") or {})
        else:
            r = post(base, auth, "chat/completions", {"model": model, "messages": [{"role": "system", "content": INTERP_SYS}, {"role": "user", "content": q}],
                     "response_format": {"type": "json_schema", "json_schema": {"name": "interp", "strict": True, "schema": SCHEMA}}, "max_tokens": 300})
            t, _ = chat_text(r.get("json") or {})
        valid = ""
        try:
            json.loads(re.sub(r"^```(json)?|```$", "", t.strip()).strip()); valid = "json-ok"
        except Exception:
            valid = "json-BAD" if r["http"] == 200 else ""
        rec("interp-schema", r, t, valid)

        # 2) help answer with 2 KB, 30 KB and 60 KB of guide text (request-size check)
        for kb in ((2, 30, 60) if rep == 0 else (30,)):
            if api == "responses":
                r = post(base, auth, "responses", {"model": model, "input": [{"role": "system", "content": help_input(kb)}, {"role": "user", "content": HELP_Q}], "max_output_tokens": 700})
                t, _ = responses_text(r.get("json") or {})
            else:
                r = post(base, auth, "chat/completions", {"model": model, "messages": [{"role": "system", "content": help_input(kb)}, {"role": "user", "content": HELP_Q}], "max_tokens": 700})
                t, _ = chat_text(r.get("json") or {})
            rec(f"help-{kb}KB", r, t)

        # 3) tool call + continuation (previous_response_id, then full replay)
        if api == "responses":
            base_in = [{"role": "system", "content": TOOL_SYS}, {"role": "user", "content": TOOL_Q}]
            r = post(base, auth, "responses", {"model": model, "input": base_in, "tools": [TOOL], "max_output_tokens": 300})
            t, calls = responses_text(r.get("json") or {})
            rec("tool-call", r, t or (calls and f"call {calls[0].get('name')} {calls[0].get('arguments')}") or "", "called" if calls else "NO-CALL")
            if calls:
                c = calls[0]; out = {"type": "function_call_output", "call_id": c.get("call_id"), "output": "{\"symbol\":\"فملی\",\"last\":12345}"}
                r2 = post(base, auth, "responses", {"model": model, "previous_response_id": (r["json"] or {}).get("id"), "input": [out], "tools": [TOOL], "max_output_tokens": 300})
                t2, _ = responses_text(r2.get("json") or {}); rec("tool-continue(prev_id)", r2, t2, "12345" in t2.replace("۱۲۳۴۵", "12345") and "uses-result" or "")
                fc = {"type": "function_call", "call_id": c.get("call_id"), "name": c.get("name"), "arguments": c.get("arguments") or "{}"}
                r3 = post(base, auth, "responses", {"model": model, "input": base_in + [fc, out], "tools": [TOOL], "max_output_tokens": 300})
                t3, _ = responses_text(r3.get("json") or {}); rec("tool-continue(replay)", r3, t3, "12345" in t3.replace("۱۲۳۴۵", "12345") and "uses-result" or "")
    return rows


def arvan_models():
    req = urllib.request.Request(ARVAN_BASE + "models", headers={"Authorization": "apikey " + ARVAN_KEY})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            ids = [m.get("id") for m in json.loads(r.read()).get("data", [])]
    except urllib.error.HTTPError as e:
        print("models list failed:", e, e.read()[:300].decode("utf-8", "replace")); ids = []
    except Exception as e:
        print("models list failed:", e); ids = []
    print("Arvan models:", ", ".join(i for i in ids if i))
    return ids


def main():
    ids = arvan_models()
    if os.environ.get("ARVAN_MODELS"):
        chosen = [m.strip() for m in os.environ["ARVAN_MODELS"].split(",") if m.strip()]
    else:
        claude = [i for i in ids if i and "claude" in i.lower()]
        rank = lambda i: (0 if "sonnet" in i.lower() else 1 if "haiku" in i.lower() else 2 if "opus" in i.lower() else 3, i)
        chosen = sorted(claude, key=rank)[:3] + [i for i in ids if i and i.lower() == "gpt-6-luna"][:1]
    print("Testing on Arvan:", chosen)
    rows = []
    for m in chosen:
        print(f"... Arvan {m} via responses", flush=True)
        got = run_model("Arvan", ARVAN_BASE, "apikey " + ARVAN_KEY, m, "responses")
        rows += got
        if not any(x["http"] == 200 for x in got):  # model not served on /responses: try chat/completions
            print(f"... Arvan {m} via chat/completions", flush=True)
            rows += run_model("Arvan", ARVAN_BASE, "apikey " + ARVAN_KEY, m, "chat")
    if OPENAI_KEY and not os.environ.get("SKIP_OPENAI"):
        print(f"... OpenAI gpt-6-luna via {OPENAI_BASE} (responses)", flush=True)
        rows += run_model("OpenAI(relay)", OPENAI_BASE, "Bearer " + OPENAI_KEY, "gpt-6-luna", "responses")

    path = time.strftime("/tmp/arvan-claude-bench-%Y%m%dT%H%M%S.json")
    json.dump(rows, open(path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("\nprovider | model | api | test | http | sec | req_kb | in/out tok | note | answer")
    for x in rows:
        print(f"{x['provider']} | {x['model']} | {x['api']} | {x['test']} | {x['http']} | {x['sec']} | {x['req_kb']} | "
              f"{x['in_tok']}/{x['out_tok']} | {x['note']} | {x['answer'][:120]}")
    print("\nSaved:", path, "(paste the table above, or this file's content)")


main()
