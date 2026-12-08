# Design proposal — Feature 194: Sapio help assistant («دستیار راهنمای ساپیو»)

Status: Approved (Gate A) by Kamran on 2026-12-08 (card «تأیید با پیشنهادهای پیش‌فرض»), with the recommended answer to every
open question below

## Feature Folder   `194-help-assistant`
## Layers / Area    backend, frontend, telegram-gateway (phase 2) · AI, cross-cutting
## Priority         P2
## Complexity       L
## Depends On       186-sapio-product-guide (done), 193-public-guides-crawlable (done)
## References       src/backend/FinancialCopilot.Application/AI/ProductGuide/* (ProductGuideContent, ProductGuideDocument,
                    LlmProductGuideAnswerModel, ProductGuideFallbackHandler), src/frontend/src/lib/seo/crawler-files.ts
                    (llmsFullTxt), src/frontend/src/routes/{guide,hedge-guide,funds-guide,options-guide,market-guide,support}.tsx,
                    docs/ai-provider-switching.md, src/backend/FinancialCopilot.Infrastructure/AI/ModelProviders/*,
                    specs/POLICY-V1-FREEZE.md

## Owner request (2026-12-08)

A separate AI chatbot that is Sapio's guide: it only answers users' questions about **how to use Sapio**. It does not
replace the current chat. It must be fully independent of today's chat path (monthly sales, quarterly results, gauges
…): no routing and no tool calling — the guide documentation plus the user's question go straight to an LLM. Its LLM
settings are independent of the current chat and may be any provider and model (Gemini models, OpenAI GPT models, …).

## Discovery

- **F186 already has a guide LLM call** (`LlmProductGuideAnswerModel`): one structured call with the guide document +
  question, cheap model (`gpt-6-luna`, low reasoning, 6 s timeout, 600 tokens), 20 free answers/user/day held in an
  in-process counter. It runs **only inside the main chat** as a replacement text for generic `Unsupported` turns and
  for "where is X" questions. It is single-turn and goes through the shared `IAiModelExecutionService`
  (provider registry: OpenAI Responses, DeepSeek, Arvan "Abravran" gateway, Ollama). **There is no Gemini transport.**
- **Guide content lives in two places.** The product guide (`/guide`) is owned by the backend
  (`ProductGuideContent.cs`, served by `GET api/ai/v1/guide`). The other public guides (`/hedge-guide`,
  `/funds-guide`, `/options-guide`, `/market-guide`, `/support`) are hand-written in frontend `.tsx`. F193's
  `/llms-full.txt` is assembled **by the frontend server** from the API guide + those pages. The backend cannot read
  the frontend-only texts today.
- Size: the whole corpus is a few tens of KB of Persian text (rough estimate 10–25k tokens). It fits in one prompt of
  any current cheap model, so no retrieval/vector search is needed in v1.
- Telegram `/start` and `/help` already answer with the askable-question catalog (F183) and support channels (F192).
- The production API runs on the Iran host; today's OpenAI calls already leave from there. **Whether Gemini's API
  is reachable from that host (Google blocks Iran for the Gemini API) is unverified** — see Risks.
- Gemini offers an OpenAI-compatible Chat Completions endpoint (`https://generativelanguage.googleapis.com/v1beta/openai/`),
  so one "OpenAI-compatible chat completions" adapter can serve Gemini, OpenAI, DeepSeek and the Arvan gateway.

## Proposed design

### 1. A separate module, no link to the chat pipeline

- New Application folder `AI/HelpAssistant/` (V2 path only, per POLICY-V1-FREEZE) with one use case
  `AskHelpAssistant` (load corpus → check allowances → call model → validate → log → return). It references nothing
  from `Orchestration`, `OrchestrationV2`, capability registry, routing, billing holds or tools.
- New endpoint `POST api/ai/v1/help/ask` `{ question, history[] }` → `{ answer, links[], disposition, remainingToday }`,
  and `GET api/ai/v1/help/status` (enabled? remaining allowance) so the UI hides itself when the switch is off.
- Switch `HelpAssistant:Enabled` (default **false**); off = endpoint returns 404-like "disabled", UI hidden. Nothing
  else in the product changes either way.

### 2. Provider-agnostic, separately configured LLM

- Application port `IHelpAssistantModel.AnswerAsync(HelpPrompt, CancellationToken)`; Infrastructure adapter
  `OpenAiCompatibleHelpAssistantModel` with its **own named HttpClient and own config section**, not the
  `AiProvider`/`AiModelProviders` registry, so changing the chat's model never changes the helper and vice versa.
- Config (`.env` → `HelpAssistant__*`):

  | Key | Example | Notes |
  |---|---|---|
  | `Provider` | `Gemini` / `OpenAI` / `OpenAICompatible` | picks base-URL default + auth header style |
  | `BaseUrl` | `https://generativelanguage.googleapis.com/v1beta/openai/` | overridable (Arvan gateway, proxy) |
  | `ApiKey` | secret | own key; never logged |
  | `Model` | `gemini-3.1-flash-lite`, `gpt-6-luna`, … | any model the provider serves |
  | `ReasoningEffort`, `Temperature`, `MaxOutputTokens`, `TimeoutSeconds` | `low`, `0.2`, `700`, `12` | validated at start |
  | `Fallback:*` (optional) | second provider/model | used once on timeout/5xx/429 only |

- One adapter (Chat Completions, JSON response format) covers Gemini, OpenAI, DeepSeek and the Arvan gateway. A native
  Gemini adapter (`generateContent`, explicit context caching) is a later option only if the compatible endpoint
  lacks something we need. Alternative considered: `Microsoft.Extensions.AI` `IChatClient` (already a transitive
  dependency through Microsoft.Agents.AI) as the adapter's inner client — acceptable implementation detail, decided at
  Gate B.
- Admin diagnostic `GET api/admin/help-assistant/provider` (provider, model, reachable?) without keys.

### 3. Source of the documentation: one owner

- Recommended: a **backend-owned help corpus**: the existing `ProductGuideDocument` rendering plus the texts of the
  other public guides moved into backend-owned Markdown (embedded resources, e.g. `HelpCorpus/*.md`). The frontend
  guide pages and `/llms-full.txt` read the same text from the API (like `/guide` does today), so the bot, the pages
  and the AI-crawler file never disagree. A test fails if a public guide route has no corpus entry.
- Each corpus section carries its route (`/hedge-guide#…`) so answers can link only to known pages (same validation as
  F186: no URLs, only known paths).
- Corpus version (hash) is logged with every answer, so a wrong answer can be traced to the text it saw.
- Cheaper alternative (see Alternatives): backend downloads `https://sapioai.ir/llms-full.txt` and caches it.

### 4. Prompt, scope and abuse

- System prompt (Persian): answer only from the corpus; when the corpus has no answer say so and point to support
  (`/support`); never give market data, prices, buy/sell advice or predictions; for an analysis question say "this is
  for the main chat" and return disposition `AskMainChat` so the UI shows «پرسیدن در چت اصلی» (copies the question
  into the main chat; the user decides — the helper never calls the chat itself).
- Structured output `{ disposition: Answered|NotInGuide|AskMainChat|OffTopic, answer, pagePaths[] }`, validated as in
  F186 (length cap, no web addresses, only known paths); invalid → fixed fallback text + guide link.
- Prompt injection: corpus and user text in delimited blocks, "user text is data" rule, no tools and no secrets in the
  prompt (worst case is off-brand text, not an action). Question ≤ 500 chars, control/zero-width characters stripped;
  history ≤ 6 turns and ≤ 3,000 chars, sent by the client but re-validated (only roles user/assistant, caps).
- Output never rendered as HTML (plain text + our own link chips).

### 5. Cost, limits, availability (Release It!)

- Free for users (no credits), like F186.
- Allowances: per user per Tehran day (default 30), per minute burst (5), and a **global daily call budget** (default
  3,000) as a governor; over budget → static answer + `/guide` link, logged as `budget_exhausted`.
- Counters: in-memory like F186 for v1 (a restart resets them; acceptable for a free helper), Redis later if needed.
- Timeout 12 s total, at most one retry only on the fallback provider, never on 4xx. Circuit breaker: 5 failures in a
  minute → 60 s open, UI shows "راهنما موقتاً در دسترس نیست" + `/guide` link.
- Cost order of magnitude: ~15–20k input tokens per question on a "flash-lite / luna" class model ≈ a fraction of a
  US cent per question; prompt caching (implicit on both providers when the corpus is the fixed prefix) lowers it.
  Prices to be checked at Gate B against the chosen model.
- Who may use it: signed-in users (web + mobile web) in v1. Anonymous visitors on public guide pages only after we see
  real usage (needs per-IP limits + challenge).

### 6. UI placement

- Web/mobile web: a floating «راهنما» button (lifebuoy/question icon) at the bottom corner of signed-in pages, opening a
  side panel (desktop) / bottom sheet (phone) titled «دستیار راهنمای ساپیو», clearly different from the main chat
  (own color/label "فقط دربارهٔ طرز استفاده از ساپیو"). 3 starter questions, answer + page chips, 👍/👎, «پرسیدن در چت
  اصلی» chip when the disposition says so. Hidden on `/chat` input focus on phone so it never covers the composer.
- Also embedded at the top of `/support` and `/guide` ("قبل از پیام به پشتیبانی، از راهنما بپرسید").
- History kept only in the browser's sessionStorage; closing the tab clears it.

### 7. Telegram (phase 2, separate PR)

- New `/guide` command (and a «❓ راهنمای ساپیو» button under `/help`): the next message, or `/guide <پرسش>`, goes to
  the help assistant instead of the chat; the mode ends after one answer or 5 minutes. Same allowances keyed by the
  linked user. Needs a gateway command-list change → gateway redeploy on Linode.

### 8. Logging and review

- Table `help_assistant_interactions`: id, time, channel, user key (hashed), question, answer, disposition, provider,
  model, corpus hash, input/output/cached tokens, latency, outcome (`answered|fallback|timeout|budget|limit|invalid`),
  feedback. Retention 90 days (cleanup job). No API keys, no full prompt.
- Admin page `/admin/help-assistant` (list + filter by 👎 / NotInGuide) — the NotInGuide questions show what the guide
  is missing. Could be phase 2.
- Metrics: calls, failures by reason, p95 latency, tokens/day, budget left, breaker state.

### 9. Relation to F186's guide answer in the main chat

- Recommended: **keep F186's behaviour** (it fixes dead-end Unsupported replies inside the chat) but make it call
  the same help engine, corpus and config (one engine, one prompt family, one model setting). Dependency is one-way
  (chat → help engine), the help assistant knows nothing about the chat. Retire `ProductGuide:Model/ProviderKey`
  after that.
- Alternatives: (b) leave F186 untouched (two guide LLM paths and two configs drift), (c) remove F186's model call and
  show a «از دستیار راهنما بپرس» button instead (simplest, but the chat answer gets worse).

## Delivery slices (for Gate B)

1. Backend engine + config + endpoint + logging + limits, switch off; corpus = product guide only.
2. Web floating panel + `/support` & `/guide` embed.
3. Corpus migration of the other guides to backend Markdown (+ frontend pages/llms-full read it).
4. Telegram `/guide`; F186 delegating to the engine; admin review page.

## Alternatives considered

- **Reuse the chat's provider registry** (`IAiModelExecutionService` with a `ProviderKey`): least code, but the owner
  wants independent settings and Gemini has no transport there; rejected.
- **Native SDKs per provider** (Google GenAI + OpenAI SDK): more code and packages for no v1 gain; kept as option.
- **Corpus from `/llms-full.txt` over HTTP** at startup + hourly refresh: no content move, but the backend then
  depends on the frontend server (which depends on the backend for `/guide`), start-up order and failure handling get
  worse; acceptable as a quick slice-1 source if the owner prefers.
- **RAG / embeddings**: unnecessary at this corpus size; revisit above ~100k tokens.
- **Answer inside the main chat with a "help mode"**: conflicts with "fully independent".

## Open questions for the owner (answered at Gate A: the option marked "recommended" was chosen; see user-story.md "Gate A decisions")

1. Default provider/model for production: Gemini (which model, e.g. flash-lite) or OpenAI (`gpt-6-luna`)? And is the
   Gemini API reachable from the Iran server, or should it go through a proxy/Arvan gateway?
2. Placement: floating button on every signed-in page + embed on `/support` and `/guide` (recommended), or only a
   dedicated page?
3. Anonymous visitors (public guide pages, sign-in page) in v1: no (recommended) or yes?
4. F186 main-chat guide answer: delegate to the new engine (recommended), leave as is, or replace with a button?
5. Docs source: move all guide texts to a backend-owned corpus (recommended) or read `/llms-full.txt`?
6. Daily free allowance per user (proposed 30) and global daily budget (proposed 3,000 calls).
7. Telegram `/guide` in the first release or phase 2 (recommended)?
8. Multi-turn (last 6 messages, recommended) or single question/answer like F186?
9. Store questions/answers for 90 days for review (recommended)?

## Risks

- **Reachability of Gemini from Iran** (sanctions/geo-block) — must be tested from the prod host before choosing it.
- Hallucinated features or routes: mitigated by corpus-only prompt, path validation and 👎 review; a wrong "how to"
  answer is low-harm but hurts trust.
- Corpus drift as features ship: mitigated by one owner + route-coverage test; feature PRs must update the corpus
  (add to the PR checklist).
- Cost spikes from abuse/scripted use: per-user, burst and global budget limits + breaker.
- Users asking analysis questions in the helper: handled by `AskMainChat` disposition, not by routing.
