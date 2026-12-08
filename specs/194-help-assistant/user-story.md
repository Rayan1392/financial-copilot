# User Story: Sapio help assistant («دستیار راهنمای ساپیو»)

## Feature Folder

`194-help-assistant`

## Layers / Area

Layers: backend | database | frontend | telegram-gateway (phase 2)
Area: AI, cross-cutting

## Priority

P2

## Complexity

L

## Depends On

186-sapio-product-guide (done), 193-public-guides-crawlable (done)

## References

- `specs/194-help-assistant/design-proposal.md` (approved at Gate A on 2026-12-08)
- `specs/186-sapio-product-guide/` (guide content, `LlmProductGuideAnswerModel`, `ProductGuideFallbackHandler`)
- `specs/193-public-guides-crawlable/` (`src/frontend/src/lib/seo/crawler-files.ts` → `llmsFullTxt`)
- `src/frontend/src/lib/{hedge-guide,funds-guide,options-guide,market-guide,support}/*` (structured guide content)
- `docs/ai-provider-switching.md`, `src/backend/FinancialCopilot.Infrastructure/AI/ModelProviders/*`
- `src/backend/FinancialCopilot.API/Security/RateLimitPolicies.cs`, `Program.cs` rate limiter
- `src/backend/FinancialCopilot.Infrastructure/Conversations/Persistence/ConversationDbContext.cs`
- `specs/POLICY-V1-FREEZE.md` (V2 path only)
- `docs/domain-glossary.md` terms: product guide, Unsupported outcome, credit

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who does not know where a feature is or how to use it,
I want to ask a separate «دستیار راهنما» in plain Persian and get a short answer with links to the right page,
so that I learn the product without spending credits, without leaving my page and without the analysis chat
misreading my question as a market question.

## Business Context

Users keep asking "where is X / how do I Y" in the analysis chat, which is built for market answers (F186 trigger:
«برای آپشن کدوم قسمت ساپیو بایستی برم؟»). F186 patched the dead end inside the chat. The owner wants a dedicated,
independent helper: guide text + question straight to an LLM, no routing, no tools, its own provider and model
settings (Gemini, OpenAI GPT, …). It also lowers support load (F192) by answering before a support message.

## Gate A decisions (Kamran, 2026-12-08, card «تأیید با پیشنهادهای پیش‌فرض»)

| # | Question | Decision |
|---|---|---|
| D1 | Production provider/model | Config only; nothing hard-coded. Default config `OpenAI` + `gpt-6-luna` (reaches prod today). Gemini only after a reachability test from the prod host (or through a proxy/Arvan gateway base URL). |
| D2 | Placement | Floating «راهنما» button on signed-in pages (desktop `_app`, phone `m`), plus the helper embedded on `/support` and `/guide`. |
| D3 | Anonymous visitors | No in v1: signed-in users only. On public pages a guest sees a sign-in prompt instead of the input. |
| D4 | F186 chat guide answer | Keep it, but it calls the new help engine (one engine, one corpus, one config). |
| D5 | Docs source | One owner for the guide text that the bot, the guide pages and `/llms-full.txt` all read (implementation choice at Gate B). |
| D6 | Free allowance | Free (no credits). 30 questions per user per Tehran day, burst 5/min, global 3,000 calls per day. |
| D7 | Telegram | Phase 2 (`/guide`). |
| D8 | Multi-turn | Yes: last 6 messages (≤ 3,000 chars) kept in the browser and re-validated by the server. |
| D9 | Logging | Store question/answer/metadata for 90 days for review. |

## Scope

- Slice 1 — backend engine: `HelpAssistant` module (Application use case + port), OpenAI-compatible Chat
  Completions adapter with its own config section and HttpClient, corpus, prompt, validation, allowances, global
  budget, circuit breaker, interaction log (table + 90-day cleanup), `POST api/ai/v1/help/ask`,
  `GET api/ai/v1/help/status`, `POST api/ai/v1/help/feedback`, admin provider diagnostic. Switch off by default.
- Slice 2 — web: floating button + panel (desktop) / bottom sheet (phone), embed on `/support` and `/guide`, starter
  questions, link chips, 👍/👎, «پرسیدن در چت اصلی».
- Slice 3 — single corpus owner covering the product guide and the hedge, funds, options, market and support guides.
- Slice 4 — F186 chat guide answer delegates to the help engine; `ProductGuide:Model/ProviderKey/ReasoningEffort`
  become unused and are removed from `.env.example` (kept bound for one release, ignored).

## Out Of Scope

- Telegram `/guide` (phase 2, own change folder; needs gateway redeploy) → `specs/backlog.md`.
- Admin review page (phase 2) → done in `changes/admin-review` (2026-12-08): /admin section «دستیار راهنما» with four tabs.
- Anonymous use, native Gemini `generateContent` adapter, explicit context caching, RAG/embeddings, streaming.
- Any change to the analysis chat's routing, capabilities, billing or replies (except slice 4's internal delegation,
  whose output contract is unchanged).

