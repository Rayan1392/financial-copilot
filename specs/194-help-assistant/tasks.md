# Tasks: Sapio help assistant («دستیار راهنمای ساپیو»)

Status: Gate A: Approved by Kamran on 2026-12-08. Gate B: Approved by Kamran on 2026-12-08 (card «تأیید با متن تولیدی»: generated frontend-guides corpus + staleness test)

## Feature Folder

`194-help-assistant`

## Corpus owner (D5) — implementation choice proposed for Gate B

Discovery after Gate A: the hedge, funds, options, market and support guides are already **structured TypeScript
content modules** (`src/frontend/src/lib/*-guide/content.ts`, `lib/support`) that both the pages and `llmsFullTxt`
read; only the product guide is backend-owned (`ProductGuideContent.cs`). Moving five page modules to the backend
would mean rewriting five working pages to fetch their text from the API.

Proposed (cheaper, still one owner per text): keep each text where it is owned today and **derive** the bot's
corpus. A frontend script renders the five frontend guides with the same functions as `llmsFullTxt` into a checked-in
`src/backend/FinancialCopilot.Application/AI/HelpAssistant/Corpus/frontend-guides.generated.md` (embedded
resource); the backend corpus = `ProductGuideDocument.RenderForModel` + that file. A Vitest test fails when the
checked-in file differs from a fresh render (CI catches a guide edit that forgot `npm run help-corpus`).
Alternative (Gate A text): move all guide content to backend Markdown and make the five pages read it from the API
(+1 slice, ~2× frontend work, page regressions to re-check).

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (186, 193 released).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (Gate A decisions D1–D9 in `user-story.md`).

## Implementation Tasks

### 1. Backend engine (slice 1, PR 1, switch off)

- [x] 1.1 `Application/AI/HelpAssistant/`: `HelpAssistantOptions` (+ validation only when enabled), `HelpQuestion`
      / `HelpHistory` value objects (hygiene, caps), `HelpAnswer` (disposition, text, paths), `HelpAssistantOutcome`.
- [x] 1.2 Port `IHelpAssistantModel` (prompt in, raw JSON + usage out) and `IHelpCorpus` (text, routes, hash).
- [x] 1.3 Prompt builder (Persian system prompt, delimited corpus, history, question) and output validator
      (FR-4). Deviation: the path/URL rules are a copy of F186's for now (F186 is untouched in slice 1); slice 4
      folds both into one when F186 moves onto this engine.
- [x] 1.4 Use case `AskHelpAssistant`: status, allowances (user/day, global/day; failed calls refunded), breaker,
      primary→fallback, validation, fallback texts, log write.
- [x] 1.5 Infrastructure `OpenAiCompatibleHelpAssistantModel`: named HttpClient per provider (primary/fallback),
      Chat Completions + `response_format: json_object`, Bearer auth, timeout, usage (incl. cached tokens) parsing,
      error mapping (timeout/429/5xx retryable to fallback; 4xx not).
- [x] 1.6 Corpus v1: product guide only (`ProductGuideDocument`) with routes + hash (slice 3 adds the rest).
- [x] 1.7 `HelpAssistantInteractionRow` in `ConversationDbContext` + migration `AddHelpAssistantInteractions`;
      repository (add, set feedback for own row); cleanup `HelpAssistantRetentionService` (API hosted service, every
      6 h, `RetentionDays`).
- [x] 1.8 API: `HelpAssistantController` (`status`, `ask`, `feedback`), rate-limit policy `HelpAssistant`
      (`BurstPerMinute` per user), admin diagnostic endpoint; DI wiring; `.env.example` + `docker-compose.yml`
      `HELP_ASSISTANT_*` mappings.
- [x] 1.9 Docs: `docs/ai-provider-switching.md` section "Help assistant (independent provider)"; `specs/README.md`
      entry; `specs/backlog.md` (Telegram `/guide`, admin review page).

### 2. Web UI (slice 2, PR 2)

- [x] 2.1 API client + query hooks (`lib/help-assistant/`), sessionStorage history (≤ 6), status query.
- [x] 2.2 `components/app/help-assistant/` panel (desktop) and sheet (phone): starter questions, messages (plain text),
      link chips, 👍/👎, «پرسیدن در چت اصلی» (new chat, pre-filled, unsent), remaining counter, errors, «گفت‌وگوی تازه».
