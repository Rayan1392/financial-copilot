# User Story: Claude Haiku 5.5 on ArvanCloud as the OpenAI fallback

## Feature Folder

`195-ai-model-provider-routes/changes/claude-chat-fallback`

## Layers / Area

Layers: backend | ops
Area: AI | Billing

## Priority

P1

## Complexity

M

## Depends On

195-ai-model-provider-routes (done, v1.87.0)

## References

- `specs/195-ai-model-provider-routes/changes/claude-chat-fallback/design-proposal.md` (Gate A approved 2026-12-10)
- `specs/195-ai-model-provider-routes/user-story.md` (route, fallback eligibility, pinned V2 run)
- Code: `Infrastructure/AI/ModelProviders/AbravranHostedAiModelTransport.cs`, `OpenAiHostedAiModelTransport.cs`,
  `AiModelProviderOptions.cs`, `ServiceCollectionExtensions.cs` (Responses gateway registrations),
  `Infrastructure/AI/HelpAssistant/OpenAiCompatibleHelpAssistantModel.cs`, `HelpAssistantOptions.cs`
- Ops: `docker-compose.yml` (`AiModelProviders__Providers__4__*`, `AiModelRoutes__*`), `.env.example`
- Bench 2026-12-10: `ops/ai/arvan-claude-bench.py` (branch `claude/arvan-claude-bench`); validation `ops/ai/arvan-haiku-check.py`

## Story

As the owner, when OpenAI refuses a call from the Iran prod server (region 403, 429, 5xx, timeout), I want the
one fallback call to go to Claude Haiku 5.5 on ArvanCloud instead of Arvan's GPT models, so answers still arrive,
fast, at about 1/20 of today's fallback cost — and only when I have switched the fallback on.

## Context

Arvan's Claude models answer only `/v1/chat/completions` (`/v1/responses` → 424). Feature 195's Arvan registration
uses the Responses transport, so Claude needs a chat/completions gateway transport. The F195 fallback was on by
default whenever `ARVAN_AI_API_KEY` was set, which the owner did not know; the default becomes off.

## Scope

1. Generic chat/completions gateway transport (`Adapter: OpenAIChatCompletions`): endpoint, auth scheme, provider
   key and model-name map from the registration; function tools and `tool_calls`; full-history replay; structured
   output via `response_format` json_schema (fallback json_object) with fence-tolerant JSON extraction; usage mapping
   with a guard for 0 output tokens; region/rate-limit/5xx/timeout classified like the Responses transport so
   `AiProviderFallback.IsEligible` works unchanged. Abravran uses the same transport.
2. Arvan registration in `docker-compose.yml` defaults: `ARVAN_AI_ADAPTER=OpenAIChatCompletions`,
   `ARVAN_AI_LUNA_MODEL=Claude-Haiku-5.5`, `ARVAN_AI_SOL_MODEL=Claude-Haiku-5.5`,
   `ARVAN_AI_STATEFUL_CONTINUATION=False`, no WebSearch.
3. `AI_MODEL_ROUTE_FALLBACK_ENABLED` default `false` (compose and appsettings).
4. Help assistant: provider `Arvan` with a `Claude-*` model uses the chat/completions path with the `apikey` header.
5. `ModelPrices` rows for `Arvan/gpt-6-luna` and `Arvan/gpt-6.2-sol` become Haiku 5.5 list prices
   ($0.10 / $0.50 per 1M); user credits unchanged.
6. Docs: `.env.example`, `docs/deployment/deploy-develop-to-vps.md` (switch on / off / check), `docs/handoff.md` row.

## Out of Scope

- Sonnet or any other Claude model as a default (owner 2026-12-10: no Sonnet).
- Arvan as the primary route for Claude; web search on Claude; Anthropic API directly.
- Admin page fields for routes (already in backlog).

## Acceptance Criteria

- [x] AC-1 With `AI_MODEL_ROUTE_FALLBACK_ENABLED` unset, an OpenAI region 403 does **not** call Arvan (startup log says "fallback off").
- [x] AC-2 With fallback on, an OpenAI region 403 on a chat question is answered by `Claude-Haiku-5.5` via `chat/completions`; usage is logged as provider `Arvan`, logical model `gpt-6-luna`/`gpt-6.2-sol`, provider model `Claude-Haiku-5.5`.
- [x] AC-3 A V2 tool-loop run that fell back stays on Arvan and replays the full history with `tool` messages; no `previous_response_id` is sent.
- [x] AC-4 Structured calls accept plain JSON and JSON wrapped in ```` ```json ```` fences; invalid JSON is `InvalidStructuredOutput`.
- [x] AC-5 A response with text but 0 reported output tokens logs a warning and records an estimated output count.
- [x] AC-6 Web-search requests never fall back to Arvan (unchanged).
- [x] AC-7 Help assistant with `HELP_ASSISTANT_PROVIDER=Arvan` and a `Claude-*` model calls `chat/completions` with `Authorization: apikey …`.
- [x] AC-8 Abravran behaviour unchanged (existing tests green).
- [x] AC-9 Validation run on prod (`ops/ai/arvan-haiku-check.py`, 4 calls) shows valid JSON, an answer, a tool call and a replayed answer.

## Assumptions

- Arvan's model id is `Claude-Haiku-5.5` (listed by `/v1/models` on 2026-12-10); overridable by env.
- Arvan accepts `response_format: json_schema` for Claude; if not, the transport falls back to `json_object` + prompt (validation run shows which).
- Arvan's toman price is unknown; `ModelPrices` use Anthropic list prices.