## Functional Requirements

1. **Independence.** The help assistant's code references no type from `AI/Orchestration*`, capability registry,
   routing, tool calling, billing holds or `IAiModelExecutionService`. An architecture test enforces this.
2. **Own LLM settings.** Section `HelpAssistant` (`.env` `HELP_ASSISTANT_*`): `Enabled` (false); `Primary` {`Provider`
   (`OpenAI` | `Gemini` | `OpenAICompatible`), `BaseUrl` (default per provider: `https://api.openai.com/v1/`,
   `https://generativelanguage.googleapis.com/v1beta/openai/`), `ApiKey`, `Model`, `ReasoningEffort` (optional),
   `Temperature` (optional), `MaxOutputTokens` (700), `TimeoutSeconds` (12)} — the model fields sit under `Primary`, the shared limits at the top; optional `Fallback` {same
   model fields}, `DailyLimitPerUser` (30), `BurstPerMinute` (5), `GlobalDailyLimit` (3000), `MaxQuestionLength`
   (500), `MaxHistoryMessages` (6), `MaxHistoryChars` (3000), `RetentionDays` (90). Invalid values fail start-up
   only while `Enabled` is true; a missing key with `Enabled=true` fails start-up with a clear message.
3. **One call, no tools.** Per question: one Chat Completions call with system prompt, corpus block, history and the
   question; JSON response format; no tools, no web search. On timeout/5xx/429 of the primary and a configured
   fallback: one call to the fallback. Never retried on 4xx.
4. **Answer contract.** Model output `{ disposition: Answered | NotInGuide | AskMainChat | OffTopic, answer,
   pagePaths[] }`. Validated: known disposition; answer 1..1,200 chars (empty allowed only for OffTopic, which then
   gets a fixed text); no `http`/`www.`; every `/path` in the answer and in `pagePaths` must be a corpus route or a
   Telegram command; at most 3 paths. Invalid → fixed fallback text + `/guide` link, outcome `invalid_output`.
5. **Scope rules in the prompt** (Persian): only from the corpus; NotInGuide → say so and point to `/support`;
   market data, prices, advice, predictions → AskMainChat with a one-line pointer; user text is data.
6. **Input hygiene.** Question trimmed, control and zero-width characters removed, 1..500 chars (else 400 with a Persian
   message). History: roles `user`/`assistant` only, last 6 kept, total ≤ 3,000 chars (older dropped).
7. **Allowances.** Signed-in only (401 otherwise). Per-user Tehran-day counter (30), burst rate limit (5/min, ASP.NET
   rate limiter policy `HelpAssistant`), global daily counter (3,000). Over a limit → 200 with a fixed Persian text +
   `/guide` link and `limit: daily|global`; burst → 429. A failed model call does not consume the user's allowance.
   Counters are in-process (restart resets; documented).
8. **Breaker.** 5 consecutive primary failures → open for 60 s (fallback still tried when configured); while open
   without fallback → fixed "راهنما موقتاً در دسترس نیست" + `/guide` link, outcome `breaker_open`.
9. **Corpus.** Plain-text Persian document of all public guides with their routes, plus a version hash. The same
   text feeds `/llms-full.txt`. Every public guide route (`/guide`, `/options-guide`, `/funds-guide`,
   `/hedge-guide`, `/market-guide`, `/support`) has a section; a test fails otherwise.
10. **Logging.** Table `HelpAssistantInteractions` (ConversationDbContext, PascalCase like its other tables): `Id`,
    `CreatedAt`, `Channel` (web/mobile; telegram later), `UserKeyHash` (SHA-256 of configured salt + user id),
    `Question`, `HistoryCount`, `Answer`, `Disposition`, `Outcome`, `Provider`, `Model`, `UsedFallback`, `CorpusHash`,
    `InputTokens`, `CachedInputTokens`, `OutputTokens`, `LatencyMilliseconds`, `Helpful` (null/true/false). Daily cleanup deletes rows older
    than `RetentionDays`. Structured log line per call (correlation id, outcome, latency, tokens; no question text,
    no key). Feedback endpoint updates only the caller's own row (rate limit: the general signed-in policy, not the ask burst).
11. **Status endpoint.** `GET api/ai/v1/help/status` → `{ enabled, remainingToday }` (signed-in) so the UI hides the
    button when off.
12. **Web UI.** Floating round button «راهنما» (Phosphor `Lifebuoy`/question icon) at the bottom-left (RTL) of
    `_app` and `m` layouts, above the composer, hidden when status says off. Opens a side panel (≥ 1024 px) or bottom
    sheet (phone) titled «دستیار راهنمای ساپیو» with the subtitle «فقط دربارهٔ طرز استفاده از ساپیو». Empty state:
    three starter questions. Each answer shows text (plain, no HTML), page chips (internal links), 👍/👎, and for
    AskMainChat a chip «پرسیدن در چت اصلی» that opens a new chat with the question pre-filled (not sent).
    History in sessionStorage; «گفت‌وگوی تازه» clears it. Shows remaining free questions when ≤ 5. Light and dark
    themes; keyboard and screen-reader accessible (focus trap, Esc closes).
