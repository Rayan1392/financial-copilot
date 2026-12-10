# Tasks: Claude Haiku 5.5 on ArvanCloud as the OpenAI fallback

Status: Gate A: Approved by Kamran on 2026-12-10 — Gate B: Approved by Kamran on 2026-12-10 (card «تأیید پلن») — implemented 2026-12-10

## Feature Folder

`195-ai-model-provider-routes/changes/claude-chat-fallback`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] 195-ai-model-provider-routes is done (v1.87.0).
- [x] Owner ran `ops/ai/arvan-haiku-check.py` 2026-12-10 20:22 UTC: 4× HTTP 200, 3.2–4.5 s; interp valid JSON (no fences); help-30KB 14,871 in / 311 out, correct "not in guide"; tool call `{"symbol":"فملی"}`; replay used the tool result (7,350). json_schema accepted.

## Implementation Tasks

### 1. Chat/completions gateway transport (Infrastructure)

- [x] New `ChatCompletionsHostedAiModelTransport(HttpClient, ChatCompletionsTransportSettings, ILogger?)`; `AbravranHostedAiModelTransport` now delegates to it (provider key "Abravran", its own max tokens/temperature, json_object as before).
- [x] Request: messages incl. assistant `tool_calls` and `tool` results; tools + `tool_choice: auto`; `max_tokens`; `response_format` json_schema (strict) when `StructuredOutput` is set, json_object when the contract has no schema (Abravran always json_object). Deviation: no registration flag; Arvan accepted json_schema in the validation run.
- [x] Response: text, tool calls, usage (`prompt_tokens`, `completion_tokens`, `prompt_tokens_details.cached_tokens`); fence-tolerant structured text (strip ```` ``` ```` / ```` ```json ````, take outer `{…}`); 0-output guard (warning + chars/3 estimate).
- [x] Failures carry HTTP status, provider error code and host (so `AiProviderFallback.IsEligible` works unchanged); 401 auth, 402/403 (incl. "Account is debtor") quota, 429 bounded retry, others unavailable. Deviation: no separate `account_blocked` code (Abravran's existing 403 → quota mapping kept).
- [x] Registration: `Adapter: OpenAIChatCompletions` joins the F195 gateway loop (adapter picks the transport), using `AuthScheme`, `ModelNames`, `TimeoutSeconds`; `StatefulContinuation` is forced false for this adapter.
- [x] Abravran registration uses the new transport with provider key "Abravran" (behaviour unchanged).

### 2. Routes and defaults

- [x] `AiModelRoutesOptions.FallbackEnabled` default `false`; startup log line unchanged in shape.
- [x] `docker-compose.yml` Arvan block: `Adapter ${ARVAN_AI_ADAPTER:-OpenAIChatCompletions}`, model names default `Claude-Haiku-5.5`, `StatefulContinuation ${ARVAN_AI_STATEFUL_CONTINUATION:-False}`, `AI_MODEL_ROUTE_FALLBACK_ENABLED:-false`.
- [x] appsettings: same defaults; `ModelPrices` `Arvan/*` = 0.10 / 0.01 cached / 0.50 per 1M.

### 3. Help assistant

- [x] `OpenAiCompatibleHelpAssistantModel.UsesResponsesApi`: false for provider Arvan when the resolved model starts with `Claude-`.

### 4. Docs

- [x] `.env.example`, `docs/deployment/deploy-develop-to-vps.md` (turn on: `AI_MODEL_ROUTE_FALLBACK_ENABLED=true` + `docker compose up -d api worker`; check: `docker compose logs api | grep "AI model route"` and `grep "used Arvan/"`; off: `=false`), `docs/handoff.md` switch row, `specs/README.md` change line.

## Tests

- [x] Transport unit tests with a stub `HttpMessageHandler`: tool round trip, fenced JSON, json_schema payload, 0-output guard, 403 region / 424 / debtor mapping, model-name map, apikey header.
- [x] `Feature195ProviderRouteTests`: fallback off by default; with fallback on and Arvan = chat transport, region 403 → Arvan answer; pinned V2 run replays history.
- [x] Help assistant test: Arvan + Claude model → `chat/completions`.
- [x] Existing Abravran and F195 tests green.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] Acceptance criteria in `user-story.md` all checked (AC-9 by the owner's run 2026-12-10).
- [x] Reference docs updated.
- [x] CHANGELOG: no user-facing line (fallback off by default); a line only when the owner turns it on.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.

## Rollout (owner)

1. Release; fallback stays off.
2. Optional: run `ops/ai/arvan-haiku-check.py` (4 calls, ~1–2k toman) — can be run now, before implementation.
3. `.env`: `AI_MODEL_ROUTE_FALLBACK_ENABLED=true`, then `docker compose up -d api worker`; check the startup log.
4. After a week: compare Arvan panel with `grep -c "used Arvan/"`.

## Verification (2026-12-10, cloud container)

- `Feature195ClaudeChatFallbackTests` (20) + `Feature195ProviderRouteTests` (21): green.
- Unit tests: 8072 passed, 4 failed = baseline (`Feature141DeveloperUatAuthorizationTests` ×2, `TelegramAssistantResponseRenderer089Tests` ×2, env-only).
- Architecture tests: 61 passed. Integration (AiModelProvider, HelpAssistant, UsageBasedCredit, GroundedAnalysis): 87 passed, 12 skipped.
