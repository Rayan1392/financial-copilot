#!/usr/bin/env python3
"""F195 claude-chat-fallback validation: exactly 4 calls to Claude-Haiku-5.5 on ArvanCloud /v1/chat/completions.

Run on the Iran prod server:   python3 arvan-haiku-check.py
Calls: 1 structured interp (json_schema), 1 help answer with ~30 KB guide, 1 tool call, 1 tool-result replay.
About 35k input tokens in total (owner-approved estimate: ~1-2k toman). Keys are read from .env and never printed.
Optional env: ARVAN_HAIKU_MODEL (default Claude-Haiku-5.5).
"""
import json, os, re, sys, time, urllib.request, urllib.error

ENV_FILE = "/opt/sapio/financial-copilot/.env"
CORPUS = "/opt/sapio/financial-copilot/src/backend/FinancialCopilot.Application/AI/HelpAssistant/Corpus/frontend-guides.generated.md"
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
if not ARVAN_KEY:
    sys.exit("No Arvan key: set ARVAN_AI_API_KEY in the environment or .env (never paste it in chat).")
if ARVAN_KEY.lower().startswith(("apikey ", "bearer ")):
    ARVAN_KEY = ARVAN_KEY.split(" ", 1)[1].strip()  # the header scheme is added here; a key saved with it would be sent twice
print(f"Arvan key from {ARVAN_KEY_FROM}, {len(ARVAN_KEY)} chars; Arvan base {ARVAN_BASE}")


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



MODEL = os.environ.get("ARVAN_HAIKU_MODEL", "Claude-Haiku-5.5")
AUTH = "apikey " + ARVAN_KEY
FENCE = re.compile(r"^\s*```(?:json)?\s*|\s*```\s*$")


def row(name, r, note=""):
    i, o = usage(r.get("json") or {})
    print(f"{name:<12} http={r['http']:<4} {r['sec']:>6}s  in={i} out={o}  {note}  {r.get('error', '')}")


def main():
    print(f"model {MODEL}; 4 calls")
    # 1. structured interpretation
    r = post(ARVAN_BASE, AUTH, "chat/completions", {
        "model": MODEL, "max_tokens": 300,
        "messages": [{"role": "system", "content": INTERP_SYS}, {"role": "user", "content": INTERP_QS[0]}],
        "response_format": {"type": "json_schema", "json_schema": {"name": "interp", "strict": True, "schema": SCHEMA}}})
    text, _ = chat_text(r.get("json") or {})
    fenced = text.lstrip().startswith("```")
    try:
        js = json.loads(FENCE.sub("", text)); note = f"json ok intent={js.get('intent')} symbols={js.get('symbols')} fenced={fenced}"
    except Exception:
        note = f"json INVALID: {text[:120]!r}"
    row("interp", r, note)
    # 2. help answer with ~30 KB guide
    r = post(ARVAN_BASE, AUTH, "chat/completions", {
        "model": MODEL, "max_tokens": 600,
        "messages": [{"role": "system", "content": help_input(30)}, {"role": "user", "content": HELP_Q}]})
    text, _ = chat_text(r.get("json") or {})
    row("help-30KB", r, "answer: " + text[:160].replace("\n", " "))
    # 3. tool call
    tool = {"type": "function", "function": {k: TOOL[k] for k in ("name", "description", "parameters")}}
    msgs = [{"role": "system", "content": TOOL_SYS}, {"role": "user", "content": TOOL_Q}]
    r = post(ARVAN_BASE, AUTH, "chat/completions", {"model": MODEL, "max_tokens": 300, "messages": msgs,
                                                    "tools": [tool], "tool_choice": "auto"})
    text, calls = chat_text(r.get("json") or {})
    row("tool-call", r, f"tool_calls={[(c.get('function') or {}).get('arguments') for c in calls]}")
    if not calls:
        print("replay      skipped (no tool call)"); return
    # 4. replay full history with the tool result (StatefulContinuation=false)
    msg = (r["json"]["choices"][0]["message"])
    msgs += [{"role": "assistant", "content": msg.get("content"), "tool_calls": calls},
             {"role": "tool", "tool_call_id": calls[0].get("id"), "content": json.dumps({"symbol": "فملی", "last": 7350, "currency": "IRR"})}]
    r = post(ARVAN_BASE, AUTH, "chat/completions", {"model": MODEL, "max_tokens": 300, "messages": msgs, "tools": [tool]})
    text, _ = chat_text(r.get("json") or {})
    row("replay", r, "answer: " + text[:160].replace("\n", " "))


if __name__ == "__main__":
    main()