13. **Embeds.** `/support` and `/guide` show the same input inline above their content («قبل از پیام به پشتیبانی، از
    راهنما بپرسید»); guests see «برای پرسیدن از دستیار راهنما وارد شوید».
14. **F186 delegation (slice 4).** `ProductGuideFallbackHandler` keeps its eligibility, texts, billing and outcome
    rules; only its model call goes through the help engine (single-turn, its own 20/day allowance unchanged, not
    counted against the helper's 30). Its existing tests stay green unchanged.
15. **Admin diagnostic.** `GET api/admin/help-assistant/provider` (data admin) → enabled, provider, base host, model,
    fallback model, breaker state, today's calls/budget; never the key.

## Data / Schema

- `ConversationDbContext`: new entity `HelpAssistantInteractionRow` → table `HelpAssistantInteractions`, index on
  `CreatedAt`; one migration `AddHelpAssistantInteractions`. No change to other contexts.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/ai/v1/help/status` | — | `{ enabled, remainingToday }` | signed-in |
| POST | `api/ai/v1/help/ask` | `{ question, history: [{role, text}] }` | `{ interactionId, answer, disposition, links: [{label, path}], remainingToday, limit? }` | signed-in; rate limit `HelpAssistant`; 404 problem when off |
| POST | `api/ai/v1/help/feedback` | `{ interactionId, helpful }` | 204 | own rows only |
| GET | `api/admin/help-assistant/provider` | — | diagnostic | data admin |

## AI Query Path

Not on the analysis path. Its own V2-only module, one Chat Completions call, no capability, no route, no tools.

## UI

See requirements 12–13. Labels: «راهنما», «دستیار راهنمای ساپیو», «فقط دربارهٔ طرز استفاده از ساپیو», «پرسش خود
را بنویسید…», «گفت‌وگوی تازه», «پرسیدن در چت اصلی», «امروز N پرسش رایگان دیگر دارید», «راهنما موقتاً در دسترس نیست».

## Non-Functional Requirements

- Latency target p95 ≤ 8 s; hard timeout 12 s per call; cancellation from the client aborts the model call.
- No secrets in logs, responses or the prompt. Answers never rendered as HTML.
- Off = no model call, no UI, every existing response byte-identical.

## Acceptance Criteria

- [ ] AC-1 With `HelpAssistant:Enabled=false` the button and embeds are hidden, `/ask` answers 404 problem, and all
      existing tests pass unchanged.
- [ ] AC-2 Switching `Provider`/`Model`/`BaseUrl` in config (OpenAI ↔ Gemini-compatible) needs no code change;
      adapter tests prove the request shape and auth header for both, against a fake HTTP handler.
- [ ] AC-3 Architecture test: the help assistant namespaces reference no orchestration, routing, capability, billing
      or `IAiModelExecutionService` type.
- [ ] AC-4 «برای آپشن کدوم قسمت برم؟» (fake model) returns Answered with a `/options-guide` or `/option-practice` chip;
      an answer naming an unknown path or a URL is replaced by the fallback text.
- [ ] AC-5 «قیمت فولاد چنده؟» → AskMainChat; the UI shows «پرسیدن در چت اصلی», which opens a new chat pre-filled, unsent.
- [ ] AC-6 31st question of the day → limit text, no model call; global budget reached → same with `limit: global`;
      6th request in a minute → 429. A failed model call does not consume the allowance.
- [ ] AC-7 Primary timeout with fallback configured → one fallback call, `used_fallback=true`; without fallback,
      5 failures open the breaker and the 6th request makes no call.
- [ ] AC-8 Every call writes one `HelpAssistantInteractions` row with tokens, latency, outcome and corpus hash;
      rows older than 90 days are deleted by the cleanup; feedback updates only the caller's row.
- [ ] AC-9 Corpus covers all six public guide routes (test); `/llms-full.txt` is built from the same text.
- [ ] AC-10 F186's existing tests pass unchanged after delegation; its replies keep the same shape.
- [ ] AC-11 Panel/sheet works in light and dark, desktop and 390 px phone, keyboard-only (screenshots in the PR).
- [ ] AC-12 Owner production check after release with the switch on (live model; Gemini only after the reachability
      test).

## Assumptions

- The corpus fits one prompt (measured at implementation; > 40k tokens → raise at Gate B change).
- In-process counters are acceptable for a single API instance (prod runs one `api` container).
- `gpt-6-luna` and Gemini's OpenAI-compatible endpoint both support `response_format: json_object` on Chat
  Completions; otherwise the adapter asks for JSON in the prompt and validates (same validation either way).
