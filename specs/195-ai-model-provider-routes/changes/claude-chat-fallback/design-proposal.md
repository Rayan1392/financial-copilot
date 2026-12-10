# Design Proposal — Claude (via ArvanCloud chat/completions) as the OpenAI fallback

Status: **Approved at Gate A** by Kamran on 2026-12-10 (card «تأیید با Haiku 5.5 برای همه»: Haiku 5.5 for Luna and Sol, no Sonnet, fallback default off, credits unchanged, one 4-call validation run)
Feature: 195-ai-model-provider-routes · change `claude-chat-fallback`
Layers / Area: backend, ops · AI, Billing
Date: 2026-12-10

## 1. Why

- Prod calls `api.openai.com` directly (the F198 relay was reverted on 2026-12-09). About 45 % of calls get
  `403 unsupported_country_region_territory`; Feature 195 then makes one fallback call on ArvanCloud.
- Today that fallback uses Arvan's GPT-6-Luna / GPT-6.2-Sol. The owner saw them as slow on 2026-12-09, and the
  fallback is expensive: the 4 prod fallback calls on 2026-12-09 cost about 74k toman (~18k toman per call).
- Owner (2026-12-10 20:12 UTC): keep Arvan as the fallback, but with a cheaper Claude model.

## 2. What the bench showed (2026-12-10, `ops/ai/arvan-claude-bench.py`)

| Finding | Effect on design |
|---|---|
| Arvan Claude-* models answer **only `/v1/chat/completions`**; `/v1/responses` returns `424 failed dependency` | Needs a chat/completions transport; the F195 Responses transport cannot be reused |
| Sonnet-4.6: interp 2.8–7.6 s, help 30–60 KB 3.1–5.6 s, clean JSON, correct usage | Speed is fine |
| Sonnet-4 wraps JSON in ```` ```json ```` fences; Sonnet-4/4.5 report 0 output tokens | Fence-tolerant JSON parsing; usage sanity check |
| No request-size problem up to 60 KB | Help assistant can use it |
| Haiku-5.5 / Sonnet-5.5 not tested | One small paid validation run (owner's OK first, §6) |

## 3. Cost per question (Anthropic list prices; Arvan's toman price is not published)

Toman factor is taken from our own bill: the bench cost ≈ 118k toman for ≈ $0.51 of list-price usage,
so **≈ 230k toman per list-price dollar** (includes Arvan's markup; rough).

Token profile per question, from the bench and the 2026-12-09 prod fallbacks:
- Analysis (main chat, Sol-type): ≈ 37k input (incl. cached part) + 4.5k output
- Help assistant: ≈ 20k input + 300 output
- Small structured call (interpretation/intent): ≈ 150 input + 40 output

| Model on Arvan | $/1M in / out | Analysis | Help answer | Small call |
|---|---|---|---|---|
| GPT-6.2-Sol (today's fallback) | 2.00 / 10.00 | ≈ $0.12 ≈ 28k T | ≈ $0.043 ≈ 10k T | ≈ 0.1k T |
| Claude Sonnet 4.6 | 3.00 / 15.00 | ≈ $0.18 ≈ 41k T | ≈ $0.065 ≈ 15k T | ≈ 0.2k T |
| Claude Sonnet 5.5 | 2.00 / 10.00 | ≈ $0.12 ≈ 28k T | ≈ $0.043 ≈ 10k T | ≈ 0.1k T |
| Claude Haiku 4.5 | 1.00 / 5.00 | ≈ $0.06 ≈ 14k T | ≈ $0.022 ≈ 5k T | < 0.1k T |
| **Claude Haiku 5.5** | 0.10 / 0.50 | **≈ $0.006 ≈ 1.4k T** | **≈ $0.002 ≈ 0.5k T** | ≈ 0 |

(T = toman. Claude's tokenizer counts ~2.5× more tokens than OpenAI's for the same Persian text — the bench saw
14.9k vs 5.9k for the 30 KB help prompt — this table already uses Claude-side counts for Claude rows.)

Conclusion: Sonnet is **not** cheaper than today's fallback (4.6 is ~1.5× dearer, 5.5 is the same price).
Only Haiku is cheap; Haiku 5.5 is ~20× cheaper than Sol per analysis.

## 4. Proposed design

1. **Chat/completions gateway transport** (`OpenAIChatCompletions` gateway kind), generalizing
   `AbravranHostedAiModelTransport`: configurable endpoint, auth scheme (`apikey`/`Bearer`), provider key (no more
   hard-coded `"Abravran"`), model-name map (`gpt-6-luna` → `Claude-Haiku-5.5`, `gpt-6.2-sol` → configurable).
   Abravran keeps working as one registration of the same transport.
2. **Tools**: function tools + `tool_calls` mapped both ways; `StatefulContinuation = false` so the V2 tool loop
   replays the full history (already supported by F195). Run stays pinned to the fallback after its first answer.
3. **Structured output**: send `response_format: json_schema` when the model accepts it, else `json_object`;
   parse tolerantly (strip ```` ```json ```` fences, take the outer JSON object), then validate against the schema
   as today. A failed validation is `InvalidStructuredOutput`, no extra retry.
