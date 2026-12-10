# Tasks: Claude Haiku 5.5 on ArvanCloud as the OpenAI fallback

Status: Gate A: Approved by Kamran on 2026-12-10 — plan proposed, Gate B not approved

## Feature Folder

`195-ai-model-provider-routes/changes/claude-chat-fallback`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] 195-ai-model-provider-routes is done (v1.87.0).
- [x] Owner ran `ops/ai/arvan-haiku-check.py` 2026-12-10 20:22 UTC: 4× HTTP 200, 3.2–4.5 s; interp valid JSON (no fences); help-30KB 14,871 in / 311 out, correct "not in guide"; tool call `{"symbol":"فملی"}`; replay used the tool result (7,350). json_schema accepted.

## Implementation Tasks

### 1. Chat/completions gateway transport (Infrastructure)

- [ ] Rename/generalize `AbravranHostedAiModelTransport` into `ChatCompletionsHostedAiModelTransport(HttpClient, providerKey, settings)`; provider key used in messages and streaming usage (no hard-coded "Abravran").
- [ ] Request: messages incl. assistant `tool_calls` and `tool` results; tools + `tool_choice: auto`; `max_tokens`; `response_format` json_schema (strict) when `StructuredOutput` is set, with a registration flag `StructuredOutputMode` (JsonSchema | JsonObject) for gateways that refuse it.
- [ ] Response: text, tool calls, usage (`prompt_tokens`, `completion_tokens`, `prompt_tokens_details.cached_tokens`); fence-tolerant structured text (strip ```` ``` ```` / ```` ```json ````, take outer `{…}`); 0-output guard (warning + chars/3 estimate).
- [ ] Failure mapping identical to the Responses transport: 401/403 (incl. region and "Account is debtor" → `hosted_provider_account_blocked`), 408, 424, 429 (bounded retry as today), 5xx, timeout, network.
- [ ] Registration: `Adapter: OpenAIChatCompletions` joins the F195 gateway loop (`ResponsesGatewayRegistrations` → `GatewayRegistrations` with adapter → transport factory), using `AuthScheme`, `ModelNames`, `StatefulContinuation`, `TimeoutSeconds`.
- [ ] Abravran registration uses the new transport with provider key "Abravran" (behaviour unchanged).

### 2. Routes and defaults

- [ ] `AiModelRoutesOptions.FallbackEnabled` default `false`; startup log line unchanged in shape.
- [ ] `docker-compose.yml` Arvan block: `Adapter ${ARVAN_AI_ADAPTER:-OpenAIChatCompletions}`, model names default `Claude-Haiku-5.5`, `StatefulContinuation ${ARVAN_AI_STATEFUL_CONTINUATION:-False}`, `AI_MODEL_ROUTE_FALLBACK_ENABLED:-false`.
- [ ] appsettings: same defaults; `ModelPrices` `Arvan/*` = 0.10 / 0.01 cached / 0.50 per 1M.

### 3. Help assistant

- [ ] `OpenAiCompatibleHelpAssistantModel.UsesResponsesApi`: false for provider Arvan when the resolved model starts with `Claude-`.

### 4. Docs

- [ ] `.env.example`, `docs/deployment/deploy-develop-to-vps.md` (turn on: `AI_MODEL_ROUTE_FALLBACK_ENABLED=true` + `docker compose up -d api worker`; check: `docker compose logs api | grep "AI model route"` and `grep "used Arvan/"`; off: `=false`), `docs/handoff.md` switch row, `specs/README.md` change line.

## Tests

- [ ] Transport unit tests with a stub `HttpMessageHandler`: tool round trip, fenced JSON, json_schema payload, 0-output guard, 403 region / 424 / debtor mapping, model-name map, apikey header.
- [ ] `Feature195ProviderRouteTests`: fallback off by default; with fallback on and Arvan = chat transport, region 403 → Arvan answer; pinned V2 run replays history.
- [ ] Help assistant test: Arvan + Claude model → `chat/completions`.
- [ ] Existing Abravran and F195 tests green.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-9 after the owner's prod run).
- [ ] Reference docs updated.
- [ ] CHANGELOG: no user-facing line (fallback off by default); a line only when the owner turns it on.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.

## Rollout (owner)

1. Release; fallback stays off.
2. Optional: run `ops/ai/arvan-haiku-check.py` (4 calls, ~1–2k toman) — can be run now, before implementation.
3. `.env`: `AI_MODEL_ROUTE_FALLBACK_ENABLED=true`, then `docker compose up -d api worker`; check the startup log.
4. After a week: compare Arvan panel with `grep -c "used Arvan/"`.