- [x] 2.3 Floating button in the desktop `_app.tsx` layout; on the phone an app-bar button in `TopAppBar` (a floating
      button would cover the composer), opening a bottom sheet. Both hidden when off. `GET status` is public so a
      guest's guide page can offer «وارد شوید».
- [x] 2.4 Inline embed on `/support` and `/guide` (guest → sign-in prompt).
- [x] 2.5 Screenshots light/dark, 1280 px and 390 px (AC-11): project files `help-chatbot/screens/`, mockup source
      `help-chatbot/mockup-source/`.

### 3. Corpus of all guides (slice 3, PR 3)

- [x] 3.1 Per the corpus choice above (default: generated `frontend-guides.generated.md` + staleness test, `npm run
      help-corpus`); corpus = product guide + generated file; route list extended to all six guides.
- [x] 3.2 Coverage test: every public guide route in `public-pages.ts` has a corpus section (AC-9).
- [x] 3.3 Measure corpus tokens; record in the PR. (Frontend part 55,003 chars / ~10,300 words, estimated ~15k tokens; the o200k tokenizer could not be downloaded in the cloud env, so the real count comes from `HelpAssistantInteractions.InputTokens` once on.)

### 4. F186 delegation (slice 4, PR 4)

- [x] 4.1 `LlmProductGuideAnswerModel` calls the help engine's model port (single turn, F186's own prompt, corpus,
      output rules and allowance); F186 tests unchanged and green (AC-10). **Owner's choice 2026-12-08 (card «وقتی کلید
      دستیار تنظیم شد»):** `ProductGuideAnswerModelSelector` uses the help engine only once `HelpAssistant:Primary` has
      an ApiKey (and a known provider); until then F186 keeps the chat's `IAiModelExecutionService` path, so a release
      changes nothing in prod by itself. Fallback once on a retryable failure; the helper's allowance, breaker and log
      are not touched. Admin `GET api/admin/help-assistant/provider` shows `productGuideUsesHelpEngine`.
- [x] 4.2 `ProductGuide:Model/ProviderKey/ReasoningEffort` are documented as applying only while the helper has no key
      (not removed, per the choice above); `.env.example` and docs updated.

## Tests

- [ ] Unit: options validation; question/history hygiene; prompt builder; output validator (unknown path, URL, length,
      empty, bad JSON); use case (limits, refund on failure, global budget, breaker, fallback, off); adapter request
      shape/auth/errors for OpenAI and Gemini base URLs (fake handler); corpus hash stability.
- [ ] Architecture: HelpAssistant namespaces do not reference Orchestration/OrchestrationV2/capabilities/billing/
      `IAiModelExecutionService` (AC-3).
- [ ] Integration: endpoints (401 guest, 404 off, 200 on with fake model, 429 burst, feedback own row), migration
      applies, cleanup deletes old rows.
- [ ] Frontend (Vitest): panel states, history cap, AskMainChat chip, hidden when off, guest embed; corpus staleness
      test (slice 3).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green (builds the solution and runs unit, integration and architecture tests): no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context ConversationDbContext` reports no pending model changes.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-12 after release by the owner).
- [ ] Reference docs updated: `specs/README.md` index entry, `docs/ai-provider-switching.md`, `.env.example`.
- [ ] CHANGELOG: no line while the switch is off; the Persian line is added in the release after the owner turns it on.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Rollout (owner)

1. Deploy with `HELP_ASSISTANT_ENABLED=false`.
2. Gemini: from the prod host `curl -sS -m 10 https://generativelanguage.googleapis.com/v1beta/openai/models -H "Authorization: Bearer $KEY"`;
   if blocked, keep OpenAI or set `HELP_ASSISTANT_BASE_URL` to a reachable gateway.
3. Set `HELP_ASSISTANT_PROVIDER`, `_MODEL`, `_API_KEY`, `HELP_ASSISTANT_ENABLED=true`, `docker compose up -d api`; check
   `GET api/admin/help-assistant/provider` and ask a few questions (AC-12).