4. **Usage**: map `prompt_tokens`/`completion_tokens`/cached tokens; if output tokens are reported as 0 while
   text was returned, log a warning and estimate (chars/3) so billing and the admin cost view are not zero.
5. **No web search** on Claude fallback (Gate A Q2 of F195 still holds: web analyses stay on OpenAI and do not
   fall back).
6. **Help assistant**: Arvan preset chooses the chat/completions path for `Claude-*` models (same config keys).
7. **Fallback switch made explicit**: `AI_MODEL_ROUTE_FALLBACK_ENABLED` default becomes **false**; the owner turns it
   on in `.env`. The startup log line keeps showing the route and fallback state.
8. **Credits**: users pay the same credits as today (F195 Q3); `ModelPrices` rows for the Claude model are its
   real list price so the admin cost report is right.

Config the owner would set (prod `.env`):
`AI_MODEL_ROUTE_FALLBACK_ENABLED=true`, `ARVAN_AI_API_STYLE=ChatCompletions`,
`ARVAN_AI_LUNA_MODEL=Claude-Haiku-5.5`, `ARVAN_AI_SOL_MODEL=Claude-Haiku-5.5` (or Sonnet-5.5).

## 5. Questions for the owner (Gate A)

- **Q1 Model**: Haiku 5.5 for both Luna and Sol fallback *(recommended: ~1.4k toman per analysis)*; or Haiku 5.5 for
  Luna + Sonnet 5.5 for Sol (better analyses, ~28k toman each); or Sonnet 4.6 (tested, dearest).
- **Q2 Fallback default**: off unless set in `.env` *(recommended)*; or keep on when the key exists.
- **Q3 Credits**: unchanged for users *(recommended)*.
- **Q4 Validation run** before switching on (see §6) *(recommended)*.

## 6. Validation run (paid — needs the owner's explicit OK; owner 2026-12-10: «زیادی تست نکن»)

Minimal: Haiku-5.5 only, on the prod host, Arvan chat/completions, one call each, no repeats:
interp (json_schema), help 30 KB, tool call + replay (2 calls) → **4 calls**, ≈ 35k input tokens.
Estimate ≈ $0.005 → **≈ 1–2k toman**. Sonnet is not tested again (Sonnet-4.6 already measured on 2026-12-10).

## 7. Risks

- Haiku quality on long Persian financial analyses is unknown → only used on fallback; validation run checks it.
- Tool-loop behaviour differences (parallel tool calls, argument JSON) → covered by transport tests with recorded
  Arvan responses.
- Arvan price/markup unknown and can change → admin cost view + owner checks the Arvan panel after a week.

## 8. Alternatives

- Keep GPT-6.2-Sol on Arvan (no code; ~18–28k toman per fallback; slow).
- Fallback off (no code; ~45 % of answers fail on region 403 again).
- Anthropic directly (not reachable/payable from Iran prod; out of scope).
